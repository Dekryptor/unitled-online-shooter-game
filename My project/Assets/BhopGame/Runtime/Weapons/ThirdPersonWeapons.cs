using UnityEngine;

namespace BhopGame.Weapons
{
    /// <summary>
    /// UZAKTAKI oyuncuda gorunen silahlar. Birinci sahis silahlari
    /// (<see cref="WeaponView"/>) KAMERANIN altinda duruyor ve kameraya gore
    /// yerlestirilmis; uzak oyuncuda kamera kokunu kapatmak zorundayiz
    /// (iki AudioListener / iki kamera olmasin diye), dolayisiyla onlar
    /// gorunemez. Karsi tarafin silahli gorunmesi icin GOVDEYE bagli
    /// AYRI bir silah koku gerekiyor — bu bilesen o kok.
    ///
    /// Acik/kapali durumu birinci sahsin TAM TERSI:
    ///   yerel oyuncu  -> kapali (kendi govdemizi zaten gormuyoruz)
    ///   uzak oyuncu   -> acik
    /// Bunu <see cref="Net.NetworkPlayer.ApplyRole"/> yapiyor.
    ///
    /// Konum/donus/olcek PREFAB'tan gelir. Bu bilesen yalnizca NISAN dogrultusunu
    /// (yaw/pitch) ve comelmeyi uygular; hicbir seyi sifirlamaz.
    /// </summary>
    [DisallowMultipleComponent]
    public class ThirdPersonWeapons : MonoBehaviour
    {
        [Header("Silahlar")]
        public Transform LeftGun;
        public Transform RightGun;

        public RevolverAnimator LeftAnimator;
        public RevolverAnimator RightAnimator;

        [Tooltip("Namlu ucu — uzak oyuncunun mermi izi buradan cikar.")]
        public Transform LeftMuzzle;
        public Transform RightMuzzle;

        [Header("Nisan takibi")]
        [Tooltip("Silahlar oyuncunun baktigi yone donsun mu. Kapatirsan silahlar " +
                 "govdenin sabit yonunde kalir (kok transform hic donmuyor).")]
        public bool FollowAim = true;

        [Tooltip("Dikey acinin ne kadari uygulansin (0-1). 1 = tam takip; kucuk deger " +
                 "silahi daha yatay tutar.")]
        [Range(0f, 1f)] public float PitchScale = 1f;

        [Tooltip("Nisan yonune donme hizi (derece/sn). 0 = aninda. Nisan verisi ~20 Hz " +
                 "geldigi icin yumusatma olmadan basamakli gorunur.")]
        public float TurnSpeed = 720f;

        [Header("Comelme")]
        [Tooltip("Comelince silah kokunun yukseklik carpani. Hull 72 -> 54 oldugu icin " +
                 "0,75 (govdeyle ayni oran).")]
        public float DuckHeightScale = 0.75f;

        /// <summary>Prefab'daki dinlenme yuksekligi — Awake'te bir kez okunur.</summary>
        float _restHeight;
        bool _restCaptured;

        float _targetYaw, _targetPitch;
        float _currentYaw, _currentPitch;
        bool _aimReceived;

        /// <summary>Su an gorunur mu (uzak oyuncu). Mermi izi kaynagini secmek icin.</summary>
        public bool Visible { get { return gameObject.activeInHierarchy; } }

        void Awake() { CaptureRest(); }

        void CaptureRest()
        {
            if (_restCaptured) return;
            _restCaptured = true;
            _restHeight = transform.localPosition.y;
        }

        void LateUpdate()
        {
            if (!FollowAim || !_aimReceived) return;

            if (TurnSpeed <= 0.01f)
            {
                _currentYaw = _targetYaw;
                _currentPitch = _targetPitch;
            }
            else
            {
                float step = TurnSpeed * Time.deltaTime;
                _currentYaw = Mathf.MoveTowardsAngle(_currentYaw, _targetYaw, step);
                _currentPitch = Mathf.MoveTowardsAngle(_currentPitch, _targetPitch, step);
            }

            transform.localRotation = Quaternion.Euler(_currentPitch * PitchScale, _currentYaw, 0f);
        }

        /// <summary>
        /// Sahibinin bakis acisi. <see cref="Net.NetworkPlayer"/> SyncVar hook'undan
        /// cagirir. Ilk cagrida yumusatma atlanir — yoksa oyuncu spawn olurken
        /// silahlar sifirdan hedefe dogru savrulur.
        /// </summary>
        public void SetAim(float yaw, float pitch)
        {
            _targetYaw = yaw;
            _targetPitch = pitch;

            if (!_aimReceived)
            {
                _aimReceived = true;
                _currentYaw = yaw;
                _currentPitch = pitch;
                transform.localRotation = Quaternion.Euler(pitch * PitchScale, yaw, 0f);
            }
        }

        /// <summary>
        /// Comelmeyi uygular: silah kokunu govdeyle AYNI oranda asagi indirir.
        /// Yoksa comelen bir oyuncunun silahlari kafasinin uzerinde asili kalir.
        /// </summary>
        public void SetDucking(bool ducking)
        {
            CaptureRest();
            Vector3 p = transform.localPosition;
            p.y = ducking ? _restHeight * DuckHeightScale : _restHeight;
            transform.localPosition = p;
        }

        /// <summary>Kok nesneyi acar/kapatir. Birinci sahsin TAM TERSI cagrilir.</summary>
        public void SetVisible(bool visible)
        {
            if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
        }

        /// <summary>Uzakta bir el ates etti — horoz, tetik, silindir donsun.</summary>
        public void PlayFire(WeaponView.Hand hand)
        {
            if (!Visible) return;   // coroutine kapali nesnede baslamaz
            var anim = hand == WeaponView.Hand.Left ? LeftAnimator : RightAnimator;
            if (anim != null) anim.PlayFire();
        }

        /// <summary>
        /// Uzakta doldurma basladi. Mermi sayisi ONEMLI: <see cref="RevolverAnimator"/>
        /// kismi doldurma yapiyor, yani 1 mermi atildiysa tek hazne degisiyor.
        /// Sayi gecirilmezse karsi taraf her seferinde tam sarjor animasyonu oynatir
        /// ve iki ekran birbirini tutmaz.
        /// </summary>
        public void PlayReload(int spentLeft, int spentRight)
        {
            if (!Visible) return;
            if (LeftAnimator != null && spentLeft > 0) LeftAnimator.PlayReload(spentLeft);
            if (RightAnimator != null && spentRight > 0) RightAnimator.PlayReload(spentRight);
        }

        /// <summary>Namlu ucu — uzak oyuncunun izi gercekten silahindan ciksin diye.</summary>
        public Vector3 MuzzlePosition(WeaponView.Hand hand, Vector3 fallback)
        {
            Transform m = hand == WeaponView.Hand.Left ? LeftMuzzle : RightMuzzle;
            return m != null ? m.position : fallback;
        }
    }
}
