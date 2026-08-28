using System.Text;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using BhopGame.Maps;
using BhopGame.Movement;
using CS16Importer;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// Merdiven mekanigini GERCEK haritadaki func_ladder hacmi uzerinde olcer.
    /// Play mode gerekmez: MapLadder elle eklenir, MovementTick dogrudan surulur.
    /// </summary>
    public static class LadderTestRunner
    {
        [MenuItem("Tools/Bhop/Test Ladders", priority = 28)]
        public static void RunMenu()
        {
            Debug.Log(Run("Assets/Scenes/CS16/bhop_minecraft_Dario000.unity"));
        }

        public static string Run(string scenePath)
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();

            var sb = new StringBuilder();
            sb.AppendLine("=== MERDIVEN TESTI — " + System.IO.Path.GetFileNameWithoutExtension(scenePath) + " ===");

            // func_ladder hacimlerini isaretle (MapFlowController'in yaptigi sey).
            int tagged = 0;
            foreach (var v in Object.FindObjectsByType<BSPTriggerVolume>(FindObjectsInactive.Include))
            {
                if (v == null || !string.Equals(v.ClassName, "func_ladder",
                        System.StringComparison.OrdinalIgnoreCase)) continue;
                if (v.GetComponent<MapLadder>() == null) v.gameObject.AddComponent<MapLadder>();
                tagged++;
            }
            sb.AppendLine("isaretlenen func_ladder: " + tagged);
            if (tagged == 0) return sb + "bu haritada merdiven yok.";

            var cfg = AssetDatabase.LoadAssetAtPath<SourceMovementConfig>(
                          "Assets/BhopGame/Settings/Movement/bhop.asset");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                          MovementTestSceneBuilder.PlayerPrefabPath);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            var hull = inst.GetComponent<PlayerHull>();
            Physics.SyncTransforms();

            float dt = cfg.TickInterval;
            Vector3 half = cfg.StandingHalfExtents;

            var ladders = MapLadder.Active;
            for (int i = 0; i < ladders.Count; i++)
            {
                var ladder = ladders[i];
                Bounds b = ladder.WorldBounds;
                Vector3 feet = new Vector3(b.center.x, b.min.y + 8f, b.center.z);
                Vector3 normal = ladder.OutwardNormal(feet + Vector3.up * half.y);

                // Merdivene BAKAN yaw: normalin tersi yonu.
                float faceYaw = Mathf.Atan2(-normal.x, -normal.z) * Mathf.Rad2Deg;

                sb.AppendLine();
                sb.AppendLine(string.Format("--- merdiven {0}: bounds merkez={1} boyut={2} normal={3}",
                              i, b.center.ToString("F0"), b.size.ToString("F0"), normal.ToString("F2")));

                // Algilaniyor mu?
                Vector3 n2;
                bool detected = hull.TryGetLadder(feet, half, out n2);
                sb.AppendLine("   algilama            : " + (detected ? "EVET" : "HAYIR !!"));

                // 1) DUZ bakip W → HL2 gibi tirmanmali (asil istenen davranis)
                sb.AppendLine("   2 sn W, DUZ bakis   : " + ClimbTest(hull, cfg, dt, feet, half,
                              new MoveInput { Forward = 1f, Yaw = faceYaw, Pitch = 0f }));

                // 2) Yukari bakip W → yine tirmanmali
                sb.AppendLine("   2 sn W, yukari bakis: " + ClimbTest(hull, cfg, dt, feet, half,
                              new MoveInput { Forward = 1f, Yaw = faceYaw, Pitch = -60f }));

                // 3) S → asagi inmeli
                sb.AppendLine("   2 sn S, duz bakis   : " + ClimbTest(hull, cfg, dt, feet + Vector3.up * 96f, half,
                              new MoveInput { Forward = -1f, Yaw = faceYaw, Pitch = 0f }));

                // 2) Merdivende girdisiz → dusmemeli (yercekimi yok)
                MoveState s2 = MoveState.Spawn(feet + Vector3.up * 64f);
                s2.SurfaceFriction = 1f;
                float y2 = s2.Position.y;
                var idle = new MoveInput { Yaw = faceYaw };
                for (int t = 0; t < 128; t++) MovementTick.Simulate(ref s2, idle, cfg, hull, dt, hull);
                sb.AppendLine(string.Format("   1 sn girdisiz asili : {0:F1} unit dusus (OnLadder={1}) — 0'a yakin olmali",
                              y2 - s2.Position.y, s2.OnLadder));

                // 3) Space → merdivenden itip ayrilmali
                MoveState s3 = MoveState.Spawn(feet + Vector3.up * 64f);
                s3.SurfaceFriction = 1f;
                var jump = new MoveInput { Yaw = faceYaw, JumpHeld = true };
                MovementTick.Simulate(ref s3, jump, cfg, hull, dt, hull);
                float pushAway = Vector3.Dot(s3.Velocity, normal);
                sb.AppendLine(string.Format("   space ile ayrilma   : normal yonunde {0:F0} u/s (beklenen ~{1:F0}), OnLadder={2}",
                              pushAway, cfg.LadderPushOffSpeed, s3.OnLadder));

                if (i >= 1) break;   // ilk iki merdiven yeter
            }

            Object.DestroyImmediate(inst);
            return sb.ToString();
        }

        /// <summary>2 sn boyunca verilen girdiyle simule eder, dikey degisimi raporlar.</summary>
        static string ClimbTest(PlayerHull hull, SourceMovementConfig cfg, float dt,
                                Vector3 feet, Vector3 half, MoveInput input)
        {
            MoveState s = MoveState.Spawn(feet);
            s.SurfaceFriction = 1f;
            float startY = s.Position.y;
            bool everOnLadder = false;

            for (int t = 0; t < 256; t++)
            {
                MovementTick.Simulate(ref s, input, cfg, hull, dt, hull);
                if (s.OnLadder) everOnLadder = true;
            }

            float dy = s.Position.y - startY;
            return string.Format("{0,7:F1} unit dikey (OnLadder={1}, son |v|={2:F0})",
                                 dy, everOnLadder, s.Velocity.magnitude);
        }
    }
}
