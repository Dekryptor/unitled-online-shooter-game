using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using TMPro;
using BhopGame.Movement;
using BhopGame.UI;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// Faz 2 varliklarini uretir: movement preset'leri, preset kutuphanesi ve HUD prefab'i.
    /// Idempotent — tekrar calistirmak mevcut varliklari bozmaz, eksikleri tamamlar.
    /// </summary>
    public static class BhopSetupWizard
    {
        const string PresetFolder = "Assets/BhopGame/Settings/Movement";
        const string BhopPath = PresetFolder + "/bhop.asset";
        const string SurfPath = PresetFolder + "/surf.asset";
        const string VanillaPath = PresetFolder + "/csgo_vanilla.asset";
        const string LibraryPath = PresetFolder + "/MovementPresets.asset";
        const string HudPrefabPath = "Assets/BhopGame/Prefabs/UI/Hud.prefab";

        [MenuItem("Tools/Bhop/Build Presets + HUD", priority = 22)]
        public static void BuildMenu()
        {
            Debug.Log(BuildAll());
        }

        public static string BuildAll()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("=== Faz 2 kurulumu ===");
            sb.AppendLine(BuildPresets());
            sb.AppendLine(BuildHudPrefab());
            sb.AppendLine(WirePlayerPrefab());
            AssetDatabase.SaveAssets();
            return sb.ToString();
        }

        // ------------------------------------------------------------------ preset'ler

        public static string BuildPresets()
        {
            var sb = new System.Text.StringBuilder();

            var bhop = LoadOrCreate(BhopPath);
            bhop.DisplayName = "bhop";
            bhop.AirAccelerate = 100f;
            bhop.AutoHop = true;
            EditorUtility.SetDirty(bhop);

            // surf: yuksek airaccelerate, rampada kontrol icin. Autohop acik.
            var surf = LoadOrCreate(SurfPath);
            surf.DisplayName = "surf";
            surf.AirAccelerate = 150f;
            surf.AutoHop = true;
            EditorUtility.SetDirty(surf);

            // csgo_vanilla: CS:GO'nun kendi ayari. Autohop YOK — her ziplama icin space birakilmali.
            var vanilla = LoadOrCreate(VanillaPath);
            vanilla.DisplayName = "csgo_vanilla";
            vanilla.AirAccelerate = 12f;
            vanilla.AutoHop = false;
            EditorUtility.SetDirty(vanilla);

            var lib = AssetDatabase.LoadAssetAtPath<MovementPresetLibrary>(LibraryPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<MovementPresetLibrary>();
                AssetDatabase.CreateAsset(lib, LibraryPath);
            }
            lib.Presets.Clear();
            lib.Presets.Add(bhop);
            lib.Presets.Add(surf);
            lib.Presets.Add(vanilla);
            lib.Default = bhop;
            EditorUtility.SetDirty(lib);

            foreach (var p in lib.Presets)
                sb.AppendLine(string.Format("  preset {0,-12} airaccel={1,-5} autohop={2,-5} accel={3} friction={4} runspeed={5}",
                              p.DisplayName, p.AirAccelerate, p.AutoHop, p.Accelerate, p.Friction, p.RunSpeed));
            sb.Append("  kutuphane: " + LibraryPath + " (" + lib.Count + " preset, varsayilan=" + lib.Default.DisplayName + ")");
            return sb.ToString();
        }

        static SourceMovementConfig LoadOrCreate(string path)
        {
            var asset = AssetDatabase.LoadAssetAtPath<SourceMovementConfig>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<SourceMovementConfig>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        // ------------------------------------------------------------------ HUD

        public static string BuildHudPrefab()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath) != null)
                return "  HUD prefab: zaten var → " + HudPrefabPath;

            var root = new GameObject("Hud", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var speed = MakeLabel(root.transform, "SpeedLabel", 96f, new Vector2(0f, 120f),
                                  new Vector2(700f, 120f), FontStyles.Bold, Color.white);
            var state = MakeLabel(root.transform, "StateLabel", 26f, new Vector2(0f, 86f),
                                  new Vector2(700f, 36f), FontStyles.Normal, new Color(0.75f, 0.8f, 0.85f));
            var preset = MakeLabel(root.transform, "PresetLabel", 22f, new Vector2(0f, 52f),
                                   new Vector2(700f, 32f), FontStyles.Normal, new Color(0.55f, 0.58f, 0.62f));

            var hud = root.AddComponent<HudUI>();
            hud.SpeedLabel = speed;
            hud.StateLabel = state;
            hud.PresetLabel = preset;
            hud.AutoFindTarget = true;

            PrefabUtility.SaveAsPrefabAsset(root, HudPrefabPath);
            Object.DestroyImmediate(root);
            return "  HUD prefab: olusturuldu → " + HudPrefabPath;
        }

        static TMP_Text MakeLabel(Transform parent, string name, float fontSize, Vector2 anchoredPos,
                                  Vector2 size, FontStyles style, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);      // alt-orta
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            var text = go.AddComponent<TextMeshProUGUI>();
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            text.text = "0";
            return text;
        }

        // ------------------------------------------------------------------ oyuncu prefab'i

        public static string WirePlayerPrefab()
        {
            string path = MovementTestSceneBuilder.PlayerPrefabPath;
            var lib = AssetDatabase.LoadAssetAtPath<MovementPresetLibrary>(LibraryPath);
            if (lib == null) return "  oyuncu prefab: kutuphane yok, atlandi";

            var root = PrefabUtility.LoadPrefabContents(path);
            if (root == null) return "  oyuncu prefab: yuklenemedi → " + path;

            var switcher = root.GetComponent<MovementPresetSwitcher>();
            bool added = switcher == null;
            if (added) switcher = root.AddComponent<MovementPresetSwitcher>();

            switcher.Library = lib;
            switcher.Movement = root.GetComponent<SourcePlayerMovement>();
            switcher.CycleKey = UnityEngine.InputSystem.Key.F1;

            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);

            return "  oyuncu prefab: MovementPresetSwitcher " + (added ? "eklendi" : "guncellendi")
                   + " (kutuphane=" + lib.Count + " preset, tus=F1)";
        }

        // ------------------------------------------------------------------ sahne

        /// <summary>Acik sahneye HUD prefab'ini ekler (yoksa).</summary>
        public static string EnsureHudInScene()
        {
            var existing = Object.FindAnyObjectByType<HudUI>();
            if (existing != null) return "  sahne HUD: zaten var";

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath);
            if (prefab == null) return "  sahne HUD: prefab yok";

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            inst.name = "Hud";
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(inst.scene);
            return "  sahne HUD: eklendi";
        }
    }
}
