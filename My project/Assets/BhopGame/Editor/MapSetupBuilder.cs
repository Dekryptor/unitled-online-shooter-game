using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEditor;
using BhopGame.Maps;
using BhopGame.Movement;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// Harita akisinin varliklarini uretir: her harita icin MapDefinition, sirali MapRotation,
    /// Resources altindaki BhopBootstrapConfig ve Build Settings sahne listesi.
    /// Idempotent — tekrar calistirilabilir.
    /// </summary>
    public static class MapSetupBuilder
    {
        const string MapFolder = "Assets/BhopGame/Settings/Maps";
        const string ResourcesFolder = "Assets/BhopGame/Resources";
        const string RotationPath = MapFolder + "/MapRotation.asset";
        const string BootstrapPath = ResourcesFolder + "/BhopBootstrapConfig.asset";
        const string LibraryPath = "Assets/BhopGame/Settings/Movement/MovementPresets.asset";

        /// <summary>Oynanma sirasi: once bhop haritalari, sonra dust2 ve mirage.</summary>
        static readonly (string scene, string display, string preset)[] Maps =
        {
            ("bhop_minecraft_Dario000", "bhop_minecraft",   "bhop"),
            ("bhop_pasable",            "bhop_pasable",     "bhop"),
            ("bhop_ytt_neon_light",     "bhop_neon_light",  "bhop"),
            ("css_dust2se_go",          "dust2",            "bhop"),
            ("de_mirage_cs2",           "mirage",           "bhop"),
        };

        const string SceneDir = "Assets/Scenes/CS16/";

        [MenuItem("Tools/Bhop/Build Map Rotation", priority = 24)]
        public static void BuildMenu()
        {
            Debug.Log(BuildAll());
        }

        public static string BuildAll()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== Harita akisi kurulumu ===");

            EnsureFolder(MapFolder);
            EnsureFolder(ResourcesFolder);

            var lib = AssetDatabase.LoadAssetAtPath<MovementPresetLibrary>(LibraryPath);
            if (lib == null) return "HATA: preset kutuphanesi yok → " + LibraryPath;

            // --- MapDefinition'lar ---
            var defs = new List<MapDefinition>();
            foreach (var m in Maps)
            {
                string scenePath = SceneDir + m.scene + ".unity";
                var sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath);
                if (sceneAsset == null)
                {
                    sb.AppendLine("  ATLANDI (sahne yok): " + scenePath);
                    continue;
                }

                string defPath = MapFolder + "/" + m.scene + ".asset";
                var def = AssetDatabase.LoadAssetAtPath<MapDefinition>(defPath);
                bool created = def == null;
                if (created)
                {
                    def = ScriptableObject.CreateInstance<MapDefinition>();
                    AssetDatabase.CreateAsset(def, defPath);
                }

                def.SceneAsset = sceneAsset;
                def.SceneName = m.scene;
                def.ScenePath = scenePath;
                def.DisplayName = m.display;
                def.MovementPreset = lib.Find(m.preset);
                def.SpawnMode = SpawnSelection.FirstSpawnPoint;
                def.SpawnHeightOffset = 0f;
                EditorUtility.SetDirty(def);

                defs.Add(def);
                sb.AppendLine(string.Format("  {0} map {1,-24} sahne={2,-26} preset={3}",
                              created ? "+" : "~", m.display, m.scene, def.MovementPreset.DisplayName));
            }

            // --- MapRotation ---
            var rotation = AssetDatabase.LoadAssetAtPath<MapRotation>(RotationPath);
            if (rotation == null)
            {
                rotation = ScriptableObject.CreateInstance<MapRotation>();
                AssetDatabase.CreateAsset(rotation, RotationPath);
            }
            rotation.Maps = defs;
            rotation.Loop = true;
            EditorUtility.SetDirty(rotation);
            sb.AppendLine("  rotasyon: " + defs.Count + " harita, loop=acik → " + RotationPath);

            // --- BhopBootstrapConfig (Resources) ---
            var config = AssetDatabase.LoadAssetAtPath<BhopBootstrapConfig>(BootstrapPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<BhopBootstrapConfig>();
                AssetDatabase.CreateAsset(config, BootstrapPath);
            }
            config.PlayerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MovementTestSceneBuilder.PlayerPrefabPath);
            config.HudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/BhopGame/Prefabs/UI/Hud.prefab");
            config.Rotation = rotation;
            config.PresetLibrary = lib;
            config.AutoBootstrap = true;
            config.IgnoredScenes = new[] { "MovementTest" };
            EditorUtility.SetDirty(config);
            sb.AppendLine("  bootstrap: " + BootstrapPath
                          + " (player=" + (config.PlayerPrefab != null ? "ok" : "NULL !!")
                          + ", hud=" + (config.HudPrefab != null ? "ok" : "NULL !!") + ")");

            sb.AppendLine(SyncBuildSettings(defs));
            sb.AppendLine(SetPresetHotkeyToF2());

            AssetDatabase.SaveAssets();
            return sb.ToString();
        }

        /// <summary>Rotasyondaki sahneleri Build Settings'e ekler — LoadScene bunu gerektirir.</summary>
        static string SyncBuildSettings(List<MapDefinition> defs)
        {
            var scenes = new List<EditorBuildSettingsScene>();
            var seen = new HashSet<string>();

            foreach (var d in defs)
            {
                if (d == null || string.IsNullOrEmpty(d.ScenePath) || !seen.Add(d.ScenePath)) continue;
                scenes.Add(new EditorBuildSettingsScene(d.ScenePath, true));
            }

            // Test sahnesini de listede tut (Play'e basmak icin sart degil ama build'de isine yarar).
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(MovementTestSceneBuilder.ScenePath) != null
                && seen.Add(MovementTestSceneBuilder.ScenePath))
                scenes.Add(new EditorBuildSettingsScene(MovementTestSceneBuilder.ScenePath, true));

            EditorBuildSettings.scenes = scenes.ToArray();
            return "  build settings: " + scenes.Count + " sahne kayitli";
        }

        /// <summary>F1 harita gecisine verildi — preset dongusu F2'ye tasiniyor.</summary>
        static string SetPresetHotkeyToF2()
        {
            string path = MovementTestSceneBuilder.PlayerPrefabPath;
            var root = PrefabUtility.LoadPrefabContents(path);
            if (root == null) return "  oyuncu prefab: yuklenemedi";

            var sw = root.GetComponent<MovementPresetSwitcher>();
            string result;
            if (sw == null)
            {
                result = "  oyuncu prefab: MovementPresetSwitcher yok";
            }
            else
            {
                sw.CycleKey = UnityEngine.InputSystem.Key.F2;
                PrefabUtility.SaveAsPrefabAsset(root, path);
                result = "  kisayollar: F1 = siradaki harita, F3 = onceki harita, F2 = preset dongusu";
            }
            PrefabUtility.UnloadPrefabContents(root);
            return result;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string[] parts = path.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }
    }
}
