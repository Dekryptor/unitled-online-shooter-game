using System.Collections.Generic;
using UnityEngine;

namespace CS16Importer
{
    /// <summary>Root marker holding import statistics for an imported map.</summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("CS 1.6 Importer/Map Root")]
    public class BSPMapRoot : MonoBehaviour
    {
        public string MapName;
        public string SourcePath;
        public float ImportScale = BspConst.InchToMeter;
        public BspMapKind MapKind = BspMapKind.Bhop;
        public string SkyName;

        public int FaceCount;
        public int TriangleCount;
        public int TextureCount;
        public int MissingTextureCount;
        public int EntityCount;
        public int LightCount;
        public int SpawnPointCount;
        public int BrushEntityCount;
        public int LightmapAtlasCount;

        public List<string> WadFiles = new List<string>();
        public List<string> MissingTextures = new List<string>();
    }
}
