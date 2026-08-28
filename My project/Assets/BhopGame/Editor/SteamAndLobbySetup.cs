using System.Collections.Generic;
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
    /// Steam katmanini, oyuncu renklerini ve dust2 lobisini kurar.
    /// Idempotent — tekrar calistirmak guvenli.
    /// </summary>
    public static class SteamAndLobbySetup
    {
        const string PlayerPrefabPath  = "Assets/BhopGame/Prefabs/Player/Player.prefab";
        const string NetPlayerPath     = "Assets/BhopGame/Prefabs/Player/NetworkPlayer.prefab";
        const string ManagerPrefabPath = "Assets/BhopGame/Prefabs/Net/BhopNetworkManager.prefab";
        const string PalettePath       = "Assets/BhopGame/Settings/Player/PlayerColors.asset";
        const string RotationPath      = "Assets/BhopGame/Settings/Maps/MapRotation.asset";
        const string DustScene         = "css_dust2se_go";

        [MenuItem("Tools/Bhop/Setup Steam + Lobby + Colors", priority = 43)]
        public static void RunMenu()
        {
            Debug.Log(RunAll());
        }

        public static string RunAll()
        {
            if (EditorApplication.isPlaying) { return "Once play mode'dan cik."; }

            var sb = new StringBuilder();
            sb.AppendLine("=== STEAM + LOBI + RENK KURULUMU ===");

            var palette = EnsurePalette(sb);
            SetUpPlayerPrefab(palette, sb);
            SetUpManagerPrefab(palette, sb);
            ReorderRotation(sb);
            ReorderBuildSettings(sb);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return sb.ToString();
        }

        // ------------------------------------------------------------------ palet

        static PlayerColorPalette EnsurePalette(StringBuilder sb)
        {
            var palette = AssetDatabase.LoadAssetAtPath<PlayerColorPalette>(PalettePath);
            if (palette == null)
            {
                if (!AssetDatabase.IsValidFolder("Assets/BhopGame/Settings/Player"))
                    AssetDatabase.CreateFolder("Assets/BhopGame/Settings", "Player");

                palette = ScriptableObject.CreateInstance<PlayerColorPalette>();
                AssetDatabase.CreateAsset(palette, PalettePath);
            }
            sb.AppendLine("[1] renk paleti: " + palette.Count + " renk — " + PalettePath);
            return palette;
        }

        // ------------------------------------------------------------------ oyuncu prefab'i

        /// <summary>
        /// PlayerAppearance'i TEMEL prefab'a ekliyoruz; NetworkPlayer variant'i miras aliyor.
        /// Boylece tek oyunculu test sahnesinde de renk uygulanabiliyor.
        /// </summary>
        static void SetUpPlayerPrefab(PlayerColorPalette palette, StringBuilder sb)
        {
            var root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);

            var appearance = root.GetComponent<PlayerAppearance>();
            if (appearance == null) appearance = root.AddComponent<PlayerAppearance>();
            appearance.Palette = palette;

            var visual = root.transform.Find("Visual");
            appearance.Targets = visual != null
                ? visual.GetComponentsInChildren<Renderer>(true)
                : root.GetComponentsInChildren<Renderer>(true);

            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            PrefabUtility.UnloadPrefabContents(root);

            var check = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var a = check.GetComponent<PlayerAppearance>();
            sb.AppendLine("[2] Player.prefab → PlayerAppearance eklendi, hedef renderer=" +
                          (a != null && a.Targets != null ? a.Targets.Length : 0) +
                          ", palet bagli=" + (a != null && a.Palette != null));

            var netCheck = AssetDatabase.LoadAssetAtPath<GameObject>(NetPlayerPath);
            var np = netCheck != null ? netCheck.GetComponent<NetworkPlayer>() : null;
            if (np != null)
            {
                sb.AppendLine("    NetworkPlayer.prefab (variant) Appearance goruyor mu: " +
                              (netCheck.GetComponent<PlayerAppearance>() != null));
            }
        }

        // ------------------------------------------------------------------ ag yoneticisi

        static void SetUpManagerPrefab(PlayerColorPalette palette, StringBuilder sb)
        {
            var root = PrefabUtility.LoadPrefabContents(ManagerPrefabPath);

            // Eski Mirror HUD'i yerine kendi panelimiz.
            var oldHud = root.GetComponent<NetworkManagerHUD>();
            if (oldHud != null) Object.DestroyImmediate(oldHud, true);
            if (root.GetComponent<BhopNetHud>() == null) root.AddComponent<BhopNetHud>();

            if (root.GetComponent<SteamRuntime>() == null) root.AddComponent<SteamRuntime>();
            if (root.GetComponent<SteamLobbyManager>() == null) root.AddComponent<SteamLobbyManager>();

            var kcp = root.GetComponent<kcp2k.KcpTransport>();
            var fizzy = root.GetComponent<Mirror.FizzySteam.FizzySteamworks>();
            if (fizzy == null) fizzy = root.AddComponent<Mirror.FizzySteam.FizzySteamworks>();

            var nm = root.GetComponent<BhopNetworkManager>();
            nm.DirectTransport = kcp;
            nm.SteamTransport = fizzy;
            nm.PreferredTransport = BhopNetworkManager.TransportMode.Auto;
            nm.ColorPalette = palette;

            PrefabUtility.SaveAsPrefabAsset(root, ManagerPrefabPath);
            PrefabUtility.UnloadPrefabContents(root);

            var check = AssetDatabase.LoadAssetAtPath<GameObject>(ManagerPrefabPath);
            var c = check.GetComponent<BhopNetworkManager>();
            sb.AppendLine("[3] BhopNetworkManager.prefab");
            sb.AppendLine("    Steam transport : " + (c.SteamTransport != null ? c.SteamTransport.GetType().Name : "YOK"));
            sb.AppendLine("    IP transport    : " + (c.DirectTransport != null ? c.DirectTransport.GetType().Name : "YOK"));
            sb.AppendLine("    secim modu      : " + c.PreferredTransport);
            sb.AppendLine("    renk paleti     : " + (c.ColorPalette != null ? c.ColorPalette.Count + " renk" : "YOK"));
            sb.AppendLine("    SteamRuntime    : " + (check.GetComponent<SteamRuntime>() != null) +
                          ", SteamLobbyManager: " + (check.GetComponent<SteamLobbyManager>() != null) +
                          ", panel: " + (check.GetComponent<BhopNetHud>() != null));
        }

        // ------------------------------------------------------------------ rotasyon

        /// <summary>dust2'yi rotasyonun basina alir; geri kalanin sirasi korunur.</summary>
        static void ReorderRotation(StringBuilder sb)
        {
            var rotation = AssetDatabase.LoadAssetAtPath<MapRotation>(RotationPath);
            if (rotation == null || rotation.Maps == null) { sb.AppendLine("[4] MapRotation yok"); return; }

            var list = new List<MapDefinition>(rotation.Maps);
            int dust = list.FindIndex(m => m != null && m.SceneName == DustScene);
            if (dust < 0) { sb.AppendLine("[4] rotasyonda dust2 yok!"); return; }

            var d = list[dust];
            list.RemoveAt(dust);
            list.Insert(0, d);
            rotation.Maps = list;
            EditorUtility.SetDirty(rotation);

            sb.AppendLine("[4] harita sirasi:");
            for (int i = 0; i < list.Count; i++)
                sb.AppendLine("    " + (i + 1) + ". " + (list[i] != null ? list[i].Label + "  (" + list[i].SceneName + ")" : "?"));
        }

        /// <summary>
        /// Build Settings'te dust2'yi 0. sahne yapar — build edilmis oyun her acildiginda
        /// buradan baslar.
        /// </summary>
        static void ReorderBuildSettings(StringBuilder sb)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            int dust = scenes.FindIndex(s => s.path.EndsWith("/" + DustScene + ".unity"));
            if (dust < 0) { sb.AppendLine("[5] Build Settings'te dust2 yok!"); return; }

            var d = scenes[dust];
            scenes.RemoveAt(dust);
            scenes.Insert(0, d);
            EditorBuildSettings.scenes = scenes.ToArray();

            sb.AppendLine("[5] Build Settings (0. sahne oyun acilisinda yuklenir):");
            for (int i = 0; i < scenes.Count; i++)
                sb.AppendLine("    " + i + ". " + System.IO.Path.GetFileNameWithoutExtension(scenes[i].path) +
                              (scenes[i].enabled ? "" : "  (kapali)"));
        }
    }
}
