using System.Text;
using UnityEngine;
using UnityEditor;
using BhopGame.Weapons;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// **Isabet izleri (decal).** Iki tur var ve bilerek AYRI:
    ///
    ///  - BulletHole  — duvara acilan delik. Kullanicinin istegi uzerine **tam siyah**
    ///    ve dolgun; onceki gri-mavi hali acik zeminde neredeyse gorunmuyordu.
    ///  - BloodSplat  — bir OYUNCUYA isabette birakilan kan izi. Duvar deligi yerine
    ///    bu cikar; aksi halde vurulan kisinin uzerinde kursun deligi beliriyordu.
    ///
    /// Dokular koddan uretiliyor (dis dosya bagimliligi yok). Uretilmis varliklardir,
    /// elle ayarlanan degerler degil — bu yuzden ustune yazmak proje kuralini ihlal
    /// etmez; yine de kullanicinin bilerek tetikledigi bir menu ogesi olarak duruyor.
    /// </summary>
    public static class DecalSetup
    {
        const string Folder = "Assets/BhopGame/Settings/Weapons";

        const string HolePrefab  = Folder + "/BulletHole.prefab";
        const string HoleTex     = Folder + "/BulletHoleTexture.asset";
        const string HoleMat     = Folder + "/BulletHole.mat";

        const string BloodPrefab = Folder + "/BloodSplat.prefab";
        const string BloodTex    = Folder + "/BloodSplatTexture.asset";
        const string BloodMat    = Folder + "/BloodSplat.mat";

        [MenuItem("Tools/Bhop/Isabet Izlerini Kur (kursun deligi + kan)", priority = 41)]
        public static void RunMenu()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== ISABET IZLERI ===");

            GameObject hole  = BuildHole(sb);
            GameObject blood = BuildBlood(sb);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            int wired = Wire(hole, blood, sb);
            sb.AppendFormat("\nprefaba baglanan silah sayisi: {0}\n", wired);
            Debug.Log(sb.ToString());
        }

        // ------------------------------------------------------------------ kursun deligi

        static GameObject BuildHole(StringBuilder sb)
        {
            // Merkez TAM siyah ve tam opak; sonme kenara yakin basliyor ki delik
            // dolgun gorunsun. Olculebilir olsun diye ortalama alfa raporlaniyor.
            var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            float sum = 0f;
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) / 31.5f;
                float a = Falloff(d, 0.78f);
                sum += a;
                tex.SetPixel(x, y, new Color(0f, 0f, 0f, a));
            }
            tex.Apply();
            WriteTexture(tex, HoleTex);

            var mat = WriteMaterial(HoleMat, "BulletHole", tex);
            var prefab = WriteQuad(HolePrefab, "BulletHole", mat, 6f);

            sb.AppendFormat("kursun deligi : renk=(0,0,0) tam siyah, ortalama alfa={0:F3}, cap=6 unit\n",
                            sum / (64f * 64f));
            return prefab;
        }

        // ------------------------------------------------------------------ kan

        static GameObject BuildBlood(StringBuilder sb)
        {
            // Duzensiz bir leke: merkez daire + cevresine sacilmis damlalar.
            // Sabit tohumlu rastgele — araci iki kez calistirinca ayni doku ciksin.
            var rnd = new System.Random(1337);
            const int N = 128;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);

            var alpha = new float[N, N];
            AddBlob(alpha, N, N * 0.5f, N * 0.5f, N * 0.22f);
            const int Drops = 14;
            for (int i = 0; i < Drops; i++)
            {
                double ang = rnd.NextDouble() * System.Math.PI * 2.0;
                double dist = (0.22 + rnd.NextDouble() * 0.24) * N;
                float cx = (float)(N * 0.5 + System.Math.Cos(ang) * dist);
                float cy = (float)(N * 0.5 + System.Math.Sin(ang) * dist);
                AddBlob(alpha, N, cx, cy, (float)(N * (0.03 + rnd.NextDouble() * 0.06)));
            }

            float sum = 0f;
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float a = Mathf.Clamp01(alpha[x, y]);
                sum += a;
                // Koyu kan kirmizisi; yogun yerlerde biraz daha koyu.
                float dark = Mathf.Lerp(0.75f, 1f, a);
                tex.SetPixel(x, y, new Color(0.42f * dark, 0.02f, 0.02f, a));
            }
            tex.Apply();
            WriteTexture(tex, BloodTex);

            var mat = WriteMaterial(BloodMat, "BloodSplat", tex);
            var prefab = WriteQuad(BloodPrefab, "BloodSplat", mat, 11f);

            sb.AppendFormat("kan izi       : renk=(0.42,0.02,0.02), {0} damla + merkez leke, " +
                            "ortalama alfa={1:F3}, cap=11 unit\n", Drops, sum / (N * (float)N));
            return prefab;
        }

        /// <summary>Yumusak kenarli bir daire ekler (alfalar toplanir, 1de doyar).</summary>
        static void AddBlob(float[,] a, int n, float cx, float cy, float r)
        {
            if (r <= 0.5f) return;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - r - 2));
            int x1 = Mathf.Min(n - 1, Mathf.CeilToInt(cx + r + 2));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(cy - r - 2));
            int y1 = Mathf.Min(n - 1, Mathf.CeilToInt(cy + r + 2));

            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy)) / r;
                if (d >= 1f) continue;
                a[x, y] += Falloff(d, 0.55f);
            }
        }

        /// <summary>
        /// Yumusak kenar: <paramref name="inner"/>'a kadar TAM opak, oradan
        /// kenara dogru yumusakca siniyor.
        ///
        /// **Neden elle yaziliyor:** <c>Mathf.SmoothStep(from, to, t)</c> GLSL'deki
        /// <c>smoothstep</c> DEGILDIR — o, from ile to ARASINDA interpolasyon yapar
        /// ve sonucu [from, to] araliginda doner. Yani
        /// <c>1f - Mathf.SmoothStep(0.72f, 1f, d)</c> ifadesi en fazla 0,28
        /// dondurebiliyordu ve kursun deligi hicbir zaman siyah olmuyordu.
        ///
        /// Olculdu: eski formul ortalama alfa 0,064; ic yaricapi 0,90'a cikarmak
        /// bunu 0,023'e DUSURDU (ters yone gitti) — hatanin kaniti bu oldu.
        /// </summary>
        static float Falloff(float d, float inner)
        {
            if (d <= inner) return 1f;
            if (d >= 1f) return 0f;
            float t = (d - inner) / (1f - inner);     // 0..1
            return 1f - (t * t * (3f - 2f * t));      // gercek smoothstep
        }

        // ------------------------------------------------------------------ ortak yazim

        static void WriteTexture(Texture2D tex, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(tex, path);
        }

        static Material WriteMaterial(string path, string name, Texture2D tex)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Transparent");

            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                mat.name = name;
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);

            // Saydam mod (URP Unlit).
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.EnableKeyword("_ALPHABLEND_ON");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

            EditorUtility.SetDirty(mat);
            return mat;
        }

        static GameObject WriteQuad(string path, string name, Material mat, float size)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            quad.transform.localScale = Vector3.one * size;
            Object.DestroyImmediate(quad.GetComponent<Collider>());

            var mr = quad.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            var prefab = PrefabUtility.SaveAsPrefabAsset(quad, path);
            Object.DestroyImmediate(quad);
            return prefab;
        }

        // ------------------------------------------------------------------ baglama

        /// <summary>
        /// Silah prefablarina decallari baglar. Kullanicinin ayarladigi baska bir
        /// alana DOKUNMAZ — sadece bu iki referansi yazar.
        /// </summary>
        static int Wire(GameObject hole, GameObject blood, StringBuilder sb)
        {
            string[] paths = {
                "Assets/BhopGame/Prefabs/Player/Player.prefab",
                "Assets/BhopGame/Prefabs/Player/NetworkPlayer.prefab",
            };

            int count = 0;
            foreach (var path in paths)
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                if (root == null) continue;

                var weapon = root.GetComponent<DualRevolver>();
                if (weapon != null)
                {
                    weapon.ImpactDecal = hole;
                    weapon.BloodDecal = blood;
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    count++;
                    sb.AppendFormat("  baglandi: {0}\n", path);
                }
                else sb.AppendFormat("  DualRevolver yok (temel prefabda beklenen): {0}\n", path);

                PrefabUtility.UnloadPrefabContents(root);
            }
            return count;
        }
    }
}
