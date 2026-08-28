using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// **Haritalarin parlakligini olcer ve esitler.**
    ///
    /// GoldSrc haritalarinda isik, sahnedeki Light nesnelerinden degil, BSP'ye
    /// gomulu **lightmap**'ten gelir. Importer'in shader'i su carpimi yapiyor:
    ///
    ///     renk = albedo * lightmap * _LightmapScale        (varsayilan 2.0)
    ///
    /// Yani bir haritanin ne kadar karanlik oldugunu belirleyen tek sey, harita
    /// yapimcisinin ne kadar isik koydugudur. Bazi haritalar (ozellikle 1'den az
    /// isikli olanlar) oynanamayacak kadar karanlik geliyor. Sabit bir carpan
    /// vermek yanlis olur: zaten aydinlik olan harita yanar.
    ///
    /// Bu yuzden once OLCULUYOR: her haritanin spawn noktasina bir kamera konup
    /// 8 yone bakiliyor, cikan goruntunun ortalama parlakligi (luma) aliniyor.
    /// Sonra <see cref="Normalize"/> her haritanin <c>_LightmapScale</c>'ini
    /// hedefe gore olcekliyor — karanlik harita aciliyor, aydinlik olana
    /// neredeyse dokunulmuyor.
    ///
    /// Materyaller harita basina ayri klasorde (<c>CS16Importer/Materials/&lt;map&gt;</c>),
    /// bu yuzden bir haritayi olceklemek digerini etkilemez.
    /// </summary>
    public static class MapBrightnessTool
    {
        /// <summary>
        /// Oynanabilirlik esigi (ortalama luma, 0-1). **Hedef degil, TABAN.**
        ///
        /// Butun haritalari tek bir degere zorlamak yanlis olurdu: olculdu,
        /// kullanicinin sikayet etmedigi haritalar bile birbirinden cok farkli —
        /// dust2 0,155 iken bhop_minecraft 0,512 (3,3 kat). 0,34'e zorlamak
        /// dust2'yi %120 parlatir, minecraft'i sondururdu.
        ///
        /// Bu yuzden kural tek yonlu: **bunun ALTINDAKILER kaldirilir, ustundekilere
        /// hic dokunulmaz.** Deger dust2'nin biraz ustunde secildi — kullanicinin
        /// kabul ettigi en karanlik harita o.
        /// </summary>
        public const float TargetLuma = 0.18f;

        /// <summary>Carpanin cikabilecegi aralik — shader'in kendi araligi 0-8.</summary>
        public const float MinScale = 0.75f;
        public const float MaxScale = 8f;

        /// <summary>Bu orandan az bir duzeltme gerekiyorsa haritaya dokunulmaz.</summary>
        public const float DeadZone = 0.12f;

        const int SampleSize = 128;
        const int Yaws = 8;
        const float EyeHeight = 64f;

        /// <summary>
        /// Kameranin bakis egimi. **10 degil 25.**
        ///
        /// 10 derecede kadrajin buyuk kismini GOKYUZU dolduruyordu; gokyuzu
        /// <c>_LightmapScale</c>'den etkilenmediginden olculen deger, degistirdigimiz
        /// seye tepki vermiyordu. Olculdu: bhop_pasable'da carpan 2 -> 7,79 ve taban
        /// 0 -> 0,45 yapildiginda luma 0,301'den 0,295'e "dustu" — yani olcum
        /// tamamen gokyuzune kilitliydi. 25 derece asagi bakinca kadrajda zemin ve
        /// duvarlar hakim oluyor; "karanlik" derken kastedilen de zaten o.
        /// </summary>
        const float ProbePitch = 25f;

        /// <summary>
        /// Olcumden once kac kare isinilacagi. **Sart.**
        ///
        /// Sahne yeni acildiginda skybox materyali ve texture'lar henuz GPU'ya
        /// yuklenmemis olabiliyor; ilk render'lar oldugundan koyu cikiyor.
        /// Olculdu: ayni sahne icin soguk 0,051, isinmis 0,340 — 6,7 kat fark.
        /// Bu isinma olmadan yapilan olcum, olmayan bir karanligi "duzeltmeye"
        /// calisir ve haritayi yakar.
        /// </summary>
        const int WarmupRenders = 4;

        [MenuItem("Tools/Bhop/Haritalar/Parlakligi Olc", false, 120)]
        public static void MeasureMenu()
        {
            var rows = MeasureAll();
            var sb = new StringBuilder("[Parlaklik] olcum (hedef " + TargetLuma.ToString("F2") + ")\n");
            sb.AppendLine("  harita                        luma   carpan  onerilen");
            foreach (var r in rows)
                sb.AppendLine(string.Format("  {0,-28} {1,6:F3} {2,7:F2} {3,9:F2}",
                                            r.Scene, r.Luma, r.Scale, r.Suggested));
            Debug.Log(sb.ToString());
        }

        [MenuItem("Tools/Bhop/Haritalar/Parlakligi Esitle (olc ve uygula)", false, 121)]
        public static void NormalizeMenu() { Normalize(); }

        /// <summary>
        /// Butun haritalarin isik ayarlarini import varsayilanina dondurur
        /// (<c>_LightmapScale = 2</c>, <c>_LightmapFloor = 0</c>).
        ///
        /// Bir esitleme turu yanlis olcume dayandiysa geri donusu olsun diye var —
        /// yoksa "carpani 8 yaptim, geri ne yapacaktim?" durumu olusuyor.
        /// </summary>
        [MenuItem("Tools/Bhop/Haritalar/Parlakligi Sifirla (import varsayilani)", false, 122)]
        public static void ResetAll()
        {
            int scenes = 0, mats = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes/CS16" }))
            {
                string sceneName = System.IO.Path.GetFileNameWithoutExtension(
                    AssetDatabase.GUIDToAssetPath(guid));
                var list = LightmappedMaterials(sceneName);
                if (list.Count == 0) continue;

                scenes++;
                foreach (var m in list)
                {
                    m.SetFloat("_LightmapScale", 2f);
                    if (m.HasProperty("_LightmapFloor")) m.SetFloat("_LightmapFloor", 0f);
                    EditorUtility.SetDirty(m);
                    mats++;
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[Parlaklik] sifirlandi: " + scenes + " harita, " + mats + " materyal (carpan=2, taban=0)");
        }

        public struct Row
        {
            public string Scene;
            public string ScenePath;
            public float Luma;
            public float Scale;       // haritanin mevcut ortalama _LightmapScale'i
            public float Suggested;   // olmasi gereken
        }

        // ------------------------------------------------------------------ olcum

        public static List<Row> MeasureAll()
        {
            var rows = new List<Row>();
            foreach (string guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes/CS16" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);

                float luma = MeasureOpenScene();
                float scale = AverageScale(scene.name);

                // TEK YONLU: yalnizca esigin altindaki haritaya dokunulur ve
                // asla mevcut degerin ALTINA inilmez — hicbir harita bu araç
                // yuzunden kararmaz.
                float suggested = scale;
                if (luma > 0.0001f && luma < TargetLuma)
                    suggested = Mathf.Clamp(scale * (TargetLuma / luma), scale, MaxScale);

                rows.Add(new Row
                {
                    Scene = scene.name,
                    ScenePath = path,
                    Luma = luma,
                    Scale = scale,
                    Suggested = suggested,
                });
            }
            return rows;
        }

        /// <summary>
        /// Acik sahnenin ortalama ekran parlakligi. Spawn noktasindan goz
        /// hizasinda 8 yone bakilir; kameranin gordugu her seyin (zemin, duvar,
        /// gokyuzu) ortalamasi alinir.
        /// </summary>
        public static float MeasureOpenScene()
        {
            Vector3 eye = FindEye();

            var camGo = new GameObject("~BrightnessProbe");
            camGo.hideFlags = HideFlags.HideAndDontSave;
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 74f;             // oyunun dikey FOV'u
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 20000f;
            cam.transform.position = eye;

            var rt = new RenderTexture(SampleSize, SampleSize, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;

            var readback = new Texture2D(SampleSize, SampleSize, TextureFormat.RGBA32, false);
            double total = 0;
            int samples = 0;

            var prevActive = RenderTexture.active;

            // Isinma: sonuclari SAYMADAN birkac kare cizdir (bkz. WarmupRenders).
            for (int w = 0; w < WarmupRenders; w++)
            {
                cam.transform.rotation = Quaternion.Euler(ProbePitch, w * 90f, 0f);
                cam.Render();
            }

            for (int i = 0; i < Yaws; i++)
            {
                cam.transform.rotation = Quaternion.Euler(ProbePitch, i * (360f / Yaws), 0f);
                cam.Render();

                RenderTexture.active = rt;
                readback.ReadPixels(new Rect(0, 0, SampleSize, SampleSize), 0, 0);
                readback.Apply(false);

                var px = readback.GetPixels();
                for (int p = 0; p < px.Length; p++)
                    total += 0.2126 * px[p].r + 0.7152 * px[p].g + 0.0722 * px[p].b;
                samples += px.Length;
            }
            RenderTexture.active = prevActive;

            cam.targetTexture = null;
            Object.DestroyImmediate(readback);
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(camGo);

            return samples > 0 ? (float)(total / samples) : 0f;
        }

        /// <summary>Spawn noktasinin goz hizasi; spawn yoksa haritanin merkezi.</summary>
        static Vector3 FindEye()
        {
            var spawns = Object.FindObjectsByType<CS16Importer.BSPSpawnPoint>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (spawns != null && spawns.Length > 0)
                return spawns[0].transform.position + Vector3.up * EyeHeight;

            Bounds? b = null;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(
                         FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (b == null) b = r.bounds;
                else { var x = b.Value; x.Encapsulate(r.bounds); b = x; }
            }
            return b.HasValue ? b.Value.center : Vector3.up * EyeHeight;
        }

        // ------------------------------------------------------------------ materyaller

        static string MaterialFolder(string sceneName)
        {
            return "Assets/CS16Importer/Materials/" + sceneName;
        }

        static List<Material> LightmappedMaterials(string sceneName)
        {
            var list = new List<Material>();
            string folder = MaterialFolder(sceneName);
            if (!AssetDatabase.IsValidFolder(folder)) return list;

            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { folder }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m != null && m.HasProperty("_LightmapScale")) list.Add(m);
            }
            return list;
        }

        static float AverageScale(string sceneName)
        {
            var mats = LightmappedMaterials(sceneName);
            if (mats.Count == 0) return 0f;

            float sum = 0f;
            foreach (var m in mats) sum += m.GetFloat("_LightmapScale");
            return sum / mats.Count;
        }

        // ------------------------------------------------------------------ uygulama

        /// <summary>
        /// Taban isigin (<c>_LightmapFloor</c>) cikabilecegi en yuksek deger.
        /// Ustune cikilirsa harita "fullbright" gorunur, golgeler tamamen kaybolur.
        /// </summary>
        public const float MaxFloor = 0.45f;

        /// <summary>
        /// Iki kollu duzeltme.
        ///
        /// 1. <b>_LightmapScale</b> — lightmap'i carpar. Isigin OLDUGU yerleri
        ///    parlatir, siyah yerlere hicbir sey yapmaz (0 × 8 = 0).
        /// 2. <b>_LightmapFloor</b> — her piksele sabit bir taban ekler.
        ///    Zifiri karanlik kosede geometriyi okunur kilan sey budur.
        ///
        /// Once carpan denenir; hedefe yetismiyorsa taban devreye girer.
        /// Yalnizca carpani buyutmek yanlis olurdu: neon_light'in lumasi 0,021,
        /// hedefe ulasmak icin 16 kat gerekir ve isikli birkac yuzey yanarken
        /// karanlik yuzeyler yine karanlik kalir (bantlanma).
        ///
        /// Her adimdan sonra YENIDEN OLCULUR — degeri yazip gecmek kanit degil.
        /// </summary>
        public static void Normalize()
        {
            var rows = MeasureAll();
            var sb = new StringBuilder("[Parlaklik] esitleme (hedef " + TargetLuma.ToString("F2") + ")\n");
            sb.AppendLine("  harita                        once   carpan   taban   sonra");

            foreach (var r in rows)
            {
                if (r.Scale <= 0f)
                {
                    sb.AppendLine(string.Format("  {0,-28} {1,6:F3}   (lightmapped materyal yok — atlandi)",
                                                r.Scene, r.Luma));
                    continue;
                }

                if (r.Luma >= TargetLuma)
                {
                    sb.AppendLine(string.Format("  {0,-28} {1,6:F3}      —       —  {2,6:F3}   (esigin ustunde, dokunulmadi)",
                                                r.Scene, r.Luma, r.Luma));
                    continue;
                }

                var mats = LightmappedMaterials(r.Scene);
                float ratio = r.Suggested / r.Scale;

                if (Mathf.Abs(ratio - 1f) >= DeadZone)
                    foreach (var m in mats)
                    {
                        m.SetFloat("_LightmapScale",
                                   Mathf.Clamp(m.GetFloat("_LightmapScale") * ratio, MinScale, MaxScale));
                        EditorUtility.SetDirty(m);
                    }

                AssetDatabase.SaveAssets();
                EditorSceneManager.OpenScene(r.ScenePath, OpenSceneMode.Single);
                float after = MeasureOpenScene();

                // Carpan yetmediyse taban isik. Adim adim, her adimda olcerek:
                // tabanin lumaya katkisi albedo'ya bagli, formulle kestirilemez.
                float floor = CurrentFloor(mats);
                int guard = 0;
                while (after < TargetLuma * 0.95f && floor < MaxFloor && guard < 6)
                {
                    float step = Mathf.Clamp((TargetLuma - after) * 0.6f, 0.02f, 0.15f);
                    floor = Mathf.Min(MaxFloor, floor + step);

                    foreach (var m in mats)
                    {
                        m.SetFloat("_LightmapFloor", floor);
                        EditorUtility.SetDirty(m);
                    }
                    AssetDatabase.SaveAssets();

                    EditorSceneManager.OpenScene(r.ScenePath, OpenSceneMode.Single);
                    after = MeasureOpenScene();
                    guard++;
                }

                sb.AppendLine(string.Format("  {0,-28} {1,6:F3} {2,8:F2} {3,7:F2} {4,7:F3}{5}",
                                            r.Scene, r.Luma, AverageScale(r.Scene), floor, after,
                                            after < TargetLuma * 0.75f ? "   (esigin altinda kaldi)" : ""));
            }

            Debug.Log(sb.ToString());
        }

        static float CurrentFloor(List<Material> mats)
        {
            if (mats.Count == 0) return 0f;
            float sum = 0f;
            foreach (var m in mats) sum += m.HasProperty("_LightmapFloor") ? m.GetFloat("_LightmapFloor") : 0f;
            return sum / mats.Count;
        }
    }
}
