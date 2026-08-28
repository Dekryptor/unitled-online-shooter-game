using UnityEngine;
using BhopGame.Movement;

namespace BhopGame.Player
{
    /// <summary>
    /// Birinci sahis kamerasi. Root hull ASLA donmez — donen tek sey bu child.
    /// FOV yatay olarak verilir (CS:GO gibi) ve en-boy oranina gore dikeye cevrilir.
    /// View bob / head tilt yok: bhop'ta okunabilirligi bozar.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [DisallowMultipleComponent]
    public class PlayerCamera : MonoBehaviour
    {
        [Header("Referanslar")]
        [Tooltip("Goz yuksekligini ve comelme durumunu buradan alir.")]
        public SourcePlayerMovement Movement;

        [Tooltip("Kameranin takip edecegi hull root'u. Bos ise parent kullanilir.")]
        public Transform HullRoot;

        [Header("Lens (unit olcegi!)")]
        [Tooltip("Yatay FOV, CS:GO varsayilani 90 — 4:3 ekranda olculur.")]
        [Range(60f, 120f)] public float HorizontalFov = 90f;

        [Tooltip("CS gibi 'Hor+' davran: yukaridaki FOV 4:3 ekran icin gecerlidir, " +
                 "genis ekranda DIKEY aci ayni kalir, yanlara ekstra gorus eklenir.\n" +
                 "Kapaliyken 16:9'da goruntu daralir; dunya buyuk, oyuncu uzun hissedilir — " +
                 "'boy CS'e gore bir tik uzun' sikayetinin sebebi tam olarak buydu.")]
        public bool HorizontalPlus = true;

        [Tooltip("Hor+ referans en-boy orani (CS: 4/3).")]
        public float ReferenceAspect = 4f / 3f;

        [Tooltip("1 Source unit = 1 Unity unit oldugu icin near clip 1.")]
        public float NearClip = 1f;

        public float FarClip = 10000f;

        [Header("Comelme")]
        [Tooltip("Goz yuksekligi degisiminin yumusatma hizi (u/s). 0 = anlik.")]
        public float EyeLerpSpeed = 400f;

        [Header("Basamak / merdiven yumusatma")]
        [Tooltip("Basamak cikisi kamerayi ANINDA 18 unit yukari atmasin diye goz, ayaklarin " +
                 "gerisinde kalir ve bu hizla (u/s) yetisir. Source'un m_flStepChange'i.\n" +
                 "0 = kapali (eski, isinlanan davranis).")]
        public float StepSmoothSpeed = 220f;

        [Tooltip("Gozun ayaklardan en fazla ne kadar geride kalabilecegi. Cok yuksek " +
                 "basamaklarda kameranin yere gomulmesini engeller.")]
        public float MaxStepOffset = 20f;

        [Header("Ziplama / inis sallanmasi")]
        [Tooltip("Ziplama aninda gozun ne kadar (unit) yukari itilecegi. 0 = kapali.")]
        public float JumpKick = 3.5f;

        [Tooltip("Inis aninda gozun ne kadar cokecegi — bu deger 400 u/s'lik dusus icindir, " +
                 "gercek cokme dusus hiziyla olceklenir. 0 = kapali.")]
        public float LandDip = 6f;

        [Tooltip("Cokmenin doyuma ulastigi dusus hizi (u/s). Bunun ustundeki dususler " +
                 "daha fazla cokmez — yuksekten atlayinca kamera yere gomulmesin diye.")]
        public float LandDipReferenceSpeed = 400f;

        [Tooltip("Ziplama/inis sallanmasinin sonme hizi (1/sn). Buyuk = daha cabuk oturur.")]
        public float BobRecovery = 9f;

        [Header("Hiz hissi (FOV)")]
        [Tooltip("Hizlandikca FOV hafifce acilir. HorizontalFov'u EZMEZ — kullanicinin " +
                 "ayarladigi degerin USTUNE eklenir, kapatilinca tam olarak eski hale doner.")]
        public bool SpeedFov = true;

        [Tooltip("Bu hizin (u/s) altinda hic ek yok. Kosma hizi ~250, bhop bunun ustune cikar.")]
        public float SpeedFovStart = 320f;

        [Tooltip("Ek FOV'un doyuma ulastigi hiz (u/s).")]
        public float SpeedFovFull = 1100f;

        [Tooltip("En fazla kac derece (yatay) eklenir. Buyuk deger mide bulandiriyor.")]
        [Range(0f, 30f)] public float SpeedFovMax = 9f;

        [Tooltip("Ek FOV'un hedefe yaklasma hizi (1/sn). Buyuk = daha cabuk tepki.")]
        public float SpeedFovResponse = 4f;

        Camera _camera;
        float _speedFov;
        float _stepOffset;

        /// <summary>Ziplama/inis kanalinin anlik dikey offset'i (unit). + yukari.</summary>
        float _bobOffset;

        /// <summary>Offset'in hedefe giderken kullandigi hiz — yayin "yay" hissi buradan.</summary>
        float _bobVelocity;
        float _currentEyeHeight = 64f;
        float _lastAspect = -1f;
        float _lastFov = -1f;

        public Camera Cam { get { return _camera; } }

        void Awake()
        {
            _camera = GetComponent<Camera>();
            if (HullRoot == null) HullRoot = transform.parent;
            if (Movement == null && HullRoot != null) Movement = HullRoot.GetComponent<SourcePlayerMovement>();
            if (Movement != null) _currentEyeHeight = Movement.EyeHeight;
            ApplyLens(true);
        }

