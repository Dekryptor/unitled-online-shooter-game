using System.Text;
using UnityEditor;
using UnityEngine;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// Dovus "hissi" degerlerini **asset'e acikca yazar**.
    ///
    /// CLAUDE.md'deki tuzak: bir asset kaydedildikten sonra C# tarafindaki alan
    /// varsayilanini degistirmek serialize edilmis degeri DEGISTIRMEZ. Yani
    /// <c>WeaponConfig.HeadDamage = 50f</c> yazmak <c>Revolver.asset</c>'i
    /// etkilemiyor — orada hala 75 duruyor. Bu araç farki kapatiyor.
    ///
    /// Yazilan degerler ve gerekceleri:
    ///  - <b>kafa hasari 75 -> 50</b>: 75'te govde+kafa = 75+25 = tam olum, yani
    ///    tek kafa vurusu neredeyse anlik oldurme. 50'de kafa iki vurus, govde dort.
    ///  - <b>iz rengi HDR</b>: bloom esigi 0,75 ve renk derecelendirme HDR oldugu
    ///    icin 1'in ustundeki degerler gercekten parliyor. 6,5 sari-beyaz bir
    ///    parlama veriyor.
    ///  - <b>iz materyali additive</b>: alfa harmanlamada HDR renk sonuk kaliyor;
    ///    katmali harmanlamada parlaklik toplanip bloom'a takiliyor.
    /// </summary>
    public static class CombatFeelSetup
    {
        const string ConfigPath = "Assets/BhopGame/Settings/Weapons/Revolver.asset";
        const string TracerMatPath = "Assets/BhopGame/Prefabs/Effects/TracerGlow.mat";
        const string NetPlayer = "Assets/BhopGame/Prefabs/Player/NetworkPlayer.prefab";

        public const float HeadDamage = 50f;
        public static readonly Color TracerColor = new Color(6.5f, 4.6f, 1.1f, 1f);
        public const float TracerWidth = 1.4f;
        public const float TracerLifetime = 0.10f;

        [MenuItem("Tools/Bhop/Dovus Hissini Uygula (kafa hasari + iz parlakligi)", false, 66)]
        public static void Apply()
        {
            var sb = new StringBuilder("[Dovus] degerler asset'e yaziliyor\n");

            var cfg = AssetDatabase.LoadAssetAtPath<Weapons.WeaponConfig>(ConfigPath);
            if (cfg == null)
            {
                Debug.LogError("[Dovus] WeaponConfig yok: " + ConfigPath);
                return;
            }

            sb.AppendFormat("  kafa hasari  : {0:F0} -> {1:F0}\n", cfg.HeadDamage, HeadDamage);
            sb.AppendFormat("  govde hasari : {0:F0} (degismedi)\n", cfg.BodyDamage);
            sb.AppendFormat("  iz rengi     : {0} -> {1}\n", cfg.TracerColor, TracerColor);
            sb.AppendFormat("  iz genisligi : {0:F2} -> {1:F2}\n", cfg.TracerWidth, TracerWidth);
            sb.AppendFormat("  iz omru      : {0:F2} -> {1:F2}\n", cfg.TracerLifetime, TracerLifetime);

            cfg.HeadDamage = HeadDamage;
            cfg.TracerColor = TracerColor;
            cfg.TracerWidth = TracerWidth;
            cfg.TracerLifetime = TracerLifetime;
            EditorUtility.SetDirty(cfg);

            Material mat = EnsureTracerMaterial(sb);
            int wired = WireTracerMaterial(mat, sb);
            sb.AppendFormat("  prefab'a baglanan iz materyali: {0}\n", wired);

            AssetDatabase.SaveAssets();

            // DOGRULAMA: diskten geri oku. Yesil log kanit degil.
            var check = AssetDatabase.LoadAssetAtPath<Weapons.WeaponConfig>(ConfigPath);
            sb.AppendFormat("  DISKTEN: kafa={0:F0} govde={1:F0} izRengi={2} genislik={3:F2}\n",
                            check.HeadDamage, check.BodyDamage, check.TracerColor, check.TracerWidth);
            sb.AppendFormat("  kafa/govde orani: {0:F2}x  (kafa {1} vurusta, govde {2} vurusta oldurur)\n",
                            check.HeadDamage / Mathf.Max(1f, check.BodyDamage),
                            Mathf.CeilToInt(100f / check.HeadDamage),
                            Mathf.CeilToInt(100f / check.BodyDamage));

            Debug.Log(sb.ToString());
        }

        /// <summary>Katmali (additive) unlit materyal — HDR rengin parlamasi icin sart.</summary>
        static Material EnsureTracerMaterial(StringBuilder sb)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(TracerMatPath);
            if (existing != null) { sb.AppendLine("  iz materyali : zaten var"); return existing; }

            if (!AssetDatabase.IsValidFolder("Assets/BhopGame/Prefabs/Effects"))
            {
                if (!AssetDatabase.IsValidFolder("Assets/BhopGame/Prefabs"))
                    AssetDatabase.CreateFolder("Assets/BhopGame", "Prefabs");
                AssetDatabase.CreateFolder("Assets/BhopGame/Prefabs", "Effects");
            }

            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Sprites/Default");

            var mat = new Material(sh) { name = "TracerGlow" };
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);   // Transparent
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 1f);       // Additive
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            mat.SetInt("_ZWrite", 0);
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);

            AssetDatabase.CreateAsset(mat, TracerMatPath);
            sb.AppendLine("  iz materyali : OLUSTURULDU (" + sh.name + ", katmali)");
            return mat;
        }

        static int WireTracerMaterial(Material mat, StringBuilder sb)
        {
            if (mat == null) return 0;

            var root = PrefabUtility.LoadPrefabContents(NetPlayer);
            if (root == null) return 0;

            var gun = root.GetComponent<Weapons.DualRevolver>();
            int n = 0;
            if (gun != null)
            {
                // Var olan materyali EZIYORUZ: eskisi alfa harmanliydi ve HDR
                // rengi sonduruyordu. Parlama istegi acikca geldi.
                gun.TracerMaterial = mat;
                n = 1;
                EditorUtility.SetDirty(gun);
            }

            PrefabUtility.SaveAsPrefabAsset(root, NetPlayer);
            PrefabUtility.UnloadPrefabContents(root);
            return n;
        }
    }
}
