// -----------------------------------------------------------------------------
//  CS16Importer - BSPImporterWindow.cs  (Editor only)
//  Tools -> CS 1.6 Map Importer
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace CS16Importer.EditorTools
{
    public class BSPImporterWindow : EditorWindow
    {
        const string PrefBsp = "CS16Importer.BspPath";
        const string PrefWad = "CS16Importer.WadFolder";

        string _bspPath = "";
        string _wadFolder = "";
        bool _createScene = true;
        bool _openSceneAfter = false;

        BspImportOptions _options = new BspImportOptions();
        Vector2 _logScroll;
        Vector2 _mapScroll;
        readonly List<string> _log = new List<string>();

        readonly List<string> _foundMaps = new List<string>();
        readonly List<bool> _foundSelected = new List<bool>();
        bool _mapsScanned;

        bool _showAdvanced;

        [MenuItem("Tools/CS 1.6 Map Importer", false, 10)]
        public static void Open()
        {
            var w = GetWindow<BSPImporterWindow>(false, "CS 1.6 Map Importer");
            w.minSize = new Vector2(460, 560);
            w.Show();
        }

        void OnEnable()
        {
            _bspPath = EditorPrefs.GetString(PrefBsp, "");
            _wadFolder = EditorPrefs.GetString(PrefWad, "");
            if (!_mapsScanned) ScanMaps();
        }

        void OnGUI()
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("GoldSrc BSP v30 -> Unity", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Half-Life / Counter-Strike 1.6 haritalarini (.bsp) geometri, texture, lightmap, " +
                "isik, collider ve spawn noktalari ile birlikte Unity'e aktarir.",
                MessageType.None);

            DrawFileSection();
            EditorGUILayout.Space(6);
            DrawOptions();
            EditorGUILayout.Space(6);
            DrawImportButtons();
            EditorGUILayout.Space(6);
            DrawMapList();
            EditorGUILayout.Space(6);
            DrawLog();
        }

        // ---------------------------------------------------------------------

        void DrawFileSection()
        {
            EditorGUILayout.LabelField("Kaynak", EditorStyles.boldLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Harita (.bsp)", GUILayout.Width(95));
                EditorGUILayout.SelectableLabel(
                    string.IsNullOrEmpty(_bspPath) ? "(secilmedi)" : _bspPath,
                    EditorStyles.textField, GUILayout.Height(18));
                if (GUILayout.Button("Sec...", GUILayout.Width(60)))
                {
                    string start = Directory.Exists(DefaultMapsFolder) ? DefaultMapsFolder : Application.dataPath;
                    string p = EditorUtility.OpenFilePanel("Harita Dosyasi Sec", start, "bsp");
                    if (!string.IsNullOrEmpty(p))
                    {
                        _bspPath = p;
                        EditorPrefs.SetString(PrefBsp, p);
                    }
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("WAD klasoru", GUILayout.Width(95));
                EditorGUILayout.SelectableLabel(
                    string.IsNullOrEmpty(_wadFolder) ? "(otomatik: harita yani + Assets/Maps)" : _wadFolder,
                    EditorStyles.textField, GUILayout.Height(18));
                if (GUILayout.Button("Sec...", GUILayout.Width(60)))
                {
                    string p = EditorUtility.OpenFolderPanel("WAD Klasoru Sec", Application.dataPath, "");
                    if (!string.IsNullOrEmpty(p))
                    {
                        _wadFolder = p;
                        EditorPrefs.SetString(PrefWad, p);
                    }
                }
                if (GUILayout.Button("X", GUILayout.Width(22)))
                {
                    _wadFolder = "";
                    EditorPrefs.SetString(PrefWad, "");
                }
            }
        }

        void DrawOptions()
        {
            EditorGUILayout.LabelField("Ayarlar", EditorStyles.boldLabel);

            _options.Scale = EditorGUILayout.FloatField(
                new GUIContent("Olcek", "0.0254 = 1 GoldSrc birimi (inc) -> 1 Unity birimi (metre). " +
                                        "1.0 = Source birimi birebir korunur (CS:GO movement sabitleri icin)."),
                _options.Scale);
            if (_options.Scale <= 0f) _options.Scale = BspConst.InchToMeter;

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("1:1 Source (1.0)",
                        "Movement sabitleri donusturulmeden kullanilir."), EditorStyles.miniButtonLeft))
                    _options.Scale = 1f;
                if (GUILayout.Button(new GUIContent("Gercek olcek (0.0254)",
                        "1 inc -> 1 metre."), EditorStyles.miniButtonRight))
                    _options.Scale = BspConst.InchToMeter;
            }

            _options.AutoDetectMapKind = EditorGUILayout.Toggle(
                new GUIContent("Harita turunu otomatik bul",
                               "Harita adi bhop_/surf_/kz_ ile basliyorsa Bhop, degilse Normal."),
                _options.AutoDetectMapKind);
            using (new EditorGUI.DisabledScope(_options.AutoDetectMapKind))
            {
                _options.MapKind = (BspMapKind)EditorGUILayout.EnumPopup(
                    new GUIContent("Harita turu",
                                   "Bhop = start/finish/checkpoint zone'lari ve run timer beklenir. " +
                                   "Normal = zamanlamasiz serbest harita."),
                    _options.MapKind);
            }

            _options.BuildLightmaps = EditorGUILayout.Toggle("Lightmap olustur", _options.BuildLightmaps);
            using (new EditorGUI.DisabledScope(!_options.BuildLightmaps))
            {
                _options.LightmapShaderScale = EditorGUILayout.Slider("Lightmap parlakligi", _options.LightmapShaderScale, 0.5f, 6f);
            }

            _options.CreateColliders = EditorGUILayout.Toggle("Collider ekle", _options.CreateColliders);
            _options.CreateBrushEntities = EditorGUILayout.Toggle("Brush entity'ler (func_*)", _options.CreateBrushEntities);
            _options.CreateTriggers = EditorGUILayout.Toggle("Trigger/checkpoint hacimleri", _options.CreateTriggers);
            _options.CreateLights = EditorGUILayout.Toggle("Isiklari olustur", _options.CreateLights);
            _options.CreateSkybox = EditorGUILayout.Toggle("Skybox material", _options.CreateSkybox);
            using (new EditorGUI.DisabledScope(!_options.CreateSkybox))
            {
                _options.SkyFallback = (BspSkyFallback)EditorGUILayout.EnumPopup(
                    new GUIContent("Skybox yoksa",
                                   "Harita skyname tanimlamiyorsa ya da gfx/env dosyalari eksikse ne yapilsin. " +
                                   "Gradient = haritanin kendi lightmap renginden turetilmis gokyuzu."),
                    _options.SkyFallback);
            }
            _createScene = EditorGUILayout.Toggle("Her harita icin sahne", _createScene);
            using (new EditorGUI.DisabledScope(!_createScene))
                _openSceneAfter = EditorGUILayout.Toggle("Bitince sahneyi ac", _openSceneAfter);

            _showAdvanced = EditorGUILayout.Foldout(_showAdvanced, "Gelismis", true);
            if (_showAdvanced)
            {
                EditorGUI.indentLevel++;
                _options.MaxAtlasSize = EditorGUILayout.IntPopup("Atlas boyutu", _options.MaxAtlasSize,
                    new[] { "1024", "2048", "4096", "8192" }, new[] { 1024, 2048, 4096, 8192 });
                _options.LightmapExposure = EditorGUILayout.Slider("Lightmap exposure (bake)", _options.LightmapExposure, 0.25f, 4f);
                _options.UnlitAmbient = EditorGUILayout.Slider("Lightmap'siz yuzey tonu", _options.UnlitAmbient, 0f, 1f);
                _options.MaxLights = EditorGUILayout.IntSlider("Maks. isik sayisi", _options.MaxLights, 0, 2000);
                _options.LightIntensityScale = EditorGUILayout.Slider("Isik siddeti carpani", _options.LightIntensityScale, 0.1f, 8f);
                _options.LightRangeScale = EditorGUILayout.Slider("Isik menzili carpani", _options.LightRangeScale, 0.25f, 8f);
                EditorGUI.indentLevel--;
            }
        }

        void DrawImportButtons()
        {
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(_bspPath) || !File.Exists(_bspPath)))
            {
                if (GUILayout.Button("Import Et", GUILayout.Height(30)))
                {
                    ImportBatch(new List<string> { _bspPath });
                }
            }
        }

        void DrawMapList()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField($"Assets/Maps icindeki haritalar ({_foundMaps.Count})", EditorStyles.boldLabel);
                if (GUILayout.Button("Yenile", GUILayout.Width(70))) ScanMaps();
            }

            if (_foundMaps.Count == 0)
            {
                EditorGUILayout.HelpBox("Assets/Maps altinda .bsp bulunamadi.", MessageType.Info);
                return;
            }

            _mapScroll = EditorGUILayout.BeginScrollView(_mapScroll, GUILayout.Height(Mathf.Min(140, 22 + _foundMaps.Count * 20)));
            for (int i = 0; i < _foundMaps.Count; i++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    _foundSelected[i] = EditorGUILayout.Toggle(_foundSelected[i], GUILayout.Width(18));
                    EditorGUILayout.LabelField(Path.GetFileName(_foundMaps[i]));
                    var kind = _options.ResolveMapKind(_foundMaps[i]);
                    var oldColor = GUI.color;
                    GUI.color = kind == BspMapKind.Bhop ? new Color(0.6f, 1f, 0.7f) : new Color(0.8f, 0.8f, 0.9f);
                    EditorGUILayout.LabelField(kind.ToString(), EditorStyles.miniLabel, GUILayout.Width(56));
                    GUI.color = oldColor;
                    if (GUILayout.Button("Import", GUILayout.Width(60)))
                        ImportBatch(new List<string> { _foundMaps[i] });
                }
            }
            EditorGUILayout.EndScrollView();

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Hepsini sec")) for (int i = 0; i < _foundSelected.Count; i++) _foundSelected[i] = true;
                if (GUILayout.Button("Secimi temizle")) for (int i = 0; i < _foundSelected.Count; i++) _foundSelected[i] = false;
                if (GUILayout.Button("Secilenleri Import Et"))
                {
                    var list = new List<string>();
                    for (int i = 0; i < _foundMaps.Count; i++) if (_foundSelected[i]) list.Add(_foundMaps[i]);
                    if (list.Count == 0) EditorUtility.DisplayDialog("CS 1.6 Importer", "Hic harita secilmedi.", "Tamam");
                    else ImportBatch(list);
                }
            }
        }

        void DrawLog()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Log", EditorStyles.boldLabel);
                if (GUILayout.Button("Temizle", GUILayout.Width(70))) _log.Clear();
                if (GUILayout.Button("Kopyala", GUILayout.Width(70)))
                    EditorGUIUtility.systemCopyBuffer = string.Join("\n", _log);
            }

            _logScroll = EditorGUILayout.BeginScrollView(_logScroll, GUILayout.ExpandHeight(true));
            var style = new GUIStyle(EditorStyles.label) { wordWrap = true, richText = false };
            foreach (var line in _log)
            {
                var old = GUI.color;
                if (line.StartsWith("ERROR", StringComparison.Ordinal)) GUI.color = new Color(1f, 0.5f, 0.5f);
                else if (line.StartsWith("WARN", StringComparison.Ordinal)) GUI.color = new Color(1f, 0.85f, 0.4f);
                EditorGUILayout.LabelField(line, style);
                GUI.color = old;
            }
            EditorGUILayout.EndScrollView();
        }

        // ---------------------------------------------------------------------

        static string DefaultMapsFolder => Path.Combine(Application.dataPath, "Maps");

        void ScanMaps()
        {
            _mapsScanned = true;
            _foundMaps.Clear();
            _foundSelected.Clear();

            var roots = new[]
            {
                DefaultMapsFolder,
                Path.Combine(Application.dataPath, "CS16Importer/Maps")
            };

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var root in roots)
            {
                if (!Directory.Exists(root)) continue;
                try
                {
                    foreach (var f in Directory.GetFiles(root, "*.bsp", SearchOption.AllDirectories))
                        if (seen.Add(Path.GetFullPath(f))) _foundMaps.Add(Path.GetFullPath(f));
                }
                catch (Exception e)
                {
                    _log.Add($"ERROR: '{root}' taranamadi: {e.Message}");
                }
            }

            _foundMaps.Sort(StringComparer.OrdinalIgnoreCase);
            while (_foundSelected.Count < _foundMaps.Count) _foundSelected.Add(false);
        }

        void ImportBatch(List<string> paths)
        {
            _log.Clear();
            int ok = 0, fail = 0;

            try
            {
                for (int i = 0; i < paths.Count; i++)
                {
                    string path = paths[i];
                    string name = Path.GetFileNameWithoutExtension(path);
                    float basePct = (float)i / Mathf.Max(1, paths.Count);
                    float span = 1f / Mathf.Max(1, paths.Count);

                    var log = new BspLog { EchoToConsole = false };
                    log.Progress = (label, t) =>
                    {
                        EditorUtility.DisplayProgressBar(
                            $"CS 1.6 Importer ({i + 1}/{paths.Count}) - {name}",
                            label, basePct + t * span);
                    };

                    _log.Add($"=== {name} ===");
                    try
                    {
                        var opt = _options.Clone();
                        if (!string.IsNullOrEmpty(_wadFolder)) opt.WadSearchDirectories.Add(_wadFolder);

                        var res = BSPAssetWriter.Import(path, opt, _createScene, log);
                        _log.AddRange(log.Lines);
                        ok++;

                        if (_openSceneAfter && !string.IsNullOrEmpty(res.ScenePath) && paths.Count == 1)
                        {
                            EditorUtility.ClearProgressBar();
                            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(res.ScenePath);
                        }
                    }
                    catch (Exception e)
                    {
                        _log.AddRange(log.Lines);
                        _log.Add("ERROR: " + e.Message);
                        Debug.LogError($"[CS16Importer] '{name}' import edilemedi:\n{e}");
                        fail++;
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            _log.Add($"=== Bitti: {ok} basarili, {fail} hatali ===");
            Repaint();

            if (fail > 0)
                EditorUtility.DisplayDialog("CS 1.6 Importer",
                    $"{ok} harita import edildi, {fail} tanesi basarisiz. Detay icin pencerede Log bolumune bak.", "Tamam");
        }
    }
}
