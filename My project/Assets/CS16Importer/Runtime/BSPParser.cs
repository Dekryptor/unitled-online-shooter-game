// -----------------------------------------------------------------------------
//  CS16Importer - BSPParser.cs
//  Reads a GoldSrc BSP v30 file into a BspFile. No UnityEditor dependency.
// -----------------------------------------------------------------------------
using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace CS16Importer
{
    public static class BSPParser
    {
        public static BspFile ParseFile(string path, BspLog log = null)
        {
            if (string.IsNullOrEmpty(path)) throw new BspException("BSP path is empty.");
            if (!File.Exists(path)) throw new BspException("BSP file not found: " + path);

            byte[] data;
            try
            {
                data = File.ReadAllBytes(path);
            }
            catch (Exception e)
            {
                throw new BspException("Could not read '" + path + "': " + e.Message, e);
            }

            var bsp = Parse(data, log);
            bsp.SourcePath = path;
            bsp.MapName = Path.GetFileNameWithoutExtension(path);
            return bsp;
        }

        public static BspFile Parse(byte[] data, BspLog log = null)
        {
            if (data == null || data.Length < 4 + BspConst.LumpCount * BspLumpEntry.SizeOf)
                throw new BspException("BSP data is too small to contain a header.");

            var bsp = new BspFile();

            using (var ms = new MemoryStream(data, false))
            using (var br = new BinaryReader(ms, Encoding.ASCII))
            {
                try
                {
                    bsp.Version = br.ReadInt32();
                }
                catch (Exception e)
                {
                    throw new BspException("Failed to read BSP version.", e);
                }

                if (bsp.Version != BspConst.GoldSrcVersion)
                {
                    throw new BspException(
                        "Bu sistem sadece GoldSrc BSP v30 destekler. Bulunan versiyon: " + bsp.Version +
                        ". (Source engine .bsp veya Quake .bsp dosyalari desteklenmiyor.)");
                }

                for (int i = 0; i < BspConst.LumpCount; i++)
                {
                    var e = new BspLumpEntry
                    {
                        Offset = br.ReadInt32(),
                        Length = br.ReadInt32()
                    };
                    if (e.Offset < 0 || e.Length < 0 || (long)e.Offset + e.Length > data.Length)
                    {
                        log?.Warn($"Lump {i} ({(BspLumpId)i}) is out of range (offset={e.Offset}, length={e.Length}, file={data.Length}). Clamped to empty.");
                        e.Offset = 0;
                        e.Length = 0;
                    }
                    bsp.Lumps[i] = e;
                }

                bsp.EntitiesText = ReadEntities(data, bsp.Lumps[(int)BspLumpId.Entities]);
                bsp.Planes = ReadArray(br, bsp.Lumps[(int)BspLumpId.Planes], BspPlane.SizeOf, ReadPlane);
                bsp.Vertices = ReadArray(br, bsp.Lumps[(int)BspLumpId.Vertices], 12, ReadVector3);
                bsp.Nodes = ReadArray(br, bsp.Lumps[(int)BspLumpId.Nodes], BspNode.SizeOf, ReadNode);
                bsp.TexInfos = ReadArray(br, bsp.Lumps[(int)BspLumpId.TexInfo], BspTexInfo.SizeOf, ReadTexInfo);
                bsp.Faces = ReadArray(br, bsp.Lumps[(int)BspLumpId.Faces], BspFace.SizeOf, ReadFace);
                bsp.ClipNodes = ReadArray(br, bsp.Lumps[(int)BspLumpId.ClipNodes], BspClipNode.SizeOf, ReadClipNode);
                bsp.Leaves = ReadArray(br, bsp.Lumps[(int)BspLumpId.Leaves], BspLeaf.SizeOf, ReadLeaf);
                bsp.MarkSurfaces = ReadArray(br, bsp.Lumps[(int)BspLumpId.MarkSurfaces], 2, r => r.ReadUInt16());
                bsp.Edges = ReadArray(br, bsp.Lumps[(int)BspLumpId.Edges], BspEdge.SizeOf, ReadEdge);
                bsp.SurfEdges = ReadArray(br, bsp.Lumps[(int)BspLumpId.SurfEdges], 4, r => r.ReadInt32());
                bsp.Models = ReadArray(br, bsp.Lumps[(int)BspLumpId.Models], BspModel.SizeOf, ReadModel);

                bsp.Lighting = ReadRaw(data, bsp.Lumps[(int)BspLumpId.Lighting]);
                bsp.TextureLumpData = ReadRaw(data, bsp.Lumps[(int)BspLumpId.Textures]);
                bsp.MipTextures = ReadTextureDirectory(bsp.TextureLumpData, log);
            }

            Validate(bsp, log);

            log?.Info($"BSP v{bsp.Version}: {bsp.Vertices.Length} vertices, {bsp.Faces.Length} faces, " +
                      $"{bsp.MipTextures.Length} textures, {bsp.Models.Length} models, " +
                      $"{bsp.Lighting.Length} lighting bytes.");
            return bsp;
        }

        // ---------------------------------------------------------------------

        static void Validate(BspFile bsp, BspLog log)
        {
            if (bsp.Faces.Length == 0) throw new BspException("BSP contains no faces.");
            if (bsp.Vertices.Length == 0) throw new BspException("BSP contains no vertices.");
            if (bsp.Models.Length == 0) throw new BspException("BSP contains no models.");

            int badTexInfo = 0, badEdge = 0;
            for (int i = 0; i < bsp.Faces.Length; i++)
            {
                if (bsp.Faces[i].TexInfoIndex >= bsp.TexInfos.Length) badTexInfo++;
                long last = (long)bsp.Faces[i].FirstSurfEdge + bsp.Faces[i].SurfEdgeCount;
                if (last > bsp.SurfEdges.Length) badEdge++;
            }
            if (badTexInfo > 0) log?.Warn($"{badTexInfo} face(s) reference an invalid texinfo and will be skipped.");
            if (badEdge > 0) log?.Warn($"{badEdge} face(s) reference out of range surfedges and will be skipped.");
        }

        static byte[] ReadRaw(byte[] data, BspLumpEntry lump)
        {
            if (lump.Length <= 0) return Array.Empty<byte>();
            var buf = new byte[lump.Length];
            Buffer.BlockCopy(data, lump.Offset, buf, 0, lump.Length);
            return buf;
        }

        static string ReadEntities(byte[] data, BspLumpEntry lump)
        {
            if (lump.Length <= 0) return string.Empty;
            int len = lump.Length;
            // The lump is normally null terminated; drop trailing nulls.
            while (len > 0 && data[lump.Offset + len - 1] == 0) len--;
            return Encoding.ASCII.GetString(data, lump.Offset, len);
        }

        static T[] ReadArray<T>(BinaryReader br, BspLumpEntry lump, int stride, Func<BinaryReader, T> read)
        {
            if (lump.Length <= 0 || stride <= 0) return Array.Empty<T>();
            int count = lump.Length / stride;
            if (count <= 0) return Array.Empty<T>();

            var result = new T[count];
            br.BaseStream.Position = lump.Offset;
            try
            {
                for (int i = 0; i < count; i++) result[i] = read(br);
            }
            catch (Exception e)
            {
                throw new BspException($"Failed while reading a lump of {count} x {stride} bytes at offset {lump.Offset}: {e.Message}", e);
            }
            return result;
        }

        static Vector3 ReadVector3(BinaryReader br)
        {
            return new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
        }

        static BspPlane ReadPlane(BinaryReader br)
        {
            return new BspPlane
            {
                Normal = ReadVector3(br),
                Distance = br.ReadSingle(),
                Type = br.ReadInt32()
            };
        }

        static BspNode ReadNode(BinaryReader br)
        {
            return new BspNode
            {
                PlaneIndex = br.ReadUInt32(),
                ChildFront = br.ReadInt16(),
                ChildBack = br.ReadInt16(),
                MinX = br.ReadInt16(), MinY = br.ReadInt16(), MinZ = br.ReadInt16(),
                MaxX = br.ReadInt16(), MaxY = br.ReadInt16(), MaxZ = br.ReadInt16(),
                FirstFace = br.ReadUInt16(),
                FaceCount = br.ReadUInt16()
            };
        }

        static BspTexInfo ReadTexInfo(BinaryReader br)
        {
            return new BspTexInfo
            {
                S = ReadVector3(br),
                SShift = br.ReadSingle(),
                T = ReadVector3(br),
                TShift = br.ReadSingle(),
                MipTexIndex = br.ReadUInt32(),
                Flags = br.ReadUInt32()
            };
        }

        static BspFace ReadFace(BinaryReader br)
        {
            return new BspFace
            {
                PlaneIndex = br.ReadUInt16(),
                PlaneSide = br.ReadUInt16(),
                FirstSurfEdge = br.ReadInt32(),
                SurfEdgeCount = br.ReadUInt16(),
                TexInfoIndex = br.ReadUInt16(),
                Style0 = br.ReadByte(),
                Style1 = br.ReadByte(),
                Style2 = br.ReadByte(),
                Style3 = br.ReadByte(),
                LightmapOffset = br.ReadInt32()
            };
        }

        static BspEdge ReadEdge(BinaryReader br)
        {
            return new BspEdge { V0 = br.ReadUInt16(), V1 = br.ReadUInt16() };
        }

        static BspClipNode ReadClipNode(BinaryReader br)
        {
            return new BspClipNode
            {
                PlaneIndex = br.ReadInt32(),
                ChildFront = br.ReadInt16(),
                ChildBack = br.ReadInt16()
            };
        }

        static BspLeaf ReadLeaf(BinaryReader br)
        {
            return new BspLeaf
            {
                Contents = br.ReadInt32(),
                VisOffset = br.ReadInt32(),
                MinX = br.ReadInt16(), MinY = br.ReadInt16(), MinZ = br.ReadInt16(),
                MaxX = br.ReadInt16(), MaxY = br.ReadInt16(), MaxZ = br.ReadInt16(),
                FirstMarkSurface = br.ReadUInt16(),
                MarkSurfaceCount = br.ReadUInt16(),
                Ambient0 = br.ReadByte(), Ambient1 = br.ReadByte(),
                Ambient2 = br.ReadByte(), Ambient3 = br.ReadByte()
            };
        }

        static BspModel ReadModel(BinaryReader br)
        {
            return new BspModel
            {
                Mins = ReadVector3(br),
                Maxs = ReadVector3(br),
                Origin = ReadVector3(br),
                HeadNode0 = br.ReadInt32(),
                HeadNode1 = br.ReadInt32(),
                HeadNode2 = br.ReadInt32(),
                HeadNode3 = br.ReadInt32(),
                VisLeafCount = br.ReadInt32(),
                FirstFace = br.ReadInt32(),
                FaceCount = br.ReadInt32()
            };
        }

        /// <summary>
        /// Reads the miptex directory from the raw TEXTURES lump.
        /// Layout: int count, int[count] offsets (relative to lump start), then the miptex headers.
        /// </summary>
        public static BspMipTexEntry[] ReadTextureDirectory(byte[] lumpData, BspLog log)
        {
            if (lumpData == null || lumpData.Length < 4) return Array.Empty<BspMipTexEntry>();

            using (var ms = new MemoryStream(lumpData, false))
            using (var br = new BinaryReader(ms, Encoding.ASCII))
            {
                int count;
                try { count = br.ReadInt32(); }
                catch (Exception e) { throw new BspException("Failed to read texture count.", e); }

                if (count <= 0 || count > 8192)
                {
                    log?.Warn("Suspicious texture count in TEXTURES lump: " + count);
                    if (count <= 0) return Array.Empty<BspMipTexEntry>();
                    count = Math.Min(count, 8192);
                }

                var offsets = new int[count];
                for (int i = 0; i < count; i++)
                {
                    try { offsets[i] = br.ReadInt32(); }
                    catch { offsets[i] = -1; }
                }

                var entries = new BspMipTexEntry[count];
                for (int i = 0; i < count; i++)
                {
                    entries[i] = ReadMipTexHeader(lumpData, offsets[i], log, i);
                }
                return entries;
            }
        }

        /// <summary>Reads a miptex header at <paramref name="offset"/> inside <paramref name="buffer"/>.</summary>
        public static BspMipTexEntry ReadMipTexHeader(byte[] buffer, int offset, BspLog log, int indexForLog = -1)
        {
            var entry = new BspMipTexEntry { BaseOffset = offset };

            if (offset < 0 || offset + BspConst.MipTexHeaderSize > buffer.Length)
            {
                entry.Name = indexForLog >= 0 ? "__missing_" + indexForLog : "__missing";
                entry.Width = 0;
                entry.Height = 0;
                return entry;
            }

            try
            {
                using (var ms = new MemoryStream(buffer, offset, buffer.Length - offset, false))
                using (var br = new BinaryReader(ms, Encoding.ASCII))
                {
                    entry.Name = ReadFixedString(br, 16);
                    entry.Width = (int)br.ReadUInt32();
                    entry.Height = (int)br.ReadUInt32();
                    for (int m = 0; m < BspConst.MipLevels; m++) entry.MipOffsets[m] = br.ReadUInt32();
                }
            }
            catch (Exception e)
            {
                log?.Warn($"Could not read miptex header at offset {offset}: {e.Message}");
                entry.Name = indexForLog >= 0 ? "__bad_" + indexForLog : "__bad";
                entry.Width = 0;
                entry.Height = 0;
            }

            if (entry.Width <= 0 || entry.Height <= 0 || entry.Width > 4096 || entry.Height > 4096)
            {
                if (entry.Width != 0 || entry.Height != 0)
                    log?.Warn($"Texture '{entry.Name}' has an implausible size {entry.Width}x{entry.Height}; it will be replaced by a placeholder.");
                entry.Width = 0;
                entry.Height = 0;
            }

            return entry;
        }

        public static string ReadFixedString(BinaryReader br, int length)
        {
            var raw = br.ReadBytes(length);
            int n = 0;
            while (n < raw.Length && raw[n] != 0) n++;
            return Encoding.ASCII.GetString(raw, 0, n);
        }
    }
}
