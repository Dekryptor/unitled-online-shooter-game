// -----------------------------------------------------------------------------
//  CS16Importer - BSPSceneAssembler.cs
//  Builds the Unity GameObject hierarchy from a BspBuildResult.
//  Runtime-safe: materials are supplied by the caller through a delegate.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CS16Importer
{
    public class BspAssembledMap
    {
        public GameObject Root;
        public GameObject GeometryRoot;
        public GameObject LightsRoot;
        public GameObject SpawnRoot;
        public GameObject TriggerRoot;
        public GameObject EntityRoot;
        public GameObject WorldGeometry;

        public readonly List<BSPSpawnPoint> SpawnPoints = new List<BSPSpawnPoint>();
        public readonly List<Light> Lights = new List<Light>();
        public readonly List<GameObject> BrushEntities = new List<GameObject>();
        public readonly List<BSPTeleport> Teleports = new List<BSPTeleport>();
        public readonly List<BSPCheckpoint> Checkpoints = new List<BSPCheckpoint>();
        public Light SunLight;
    }

    public static class BSPSceneAssembler
    {
        public const string SpawnPointTag = "SpawnPoint";

        public static BspAssembledMap Assemble(BspBuildResult r,
                                               Func<BspSubmeshKey, Material> materialFor,
                                               BspLog log = null)
        {
            if (r == null) throw new BspException("Build result is null.");
            var map = new BspAssembledMap();
            var opt = r.Options;

            map.Root = new GameObject("CS16_" + r.Bsp.MapName);
            var rootInfo = map.Root.AddComponent<BSPMapRoot>();
            rootInfo.MapName = r.Bsp.MapName;
            rootInfo.SourcePath = r.Bsp.SourcePath;
            rootInfo.ImportScale = opt.Scale;
            rootInfo.MapKind = opt.ResolveMapKind(r.Bsp.MapName);
            rootInfo.SkyName = r.SkyName;
            rootInfo.FaceCount = r.Bsp.Faces.Length;
            rootInfo.TriangleCount = r.TotalTriangles;
            rootInfo.TextureCount = r.Textures != null ? r.Textures.Textures.Length : 0;
            rootInfo.MissingTextureCount = r.Textures != null ? r.Textures.MissingCount : 0;
            rootInfo.EntityCount = r.Entities.Count;
            rootInfo.LightmapAtlasCount = r.Lightmaps != null ? r.Lightmaps.AtlasCount : 0;
            if (r.Textures != null)
            {
                rootInfo.WadFiles.AddRange(r.Textures.UsedWads);
                rootInfo.MissingTextures.AddRange(r.Textures.MissingNames);
            }

            map.GeometryRoot = NewChild(map.Root, "Geometry");
            map.LightsRoot = NewChild(map.Root, "Lights");
            map.SpawnRoot = NewChild(map.Root, "SpawnPoints");
            map.TriggerRoot = NewChild(map.Root, "Triggers");
            map.EntityRoot = NewChild(map.Root, "Entities");

            // ---- world geometry (model 0) --------------------------------------
            var world = r.Models.Length > 0 ? r.Models[0] : null;
            if (world != null)
            {
                map.WorldGeometry = NewChild(map.GeometryRoot, "World");
                ApplyModel(map.WorldGeometry, world, materialFor, opt.CreateColliders, false, log);
            }
            else
            {
                log?.Error("Model 0 (worldspawn geometry) could not be built.");
            }

            // ---- brush entities -------------------------------------------------
            var brushRoot = NewChild(map.GeometryRoot, "BrushEntities");
            var destinationsByName = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
            var teleportsPending = new List<BSPTeleport>();
            int checkpointOrder = 0;

            // ---- lights: pick the brightest ones when the map exceeds the cap ---
            var lightEntities = new List<BspEntity>();
            foreach (var e in r.Entities)
                if (BSPEntityParser.GetRole(e) == BspEntityRole.Light) lightEntities.Add(e);

            if (opt.CreateLights && lightEntities.Count > opt.MaxLights)
            {
                lightEntities.Sort((a, b) =>
                {
                    BSPEntityParser.ReadLightValues(a, out _, out float ba);
                    BSPEntityParser.ReadLightValues(b, out _, out float bb);
                    return bb.CompareTo(ba);
                });
                log?.Warn($"Map defines {lightEntities.Count} lights; only the {opt.MaxLights} brightest are created " +
                          $"(geometry is lit by the baked lightmap anyway).");
                lightEntities.RemoveRange(opt.MaxLights, lightEntities.Count - opt.MaxLights);
            }
            var lightSet = new HashSet<BspEntity>(lightEntities);

            int spawnOrder = 0;

            foreach (var e in r.Entities)
            {
                var role = BSPEntityParser.GetRole(e);
                if (role == BspEntityRole.WorldSpawn) continue;

                switch (role)
                {
                    case BspEntityRole.Light:
                        if (opt.CreateLights && lightSet.Contains(e))
                        {
                            var l = CreateLight(map, e, opt);
                            if (l != null)
                            {
                                map.Lights.Add(l);
                                if (l.type == LightType.Directional && map.SunLight == null) map.SunLight = l;
                            }
                        }
                        break;

                    case BspEntityRole.SpawnPoint:
                        {
                            var go = NewChild(map.SpawnRoot, SpawnName(e, spawnOrder));
                            go.transform.SetPositionAndRotation(
                                BspSpace.PointToUnity(e.Origin, opt.Scale), e.GetRotation());
                            var sp = go.AddComponent<BSPSpawnPoint>();
                            sp.Team = TeamOf(e.ClassName);
                            sp.SourceClassName = e.ClassName;
                            sp.Order = spawnOrder++;
                            go.AddComponent<BSPEntityInfo>().Fill(e);
                            TrySetTag(go, SpawnPointTag);
                            map.SpawnPoints.Add(sp);
                            break;
                        }

                    case BspEntityRole.TeleportDestination:
                        {
                            var go = NewChild(map.EntityRoot, Sanitize(e.ClassName) + "_" + e.Index);
                            go.transform.SetPositionAndRotation(
                                BspSpace.PointToUnity(e.Origin, opt.Scale), e.GetRotation());
                            var d = go.AddComponent<BSPTeleportDestination>();
                            d.DestinationName = e.TargetName;
                            go.AddComponent<BSPEntityInfo>().Fill(e);
                            if (!string.IsNullOrEmpty(e.TargetName)) destinationsByName[e.TargetName] = go.transform;
                            break;
                        }

                    case BspEntityRole.BrushSolid:
                    case BspEntityRole.BrushIllusionary:
                    case BspEntityRole.BrushTrigger:
                        {
                            if (!opt.CreateBrushEntities) break;
                            int mi = e.BrushModelIndex;
                            if (mi <= 0 || mi >= r.Models.Length || r.Models[mi] == null) break;
                            var bm = r.Models[mi];

                            bool isTrigger = role == BspEntityRole.BrushTrigger;
                            GameObject parent = isTrigger ? map.TriggerRoot : brushRoot;
                            var go = NewChild(parent, Sanitize(e.ClassName) + "_" + e.Index);
                            go.transform.position = BSPMeshBuilder.GetBrushEntityOffset(r.Bsp, e, opt.Scale, log);

                            bool wantCollider = opt.CreateColliders && role == BspEntityRole.BrushSolid;
                            // trigger_* is never drawn in GoldSrc, but func_water / func_ladder /
                            // func_buyzone brushes are (buyzone uses aaatrigger, so it stays empty).
                            bool renderIt = !isTrigger ||
                                            !(e.ClassName ?? string.Empty).StartsWith("trigger_", StringComparison.OrdinalIgnoreCase);

                            ApplyModel(go, bm, materialFor, wantCollider, !renderIt, log);
                            go.AddComponent<BSPEntityInfo>().Fill(e);
                            map.BrushEntities.Add(go);

                            if (isTrigger && opt.CreateTriggers)
                            {
                                var col = BSPColliderBuilder.AddTriggerVolume(go, bm, false, log);
                                if (col != null) AttachTriggerBehaviour(go, e, ref checkpointOrder, map, teleportsPending);
                            }
                            break;
                        }

                    default:
                        {
                            var go = NewChild(map.EntityRoot, Sanitize(e.ClassName) + "_" + e.Index);
                            go.transform.SetPositionAndRotation(
                                BspSpace.PointToUnity(e.Origin, opt.Scale), e.GetRotation());
                            go.AddComponent<BSPEntityInfo>().Fill(e);
                            break;
                        }
                }
            }

            // ---- resolve teleport links ----------------------------------------
            int linked = 0;
            foreach (var tp in teleportsPending)
            {
                if (!string.IsNullOrEmpty(tp.TargetName) &&
                    destinationsByName.TryGetValue(tp.TargetName, out var dest))
                {
                    tp.Destination = dest;
                    linked++;
                }
            }
            if (teleportsPending.Count > 0)
                log?.Info($"Teleports: {linked}/{teleportsPending.Count} linked to a destination.");

            rootInfo.LightCount = map.Lights.Count;
            rootInfo.SpawnPointCount = map.SpawnPoints.Count;
            rootInfo.BrushEntityCount = map.BrushEntities.Count;

            log?.Info($"Hierarchy: {map.BrushEntities.Count} brush entity, {map.Lights.Count} light, " +
                      $"{map.SpawnPoints.Count} spawn point, {map.Teleports.Count} teleport, " +
                      $"{map.Checkpoints.Count} checkpoint.");
            return map;
        }

        // =====================================================================

        static void AttachTriggerBehaviour(GameObject go, BspEntity e, ref int checkpointOrder,
                                           BspAssembledMap map, List<BSPTeleport> teleportsPending)
        {
            string c = e.ClassName ?? string.Empty;

            if (c.Equals("trigger_teleport", StringComparison.OrdinalIgnoreCase))
            {
                var tp = go.AddComponent<BSPTeleport>();
                tp.TargetName = e.Target;
                teleportsPending.Add(tp);
                map.Teleports.Add(tp);
                return;
            }

            var vol = go.AddComponent<BSPTriggerVolume>();
            vol.ClassName = c;
            vol.TargetName = e.TargetName;
            vol.Target = e.Target;
            vol.FireOnce = c.Equals("trigger_once", StringComparison.OrdinalIgnoreCase);

            if (c.Equals("trigger_multiple", StringComparison.OrdinalIgnoreCase) ||
                c.Equals("trigger_once", StringComparison.OrdinalIgnoreCase))
            {
                var cp = go.AddComponent<BSPCheckpoint>();
                cp.Order = checkpointOrder++;
                cp.TargetName = e.TargetName;
                map.Checkpoints.Add(cp);
            }
        }

        static void ApplyModel(GameObject go, BspBuiltModel model,
                               Func<BspSubmeshKey, Material> materialFor,
                               bool addCollider, bool invisible, BspLog log)
        {
            if (model.HasVisual && !invisible && materialFor != null)
            {
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = model.VisualMesh;

                var mr = go.AddComponent<MeshRenderer>();
                var mats = new Material[model.Submeshes.Count];
                for (int i = 0; i < model.Submeshes.Count; i++) mats[i] = materialFor(model.Submeshes[i]);
                mr.sharedMaterials = mats;

                // The map already carries baked GoldSrc lighting, so keep Unity's
                // realtime/GI contribution out of it.
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                mr.receiveShadows = false;
                mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                mr.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            }

            if (addCollider) BSPColliderBuilder.AddSolidCollider(go, model, log);
        }

        static Light CreateLight(BspAssembledMap map, BspEntity e, BspImportOptions opt)
        {
            BSPEntityParser.ReadLightValues(e, out Color color, out float brightness);

            var go = NewChild(map.LightsRoot, Sanitize(e.ClassName) + "_" + e.Index);
            go.transform.SetPositionAndRotation(BspSpace.PointToUnity(e.Origin, opt.Scale), e.GetRotation());

            var l = go.AddComponent<Light>();
            l.color = color;
            l.intensity = Mathf.Max(0.01f, brightness / 255f * opt.LightIntensityScale);
            l.range = Mathf.Max(0.5f, brightness * opt.Scale * opt.LightRangeScale);
            l.shadows = LightShadows.None;   // GoldSrc shadows are already in the lightmap
            l.renderMode = LightRenderMode.Auto;

            string c = e.ClassName ?? string.Empty;
            if (c.Equals("light_environment", StringComparison.OrdinalIgnoreCase))
            {
                l.type = LightType.Directional;
                float pitch = e.Has("pitch") ? e.GetFloat("pitch", -90f) : PitchFromAngles(e, -90f);
                float yaw = YawOf(e, 0f);
                go.transform.rotation = Quaternion.Euler(-pitch, 90f - yaw, 0f);
                l.intensity = Mathf.Clamp(brightness / 255f * opt.LightIntensityScale, 0.05f, 4f);
                l.range = 0f;
            }
            else if (c.Equals("light_spot", StringComparison.OrdinalIgnoreCase))
            {
                l.type = LightType.Spot;
                float cone = e.GetFloat("_cone", 30f);
                float cone2 = e.GetFloat("_cone2", Mathf.Max(1f, cone - 10f));
                l.spotAngle = Mathf.Clamp(cone * 2f, 1f, 179f);
                l.innerSpotAngle = Mathf.Clamp(cone2 * 2f, 1f, l.spotAngle);
                float pitch = e.Has("pitch") ? e.GetFloat("pitch", -90f) : PitchFromAngles(e, -90f);
                float yaw = YawOf(e, 0f);
                go.transform.rotation = Quaternion.Euler(-pitch, 90f - yaw, 0f);
            }
            else
            {
                l.type = LightType.Point;
            }

            go.AddComponent<BSPEntityInfo>().Fill(e);
            return l;
        }

        static float PitchFromAngles(BspEntity e, float fallback)
        {
            var a = e.GetNumbers("angles");
            return a.Length >= 3 ? a[0] : fallback;
        }

        static float YawOf(BspEntity e, float fallback)
        {
            var a = e.GetNumbers("angles");
            if (a.Length >= 3) return a[1];
            if (e.Has("angle")) return e.GetFloat("angle", fallback);
            return fallback;
        }

        static BspTeam TeamOf(string className)
        {
            if (string.IsNullOrEmpty(className)) return BspTeam.None;
            if (className.Equals("info_player_start", StringComparison.OrdinalIgnoreCase) ||
                className.Equals("info_player_counterterrorist", StringComparison.OrdinalIgnoreCase))
                return BspTeam.CounterTerrorist;
            if (className.Equals("info_player_deathmatch", StringComparison.OrdinalIgnoreCase) ||
                className.Equals("info_player_terrorist", StringComparison.OrdinalIgnoreCase))
                return BspTeam.Terrorist;
            return BspTeam.None;
        }

        static string SpawnName(BspEntity e, int order)
        {
            var team = TeamOf(e.ClassName);
            string prefix = team == BspTeam.CounterTerrorist ? "CT" : team == BspTeam.Terrorist ? "T" : "Spawn";
            return $"{prefix}_Spawn_{order:D2}";
        }

        static GameObject NewChild(GameObject parent, string name)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent.transform, false);
            return go;
        }

        static string Sanitize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "entity";
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (char ch in s) sb.Append(char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_');
            return sb.ToString();
        }

        static void TrySetTag(GameObject go, string tag)
        {
            try { go.tag = tag; }
            catch (UnityException) { /* tag not defined in this project - harmless */ }
        }
    }
}
