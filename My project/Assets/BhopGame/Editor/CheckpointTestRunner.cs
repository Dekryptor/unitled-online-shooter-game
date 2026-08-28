using System.Text;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using BhopGame.Movement;
using BhopGame.Player;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// Checkpoint kaydi ve otomatik respawn'i olcer. Play mode gerekmez —
    /// bilesenlerin Tick() metotlari dogrudan surulur.
    /// </summary>
    public static class CheckpointTestRunner
    {
        [MenuItem("Tools/Bhop/Test Checkpoints + Respawn", priority = 29)]
        public static void RunMenu()
        {
            Debug.Log(RunAll());
        }

        public static string RunAll()
        {
            EditorSceneManager.OpenScene(MovementTestSceneBuilder.ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();

            var cfg = AssetDatabase.LoadAssetAtPath<SourceMovementConfig>(
                          MovementTestSceneBuilder.BhopPresetPath);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                          MovementTestSceneBuilder.PlayerPrefabPath);
            if (cfg == null || prefab == null) return "preset/prefab yok";

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            var movement = inst.GetComponent<SourcePlayerMovement>();
            var hull = inst.GetComponent<PlayerHull>();
            var cps = inst.GetComponent<PlayerCheckpoints>();
            var guard = inst.GetComponent<PlayerRespawnGuard>();
            movement.Config = cfg;
            Physics.SyncTransforms();

            var sb = new StringBuilder();
            sb.AppendLine("=== CHECKPOINT + OTOMATIK RESPAWN TESTI ===");
            sb.AppendLine("bilesenler: Checkpoints=" + (cps != null) + " Guard=" + (guard != null));

            float dt = cfg.TickInterval;

            // --- 1) Kosarken otomatik checkpoint alinmali ---
            movement.Teleport(MovementTestSceneBuilder.FlatSpawn, true);
            for (int i = 0; i < 128; i++) movement.SimulateSingleTick(MoveInput.None, dt);

            var fwd = new MoveInput { Forward = 1f, Yaw = 0f };
            int before = cps.RecordCount;
            for (int i = 0; i < 1280; i++)      // 10 sn kosu
            {
                movement.SimulateSingleTick(fwd, dt);
                cps.Tick();
            }
            sb.AppendLine(string.Format(
                "1) 10 sn duz kosu     : {0} checkpoint alindi, son={1}, hiz={2:F0} u/s",
                cps.RecordCount - before, cps.CheckpointPosition.ToString("F0"), movement.HorizontalSpeed));

            // --- 2) Yavas/duran oyuncuya checkpoint YAZILMAMALI ---
            //     Once tamamen dursun, sonra saymaya basla.
            for (int i = 0; i < 128; i++) movement.SimulateSingleTick(MoveInput.None, dt);

            int countBefore = cps.RecordCount;
            for (int i = 0; i < 640; i++)      // 5 sn hareketsiz
            {
                movement.SimulateSingleTick(MoveInput.None, dt);
                cps.Tick();
            }
            sb.AppendLine(string.Format(
                "2) durduktan sonra 5 sn: {0} yeni checkpoint (0 olmali), hiz={1:F1} u/s",
                cps.RecordCount - countBefore, movement.HorizontalSpeed));

            // --- 2b) Yavas ilerlerken de yazilmamali (esik altinda) ---
            int slowBefore = cps.RecordCount;
            var creep = new MoveInput { Forward = 1f, Yaw = 0f };
            for (int i = 0; i < 40; i++)       // hizi 150'nin altinda tut
            {
                movement.SimulateSingleTick(creep, dt);
                if (movement.HorizontalSpeed >= cps.MinRecordSpeed) break;
                cps.Tick();
            }
            sb.AppendLine(string.Format(
                "2b) hiz {0:F0} u/s iken   : {1} yeni checkpoint (0 olmali, esik {2:F0})",
                movement.HorizontalSpeed, cps.RecordCount - slowBefore, cps.MinRecordSpeed));

            // --- 3) Cukurda takilma → otomatik respawn ---
            //     Checkpoint'i yukariya kaydedip oyuncuyu cok asagida birakiyoruz.
            movement.Teleport(MovementTestSceneBuilder.FlatSpawn + Vector3.up * 600f, true);
            cps.SaveManual();
            Vector3 highCp = cps.CheckpointPosition;

            movement.Teleport(MovementTestSceneBuilder.FlatSpawn, true);
            for (int i = 0; i < 128; i++) movement.SimulateSingleTick(MoveInput.None, dt);

            int respawnsBefore = guard.RespawnCount;
            float elapsed = 0f;
            for (int i = 0; i < 600 && guard.RespawnCount == respawnsBefore; i++)
            {
                movement.SimulateSingleTick(MoveInput.None, dt);
                guard.Tick(dt);
                elapsed += dt;
            }
            sb.AppendLine(string.Format(
                "3) checkpoint {0:F0} unit yukarida, oyuncu yerde ve duruyor:",
                highCp.y - MovementTestSceneBuilder.FlatSpawn.y));
            sb.AppendLine(string.Format(
                "   → {0:F2} sn sonra respawn (esik {1} sn), konum={2} hedef={3}",
                elapsed, guard.StuckSeconds, movement.State.Position.ToString("F0"), highCp.ToString("F0")));
            sb.AppendLine("   → sonuc: " + (guard.RespawnCount > respawnsBefore
                          && Vector3.Distance(movement.State.Position, highCp) < 2f ? "CALISTI" : "CALISMADI !!"));

            // --- 4) Dunyanin altina dusme → aninda respawn ---
            guard.KillY = -500f;
            cps.SaveManual();
            Vector3 safeCp = cps.CheckpointPosition;
            movement.Teleport(new Vector3(0f, -900f, 0f), true);

            int r2 = guard.RespawnCount;
            guard.Tick(dt);
            sb.AppendLine(string.Format(
                "4) KillY={0:F0} altina dusus  : respawn={1}, konum={2} (checkpoint {3})",
                guard.KillY, guard.RespawnCount > r2, movement.State.Position.ToString("F0"),
                safeCp.ToString("F0")));
            sb.AppendLine("   → sonuc: " + (guard.RespawnCount > r2
                          && Vector3.Distance(movement.State.Position, safeCp) < 2f ? "CALISTI" : "CALISMADI !!"));

            Object.DestroyImmediate(inst);
            return sb.ToString();
        }
    }
}
