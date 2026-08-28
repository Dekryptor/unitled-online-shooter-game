using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using CS16Importer;
using CS16Importer.EditorTools;
using BhopGame.Maps;
using BhopGame.Player;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// TEK TUSLA HARITA KURMA.
    ///
    /// Kullanici <c>Assets/Maps</c> icine bir arsiv (.zip) ya da dogrudan bir .bsp
    /// atinca bu arac geri kalan her seyi yapar:
    ///
    ///   1. arsivi acar
    ///   2. .bsp'yi bulur, surumunu okur (v30 = CS 1.6 / GoldSrc)
    ///   3. **Scale = 1** ile import eder  (varsayilan 0.0254'tur; "harita cok kucuk"
    ///      sikayetinin tek sebebi buydu)
    ///   4. MapDefinition asset'ini yazar — preset harita adindan secilir
    ///   5. sahneyi Build Settings'e ekler
    ///   6. haritayi MapRotation'a ekler
    ///   7. sonucu SAYIYLA raporlar: ucgen, materyal, spawn, entity, eksik WAD
    ///
    /// Boylece harita eklemek icin kod yazmaya ya da yapay zekaya gerek kalmaz.
    /// </summary>
    public static class AutoMapImporter
    {
        const string MapsFolder   = "Assets/Maps";
        const string ExtractRoot  = "Assets/Maps/_extracted";
        const string RotationPath = "Assets/BhopGame/Settings/Maps/MapRotation.asset";
        const string MapDefFolder = "Assets/BhopGame/Settings/Maps";
        const string PresetFolder = "Assets/BhopGame/Settings/Movement";

        // =====================================================================
        //  Menu
        // =====================================================================

        [MenuItem("Tools/Bhop/Haritalar/Tum Haritalari Otomatik Kur", priority = 1)]
        public static void ImportAllMenu()
        {
            Debug.Log(ImportAll(force: false));
        }

        [MenuItem("Tools/Bhop/Haritalar/Tum Haritalari Yeniden Kur (zorla)", priority = 2)]
        public static void ReimportAllMenu()
        {
            if (!EditorUtility.DisplayDialog("Bhop",
                    "Butun haritalar bastan import edilecek. Bu uzun surebilir.",
                    "Devam", "Vazgec"))
                return;

            Debug.Log(ImportAll(force: true));
        }

        [MenuItem("Tools/Bhop/Haritalar/Arsivleri Ac (sadece)", priority = 3)]
        public static void ExtractOnlyMenu()
        {
            var log = new StringBuilder();
            int n = ExtractArchives(log);
            AssetDatabase.Refresh();
            Debug.Log("Acilan arsiv: " + n + "\n" + log);
        }

        // =====================================================================
        //  Ana akis
        // =====================================================================

        /// <summary>
        /// Tek bir haritayi zorla yeniden kurar. Adi kismen yazmak yeterli.
        /// (Once yanlis olcekle import edilmis bir haritayi duzeltmek icin.)
        /// </summary>
        public static string ReimportSingle(string mapNameContains)
        {
            var report = new StringBuilder();
            var rotation = AssetDatabase.LoadAssetAtPath<MapRotation>(RotationPath);

            foreach (var bsp in FindAllBsps())
            {
                string name = Path.GetFileNameWithoutExtension(bsp);
                if (name.IndexOf(mapNameContains, StringComparison.OrdinalIgnoreCase) < 0) continue;

                string line;
                ImportOne(bsp, rotation, true, out line);
                report.AppendLine(line);
            }

            if (rotation != null) EditorUtility.SetDirty(rotation);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            return report.Length == 0 ? "eslesen harita yok: " + mapNameContains : report.ToString();
        }

        public static string ImportAll(bool force)
        {
            var report = new StringBuilder();
            report.AppendLine("=== OTOMATIK HARITA KURULUMU ===");

            // 1) Arsivleri ac.
            int extracted = ExtractArchives(report);
            if (extracted > 0) AssetDatabase.Refresh();

            // 2) Butun .bsp'leri bul.
            var bsps = FindAllBsps();
            report.AppendLine("bulunan .bsp sayisi: " + bsps.Count);
            report.AppendLine();

            var rotation = AssetDatabase.LoadAssetAtPath<MapRotation>(RotationPath);
            if (rotation == null)
            {
                rotation = ScriptableObject.CreateInstance<MapRotation>();
                AssetDatabase.CreateAsset(rotation, RotationPath);
            }

            int imported = 0, skipped = 0, failed = 0;

            for (int i = 0; i < bsps.Count; i++)
            {
                string bspPath = bsps[i];
                string mapName = Path.GetFileNameWithoutExtension(bspPath);

                try
                {
                    EditorUtility.DisplayProgressBar("Bhop harita kurulumu",
                        mapName + " (" + (i + 1) + "/" + bsps.Count + ")",
                        (float)i / Mathf.Max(1, bsps.Count));

                    string line;
                    var status = ImportOne(bspPath, rotation, force, out line);
                    report.AppendLine(line);

                    if (status == Status.Imported) imported++;
                    else if (status == Status.Skipped) skipped++;
                    else failed++;
                }
                catch (Exception e)
                {
                    failed++;
                    report.AppendLine("HATA  " + mapName + " -> " + e.Message);
                    Debug.LogException(e);
                }
            }

            EditorUtility.ClearProgressBar();

            EditorUtility.SetDirty(rotation);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            report.AppendLine();
            report.AppendLine(string.Format("SONUC: {0} kuruldu, {1} zaten vardi, {2} basarisiz.",
                                            imported, skipped, failed));
            report.AppendLine("rotasyon: " + DescribeRotation(rotation));

            return report.ToString();
        }

        enum Status { Imported, Skipped, Failed }

        /// <summary>
        /// Kaynak dosyasi projede DURAN ama oyuna girmesi ISTENMEYEN haritalar.
        ///
        /// surf_ski_2 kullanicinin acik istegiyle cikarildi ("surf_ski_2 mapini komple
        /// kaldir"). Kaynak .bsp/.zip silinmedi — geri donusu olmayan bir silme yerine
        /// burada tutuluyor; listeden cikarilinca harita tekrar import edilir.
        /// Isimler kucuk harfle, uzantisiz yazilir.
        /// </summary>
        static readonly string[] ExcludedMaps =
        {
            // surf_ski_2 disarida: surf mekanigi ayri bir is ve ice aktarilmis
            // varliklari silinmisti (kaynak .bsp/.zip duruyor, listeden cikarilirsa
            // harita geri gelir).
            "surf_ski_2",

            // bhop_pasable ve bhop_ytt_neon_light BURADAN CIKARILDI (Faz 12):
            // ikisi de rotasyonda ve oynaniyordu, yani "dislanmis ama oynanabilir"
            // gibi celiskili bir durumdaydilar — yeniden import edilemedikleri icin
            // eksik texture'lari ve karanliklari duzeltilemiyordu.
        };

        static Status ImportOne(string bspPath, MapRotation rotation, bool force, out string line)
        {
            string mapName = Path.GetFileNameWithoutExtension(bspPath);
            string scenePath = "Assets/Scenes/CS16/" + BSPAssetWriter.SafeName(mapName) + ".unity";

            foreach (var excluded in ExcludedMaps)
            {
                if (!string.Equals(mapName, excluded, System.StringComparison.OrdinalIgnoreCase)) continue;
                line = string.Format("ATLA  {0}  -> disarida birakilanlar listesinde " +
                                     "(AutoMapImporter.ExcludedMaps).", mapName);
                return Status.Skipped;
            }

            int version = ReadBspVersion(bspPath);
            if (version != 30)
            {
                // CS:Source ve sonrasi VBSP kullanir — farkli bir format.
                line = string.Format("ATLA  {0}  -> BSP surumu {1} (GoldSrc degil). " +
                                     "CS:Source haritalari icin VBSP destegi gerekiyor.",
                                     mapName, version);
                return Status.Failed;
            }

            bool alreadyImported = AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) != null;
            if (alreadyImported && !force)
            {
                var existingDef = EnsureMapDefinition(mapName, scenePath, rotation);
                line = string.Format("VAR   {0}  -> {1}  (preset={2})",
                                     mapName, scenePath, PresetName(existingDef));
                return Status.Skipped;
            }

            // --- IMPORT -------------------------------------------------------
            var options = new BspImportOptions
            {
                // 1 GoldSrc unit = 1 Unity unit. Movement sabitleri (250 u/s, 57 unit
                // ziplama, 32x72 hull) bu olcege gore yazildi; 0.0254 ile harita
                // 39 kat kuculur ve oyuncu dev gibi gorunur.
                Scale = 1f,
                AutoDetectMapKind = true,
                CreateColliders = true,
                CreateBrushEntities = true,
                CreateTriggers = true,
                CreateSkybox = true,
            };
            options.WadSearchDirectories.Add(Path.GetDirectoryName(bspPath));
            options.WadSearchDirectories.Add(Path.Combine(Application.dataPath, "Maps"));
            options.WadSearchDirectories.Add(Path.Combine(Application.dataPath, "Maps/cstrike"));

            // ORIJINAL OYUNUN WAD'LARI. GoldSrc haritalarindaki ortak texture'lar
            // (duvar, zemin, dekal) BSP'nin icinde degil, oyunun arsivlerindedir;
            // arsiv yoksa o yuzeyler Unity'nin varsayilan materyaline duser.
            // Olculdu: dust2'de 12 renderer slotu boyle kalmisti.
            options.WadSearchDirectories.AddRange(WadLibrary.SearchDirectories());

            var log = new BspLog { EchoToConsole = false };
            var result = BSPAssetWriter.Import(bspPath, options, true, log);

            scenePath = result.ScenePath;

            // --- KAYIT --------------------------------------------------------
            var def = EnsureMapDefinition(result.MapName, scenePath, rotation);
            AddSceneToBuildSettings(scenePath);

            // --- HAREKETLI ENTITY'LER -----------------------------------------
            // Importer her brush entity'sini worldspawn gibi BatchingStatic
            // isaretliyor. Kapi/dugme icin bu YIKICI: mesh statik batch'e gomulup
            // dunyaya sabitlenir, transform hareketi yalnizca collider'a yansir
            // (olculdu: 8 sahnede 996 entity). Import biter bitmez temizle ki
            // yeniden import ayni hatayi geri getirmesin.
            int movable = 0, unstuck = 0;
            var importedScene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                scenePath, UnityEditor.SceneManagement.OpenSceneMode.Single);
            MovableEntityStaticFixer.FixOpenScene(out movable, out unstuck);
            if (unstuck > 0)
            {
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(importedScene);
                UnityEditor.SceneManagement.EditorSceneManager.SaveScene(importedScene);
            }

            // --- OLCUM --------------------------------------------------------
            string stats = MeasureScene(scenePath);
            string missing = MissingWads(bspPath);

            line = string.Format("KUR   {0}  -> {1}\n        materyal={2} texture={3} lightmap={4} preset={5}\n        {6}\n        hareketli entity={7} static'ten cikarilan={8}{9}",
                                 result.MapName, scenePath,
                                 result.MaterialCount, result.TextureCount, result.LightmapCount,
                                 PresetName(def), stats, movable, unstuck,
                                 string.IsNullOrEmpty(missing) ? "" : "\n        EKSIK WAD: " + missing);

            return Status.Imported;
        }

        // =====================================================================
        //  MapDefinition
        // =====================================================================

        /// <summary>Haritanin tanim asset'ini bulur ya da olusturur ve rotasyona ekler.</summary>
        static MapDefinition EnsureMapDefinition(string mapName, string scenePath, MapRotation rotation)
        {
            string defPath = MapDefFolder + "/" + BSPAssetWriter.SafeName(mapName) + ".asset";
            var def = AssetDatabase.LoadAssetAtPath<MapDefinition>(defPath);

            bool created = false;
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<MapDefinition>();
                AssetDatabase.CreateAsset(def, defPath);
                created = true;
            }

            def.SceneName = Path.GetFileNameWithoutExtension(scenePath);
            def.ScenePath = scenePath;
            def.SceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath);

            if (created)
            {
                def.DisplayName = PrettyName(mapName);
                def.MovementPreset = PickPreset(mapName);
                def.CombatEnabled = IsCombatMap(mapName);

                // Silahli harita = FFA deathmatch, silahsiz = parkur. Ayni kaynaktan
                // turetiliyor ki yeni bir harita "silahli ama parkur modunda" kalmasin.
                // Sonradan degistirmek icin: Tools > Bhop > Harita Modlarini Ayarla.
                def.Mode = def.CombatEnabled ? GameMode.Deathmatch : GameMode.Parkour;
            }

            EditorUtility.SetDirty(def);

            if (rotation != null && rotation.IndexOfScene(def.SceneName) < 0)
                rotation.Maps.Add(def);

            return def;
        }

        /// <summary>
        /// Harita adindan movement preset'i secer.
        ///   bhop_* / kz_*  -> bhop      (autohop, yuksek hava ivmesi)
        ///   surf_*         -> surf
        ///   digerleri      -> csgo_vanilla  (normal CS hissi)
        /// </summary>
        static Movement.SourceMovementConfig PickPreset(string mapName)
        {
            string n = (mapName ?? "").ToLowerInvariant();
            string preset = "csgo_vanilla";

            if (n.StartsWith("surf")) preset = "surf";
            else if (n.StartsWith("bhop") || n.StartsWith("kz") || n.StartsWith("xc")) preset = "bhop";

            return AssetDatabase.LoadAssetAtPath<Movement.SourceMovementConfig>(
                PresetFolder + "/" + preset + ".asset");
        }

        /// <summary>de_/cs_/aim_/awp_ ile baslayan haritalar silahli oynanir.</summary>
        static bool IsCombatMap(string mapName)
        {
            string n = (mapName ?? "").ToLowerInvariant();
            return n.StartsWith("de_") || n.StartsWith("cs_") || n.StartsWith("aim_")
                || n.StartsWith("awp_") || n.StartsWith("fy_") || n.Contains("dust")
                || n.Contains("mirage");
        }

        static string PrettyName(string mapName)
        {
            string n = mapName ?? "";
            int underscore = n.IndexOf('_');
            if (underscore > 0 && underscore < 5) n = n.Substring(underscore + 1);
            return n.Replace('_', ' ');
        }

        static string PresetName(MapDefinition def)
        {
            return def != null && def.MovementPreset != null ? def.MovementPreset.DisplayName : "?";
        }

        // =====================================================================
        //  Arsiv acma
        // =====================================================================

        /// <summary>
        /// Assets/Maps altindaki arsivleri acar. .zip her zaman calisir;
        /// .rar icin 7-Zip kurulu olmali (Windows'ta rar acan yerlesik arac yok).
        /// </summary>
        static int ExtractArchives(StringBuilder report)
        {
            string mapsDir = Path.Combine(Application.dataPath, "Maps");
            if (!Directory.Exists(mapsDir)) return 0;

            string extractDir = Path.Combine(Application.dataPath, "Maps/_extracted");
            Directory.CreateDirectory(extractDir);

            int count = 0;
            var archives = new List<string>();
            archives.AddRange(Directory.GetFiles(mapsDir, "*.zip", SearchOption.AllDirectories));
            archives.AddRange(Directory.GetFiles(mapsDir, "*.rar", SearchOption.AllDirectories));

            string unrar = FindRarTool();

            foreach (var archive in archives)
            {
                if (archive.Replace('\\', '/').Contains("/Maps/_extracted/")) continue;

                string name = Path.GetFileNameWithoutExtension(archive);
                string target = Path.Combine(extractDir, name);
                if (Directory.Exists(target)) continue;          // zaten acilmis

                try
                {
                    if (archive.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        Directory.CreateDirectory(target);
                        System.IO.Compression.ZipFile.ExtractToDirectory(archive, target);
                        report.AppendLine("acildi  " + Path.GetFileName(archive));
                        count++;
                    }
                    else if (unrar != null)
                    {
                        Directory.CreateDirectory(target);

                        RunProcess(unrar, RarArguments(unrar, archive, target));
                        report.AppendLine("acildi  " + Path.GetFileName(archive) +
                                          "  (" + Path.GetFileName(unrar) + ")");
                        count++;
                    }
                    else
                    {
                        report.AppendLine("ATLA    " + Path.GetFileName(archive) +
                                          "  -> .rar acacak arac bulunamadi. WinRAR ya da 7-Zip " +
                                          "varsayilan klasorune kuruluysa otomatik bulunur.");
                    }
                }
                catch (Exception e)
                {
                    report.AppendLine("HATA    " + Path.GetFileName(archive) + " -> " + e.Message);
                }
            }

            return count;
        }

        /// <summary>
        /// .rar acabilecek bir arac arar. Sirayla: UnRAR (WinRAR ile gelir, komut
        /// satiri icin en temizi), WinRAR'in kendisi, sonra 7-Zip.
        /// </summary>
        static string FindRarTool()
        {
            string[] candidates =
            {
                @"C:\Program Files\WinRAR\UnRAR.exe",
                @"C:\Program Files (x86)\WinRAR\UnRAR.exe",
                @"C:\Program Files\WinRAR\WinRAR.exe",
                @"C:\Program Files (x86)\WinRAR\WinRAR.exe",
                @"C:\Program Files\7-Zip\7z.exe",
                @"C:\Program Files (x86)\7-Zip\7z.exe",
            };
            foreach (var c in candidates) if (File.Exists(c)) return c;
            return null;
        }

        /// <summary>
        /// Her aracin kendi sozdizimi var — karistirilirsa arsiv sessizce acilmaz.
        ///   UnRAR  : x -o+ -y arsiv hedef\
        ///   WinRAR : x -ibck -y arsiv hedef\      (-ibck = pencere acma)
        ///   7-Zip  : x -y -o"hedef" arsiv         (-o hedefe BITISIK yazilir)
        /// </summary>
        static string RarArguments(string exe, string archive, string target)
        {
            string tool = Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();

            if (tool == "7z")
                return "x -y -o\"" + target + "\" \"" + archive + "\"";

            string flags = tool == "winrar" ? "x -ibck -y" : "x -o+ -y";
            return flags + " \"" + archive + "\" \"" + target + "\\\"";
        }

        static void RunProcess(string exe, string args)
        {
            var psi = new System.Diagnostics.ProcessStartInfo(exe, args)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using (var p = System.Diagnostics.Process.Start(psi))
            {
                p.WaitForExit(120000);
            }
        }

        // =====================================================================
        //  BSP tarama
        // =====================================================================

        static List<string> FindAllBsps()
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string mapsDir = Path.Combine(Application.dataPath, "Maps");
            if (!Directory.Exists(mapsDir)) return result;

            // Ayni harita hem arsivin acildigi klasorde hem de cstrike/maps altinda
            // olabilir. ISME gore tekille — yoksa ayni harita iki kez import edilir.
            foreach (var f in Directory.GetFiles(mapsDir, "*.bsp", SearchOption.AllDirectories))
            {
                if (seen.Add(Path.GetFileNameWithoutExtension(f))) result.Add(Path.GetFullPath(f));
            }

            result.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        /// <summary>BSP'nin ilk 4 baytindaki surum numarasi. 30 = GoldSrc, 19-21 = Source.</summary>
        public static int ReadBspVersion(string path)
        {
            try
            {
                using (var fs = File.OpenRead(path))
                using (var br = new BinaryReader(fs))
                {
                    int first = br.ReadInt32();
                    // Source BSP "VBSP" imzasiyla baslar, surum bir sonraki int'tedir.
                    if (first == 0x50534256) return br.ReadInt32();
                    return first;
                }
            }
            catch { return -1; }
        }

        /// <summary>
        /// Haritanin istedigi ama bulunamayan WAD dosyalari.
        /// surf_ski_2'de texture'larin gelmemesinin sebebi tam olarak budur:
        /// harita halflife.wad istiyor, o dosya projede yok.
        /// </summary>
        static string MissingWads(string bspPath)
        {
            try
            {
                string head = ReadHead(bspPath, 512 * 1024);
                int i = head.IndexOf("\"wad\"", StringComparison.OrdinalIgnoreCase);
                if (i < 0) return "";

                int q1 = head.IndexOf('"', i + 5);
                int q2 = q1 >= 0 ? head.IndexOf('"', q1 + 1) : -1;
                if (q1 < 0 || q2 < 0) return "";

                string list = head.Substring(q1 + 1, q2 - q1 - 1);
                var missing = new List<string>();

                foreach (var raw in list.Split(';'))
                {
                    string wad = raw.Trim();
                    if (wad.Length == 0) continue;

                    string file = Path.GetFileName(wad.Replace('\\', '/'));
                    if (file.Length == 0) continue;

                    if (!WadExists(file)) missing.Add(file);
                }

                return string.Join(", ", missing.ToArray());
            }
            catch { return ""; }
        }

        static bool WadExists(string fileName)
        {
            string mapsDir = Path.Combine(Application.dataPath, "Maps");
            if (!Directory.Exists(mapsDir)) return false;

            foreach (var f in Directory.GetFiles(mapsDir, "*.wad", SearchOption.AllDirectories))
                if (string.Equals(Path.GetFileName(f), fileName, StringComparison.OrdinalIgnoreCase))
                    return true;

            return false;
        }

        static string ReadHead(string path, int bytes)
        {
            using (var fs = File.OpenRead(path))
            {
                var buf = new byte[Math.Min(bytes, (int)fs.Length)];
                fs.Read(buf, 0, buf.Length);
                return Encoding.ASCII.GetString(buf);
            }
        }

        // =====================================================================
        //  Build settings + olcum
        // =====================================================================

        static void AddSceneToBuildSettings(string scenePath)
        {
            if (string.IsNullOrEmpty(scenePath)) return;

            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (var s in scenes)
                if (string.Equals(s.path, scenePath, StringComparison.OrdinalIgnoreCase)) return;

            scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        /// <summary>Sahneyi acip icindekileri sayar — "kuruldu" iddiasini sayiya cevirir.</summary>
        static string MeasureScene(string scenePath)
        {
            if (string.IsNullOrEmpty(scenePath)) return "olculemedi";

            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            var spawns = UnityEngine.Object.FindObjectsByType<BSPSpawnPoint>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            int t = 0, ct = 0, none = 0;
            foreach (var s in spawns)
            {
                if (s == null) continue;
                if (s.Team == BspTeam.Terrorist) t++;
                else if (s.Team == BspTeam.CounterTerrorist) ct++;
                else none++;
            }

            var bound = MapEntityBinder.BindAll();

            int tris = 0;
            var filters = UnityEngine.Object.FindObjectsByType<MeshFilter>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var f in filters)
                if (f != null && f.sharedMesh != null) tris += f.sharedMesh.triangles.Length / 3;

            EditorSceneManager.SaveScene(scene);

            return string.Format("ucgen={0} spawn(T={1} CT={2} takimsiz={3}) {4}",
                                 tris, t, ct, none, bound);
        }

        static string DescribeRotation(MapRotation rotation)
        {
            if (rotation == null || rotation.Count == 0) return "(bos)";

            var names = new List<string>();
            for (int i = 0; i < rotation.Count; i++)
            {
                var m = rotation.Get(i);
                names.Add(m != null ? m.DisplayName : "?");
            }
            return string.Join(" -> ", names.ToArray());
        }
    }
}
