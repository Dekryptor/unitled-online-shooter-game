using System.Text;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using BhopGame.Maps;
using BhopGame.Player;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// Spawn noktasindaki bakis yonunun gercekten acik olup olmadigini olcer.
    /// Entity'nin yaw'i ile ±90 / 180 dereceyi karsilastirir; boylece
    /// "yaw donusumu 90 derece kaymis mi" sorusu sayiyla cevaplanir.
    /// </summary>
    public static class SpawnFacingProbe
    {
        const string RotationPath = "Assets/BhopGame/Settings/Maps/MapRotation.asset";

        [MenuItem("Tools/Bhop/Probe Spawn Facing", priority = 26)]
        public static void RunMenu()
        {
            var rot = AssetDatabase.LoadAssetAtPath<MapRotation>(RotationPath);
            var sb = new StringBuilder();
            for (int i = 0; i < rot.Count; i++) sb.AppendLine(Probe(i));
            Debug.Log(sb.ToString());
        }

        public static string Probe(int index)
        {
            var rotation = AssetDatabase.LoadAssetAtPath<MapRotation>(RotationPath);
            if (rotation == null) return "MapRotation yok";
            var map0 = rotation.Get(index);
            if (map0 == null) return "harita yok";
            string scenePath = map0.ScenePath;

            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();

            // OpenScene asset'leri bosaltir — yeniden yukle (bkz. CLAUDE.md).
            rotation = AssetDatabase.LoadAssetAtPath<MapRotation>(RotationPath);
            var map = rotation.Get(index);

            Vector3 feet;
            float yaw;
            if (!PlayerSpawnService.Resolve(map, scene, out feet, out yaw))
                return "[" + index + "] spawn cozulemedi";

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MovementTestSceneBuilder.PlayerPrefabPath);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            var hull = inst.GetComponent<Movement.PlayerHull>();
            var cfg = map.MovementPreset;
            Physics.SyncTransforms();

            feet = PlayerSpawnService.SnapToGround(hull, feet, cfg.StandingHalfExtents,
                                                   map.SnapToGroundDistance, cfg.GroundNormalThreshold);
            Vector3 eye = feet + Vector3.up * cfg.EyeHeight;
            int mask = hull.WorldMask;

            var sb = new StringBuilder();
            sb.AppendLine("### [" + index + "] " + map.Label + "  entity yaw=" + yaw.ToString("F0"));
            sb.AppendLine(string.Format("   yaw {0,4:F0} (entity)  → {1,7:F0} unit acik",
                          yaw, Clearance(eye, yaw, mask)));
            sb.AppendLine(string.Format("   yaw {0,4:F0} (-90)     → {1,7:F0} unit acik",
                          yaw - 90f, Clearance(eye, yaw - 90f, mask)));
            sb.AppendLine(string.Format("   yaw {0,4:F0} (+90)     → {1,7:F0} unit acik",
                          yaw + 90f, Clearance(eye, yaw + 90f, mask)));
            sb.AppendLine(string.Format("   yaw {0,4:F0} (180)     → {1,7:F0} unit acik",
                          yaw + 180f, Clearance(eye, yaw + 180f, mask)));

            float bestYaw = 0f, best = -1f;
            for (float y = 0f; y < 360f; y += 10f)
            {
                float d = Clearance(eye, y, mask);
                if (d > best) { best = d; bestYaw = y; }
            }
            sb.Append(string.Format("   360° taramada en acik: yaw={0,4:F0} → {1:F0} unit", bestYaw, best));

            Object.DestroyImmediate(inst);
            return sb.ToString();
        }

        /// <summary>Goz hizasindan verilen yaw yonunde ne kadar acik alan var (unit).</summary>
        static float Clearance(Vector3 eye, float yaw, int mask)
        {
            float r = yaw * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Sin(r), 0f, Mathf.Cos(r));
            RaycastHit hit;
            if (Physics.Raycast(eye, dir, out hit, 6000f, mask, QueryTriggerInteraction.Ignore))
                return hit.distance;
            return 6000f;
        }
    }
}
