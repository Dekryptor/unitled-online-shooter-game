using UnityEngine;
using BhopGame.Movement;

namespace BhopGame.Player
{
    /// <summary>
    /// Oyuncunun haritada sikismasini/dusmesini yakalar ve son checkpoint'e geri gonderir.
    ///
    /// Iki ayri kural var:
    ///  1) DUNYADAN DUSME — konum harita sinirinin altina inerse aninda geri gonder.
    ///  2) SIKISMA — oyuncu son checkpoint'in cok altinda, yerde ve YAVAS ise
    ///     (yani parkurda ilerlemiyor, cukurdan cikamiyor) kisa bir bekleme sonrasi
    ///     geri gonder. Hizli inen biri parkur asagi gidiyor olabilir; hiz kosulu
    ///     sayesinde ona dokunulmaz.
    /// </summary>
    [RequireComponent(typeof(SourcePlayerMovement))]
    [DisallowMultipleComponent]
    public class PlayerRespawnGuard : MonoBehaviour
    {
        [Header("Referanslar")]
        public SourcePlayerMovement Movement;
        public PlayerCheckpoints Checkpoints;
        public PlayerController Controller;

        [Header("Dunyadan dusme")]
        [Tooltip("Bu Y degerinin altina inen oyuncu aninda geri gonderilir. " +
                 "MapFlowController harita sinirlarindan hesaplayip yaziyor.")]
        public float KillY = -100000f;

        [Header("Sikisma")]
        [Tooltip("Sikisma kontrolu acik mi?")]
        public bool DetectStuck = true;

        [Tooltip("Son checkpoint'ten bu kadar asagidaysa dusmus sayilir (unit).")]
        public float FallDepth = 192f;

        [Tooltip("Sikismis sayilmak icin gereken en yuksek yatay hiz (u/s).")]
        public float StuckSpeed = 60f;

        [Tooltip("Bu kadar saniye boyunca asagida ve yavas kalirsa geri gonderilir.")]
        public float StuckSeconds = 1.2f;

        [Header("Durum (salt okunur)")]
        [SerializeField] float _stuckTimer;
        [SerializeField] int _respawnCount;

        public int RespawnCount { get { return _respawnCount; } }

        /// <summary>Otomatik respawn olunca tetiklenir (HUD dinler).</summary>
        public event System.Action<string> Respawned;

        void Awake()
        {
            if (Movement == null) Movement = GetComponent<SourcePlayerMovement>();
            if (Checkpoints == null) Checkpoints = GetComponent<PlayerCheckpoints>();
            if (Controller == null) Controller = GetComponent<PlayerController>();
        }

        void Update()
        {
            Tick(Time.deltaTime);
        }

        /// <summary>
        /// Dusme/sikisma kontrolu. Update bunu cagirir; testler ve ileride sunucu
        /// dogrulamasi frame dongusune bagli kalmadan dogrudan surebilir.
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (Movement == null) return;

            Vector3 pos = Movement.State.Position;

            // 1) Dunyanin altina dustu.
            if (pos.y < KillY)
            {
                _stuckTimer = 0f;
                DoRespawn("haritadan dustun — geri donduruldun");
                return;
            }

            if (!DetectStuck || Checkpoints == null || !Checkpoints.HasCheckpoint)
            {
                _stuckTimer = 0f;
                return;
            }

            // 2) Checkpoint'in cok altinda, yerde ve yavas → cikamiyor.
            bool belowCheckpoint = pos.y < Checkpoints.CheckpointPosition.y - FallDepth;
            bool idle = Movement.Grounded && Movement.HorizontalSpeed < StuckSpeed;

            if (belowCheckpoint && idle)
            {
                _stuckTimer += deltaTime;
                if (_stuckTimer >= StuckSeconds)
                {
                    _stuckTimer = 0f;
                    DoRespawn("takildin — son checkpoint'e donduruldun");
                }
            }
            else
            {
                _stuckTimer = 0f;
            }
        }

        /// <summary>Checkpoint varsa oraya, yoksa harita spawn'ina gonderir.</summary>
        public void DoRespawn(string message)
        {
            _respawnCount++;

            bool restored = Checkpoints != null && Checkpoints.Restore();
            if (!restored && Controller != null) Controller.Respawn();

            if (Respawned != null) Respawned(message);
        }
    }
}