        void LateUpdate()
        {
            UpdateSpeedFov();
            ApplyLens(false);

            if (Movement == null || HullRoot == null) return;

            float target = Movement.EyeHeight;
            if (EyeLerpSpeed <= 0f) _currentEyeHeight = target;
            else _currentEyeHeight = Mathf.MoveTowards(_currentEyeHeight, target, EyeLerpSpeed * Time.deltaTime);

            UpdateStepOffset();
            UpdateJumpBob();

            transform.position = HullRoot.position
                               + Vector3.up * (_currentEyeHeight + _stepOffset + _bobOffset);
        }

        /// <summary>
        /// Basamak yumusatmasi. Ayaklar bir basamakta ANINDA yukselince goz ayni miktarda
        /// geride birakilir (offset negatif olur) ve sonra sabit hizla ayaklara yetisir.
        /// Sonuc: merdiven cikarken kamera duzgun suzulur, ziplamaz.
        /// Ziplama/dusus/merdiven bu hesaba girmez — orada dikey hareket gercek.
        /// </summary>
        void UpdateStepOffset()
        {
            if (StepSmoothSpeed <= 0f) { _stepOffset = 0f; return; }

            float step = Movement.StepChangeLastFrame;
            if (Mathf.Abs(step) > 0.001f)
                _stepOffset = Mathf.Clamp(_stepOffset - step, -MaxStepOffset, MaxStepOffset);

            _stepOffset = Mathf.MoveTowards(_stepOffset, 0f, StepSmoothSpeed * Time.deltaTime);
        }

        /// <summary>
        /// Ziplama ve inis sallanmasi. Basamak yumusatmasindan (<see cref="UpdateStepOffset"/>)
        /// AYRI bir kanal: orada amac gercek olmayan bir isinlanmayi gizlemek, burada amac
        /// gercek olan bir hareketi HISSETTIRMEK. Ikisi toplanarak uygulaniyor.
        ///
        /// Sonum "kritik sonumlu yay" (critically damped spring): once hizli, sonda
        /// yavaslayarak oturur. Dogrusal bir MoveTowards cizgi film gibi duruyordu —
        /// agirlik hissi acinin buyuklugunden degil, sonumun seklinden geliyor.
        /// </summary>
        void UpdateJumpBob()
        {
            if (Movement.JumpedLastFrame && JumpKick != 0f)
                _bobVelocity += JumpKick * BobRecovery;          // goz yukari firlar

            float impact = Movement.LandingImpactLastFrame;
            if (impact > 0f && LandDip != 0f && LandDipReferenceSpeed > 0f)
            {
                float scale = Mathf.Clamp01(impact / LandDipReferenceSpeed);
                _bobVelocity -= LandDip * scale * BobRecovery;   // goz coker
            }

            // Kritik sonumlu yay: hedef 0, sonum katsayisi BobRecovery.
            float dt = Time.deltaTime;
            float k = BobRecovery * BobRecovery;
            float c = 2f * BobRecovery;
            _bobVelocity += (-k * _bobOffset - c * _bobVelocity) * dt;
            _bobOffset += _bobVelocity * dt;

            // Kamera hicbir kosulda gozun cok uzagina gitmesin.
            _bobOffset = Mathf.Clamp(_bobOffset, -MaxStepOffset, MaxStepOffset);
        }

        /// <summary>
        /// Bakis acisini uygular. PlayerController her karede cagirir.
        /// Varsa silah sarsintisi/geri tepmesi buraya eklenir — nisan gercekten kayar.
        /// </summary>
        public void SetLook(float yaw, float pitch)
        {
            if (_shake == null) _shake = GetComponent<Weapons.CameraShake>();
            if (_shake != null)
            {
                pitch += _shake.PitchOffset;
                yaw += _shake.YawOffset;
            }

            transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
        }

        Weapons.CameraShake _shake;

        /// <summary>
        /// Hiz hissi. Yatay FOV, hiza gore birkac derece acilir; hizlanma bunu
        /// gozle gorulur yapar (CS'te yok ama bhop'ta hizin kendisi oyunun konusu).
        ///
        /// Ek deger AYRI tutulur, <see cref="HorizontalFov"/> yazilmaz: o alan
        /// kullanicinin ayarindan (<c>GameSettings.Fov</c>) geliyor, uzerine yazmak
        /// oynadikca FOV'un kendiliginden buyumesine yol acardi.
        /// </summary>
        void UpdateSpeedFov()
        {
            float target = 0f;
            if (SpeedFov && Movement != null && SpeedFovFull > SpeedFovStart)
            {
                float k = Mathf.Clamp01((Movement.HorizontalSpeed - SpeedFovStart) /
                                        (SpeedFovFull - SpeedFovStart));
                target = k * k * SpeedFovMax;   // karesel: dusuk hizda sessiz, uctan sonra belirgin
            }

            _speedFov = Mathf.Lerp(_speedFov, target,
                                   1f - Mathf.Exp(-Mathf.Max(0.01f, SpeedFovResponse) * Time.deltaTime));
        }

        void ApplyLens(bool force)
        {
            if (_camera == null) return;

            float fov = HorizontalFov + _speedFov;
            float aspect = _camera.aspect;
            if (!force && Mathf.Approximately(aspect, _lastAspect) && Mathf.Approximately(fov, _lastFov))
                return;

            _lastAspect = aspect;
            _lastFov = fov;

            // Hor+: dikey aciyi 4:3'ten hesapla ve SABIT tut. Genis ekranda yatay
            // aci kendiliginden buyur (16:9'da 90 -> ~106). CS'in yaptigi budur.
            float aspectForVertical = HorizontalPlus ? ReferenceAspect : aspect;
            _camera.fieldOfView = UnityEngine.Camera.HorizontalToVerticalFieldOfView(
                HorizontalFov, aspectForVertical);
            _camera.nearClipPlane = NearClip;
            _camera.farClipPlane = FarClip;
        }
    }
}
