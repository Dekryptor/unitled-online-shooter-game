// -----------------------------------------------------------------------------
//  CS16Importer - GoldSrc (Half-Life / Counter-Strike 1.6) BSP v30 importer
//  BSPStructures.cs : binary layout definitions + shared runtime types
//  Runtime-safe: contains no UnityEditor dependency.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace CS16Importer
{
    /// <summary>Format wide constants for GoldSrc BSP version 30.</summary>
    public static class BspConst
    {
        public const int GoldSrcVersion = 30;
        public const int LumpCount = 15;

        /// <summary>GoldSrc bakes one lightmap luxel every 16 texture units.</summary>
        public const int LuxelSize = 16;

        public const int MaxLightStyles = 4;
        public const byte StyleNone = 255;

        /// <summary>1 GoldSrc unit == 1 inch == 0.0254 m (one Unity unit).</summary>
        public const float InchToMeter = 0.0254f;

        public const int MipLevels = 4;
        public const int MipTexHeaderSize = 40;   // char[16] + 2 uint + 4 uint
        public const int PaletteColorCount = 256;
        public const int WadDirEntrySize = 32;
        public const byte WadTypeMipTex = 0x43;

        /// <summary>Lump 8 offset value used by faces that carry no lightmap.</summary>
        public const int NoLightmapOffset = -1;
    }

    public enum BspLumpId
    {
        Entities = 0,
        Planes = 1,
        Textures = 2,
        Vertices = 3,
        Visibility = 4,
        Nodes = 5,
        TexInfo = 6,
        Faces = 7,
        Lighting = 8,
        ClipNodes = 9,
        Leaves = 10,
        MarkSurfaces = 11,
        Edges = 12,
        SurfEdges = 13,
        Models = 14
    }

    [Flags]
    public enum BspTexFlags
    {
        None = 0,
        /// <summary>TEX_SPECIAL - sky and other surfaces that receive no lightmap.</summary>
        Special = 0x1
    }

    /// <summary>How a surface should be treated once imported into Unity.</summary>
    public enum BspSurfaceKind
    {
        /// <summary>Normal opaque, textured, lightmapped surface.</summary>
        Normal,
        /// <summary>Texture name begins with '{' - palette index 255 is see-through.</summary>
        Masked,
        /// <summary>Texture name begins with '!' or "water" - translucent liquid.</summary>
        Water,
        /// <summary>Sky brush: invisible, but still solid.</summary>
        Sky,
        /// <summary>CLIP / BEVEL - invisible, solid.</summary>
        Clip,
        /// <summary>NULL / SKIP / HINT / nodraw - invisible, kept as collision.</summary>
        Invisible,
        /// <summary>ORIGIN brush - discarded entirely (it is only a pivot marker).</summary>
        Origin,
        /// <summary>AAATRIGGER - invisible, only solid when the parent entity is solid.</summary>
        Trigger
    }

    /// <summary>Thrown for malformed or unsupported BSP data.</summary>
    public class BspException : Exception
    {
        public BspException(string message) : base(message) { }
        public BspException(string message, Exception inner) : base(message, inner) { }
    }

    // -------------------------------------------------------------------------
    //  Raw on-disk structures. Pack = 1 so the declared size matches the file.
    // -------------------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BspLumpEntry
    {
        public int Offset;
        public int Length;
        public const int SizeOf = 8;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BspPlane
    {
        public Vector3 Normal;
        public float Distance;
        public int Type;
        public const int SizeOf = 20;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BspNode
    {
        public uint PlaneIndex;
        public short ChildFront;
        public short ChildBack;
        public short MinX, MinY, MinZ;
        public short MaxX, MaxY, MaxZ;
        public ushort FirstFace;
        public ushort FaceCount;
        public const int SizeOf = 24;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BspTexInfo
    {
        public Vector3 S;        // texture U axis, in world space
        public float SShift;
        public Vector3 T;        // texture V axis, in world space
        public float TShift;
        public uint MipTexIndex;
        public uint Flags;
        public const int SizeOf = 40;

        public bool IsSpecial => (Flags & (uint)BspTexFlags.Special) != 0;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BspFace
    {
        public ushort PlaneIndex;
        public ushort PlaneSide;      // != 0 -> plane normal must be flipped
        public int FirstSurfEdge;
        public ushort SurfEdgeCount;
        public ushort TexInfoIndex;
        public byte Style0, Style1, Style2, Style3;
        public int LightmapOffset;    // byte offset into the LIGHTING lump, -1 = none
        public const int SizeOf = 20;

        public int StyleCount
        {
            get
            {
                int n = 0;
                if (Style0 != BspConst.StyleNone) n++;
                if (Style1 != BspConst.StyleNone) n++;
                if (Style2 != BspConst.StyleNone) n++;
                if (Style3 != BspConst.StyleNone) n++;
                return n;
            }
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BspEdge
    {
        public ushort V0;
        public ushort V1;
        public const int SizeOf = 4;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BspLeaf
    {
        public int Contents;
        public int VisOffset;
        public short MinX, MinY, MinZ;
        public short MaxX, MaxY, MaxZ;
        public ushort FirstMarkSurface;
        public ushort MarkSurfaceCount;
        public byte Ambient0, Ambient1, Ambient2, Ambient3;
        public const int SizeOf = 28;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BspClipNode
    {
        public int PlaneIndex;
        public short ChildFront;
        public short ChildBack;
        public const int SizeOf = 8;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BspModel
    {
        public Vector3 Mins;
        public Vector3 Maxs;
        public Vector3 Origin;
        public int HeadNode0, HeadNode1, HeadNode2, HeadNode3;
        public int VisLeafCount;
        public int FirstFace;
        public int FaceCount;
        public const int SizeOf = 64;
    }

    // -------------------------------------------------------------------------
    //  Texture types
    // -------------------------------------------------------------------------

    /// <summary>A miptex directory record (either inside a BSP or inside a WAD).</summary>
    public class BspMipTexEntry
    {
        public string Name = string.Empty;
        public int Width;
        public int Height;
        public readonly uint[] MipOffsets = new uint[BspConst.MipLevels];
        /// <summary>Absolute offset of the miptex header inside its source buffer.</summary>
        public int BaseOffset;
        /// <summary>True when mip 0 pixel data lives in this buffer (embedded texture).</summary>
        public bool HasPixels => MipOffsets[0] != 0;
    }

    /// <summary>A fully decoded texture, ready to become a Texture2D.</summary>
    public class BspTexture
    {
        public string Name = string.Empty;
        public int Width = 1;
        public int Height = 1;
        /// <summary>
        /// Dimensions declared by the miptex header. UVs must always be divided by these,
        /// even when a differently sized placeholder image ended up in <see cref="Pixels"/>.
        /// </summary>
        public int SourceWidth;
        public int SourceHeight;
        /// <summary>Bottom-up (Unity order) pixels.</summary>
        public Color32[] Pixels;
        public bool HasAlpha;
        /// <summary>True when the texture could not be found and a placeholder was generated.</summary>
        public bool IsPlaceholder;
        /// <summary>Where the pixels came from ("BSP" or a wad file name).</summary>
        public string Source = "BSP";
        public BspSurfaceKind Kind = BspSurfaceKind.Normal;
    }

    /// <summary>Name based classification of GoldSrc surfaces.</summary>
    public static class BspTextureRules
    {
        static readonly HashSet<string> ClipNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "clip", "clipbevel", "clipbevelbrush", "bevel", "boundingbox", "contentwater"
        };

        static readonly HashSet<string> InvisibleNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "null", "nodraw", "skip", "hint", "black_hidden", "translucent"
        };

        public static BspSurfaceKind Classify(string rawName)
        {
            if (string.IsNullOrEmpty(rawName)) return BspSurfaceKind.Normal;
            string n = rawName.Trim();

            if (n.StartsWith("{", StringComparison.Ordinal)) return BspSurfaceKind.Masked;
            if (n.StartsWith("!", StringComparison.Ordinal)) return BspSurfaceKind.Water;
            if (n.StartsWith("water", StringComparison.OrdinalIgnoreCase)) return BspSurfaceKind.Water;
            if (n.StartsWith("laser", StringComparison.OrdinalIgnoreCase)) return BspSurfaceKind.Water;

            if (n.Equals("origin", StringComparison.OrdinalIgnoreCase)) return BspSurfaceKind.Origin;
            if (n.Equals("aaatrigger", StringComparison.OrdinalIgnoreCase)) return BspSurfaceKind.Trigger;
            if (n.StartsWith("sky", StringComparison.OrdinalIgnoreCase)) return BspSurfaceKind.Sky;
            if (ClipNames.Contains(n)) return BspSurfaceKind.Clip;
            if (InvisibleNames.Contains(n)) return BspSurfaceKind.Invisible;

            return BspSurfaceKind.Normal;
        }

        /// <summary>Should the surface produce renderable triangles?</summary>
        public static bool IsVisible(BspSurfaceKind kind)
        {
            switch (kind)
            {
                case BspSurfaceKind.Sky:
                case BspSurfaceKind.Clip:
                case BspSurfaceKind.Invisible:
                case BspSurfaceKind.Origin:
                case BspSurfaceKind.Trigger:
                    return false;
                default:
                    return true;
            }
        }

        /// <summary>Should the surface contribute to the collision mesh?</summary>
        public static bool IsSolid(BspSurfaceKind kind)
        {
            switch (kind)
            {
                case BspSurfaceKind.Origin:     // pivot marker only
                case BspSurfaceKind.Trigger:    // aaatrigger is never solid
                case BspSurfaceKind.Water:      // liquids are walk-through volumes
                    return false;
                default:
                    return true;
            }
        }

        /// <summary>A sanitised, filesystem/asset safe version of a GoldSrc texture name.</summary>
        public static string SafeAssetName(string rawName)
        {
            if (string.IsNullOrEmpty(rawName)) return "unnamed";
            var sb = new System.Text.StringBuilder(rawName.Length);
            foreach (char c in rawName)
            {
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-') sb.Append(c);
                else if (c == '{') sb.Append("mask_");
                else if (c == '!') sb.Append("water_");
                else if (c == '+') sb.Append("anim_");
                else if (c == '~') sb.Append("lit_");
                else sb.Append('_');
            }
            string s = sb.ToString();
            return string.IsNullOrEmpty(s) ? "unnamed" : s;
        }
    }

    // -------------------------------------------------------------------------
    //  Parsed file
    // -------------------------------------------------------------------------

    /// <summary>Everything read out of a .bsp file.</summary>
    public class BspFile
    {
        public string SourcePath = string.Empty;
        public string MapName = "map";
        public int Version;

        public BspLumpEntry[] Lumps = new BspLumpEntry[BspConst.LumpCount];

        public string EntitiesText = string.Empty;
        public BspPlane[] Planes = Array.Empty<BspPlane>();
        public BspMipTexEntry[] MipTextures = Array.Empty<BspMipTexEntry>();
        public Vector3[] Vertices = Array.Empty<Vector3>();
        public BspNode[] Nodes = Array.Empty<BspNode>();
        public BspTexInfo[] TexInfos = Array.Empty<BspTexInfo>();
        public BspFace[] Faces = Array.Empty<BspFace>();
        public byte[] Lighting = Array.Empty<byte>();
        public BspClipNode[] ClipNodes = Array.Empty<BspClipNode>();
        public BspLeaf[] Leaves = Array.Empty<BspLeaf>();
        public ushort[] MarkSurfaces = Array.Empty<ushort>();
        public BspEdge[] Edges = Array.Empty<BspEdge>();
        public int[] SurfEdges = Array.Empty<int>();
        public BspModel[] Models = Array.Empty<BspModel>();

        /// <summary>Raw bytes of the TEXTURES lump; kept so embedded pixels can be decoded lazily.</summary>
        public byte[] TextureLumpData = Array.Empty<byte>();

        public bool HasLighting => Lighting != null && Lighting.Length > 0;
    }

    // -------------------------------------------------------------------------
    //  Coordinate helpers
    // -------------------------------------------------------------------------

    public static class BspSpace
    {
        /// <summary>GoldSrc (X fwd, Y left, Z up, inches) -> Unity (X, Y up, Z, metres).</summary>
        public static Vector3 PointToUnity(Vector3 bsp, float scale)
        {
            return new Vector3(bsp.x * scale, bsp.z * scale, bsp.y * scale);
        }

        /// <summary>Direction / normal conversion (no scaling).</summary>
        public static Vector3 DirToUnity(Vector3 bsp)
        {
            return new Vector3(bsp.x, bsp.z, bsp.y);
        }

        /// <summary>GoldSrc "angles" (pitch yaw roll) -> Unity rotation.</summary>
        public static Quaternion AnglesToUnity(Vector3 pitchYawRoll)
        {
            float pitch = pitchYawRoll.x;
            float yaw = pitchYawRoll.y;
            float roll = pitchYawRoll.z;
            return Quaternion.Euler(-pitch, 90f - yaw, roll);
        }

        /// <summary>GoldSrc yaw only -> Unity rotation.</summary>
        public static Quaternion YawToUnity(float yaw)
        {
            return Quaternion.Euler(0f, 90f - yaw, 0f);
        }
    }

    // -------------------------------------------------------------------------
    //  Import options + logging
    // -------------------------------------------------------------------------

    [Serializable]
    public class BspImportOptions
    {
        [Tooltip("GoldSrc units to Unity units. 0.0254 = 1 inch -> 1 metre (real scale). " +
                 "1.0 keeps Source units 1:1 so CS:GO movement constants apply unconverted.")]
        public float Scale = BspConst.InchToMeter;

        [Tooltip("Bhop = timed run map (start/finish/checkpoint zones apply). " +
                 "Normal = plain arena, no run timing.")]
        public BspMapKind MapKind = BspMapKind.Bhop;

        [Tooltip("Ignore MapKind and infer it from the map name prefix (bhop_, surf_, kz_ ...).")]
        public bool AutoDetectMapKind = true;

        /// <summary>Effective kind for a given map: the guess when auto-detect is on, else the explicit choice.</summary>
        public BspMapKind ResolveMapKind(string mapNameOrPath)
        {
            return AutoDetectMapKind ? BspMapKindUtil.Guess(mapNameOrPath) : MapKind;
        }

        [Tooltip("Read the LIGHTING lump and bake it into lightmap atlases.")]
        public bool BuildLightmaps = true;

        [Tooltip("Maximum size of a single lightmap atlas texture.")]
        public int MaxAtlasSize = 4096;

        [Tooltip("Multiplier applied to luxels while baking (1 = raw GoldSrc values).")]
        public float LightmapExposure = 1f;

        [Tooltip("_LightmapScale written into generated materials (GoldSrc renders overbright x2).")]
        public float LightmapShaderScale = 2f;

        [Tooltip("Grey level used for surfaces that carry no lightmap (0..1).")]
        public float UnlitAmbient = 0.5f;

        [Tooltip("Create Unity Light objects from light / light_spot / light_environment.")]
        public bool CreateLights = true;

        [Tooltip("Hard cap on generated Light components (GoldSrc maps can hold thousands).")]
        public int MaxLights = 400;

        public float LightIntensityScale = 1.5f;
        public float LightRangeScale = 2f;

        [Tooltip("Add MeshCollider components built from all solid surfaces.")]
        public bool CreateColliders = true;

        [Tooltip("Import brush entities (func_wall, func_illusionary, trigger_*, ...).")]
        public bool CreateBrushEntities = true;

        [Tooltip("Create trigger volumes for trigger_* / func_ladder brush entities.")]
        public bool CreateTriggers = true;

        [Tooltip("Build a 6-sided skybox material from gfx/env/<skyname>*.tga when available.")]
        public bool CreateSkybox = true;

        [Tooltip("What to use when the map names no sky, or its gfx/env files are missing. " +
                 "Gradient keeps maps off Unity's stock procedural sky.")]
        public BspSkyFallback SkyFallback = BspSkyFallback.Gradient;

        [Tooltip("Extra folders that are searched for .wad files.")]
        public List<string> WadSearchDirectories = new List<string>();

        public BspImportOptions Clone()
        {
            var c = (BspImportOptions)MemberwiseClone();
            c.WadSearchDirectories = new List<string>(WadSearchDirectories ?? new List<string>());
            return c;
        }
    }

    /// <summary>Collects human readable progress for the editor window / console.</summary>
    public class BspLog
    {
        public readonly List<string> Lines = new List<string>();
        public Action<string, float> Progress;
        public bool EchoToConsole = false;

        public void Info(string msg)
        {
            Lines.Add(msg);
            if (EchoToConsole) Debug.Log("[CS16Importer] " + msg);
        }

        public void Warn(string msg)
        {
            Lines.Add("WARN: " + msg);
            if (EchoToConsole) Debug.LogWarning("[CS16Importer] " + msg);
        }

        public void Error(string msg)
        {
            Lines.Add("ERROR: " + msg);
            if (EchoToConsole) Debug.LogError("[CS16Importer] " + msg);
        }

        public void Step(string label, float t)
        {
            Progress?.Invoke(label, Mathf.Clamp01(t));
        }

        public override string ToString() => string.Join("\n", Lines);
    }
}
