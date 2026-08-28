using System.Text;
using UnityEngine;
using UnityEditor;
using Mirror;
using BhopGame.Maps;
using BhopGame.Net;
using BhopGame.Player;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// Ag kurulumunu OLCEREK denetler (play mode gerekmez).
    /// "Yesil log kanit degildir" — burada her satir gercek bir degeri yazdirir.
    /// </summary>
    public static class NetworkSetupAudit
    {
        public const string NetworkPlayerPath  = "Assets/BhopGame/Prefabs/Player/NetworkPlayer.prefab";
        public const string NetworkManagerPath = "Assets/BhopGame/Prefabs/Net/BhopNetworkManager.prefab";
        public const string ConfigPath         = "Assets/BhopGame/Resources/BhopBootstrapConfig.asset";
        public const int PlayerLayer = 3;

        [MenuItem("Tools/Bhop/Audit Network Setup", priority = 40)]
        public static void RunMenu()
        {
            Debug.Log(RunAll());
        }

        public static string RunAll()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== FAZ 3 — AG KURULUMU DENETIMI ===");

            AuditPlayerPrefab(sb);
            AuditManagerPrefab(sb);
            AuditCollision(sb);
            AuditRoleGate(sb);

            return sb.ToString();
        }

        // ------------------------------------------------------------------ oyuncu prefab'i

        static void AuditPlayerPrefab(StringBuilder sb)
        {
            sb.AppendLine();
            sb.AppendLine("[1] NetworkPlayer.prefab");

            var go = AssetDatabase.LoadAssetAtPath<GameObject>(NetworkPlayerPath);
            if (go == null) { sb.AppendLine("  !! prefab yok: " + NetworkPlayerPath); return; }

            sb.AppendLine("  variant mi           : " +
                          (PrefabUtility.GetPrefabAssetType(go) == PrefabAssetType.Variant) +
                          "  (temel: " + Base(go) + ")");

            var id = go.GetComponent<NetworkIdentity>();
            sb.AppendLine("  NetworkIdentity      : " + (id != null));

            var nt = go.GetComponent<NetworkTransformBase>();
            if (nt == null) sb.AppendLine("  !! NetworkTransform YOK");
            else
            {
                sb.AppendLine("  NetworkTransform tipi: " + nt.GetType().Name);
                sb.AppendLine("  syncDirection        : " + nt.syncDirection +
                              (nt.syncDirection == SyncDirection.ClientToServer ? "  (client-auth ✔)" : "  !! ClientToServer olmali"));
                sb.AppendLine("  syncInterval         : " + nt.syncInterval.ToString("F4") + " sn  = " +
                              (nt.syncInterval > 0f ? (1f / nt.syncInterval).ToString("F0") : "0") + " Hz");
                sb.AppendLine("  syncPosition/rot/scl : " + nt.syncPosition + " / " + nt.syncRotation + " / " + nt.syncScale);
                sb.AppendLine("  interpolatePosition  : " + nt.interpolatePosition);
            }

            var sync = go.GetComponent<MirrorTransformSync>();
            sb.AppendLine("  IPlayerStateSync      : " + (sync != null ? sync.GetType().Name : "YOK") +
                          "  (arayuz: " + (sync is IPlayerStateSync) + ")");

            var np = go.GetComponent<NetworkPlayer>();
            if (np == null) sb.AppendLine("  !! NetworkPlayer YOK");
            else
            {
                sb.AppendLine("  NetworkPlayer baglari: Controller=" + (np.Controller != null) +
                              " Input=" + (np.InputReader != null) +
                              " Movement=" + (np.Movement != null) +
                              " Checkpoints=" + (np.Checkpoints != null) +
                              " Guard=" + (np.Guard != null) +
                              " Kamera=" + (np.CameraRoot != null) +
                              " Govde=" + (np.Visual != null));
            }

            sb.AppendLine("  layer                : " + go.layer + " (" + LayerMask.LayerToName(go.layer) + ")");
        }

        static string Base(GameObject variant)
        {
            var parent = PrefabUtility.GetCorrespondingObjectFromSource(variant);
            return parent != null ? parent.name : "-";
        }

        // ------------------------------------------------------------------ yonetici prefab'i

        static void AuditManagerPrefab(StringBuilder sb)
        {
            sb.AppendLine();
            sb.AppendLine("[2] BhopNetworkManager.prefab");

            var go = AssetDatabase.LoadAssetAtPath<GameObject>(NetworkManagerPath);
            if (go == null) { sb.AppendLine("  !! prefab yok: " + NetworkManagerPath); return; }

            var nm = go.GetComponent<BhopNetworkManager>();
            if (nm == null) { sb.AppendLine("  !! BhopNetworkManager YOK"); return; }

            float sendInterval = 1f / nm.sendRate;
            double bufferMs = nm.snapshotSettings.bufferTimeMultiplier * sendInterval * 1000.0;

            sb.AppendLine("  transport            : " + (nm.transport != null ? nm.transport.GetType().Name : "YOK"));
            sb.AppendLine("  sendRate             : " + nm.sendRate + " Hz  (spec: 30-60)");
            sb.AppendLine("  bufferTimeMultiplier : " + nm.snapshotSettings.bufferTimeMultiplier.ToString("F1") +
                          "  → interpolation tamponu " + bufferMs.ToString("F0") + " ms  (spec: ~100 ms)");
            sb.AppendLine("  playerPrefab         : " + (nm.playerPrefab != null ? nm.playerPrefab.name : "YOK") +
                          "  NetworkIdentity=" + (nm.playerPrefab != null && nm.playerPrefab.GetComponent<NetworkIdentity>() != null));
            sb.AppendLine("  autoCreatePlayer     : " + nm.autoCreatePlayer + ", maxConnections=" + nm.maxConnections);

            var cfg = AssetDatabase.LoadAssetAtPath<BhopBootstrapConfig>(ConfigPath);
            sb.AppendLine("  bootstrap baglantisi : " +
                          (cfg != null && cfg.NetworkManagerPrefab == go ? "bagli ✔" : "!! BhopBootstrapConfig'e bagli degil"));
        }

        // ------------------------------------------------------------------ carpismasizlik

        static void AuditCollision(StringBuilder sb)
        {
            sb.AppendLine();
            sb.AppendLine("[3] Oyuncular birbirine carpmiyor (spec §4.2)");

            bool ignored = Physics.GetIgnoreLayerCollision(PlayerLayer, PlayerLayer);
            sb.AppendLine("  layer " + PlayerLayer + " (" + LayerMask.LayerToName(PlayerLayer) + ") ↔ ayni layer: " +
                          (ignored ? "KAPALI ✔" : "!! ACIK — oyuncular birbirine carpar"));

            // Movement'in dunya maskesi de oyuncu layer'ini disliyor mu?
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(NetworkPlayerPath);
            var hull = prefab != null ? prefab.GetComponent<BhopGame.Movement.PlayerHull>() : null;
            if (hull != null)
            {
                bool excluded = (hull.WorldMask.value & (1 << PlayerLayer)) == 0;
                sb.AppendLine("  PlayerHull.WorldMask : " + hull.WorldMask.value +
                              " → oyuncu layer'i " + (excluded ? "haric ✔" : "!! dahil"));
            }
        }

        // ------------------------------------------------------------------ yetki kapisi

        /// <summary>
        /// Ag baglantisi olmadan yetki kapisini olcer: ayni prefab'i iki kez kurup
        /// birini "yerel" birini "uzak" role sokuyoruz ve HANGI bilesenlerin acik
        /// kaldigini sayiyoruz. Iki kamera / iki AudioListener hatasi buradan yakalanir.
        /// </summary>
        static void AuditRoleGate(StringBuilder sb)
        {
            sb.AppendLine();
            sb.AppendLine("[4] Yetki kapisi — ayni prefab, iki rol");

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(NetworkPlayerPath);
            if (prefab == null) { sb.AppendLine("  !! prefab yok"); return; }

            var a = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            var b = (GameObject)PrefabUtility.InstantiatePrefab(prefab);

            var npA = a.GetComponent<NetworkPlayer>();
            var npB = b.GetComponent<NetworkPlayer>();
            npA.ApplyRole(true);    // yerel
            npB.ApplyRole(false);   // uzak

            sb.AppendLine("                          yerel    uzak");
            sb.AppendLine(Row("girdi kabul (AcceptInput)", npA.Controller.AcceptInput, npB.Controller.AcceptInput));
            sb.AppendLine(Row("PlayerController", npA.Controller.enabled, npB.Controller.enabled));
            sb.AppendLine(Row("PlayerInputReader", npA.InputReader.enabled, npB.InputReader.enabled));
            sb.AppendLine(Row("PlayerCheckpoints", npA.Checkpoints.enabled, npB.Checkpoints.enabled));
            sb.AppendLine(Row("PlayerRespawnGuard", npA.Guard.enabled, npB.Guard.enabled));
            sb.AppendLine(Row("kamera + AudioListener", npA.CameraRoot.activeSelf, npB.CameraRoot.activeSelf));
            sb.AppendLine(Row("govde gorunur", npA.Visual.activeSelf, npB.Visual.activeSelf));

            int camsIfBothSpawned = (npA.CameraRoot.activeSelf ? 1 : 0) + (npB.CameraRoot.activeSelf ? 1 : 0);
            sb.AppendLine("  → iki oyuncu sahnedeyken aktif kamera sayisi: " + camsIfBothSpawned +
                          (camsIfBothSpawned == 1 ? "  ✔ (tam olarak 1 olmali)" : "  !! 1 olmali"));

            Object.DestroyImmediate(a);
            Object.DestroyImmediate(b);
        }

        static string Row(string label, bool local, bool remote)
        {
            return string.Format("  {0,-26} {1,-8} {2}", label, local ? "acik" : "kapali", remote ? "acik" : "kapali");
        }
    }
}
