using System.Collections.Generic;
using System.IO;
using System.Text;
using CS16Importer;
using UnityEditor;
using UnityEngine;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// **Hangi haritada hangi texture eksik?**
    ///
    /// Yeniden import etmeden cevap verir: her <c>.bsp</c>'yi acar, miptex
    /// listesini okur ve her ismi once BSP'nin ICINDE, sonra bulunan WAD
    /// arsivlerinde arar. Cozulemeyen isimler eksik olanlardir.
    ///
    /// Iki kolon uretir:
    ///   <b>projeyle</b>      — yalnizca Assets/Maps altindaki arsivlerle
    ///   <b>+ oyun WAD'lari</b> — orijinal CS 1.6 kurulumu da eklendiginde
    ///
    /// Iki kolon arasindaki fark, <see cref="WadLibrary"/>'yi devreye almanin
    /// gercekten ne kazandirdigini SAYIYLA gosterir — yeniden import etmeden once.
    /// </summary>
    public static class MissingTextureReport
    {
        [MenuItem("Tools/Bhop/Haritalar/Eksik Texture Raporu", false, 132)]
        public static void Run()
        {
            var bsps = FindBsps();
            if (bsps.Count == 0) { Debug.LogWarning("[Texture] .bsp bulunamadi."); return; }

            var projectDirs = ProjectDirs();
            var withGame = new List<string>(projectDirs);
            withGame.AddRange(WadLibrary.SearchDirectories());

            var sb = new StringBuilder();
            sb.AppendLine("[Texture] eksik texture raporu");
            sb.AppendLine("  oyun WAD kokü: " +
                          (string.IsNullOrEmpty(WadLibrary.Root) ? "(YOK)" : WadLibrary.Root));
            sb.AppendLine();
            sb.AppendLine("  harita                         toplam  projeyle  + oyun WAD'lari");

            int totalBefore = 0, totalAfter = 0;
            var stillMissing = new List<string>();

            foreach (string bspPath in bsps)
            {
                List<string> missA, missB;
                int total = Resolve(bspPath, projectDirs, out missA);
                Resolve(bspPath, withGame, out missB);

                totalBefore += missA.Count;
                totalAfter += missB.Count;

                sb.AppendLine(string.Format("  {0,-30} {1,6} {2,9} {3,15}",
                                            Path.GetFileNameWithoutExtension(bspPath),
                                            total, missA.Count, missB.Count));

                if (missB.Count > 0)
                {
                    stillMissing.Add("    " + Path.GetFileNameWithoutExtension(bspPath) + ": " +
                                     string.Join(", ", missB.ToArray(), 0, Mathf.Min(20, missB.Count)) +
                                     (missB.Count > 20 ? " ... (+" + (missB.Count - 20) + ")" : ""));
                }
            }

            sb.AppendLine();
            sb.AppendLine("  TOPLAM eksik: projeyle " + totalBefore +
                          "  ->  oyun WAD'lariyla " + totalAfter);

            if (stillMissing.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("  Oyun WAD'larina ragmen cozulemeyenler (haritanin kendi ozel wad'i):");
                foreach (string s in stillMissing) sb.AppendLine(s);
            }

            Debug.Log(sb.ToString());
        }

        /// <summary>
        /// BSP'nin texture'larini verilen klasorlerle cozmeye calisir.
        /// Donen deger toplam miptex sayisi; <paramref name="missing"/> cozulemeyenler.
        /// </summary>
        static int Resolve(string bspPath, IList<string> searchDirs, out List<string> missing)
        {
            missing = new List<string>();

            var log = new BspLog { EchoToConsole = false };
            BspFile bsp;
            try { bsp = BSPParser.ParseFile(bspPath, log); }
            catch (System.Exception e)
            {
                missing.Add("(BSP okunamadi: " + e.Message + ")");
                return 0;
            }
            if (bsp == null || bsp.MipTextures == null) return 0;

            // worldspawn'daki "wad" anahtari — haritanin HANGI arsivleri istedigi.
            var entities = BSPEntityParser.Parse(bsp.EntitiesText, log);
            var wadList = BSPEntityParser.GetWadList(entities, log);

            using (var lib = BspTextureLibrary.Build(bsp, wadList, searchDirs, log))
            {
                missing.AddRange(lib.MissingNames);
                return bsp.MipTextures.Length;
            }
        }

        static List<string> ProjectDirs()
        {
            var dirs = new List<string>();
            string maps = Path.Combine(Application.dataPath, "Maps");
            if (Directory.Exists(maps)) dirs.Add(maps);
            string cstrike = Path.Combine(maps, "cstrike");
            if (Directory.Exists(cstrike)) dirs.Add(cstrike);
            return dirs;
        }

        /// <summary>Rotasyondaki haritalarin kaynak .bsp dosyalari.</summary>
        static List<string> FindBsps()
        {
            var result = new List<string>();
            string maps = Path.Combine(Application.dataPath, "Maps");
            if (!Directory.Exists(maps)) return result;

            var seen = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (string f in Directory.GetFiles(maps, "*.bsp", SearchOption.AllDirectories))
                if (seen.Add(Path.GetFileNameWithoutExtension(f))) result.Add(f);

            result.Sort();
            return result;
        }
    }
}
