using UnityEngine;
using UnityEngine.InputSystem;
using BhopGame.Movement;
using BhopGame.Weapons;

namespace BhopGame.Player
{
    /// <summary>
    /// **T tusu — sikismadan kurtulma.**
    ///
    /// dust2 ve mirage'da oyuncu bazi kose/geometri arasina sikisabiliyor.
    /// Bu bilesen T'ye basildiginda oyuncuyu haritadaki bir spawn noktasina geri koyar.
    ///
    /// Iki yol var ve hangisinin gecerli oldugu <see cref="PlayerHealth"/>'in varligindan
    /// anlasiliyor:
    ///  - **Agda** (NetworkPlayer variant'i): sunucudan istenir. Konum yetkisi sunucuda
    ///    kalsin diye client kendi kendine isinlanmaz.
    ///  - **Tek basina Play** (temel Player.prefab, ag yok): ayni is yerelde yapilir.
    ///
    /// Bilerek **olum sayilmiyor** — sikisma zaten can sikici, ustune skor cezasi
    /// vermek gereksiz. Spawn korumasi da yeniden baslamiyor, yani "T'ye basip
    /// dokunulmaz ol" gibi bir istismar yok.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerStuckRespawn : MonoBehaviour
    {
        [Tooltip("Sikismadan kurtulma tusu.")]
        public Key UnstuckKey = Key.T;

        [Tooltip("Iki kullanim arasinda en az kac saniye gecmeli (spam engeli).")]
        public float Cooldown = 1.5f;

        [Tooltip("Kapatilirsa tus dinlenmez.")]
        public bool AllowHotkey = true;

        public SourcePlayerMovement Movement;
        public PlayerInputReader InputReader;

        /// <summary>Kurtulma gerceklestiginde tetiklenir — HUD kisa bir mesaj gosterir.</summary>
        public event System.Action<string> Notified;

        float _nextAllowed;

        void Awake()
        {
            if (Movement == null) Movement = GetComponent<SourcePlayerMovement>();
            if (InputReader == null) InputReader = GetComponent<PlayerInputReader>();
        }

        void Update()
        {
            if (!AllowHotkey) return;

            var kb = Keyboard.current;
            if (kb == null || !kb[UnstuckKey].wasPressedThisFrame) return;
            if (Time.time < _nextAllowed) return;

            _nextAllowed = Time.time + Cooldown;
            Unstuck();
        }

        /// <summary>
        /// Tus dinlemeden dogrudan cagrilabilir (testler ve menu icin).
        /// Basarili olduysa true doner.
        /// </summary>
        public bool Unstuck()
        {
            var health = GetComponent<PlayerHealth>();

            // Agda: sunucudan iste. Yaniti TargetRespawn getirir.
            if (health != null && health.isClient && health.isOwned)
            {
                health.CmdRequestUnstuck();
                Raise("sikismadan kurtulma istendi");
                return true;
            }

            // Tek basina: ayni isi yerelde yap.
            return LocalUnstuck();
        }

        bool LocalUnstuck()
        {
            if (Movement == null) return false;

            var spawns = PlayerSpawnService.FindSpawns(gameObject.scene);
            if (spawns == null || spawns.Length == 0)
            {
                Raise("kurtulma basarisiz: haritada spawn noktasi yok");
                return false;
            }

            var pick = spawns[Random.Range(0, spawns.Length)];
            if (pick == null) return false;

            Vector3 feet = pick.transform.position;
            float yaw = pick.transform.eulerAngles.y;

            // Spawn noktasi havada birakilmis olabilir — zemine oturt.
            // (GoldSrc spawn entity'leri hull MERKEZINDE durur, ayak hizasinda degil.)
            var hull = GetComponent<PlayerHull>();
            if (hull != null && Movement.Config != null)
                feet = PlayerSpawnService.SnapToGround(hull, feet, Movement.Config.StandingHalfExtents,
                                                       128f, Movement.Config.GroundNormalThreshold);

            Movement.Teleport(feet, true);
            if (InputReader != null) InputReader.SetLook(yaw, 0f);

            Raise("sikismadan kurtuldun");
            return true;
        }

        void Raise(string message)
        {
            if (Notified != null) Notified(message);
        }
    }
}
