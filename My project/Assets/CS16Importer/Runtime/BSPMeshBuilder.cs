// -----------------------------------------------------------------------------
//  CS16Importer - BSPMeshBuilder.cs
//  Turns BSP faces into Unity meshes (one visual mesh with per texture submeshes
//  plus one collision mesh, per BSP model). Runtime-safe.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CS16Importer
{
    /// <summary>Identifies a submesh: one texture rendered against one lightmap atlas.</summary>
    public struct BspSubmeshKey : IEquatable<BspSubmeshKey>
    {
        public int TextureIndex;
        public int AtlasIndex;

        public BspSubmeshKey(int textureIndex, int atlasIndex)
        {
            TextureIndex = textureIndex;
            AtlasIndex = atlasIndex;
        }

        public bool Equals(BspSubmeshKey other)
            => TextureIndex == other.TextureIndex && AtlasIndex == other.AtlasIndex;

        public override bool Equals(object obj) => obj is BspSubmeshKey k && Equals(k);
        public override int GetHashCode() => (TextureIndex * 397) ^ AtlasIndex;
        public override string ToString() => $"tex{TextureIndex}_lm{AtlasIndex}";
    }

    public class BspBuiltModel
    {
        public int ModelIndex;
        public Mesh VisualMesh;
        public Mesh CollisionMesh;
        /// <summary>Aligned with VisualMesh.subMeshCount.</summary>
        public List<BspSubmeshKey> Submeshes = new List<BspSubmeshKey>();
        public Bounds Bounds;
        /// <summary>The BSP model's own mins/maxs converted to Unity space (always valid).</summary>
        public Bounds SourceBounds;
        public int VisibleFaces;
        public int SolidFaces;
        public int Triangles;
        /// <summary>Model origin in Unity space (only non-zero for origin-brush entities).</summary>
        public Vector3 LocalOffsetApplied;

        public bool HasVisual => VisualMesh != null && Submeshes.Count > 0;
        public bool HasCollision => CollisionMesh != null;
    }

    public class BspBuildResult
    {
        public BspFile Bsp;
        public BspImportOptions Options;
        public BspTextureLibrary Textures;
        public BspLightmapAtlasSet Lightmaps;
        public List<BspEntity> Entities = new List<BspEntity>();
        public List<string> WadList = new List<string>();
        public string SkyName = string.Empty;

        /// <summary>Indexed by BSP model index; entries may be null when a model was not needed.</summary>
        public BspBuiltModel[] Models = Array.Empty<BspBuiltModel>();

        public int TotalVertices;
        public int TotalTriangles;

        /// <summary>Every distinct submesh key produced by the build (material list source).</summary>
        public readonly List<BspSubmeshKey> AllSubmeshKeys = new List<BspSubmeshKey>();

        public BspBuiltModel WorldModel => Models.Length > 0 ? Models[0] : null;
    }

    public static class BSPMeshBuilder
    {
        /// <summary>Brush entity classes that ZHLT compiles relative to an origin brush.</summary>
        static readonly HashSet<string> OriginBrushClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "func_rotating", "func_door_rotating", "func_train", "func_tracktrain",
            "func_pendulum", "func_rot_button", "momentary_rot_button", "func_platrot",
            "func_guntarget", "func_vehicle", "func_tank", "func_tankmortar",
            "func_tanklaser", "func_tankrocket", "func_trackautochange", "func_trackchange"
        };

        // =====================================================================
        //  Full pipeline
        // =====================================================================
        public static BspBuildResult Build(BspFile bsp, BspImportOptions options, BspLog log)
        {
            if (bsp == null) throw new BspException("BSP file is null.");
            options = options ?? new BspImportOptions();

            var result = new BspBuildResult { Bsp = bsp, Options = options };

            log?.Step("Entity listesi okunuyor", 0.10f);
            result.Entities = BSPEntityParser.Parse(bsp.EntitiesText, log);
            result.WadList = BSPEntityParser.GetWadList(result.Entities, log);
            result.SkyName = BSPEntityParser.GetSkyName(result.Entities);

            log?.Step("Texture'lar cozuluyor", 0.20f);
            result.Textures = BspTextureLibrary.Build(bsp, result.WadList, options.WadSearchDirectories, log);

            log?.Step("Lightmap atlasi olusturuluyor", 0.35f);
            result.Lightmaps = BSPLightmapBaker.Build(bsp, options, log);

            log?.Step("Mesh olusturuluyor", 0.55f);
            BuildModels(result, log);

            log?.Info($"Mesh: {result.TotalVertices} vertex, {result.TotalTriangles} ucgen, " +
                      $"{result.AllSubmeshKeys.Count} material slot.");
            return result;
        }

        // =====================================================================
        //  Model selection + build
        // =====================================================================
        static void BuildModels(BspBuildResult result, BspLog log)
        {
            var bsp = result.Bsp;
            int modelCount = bsp.Models.Length;
            result.Models = new BspBuiltModel[modelCount];

            var wanted = new HashSet<int> { 0 };
            if (result.Options.CreateBrushEntities)
            {
                foreach (var e in result.Entities)
                {
                    int m = e.BrushModelIndex;
                    if (m > 0 && m < modelCount) wanted.Add(m);
                }
            }

            var keySet = new HashSet<BspSubmeshKey>();
            int done = 0;

            foreach (int mi in wanted)
            {
                result.Models[mi] = BuildModel(result, mi, log);
                var bm = result.Models[mi];
                if (bm != null)
                {
                    result.TotalVertices += bm.VisualMesh != null ? bm.VisualMesh.vertexCount : 0;
                    result.TotalTriangles += bm.Triangles;
                    foreach (var k in bm.Submeshes)
                        if (keySet.Add(k)) result.AllSubmeshKeys.Add(k);
                }
                done++;
                log?.Step($"Mesh {done}/{wanted.Count}", 0.55f + 0.25f * done / Mathf.Max(1, wanted.Count));
            }
        }

        public static BspBuiltModel BuildModel(BspBuildResult result, int modelIndex, BspLog log)
        {
            var bsp = result.Bsp;
            if (modelIndex < 0 || modelIndex >= bsp.Models.Length) return null;

            var model = bsp.Models[modelIndex];
            var built = new BspBuiltModel { ModelIndex = modelIndex };

            {
                Vector3 lo = BspSpace.PointToUnity(model.Mins, result.Options.Scale);
                Vector3 hi = BspSpace.PointToUnity(model.Maxs, result.Options.Scale);
                var b = new Bounds();
                b.SetMinMax(Vector3.Min(lo, hi), Vector3.Max(lo, hi));
                built.SourceBounds = b;
                built.Bounds = b;
            }

            int first = model.FirstFace;
            int count = model.FaceCount;
            if (first < 0 || count <= 0 || first + count > bsp.Faces.Length)
            {
                if (count != 0)
                    log?.Warn($"Model {modelIndex} references faces [{first}..{first + count}) which are out of range.");
                return built;
            }

            float scale = result.Options.Scale;
            var lib = result.Textures;
            var lm = result.Lightmaps;

            // Visual buffers
            var vPos = new List<Vector3>(count * 6);
            var vNrm = new List<Vector3>(count * 6);
            var vUv0 = new List<Vector2>(count * 6);
            var vUv1 = new List<Vector2>(count * 6);
            var tris = new Dictionary<BspSubmeshKey, List<int>>();

            // Collision buffers
            var cPos = new List<Vector3>(count * 6);
            var cTri = new List<int>(count * 12);

            var poly = new List<Vector3>(32);      // raw BSP-space polygon
            var polyUnity = new List<Vector3>(32); // converted

            int skippedBad = 0, skippedDegenerate = 0;

            for (int f = 0; f < count; f++)
            {
                int fi = first + f;
                var face = bsp.Faces[fi];

                if (face.TexInfoIndex >= bsp.TexInfos.Length) { skippedBad++; continue; }
                long lastEdge = (long)face.FirstSurfEdge + face.SurfEdgeCount;
                if (face.FirstSurfEdge < 0 || lastEdge > bsp.SurfEdges.Length) { skippedBad++; continue; }
                if (face.SurfEdgeCount < 3) { skippedDegenerate++; continue; }

                var ti = bsp.TexInfos[face.TexInfoIndex];
                int texIndex = (int)ti.MipTexIndex;
                var tex = lib.Get(texIndex);
                var kind = tex != null ? tex.Kind : BspSurfaceKind.Normal;
                if (ti.IsSpecial && kind == BspSurfaceKind.Normal) kind = BspSurfaceKind.Sky;

                if (kind == BspSurfaceKind.Origin) continue;

                // ---- gather polygon -----------------------------------------
                poly.Clear();
                bool bad = false;
                for (int i = 0; i < face.SurfEdgeCount; i++)
                {
                    int se = bsp.SurfEdges[face.FirstSurfEdge + i];
                    int ei = se >= 0 ? se : -se;
                    if (ei < 0 || ei >= bsp.Edges.Length) { bad = true; break; }
                    int vi = se >= 0 ? bsp.Edges[ei].V0 : bsp.Edges[ei].V1;
                    if (vi < 0 || vi >= bsp.Vertices.Length) { bad = true; break; }
                    poly.Add(bsp.Vertices[vi]);
                }
                if (bad) { skippedBad++; continue; }

                // Drop duplicate consecutive points.
                RemoveDuplicates(poly);
                if (poly.Count < 3) { skippedDegenerate++; continue; }

                // ---- normal --------------------------------------------------
                Vector3 nBsp = Vector3.zero;
                if (face.PlaneIndex < bsp.Planes.Length)
                {
                    nBsp = bsp.Planes[face.PlaneIndex].Normal;
                    if (face.PlaneSide != 0) nBsp = -nBsp;
                }
                Vector3 normal = BspSpace.DirToUnity(nBsp);
                if (normal.sqrMagnitude < 1e-8f) normal = Vector3.up; else normal.Normalize();

                polyUnity.Clear();
                for (int i = 0; i < poly.Count; i++)
                    polyUnity.Add(BspSpace.PointToUnity(poly[i], scale));

                // Fan winding: keep it if the generated normal agrees with the plane.
                bool flip = !FanMatchesNormal(polyUnity, normal);

                bool visible = BspTextureRules.IsVisible(kind);
                bool solid = BspTextureRules.IsSolid(kind);

                // aaatrigger only ever appears on brush entities, where the geometry IS the
                // trigger volume. Keep it out of the world model, keep it in entity models.
                if (!solid && kind == BspSurfaceKind.Trigger && modelIndex > 0) solid = true;

                // ---- collision ------------------------------------------------
                if (solid)
                {
                    int baseIndex = cPos.Count;
                    for (int i = 0; i < polyUnity.Count; i++) cPos.Add(polyUnity[i]);
                    AppendFan(cTri, baseIndex, polyUnity.Count, flip);
                    built.SolidFaces++;
                }

                // ---- visual ---------------------------------------------------
                if (visible && tex != null)
                {
                    int atlas = lm.GetAtlasIndex(fi);
                    var key = new BspSubmeshKey(texIndex, atlas);
                    if (!tris.TryGetValue(key, out var list))
                    {
                        list = new List<int>(64);
                        tris[key] = list;
                    }

                    float texW = tex.SourceWidth > 0 ? tex.SourceWidth : Mathf.Max(1, tex.Width);
                    float texH = tex.SourceHeight > 0 ? tex.SourceHeight : Mathf.Max(1, tex.Height);

                    int baseIndex = vPos.Count;
                    for (int i = 0; i < poly.Count; i++)
                    {
                        Vector3 v = poly[i];
                        float s = v.x * ti.S.x + v.y * ti.S.y + v.z * ti.S.z + ti.SShift;
                        float t = v.x * ti.T.x + v.y * ti.T.y + v.z * ti.T.z + ti.TShift;

                        vPos.Add(polyUnity[i]);
                        vNrm.Add(normal);
                        vUv0.Add(new Vector2(s / texW, -t / texH));
                        vUv1.Add(lm.GetUV2(fi, s, t));
                    }
                    AppendFan(list, baseIndex, poly.Count, flip);
                    built.VisibleFaces++;
                    built.Triangles += poly.Count - 2;
                }
            }

            if (skippedBad > 0) log?.Warn($"Model {modelIndex}: {skippedBad} face(s) skipped (corrupt indices).");
            if (skippedDegenerate > 0) log?.Info($"Model {modelIndex}: {skippedDegenerate} degenerate face(s) skipped.");

            // ---- build the visual mesh ------------------------------------------
            if (vPos.Count > 0 && tris.Count > 0)
            {
                var mesh = new Mesh
                {
                    name = $"{bsp.MapName}_model{modelIndex}",
                    indexFormat = IndexFormat.UInt32
                };
                mesh.SetVertices(vPos);
                mesh.SetNormals(vNrm);
                mesh.SetUVs(0, vUv0);
                mesh.SetUVs(1, vUv1);

                // Deterministic submesh order.
                var keys = new List<BspSubmeshKey>(tris.Keys);
                keys.Sort((a, b) =>
                {
                    if (a.AtlasIndex != b.AtlasIndex) return a.AtlasIndex.CompareTo(b.AtlasIndex);
                    return a.TextureIndex.CompareTo(b.TextureIndex);
                });

                mesh.subMeshCount = keys.Count;
                for (int i = 0; i < keys.Count; i++)
                    mesh.SetTriangles(tris[keys[i]], i, false);

                mesh.RecalculateBounds();
                built.VisualMesh = mesh;
                built.Submeshes = keys;
                built.Bounds = mesh.bounds;
            }

            // ---- build the collision mesh ---------------------------------------
            if (cPos.Count > 0 && cTri.Count > 0)
            {
                var col = new Mesh
                {
                    name = $"{bsp.MapName}_model{modelIndex}_collision",
                    indexFormat = IndexFormat.UInt32
                };
                col.SetVertices(cPos);
                col.SetTriangles(cTri, 0, false);
                col.RecalculateBounds();
                built.CollisionMesh = col;
                if (built.VisualMesh == null) built.Bounds = col.bounds;
            }

            if (built.VisualMesh == null && built.CollisionMesh == null)
                built.Bounds = built.SourceBounds;

            return built;
        }

        // =====================================================================
        //  Helpers
        // =====================================================================

        static void RemoveDuplicates(List<Vector3> poly)
        {
            const float epsSqr = 1e-6f;
            for (int i = poly.Count - 1; i >= 0; i--)
            {
                int prev = (i - 1 + poly.Count) % poly.Count;
                if (poly.Count <= 3) break;
                if ((poly[i] - poly[prev]).sqrMagnitude < epsSqr) poly.RemoveAt(i);
            }
        }

        /// <summary>
        /// Unity is left handed and the GoldSrc -> Unity axis swap mirrors the space,
        /// so instead of guessing we compare the fan's generated normal with the plane normal.
        /// </summary>
        static bool FanMatchesNormal(List<Vector3> polyUnity, Vector3 normal)
        {
            Vector3 acc = Vector3.zero;
            Vector3 a = polyUnity[0];
            for (int i = 1; i + 1 < polyUnity.Count; i++)
            {
                Vector3 b = polyUnity[i];
                Vector3 c = polyUnity[i + 1];
                acc += Vector3.Cross(b - a, c - a);
            }
            if (acc.sqrMagnitude < 1e-12f) return true;
            return Vector3.Dot(acc, normal) >= 0f;
        }

        static void AppendFan(List<int> target, int baseIndex, int vertexCount, bool flip)
        {
            for (int i = 1; i + 1 < vertexCount; i++)
            {
                if (flip)
                {
                    target.Add(baseIndex);
                    target.Add(baseIndex + i + 1);
                    target.Add(baseIndex + i);
                }
                else
                {
                    target.Add(baseIndex);
                    target.Add(baseIndex + i);
                    target.Add(baseIndex + i + 1);
                }
            }
        }

        /// <summary>
        /// Decides whether a brush entity's geometry is stored relative to its "origin"
        /// key (ZHLT origin-brush entities) or already in world space.
        /// </summary>
        public static Vector3 GetBrushEntityOffset(BspFile bsp, BspEntity entity, float scale, BspLog log)
        {
            int mi = entity.BrushModelIndex;
            if (mi <= 0 || mi >= bsp.Models.Length) return Vector3.zero;
            if (!entity.Has("origin")) return Vector3.zero;

            Vector3 originBsp = entity.Origin;
            if (originBsp.sqrMagnitude < 1e-4f) return Vector3.zero;

            var model = bsp.Models[mi];
            Vector3 center = (model.Mins + model.Maxs) * 0.5f;

            bool byClass = OriginBrushClasses.Contains(entity.ClassName ?? string.Empty);
            // If the model bbox sits around zero while the entity origin does not,
            // the compiler clearly made the geometry origin relative.
            bool byGeometry = center.magnitude < originBsp.magnitude * 0.5f && originBsp.magnitude > 32f;

            if (!byClass && !byGeometry) return Vector3.zero;

            return BspSpace.PointToUnity(originBsp, scale);
        }
    }
}
