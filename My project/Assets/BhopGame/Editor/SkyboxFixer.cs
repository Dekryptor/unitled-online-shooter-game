using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using BhopGame.Maps;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// Her haritaya DOGRU gokyuzunu takar.
    ///
    /// GoldSrc haritalari worldspawn'da bir <c>skyname</c> tasir ve gokyuzu
    /// <c>gfx/env/&lt;skyname&gt;{ft,bk,lf,rt,up,dn}.tga</c> dosyalarindan kurulur.
    /// Bu dosyalar yoksa importer duz bir gradient'e duser — "gokyuzu yanlis"
    /// sikayetinin sebebi budur.
    ///
    /// Olculen durum:
    ///   dust2      -> skyname "trainyard"  (dosyalar YOK)
    ///   mirage     -> skyname "csgo_dust"  (dosyalar VAR)
    ///   pasable    -> skyname "jhnebula3"  (dosyalar VAR)
    ///   surf_ski_2 -> skyname "office"     (dosyalar YOK)
    ///
    /// Dosyasi olmayan haritalar icin asagidaki <see cref="Substitutes"/> tablosundan
    /// en yakin gokyuzu kullanilir ve bu rapora ACIKCA yazilir — sessizce yanlis
    /// bir gokyuzu takmiyoruz.
    /// </summary>
    public static class SkyboxFixer
    {
        const string EnvFolder = "Assets/Maps/cstrike/gfx/env";
        const string RotationPath = "Assets/BhopGame/Settings/Maps/MapRotation.asset";

        static readonly string[] Suffixes = { "ft", "bk", "lf", "rt", "up", "dn" };
        static readonly string[] Properties =
            { "_FrontTex", "_BackTex", "_LeftTex", "_RightTex", "_UpTex", "_DownTex" };

        /// <summary>
        /// Dosyasi olmayan gokyuzleri icin yerine gecen set.
        /// trainyard ve office ikisi de acik hava/gunduz; csgo_dust ikisine de uyuyor.
        /// </summary>
        static readonly Dictionary<string, string> Substitutes = new Dictionary<string, string>
        {
            { "trainyard", "csgo_dust" },
            { "office",    "csgo_dust" },
            { "desert",    "csgo_dust" },
            { "dust",      "csgo_dust" },
        };

        [MenuItem("Tools/Bhop/Haritalar/Gokyuzlerini Duzelt", priority = 4)]
        public static void RunMenu()
        {
            Debug.Log(Run());
        }

        public static string Run()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== GOKYUZU DUZELTMESI ===");
            sb.AppendLine("kullanilabilir doku setleri: " + string.Join(", ", AvailableSkies()));
            sb.AppendLine();

            var rotation = AssetDatabase.LoadAssetAtPath<MapRotation>(RotationPath);
            if (rotation == null) return "MapRotation yok";

            // OpenScene kullanilmayan asset'leri bosaltir — yollari ONCE topla.
            var scenePaths = new List<string>();
            var mapNames = new List<string>();
            for (int i = 0; i < rotation.Count; i++)
            {
                var m = rotation.Get(i);
                if (m == null || string.IsNullOrEmpty(m.ScenePath)) continue;
                scenePaths.Add(m.ScenePath);
                mapNames.Add(m.SceneName);
            }

            for (int i = 0; i < scenePaths.Count; i++)
                sb.AppendLine(FixOne(scenePaths[i], mapNames[i]));

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return sb.ToString();
        }

        static string FixOne(string scenePath, string mapName)
        {
            string bsp = FindBsp(mapName);
            string skyName = bsp != null ? ReadSkyName(bsp) : null;

            if (string.IsNullOrEmpty(skyName))
                return string.Format("{0,-24} skyname yok -> gradient birakildi", mapName);

            string used = skyName;
            string note = "";

            if (!SkyExists(skyName))
            {
                string sub;
                if (Substitutes.TryGetValue(skyName.ToLowerInvariant(), out sub) && SkyExists(sub))
                {
                    used = sub;
                    note = "  (ASIL '" + skyName + "' dokulari YOK, yerine '" + sub + "' kullanildi)";
                }
                else
                {
                    return string.Format("{0,-24} skyname '{1}' -> DOKU YOK, gradient kaldi. " +
                                         "gfx/env icine {1}{{ft,bk,lf,rt,up,dn}}.tga koy.",
                                         mapName, skyName);
                }
            }

            var mat = BuildMaterial(mapName, used);
            if (mat == null)
                return string.Format("{0,-24} materyal kurulamadi", mapName);

            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            RenderSettings.skybox = mat;
            DynamicGI.UpdateEnvironment();

            // RenderSettings'i koddan degistirmek sahneyi KIRLI ISARETLEMEZ; bu yuzden
            // SaveOpenScenes() hicbir sey yazmaz ve degisiklik oyuna hic ulasmaz
            // (ilk denemede tam olarak bu oldu — Editor'de dogru gorunup oyunda
            // eski gradient gokyuzu kaliyordu). Once kirlet, sonra ACIKCA kaydet.
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            return string.Format("{0,-24} skyname '{1}' -> {2} (6 yuz){3}",
                                 mapName, skyName, used, note);
        }

        // ------------------------------------------------------------------ yardimcilar

        static Material BuildMaterial(string mapName, string skyName)
        {
            var shader = Shader.Find("Skybox/6 Sided");
            if (shader == null) return null;

            string dir = "Assets/CS16Importer/Materials/" + mapName;
            if (!AssetDatabase.IsValidFolder(dir))
                AssetDatabase.CreateFolder("Assets/CS16Importer/Materials", mapName);

            string path = dir + "/" + mapName + "_sky6.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;

            for (int i = 0; i < 6; i++)
            {
                string texPath = EnvFolder + "/" + skyName + Suffixes[i] + ".tga";

                // Gokyuzu dokularinda WRAP MUTLAKA Clamp olmali; Repeat birakilirsa
                // yuzlerin birlestigi yerlerde ince dikis cizgileri gorunur.
                var imp = AssetImporter.GetAtPath(texPath) as TextureImporter;
                if (imp != null && (imp.wrapMode != TextureWrapMode.Clamp || imp.mipmapEnabled))
                {
                    imp.wrapMode = TextureWrapMode.Clamp;
                    imp.mipmapEnabled = false;
                    imp.SaveAndReimport();
                }

                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                if (tex != null) mat.SetTexture(Properties[i], tex);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        static bool SkyExists(string skyName)
        {
            foreach (var s in Suffixes)
                if (AssetDatabase.LoadAssetAtPath<Texture2D>(EnvFolder + "/" + skyName + s + ".tga") == null)
                    return false;
            return true;
        }

        static List<string> AvailableSkies()
        {
            var found = new List<string>();
            string dir = Path.Combine(Application.dataPath, "Maps/cstrike/gfx/env");
            if (!Directory.Exists(dir)) return found;

            foreach (var f in Directory.GetFiles(dir, "*ft.tga"))
            {
                string n = Path.GetFileNameWithoutExtension(f);
                found.Add(n.Substring(0, n.Length - 2));
            }
            return found;
        }

        static string FindBsp(string mapName)
        {
            string mapsDir = Path.Combine(Application.dataPath, "Maps");
            if (!Directory.Exists(mapsDir)) return null;

            foreach (var f in Directory.GetFiles(mapsDir, mapName + ".bsp", SearchOption.AllDirectories))
                return f;
            return null;
        }

        /// <summary>
        /// worldspawn'daki "skyname". Entity lump BSP'nin SONUNDA oldugu icin
        /// dosyanin tamamini tariyoruz — bastan 512 KB okumak onu kacirir.
        /// </summary>
        static string ReadSkyName(string bspPath)
        {
            try
            {
                string text = System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(bspPath));
                var m = System.Text.RegularExpressions.Regex.Match(text, "\"skyname\"\\s*\"([^\"]*)\"");
                return m.Success ? m.Groups[1].Value : null;
            }
            catch { return null; }
        }
    }
}
