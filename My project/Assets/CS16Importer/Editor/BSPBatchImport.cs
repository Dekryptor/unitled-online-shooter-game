// -----------------------------------------------------------------------------
//  CS16Importer - BSPBatchImport.cs  (Editor only)
//  Menu + headless entry points for importing every map at once.
//
//  Headless usage (Unity Editor must be CLOSED for this project):
//    "<Unity>/Unity.exe" -batchmode -quit -nographics ^
//        -projectPath "C:\PROJE\bhop\My project" ^
//        -executeMethod CS16Importer.EditorTools.BSPBatchImport.ImportAllFromCommandLine ^
//        -logFile -
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace CS16Importer.EditorTools
{
    public static class BSPBatchImport
    {
        /// <summary>Every folder that is scanned for .bsp files.</summary>
        public static IEnumerable<string> MapFolders
        {
            get
            {
                yield return Path.Combine(Application.dataPath, "Maps");
                yield return Path.Combine(Application.dataPath, "CS16Importer/Maps");
            }
        }

        public static List<string> FindMaps()
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var folder in MapFolders)
            {
                if (!Directory.Exists(folder)) continue;
                foreach (var f in Directory.GetFiles(folder, "*.bsp", SearchOption.AllDirectories))
                {
                    string full = Path.GetFullPath(f);
                    if (seen.Add(full)) result.Add(full);
                }
            }
            result.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        [MenuItem("Tools/CS 1.6 Map Importer Ayarlari/Tum Haritalari Import Et", false, 1)]
        public static void ImportAllMenu()
        {
            var maps = FindMaps();
            if (maps.Count == 0)
            {
                EditorUtility.DisplayDialog("CS 1.6 Importer",
                    "Assets/Maps veya Assets/CS16Importer/Maps altinda .bsp bulunamadi.", "Tamam");
                return;
            }

            if (!EditorUtility.DisplayDialog("CS 1.6 Importer",
                    $"{maps.Count} harita bulundu:\n\n" +
                    string.Join("\n", maps.ConvertAll(Path.GetFileName)) +
                    "\n\nHepsi import edilsin mi? (Her biri icin ayri sahne olusturulur)",
                    "Import Et", "Vazgec"))
                return;

            RunImport(maps, new BspImportOptions(), true);
        }

        /// <summary>-executeMethod entry point. Never shows dialogs.</summary>
        public static void ImportAllFromCommandLine()
        {
            var maps = FindMaps();
            Debug.Log($"[CS16Importer] Batch import: {maps.Count} harita bulundu.");
            int fail = RunImport(maps, new BspImportOptions(), true, batch: true);
            if (fail > 0 && Application.isBatchMode) EditorApplication.Exit(1);
        }

        public static int RunImport(List<string> maps, BspImportOptions options, bool createScene, bool batch = false)
        {
            int ok = 0, fail = 0;
            var summary = new List<string>();

            try
            {
                for (int i = 0; i < maps.Count; i++)
                {
                    string path = maps[i];
                    string name = Path.GetFileNameWithoutExtension(path);
                    var log = new BspLog { EchoToConsole = false };

                    if (!batch)
                    {
                        float b = (float)i / maps.Count, span = 1f / maps.Count;
                        log.Progress = (label, t) => EditorUtility.DisplayProgressBar(
                            $"CS 1.6 Importer ({i + 1}/{maps.Count}) - {name}", label, b + t * span);
                    }

                    try
                    {
                        var res = BSPAssetWriter.Import(path, options.Clone(), createScene, log);
                        ok++;
                        summary.Add($"OK   {name}  ->  {res.ScenePath}");
                        Debug.Log($"[CS16Importer] '{name}' import edildi.\n{log}");
                    }
                    catch (Exception e)
                    {
                        fail++;
                        summary.Add($"FAIL {name}  ->  {e.Message}");
                        Debug.LogError($"[CS16Importer] '{name}' import edilemedi: {e.Message}\n{log}\n{e}");
                    }
                }
            }
            finally
            {
                if (!batch) EditorUtility.ClearProgressBar();
            }

            Debug.Log($"[CS16Importer] Batch import bitti: {ok} basarili, {fail} hatali.\n" +
                      string.Join("\n", summary));

            if (!batch)
                EditorUtility.DisplayDialog("CS 1.6 Importer",
                    $"{ok} harita import edildi" + (fail > 0 ? $", {fail} hatali (Console'a bak)." : ".") +
                    "\n\nSahneler: Assets/Scenes/CS16/", "Tamam");

            return fail;
        }
    }
}
