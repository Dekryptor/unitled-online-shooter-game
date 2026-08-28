using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// **Orijinal CS 1.6 / Half-Life kurulumundaki WAD dosyalarini bulur.**
    ///
    /// GoldSrc haritalarindaki texture'larin hepsi BSP'nin icinde DEGIL. Harita
    /// yapimcisi ortak texture'lari (duvar, zemin, gokyuzu, dekal) oyunun kendi
    /// WAD arsivlerinden kullanir ve BSP yalnizca ISMI tasir. WAD yoksa importer
    /// o yuzeyi cozemiyor ve Unity'nin varsayilan materyaline dusuyor.
    ///
    /// Olculdu: dust2'de 12 renderer slotu boyle kalmisti.
    ///
    /// Cozum arsivleri PROJEYE KOPYALAMAK degil — ~42 MB Valve icerigi olur.
    /// Onun yerine kurulum klasoru importer'a **arama yolu** olarak veriliyor.
    /// Yol EditorPrefs'te saklaniyor; baska bir makinede farkliysa
    /// <c>Tools → Bhop → Haritalar → WAD Klasorunu Sec</c> ile degistirilir.
    /// </summary>
    public static class WadLibrary
    {
        const string PrefKey = "Bhop.WadRoot";

        /// <summary>Half-Life kurulumunun aranacagi tipik yerler.</summary>
        static readonly string[] Guesses =
        {
            @"C:\Program Files (x86)\Steam\steamapps\common\Half-Life",
            @"C:\Program Files\Steam\steamapps\common\Half-Life",
            @"D:\Steam\steamapps\common\Half-Life",
            @"D:\SteamLibrary\steamapps\common\Half-Life",
            @"E:\SteamLibrary\steamapps\common\Half-Life",
        };

        /// <summary>WAD'larin durdugu alt klasorler.</summary>
        static readonly string[] SubFolders = { "cstrike", "valve", "cstrike_hd", "valve_hd" };

        /// <summary>Half-Life kurulum kokü. Bulunamazsa bos.</summary>
        public static string Root
        {
            get
            {
                string saved = EditorPrefs.GetString(PrefKey, "");
                if (!string.IsNullOrEmpty(saved) && Directory.Exists(saved)) return saved;

                foreach (string g in Guesses)
                    if (Directory.Exists(g)) { EditorPrefs.SetString(PrefKey, g); return g; }

                return "";
            }
            set { EditorPrefs.SetString(PrefKey, value ?? ""); }
        }

        /// <summary>
        /// Importer'a verilecek arama klasorleri. Kurulum yoksa bos liste doner —
        /// o zaman importer eskisi gibi yalnizca proje icine bakar.
        /// </summary>
        public static List<string> SearchDirectories()
        {
            var dirs = new List<string>();
            string root = Root;
            if (string.IsNullOrEmpty(root)) return dirs;

            foreach (string sub in SubFolders)
            {
                string d = Path.Combine(root, sub);
                if (Directory.Exists(d)) dirs.Add(d);
            }
            return dirs;
        }

        /// <summary>Bulunan .wad dosyalari (rapor icin).</summary>
        public static List<string> WadFiles()
        {
            var files = new List<string>();
            foreach (string d in SearchDirectories())
                files.AddRange(Directory.GetFiles(d, "*.wad", SearchOption.TopDirectoryOnly));
            return files;
        }

        [MenuItem("Tools/Bhop/Haritalar/WAD Kutuphanesini Goster", false, 130)]
        public static void Report()
        {
            string root = Root;
            if (string.IsNullOrEmpty(root))
            {
                Debug.LogWarning(
                    "[WAD] Half-Life kurulumu bulunamadi. " +
                    "Tools → Bhop → Haritalar → WAD Klasorunu Sec ile elle goster.");
                return;
            }

            var files = WadFiles();
            var sb = new StringBuilder("[WAD] kok: " + root + "\n");
            sb.AppendLine("  arama klasoru: " + string.Join(", ", SearchDirectories()));
            sb.AppendLine("  bulunan arsiv: " + files.Count);
            files.Sort();
            foreach (string f in files)
                sb.AppendLine(string.Format("    {0,10:N0} B  {1}",
                                            new FileInfo(f).Length, Path.GetFileName(f)));
            Debug.Log(sb.ToString());
        }

        [MenuItem("Tools/Bhop/Haritalar/WAD Klasorunu Sec", false, 131)]
        public static void Pick()
        {
            string picked = EditorUtility.OpenFolderPanel(
                "Half-Life / CS 1.6 kurulum klasoru", Root, "");
            if (string.IsNullOrEmpty(picked)) return;

            Root = picked;
            Report();
        }
    }
}
