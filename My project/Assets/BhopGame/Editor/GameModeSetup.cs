using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using BhopGame.Maps;
using BhopGame.Player;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// Harita modlarini yazar ve FFA spawn dagilimini OLCER.
    ///
    /// Iki menu ogesi:
    ///  - <b>Harita Modlarini Ayarla</b> — her <see cref="MapDefinition"/>'a
    ///    <see cref="GameMode"/> yazar (bhop_*/kz_*/surf_* -> Parkour, geri kalani
    ///    -> Deathmatch) ve degisiklikleri sayiyla raporlar.
    ///  - <b>FFA Spawn Dagilimini Olc</b> — deathmatch haritalarinda oyuncular
    ///    sirayla girmis gibi spawn cozer ve aralarindaki EN KISA mesafeyi olcer.
    ///    "Spawn kill olmuyor" iddiasinin kaniti bu sayidir; yesil log degil.
    /// </summary>
    public static class GameModeSetup
    {
        const string MapFolder = "Assets/BhopGame/Settings/Maps";
        const string RotationPath = MapFolder + "/MapRotation.asset";

        /// <summary>Kac oyuncu girmis gibi olculecek.</summary>
        const int SlotsToMeasure = 8;

        // ------------------------------------------------------------------ modlari yaz

        [MenuItem("Tools/Bhop/Harita Modlarini Ayarla", priority = 45)]
        public static void ApplyModesMenu()
        {
            Debug.Log(ApplyModes());
        }

        public static string ApplyModes()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== HARITA MODLARI ===");

            string[] guids = AssetDatabase.FindAssets("t:MapDefinition", new[] { MapFolder });
            if (guids == null || guids.Length == 0) return "MapDefinition bulunamadi: " + MapFolder;

            int parkour = 0, deathmatch = 0, changed = 0, combatChanged = 0;

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var map = AssetDatabase.LoadAssetAtPath<MapDefinition>(path);
                if (map == null) continue;

                GameMode want = IsParkourName(map.SceneName) ? GameMode.Parkour : GameMode.Deathmatch;
                bool wantCombat = want == GameMode.Deathmatch;

                bool modeDiff = map.Mode != want;
                bool combatDiff = map.CombatEnabled != wantCombat;

                if (modeDiff) changed++;
                if (combatDiff) combatChanged++;

                if (modeDiff || combatDiff)
                {
                    Undo.RecordObject(map, "Harita modu");
                    map.Mode = want;

                    // Mod ile silah ayni sorunun iki yuzu: deathmatch'te silah zorunlu,
                    // parkurda silah yok. Ikisini ayri birakmak "silahli parkur" gibi
                    // hicbir yerde test edilmemis bir kombinasyon uretiyordu.
                    map.CombatEnabled = wantCombat;
                    EditorUtility.SetDirty(map);
                }

                if (want == GameMode.Parkour) parkour++; else deathmatch++;

                sb.AppendLine(string.Format("  {0,-26} -> {1,-10} silah={2}{3}{4}",
                              map.SceneName, want, wantCombat ? "acik" : "kapali",
                              modeDiff ? "   [mod DEGISTI]" : "",
                              combatDiff ? "   [silah DEGISTI]" : ""));
            }

            AssetDatabase.SaveAssets();

            sb.AppendLine();
            sb.AppendLine("harita sayisi   : " + guids.Length);
            sb.AppendLine("Deathmatch (FFA): " + deathmatch);
            sb.AppendLine("Parkour         : " + parkour);
            sb.AppendLine("degisen mod     : " + changed);
            sb.AppendLine("degisen silah   : " + combatChanged);
            return sb.ToString();
        }

        /// <summary>
        /// Parkur haritasi mi? Bu kural YALNIZCA kurulum aracinda yasar —
        /// oyun kodu asla harita adina bakmaz, <see cref="MapDefinition.Mode"/>'u okur.
        /// </summary>
        static bool IsParkourName(string sceneName)
        {
            string n = (sceneName ?? "").ToLowerInvariant();
            return n.StartsWith("bhop_") || n.StartsWith("kz_") || n.StartsWith("surf_");
        }

        // ------------------------------------------------------------------ kill feed

        const string HudPrefab = "Assets/BhopGame/Prefabs/UI/Hud.prefab";

        /// <summary>
        /// Kill feed bilesenini HUD prefab'ina ekler.
        ///
        /// Ayri bir menu ogesi olmasinin sebebi: "Dovus Sistemini Kur" ayni zamanda
        /// silah yerlesimini SIFIRLIYOR. Kullanici silahi Inspector'dan ayarladiysa
        /// sirf kill feed icin onu kaybetmemeli.
        /// </summary>
        [MenuItem("Tools/Bhop/Kill Feed'i HUD'a Ekle", priority = 47)]
        public static void AddKillFeed()
        {
            var root = PrefabUtility.LoadPrefabContents(HudPrefab);
            if (root == null) { Debug.LogError("Hud.prefab acilamadi: " + HudPrefab); return; }

            try
            {
                var existing = root.GetComponent<UI.KillFeedUI>();
                bool created = existing == null;
                if (created) existing = root.AddComponent<UI.KillFeedUI>();

                PrefabUtility.SaveAsPrefabAsset(root, HudPrefab);

                int hudCount = root.GetComponents<MonoBehaviour>().Length;
                Debug.Log("Hud.prefab: KillFeedUI " + (created ? "EKLENDI" : "zaten vardi") +
                          " — prefab uzerindeki bilesen sayisi: " + hudCount);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // ------------------------------------------------------------------ FFA olcumu

        [MenuItem("Tools/Bhop/FFA Spawn Dagilimini Olc", priority = 46)]
        public static void MeasureMenu()
        {
            Debug.Log(MeasureFreeForAll());
        }

        /// <summary>
        /// Deathmatch haritalarinda 8 oyuncuyu sirayla dogurur ve aralarindaki
        /// en kisa mesafeyi olcer. Karsilastirma icin ayni harita bir de eski
        /// TAKIM dagitimiyla cozuluyor.
        ///
        /// Sahnede gercek oyuncu yok — bu yuzden <c>ResolveForSlot</c>'un
        /// "kimler var" listesini disaridan alan asiri yuklemesi kullaniliyor:
        /// her cozulen spawn bir sonraki oyuncu icin "dolu" sayiliyor.
        /// </summary>
        public static string MeasureFreeForAll()
        {
            if (EditorApplication.isPlaying)
            {
                EditorApplication.ExitPlaymode();
                return "Play mode kapatildi — tekrar calistir.";
            }

            var rotation = AssetDatabase.LoadAssetAtPath<MapRotation>(RotationPath);
            if (rotation == null) return "MapRotation yok: " + RotationPath;

            // OpenScene kullanilmayan asset'leri bosaltir; rotasyon ve harita tanimlari
            // ilk sahneden sonra sahte-null'a duser. Once yollari string olarak topla.
            var scenePaths = new List<string>();
            var mapPaths = new List<string>();
            for (int i = 0; i < rotation.Count; i++)
            {
                var m = rotation.Get(i);
                if (m == null || string.IsNullOrEmpty(m.ScenePath)) continue;
                scenePaths.Add(m.ScenePath);
                mapPaths.Add(AssetDatabase.GetAssetPath(m));
            }

            var sb = new StringBuilder();
            sb.AppendLine("=== FFA SPAWN DAGILIMI (" + SlotsToMeasure + " oyuncu) ===");
            sb.AppendLine("rotasyondaki harita: " + scenePaths.Count);

            for (int i = 0; i < scenePaths.Count; i++)
            {
                var scene = EditorSceneManager.OpenScene(scenePaths[i], OpenSceneMode.Single);
                var map = AssetDatabase.LoadAssetAtPath<MapDefinition>(mapPaths[i]);
                if (map == null)
                {
                    sb.AppendLine("!! harita tanimi yeniden yuklenemedi: " + mapPaths[i]);
                    continue;
                }

                var spawns = PlayerSpawnService.FindSpawns(scene);
                int spawnCount = spawns != null ? spawns.Length : 0;

                sb.AppendLine();
                sb.AppendLine(map.Label + "  (" + map.SceneName + ")  mod=" + map.Mode +
                              "  spawn noktasi=" + spawnCount);

                if (!map.IsDeathmatch)
                {
                    sb.AppendLine("  parkur — FFA dagitimi kullanilmiyor, herkes ayni noktada baslar.");
                    continue;
                }

                var placed = new List<Vector3>();
                for (int slot = 0; slot < SlotsToMeasure; slot++)
                {
                    Vector3 feet;
                    float yaw;
                    CS16Importer.BspTeam team;
                    if (!PlayerSpawnService.ResolveForSlot(map, scene, slot, placed,
                                                           out feet, out yaw, out team))
                    {
                        sb.AppendLine("  oyuncu " + (slot + 1) + ": COZULEMEDI");
                        break;
                    }

                    float nearest = NearestDistance(placed, feet);
                    sb.AppendLine(string.Format("  oyuncu {0}: {1}  en yakin rakip={2}",
                                  slot + 1, feet.ToString("F0"),
                                  placed.Count == 0 ? "-" : nearest.ToString("F0") + " unit"));
                    placed.Add(feet);
                }

                sb.AppendLine("  --> en kisa ikili mesafe (FFA): " +
                              MinPairwise(placed).ToString("F0") + " unit");

                // Karsilastirma: eski takim dagitimi ayni haritada ne veriyordu?
                var teamPlaced = new List<Vector3>();
                for (int slot = 0; slot < SlotsToMeasure; slot++)
                {
                    Vector3 feet;
                    float yaw;
                    CS16Importer.BspTeam team;
                    if (!ResolveWithTeams(map, scene, slot, out feet, out yaw, out team)) break;
                    teamPlaced.Add(feet);
                }
                sb.AppendLine("  --> en kisa ikili mesafe (eski takim dagitimi): " +
                              MinPairwise(teamPlaced).ToString("F0") + " unit");
            }

            return sb.ToString();
        }

        /// <summary>
        /// Ayni haritayi GECICI olarak Parkour moduna alip takim yolundan cozer.
        /// Asset diske yazilmiyor: yalnizca karsilastirma sayisi uretmek icin.
        /// </summary>
        static bool ResolveWithTeams(MapDefinition map, UnityEngine.SceneManagement.Scene scene,
                                     int slot, out Vector3 feet, out float yaw,
                                     out CS16Importer.BspTeam team)
        {
            GameMode saved = map.Mode;
            map.Mode = GameMode.Parkour;
            try
            {
                return PlayerSpawnService.ResolveForSlot(map, scene, slot, out feet, out yaw, out team);
            }
            finally
            {
                map.Mode = saved;
            }
        }

        static float NearestDistance(List<Vector3> points, Vector3 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < points.Count; i++)
                best = Mathf.Min(best, Vector3.Distance(points[i], p));
            return points.Count == 0 ? 0f : best;
        }

        static float MinPairwise(List<Vector3> points)
        {
            if (points.Count < 2) return 0f;
            float best = float.MaxValue;
            for (int i = 0; i < points.Count; i++)
                for (int k = i + 1; k < points.Count; k++)
                    best = Mathf.Min(best, Vector3.Distance(points[i], points[k]));
            return best;
        }
    }
}
