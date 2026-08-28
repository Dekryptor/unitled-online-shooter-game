using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using BhopGame.Movement;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// PROMPT-bhop-online.md §2.6'daki 9 kabul testini headless simule eder.
    /// Play mode gerekmez — MovementTick dogrudan cagrilir, carpisma sorgulari
    /// edit mode'da da calisir. Yesil log degil, olculmus sayi uretir.
    /// </summary>
    public static class MovementTestRunner
    {
        public struct TestResult
        {
            public int No;
            public string Name;
            public string Measured;
            public string Expected;
            public bool Pass;
        }

        [MenuItem("Tools/Bhop/Run Movement Tests", priority = 21)]
        public static void RunMenu()
        {
            Debug.Log(RunAll());
        }

        public static string RunAll()
        {
            var cfg = AssetDatabase.LoadAssetAtPath<SourceMovementConfig>(MovementTestSceneBuilder.BhopPresetPath);
            if (cfg == null) return "HATA: movement preset bulunamadi → " + MovementTestSceneBuilder.BhopPresetPath;

            if (EditorSceneManager.GetActiveScene().path != MovementTestSceneBuilder.ScenePath)
                EditorSceneManager.OpenScene(MovementTestSceneBuilder.ScenePath, OpenSceneMode.Single);

            PlayerHull hull = UnityEngine.Object.FindAnyObjectByType<PlayerHull>();
            if (hull == null) return "HATA: sahnede PlayerHull yok (Player prefab'i instantiate edilmemis).";

            float dt = cfg.TickInterval;
            var results = new List<TestResult>();

            // --- ortak baslangic: duz zeminde W ile 5 sn kos ---
            MoveState settled = Settle(cfg, hull, MovementTestSceneBuilder.FlatSpawn, dt, 128);
            MoveState running = Run(settled, cfg, hull, dt, 640, (t, s) => Fwd());

            // 1) Duz zeminde W → 250 u/s
            float t1 = running.HorizontalSpeed;
            results.Add(Make(1, "Duz zeminde W basili → hiz",
                             t1.ToString("F2") + " u/s", "250 ± 2",
                             Mathf.Abs(t1 - 250f) <= 2f));

            // 2) Sadece space → surekli ziplar, hiz ~250'de kalir
            int jumps2 = 0;
            MoveState t2s = Run(running, cfg, hull, dt, 640,
                                (t, s) => new MoveInput { JumpHeld = true },
                                (t, s) => { if (s.JumpedThisTick) jumps2++; });
            results.Add(Make(2, "Sadece space (autohop) → hiz korunur",
                             t2s.HorizontalSpeed.ToString("F2") + " u/s, " + jumps2 + " ziplama / 5 sn",
                             "250 ± 2, ziplama > 5",
                             Mathf.Abs(t2s.HorizontalSpeed - 250f) <= 2f && jumps2 > 5));

            // 3) Space + A + fareyi sola cevir → 10 ziplamada 400+ u/s
            int jumps3 = 0;
            float speedAt10 = 0f;
            MoveState t3 = running;
            for (int i = 0; i < 6000 && jumps3 < 10; i++)
            {
                float heading = Mathf.Atan2(t3.Velocity.x, t3.Velocity.z) * Mathf.Rad2Deg;
                var input = new MoveInput { Yaw = heading, Side = -1f, JumpHeld = true };
                MovementTick.Simulate(ref t3, input, cfg, hull, dt);
                if (t3.JumpedThisTick) { jumps3++; if (jumps3 == 10) speedAt10 = t3.HorizontalSpeed; }
            }
            results.Add(Make(3, "Space + A + sola cevir → 10 ziplama",
                             speedAt10.ToString("F1") + " u/s (10. ziplamada)", "> 400",
                             speedAt10 > 400f));

            // 4) Input birak → 0'a inme suresi
            int stopTicks = -1;
            MoveState t4 = running;
            for (int i = 0; i < 1280; i++)
            {
                MovementTick.Simulate(ref t4, MoveInput.None, cfg, hull, dt);
                if (t4.HorizontalSpeed < 1f) { stopTicks = i + 1; break; }
            }
            float stopSeconds = stopTicks < 0 ? -1f : stopTicks * dt;
            results.Add(Make(4, "Input birak → durma suresi",
                             stopSeconds.ToString("F3") + " s (" + stopTicks + " tick)", "~0.30–0.45 s",
                             stopTicks > 0 && stopSeconds <= 0.5f));

            // 5) Ziplama apeksi = 57 unit
            MoveState t5 = Settle(cfg, hull, MovementTestSceneBuilder.FlatSpawn, dt, 128);
            float baseY = t5.Position.y;
            float apex = baseY;
            for (int i = 0; i < 256; i++)
            {
                var input = new MoveInput { JumpHeld = i == 0 };
                MovementTick.Simulate(ref t5, input, cfg, hull, dt);
                if (t5.Position.y > apex) apex = t5.Position.y;
                if (i > 4 && t5.Grounded) break;
            }
            float apexHeight = apex - baseY;
            results.Add(Make(5, "Ziplama apeksi",
                             apexHeight.ToString("F2") + " unit", "57 ± 1",
                             Mathf.Abs(apexHeight - 57f) <= 1f));

            // 6) 1000 unit yuksekten dus → tunneling yok
            MoveState t6 = MoveState.Spawn(MovementTestSceneBuilder.HighSpawn);
            t6.SurfaceFriction = 1f;
            float minY = t6.Position.y;
            bool landed = false;
            float impactSpeed = 0f;
            for (int i = 0; i < 1280; i++)
            {
                float vyBefore = t6.Velocity.y;
                MovementTick.Simulate(ref t6, MoveInput.None, cfg, hull, dt);
                if (t6.Position.y < minY) minY = t6.Position.y;
                if (t6.Grounded && !landed) { landed = true; impactSpeed = Mathf.Abs(vyBefore); }
                if (landed && i > 3) break;
            }
            results.Add(Make(6, "1000 unit dusus → zeminden gecmez",
                             "final y=" + t6.Position.y.ToString("F3") + ", min y=" + minY.ToString("F3")
                               + ", carpma hizi=" + impactSpeed.ToString("F0") + " u/s",
                             "y ≈ 0, min y > -1",
                             landed && minY > -1f && Mathf.Abs(t6.Position.y) < 1f));

            // 7) 18 unit basamaga cikar, 19'a cikamaz.
            //    Ziplamadan kosarak: sadece W. Olculen = ulasilan maks yukseklik + son z.
            float maxY18 = 0f, maxY19 = 0f;
            MoveState t7a = Settle(cfg, hull, MovementTestSceneBuilder.Step18Spawn, dt, 128);
            t7a = Run(t7a, cfg, hull, dt, 384, (t, s) => Fwd(), (t, s) => { if (s.Position.y > maxY18) maxY18 = s.Position.y; });
            MoveState t7b = Settle(cfg, hull, MovementTestSceneBuilder.Step19Spawn, dt, 384);
            t7b = Run(t7b, cfg, hull, dt, 384, (t, s) => Fwd(), (t, s) => { if (s.Position.y > maxY19) maxY19 = s.Position.y; });
            bool climbed18 = maxY18 > 17.5f;
            bool blocked19 = maxY19 < 2f && t7b.Position.z < MovementTestSceneBuilder.StepFaceZ;
            results.Add(Make(7, "Basamak: 18 cikar / 19 cikmaz",
                             "18→ maks y=" + maxY18.ToString("F2") + " son z=" + t7a.Position.z.ToString("F0")
                               + " | 19→ maks y=" + maxY19.ToString("F2") + " son z=" + t7b.Position.z.ToString("F0"),
                             "18→ y≈18 ve platforma cikar | 19→ y≈0 ve z<" + MovementTestSceneBuilder.StepFaceZ,
                             climbed18 && blocked19));

            // 8) Surf rampasi (50°, normal.y=0.643) → friction yok, hiz kazanir
            //    Serbest dususle karistirmamak icin: 1 sn sonra teorik degerlerle karsilastir.
            //    serbest dusus = g*t = 800 u/s | rampada kayma = g*sin(50°)*t = 613 u/s
            MoveState t8 = MoveState.Spawn(MovementTestSceneBuilder.SurfSpawn);
            t8.SurfaceFriction = 1f;
            bool everGrounded = false;
            float speedStart = 0f;
            for (int i = 0; i < 128; i++)
            {
                MovementTick.Simulate(ref t8, MoveInput.None, cfg, hull, dt);
                if (t8.Grounded) everGrounded = true;
                if (i == 8) speedStart = t8.Velocity.magnitude;
            }
            float speedEnd = t8.Velocity.magnitude;
            float horiz8 = t8.HorizontalSpeed;
            float slideTheory = cfg.Gravity * Mathf.Sin(MovementTestSceneBuilder.RampAngleDeg * Mathf.Deg2Rad);
            bool onRamp = horiz8 > 100f && speedEnd < cfg.Gravity * 0.95f;   // serbest dususten belirgin dusuk
            results.Add(Make(8, "50° rampa (normal.y=" + MovementTestSceneBuilder.RampNormal.y.ToString("F3") + ") → surf",
                             "grounded=" + everGrounded + ", |v| " + speedStart.ToString("F0")
                               + " → " + speedEnd.ToString("F0") + " u/s (yatay " + horiz8.ToString("F0")
                               + "), teorik kayma " + slideTheory.ToString("F0") + " / serbest dusus "
                               + cfg.Gravity.ToString("F0"),
                             "grounded=False, hiz artar, |v| ≈ teorik kayma (serbest dusus DEGIL)",
                             !everGrounded && speedEnd > speedStart + 100f && onRamp));

            // 9) Havada sadece W → hiz neredeyse artmaz (30 u/s wishspeed cap)
            MoveState t9 = running;
            float speedAtJump = 0f, speedAtApex = 0f, maxAirSpeed = 0f;
            bool jumped = false;
            for (int i = 0; i < 256; i++)
            {
                var input = Fwd();
                input.JumpHeld = !jumped;
                MovementTick.Simulate(ref t9, input, cfg, hull, dt);
                if (t9.JumpedThisTick) { jumped = true; speedAtJump = t9.HorizontalSpeed; maxAirSpeed = speedAtJump; }
                if (jumped)
                {
                    if (t9.HorizontalSpeed > maxAirSpeed) maxAirSpeed = t9.HorizontalSpeed;
                    if (t9.Grounded) break;
                    speedAtApex = t9.HorizontalSpeed;
                }
            }
            float airGain = maxAirSpeed - speedAtJump;
            results.Add(Make(9, "Havada sadece W → hiz artmaz",
                             "ziplarken " + speedAtJump.ToString("F2") + " → maks " + maxAirSpeed.ToString("F2")
                               + " u/s (kazanc " + airGain.ToString("F2") + ")",
                             "kazanc < 1 u/s",
                             airGain < 1f));

            return Format(results, cfg);
        }

        // ------------------------------------------------------------------ yardimcilar

        static MoveInput Fwd()
        {
            return new MoveInput { Forward = 1f, Yaw = 0f };
        }

        /// <summary>Spawn noktasindan zemine oturt (girdisiz N tick).</summary>
        static MoveState Settle(SourceMovementConfig cfg, IHullCaster hull, Vector3 spawn, float dt, int ticks)
        {
            MoveState s = MoveState.Spawn(spawn);
            s.SurfaceFriction = 1f;
            for (int i = 0; i < ticks; i++)
                MovementTick.Simulate(ref s, MoveInput.None, cfg, hull, dt);
            return s;
        }

        static MoveState Run(MoveState s, SourceMovementConfig cfg, IHullCaster hull, float dt, int ticks,
                             Func<int, MoveState, MoveInput> inputFn,
                             Action<int, MoveState> observer = null)
        {
            for (int i = 0; i < ticks; i++)
            {
                MoveInput input = inputFn(i, s);
                MovementTick.Simulate(ref s, input, cfg, hull, dt);
                if (observer != null) observer(i, s);
            }
            return s;
        }

        static TestResult Make(int no, string name, string measured, string expected, bool pass)
        {
            return new TestResult { No = no, Name = name, Measured = measured, Expected = expected, Pass = pass };
        }

        static string Format(List<TestResult> results, SourceMovementConfig cfg)
        {
            var sb = new StringBuilder();
            int passed = 0;
            sb.AppendLine("=== MOVEMENT KABUL TESTLERI (PROMPT §2.6) ===");
            sb.AppendLine(string.Format("preset={0}  tickrate={1}  dt={2:F7}  airaccel={3}  air_max_wishspeed={4}",
                          cfg.DisplayName, cfg.Tickrate, cfg.TickInterval, cfg.AirAccelerate, cfg.AirMaxWishSpeed));
            sb.AppendLine();
            foreach (var r in results)
            {
                if (r.Pass) passed++;
                sb.AppendLine(string.Format("[{0}] {1}. {2}", r.Pass ? "GECTI" : "KALDI", r.No, r.Name));
                sb.AppendLine("        olculen : " + r.Measured);
                sb.AppendLine("        beklenen: " + r.Expected);
            }
            sb.AppendLine();
            sb.AppendLine(string.Format("SONUC: {0}/{1} test gecti.", passed, results.Count));
            return sb.ToString();
        }
    }
}
