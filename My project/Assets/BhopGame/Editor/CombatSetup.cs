using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using BhopGame.Player;
using BhopGame.UI;
using BhopGame.Weapons;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// Dovus sistemini prefab'lara ve sahneye KURAR.
    ///
    /// Kod yazmadan da degistirebilesin diye her sey Inspector'a serilir:
    /// silah ayarlari bir asset'te, silah modeli prefab'in altinda, HUD ayarlari
    /// bilesenin uzerinde. Bu arac sadece ilk baglantiyi kurar.
    ///
    /// Menu: Tools → Bhop → Dovus Sistemini Kur
    /// </summary>
    public static class CombatSetup
    {
        // Dovus bilesenleri NetworkPlayer variant'ina gider, temel Player.prefab'a degil:
        // PlayerHealth ve DualRevolver birer NetworkBehaviour ve NetworkIdentity istiyor,
        // o da yalnizca variant'ta var. (Temel prefab'a eklemek Unity'de her kayitta
        // "requires a NetworkIdentity" hatasi verdiriyor.)
        const string PlayerPrefab   = "Assets/BhopGame/Prefabs/Player/NetworkPlayer.prefab";
        const string BasePlayerPrefab = "Assets/BhopGame/Prefabs/Player/Player.prefab";
        const string HudPrefab      = "Assets/BhopGame/Prefabs/UI/Hud.prefab";
        const string RevolverModel  = "Assets/BhopGame/Prefabs/Weapons/revolver.fbx";
        const string WeaponsFolder  = "Assets/BhopGame/Settings/Weapons";
        const string WeaponAsset    = WeaponsFolder + "/Revolver.asset";
        const string PostFolder     = "Assets/BhopGame/Settings/Post";
        const string PostProfile    = PostFolder + "/GameplayPost.asset";
        const string TracerMatPath  = WeaponsFolder + "/TracerMaterial.mat";

        /// <summary>Oyuncu katmani. Movement bu katmani yok sayar, silah ise vurur.</summary>
        const int PlayerLayer = 3;

        /// <summary>
        /// true iken silah nesneleri silinip yeniden kurulur (varsayilan boyut/konumla).
        /// Normalde false: kullanicinin prefab'da yaptigi ayarlar korunur.
        /// </summary>
        static bool _resetGuns;

        [MenuItem("Tools/Bhop/Dovus Sistemini Kur", priority = 50)]
        public static void RunMenu()
        {
            _resetGuns = false;
            Debug.Log(Run());
        }

        [MenuItem("Tools/Bhop/Dovus Sistemini Kur (silah yerlesimini sifirla)", priority = 50)]
        public static void RunResetMenu()
        {
            _resetGuns = true;
            Debug.Log(Run());
            _resetGuns = false;
        }

        public static string Run()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== DOVUS SISTEMI KURULUMU ===");

            var config = EnsureWeaponConfig(sb);
            var tracerMat = EnsureTracerMaterial(sb);
            var profile = EnsurePostProfile(sb);
            var decal = EnsureImpactDecal(sb);

            CleanBasePlayer(sb);
            SetUpPlayerVisuals(profile, sb);      // temel prefab: hitbox, silah modeli, kamera
            SetUpPlayerNetwork(config, tracerMat, decal, profile, sb);  // variant: can + silah mantigi
            SetUpHud(sb);
            PointBootstrapAtNetworkPlayer(sb);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            return sb.ToString();
        }

        // =====================================================================
        //  Asset'ler
        // =====================================================================

        static WeaponConfig EnsureWeaponConfig(StringBuilder sb)
        {
            EnsureFolder(WeaponsFolder);

            var config = AssetDatabase.LoadAssetAtPath<WeaponConfig>(WeaponAsset);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<WeaponConfig>();
                config.DisplayName = "Revolver";
                config.BodyDamage = 25f;
                config.HeadDamage = 75f;
                config.MagazineSize = 12;
                AssetDatabase.CreateAsset(config, WeaponAsset);
                sb.AppendLine("olusturuldu: " + WeaponAsset);
            }
            else sb.AppendLine("mevcut: " + WeaponAsset);

            sb.AppendLine(string.Format("  hasar govde={0} kafa={1} sarjor={2} atis araligi={3:F2}s",
                                        config.BodyDamage, config.HeadDamage,
                                        config.MagazineSize, config.FireInterval));
            return config;
        }

        static Material EnsureTracerMaterial(StringBuilder sb)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(TracerMatPath);
            if (mat != null) return mat;

            // Unlit + additive: isin arkaplandan bagimsiz olarak parlar.
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) { sb.AppendLine("UYARI: iz materyali icin shader bulunamadi"); return null; }

            mat = new Material(shader);
            mat.name = "TracerMaterial";
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(1f, 0.85f, 0.2f, 1f));
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", new Color(1f, 0.85f, 0.2f, 1f));

            AssetDatabase.CreateAsset(mat, TracerMatPath);
            sb.AppendLine("olusturuldu: " + TracerMatPath);
            return mat;
        }

        /// <summary>
        /// Kursun deligi: duvara yapisan kucuk koyu bir daire.
        /// Basit bir quad — URP Decal Renderer Feature gerektirmez, her projede calisir.
        /// </summary>
        static GameObject EnsureImpactDecal(StringBuilder sb)
        {
            const string path = WeaponsFolder + "/BulletHole.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) { sb.AppendLine("mevcut: " + path); return existing; }

            // Delik dokusu: ortasi koyu, kenarlari saydam kucuk bir daire.
            var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) / 31.5f;
                // Kullanicinin istegi: "baya simsiyah olsun".
                // Merkez tam siyah ve TAM opak; sonme kenara dogru daha gec basliyor
                // (0.55 -> 0.72) ki delik daha dolgun ve koyu gorunsun.
                float a = Mathf.Clamp01(1f - Mathf.SmoothStep(0.72f, 1f, d));
                tex.SetPixel(x, y, new Color(0f, 0f, 0f, a));
            }
            tex.Apply();
            AssetDatabase.CreateAsset(tex, WeaponsFolder + "/BulletHoleTexture.asset");

            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Transparent");
            var mat = new Material(shader);
            mat.name = "BulletHole";
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            SetTransparent(mat);
            AssetDatabase.CreateAsset(mat, WeaponsFolder + "/BulletHole.mat");

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "BulletHole";
            quad.transform.localScale = Vector3.one * 6f;      // ~6 unit capinda
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.GetComponent<MeshRenderer>().sharedMaterial = mat;
            quad.GetComponent<MeshRenderer>().shadowCastingMode =
                UnityEngine.Rendering.ShadowCastingMode.Off;

            var prefab = PrefabUtility.SaveAsPrefabAsset(quad, path);
            Object.DestroyImmediate(quad);

            sb.AppendLine("olusturuldu: " + path + " (kursun deligi, 6 unit, 20 sn sonra silinir)");
            return prefab;
        }

        /// <summary>URP Unlit materyalini saydam moda alir.</summary>
        static void SetTransparent(Material mat)
        {
            mat.SetOverrideTag("RenderType", "Transparent");
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);   // 1 = Transparent
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);       // 0 = Alpha
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }

        /// <summary>Bloom + motion blur + hafif vignette. Oyunun "guzel gozukmesi" icin.</summary>
        static VolumeProfile EnsurePostProfile(StringBuilder sb)
        {
            EnsureFolder(PostFolder);

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PostProfile);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, PostProfile);
                sb.AppendLine("olusturuldu: " + PostProfile);
            }

            var bloom = GetOrAdd<Bloom>(profile);
            bloom.active = true;
            bloom.intensity.overrideState = true; bloom.intensity.value = 0.55f;
            bloom.threshold.overrideState = true; bloom.threshold.value = 1.0f;
            bloom.scatter.overrideState = true;   bloom.scatter.value = 0.62f;

            var blur = GetOrAdd<MotionBlur>(profile);
            blur.active = true;
            blur.intensity.overrideState = true; blur.intensity.value = 0.22f;   // az: bhop'ta okunabilirlik onemli
            blur.quality.overrideState = true;   blur.quality.value = MotionBlurQuality.Medium;

            var vignette = GetOrAdd<Vignette>(profile);
            vignette.active = true;
            vignette.intensity.overrideState = true; vignette.intensity.value = 0.12f;
            vignette.smoothness.overrideState = true; vignette.smoothness.value = 0.5f;

            // ACES yerine Neutral: GoldSrc haritalari lightmap'li ve LDR, ACES onlari
            // gozle gorulur sekilde kararttiyordu (dust2 tunelleri zaten karanlik).
            var tone = GetOrAdd<Tonemapping>(profile);
            tone.active = true;
            tone.mode.overrideState = true; tone.mode.value = TonemappingMode.Neutral;

            // Kucuk bir pozlama ve doygunluk artisi — harita canlansin.
            var color = GetOrAdd<ColorAdjustments>(profile);
            color.active = true;
            color.postExposure.overrideState = true; color.postExposure.value = 0.7f;
            color.saturation.overrideState = true;   color.saturation.value = 8f;
            color.contrast.overrideState = true;     color.contrast.value = 6f;

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            // ReimportAsset ETME: yeniden import bu nesneyi gecersiz kilar ve
            // prefab'a atadigimiz referans bos cikar (kamerada "profil yok" olur).
            sb.AppendLine("post-processing: profildeki efekt sayisi = " + profile.components.Count +
                          "  (bloom 0.55, motionBlur 0.22, vignette 0.12, tonemap Neutral, " +
                          "pozlama +0.7, doygunluk +8, kontrast +6)");
            return profile;
        }

        /// <summary>
        /// VolumeProfile'a bir efekt ekler VE onu asset dosyasina yazar.
        ///
        /// DIKKAT: <c>VolumeProfile.Add&lt;T&gt;()</c> bileseni yalnizca BELLEKTE olusturur.
        /// Efektler profilin ALT-ASSET'leridir; <c>AddObjectToAsset</c> cagrilmazsa
        /// Unity yeniden yuklendiginde profil BOS doner. Bloom ve motion blur
        /// "acik" gorunup hicbir etki yapmamasinin sebebi tam olarak buydu.
        /// </summary>
        static T GetOrAdd<T>(VolumeProfile profile) where T : VolumeComponent
        {
            T component;
            if (profile.TryGet(out component)) return component;

            component = profile.Add<T>(true);
            component.name = typeof(T).Name;
            component.hideFlags = HideFlags.HideInHierarchy;

            AssetDatabase.AddObjectToAsset(component, profile);
            EditorUtility.SetDirty(profile);
            return component;
        }

        // =====================================================================
        //  Oyuncu prefab'i
        // =====================================================================

        /// <summary>
        /// Temel Player.prefab'tan ag gerektiren dovus bilesenlerini temizler.
        /// (Daha once yanlislikla oraya eklenmislerdi ve Unity her kayitta
        /// "requires a NetworkIdentity" hatasi veriyordu.)
        /// </summary>
        static void CleanBasePlayer(StringBuilder sb)
        {
            var root = PrefabUtility.LoadPrefabContents(BasePlayerPrefab);
            if (root == null) return;

            try
            {
                int removed = 0;
                removed += RemoveAll<PlayerHealth>(root);
                removed += RemoveAll<DualRevolver>(root);

                if (removed > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, BasePlayerPrefab);
                    sb.AppendLine("Player.prefab (temel): " + removed +
                                  " ag bileseni kaldirildi — bunlar variant'a ait.");
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static int RemoveAll<T>(GameObject root) where T : Component
        {
            var found = root.GetComponentsInChildren<T>(true);
            for (int i = 0; i < found.Length; i++) Object.DestroyImmediate(found[i], true);
            return found.Length;
        }

        /// <summary>
        /// TEMEL prefab: gorsel ve fiziksel her sey. Variant bunlari miras alir,
        /// yani silah modelini ya da hitbox'i tek yerden degistirirsin.
        /// </summary>
        static void SetUpPlayerVisuals(VolumeProfile profile, StringBuilder sb)
        {
            var root = PrefabUtility.LoadPrefabContents(BasePlayerPrefab);
            if (root == null) { sb.AppendLine("HATA: Player.prefab acilamadi"); return; }

            try
            {
                var camera = root.GetComponentInChildren<PlayerCamera>(true);
                var cameraGo = camera != null ? camera.gameObject : null;
                var cam = cameraGo != null ? cameraGo.GetComponent<Camera>() : null;

                int hitboxes = BuildHitboxes(root, sb);
                var view = BuildWeaponView(cameraGo, sb);

                var interactor = Ensure<PlayerInteractor>(root);
                interactor.Eye = cam;

                if (cameraGo != null)
                {
                    Ensure<CameraShake>(cameraGo);

                    var volume = cameraGo.GetComponent<Volume>();
                    if (volume == null) volume = cameraGo.AddComponent<Volume>();
                    volume.isGlobal = true;
                    volume.priority = 10f;
                    volume.sharedProfile = profile;

                    var data = cameraGo.GetComponent<UniversalAdditionalCameraData>();
                    if (data == null) data = cameraGo.AddComponent<UniversalAdditionalCameraData>();
                    data.renderPostProcessing = true;
                    data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                }

                var controller = root.GetComponent<PlayerController>();
                if (controller != null) controller.Interactor = interactor;

                PrefabUtility.SaveAsPrefabAsset(root, BasePlayerPrefab);

                sb.AppendLine("Player.prefab (temel): hitbox=" + hitboxes +
                              " silah modeli=" + (view != null ? "kurulu" : "YOK") +
                              " post=" + (profile != null ? "acik" : "yok"));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// VARIANT: ag gerektiren mantik. Can ve silah birer NetworkBehaviour,
        /// bu yuzden yalnizca NetworkIdentity tasiyan variant'a konabilir.
        /// </summary>
        static void SetUpPlayerNetwork(WeaponConfig config, Material tracerMat,
                                       GameObject decal, VolumeProfile profile, StringBuilder sb)
        {
            var root = PrefabUtility.LoadPrefabContents(PlayerPrefab);
            if (root == null) { sb.AppendLine("HATA: NetworkPlayer.prefab acilamadi"); return; }

            try
            {
                var camera = root.GetComponentInChildren<PlayerCamera>(true);
                var cam = camera != null ? camera.GetComponent<Camera>() : null;

                // Post-processing profilini VARIANT'a da acikca yaz.
                // Bir prefab variant'i, temel prefab'taki bir alani "override" edebilir;
                // profil asset'i bir kez silindiginde variant NULL degerini override
                // olarak kaydetti ve o null her zaman temeli EZDI — kamerada
                // "Volume profili YOK" cikmasinin sebebi buydu.
                var volume = camera != null ? camera.GetComponent<Volume>() : null;
                if (volume != null && profile != null) volume.sharedProfile = profile;

                var health = Ensure<PlayerHealth>(root);
                health.MaxHealth = 100f;
                health.SpawnProtectionSeconds = 5f;

                var weapon = Ensure<DualRevolver>(root);
                weapon.Config = config;
                weapon.View = root.GetComponentInChildren<WeaponView>(true);
                weapon.AimCamera = cam;
                weapon.Movement = root.GetComponent<Movement.SourcePlayerMovement>();
                weapon.Health = health;
                weapon.TracerMaterial = tracerMat;
                weapon.ImpactDecal = decal;
                weapon.HitMask = ~0;

                var controller = root.GetComponent<PlayerController>();
                if (controller != null)
                {
                    controller.Weapon = weapon;
                    controller.Interactor = root.GetComponent<PlayerInteractor>();
                }

                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefab);

                sb.AppendLine("NetworkPlayer.prefab: can=100 koruma=5sn sarjor=" + config.MagazineSize +
                              " silah gorunumu=" + (weapon.View != null ? "bagli" : "YOK") +
                              " post profili=" + (volume != null && volume.sharedProfile != null
                                                  ? volume.sharedProfile.name + " (" + volume.sharedProfile.components.Count + " efekt)"
                                                  : "YOK"));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// Kafa ve govde collider'lari. Hull 32x72x32, orijin ayaklarda:
        /// kafa en ust ~18 unit, govde geri kalani.
        /// Ikisi de Player katmaninda — movement bu katmani zaten yok sayiyor,
        /// yani carpismaya karismazlar, sadece kursun icin varlar.
        /// </summary>
        static int BuildHitboxes(GameObject root, StringBuilder sb)
        {
            var holder = FindOrCreate(root.transform, "Hitboxes");
            holder.gameObject.layer = PlayerLayer;

            int count = 0;
            count += MakeHitbox(holder, "Head", PlayerHitbox.Zone.Head,
                                new Vector3(0f, 63f, 0f), new Vector3(22f, 18f, 22f)) ? 1 : 0;
            count += MakeHitbox(holder, "Body", PlayerHitbox.Zone.Body,
                                new Vector3(0f, 27f, 0f), new Vector3(32f, 54f, 32f)) ? 1 : 0;

            sb.AppendLine("  hitbox: kafa (y=63, 22x18x22), govde (y=27, 32x54x32)");
            return count;
        }

        static bool MakeHitbox(Transform parent, string name, PlayerHitbox.Zone zone,
                               Vector3 center, Vector3 size)
        {
            var t = FindOrCreate(parent, name);
            t.gameObject.layer = PlayerLayer;
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;

            var box = t.GetComponent<BoxCollider>();
            if (box == null) box = t.gameObject.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
            box.isTrigger = false;

            var hb = t.GetComponent<PlayerHitbox>();
            if (hb == null) hb = t.gameObject.AddComponent<PlayerHitbox>();
            hb.Region = zone;
            // Health referansi kasitli olarak bos: bu bilesen temel prefab'ta duruyor,
            // can ise variant'ta. PlayerHitbox.Awake() onu ust nesnelerde kendisi buluyor.

            return true;
        }

        /// <summary>
        /// Iki revolver'i kameranin altina yerlestirir. El modeli yok — silahlar
        /// havada durur, kullanicinin istedigi "agir, ucan silah" gorunumu.
        /// </summary>
        static WeaponView BuildWeaponView(GameObject cameraGo, StringBuilder sb)
        {
            if (cameraGo == null) { sb.AppendLine("UYARI: kamera yok, silah yerlestirilemedi"); return null; }

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(RevolverModel);
            if (model == null)
            {
                sb.AppendLine("UYARI: revolver modeli yok (" + RevolverModel + ") — silah gorunumu atlandi");
                return null;
            }

            // KULLANICININ AYARINI EZME. "Weapons" nesnesinin konum/donus/olcegi
            // prefab'da duruyor ve kullanici bunu Inspector'dan ayarliyor (or. Y=5, Z=15).
            // Sadece nesne YOKKEN varsayilan yazilir; var olana hic dokunulmaz.
            // Varsayilana donmek icin: "Dovus Sistemini Kur (silah yerlesimini sifirla)".
            bool holderIsNew = cameraGo.transform.Find("Weapons") == null;
            var holder = FindOrCreate(cameraGo.transform, "Weapons");
            if (holderIsNew || _resetGuns)
            {
                holder.localPosition = Vector3.zero;
                holder.localRotation = Quaternion.identity;
            }

            var view = holder.GetComponent<WeaponView>();
            if (view == null) view = holder.gameObject.AddComponent<WeaponView>();

            // Sekme: guclu ama AGIR. Agirlik hissi buyuk aciyla degil, sonumun
            // yavasligiyla geliyor — 55 derecelik tepme cizgi film gibi duruyordu.
            view.KickBack = 11f;
            view.KickUp = 30f;
            view.KickRoll = 7f;
            view.KickRecovery = 3.2f;
            view.KickDamping = 2.4f;
            view.SwayAmount = 0.9f;
            view.SwaySpeed = 4.5f;

            // Silahlarin KONUM / DONUS / OLCEGI dogrudan prefab'daki pivot'ta durur.
            // Pivot KANONIK: +Z namlu yonu. Modelin kendi carpik donusu pivotun
            // ALTINDAKI "Model" nesnesinde duzeltiliyor, buraya sizmiyor.
            // Buradaki acilar sadece iki elin birbirine gore hafif canti.
            view.LeftGun = BuildGun(holder, "RevolverLeft", model,
                                    new Vector3(-34f, -26f, 34f), new Vector3(0f, 16f, -8f), sb,
                                    out view.LeftAnimator, out view.LeftMuzzle, out view.LeftFlash);

            view.RightGun = BuildGun(holder, "RevolverRight", model,
                                     new Vector3(34f, -26f, 34f), new Vector3(0f, -16f, 8f), sb,
                                     out view.RightAnimator, out view.RightMuzzle, out view.RightFlash);

            return view;
        }

        /// <summary>
        /// Silahi KANONIK bir pivot altina kurar:
        ///
        ///   RevolverLeft        &lt;- pivot: +Z NAMLU YONU, +Y yukari, +X saga.
        ///     Model             &lt;- FBX; modelin kendi carpik yonunu duzelten donus BURADA
        ///     Muzzle            &lt;- pivotun +Z'sinde, namlunun tam ucunda
        ///
        /// Boylece geri tepme, sallanma, isin yonu gibi her sey duz Vector3.forward /
        /// up / right ile yazilabiliyor. Kullanici da pivotu Inspector'dan sezgisel
        /// sekilde dondurup buyutebiliyor — modelin ic donusuyle ugrasmadan.
        /// </summary>
        static Transform BuildGun(Transform parent, string name, GameObject model,
                                  Vector3 restPos, Vector3 restEuler,
                                  StringBuilder sb, out RevolverAnimator animator,
                                  out Transform muzzle, out Light flash)
        {
            var existing = parent.Find(name);
            if (existing != null && _resetGuns) { Object.DestroyImmediate(existing.gameObject); existing = null; }

            Transform pivot;
            if (existing == null)
            {
                var pivotGo = new GameObject(name);
                pivotGo.transform.SetParent(parent, false);
                pivotGo.transform.localPosition = restPos;
                pivotGo.transform.localRotation = Quaternion.Euler(restEuler);
                pivotGo.transform.localScale = Vector3.one * 105f;
                pivot = pivotGo.transform;
            }
            else pivot = existing;

            // --- model ---
            var modelT = pivot.Find("Model");
            if (modelT == null)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(model, pivot);
                go.name = "Model";
                modelT = go.transform;
                modelT.localPosition = Vector3.zero;
                modelT.localScale = Vector3.one;
            }

            // Modelin namlusu kendi -X'ine bakiyor (olculdu). Pivotun +Z'sine
            // hizalamak icin Y ekseninde +90 derece. Bu duzeltme SADECE burada.
            modelT.localRotation = Quaternion.Euler(0f, 90f, 0f);

            animator = modelT.GetComponent<RevolverAnimator>();
            if (animator == null) animator = modelT.gameObject.AddComponent<RevolverAnimator>();
            BindBones(animator, modelT, sb);

            // --- namlu ucu ---
            // Modelin uzunlugu ~0.42 birim, merkezi ~-0.02 -> uc yaklasik 0.23.
            // Pivot uzayinda bu dogrudan +Z.
            bool muzzleIsNew = pivot.Find("Muzzle") == null;
            muzzle = FindOrCreate(pivot, "Muzzle");
            if (muzzleIsNew)
            {
                muzzle.localPosition = new Vector3(0f, 0.09f, 0.23f);
                muzzle.localRotation = Quaternion.identity;
                muzzle.localScale = Vector3.one;
            }

            // Animator mermilerin hangi yone dokulecegini buradan cikaracak:
            // namludan silindire dogru = haznenin ACIK tarafi.
            animator.MuzzleReference = muzzle;

            flash = muzzle.GetComponent<Light>();
            if (flash == null) flash = muzzle.gameObject.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = new Color(1f, 0.86f, 0.4f);
            flash.range = 220f;
            flash.intensity = 0f;
            flash.enabled = false;

            sb.AppendLine("  " + name + ": pivot +Z = namlu yonu, model duzeltmesi (0,90,0), " +
                          "olcek=" + pivot.localScale.x.ToString("F0"));
            return pivot;
        }

        /// <summary>Rig'deki kemikleri isimlerinden bulup animator'e baglar.</summary>
        static void BindBones(RevolverAnimator animator, Transform root, StringBuilder sb)
        {
            animator.Body = FindDeep(root, "body");
            animator.Hammer = FindDeep(root, "hammer");
            animator.Trigger = FindDeep(root, "trigger");
            animator.BreakAction = FindDeep(root, "breakaction");
            animator.BreakActionRelease = FindDeep(root, "breakactionrelease");
            // Donen parca 'cylinder'; 'cylinderarm' onu tasiyan kol.
            animator.CylinderArm = FindDeep(root, "cylinder") ?? FindDeep(root, "cylinderarm");
            animator.CylinderRelease = FindDeep(root, "cylinderrelease");
            animator.CylinderClear = FindDeep(root, "cylinderclear");

            // Modelde kac hazne varsa o kadar. Bu rig'de 5 tane var (bullet1..bullet5).
            var bullets = new List<Transform>();
            for (int i = 1; i <= 8; i++)
            {
                var b = FindDeep(root, "bullet" + i);
                if (b != null) bullets.Add(b);
            }
            animator.Bullets = bullets.ToArray();
            int found = bullets.Count;

            // Silindir bir atista 360/hazne kadar doner.
            if (found > 0) animator.CylinderStepAngle = 360f / found;

            // Eksenleri ACIKCA yaz — prefab bir kez kaydedildikten sonra C# varsayilani
            // degistirmek serilestirilmis degeri degistirmez.
            // Namlu modelin X ekseninde uzandigi icin:
            //   silindir KENDI ekseni = X
            //   kirilma mentesesi = X'e dik = Z  (namlunun onu asagi iner)
            //   silindirin yana savrulmasi = Y
            // OLCULDU (kemiklerin dunya eksenlerine bakilarak):
            //   'cylinder' kemigi 90 derece donuk -> silindirin kendi ekseni yerel -Y
            //   horoz/tetik/kirilma silahin DUZLEMINDE -> yerel Z
            //   silindirin yana savrulmasi -> yerel Y
            animator.CylinderAxis = Vector3.down;
            animator.HammerAxis = Vector3.forward;
            animator.TriggerAxis = Vector3.forward;
            animator.BreakOpenAxis = Vector3.forward;
            animator.SpinAxis = Vector3.forward;
            animator.TiltAxis = Vector3.forward;

            // Daha gercekci, daha agir degerler (onceki set fazla abartiliydi).
            animator.HammerCockAngle = 26f;
            animator.TriggerPullAngle = 14f;
            animator.FireAnimTime = 0.42f;          // yavas ve okunabilir
            animator.CylinderTurnSpan = 0.85f;      // donus animasyonun %85'ine yayilir
            animator.KeepReleaseStill = true;       // kilit mandali silindirle donmesin
            animator.MuzzleDownAngle = -95f;
            // Olculdu: kemik zincirinde 1 yerel birim ~635 dunya unit'i.
            // 0,11 -> yaklasik 70 unit dusus (gorulur ama ucup gitmez).
            animator.BulletDropDistance = 0.11f;
            animator.BulletSlideOut = 0.02f;
            animator.BulletScatter = 0.012f;
            animator.SpinTurns = 1f;
            animator.OpenTime = 0.5f;
            animator.EjectTime = 0.6f;
            animator.InsertTime = 1.2f;
            animator.CloseTime = 0.55f;
            animator.SpinTime = 0.45f;
            animator.TiltTime = 0.35f;

            int bones = 0;
            if (animator.Body != null) bones++;
            if (animator.Hammer != null) bones++;
            if (animator.Trigger != null) bones++;
            if (animator.BreakAction != null) bones++;
            if (animator.BreakActionRelease != null) bones++;
            if (animator.CylinderArm != null) bones++;

            sb.AppendLine("  " + root.name + ": kemik=" + bones + "/6  hazne=" + found +
                          "  silindir adimi=" + animator.CylinderStepAngle.ToString("F0") + " derece" +
                          "  olcek=" + root.localScale.x.ToString("F0") +
                          "  konum=" + root.localPosition.ToString("F0"));
        }

        /// <summary>Isme gore derin arama (buyuk/kucuk harf duyarsiz).</summary>
        static Transform FindDeep(Transform root, string name)
        {
            var all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
                if (string.Equals(all[i].name, name, System.StringComparison.OrdinalIgnoreCase))
                    return all[i];
            return null;
        }

        // =====================================================================
        //  HUD
        // =====================================================================

        static void SetUpHud(StringBuilder sb)
        {
            var root = PrefabUtility.LoadPrefabContents(HudPrefab);
            if (root == null) { sb.AppendLine("HATA: Hud.prefab acilamadi"); return; }

            try
            {
                var hud = Ensure<CombatHud>(root);

                // Bu degerleri ACIKCA yaziyoruz. Prefab bir kez kaydedildikten sonra
                // C#'taki varsayilani degistirmek serilestirilmis degeri DEGISTIRMEZ —
                // nisangah bu yuzden kodda beyaza cevrildigi halde oyunda yesil kaliyordu.
                hud.CrosshairColor = new Color(1f, 1f, 1f, 0.92f);
                hud.OutlineColor = new Color(0f, 0f, 0f, 0.55f);
                hud.OutlineWidth = 1f;
                hud.Thickness = 2f;
                hud.Length = 6f;
                hud.MinGap = 4f;
                hud.PixelsPerDegree = 26f;
                hud.CenterDot = true;
                hud.BodyHitColor = Color.white;
                hud.HeadHitColor = new Color(1f, 0.25f, 0.2f);

                Ensure<ScoreboardUI>(root);
                Ensure<KillFeedUI>(root);       // deathmatch kill feed — sag ust
                Ensure<PauseMenuUI>(root);
                PrefabUtility.SaveAsPrefabAsset(root, HudPrefab);
                sb.AppendLine("Hud.prefab: nisangah + can/mermi + TAB skor tablosu + kill feed + ESC menusu");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// Tek oyunculu (Play'e basinca) spawn edilen prefab'i NetworkPlayer variant'ina
        /// cevirir. Aksi halde yalniz test ederken silah GORUNUR ama ATES ETMEZ:
        /// DualRevolver bileseni yalnizca variant'ta.
        /// </summary>
        static void PointBootstrapAtNetworkPlayer(StringBuilder sb)
        {
            var player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefab);
            if (player == null) return;

            foreach (var guid in AssetDatabase.FindAssets("t:BhopGame.Maps.BhopBootstrapConfig"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var config = AssetDatabase.LoadAssetAtPath<Maps.BhopBootstrapConfig>(path);
                if (config == null || config.PlayerPrefab == player) continue;

                config.PlayerPrefab = player;
                EditorUtility.SetDirty(config);
                sb.AppendLine("bootstrap: tek oyunculu spawn artik NetworkPlayer.prefab (" + path + ")");
            }
        }

        // =====================================================================
        //  Yardimcilar
        // =====================================================================

        static T Ensure<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>();
        }

        static Transform FindOrCreate(Transform parent, string name)
        {
            var t = parent.Find(name);
            if (t != null) return t;

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        static void EnsureFolder(string assetFolder)
        {
            if (AssetDatabase.IsValidFolder(assetFolder)) return;

            var parts = assetFolder.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
