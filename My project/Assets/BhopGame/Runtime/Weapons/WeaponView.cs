using UnityEngine;

namespace BhopGame.Weapons
{
    /// <summary>
    /// Ekranda gorunen iki revolver. El modeli YOK — silahlar havada durur
    /// (kullanicinin istegi: "agir olmali, havada ucan bir silah gibi").
    ///
    /// Bu bilesen sadece GORUNTUYU yonetir: yerlesim, geri tepme, nefes alma
    /// hareketi, namlu parlamasi. Ates KARARI <see cref="DualRevolver"/>'da.
    /// </summary>
    [DisallowMultipleComponent]
    public class WeaponView : MonoBehaviour
    {
        public enum Hand { Left, Right }

        [Header("Silahlar")]
        [Tooltip("Sol eldeki revolver'in kok nesnesi.")]
        public Transform LeftGun;

        [Tooltip("Sag eldeki revolver'in kok nesnesi.")]
        public Transform RightGun;

        public RevolverAnimator LeftAnimator;
        public RevolverAnimator RightAnimator;

        [Tooltip("Namlu ucu — mermi izi buradan cikar.")]
        public Transform LeftMuzzle;
        public Transform RightMuzzle;

        // NOT: Silahin KONUMU, DONUSU ve OLCEGI artik burada DEGIL — prefab'daki
        // transform'un kendisi kullaniliyor. Awake'te "dinlenme pozu" olarak
        // okunuyor, geri tepme ve salinim bunun UZERINE ekleniyor.
        //
        // Yani: Player.prefab icinde RevolverLeft / RevolverRight nesnelerini
        // nasil yerlestirir, dondurur, buyutursen oyunda AYNEN oyle gorunur.
        // Kod hicbir seyi ezmez.

        [Header("Geri tepme (gorsel)")]
        [Tooltip("Atista silahin geriye gitme mesafesi (unit).")]
        public float KickBack = 11f;

        [Tooltip("Atista silahin yukari kalkma acisi (derece). Cok buyuk deger " +
                 "cizgi film gibi gosterir; agirlik hissi acidan degil DONUS " +
                 "SURESINDEN gelir.")]
        public float KickUp = 30f;

        [Tooltip("Atista silahin yana savrulma acisi (derece).")]
        public float KickRoll = 7f;

        [Tooltip("Geri tepmenin sonme hizi (1/sn). Kucuk = agir silah, uzun sure oturur.")]
        public float KickRecovery = 3.2f;

        [Tooltip("Sonme egrisi. 1 = duz (mekanik), 2-3 = once hizli sonra AGIR agir " +
                 "oturur. Agirlik hissini asil bu veriyor.")]
        [Range(1f, 4f)] public float KickDamping = 2.4f;

        [Header("Sallanma (sway)")]
        [Tooltip("Hareket ederken silahin hafif salinmasi. 0 = kapali.")]
        public float SwayAmount = 1.2f;

        public float SwaySpeed = 6f;

        [Header("Namlu parlamasi")]
        public Light LeftFlash;
        public Light RightFlash;
        public float FlashIntensity = 8f;
        public float FlashDecay = 30f;

        float _leftKick, _rightKick;
        float _swayPhase;
        float _leftFlash, _rightFlash;

        // Prefab'daki yerlesim — Awake'te bir kez okunur ve asla degistirilmez.
        Vector3 _leftRestPos, _rightRestPos;
        Quaternion _leftRestRot, _rightRestRot;
        bool _restCaptured;

        void Awake()
        {
            CaptureRest();
        }

        /// <summary>
        /// Silahlarin prefab'daki konum ve donusunu "dinlenme pozu" olarak alir.
        /// Olcege HIC dokunulmaz — prefab'da ne verdiysen o kalir.
        /// </summary>
        void CaptureRest()
        {
            if (_restCaptured) return;
            _restCaptured = true;

            if (LeftGun != null) { _leftRestPos = LeftGun.localPosition; _leftRestRot = LeftGun.localRotation; }
            if (RightGun != null) { _rightRestPos = RightGun.localPosition; _rightRestRot = RightGun.localRotation; }
        }

