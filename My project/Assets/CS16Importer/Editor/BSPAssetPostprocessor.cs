// -----------------------------------------------------------------------------
//  CS16Importer - BSPAssetPostprocessor.cs  (Editor only)
//  Detects .bsp files dropped into the project and offers to import them.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace CS16Importer.EditorTools
{
    public class BSPAssetPostprocessor : AssetPostprocessor
    {
        const string PrefAutoAsk = "CS16Importer.AutoAsk";
        const string SeenKey = "CS16Importer.Seen";

        public static bool AutoAskEnabled
        {
            get => EditorPrefs.GetBool(PrefAutoAsk, true);
            set => EditorPrefs.SetBool(PrefAutoAsk, value);
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted,
                                           string[] movedTo, string[] movedFrom)
        {
            if (!AutoAskEnabled) return;

            var candidates = new List<string>();
            CollectBsp(imported, candidates);
            CollectBsp(movedTo, candidates);
            if (candidates.Count == 0) return;

            // Never block the import pipeline with a modal dialog.
            EditorApplication.delayCall += () => Prompt(candidates);
        }

        static void CollectBsp(string[] paths, List<string> into)
        {
            if (paths == null) return;
            foreach (var p in paths)
            {
                if (string.IsNullOrEmpty(p)) continue;
                if (!p.EndsWith(".bsp", StringComparison.OrdinalIgnoreCase)) continue;
                if (WasSeen(p)) continue;
                into.Add(p);
            }
        }

        static bool WasSeen(string assetPath)
        {
            string seen = SessionState.GetString(SeenKey, "");
            foreach (var s in seen.Split('|'))
                if (s == assetPath) return true;
            SessionState.SetString(SeenKey, string.IsNullOrEmpty(seen) ? assetPath : seen + "|" + assetPath);
            return false;
        }

        static void Prompt(List<string> assetPaths)
        {
            if (assetPaths == null || assetPaths.Count == 0) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += () => Prompt(assetPaths);
                return;
            }

            string list = string.Join("\n", assetPaths.ConvertAll(Path.GetFileName));
            int choice = EditorUtility.DisplayDialogComplex(
                "CS 1.6 Harita Importer",
                $"{assetPaths.Count} adet .bsp dosyasi algilandi:\n\n{list}\n\n" +
                "Bunlari CS 1.6 haritasi olarak import etmek ister misin?",
                "Evet, import et",
                "Hayir",
                "Importer penceresini ac");

            switch (choice)
            {
                case 0:
                    ImportAll(assetPaths);
                    break;
                case 2:
                    BSPImporterWindow.Open();
                    break;
            }
        }

        internal static void ImportAll(List<string> assetPaths)
        {
            int ok = 0, fail = 0;
            var options = new BspImportOptions();

            try
            {
                for (int i = 0; i < assetPaths.Count; i++)
                {
                    string assetPath = assetPaths[i];
                    string full = BSPAssetWriter.ToSystemPath(assetPath);
                    string name = Path.GetFileNameWithoutExtension(full);
                    float basePct = (float)i / assetPaths.Count;
                    float span = 1f / assetPaths.Count;

                    var log = new BspLog { EchoToConsole = false };
                    log.Progress = (label, t) => EditorUtility.DisplayProgressBar(
                        $"CS 1.6 Importer ({i + 1}/{assetPaths.Count}) - {name}", label, basePct + t * span);

                    try
                    {
                        var res = BSPAssetWriter.Import(full, options.Clone(), true, log);
                        Debug.Log($"[CS16Importer] '{name}' import edildi.\n" +
                                  $"Prefab: {res.PrefabPath}\nSahne: {res.ScenePath}\n\n{log}");
                        ok++;
                    }
                    catch (Exception e)
                    {
                        Debug.LogError($"[CS16Importer] '{name}' import edilemedi: {e.Message}\n\n{log}\n\n{e}");
                        fail++;
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            EditorUtility.DisplayDialog("CS 1.6 Harita Importer",
                $"{ok} harita import edildi" + (fail > 0 ? $", {fail} tanesi basarisiz (Console'a bak)." : "."),
                "Tamam");
        }

        // ---------------------------------------------------------------------
        //  Context menu entries
        // ---------------------------------------------------------------------

        [MenuItem("Assets/CS 1.6/Bu Haritayi Import Et", true)]
        static bool ValidateImportSelected()
        {
            foreach (var o in Selection.objects)
            {
                string p = AssetDatabase.GetAssetPath(o);
                if (!string.IsNullOrEmpty(p) && p.EndsWith(".bsp", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        [MenuItem("Assets/CS 1.6/Bu Haritayi Import Et", false, 20)]
        static void ImportSelected()
        {
            var list = new List<string>();
            foreach (var o in Selection.objects)
            {
                string p = AssetDatabase.GetAssetPath(o);
                if (!string.IsNullOrEmpty(p) && p.EndsWith(".bsp", StringComparison.OrdinalIgnoreCase)) list.Add(p);
            }
            if (list.Count > 0) ImportAll(list);
        }

        [MenuItem("Tools/CS 1.6 Map Importer Ayarlari/.bsp Eklendiginde Sor", false, 30)]
        static void ToggleAutoAsk() => AutoAskEnabled = !AutoAskEnabled;

        [MenuItem("Tools/CS 1.6 Map Importer Ayarlari/.bsp Eklendiginde Sor", true)]
        static bool ToggleAutoAskValidate()
        {
            Menu.SetChecked("Tools/CS 1.6 Map Importer Ayarlari/.bsp Eklendiginde Sor", AutoAskEnabled);
            return true;
        }
    }
}
