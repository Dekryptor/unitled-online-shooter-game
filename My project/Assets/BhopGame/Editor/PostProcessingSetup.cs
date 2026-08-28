using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// Post-processing'i DENETLER ve yalnizca BOZUK olani onarir.
    ///
    /// Neden gerekti: "bloom / motion blur yok" sikayetinde herkes once sahnelerde
    /// <c>Volume</c> aradi ve bulamadi (5 harita sahnesinde de 0 tane var). Oysa
    /// <c>Volume</c> SAHNEDE degil, oyuncunun kamerasinda duruyor —
    /// <see cref="CombatSetup"/> onu <c>Player.prefab → Camera</c> uzerine koyuyor.
    /// Yani play mode'da 1 tane gorunmesinin sebebi budur ve dogru davranistir:
    /// oyuncu hangi haritaya giderse efektler onunla birlikte gider, her sahneye
    /// ayri Volume koymaya gerek kalmaz.
    ///
    /// Bu arac o zincirin her halkasini sayiyla dokuyor:
    ///   profil → efektler → prefab'taki Volume → kameranin URP ayarlari → URP asset'i.
    ///
    /// **Kullanicinin ayarladigi degerleri EZMEZ.** Yalnizca "kapali/eksik/null"
    /// olanlari acar. Efekt siddetlerini degistirmek isteyen ikinci menu ogesini
    /// (asagida) bilerek ayri cagirmali.
    ///
    /// Menu: Tools → Bhop → Post Processing'i Kur ve Dogrula
    /// </summary>
    public static class PostProcessingSetup
    {
        const string PostProfile      = "Assets/BhopGame/Settings/Post/GameplayPost.asset";
        const string BasePlayerPrefab = "Assets/BhopGame/Prefabs/Player/Player.prefab";
        const string PlayerPrefab     = "Assets/BhopGame/Prefabs/Player/NetworkPlayer.prefab";

        [MenuItem("Tools/Bhop/Post Processing'i Kur ve Dogrula", priority = 52)]
        public static void RunMenu()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== Post Processing denetimi ===");

            var profile = AuditProfile(sb);
            AuditPipeline(sb);
            AuditPrefab(BasePlayerPrefab, profile, true, sb);
            AuditPrefab(PlayerPrefab, profile, false, sb);

            AssetDatabase.SaveAssets();
            Debug.Log(sb.ToString());
        }

        // ------------------------------------------------------------------ profil

        static VolumeProfile AuditProfile(StringBuilder sb)
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PostProfile);
            if (profile == null)
            {
                sb.AppendLine("HATA: profil YOK -> " + PostProfile +
                              "  (once Tools → Bhop → Dovus Sistemini Kur)");
                return null;
            }

            sb.AppendLine("profil: " + PostProfile + "  efekt sayisi=" + profile.components.Count);

            for (int i = 0; i < profile.components.Count; i++)
            {
                var c = profile.components[i];
                if (c == null) continue;
                sb.AppendLine("  - " + c.GetType().Name + "  active=" + c.active + Describe(c));
            }

            // Bloom'un esigi sahnenin parlakligindan yuksekse efekt hic tetiklenmez —
            // "acik ama gorunmuyor" durumunun en sik sebebi budur, o yuzden ayrica uyar.
            var bloom = profile.TryGet<Bloom>(out var b) ? b : null;
            if (bloom != null && bloom.threshold.value >= 1f)
                sb.AppendLine("  UYARI: Bloom.threshold=" + bloom.threshold.value +
                              " — lightmap'li GoldSrc haritalarinda parlaklik 1'i asmadigi " +
                              "icin bloom PRATIKTE hic tetiklenmez. Esigi dusur " +
                              "(Tools → Bhop → Post Processing Degerlerini Gorunur Yap).");

            return profile;
        }

        /// <summary>Bilinen efektlerin ana sayilarini tek satirda dokuyor.</summary>
        static string Describe(VolumeComponent c)
        {
            var bloom = c as Bloom;
            if (bloom != null)
                return "  intensity=" + bloom.intensity.value + " threshold=" + bloom.threshold.value +
                       " scatter=" + bloom.scatter.value;

            var mb = c as MotionBlur;
            if (mb != null)
                return "  intensity=" + mb.intensity.value + " clamp=" + mb.clamp.value +
                       " mode=" + mb.mode.value;

            var vg = c as Vignette;
            if (vg != null)
                return "  intensity=" + vg.intensity.value + " smoothness=" + vg.smoothness.value;

            var tm = c as Tonemapping;
            if (tm != null) return "  mode=" + tm.mode.value;

            var ca = c as ColorAdjustments;
            if (ca != null)
                return "  exposure=" + ca.postExposure.value + " contrast=" + ca.contrast.value +
                       " saturation=" + ca.saturation.value;

            return "";
        }

        // ------------------------------------------------------------------ URP

        /// <summary>
        /// URP tarafi. Iki sessiz katil var: renderer'daki <c>postProcessData</c> bos
        /// olursa post-processing HIC calismaz (hata da vermez), ve HDR kapaliysa
        /// bloom'un esigi asilamaz.
        /// </summary>
        static void AuditPipeline(StringBuilder sb)
        {
            var rp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (rp == null)
            {
                sb.AppendLine("HATA: aktif URP asset'i bulunamadi.");
                return;
            }

            sb.AppendLine("URP asset: " + rp.name +
                          "  HDR=" + rp.supportsHDR +
                          "  colorGrading=" + rp.colorGradingMode +
                          "  lutSize=" + rp.colorGradingLutSize +
                          "  msaa=" + rp.msaaSampleCount +
                          "  renderScale=" + rp.renderScale);

            if (!rp.supportsHDR)
                sb.AppendLine("  UYARI: HDR kapali — bloom neredeyse hic gorunmez.");

            if (rp.colorGradingMode == ColorGradingMode.LowDynamicRange)
                sb.AppendLine("  NOT: colorGrading=LDR. ACES/Neutral tonemapping calisir ama " +
                              "1'in ustundeki parlakliklar kirpilir; bloom'dan beklenen 'tasma' " +
                              "hissi zayiflar. HighDynamicRange daha dogru olur.");

            // Renderer'lar SerializedObject'ten okunuyor: postProcessData public API'de yok.
            var so = new SerializedObject(rp);
            var list = so.FindProperty("m_RendererDataList");
            if (list == null) { sb.AppendLine("  (renderer listesi okunamadi)"); return; }

            for (int i = 0; i < list.arraySize; i++)
            {
                var data = list.GetArrayElementAtIndex(i).objectReferenceValue;
                if (data == null) { sb.AppendLine("  renderer[" + i + "]: BOS"); continue; }

                var dso = new SerializedObject(data);
                var ppd = dso.FindProperty("postProcessData");
                bool ok = ppd != null && ppd.objectReferenceValue != null;

                sb.AppendLine("  renderer[" + i + "] " + data.name +
                              ": postProcessData=" + (ok ? "var" : "YOK -> post-processing CALISMAZ"));
            }
        }

        // ------------------------------------------------------------------ prefab

        /// <summary>
        /// Oyuncu prefab'indaki kamera. Onarilan tek seyler: eksik <c>Volume</c>,
        /// null profil, kapali <c>renderPostProcessing</c> ve Volume'un katman
        /// maskesine girmemesi. Siddetler/AA kalitesi gibi zevk ayarlarina dokunulmaz.
        /// </summary>
        static void AuditPrefab(string path, VolumeProfile profile, bool mayCreateVolume,
                                StringBuilder sb)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            if (root == null) { sb.AppendLine("HATA: acilamadi -> " + path); return; }

            bool dirty = false;
            try
            {
                var cam = root.GetComponentInChildren<Camera>(true);
                if (cam == null)
                {
                    sb.AppendLine(System.IO.Path.GetFileName(path) + ": kamera YOK");
                    return;
                }

                var go = cam.gameObject;

                var volume = go.GetComponent<Volume>();
                if (volume == null && mayCreateVolume)
                {
                    volume = go.AddComponent<Volume>();
                    volume.isGlobal = true;
                    volume.priority = 10f;
                    dirty = true;
                    sb.AppendLine("  DUZELTILDI: Volume eklendi");
                }

                if (volume != null && volume.sharedProfile == null && profile != null)
                {
                    // Variant'ta bu alan bir kez null'a "override" edilirse temeli EZER;
                    // daha once tam olarak bu yuzden profil kaybolmustu.
                    volume.sharedProfile = profile;
                    dirty = true;
                    sb.AppendLine("  DUZELTILDI: profil baglandi");
                }

                var data = go.GetComponent<UniversalAdditionalCameraData>();
                if (data == null)
                {
                    data = go.AddComponent<UniversalAdditionalCameraData>();
                    dirty = true;
                    sb.AppendLine("  DUZELTILDI: UniversalAdditionalCameraData eklendi");
                }

                if (!data.renderPostProcessing)
                {
                    data.renderPostProcessing = true;
                    dirty = true;
                    sb.AppendLine("  DUZELTILDI: renderPostProcessing acildi");
                }

                // Volume kameranin katman maskesinde DEGILSE hicbir efekt uygulanmaz.
                // Sessiz olan tuzak bu: her sey dogru gorunur, ekranda hicbir sey olmaz.
                int layer = go.layer;
                bool inMask = (data.volumeLayerMask.value & (1 << layer)) != 0;
                if (!inMask)
                {
                    data.volumeLayerMask = data.volumeLayerMask | (1 << layer);
                    dirty = true;
                    sb.AppendLine("  DUZELTILDI: volumeLayerMask'e katman " + layer + " eklendi");
                }

                sb.AppendLine(System.IO.Path.GetFileName(path) +
                              ": kamera='" + go.name + "' katman=" + layer +
                              " Volume=" + (volume != null ? "var" : "YOK") +
                              " isGlobal=" + (volume != null && volume.isGlobal) +
                              " oncelik=" + (volume != null ? volume.priority : 0f) +
                              " profil=" + (volume != null && volume.sharedProfile != null
                                            ? volume.sharedProfile.name : "YOK") +
                              " post=" + data.renderPostProcessing +
                              " maske=0x" + data.volumeLayerMask.value.ToString("X") +
                              " AA=" + data.antialiasing);

                if (dirty) PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // ------------------------------------------------------------------ gorunurluk

        /// <summary>
        /// Efektleri GORULEBILIR degerlere ceker. Ayri bir menu ogesi olmasi kasitli:
        /// bu, kullanicinin Inspector'dan ayarladigi siddetleri EZER, dolayisiyla
        /// yalnizca acikca istendiginde calismali.
        /// </summary>
        [MenuItem("Tools/Bhop/Post Processing Degerlerini Gorunur Yap", priority = 53)]
        public static void MakeVisibleMenu()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PostProfile);
            if (profile == null) { Debug.LogError("profil yok: " + PostProfile); return; }

            var sb = new StringBuilder();
            sb.AppendLine("=== Post Processing degerleri EZILDI ===");

            Bloom bloom;
            if (profile.TryGet(out bloom))
            {
                // Esik 1.0 iken lightmap'li haritalarda hicbir piksel tetiklemiyordu.
                Set(bloom.threshold, 0.75f, "Bloom.threshold", sb);
                Set(bloom.intensity, 0.8f, "Bloom.intensity", sb);
                Set(bloom.scatter, 0.7f, "Bloom.scatter", sb);
                bloom.active = true;
            }

            MotionBlur mb;
            if (profile.TryGet(out mb))
            {
                // 0.22 donuslerde fark edilmiyordu; bhop'ta okunabilirlik hala oncelikli,
                // o yuzden clamp dusuk tutuluyor.
                Set(mb.intensity, 0.45f, "MotionBlur.intensity", sb);
                Set(mb.clamp, 0.08f, "MotionBlur.clamp", sb);
                mb.active = true;
            }

            Vignette vg;
            if (profile.TryGet(out vg))
            {
                Set(vg.intensity, 0.22f, "Vignette.intensity", sb);
                vg.active = true;
            }

            Tonemapping tm;
            if (profile.TryGet(out tm))
            {
                // CLAUDE.md ACES diyor ama asset'te Neutral yaziyordu.
                tm.mode.overrideState = true;
                sb.AppendLine("Tonemapping.mode: " + tm.mode.value + " -> ACES");
                tm.mode.value = TonemappingMode.ACES;
                tm.active = true;
            }

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            Debug.Log(sb.ToString());
        }

        static void Set(ClampedFloatParameter p, float value, string label, StringBuilder sb)
        {
            sb.AppendLine(label + ": " + p.value + " -> " + value);
            p.overrideState = true;
            p.value = value;
        }

        static void Set(MinFloatParameter p, float value, string label, StringBuilder sb)
        {
            sb.AppendLine(label + ": " + p.value + " -> " + value);
            p.overrideState = true;
            p.value = value;
        }
    }
}
