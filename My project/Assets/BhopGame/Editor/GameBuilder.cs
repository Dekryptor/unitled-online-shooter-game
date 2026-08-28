using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// DAGITILABILIR BUILD (Faz 11 / I maddesi).
    ///
    /// Amac: klasoru oldugu gibi arkadasa gonderebilmek. Karsi taraf
    /// <b>Steam -> Oyun Ekle -> Steam disi bir oyun ekle</b> deyip bhop.exe'yi
    /// secince overlay'li, davet alabilen bir oyun aciliyor.
    ///
    ///   1. Windows x64 standalone -> C:\bhopgamedata\bhop.exe
    ///      Sahne listesi Build Settings'teki AKTIF sahnelerden, o siradan alinir.
    ///   2. exe'nin YANINA <c>steam_appid.txt</c> (icerik: 480). Steamworks bu dosya
    ///      olmadan Steam disi baslatilmis bir oyunda init OLMAZ — sessizce doner ve
    ///      lobi/davet calismaz.
    ///   3. <c>OKU-BENI.txt</c> — arkadasa kisa Turkce kurulum notu.
    ///   4. <c>steam_api64.dll</c> DOGRULAMASI: Unity bunu normalde Plugins'ten kopyalar,
    ///      ama kopyalamadigi durumlar var. Build sonrasi VARLIGI kontrol edilir;
    ///      yoksa paketten bulunup kopyalanir, bulunamazsa ACIKCA uyari verilir.
    ///
    /// "Yesil log kanit degildir": rapor sadece "basarili" demez, her satirda
    /// olculmus bir sayi vardir (dosya boyutu, sahne sayisi, klasor boyutu,
    /// BuildReport'un hata/uyari sayaclari).
    /// </summary>
    public static class GameBuilder
    {
        public const string OutputFolder = @"C:\bhopgamedata";
        public const string ExeName      = "bhop.exe";

        /// <summary>
        /// Spacewar. Kullanicinin kendi App ID'si yok; 480 herkeste kurulu olan
        /// test uygulamasi ve Steam disi eklenen oyunlarda overlay + lobi icin yeterli.
        /// </summary>
        const string SteamAppId = "480";

        // =====================================================================
        //  Menu
        // =====================================================================

        [MenuItem("Tools/Bhop/Build Al (C:\\bhopgamedata)", priority = 200)]
        public static void BuildMenu()
        {
            Debug.Log(Build());
        }

        // =====================================================================
        //  Ana akis
        // =====================================================================

        public static string Build()
        {
            var report = new StringBuilder();
            report.AppendLine("=== BHOP DAGITILABILIR BUILD ===");
            report.AppendLine("hedef klasor: " + OutputFolder);
            report.AppendLine();

            // --- 1) Sahne listesi -------------------------------------------
            // Sirayi kullanici Build Settings'ten duzenliyor; burasi sadece OKUR.
            var scenes = EnabledScenes();
            if (scenes.Count == 0)
            {
                string err = "HATA: Build Settings'te AKTIF (tik'li) hic sahne yok. " +
                             "Build alinmadi. File -> Build Profiles / Build Settings'ten " +
                             "en az bir sahne ekleyip isaretle (0. sahne ana menu olmali).";
                Debug.LogError(err);
                return report.Append(err).ToString();
            }

            report.AppendLine("aktif sahne sayisi: " + scenes.Count);
            for (int i = 0; i < scenes.Count; i++)
                report.AppendLine("  [" + i + "] " + Path.GetFileNameWithoutExtension(scenes[i]) +
                                  "   (" + scenes[i] + ")");
            report.AppendLine();

            // --- 2) Hedef klasor --------------------------------------------
            // Klasoru KOMPLE SILMIYORUZ: kullanicinin oraya koydugu bir sey olabilir
            // (config, kayit, ekran goruntusu). Sadece ne kadarinin ezilecegini sayiyoruz.
            report.Append(DescribeExistingFolder());

            Directory.CreateDirectory(OutputFolder);
            string exePath = Path.Combine(OutputFolder, ExeName);

            // --- 3) Build ----------------------------------------------------
            var options = new BuildPlayerOptions
            {
                scenes           = scenes.ToArray(),
                locationPathName = exePath,
                target           = BuildTarget.StandaloneWindows64,
                targetGroup      = BuildTargetGroup.Standalone,
                subtarget        = (int)StandaloneBuildSubtarget.Player,
                options          = BuildOptions.None,
            };

            BuildReport buildReport;
            try
            {
                buildReport = BuildPipeline.BuildPlayer(options);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                report.AppendLine("HATA: BuildPipeline istisna atti -> " + e.Message);
                return report.ToString();
            }

            var summary = buildReport.summary;

            // --- 4) Build sonrasi dosyalar -----------------------------------
            string appIdNote = WriteSteamAppId();
            string readmeNote = WriteReadme(scenes);
            string dllNote = EnsureSteamApiDll();

            // --- 5) DOGRULAMA RAPORU ----------------------------------------
            report.AppendLine();
            report.AppendLine("--- BUILD ---");
            report.AppendLine("BuildReport.summary.result : " + summary.result);
            report.AppendLine("hata / uyari               : " + summary.totalErrors + " / " + summary.totalWarnings);
            report.AppendLine("sure                       : " + summary.totalTime.TotalSeconds.ToString("F1") + " sn");
            report.AppendLine("Unity'nin bildirdigi boyut : " + Mb(summary.totalSize));
            report.AppendLine("build edilen sahne         : " + scenes.Count +
                              "  -> " + string.Join(", ", SceneNames(scenes)));

            report.AppendLine();
            report.AppendLine("--- DOSYA DOGRULAMASI (diskten okundu) ---");
            report.AppendLine(FileLine("bhop.exe", exePath));
            report.AppendLine(FileLine("UnityPlayer.dll", Path.Combine(OutputFolder, "UnityPlayer.dll")));
            report.AppendLine("bhop_Data/                 : " +
                              (Directory.Exists(Path.Combine(OutputFolder, "bhop_Data")) ? "VAR" : "YOK"));
            report.AppendLine("MonoBleedingEdge/          : " +
                              (Directory.Exists(Path.Combine(OutputFolder, "MonoBleedingEdge")) ? "VAR" : "YOK"));
            report.AppendLine(appIdNote);
            report.AppendLine(dllNote);
            report.AppendLine(readmeNote);

            long totalBytes;
            int totalFiles;
            MeasureFolder(OutputFolder, out totalFiles, out totalBytes);
            report.AppendLine();
            report.AppendLine("klasor toplami             : " + totalFiles + " dosya, " + Mb(totalBytes));

            // Sonucu "basarili" diye degil, olculen degerlerle bitir.
            report.AppendLine();
            report.AppendLine("OZET: result=" + summary.result +
                              ", sahne=" + scenes.Count +
                              ", hata=" + summary.totalErrors +
                              ", uyari=" + summary.totalWarnings +
                              ", exe=" + (File.Exists(exePath) ? Mb(new FileInfo(exePath).Length) : "YOK") +
                              ", klasor=" + Mb(totalBytes));

            return report.ToString();
        }

        // =====================================================================
        //  Sahne listesi
        // =====================================================================

        /// <summary>
        /// Build Settings'teki AKTIF sahneler, Build Settings sirasiyla.
        /// Diskte olmayan bir yol varsa (sahne silinmis ama listede kalmis) atlanir —
        /// yoksa build o satirda patlar ve sebebi anlasilmaz.
        /// </summary>
        static List<string> EnabledScenes()
        {
            var list = new List<string>();
            foreach (var s in EditorBuildSettings.scenes)
            {
                if (s == null || !s.enabled) continue;
                if (string.IsNullOrEmpty(s.path)) continue;
                if (!File.Exists(s.path))
                {
                    Debug.LogWarning("Build Settings'te var ama diskte yok, atlandi: " + s.path);
                    continue;
                }
                list.Add(s.path);
            }
            return list;
        }

        /// <summary>Rapor icin sahne yollarini kisa isimlere cevirir (sira korunur).</summary>
        static string[] SceneNames(List<string> scenes)
        {
            var names = new string[scenes.Count];
            for (int i = 0; i < scenes.Count; i++)
                names[i] = Path.GetFileNameWithoutExtension(scenes[i]);
            return names;
        }

        // =====================================================================
        //  Hedef klasor
        // =====================================================================

        /// <summary>
        /// Klasorde onceden ne oldugunu SAYIYLA yazar. Klasoru silmiyoruz;
        /// Unity ayni isimli dosyalarin uzerine yazar, geri kalani yerinde kalir.
        /// </summary>
        static string DescribeExistingFolder()
        {
            var sb = new StringBuilder();
            if (!Directory.Exists(OutputFolder))
            {
                sb.AppendLine("hedef klasor yok, olusturulacak.");
                return sb.ToString();
            }

            int files;
            long bytes;
            MeasureFolder(OutputFolder, out files, out bytes);

            sb.AppendLine("hedef klasor ZATEN VAR: " + files + " dosya, " + Mb(bytes));
            sb.AppendLine("  klasor SILINMIYOR — ayni isimli dosyalarin uzerine yazilacak,");
            sb.AppendLine("  senin koydugun diger dosyalar yerinde kalacak.");

            // Uzerine yazilmasi kesin olanlari ayrica say.
            string[] willOverwrite = { ExeName, "UnityPlayer.dll", "steam_appid.txt",
                                       "OKU-BENI.txt", "steam_api64.dll" };
            int hit = 0;
            foreach (var f in willOverwrite)
                if (File.Exists(Path.Combine(OutputFolder, f))) hit++;

            int dataFiles = 0;
            long dataBytes = 0;
            string dataDir = Path.Combine(OutputFolder, "bhop_Data");
            if (Directory.Exists(dataDir)) MeasureFolder(dataDir, out dataFiles, out dataBytes);

            sb.AppendLine("  uzerine yazilacak kok dosya : " + hit + " / " + willOverwrite.Length);
            sb.AppendLine("  bhop_Data/ icinde ezilecek  : " + dataFiles + " dosya, " + Mb(dataBytes));

            return sb.ToString();
        }

        // =====================================================================
        //  steam_appid.txt
        // =====================================================================

        /// <summary>
        /// Steamworks init'i, oyun Steam'in kendi kutuphanesinden BASLATILMADIGI zaman
        /// App ID'yi bu dosyadan okur. Exe'nin yaninda olmak zorunda (calisma dizini).
        /// </summary>
        static string WriteSteamAppId()
        {
            string path = Path.Combine(OutputFolder, "steam_appid.txt");
            try
            {
                // Tek satir, bosluk yok. Bazi Steamworks surumleri sondaki BOM'da takiliyor,
                // bu yuzden UTF8 yerine ASCII yaziyoruz.
                File.WriteAllText(path, SteamAppId, new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                return "steam_appid.txt            : YAZILAMADI -> " + e.Message;
            }

            string content = File.ReadAllText(path);
            var info = new FileInfo(path);
            return "steam_appid.txt            : VAR, " + info.Length + " byte, icerik=\"" + content.Trim() + "\"" +
                   (content.Trim() == SteamAppId ? "" : "   !! beklenen " + SteamAppId);
        }

        // =====================================================================
        //  steam_api64.dll
        // =====================================================================

        /// <summary>
        /// Once build klasorune bak. Yoksa Steamworks.NET paketinden bul ve kopyala.
        /// Bulunamazsa sessizce gecme — bu dll olmadan oyun aciliyor ama Steam
        /// tarafi (lobi, davet, overlay) hicbir sey yapmiyor.
        /// </summary>
        static string EnsureSteamApiDll()
        {
            string target = Path.Combine(OutputFolder, "steam_api64.dll");

            if (File.Exists(target))
            {
                return "steam_api64.dll            : VAR (Unity kopyalamis), " +
                       Mb(new FileInfo(target).Length);
            }

            string source = FindSteamApiDll();
            if (source == null)
            {
                string warn = "steam_api64.dll            : !! YOK ve KAYNAK BULUNAMADI. " +
                              "Steam lobisi/daveti/overlay CALISMAZ. Steamworks.NET paketindeki " +
                              "Plugins/steam_api64.dll dosyasini elle " + OutputFolder + " icine kopyala.";
                Debug.LogWarning(warn);
                return warn;
            }

            try
            {
                File.Copy(source, target, true);
            }
            catch (Exception e)
            {
                string warn = "steam_api64.dll            : !! kopyalanamadi -> " + e.Message +
                              "  (kaynak: " + source + ")";
                Debug.LogWarning(warn);
                return warn;
            }

            return "steam_api64.dll            : Unity kopyalamamis, ELLE KOPYALANDI, " +
                   Mb(new FileInfo(target).Length) + "\n" +
                   "                             kaynak: " + source;
        }

        /// <summary>
        /// Steamworks.NET UPM paketi olarak geliyor, yani dll <c>Library/PackageCache</c>
        /// altinda hash'li bir klasorde duruyor. Assets altina elle kopyalanmis bir
        /// surum de olabilir — ikisine de bak.
        /// </summary>
        static string FindSteamApiDll()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;

            string[] roots =
            {
                Path.Combine(projectRoot, "Packages"),
                Path.Combine(projectRoot, "Library/PackageCache"),
                Application.dataPath,
            };

            foreach (var root in roots)
            {
                if (!Directory.Exists(root)) continue;
                try
                {
                    var found = Directory.GetFiles(root, "steam_api64.dll", SearchOption.AllDirectories);
                    if (found.Length > 0) return found[0];
                }
                catch { /* erisim reddedilen alt klasorleri atla */ }
            }

            return null;
        }

        // =====================================================================
        //  OKU-BENI.txt
        // =====================================================================

        static string WriteReadme(List<string> scenes)
        {
            string path = Path.Combine(OutputFolder, "OKU-BENI.txt");

            var sb = new StringBuilder();
            sb.AppendLine("BHOP — nasil oynanir");
            sb.AppendLine("====================");
            sb.AppendLine();
            sb.AppendLine("1) Steam'i ac. Sol altta 'Oyun Ekle' -> 'Steam disi bir oyun ekle...' ->");
            sb.AppendLine("   'Gozat' ile bu klasordeki " + ExeName + " dosyasini sec ve ekle.");
            sb.AppendLine("2) Oyunu Steam kutuphanesinden baslat (masaustu kisayolundan DEGIL) —");
            sb.AppendLine("   yoksa Steam overlay ve arkadas daveti calismaz.");
            sb.AppendLine("   Steam -> Ayarlar -> Oyun Ici -> 'Steam Overlay'i etkinlestir' acik olmali.");
            sb.AppendLine("3) Beraber oynamak icin: biriniz ana menude OYUN KUR'a basar, sonra");
            sb.AppendLine("   Shift+Tab ile overlay'i acip arkadasini davet eder.");
            sb.AppendLine("   Digeri gelen daveti kabul eder ya da menude ARKADASA KATIL'a basar.");
            sb.AppendLine("4) Kontroller: WASD + bosluk (bhop), fare sag/sol tik = revolverler,");
            sb.AppendLine("   R doldur, T sikistiysan yeniden dog, E kapi/dugme,");
            sb.AppendLine("   TAB skor tablosu, F9 lobi paneli, ESC menu.");
            sb.AppendLine();
            sb.AppendLine("Not: bu klasordeki steam_appid.txt dosyasini SILME — Steam baglantisi");
            sb.AppendLine("onun sayesinde kuruluyor.");
            sb.AppendLine();
            sb.AppendLine("(build tarihi: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") +
                          ", sahne sayisi: " + scenes.Count + ")");

            try
            {
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                return "OKU-BENI.txt               : YAZILAMADI -> " + e.Message;
            }

            var info = new FileInfo(path);
            int lines = File.ReadAllLines(path).Length;
            return "OKU-BENI.txt               : VAR, " + info.Length + " byte, " + lines + " satir";
        }

        // =====================================================================
        //  Olcum yardimcilari
        // =====================================================================

        static string FileLine(string label, string path)
        {
            string padded = label.PadRight(26);
            if (!File.Exists(path)) return padded + " : !! YOK  (" + path + ")";
            return padded + " : VAR, " + Mb(new FileInfo(path).Length);
        }

        static void MeasureFolder(string folder, out int files, out long bytes)
        {
            files = 0;
            bytes = 0;
            if (!Directory.Exists(folder)) return;

            foreach (var f in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
            {
                files++;
                try { bytes += new FileInfo(f).Length; }
                catch { /* kilitli dosya — sayiya girmesin, build'i durdurmasin */ }
            }
        }

        static string Mb(ulong bytes)
        {
            return Mb((long)bytes);
        }

        static string Mb(long bytes)
        {
            return (bytes / 1048576.0).ToString("F2") + " MB (" + bytes + " byte)";
        }
    }
}
