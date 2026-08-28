using UnityEngine;

namespace BhopGame.Movement
{
    /// <summary>
    /// Source/CS:GO movement sabitleri. 1 Source unit = 1 Unity unit.
    /// Her alan Inspector'dan ayarlanabilir; preset'ler Assets/BhopGame/Settings/Movement altinda.
    /// </summary>
    [CreateAssetMenu(fileName = "MovementPreset", menuName = "Bhop/Movement Preset", order = 0)]
    public class SourceMovementConfig : ScriptableObject
    {
        [Header("Kimlik")]
        [Tooltip("HUD/lobide gorunen preset adi.")]
        public string DisplayName = "bhop";

        [Header("Hiz ve ivme")]
        [Tooltip("sv_gravity — u/s^2, asagi yonde.")]
        public float Gravity = 800f;

        [Tooltip("sv_maxspeed — hull hiz tavani (wishspeed tavani degil).")]
        public float MaxSpeed = 320f;

        [Tooltip("Bicakla kosu hizi. wishSpeed bununla clamp'lenir.")]
        public float RunSpeed = 250f;

        [Tooltip("sv_accelerate — yerde ivme katsayisi.")]
        public float Accelerate = 5.5f;

        [Tooltip("sv_airaccelerate — bhop=100, csgo_vanilla=12, surf=100..150.")]
        public float AirAccelerate = 100f;

        [Tooltip("sv_friction — yerdeki surtunme katsayisi.")]
        public float Friction = 5.2f;

        [Tooltip("sv_stopspeed — surtunme hesabindaki taban hiz.")]
        public float StopSpeed = 80f;

        [Tooltip("sv_air_max_wishspeed — HAVADAKI wishspeed clamp'i. Bhop'un tum sirri bu.\n" +
                 "Strafe ile kazanilan hiz buna DOGRUDAN oranlidir; airaccelerate degil bu " +
                 "ayarlanir. Source varsayilani 30. Olculen: 30→920 u/s, 36→~1100, 42→1264 " +
                 "(10 ziplama sonrasi, mukemmel strafe).")]
        public float AirMaxWishSpeed = 30f;

        [Tooltip("sv_maxvelocity — her eksen icin mutlak hiz tavani.")]
        public float MaxVelocity = 3500f;

        [Header("Ziplama")]
        [Tooltip("sqrt(2 * gravity * 57) = 301.993 → 57 unit ziplama yuksekligi.")]
        public float JumpImpulse = 301.993f;

        [Tooltip("Space basili tutmak yeterli mi? (autohop)")]
        public bool AutoHop = true;

        [Header("Hull (AABB, kapsul degil)")]
        [Tooltip("Ayakta hull: 32 x 72 x 32 (genislik x yukseklik x derinlik).")]
        public Vector3 StandingHullSize = new Vector3(32f, 72f, 32f);

        [Tooltip("Comelmis hull: 32 x 54 x 32.")]
        public Vector3 DuckedHullSize = new Vector3(32f, 54f, 32f);

        [Tooltip("Ayakta goz yuksekligi (feet origin'den).")]
        public float EyeHeight = 64f;

        [Tooltip("Comelik goz yuksekligi.")]
        public float DuckedEyeHeight = 46f;

        [Tooltip("Comelikken wishSpeed carpani (Source: 0.34).")]
        public float DuckSpeedMultiplier = 0.34f;

        [Header("Zemin ve carpisma")]
        [Tooltip("normal.y bunun altindaysa yuruunemez => surf rampasi => havada sayilir.")]
        public float GroundNormalThreshold = 0.7f;

        [Tooltip("Ziplamadan cikilabilen basamak yuksekligi.")]
        public float StepHeight = 18f;

        [Tooltip("Dikey hiz bunun ustundeyse zemin kontrolu yapilmaz (ziplama aninda).")]
        public float NonJumpVelocity = 140f;

        [Tooltip("TryPlayerMove icindeki maksimum carpisma iterasyonu.")]
        public int MaxBumps = 4;

        [Tooltip("Dik yuzey uzerinde havadayken surtunme carpani (Source: 0.25).")]
        public float AirSurfaceFriction = 0.25f;

        [Tooltip("Ayni firlatma (Launch modlu trigger_push) hacminin tekrar tetiklenmesi " +
                 "icin gecmesi gereken sure (sn). Hacimde gecirilen her tick'te yeniden " +
                 "firlatilmayi engeller.")]
        public float LaunchRetriggerDelay = 0.35f;

        [Header("Merdiven (func_ladder)")]
        [Tooltip("Merdiven mekanigi acik mi?")]
        public bool EnableLadders = true;

        [Tooltip("Merdivende maksimum tirmanma hizi (Source MAX_CLIMB_SPEED = 200).")]
        public float LadderClimbSpeed = 200f;

        [Tooltip("Merdivenden space ile itilip ayrilma hizi (Source = 270).")]
        public float LadderPushOffSpeed = 270f;

        [Tooltip("Yatay hiz bunun ustundeyken merdiven oyuncuyu YAKALAMAZ — hizli bir bhop " +
                 "kosusu merdivenin icinden gecip gider. 0 = her zaman yakala (Source davranisi).")]
        public float LadderMaxGrabSpeed = 0f;

        [Header("Tick")]
        [Tooltip("Sabit simulasyon frekansi. dt = 1 / Tickrate.")]
        public int Tickrate = 128;

        public float TickInterval => 1f / Mathf.Max(1, Tickrate);

        public Vector3 StandingHalfExtents => StandingHullSize * 0.5f;
        public Vector3 DuckedHalfExtents => DuckedHullSize * 0.5f;

        /// <summary>57 unit apex icin gereken impulse. Editor'de dogrulama amacli.</summary>
        public float ImpulseForHeight(float height) => Mathf.Sqrt(2f * Gravity * height);
    }
}
