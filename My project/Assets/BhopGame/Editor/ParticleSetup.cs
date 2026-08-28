using System.Text;
using UnityEditor;
using UnityEngine;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// Dovus parcacik efektlerini **koddan** uretir ve prefab olarak yazar:
    ///
    ///  - <b>BloodBurst</b>  — oyuncuya isabette kan patlamasi (vurulanin uzerinde doguyor)
    ///  - <b>MuzzleFlash</b> — namludan cikan atis parlamasi (namluya bagli)
    ///  - <b>ImpactDust</b>  — duvara isabette toz + kivilcim
    ///
    /// Neden prefab: kullanici Claude'u calistirmadan Inspector'dan sayilari
    /// degistirebilsin (CLAUDE.md prefab kurali). Bu araç yalnizca YENI olusturur;
    /// var olan prefab'in ayarlarina dokunmaz.
    ///
    /// Renkler HDR: bloom esigi 0,75 ve renk derecelendirme HDR oldugu icin
    /// 1'in ustundeki degerler gercekten PARLIYOR.
    /// </summary>
    public static class ParticleSetup
    {
        const string Folder = "Assets/BhopGame/Prefabs/Effects";
        const string BloodPath = Folder + "/BloodBurst.prefab";
        const string MuzzlePath = Folder + "/MuzzleFlash.prefab";
        const string ImpactPath = Folder + "/ImpactDust.prefab";
        const string MatPath = Folder + "/ParticleAdditive.mat";

        [MenuItem("Tools/Bhop/Parcacik Efektlerini Kur", false, 65)]
        public static void Setup()
        {
            EnsureFolder();
            var sb = new StringBuilder("[Parcacik] kurulum\n");

            Material additive = EnsureAdditiveMaterial();

            GameObject blood = BuildBlood(additive, sb);
            GameObject muzzle = BuildMuzzle(additive, sb);
            GameObject impact = BuildImpact(additive, sb);

            int wired = Wire(blood, muzzle, impact, sb);
            sb.AppendFormat("prefab'a baglanan alan: {0}\n", wired);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log(sb.ToString());
        }

        static void EnsureFolder()
        {
            if (!AssetDatabase.IsValidFolder("Assets/BhopGame/Prefabs"))
                AssetDatabase.CreateFolder("Assets/BhopGame", "Prefabs");
            if (!AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder("Assets/BhopGame/Prefabs", "Effects");
        }

        /// <summary>
        /// Katmali (additive) parcacik materyali. Additive sart: parcaciklar
        /// ust uste bindikce parlaklik toplanir ve bloom onlari yakalar.
        /// Alfa harmanlamada ayni efekt sonuk kalir.
        /// </summary>
        static Material EnsureAdditiveMaterial()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (existing != null) return existing;

            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (sh == null) sh = Shader.Find("Particles/Standard Unlit");
            if (sh == null) sh = Shader.Find("Sprites/Default");

            var mat = new Material(sh) { name = "ParticleAdditive" };
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);   // Transparent
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 1f);       // Additive
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            mat.SetInt("_ZWrite", 0);
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            mat.EnableKeyword("_ALPHAPREMULTIPLY_ON");

            AssetDatabase.CreateAsset(mat, MatPath);
            return mat;
        }

        // ------------------------------------------------------------------ kan

        static GameObject BuildBlood(Material mat, StringBuilder sb)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(BloodPath);
            if (existing != null) { sb.AppendLine("  BloodBurst   : zaten var, dokunulmadi"); return existing; }

            var go = new GameObject("BloodBurst");
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.duration = 0.5f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(90f, 260f);
            main.startSize = new ParticleSystem.MinMaxCurve(3f, 9f);
            main.gravityModifier = 1.6f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 64;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.55f, 0.02f, 0.02f), new Color(0.30f, 0.00f, 0.00f));

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 26) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 42f;
            shape.radius = 2f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Fade(new Color(0.55f, 0.02f, 0.02f));

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(
                1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.35f));

            ApplyRenderer(ps, mat);

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, BloodPath);
            Object.DestroyImmediate(go);

            sb.AppendLine("  BloodBurst   : 26 parcacik, hiz 90-260, omur 0,25-0,60 sn, yercekimi 1,6");
            return prefab;
        }

        // ------------------------------------------------------------------ namlu

        static GameObject BuildMuzzle(Material mat, StringBuilder sb)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(MuzzlePath);
            if (existing != null) { sb.AppendLine("  MuzzleFlash  : zaten var, dokunulmadi"); return existing; }

            var go = new GameObject("MuzzleFlash");
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.duration = 0.12f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.04f, 0.10f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(40f, 160f);
            main.startSize = new ParticleSystem.MinMaxCurve(4f, 14f);
            main.gravityModifier = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 40;

            // HDR: 1'in cok ustunde bir sari-beyaz. Bloom esigi 0,75 oldugu icin
            // bu deger gercekten parliyor.
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(6f, 4.2f, 1.4f), new Color(3.5f, 2.2f, 0.7f));

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 18f;
            shape.radius = 0.5f;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(
                1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            ApplyRenderer(ps, mat);

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, MuzzlePath);
            Object.DestroyImmediate(go);

            sb.AppendLine("  MuzzleFlash  : 14 parcacik, HDR renk (6.0, 4.2, 1.4), omur 0,04-0,10 sn");
            return prefab;
        }

        // ------------------------------------------------------------------ duvar

        static GameObject BuildImpact(Material mat, StringBuilder sb)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(ImpactPath);
            if (existing != null) { sb.AppendLine("  ImpactDust   : zaten var, dokunulmadi"); return existing; }

            var go = new GameObject("ImpactDust");
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.duration = 0.5f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(60f, 200f);
            main.startSize = new ParticleSystem.MinMaxCurve(2f, 6f);
            main.gravityModifier = 0.9f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 40;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(2.2f, 1.6f, 0.7f), new Color(0.55f, 0.5f, 0.45f));

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 16) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 35f;
            shape.radius = 1f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Fade(Color.white);

            ApplyRenderer(ps, mat);

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, ImpactPath);
            Object.DestroyImmediate(go);

            sb.AppendLine("  ImpactDust   : 16 parcacik, kivilcim + toz, yercekimi 0,9");
            return prefab;
        }

        // ------------------------------------------------------------------ ortak

        static ParticleSystem.MinMaxGradient Fade(Color c)
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.55f),
                        new GradientAlphaKey(0f, 1f) });
            return new ParticleSystem.MinMaxGradient(g);
        }

        static void ApplyRenderer(ParticleSystem ps, Material mat)
        {
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.material = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.alignment = ParticleSystemRenderSpace.View;
        }

        /// <summary>Prefab'lari oyuncu prefab'indaki <see cref="Weapons.DualRevolver"/>'a baglar.</summary>
        static int Wire(GameObject blood, GameObject muzzle, GameObject impact, StringBuilder sb)
        {
            const string NetPlayer = "Assets/BhopGame/Prefabs/Player/NetworkPlayer.prefab";

            var root = PrefabUtility.LoadPrefabContents(NetPlayer);
            if (root == null) { sb.AppendLine("  UYARI: " + NetPlayer + " yok"); return 0; }

            var gun = root.GetComponent<Weapons.DualRevolver>();
            if (gun == null)
            {
                PrefabUtility.UnloadPrefabContents(root);
                sb.AppendLine("  UYARI: DualRevolver yok");
                return 0;
            }

            int n = 0;
            if (gun.BloodParticle == null && blood != null) { gun.BloodParticle = blood; n++; }
            if (gun.MuzzleParticle == null && muzzle != null) { gun.MuzzleParticle = muzzle; n++; }
            if (gun.ImpactParticle == null && impact != null) { gun.ImpactParticle = impact; n++; }

            EditorUtility.SetDirty(gun);
            PrefabUtility.SaveAsPrefabAsset(root, NetPlayer);
            PrefabUtility.UnloadPrefabContents(root);

            // DOGRULAMA: diskten geri oku.
            var check = AssetDatabase.LoadAssetAtPath<GameObject>(NetPlayer)
                                     .GetComponent<Weapons.DualRevolver>();
            sb.AppendFormat("  diskten dogrulama: kan={0} namlu={1} carpma={2}\n",
                            check.BloodParticle != null, check.MuzzleParticle != null,
                            check.ImpactParticle != null);
            return n;
        }
    }
}
