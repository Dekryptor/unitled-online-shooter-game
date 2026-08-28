using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using BhopGame.UI;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// Ana menu sahnesini kurar ve Build Settings'te **0. sahne** yapar —
    /// yani oyun her acildiginda buradan baslar.
    ///
    /// Menu sahnesinde harita yok: sadece bir kamera, bir ses dinleyici ve
    /// menunun kendisi. Steam de burada ayaga kalkar ki "OYUN KUR" dugmesi
    /// menuden basilabilsin.
    ///
    /// Menu: Tools → Bhop → Ana Menuyu Kur
    /// </summary>
    public static class MainMenuSetup
    {
        const string ScenePath = "Assets/Scenes/MainMenu.unity";
        const string LobbyScene = "css_dust2se_go";
        const string NetPrefab = "Assets/BhopGame/Prefabs/Net/BhopNetworkManager.prefab";

        [MenuItem("Tools/Bhop/Ana Menuyu Kur", priority = 51)]
        public static void RunMenu()
        {
            Debug.Log(Run());
        }

        public static string Run()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== ANA MENU KURULUMU ===");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // --- kamera ---
            var camGo = new GameObject("MenuCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.06f, 0.08f);
            cam.cullingMask = 0;                 // menude cizilecek 3B nesne yok
            camGo.AddComponent<AudioListener>();
            camGo.tag = "MainCamera";

            // --- menu ---
            var menuGo = new GameObject("MainMenu");
            var menu = menuGo.AddComponent<MainMenuUI>();
            menu.LobbyScene = LobbyScene;

            // --- ag/Steam ---
            // Menuden Steam lobisi acilabilmesi icin NetworkManager burada da olmali.
            var netPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(NetPrefab);
            if (netPrefab != null)
            {
                var net = (GameObject)PrefabUtility.InstantiatePrefab(netPrefab);
                net.name = "BhopNetworkManager";
                sb.AppendLine("ag yoneticisi menude de var (Steam lobisi menuden acilabilsin diye)");
            }
            else sb.AppendLine("UYARI: ag prefab'i bulunamadi — 'OYUN KUR' calismaz");

            EditorSceneManager.SaveScene(scene, ScenePath);
            sb.AppendLine("sahne: " + ScenePath);

            int index = MakeFirstInBuild(ScenePath);
            sb.AppendLine("Build Settings sirasi: " + DescribeBuildScenes());
            sb.AppendLine("ana menu index = " + index + "  (0 olmali — oyun buradan acilir)");

            AssetDatabase.SaveAssets();
            return sb.ToString();
        }

        /// <summary>Sahneyi Build Settings'in EN BASINA koyar.</summary>
        static int MakeFirstInBuild(string scenePath)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => string.Equals(s.path, scenePath,
                                                System.StringComparison.OrdinalIgnoreCase));
            scenes.Insert(0, new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            return 0;
        }

        static string DescribeBuildScenes()
        {
            var names = new List<string>();
            var scenes = EditorBuildSettings.scenes;
            for (int i = 0; i < scenes.Length; i++)
                names.Add(i + ":" + System.IO.Path.GetFileNameWithoutExtension(scenes[i].path));
            return string.Join("  ", names.ToArray());
        }
    }
}
