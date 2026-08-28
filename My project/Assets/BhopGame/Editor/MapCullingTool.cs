using System.Text;
using UnityEditor;
using UnityEngine;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// **Harita geometrisini cift tarafli render eder.**
    ///
    /// Importer'in opak shader'i (<c>CS16Importer/BSPLightmapped</c>)
    /// <c>_Cull = 2 (Back)</c> ile geliyor: bir yuzeyin yalnizca on yuzu ciziliyor,
    /// arkasindan bakildiginda yuzey **yok** gibi gorunuyor.
    ///
    /// GoldSrc haritalarinda bu sorun cikariyor cunku bircok brush "tek yuzlu"
    /// dusunulerek yapilmis (ince paneller, tabelalar, parmakliklar, merdiven
    /// yanlari, bazi rampalar). Oyuncu onlarin arkasina gectiginde duvar
    /// kayboluyor ve haritanin icini goruyor.
    ///
    /// Ucret: cift tarafli render overdraw'i artirir. Bu haritalar cok kucuk
    /// (30-270 renderer) ve modern bir GPU icin olculebilir bir maliyet degil;
    /// gorsel hata ise oyunu bozuyor. Saydam shader zaten <c>_Cull = 0</c> ile
    /// geliyordu — yani ayni tercih orada bastan yapilmis.
    ///
    /// Geri almak icin <see cref="RestoreBackfaceCulling"/>.
    /// </summary>
    public static class MapCullingTool
    {
        const string MaterialRoot = "Assets/CS16Importer/Materials";

        /// <summary>UnityEngine.Rendering.CullMode degerleri.</summary>
        const float CullOff = 0f;
        const float CullBack = 2f;

        [MenuItem("Tools/Bhop/Haritalar/Materyalleri Cift Tarafli Yap", false, 140)]
        public static void MakeDoubleSided() { Apply(CullOff, "cift tarafli (Cull Off)"); }

        [MenuItem("Tools/Bhop/Haritalar/Materyalleri Tek Tarafli Yap (geri al)", false, 141)]
        public static void RestoreBackfaceCulling() { Apply(CullBack, "tek tarafli (Cull Back)"); }

        static void Apply(float cull, string label)
        {
            if (!AssetDatabase.IsValidFolder(MaterialRoot))
            {
                Debug.LogWarning("[Culling] materyal klasoru yok: " + MaterialRoot);
                return;
            }

            var perMap = new System.Collections.Generic.Dictionary<string, int>();
            int changed = 0, skipped = 0, total = 0;

            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { MaterialRoot }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null || !m.HasProperty("_Cull")) { skipped++; continue; }

                total++;
                if (Mathf.Approximately(m.GetFloat("_Cull"), cull)) continue;

                m.SetFloat("_Cull", cull);
                EditorUtility.SetDirty(m);
                changed++;

                // Assets/CS16Importer/Materials/<harita>/<ad>.mat
                string map = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path));
                int c;
                perMap.TryGetValue(map, out c);
                perMap[map] = c + 1;
            }

            AssetDatabase.SaveAssets();

            var sb = new StringBuilder();
            sb.AppendFormat("[Culling] {0}: {1}/{2} materyal degistirildi ({3} uygun degil)\n",
                            label, changed, total, skipped);
            var keys = new System.Collections.Generic.List<string>(perMap.Keys);
            keys.Sort();
            foreach (string k in keys) sb.AppendFormat("  {0,-28} {1}\n", k, perMap[k]);
            Debug.Log(sb.ToString());
        }
    }
}
