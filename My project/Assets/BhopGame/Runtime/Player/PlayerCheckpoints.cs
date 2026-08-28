using UnityEngine;
using UnityEngine.InputSystem;
using BhopGame.Movement;

namespace BhopGame.Player
{
    /// <summary>
    /// Bhop pratik sunucularindaki checkpoint mantigi.
    ///
    /// Otomatik kayit kurali onemli: checkpoint SADECE oyuncu parkurda KOSARKEN
    /// (yere degen, yeterince hizli ve son checkpoint'ten cok asagida olmayan)
    /// alinir. Bir cukura dusup takildiginda hizi dustugu ve konumu asagida oldugu
    /// icin oraya checkpoint YAZILMAZ — yoksa <see cref="PlayerRespawnGuard"/>
    /// oyuncuyu tam da kurtarmaya calistigi cukura geri gonderirdi.
    /// </summary>
    [RequireComponent(typeof(SourcePlayerMovement))]
    [DisallowMultipleComponent]
    public class PlayerCheckpoints : MonoBehaviour
    {
        [Header("Referanslar")]
        public SourcePlayerMovement Movement;
        public PlayerInputReader InputReader;

        [Header("Otomatik kayit")]
        [Tooltip("Kosarken otomatik checkpoint alinsin mi?")]
        public bool AutoRecord = true;

        [Tooltip("Otomatik kayit icin gereken en dusuk yatay hiz (u/s). " +
                 "Bu esik sayesinde cukurda takilip yavaslayan oyuncuya checkpoint yazilmaz.")]
        public float MinRecordSpeed = 150f;

        [Tooltip("Iki checkpoint arasindaki en kisa yatay mesafe (unit).")]
        public float MinRecordDistance = 128f;

        [Tooltip("Yeni nokta son checkpoint'ten bu kadar asagidaysa kaydedilmez (unit). " +
                 "Parkurdan dusup asagiya inmeyi checkpoint saymamak icin.")]
        public float MaxRecordDrop = 128f;

        [Header("Kisayollar")]
        [Tooltip("Elle checkpoint kaydet.")]
        public Key SaveKey = Key.C;

        [Tooltip("Son checkpoint'e don.")]
        public Key LoadKey = Key.V;

        [Tooltip("Checkpoint'leri sil, harita spawn'ina don.")]
        public Key ResetKey = Key.B;

        public bool AllowHotkeys = true;

        [Header("Durum (salt okunur)")]
        [SerializeField] bool _hasCheckpoint;
        [SerializeField] Vector3 _position;
        [SerializeField] float _yaw;
        [SerializeField] int _recordCount;

        public bool HasCheckpoint { get { return _hasCheckpoint; } }
        public Vector3 CheckpointPosition { get { return _position; } }
        public float CheckpointYaw { get { return _yaw; } }
        public int RecordCount { get { return _recordCount; } }

        /// <summary>Checkpoint alindiginda / kullanildiginda tetiklenir (HUD dinler).</summary>
        public event System.Action<string> Notified;

        void Awake()
        {
            if (Movement == null) Movement = GetComponent<SourcePlayerMovement>();
            if (InputReader == null) InputReader = GetComponent<PlayerInputReader>();
        }

        void Update()
        {
            Tick();
            if (!AllowHotkeys) return;

            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb[SaveKey].wasPressedThisFrame) SaveManual();
            else if (kb[LoadKey].wasPressedThisFrame) Restore("checkpoint'e donuldu");
            else if (kb[ResetKey].wasPressedThisFrame) Clear();
        }

        /// <summary>
        /// Otomatik kayit adimi. Update bunu cagirir; testler ve ileride sunucu
        /// dogrulamasi frame dongusune bagli kalmadan dogrudan surebilir.
        /// </summary>
        public void Tick()
        {
            if (AutoRecord) TryAutoRecord();
        }

        void TryAutoRecord()
        {
            if (Movement == null || !Movement.Grounded) return;
            if (Movement.HorizontalSpeed < MinRecordSpeed) return;

            Vector3 pos = Movement.State.Position;

            if (_hasCheckpoint)
            {
                // Son checkpoint'ten belirgin sekilde asagidaysak burasi guvenli degil.
                if (pos.y < _position.y - MaxRecordDrop) return;

                Vector2 a = new Vector2(pos.x, pos.z);
                Vector2 b = new Vector2(_position.x, _position.z);
                if (Vector2.Distance(a, b) < MinRecordDistance) return;
            }

            Record(pos, InputReader != null ? InputReader.Yaw : 0f);
        }

        void Record(Vector3 position, float yaw)
        {
            _position = position;
            _yaw = yaw;
            _hasCheckpoint = true;
            _recordCount++;
        }

        /// <summary>Elle checkpoint kaydeder (hiz/mesafe kosulu aranmaz).</summary>
        public void SaveManual()
        {
            if (Movement == null) return;
            Record(Movement.State.Position, InputReader != null ? InputReader.Yaw : 0f);
            Notify("checkpoint kaydedildi");
        }

        /// <summary>
        /// Son checkpoint'e isinlar. Checkpoint yoksa false doner —
        /// cagiran taraf (respawn guard) o zaman harita spawn'ina gonderir.
        /// </summary>
        public bool Restore(string message = null)
        {
            if (!_hasCheckpoint || Movement == null) return false;

            Movement.Teleport(_position, true);
            if (InputReader != null) InputReader.SetLook(_yaw, 0f);
            if (!string.IsNullOrEmpty(message)) Notify(message);
            return true;
        }

        /// <summary>Checkpoint'leri siler ve oyuncuyu harita spawn'ina gonderir.</summary>
        public void Clear()
        {
            _hasCheckpoint = false;
            _recordCount = 0;

            var controller = GetComponent<PlayerController>();
            if (controller != null) controller.Respawn();
            Notify("checkpoint'ler silindi");
        }

        void Notify(string message)
        {
            if (Notified != null) Notified(message);
        }
    }
}
