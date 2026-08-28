using System.Text;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using CS16Importer;
using BhopGame.Maps;
using BhopGame.Player;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// Oyuncularin sirayla farkli baselerde dogdugunu OLCEREK dogrular.
    /// Her harita icin 6 oyuncu slotu cozulur ve konumlari yazdirilir.
    /// </summary>
    public static class TeamSpawnValidator
    {
        const string RotationPath = "Assets/BhopGame/Settings/Maps/MapRotation.asset";
        const int SlotsToCheck = 6;

        [MenuItem("Tools/Bhop/Validate Team Spawns", priority = 44)]
        public static void RunMenu()
        {
            Debug.Log(RunAll());
        }

        public static string RunAll()
        {
            if (EditorApplication.isPlaying)
            {
                EditorApplication.ExitPlaymode();
                return "Play mode kapatildi — tekrar calistir.";
            }

            var sb = new StringBuilder();
            sb.AppendLine("=== TAKIM SPAWN DOGRULAMASI (6 oyuncu) ===");

            var rotation = AssetDatabase.LoadAssetAtPath<MapRotation>(RotationPath);
            if (rotation == null) return "MapRotation yok";

            // OpenScene kullanilmayan asset'leri bosaltir: rotasyon ve icindeki harita
            // tanimlari ilk sahneden sonra sahte-null'a duser (== null true, ama managed
            // alanlar hâlâ okunur). Bu yuzden ONCE tum yollari string olarak topluyoruz.
            var scenePaths = new System.Collections.Generic.List<string>();
            var mapPaths = new System.Collections.Generic.List<string>();
            for (int i = 0; i < rotation.Count; i++)
            {
                var m = rotation.Get(i);
                if (m == null || string.IsNullOrEmpty(m.ScenePath)) continue;
                scenePaths.Add(m.ScenePath);
                mapPaths.Add(AssetDatabase.GetAssetPath(m));
            }
            sb.AppendLine("rotasyondaki harita sayisi: " + scenePaths.Count);

            for (int i = 0; i < scenePaths.Count; i++)
            {
                string scenePath = scenePaths[i];
                string mapAssetPath = mapPaths[i];

                var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                var map = AssetDatabase.LoadAssetAtPath<MapDefinition>(mapAssetPath);
                if (map == null) { sb.AppendLine("!! harita tanimi yeniden yuklenemedi: " + mapAssetPath); continue; }

                var spawns = PlayerSpawnService.FindSpawns(scene);
                int t = 0, ct = 0, none = 0;
                if (spawns != null)
                    foreach (var s in spawns)
                    {
                        if (s == null) continue;
                        if (s.Team == BspTeam.Terrorist) t++;
                        else if (s.Team == BspTeam.CounterTerrorist) ct++;
                        else none++;
                    }

                sb.AppendLine();
                sb.AppendLine(map.Label + "  (" + map.SceneName + ")");
                sb.AppendLine("  spawn noktalari : T=" + t + " CT=" + ct + " takimsiz=" + none +
                              "  takimSpawn=" + map.UseTeamSpawns);

                Vector3 prev = Vector3.zero;
                for (int slot = 0; slot < SlotsToCheck; slot++)
                {
                    Vector3 feet;
                    float yaw;
                    BspTeam team;
                    bool ok = PlayerSpawnService.ResolveForSlot(map, scene, slot, out feet, out yaw, out team);

                    string gap = slot == 0 ? "" : "  (oncekine uzaklik " +
                                 Vector3.Distance(feet, prev).ToString("F0") + ")";
                    sb.AppendLine(string.Format("  oyuncu {0}: {1,-18} {2} yaw={3,4:F0}{4}",
                                  slot + 1,
                                  team == BspTeam.None ? "(takimsiz)" : team.ToString(),
                                  ok ? feet.ToString("F0") : "COZULEMEDI", yaw, gap));
                    prev = feet;
                }
            }

            return sb.ToString();
        }
    }
}
