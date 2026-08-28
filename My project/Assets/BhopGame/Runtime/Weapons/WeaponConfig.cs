using UnityEngine;

namespace BhopGame.Weapons
{
    /// <summary>
    /// Silahin tum sayilari. Asset olarak durur ki Inspector'dan kod yazmadan
    /// ayarlanabilsin: Assets/BhopGame/Settings/Weapons/Revolver.asset
    /// </summary>
    [CreateAssetMenu(fileName = "WeaponConfig", menuName = "Bhop/Weapon Config", order = 1)]
    public class WeaponConfig : ScriptableObject
    {
        [Header("Kimlik")]
        public string DisplayName = "Revolver";

        [Header("Hasar")]
        [Tooltip("Govdeye isabet hasari.")]
        public float BodyDamage = 25f;

        [Tooltip("Kafaya isabet hasari.")]
        public float HeadDamage = 50f;

        [Tooltip("Menzil (unit). Bu mesafenin otesi vurulmaz.")]
        public float Range = 8192f;

        [Header("Ates")]
        [Tooltip("Iki atis arasi en kisa sure (sn). 0.35 = saniyede ~3 atis, agir tabanca hissi.")]
        public float FireInterval = 0.35f;

        [Tooltip("Toplam mermi (iki revolver birlikte). Her elde bunun yarisi durur.\n" +
                 "Modelin silindirinde 5 hazne var, bu yuzden 5+5 = 10.")]
        public int MagazineSize = 10;

        [Tooltip("Doldurma suresi (sn). Animasyon bu sureye sigdirilir.")]
        public float ReloadTime = 2.6f;

        [Header("Yayilim (spread) — derece")]
        [Tooltip("Comelip HAREKETSIZ durunca yayilim. 0 = tam isabet (kullanicinin istegi).")]
        public float CrouchedStillSpread = 0f;

        [Tooltip("Ayakta hareketsiz durunca yayilim.")]
        public float StandingStillSpread = 0.4f;

        [Tooltip("Kosarken yayilim.")]
        public float RunningSpread = 1.6f;

        [Tooltip("Havadayken (bhop) yayilim. 'Seksin ama cok sekmesin' — bu deger onu belirler.")]
        public float AirborneSpread = 2.8f;

        [Tooltip("Yayilimin hiza gore doygunlastigi hiz (u/s). Bunun ustunde artmaz — " +
                 "yoksa 1000 u/s'lik bir bhop kosusunda silah kullanilamaz olurdu.")]
        public float SpreadSaturationSpeed = 400f;

        [Tooltip("Her atistan sonra yayilima eklenen ceza (derece), zamanla soner.")]
        public float SpreadPerShot = 0.5f;

        [Tooltip("Atis cezasinin sonme hizi (derece/sn).")]
        public float SpreadRecovery = 3f;

        [Tooltip("Yayilim tavani (derece).")]
        public float MaxSpread = 6f;

        [Header("Geri tepme (recoil)")]
        [Tooltip("Her atista kameranin yukari kalkma acisi (derece).")]
        public float RecoilPitch = 2.2f;

        [Tooltip("Yatay geri tepme (derece, +/- rastgele).")]
        public float RecoilYaw = 0.5f;

        [Tooltip("Geri tepmenin geri oturma hizi (derece/sn).")]
        public float RecoilRecovery = 14f;

        [Header("Ekran sarsintisi")]
        public float ShakeAmplitude = 1.4f;
        public float ShakeDuration = 0.12f;

        [Header("Mermi izi")]
        [Tooltip("ULTRAKILL'deki agir tabanca gibi: sari, ince, hizli sonen bir isin. " +
                 "**HDR**: 1'in ustundeki degerler bloom'a takilir ve iz gercekten parlar. " +
                 "Bloom esigi 0,75, renk derecelendirme HDR — bu yuzden 6x'e kadar cikilabiliyor.")]
        [ColorUsage(true, true)]
        public Color TracerColor = new Color(6.5f, 4.6f, 1.1f, 1f);

        public float TracerWidth = 1.4f;
        public float TracerLifetime = 0.10f;

        /// <summary>Her elde kac mermi.</summary>
        public int PerHand { get { return Mathf.Max(1, MagazineSize / 2); } }
    }
}
