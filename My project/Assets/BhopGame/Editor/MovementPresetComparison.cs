using System.Text;
using UnityEngine;
using UnityEditor;
using BhopGame.Movement;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// Ayni girdi scriptini her preset altinda calistirip farki SAYIYLA gosterir.
    /// Faz 2'nin bitis kriteri: "preset degistirince hissiyat olculebilir sekilde degisiyor".
    /// </summary>
    public static class MovementPresetComparison
    {
        [MenuItem("Tools/Bhop/Compare Movement Presets", priority = 23)]
        public static void RunMenu()
        {
            Debug.Log(RunAll());
        }

        public static string RunAll()
        {
            var lib = AssetDatabase.LoadAssetAtPath<MovementPresetLibrary>(
                "Assets/BhopGame/Settings/Movement/MovementPresets.asset");
            if (lib == null || lib.Count == 0) return "HATA: preset kutuphanesi yok/bos.";

            if (UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path
                != MovementTestSceneBuilder.ScenePath)
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                    MovementTestSceneBuilder.ScenePath, UnityEditor.SceneManagement.OpenSceneMode.Single);

            var hull = Object.FindAnyObjectByType<PlayerHull>();
            if (hull == null) return "HATA: sahnede PlayerHull yok.";

            var sb = new StringBuilder();
            sb.AppendLine("=== PRESET KARSILASTIRMASI (ayni girdi, farkli preset) ===");
            sb.AppendLine();
            sb.AppendLine(string.Format("{0,-14} {1,8} {2,8} | {3,10} {4,12} {5,11} {6,10} {7,11}",
                          "preset", "airacc", "autohop", "yerde W", "10 ziplama", "1 ziplama+", "space5sn", "rampa 2sn"));
            sb.AppendLine(new string('-', 100));

            for (int i = 0; i < lib.Count; i++)
            {
                var cfg = lib.Get(i);
                if (cfg == null) continue;
                float dt = cfg.TickInterval;

                float ground = GroundSpeed(cfg, hull, dt);
                float after10 = StrafeSpeed(cfg, hull, dt, 10, ground);
                float oneJump = StrafeSpeed(cfg, hull, dt, 1, ground) - ground;
                int jumpsHeld = JumpsWithSpaceHeld(cfg, hull, dt, ground);
                float ramp = RampSpeed(cfg, hull, dt);

                sb.AppendLine(string.Format("{0,-14} {1,8} {2,8} | {3,10:F1} {4,12:F1} {5,11:F1} {6,10} {7,11:F1}",
                              cfg.DisplayName, cfg.AirAccelerate, cfg.AutoHop,
                              ground, after10, oneJump, jumpsHeld, ramp));
            }

            sb.AppendLine();
            sb.AppendLine("--- AirAccelerate doygunluk analizi ---");
            sb.AppendLine("AirAccelerate(): accelSpeed = airaccel * wishSpeed * dt * surfaceFriction");
            sb.AppendLine("                 eklenen hiz = min(accelSpeed, air_max_wishspeed - current)");
            sb.AppendLine("Klavyede wishSpeed her zaman RunSpeed (250) veya 0'dir — ara deger yok.");
            sb.AppendLine("Bu yuzden accelSpeed 30'u astigi anda airaccel'in daha da artmasi HICBIR SEY degistirmez.");
            sb.AppendLine();
            for (int i = 0; i < lib.Count; i++)
            {
                var cfg = lib.Get(i);
                if (cfg == null) continue;
                float dt = cfg.TickInterval;
                float accelFull = cfg.AirAccelerate * cfg.RunSpeed * dt;          // surfaceFriction = 1
                float accelAsc = accelFull * cfg.AirSurfaceFriction;              // yukari giderken 0.25
                float threshold = cfg.AirMaxWishSpeed / (cfg.RunSpeed * dt);      // doygunluk esigi
                sb.AppendLine(string.Format(
                    "  {0,-14} accelSpeed={1,7:F1} (yukselirken {2,6:F1})  cap={3}  → {4}   [doygunluk esigi airaccel≈{5:F1}]",
                    cfg.DisplayName, accelFull, accelAsc, cfg.AirMaxWishSpeed,
                    accelFull >= cfg.AirMaxWishSpeed ? "DOYMUS (cap belirleyici)" : "cap'e ulasmiyor (airaccel belirleyici)",
                    threshold));
            }
            sb.AppendLine();
            sb.AppendLine("yerde W    : duz zeminde 5 sn W → hiz (u/s). Preset'ten bagimsiz olmali.");
            sb.AppendLine("10 ziplama : mukemmel strafe (yaw hiz vektorunu takip eder) + her inisde space → 10. ziplamadaki hiz.");
            sb.AppendLine("1 ziplama+ : tek ziplamada kazanilan hiz (u/s).");
            sb.AppendLine("space5sn   : space 5 sn BASILI TUTULUNCA gerceklesen ziplama sayisi (autohop testi).");
            sb.AppendLine("rampa 2sn  : 50° surf rampasinda strafe ile 2 sn sonraki hiz (u/s).");
            return sb.ToString();
        }

        // --------------------------------------------------------------- senaryolar

        static MoveState Settle(SourceMovementConfig cfg, IHullCaster hull, Vector3 spawn, float dt, int ticks)
        {
            MoveState s = MoveState.Spawn(spawn);
            s.SurfaceFriction = 1f;
            for (int i = 0; i < ticks; i++)
                MovementTick.Simulate(ref s, MoveInput.None, cfg, hull, dt);
            return s;
        }

        static float GroundSpeed(SourceMovementConfig cfg, IHullCaster hull, float dt)
        {
            MoveState s = Settle(cfg, hull, MovementTestSceneBuilder.FlatSpawn, dt, 128);
            var input = new MoveInput { Forward = 1f, Yaw = 0f };
            for (int i = 0; i < 640; i++) MovementTick.Simulate(ref s, input, cfg, hull, dt);
            return s.HorizontalSpeed;
        }

        /// <summary>
        /// Mukemmel strafe. Ziplama girdisi "yerdeyken space'e bas, havada birak" —
        /// boylece autohop'u olan da olmayan da ayni sayida ziplar ve tek degisken airaccel kalir.
        /// </summary>
        static float StrafeSpeed(SourceMovementConfig cfg, IHullCaster hull, float dt, int targetJumps, float startSpeed)
        {
            MoveState s = Settle(cfg, hull, MovementTestSceneBuilder.FlatSpawn, dt, 128);
            var fwd = new MoveInput { Forward = 1f, Yaw = 0f };
            for (int i = 0; i < 640; i++) MovementTick.Simulate(ref s, fwd, cfg, hull, dt);

            int jumps = 0;
            for (int i = 0; i < 8000 && jumps < targetJumps; i++)
            {
                float heading = Mathf.Atan2(s.Velocity.x, s.Velocity.z) * Mathf.Rad2Deg;
                var input = new MoveInput { Yaw = heading, Side = -1f, JumpHeld = s.Grounded };
                MovementTick.Simulate(ref s, input, cfg, hull, dt);
                if (s.JumpedThisTick) jumps++;
            }
            return s.HorizontalSpeed;
        }

        static int JumpsWithSpaceHeld(SourceMovementConfig cfg, IHullCaster hull, float dt, float startSpeed)
        {
            MoveState s = Settle(cfg, hull, MovementTestSceneBuilder.FlatSpawn, dt, 128);
            var fwd = new MoveInput { Forward = 1f, Yaw = 0f };
            for (int i = 0; i < 640; i++) MovementTick.Simulate(ref s, fwd, cfg, hull, dt);

            int jumps = 0;
            var held = new MoveInput { JumpHeld = true };
            for (int i = 0; i < 640; i++)
            {
                MovementTick.Simulate(ref s, held, cfg, hull, dt);
                if (s.JumpedThisTick) jumps++;
            }
            return jumps;
        }

        static float RampSpeed(SourceMovementConfig cfg, IHullCaster hull, float dt)
        {
            MoveState s = MoveState.Spawn(MovementTestSceneBuilder.SurfSpawn);
            s.SurfaceFriction = 1f;
            for (int i = 0; i < 256; i++)
            {
                float heading = Mathf.Atan2(s.Velocity.x, s.Velocity.z) * Mathf.Rad2Deg;
                var input = new MoveInput { Yaw = heading, Side = -1f };
                MovementTick.Simulate(ref s, input, cfg, hull, dt);
            }
            return s.Velocity.magnitude;
        }
    }
}
