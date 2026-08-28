// -----------------------------------------------------------------------------
//  CS16Importer - BSPLightmapBaker.cs
//  Reads the raw LIGHTING lump, computes per face lightmap extents and packs
//  every patch into one or more atlas textures. Runtime-safe.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CS16Importer
{
    /// <summary>Where a single face's lightmap patch ended up inside an atlas.</summary>
    public struct BspFaceLightmap
    {
        public bool HasLightmap;
        public int AtlasIndex;
        /// <summary>Top-left of the (unpadded) patch, in atlas pixels, top-down coordinates.</summary>
        public int RectX, RectY;
        /// <summary>Patch size in luxels.</summary>
        public int Width, Height;
        /// <summary>bmins * 16 in texture space; the origin of the patch.</summary>
        public float TextureMinS, TextureMinT;
    }

    public class BspLightmapAtlasSet
    {
        public int AtlasSize = 1;
        public int AtlasCount => Atlases.Count;
        /// <summary>Logical (top-down) pixel buffers, one per atlas.</summary>
        public readonly List<Color32[]> Atlases = new List<Color32[]>();
        public BspFaceLightmap[] Faces = Array.Empty<BspFaceLightmap>();

        /// <summary>Centre of the flat "no lightmap" block inside atlas 0, in UV space.</summary>
        public Vector2 FallbackUV = new Vector2(0.5f, 0.5f);

        public int LitFaceCount;
        public int UnlitFaceCount;
        public bool Enabled = true;

        /// <summary>Converts an atlas buffer to a Unity texture (flipping to bottom-up order).</summary>
        public Texture2D CreateTexture(int atlasIndex, string name)
        {
            var src = Atlases[atlasIndex];
            int size = AtlasSize;
            // sRGB (linear:false) so the atlas multiplies the albedo the same way GoldSrc did.
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 1
            };

            var flipped = new Color32[src.Length];
            for (int y = 0; y < size; y++)
            {
                int srcRow = y * size;
                int dstRow = (size - 1 - y) * size;
                Array.Copy(src, srcRow, flipped, dstRow, size);
            }
            tex.SetPixels32(flipped);
            tex.Apply(false, false);
            return tex;
        }

        /// <summary>UV2 for a surface point, given its raw (s,t) texture-space coordinates.</summary>
        public Vector2 GetUV2(int faceIndex, float s, float t)
        {
            if (!Enabled || faceIndex < 0 || faceIndex >= Faces.Length) return FallbackUV;
            var f = Faces[faceIndex];
            if (!f.HasLightmap) return FallbackUV;

            // Classic GLQuake mapping: half-luxel offset, 16 texture units per luxel.
            float localS = (s - f.TextureMinS + BspConst.LuxelSize * 0.5f) / (f.Width * BspConst.LuxelSize);
            float localT = (t - f.TextureMinT + BspConst.LuxelSize * 0.5f) / (f.Height * BspConst.LuxelSize);

            float px = f.RectX + localS * f.Width;
            float py = f.RectY + localT * f.Height;

            return new Vector2(px / AtlasSize, 1f - (py / AtlasSize));
        }

        public int GetAtlasIndex(int faceIndex)
        {
            if (!Enabled || faceIndex < 0 || faceIndex >= Faces.Length) return 0;
            var f = Faces[faceIndex];
            return f.HasLightmap ? f.AtlasIndex : 0;
        }
    }

    public static class BSPLightmapBaker
    {
        const int Padding = 1;          // luxel border replicated around every patch
        const int MaxPatchDimension = 128;
        const int FallbackBlock = 4;    // size of the flat block used by unlit faces

        /// <summary>Computes the texture-space extents of a face.</summary>
        public static void ComputeExtents(BspFile bsp, int faceIndex,
                                          out float minS, out float minT,
                                          out int lmWidth, out int lmHeight)
        {
            var face = bsp.Faces[faceIndex];
            var ti = bsp.TexInfos[face.TexInfoIndex];

            float loS = float.MaxValue, hiS = float.MinValue;
            float loT = float.MaxValue, hiT = float.MinValue;

            int count = face.SurfEdgeCount;
            for (int i = 0; i < count; i++)
            {
                int se = bsp.SurfEdges[face.FirstSurfEdge + i];
                int vi = se >= 0 ? bsp.Edges[se].V0 : bsp.Edges[-se].V1;
                if (vi < 0 || vi >= bsp.Vertices.Length) continue;
                Vector3 v = bsp.Vertices[vi];

                float s = v.x * ti.S.x + v.y * ti.S.y + v.z * ti.S.z + ti.SShift;
                float t = v.x * ti.T.x + v.y * ti.T.y + v.z * ti.T.z + ti.TShift;

                if (s < loS) loS = s;
                if (s > hiS) hiS = s;
                if (t < loT) loT = t;
                if (t > hiT) hiT = t;
            }

            if (loS > hiS) { loS = hiS = 0f; }
            if (loT > hiT) { loT = hiT = 0f; }

            int bminS = Mathf.FloorToInt(loS / BspConst.LuxelSize);
            int bmaxS = Mathf.CeilToInt(hiS / BspConst.LuxelSize);
            int bminT = Mathf.FloorToInt(loT / BspConst.LuxelSize);
            int bmaxT = Mathf.CeilToInt(hiT / BspConst.LuxelSize);

            minS = bminS * BspConst.LuxelSize;
            minT = bminT * BspConst.LuxelSize;
            lmWidth = Mathf.Clamp(bmaxS - bminS + 1, 1, MaxPatchDimension);
            lmHeight = Mathf.Clamp(bmaxT - bminT + 1, 1, MaxPatchDimension);
        }

        public static BspLightmapAtlasSet Build(BspFile bsp, BspImportOptions options, BspLog log)
        {
            var set = new BspLightmapAtlasSet();
            int faceCount = bsp.Faces.Length;
            set.Faces = new BspFaceLightmap[faceCount];

            byte ambient = (byte)Mathf.Clamp(Mathf.RoundToInt(options.UnlitAmbient * 255f), 0, 255);
            var ambientColor = new Color32(ambient, ambient, ambient, 255);

            bool wantLightmaps = options.BuildLightmaps && bsp.HasLighting;
            set.Enabled = true;

            if (!wantLightmaps)
            {
                if (options.BuildLightmaps) log?.Warn("BSP has no LIGHTING lump - every surface will use flat ambient.");
                // A single tiny atlas that is entirely ambient.
                set.AtlasSize = 4;
                set.Atlases.Add(Fill(4, ambientColor));
                set.FallbackUV = new Vector2(0.5f, 0.5f);
                set.UnlitFaceCount = faceCount;
                return set;
            }

            // ---- 1. measure every patch ----------------------------------------
            var order = new List<int>(faceCount);
            long totalArea = 0;
            int skippedSpecial = 0, skippedNoOffset = 0, skippedOutOfRange = 0;

            for (int i = 0; i < faceCount; i++)
            {
                var face = bsp.Faces[i];
                if (face.TexInfoIndex >= bsp.TexInfos.Length) continue;
                var ti = bsp.TexInfos[face.TexInfoIndex];

                if (ti.IsSpecial) { skippedSpecial++; continue; }
                if (face.LightmapOffset < 0) { skippedNoOffset++; continue; }

                ComputeExtents(bsp, i, out float minS, out float minT, out int w, out int h);

                long needed = (long)face.LightmapOffset + (long)w * h * 3;
                if (needed > bsp.Lighting.Length) { skippedOutOfRange++; continue; }

                set.Faces[i] = new BspFaceLightmap
                {
                    HasLightmap = true,
                    Width = w,
                    Height = h,
                    TextureMinS = minS,
                    TextureMinT = minT
                };
                totalArea += (long)(w + Padding * 2) * (h + Padding * 2);
                order.Add(i);
            }

            set.LitFaceCount = order.Count;
            set.UnlitFaceCount = faceCount - order.Count;

            if (order.Count == 0)
            {
                log?.Warn("No face carries usable lightmap data - falling back to flat ambient.");
                set.AtlasSize = 4;
                set.Atlases.Add(Fill(4, ambientColor));
                set.FallbackUV = new Vector2(0.5f, 0.5f);
                return set;
            }

            // Reserve room for the fallback block.
            totalArea += (FallbackBlock + Padding * 2) * (FallbackBlock + Padding * 2);

            // ---- 2. choose an atlas size ---------------------------------------
            int size = 64;
            while ((long)size * size < totalArea * 145L / 100L && size < options.MaxAtlasSize) size <<= 1;
            size = Mathf.Clamp(size, 64, Mathf.Max(64, options.MaxAtlasSize));
            set.AtlasSize = size;

            // ---- 3. shelf pack, tallest first -----------------------------------
            order.Sort((a, b) =>
            {
                int ha = set.Faces[a].Height, hb = set.Faces[b].Height;
                if (ha != hb) return hb.CompareTo(ha);
                return set.Faces[b].Width.CompareTo(set.Faces[a].Width);
            });

            var packer = new ShelfPacker(size);
            set.Atlases.Add(Fill(size, new Color32(0, 0, 0, 255)));

            // Fallback block goes first so it always lands in atlas 0.
            if (!packer.TryPlace(FallbackBlock + Padding * 2, FallbackBlock + Padding * 2, out int fbx, out int fby))
            {
                fbx = 0; fby = 0;
            }
            int fbInnerX = fbx + Padding, fbInnerY = fby + Padding;
            BlitSolid(set.Atlases[0], size, fbx, fby, FallbackBlock + Padding * 2, FallbackBlock + Padding * 2, ambientColor);
            set.FallbackUV = new Vector2(
                (fbInnerX + FallbackBlock * 0.5f) / size,
                1f - (fbInnerY + FallbackBlock * 0.5f) / size);

            int atlasIndex = 0;
            int placed = 0;

            for (int k = 0; k < order.Count; k++)
            {
                int faceIndex = order[k];
                var fl = set.Faces[faceIndex];
                int pw = fl.Width + Padding * 2;
                int ph = fl.Height + Padding * 2;

                if (pw > size || ph > size)
                {
                    // Should never happen (GoldSrc caps patches at 17x17) but stay safe.
                    set.Faces[faceIndex].HasLightmap = false;
                    set.LitFaceCount--;
                    set.UnlitFaceCount++;
                    continue;
                }

                if (!packer.TryPlace(pw, ph, out int px, out int py))
                {
                    atlasIndex++;
                    packer = new ShelfPacker(size);
                    set.Atlases.Add(Fill(size, new Color32(0, 0, 0, 255)));
                    packer.TryPlace(pw, ph, out px, out py);
                }

                fl.AtlasIndex = atlasIndex;
                fl.RectX = px + Padding;
                fl.RectY = py + Padding;
                set.Faces[faceIndex] = fl;

                BlitPatch(bsp, faceIndex, fl, set.Atlases[atlasIndex], size, options.LightmapExposure);
                placed++;

                if ((k & 1023) == 0)
                    log?.Step($"Lightmap atlas {atlasIndex + 1}: {k}/{order.Count}", 0.35f + 0.15f * k / order.Count);
            }

            log?.Info($"Lightmaps: {placed} patch(es) packed into {set.AtlasCount} atlas(es) of {size}x{size}. " +
                      $"{set.UnlitFaceCount} face(s) use flat ambient " +
                      $"(special={skippedSpecial}, no-offset={skippedNoOffset}, out-of-range={skippedOutOfRange}).");
            return set;
        }

        // ---------------------------------------------------------------------

        static Color32[] Fill(int size, Color32 c)
        {
            var buf = new Color32[size * size];
            for (int i = 0; i < buf.Length; i++) buf[i] = c;
            return buf;
        }

        static void BlitSolid(Color32[] atlas, int size, int x, int y, int w, int h, Color32 c)
        {
            for (int j = 0; j < h; j++)
            {
                int ay = y + j;
                if (ay < 0 || ay >= size) continue;
                int row = ay * size;
                for (int i = 0; i < w; i++)
                {
                    int ax = x + i;
                    if (ax < 0 || ax >= size) continue;
                    atlas[row + ax] = c;
                }
            }
        }

        static void BlitPatch(BspFile bsp, int faceIndex, BspFaceLightmap fl,
                              Color32[] atlas, int size, float exposure)
        {
            int w = fl.Width, h = fl.Height;
            int src = bsp.Faces[faceIndex].LightmapOffset;
            var lighting = bsp.Lighting;

            for (int y = -Padding; y < h + Padding; y++)
            {
                int sy = Mathf.Clamp(y, 0, h - 1);
                int ay = fl.RectY + y;
                if (ay < 0 || ay >= size) continue;
                int row = ay * size;

                for (int x = -Padding; x < w + Padding; x++)
                {
                    int sx = Mathf.Clamp(x, 0, w - 1);
                    int ax = fl.RectX + x;
                    if (ax < 0 || ax >= size) continue;

                    int o = src + (sy * w + sx) * 3;
                    byte r = lighting[o];
                    byte g = lighting[o + 1];
                    byte b = lighting[o + 2];

                    if (exposure != 1f)
                    {
                        r = (byte)Mathf.Clamp(Mathf.RoundToInt(r * exposure), 0, 255);
                        g = (byte)Mathf.Clamp(Mathf.RoundToInt(g * exposure), 0, 255);
                        b = (byte)Mathf.Clamp(Mathf.RoundToInt(b * exposure), 0, 255);
                    }

                    atlas[row + ax] = new Color32(r, g, b, 255);
                }
            }
        }

        /// <summary>Minimal shelf (row) packer - ideal for the many-small-rects lightmap case.</summary>
        class ShelfPacker
        {
            readonly int _size;
            int _shelfY;
            int _shelfHeight;
            int _cursorX;

            public ShelfPacker(int size) { _size = size; }

            public bool TryPlace(int w, int h, out int x, out int y)
            {
                if (w > _size || h > _size) { x = y = 0; return false; }

                if (_cursorX + w > _size)
                {
                    _shelfY += _shelfHeight;
                    _shelfHeight = 0;
                    _cursorX = 0;
                }

                if (_shelfY + h > _size) { x = y = 0; return false; }

                x = _cursorX;
                y = _shelfY;
                _cursorX += w;
                if (h > _shelfHeight) _shelfHeight = h;
                return true;
            }
        }
    }
}
