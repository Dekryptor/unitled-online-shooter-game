// -----------------------------------------------------------------------------
//  CS16Importer - WADLoader.cs
//  WAD3 reading, miptex -> pixel decoding and texture resolution for a BSP.
//  Runtime-safe: no UnityEditor dependency.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace CS16Importer
{
    /// <summary>A lazily indexed WAD3 archive.</summary>
    public class WadArchive : IDisposable
    {
        public string Path { get; private set; }
        public string FileName { get; private set; }
        public int LumpCount => _entries.Count;

        byte[] _data;
        readonly Dictionary<string, BspMipTexEntry> _entries =
            new Dictionary<string, BspMipTexEntry>(StringComparer.OrdinalIgnoreCase);

        WadArchive() { }

        public static WadArchive Open(string path, BspLog log = null)
        {
            if (!File.Exists(path))
            {
                log?.Warn("WAD not found: " + path);
                return null;
            }

            byte[] data;
            try { data = File.ReadAllBytes(path); }
            catch (Exception e) { log?.Warn($"Could not read WAD '{path}': {e.Message}"); return null; }

            var wad = new WadArchive { Path = path, FileName = System.IO.Path.GetFileName(path), _data = data };

            try
            {
                using (var ms = new MemoryStream(data, false))
                using (var br = new BinaryReader(ms, Encoding.ASCII))
                {
                    string magic = Encoding.ASCII.GetString(br.ReadBytes(4));
                    if (magic != "WAD3" && magic != "WAD2")
                    {
                        log?.Warn($"'{wad.FileName}' is not a WAD2/WAD3 archive (magic '{magic}').");
                        return null;
                    }

                    int numLumps = br.ReadInt32();
                    int dirOffset = br.ReadInt32();

                    if (numLumps <= 0 || dirOffset < 0 ||
                        (long)dirOffset + (long)numLumps * BspConst.WadDirEntrySize > data.Length)
                    {
                        log?.Warn($"'{wad.FileName}' has a corrupt directory (lumps={numLumps}, offset={dirOffset}).");
                        return null;
                    }

                    ms.Position = dirOffset;
                    for (int i = 0; i < numLumps; i++)
                    {
                        int filePos = br.ReadInt32();
                        int diskSize = br.ReadInt32();
                        /* size */ br.ReadInt32();
                        byte type = br.ReadByte();
                        byte compression = br.ReadByte();
                        /* padding */ br.ReadInt16();
                        string name = BSPParser.ReadFixedString(br, 16);

                        if (type != BspConst.WadTypeMipTex) continue;
                        if (compression != 0) continue;               // GoldSrc never compresses miptex
                        if (filePos < 0 || filePos + BspConst.MipTexHeaderSize > data.Length) continue;
                        if (diskSize <= 0) continue;
                        if (string.IsNullOrEmpty(name)) continue;

                        var entry = BSPParser.ReadMipTexHeader(data, filePos, log);
                        if (entry.Width <= 0 || entry.Height <= 0) continue;
                        // The WAD directory name is authoritative.
                        entry.Name = name;
                        wad._entries[name] = entry;
                    }
                }
            }
            catch (Exception e)
            {
                log?.Warn($"Failed to index WAD '{path}': {e.Message}");
                return null;
            }

            log?.Info($"WAD '{wad.FileName}': {wad._entries.Count} texture(s).");
            return wad;
        }

        public bool Contains(string textureName) => _entries.ContainsKey(textureName);

        public BspTexture Decode(string textureName, BspLog log)
        {
            if (!_entries.TryGetValue(textureName, out var entry)) return null;
            var tex = MipTexDecoder.Decode(_data, entry, log);
            if (tex != null) tex.Source = FileName;
            return tex;
        }

        public IEnumerable<string> TextureNames => _entries.Keys;

        public void Dispose() { _data = null; _entries.Clear(); }
    }

    /// <summary>Converts an 8-bit palettised GoldSrc miptex into RGBA pixels.</summary>
    public static class MipTexDecoder
    {
        /// <summary>
        /// Decodes mip level 0. <paramref name="buffer"/> must be the buffer the miptex
        /// header offset (<see cref="BspMipTexEntry.BaseOffset"/>) refers to.
        /// Returns null when the miptex holds no embedded pixels.
        /// </summary>
        public static BspTexture Decode(byte[] buffer, BspMipTexEntry entry, BspLog log)
        {
            if (entry == null || buffer == null) return null;
            if (entry.Width <= 0 || entry.Height <= 0) return null;
            if (!entry.HasPixels) return null;

            int w = entry.Width;
            int h = entry.Height;
            long pixelStart = (long)entry.BaseOffset + entry.MipOffsets[0];
            long pixelCount = (long)w * h;

            if (pixelStart < 0 || pixelStart + pixelCount > buffer.Length)
            {
                log?.Warn($"Texture '{entry.Name}': mip0 pixel data is out of range.");
                return null;
            }

            // Palette sits after the smallest mip level: base + offset[3] + (w/8)*(h/8),
            // then a ushort colour count, then count * 3 RGB bytes.
            long paletteCountPos = (long)entry.BaseOffset + entry.MipOffsets[3] + (long)(w / 8) * (h / 8);
            if (paletteCountPos < 0 || paletteCountPos + 2 > buffer.Length)
            {
                log?.Warn($"Texture '{entry.Name}': palette is out of range.");
                return null;
            }

            int paletteColors = buffer[paletteCountPos] | (buffer[paletteCountPos + 1] << 8);
            if (paletteColors <= 0 || paletteColors > BspConst.PaletteColorCount)
                paletteColors = BspConst.PaletteColorCount;

            long palettePos = paletteCountPos + 2;
            if (palettePos + paletteColors * 3 > buffer.Length)
            {
                log?.Warn($"Texture '{entry.Name}': palette data is truncated.");
                return null;
            }

            var kind = BspTextureRules.Classify(entry.Name);
            bool masked = kind == BspSurfaceKind.Masked;

            // Build the palette.
            var palette = new Color32[BspConst.PaletteColorCount];
            for (int i = 0; i < BspConst.PaletteColorCount; i++)
            {
                if (i < paletteColors)
                {
                    byte r = buffer[palettePos + i * 3 + 0];
                    byte g = buffer[palettePos + i * 3 + 1];
                    byte b = buffer[palettePos + i * 3 + 2];
                    palette[i] = new Color32(r, g, b, 255);
                }
                else
                {
                    palette[i] = new Color32(0, 0, 0, 255);
                }
            }
            if (masked)
            {
                // Index 255 is the transparency key for '{' textures.
                palette[255] = new Color32(0, 0, 0, 0);
            }

            var pixels = new Color32[w * h];
            bool hasAlpha = false;

            // Miptex rows run top -> bottom; Unity textures run bottom -> top, so flip.
            for (int y = 0; y < h; y++)
            {
                int srcRow = (int)(pixelStart + (long)y * w);
                int dstRow = (h - 1 - y) * w;
                for (int x = 0; x < w; x++)
                {
                    byte index = buffer[srcRow + x];
                    Color32 c = palette[index];
                    if (c.a == 0) hasAlpha = true;
                    pixels[dstRow + x] = c;
                }
            }

            return new BspTexture
            {
                Name = entry.Name,
                Width = w,
                Height = h,
                Pixels = pixels,
                HasAlpha = hasAlpha,
                Kind = kind
            };
        }

        /// <summary>A visible magenta/grey checkerboard used when a texture cannot be found.</summary>
        public static BspTexture CreatePlaceholder(string name, int size = 64)
        {
            var pixels = new Color32[size * size];
            var a = new Color32(190, 40, 190, 255);
            var b = new Color32(50, 50, 60, 255);
            int cell = Mathf.Max(1, size / 8);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    pixels[y * size + x] = (((x / cell) + (y / cell)) & 1) == 0 ? a : b;

            return new BspTexture
            {
                Name = name,
                Width = size,
                Height = size,
                Pixels = pixels,
                HasAlpha = false,
                IsPlaceholder = true,
                Source = "generated",
                Kind = BspTextureRules.Classify(name)
            };
        }

        /// <summary>A flat single colour texture (used for clip / sky / null surfaces).</summary>
        public static BspTexture CreateSolid(string name, Color32 color, int size = 8)
        {
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = color;
            return new BspTexture
            {
                Name = name,
                Width = size,
                Height = size,
                Pixels = pixels,
                HasAlpha = color.a < 255,
                Source = "generated",
                Kind = BspTextureRules.Classify(name)
            };
        }
    }

    /// <summary>
    /// Resolves every miptex referenced by a BSP: embedded first, then the WAD files
    /// listed by worldspawn, then any WAD found in the configured search folders.
    /// </summary>
    public class BspTextureLibrary : IDisposable
    {
        public BspTexture[] Textures { get; private set; } = Array.Empty<BspTexture>();
        public int EmbeddedCount { get; private set; }
        public int WadCount { get; private set; }
        public int MissingCount { get; private set; }
        public readonly List<string> MissingNames = new List<string>();
        public readonly List<string> UsedWads = new List<string>();

        readonly List<WadArchive> _openWads = new List<WadArchive>();

        public BspTexture Get(int index)
        {
            if (Textures == null || index < 0 || index >= Textures.Length) return null;
            return Textures[index];
        }

        public static BspTextureLibrary Build(BspFile bsp, IList<string> wadNamesFromWorldspawn,
                                              IList<string> searchDirectories, BspLog log)
        {
            var lib = new BspTextureLibrary();
            int n = bsp.MipTextures.Length;
            lib.Textures = new BspTexture[n];

            // --- Gather candidate wad files on disk ------------------------------
            var wadFilesOnDisk = CollectWadFiles(bsp, searchDirectories, log);

            // Open, in priority order: the ones worldspawn asked for, then the rest.
            var opened = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (wadNamesFromWorldspawn != null)
            {
                foreach (string requested in wadNamesFromWorldspawn)
                {
                    string wanted = Path.GetFileName(requested.Replace('\\', '/').TrimEnd('/'));
                    if (string.IsNullOrEmpty(wanted)) continue;

                    string match = null;
                    foreach (var f in wadFilesOnDisk)
                    {
                        if (string.Equals(Path.GetFileName(f), wanted, StringComparison.OrdinalIgnoreCase))
                        { match = f; break; }
                    }

                    if (match == null)
                    {
                        log?.Warn($"worldspawn asks for '{wanted}' but it was not found in the search folders.");
                        continue;
                    }
                    if (!opened.Add(match)) continue;

                    var wad = WadArchive.Open(match, log);
                    if (wad != null) { lib._openWads.Add(wad); lib.UsedWads.Add(wad.FileName); }
                }
            }

            foreach (var f in wadFilesOnDisk)
            {
                if (!opened.Add(f)) continue;
                var wad = WadArchive.Open(f, log);
                if (wad != null) { lib._openWads.Add(wad); lib.UsedWads.Add(wad.FileName); }
            }

            // --- Resolve every miptex -------------------------------------------
            for (int i = 0; i < n; i++)
            {
                var entry = bsp.MipTextures[i];
                BspTexture tex = null;

                if (entry != null && entry.HasPixels && entry.Width > 0)
                {
                    tex = MipTexDecoder.Decode(bsp.TextureLumpData, entry, log);
                    if (tex != null) { tex.Source = "BSP"; lib.EmbeddedCount++; }
                }

                if (tex == null && entry != null && !string.IsNullOrEmpty(entry.Name))
                {
                    foreach (var wad in lib._openWads)
                    {
                        tex = wad.Decode(entry.Name, log);
                        if (tex != null) { lib.WadCount++; break; }
                    }
                }

                if (tex == null)
                {
                    string name = entry != null && !string.IsNullOrEmpty(entry.Name) ? entry.Name : "texture_" + i;
                    var kind = BspTextureRules.Classify(name);

                    if (kind == BspSurfaceKind.Sky) tex = MipTexDecoder.CreateSolid(name, new Color32(90, 130, 200, 255));
                    else if (kind == BspSurfaceKind.Clip) tex = MipTexDecoder.CreateSolid(name, new Color32(200, 60, 60, 255));
                    else if (kind == BspSurfaceKind.Invisible || kind == BspSurfaceKind.Origin || kind == BspSurfaceKind.Trigger)
                        tex = MipTexDecoder.CreateSolid(name, new Color32(120, 120, 120, 255));
                    else
                    {
                        tex = MipTexDecoder.CreatePlaceholder(name);
                        lib.MissingCount++;
                        if (lib.MissingNames.Count < 64) lib.MissingNames.Add(name);
                    }
                    // Preserve the real dimensions so UVs stay correct even for placeholders.
                    if (entry != null && entry.Width > 0 && entry.Height > 0)
                    {
                        tex.SourceWidth = entry.Width;
                        tex.SourceHeight = entry.Height;
                    }
                }

                if (tex.SourceWidth <= 0) tex.SourceWidth = tex.Width;
                if (tex.SourceHeight <= 0) tex.SourceHeight = tex.Height;
                lib.Textures[i] = tex;
            }

            log?.Info($"Textures: {lib.EmbeddedCount} embedded, {lib.WadCount} from WAD, {lib.MissingCount} missing.");
            if (lib.MissingCount > 0)
                log?.Warn("Missing textures (first " + lib.MissingNames.Count + "): " + string.Join(", ", lib.MissingNames));

            return lib;
        }

        static List<string> CollectWadFiles(BspFile bsp, IList<string> searchDirectories, BspLog log)
        {
            var dirs = new List<string>();

            void AddDir(string d)
            {
                if (string.IsNullOrEmpty(d)) return;
                try { d = Path.GetFullPath(d); } catch { return; }
                if (!Directory.Exists(d)) return;
                foreach (var existing in dirs)
                    if (string.Equals(existing, d, StringComparison.OrdinalIgnoreCase)) return;
                dirs.Add(d);
            }

            if (!string.IsNullOrEmpty(bsp.SourcePath))
            {
                string mapDir = Path.GetDirectoryName(bsp.SourcePath);
                AddDir(mapDir);
                if (!string.IsNullOrEmpty(mapDir))
                {
                    AddDir(Path.GetDirectoryName(mapDir));                 // .../cstrike
                    string grand = Path.GetDirectoryName(Path.GetDirectoryName(mapDir) ?? mapDir);
                    AddDir(grand);
                }
            }

            if (searchDirectories != null)
                foreach (var d in searchDirectories) AddDir(d);

            var files = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in dirs)
            {
                try
                {
                    foreach (var f in Directory.GetFiles(d, "*.wad", SearchOption.AllDirectories))
                        if (seen.Add(Path.GetFullPath(f))) files.Add(Path.GetFullPath(f));
                }
                catch (Exception e)
                {
                    log?.Warn($"Could not scan '{d}' for WAD files: {e.Message}");
                }
            }

            if (files.Count > 0) log?.Info($"Found {files.Count} WAD file(s) in {dirs.Count} folder(s).");
            else log?.Warn("No .wad files found - external textures will fall back to placeholders.");
            return files;
        }

        public void Dispose()
        {
            foreach (var w in _openWads) w.Dispose();
            _openWads.Clear();
        }
    }
}