        void LateUpdate()
        {
            CaptureRest();
            _swayPhase += Time.deltaTime * SwaySpeed;

            _leftKick = Recover(_leftKick);
            _rightKick = Recover(_rightKick);

            Place(LeftGun, _leftRestPos, _leftRestRot, _leftKick, -1f);
            Place(RightGun, _rightRestPos, _rightRestRot, _rightKick, 1f);

            Decay(LeftFlash, ref _leftFlash);
            Decay(RightFlash, ref _rightFlash);
        }

        /// <summary>
        /// Geri tepmenin sonumu. Duz azalma (MoveTowards) mekanik ve hafif duruyor;
        /// ussel sonum once hizli, sonra gittikce yavas oturuyor — agir bir silahin
        /// elde geri gelmesi boyle hissediliyor.
        /// </summary>
        float Recover(float kick)
        {
            if (kick <= 0f) return 0f;
            float decay = Mathf.Exp(-KickRecovery * KickDamping * Time.deltaTime);
            kick *= decay;
            return kick < 0.002f ? 0f : kick;
        }

        void Place(Transform gun, Vector3 restPos, Quaternion restRot, float kick, float swaySign)
        {
            if (gun == null) return;

            // Nefes/yuruyus salinimi — iki el ters fazda olsun ki canli dursun.
            Vector3 sway = new Vector3(
                Mathf.Sin(_swayPhase * 0.7f) * SwayAmount * swaySign,
                Mathf.Sin(_swayPhase) * SwayAmount * 0.6f,
                0f);

            // Geri tepme: geriye + hafif asagi, ayni anda namlu yukari kalkar ve
            // silah disa dogru yatar. Uc eksen birden oynayinca "agir silah" hissi olusuyor.
            // Hepsi prefab pozunun UZERINE ekleniyor.
            gun.localPosition = restPos + sway
                              - Vector3.forward * (KickBack * kick)
                              - Vector3.up * (KickBack * 0.25f * kick);

            gun.localRotation = Quaternion.AngleAxis(-KickUp * kick, Vector3.right)
                              * Quaternion.AngleAxis(KickRoll * kick * swaySign, Vector3.forward)
                              * restRot;

            // localScale'e DOKUNMUYORUZ — silah boyutu prefab'dan ayarlanir.
        }

        static void Decay(Light light, ref float value)
        {
            if (light == null) return;
            value = Mathf.MoveTowards(value, 0f, Time.deltaTime * 30f);
            light.intensity = value;
            light.enabled = value > 0.01f;
        }

        /// <summary>Bir el ates etti: geri tepme + parlama + kemik animasyonu.</summary>
        public void PlayFire(Hand hand)
        {
            if (hand == Hand.Left)
            {
                _leftKick = 1f;
                _leftFlash = FlashIntensity;
                if (LeftAnimator != null) LeftAnimator.PlayFire();
            }
            else
            {
                _rightKick = 1f;
                _rightFlash = FlashIntensity;
                if (RightAnimator != null) RightAnimator.PlayFire();
            }
        }

        /// <summary>Iki silah da doldurma animasyonuna baslar.</summary>
        public void PlayReload()
        {
            if (LeftAnimator != null) LeftAnimator.PlayReload();
            if (RightAnimator != null) RightAnimator.PlayReload();
        }

        /// <summary>Namlu ucu — mermi izi buradan cizilir.</summary>
        public Vector3 MuzzlePosition(Hand hand, Vector3 fallback)
        {
            Transform m = MuzzleTransform(hand);
            return m != null ? m.position : fallback;
        }

        /// <summary>
        /// Namlu ucunun TRANSFORMU. Namlu parlamasi efekti buna baglaniyor:
        /// pozisyon yetmez, efektin silahla birlikte geri tepmesi gerekiyor.
        /// </summary>
        public Transform MuzzleTransform(Hand hand)
        {
            return hand == Hand.Left ? LeftMuzzle : RightMuzzle;
        }

        /// <summary>Animasyonlarin gerektirdigi en uzun doldurma suresi.</summary>
        public float ReloadAnimationTime
        {
            get
            {
                float a = LeftAnimator != null ? LeftAnimator.TotalReloadTime : 0f;
                float b = RightAnimator != null ? RightAnimator.TotalReloadTime : 0f;
                return Mathf.Max(a, b);
            }
        }
    }
}
