using UnityEngine;

namespace BhopGame.Movement
{
    /// <summary>
    /// Oyuncunun movement simulatoru. Sabit 128 Hz tick accumulator'i burada;
    /// gercek fizik <see cref="MovementTick"/> icinde.
    /// Transform ASLA donmez — sadece pozisyon yazilir.
    /// </summary>
    [RequireComponent(typeof(PlayerHull))]
    [DisallowMultipleComponent]
    public class SourcePlayerMovement : MonoBehaviour
    {
        [Header("Referanslar")]
        [Tooltip("Movement preset'i (Assets/BhopGame/Settings/Movement).")]
        public SourceMovementConfig Config;

        [Tooltip("Bos birakilirsa ayni GameObject'ten alinir.")]
        public PlayerHull Hull;

        [Header("Tick")]
        [Tooltip("Tek bir karede telafi edilebilecek maksimum tick sayisi (spiral of death korumasi).")]
        public int MaxCatchUpTicks = 16;

        [Tooltip("Transform bu mesafeden fazla disaridan tasindiysa teleport sayilir.")]
        public float ExternalMoveEpsilon = 0.05f;

        [Header("Durum (salt okunur, debug)")]
        [SerializeField] MoveState _state;

        float _accumulator;

        public MoveState State { get { return _state; } }
        public ref MoveState StateRef { get { return ref _state; } }

        /// <summary>Son AdvanceTime cagrisinda kac tick simule edildi.</summary>
        public int TicksLastFrame { get; private set; }

        /// <summary>
        /// Bu karede basamaklardan gelen TOPLAM anlik yukseklik degisimi.
        /// Kamera bunu okuyup gozu geriden takip ettirir; aksi halde merdiven
        /// cikisi 18 unit'lik ziplamalarla "isinlanma" gibi gorunur.
        /// Tek tick degil toplam: hizli kosarken bir karede birkac basamak cikilir.
        /// </summary>
        public float StepChangeLastFrame { get; private set; }

        /// <summary>
        /// Bu karede ziplandi mi. Kamera bunu okuyup kisa bir itme uyguluyor
        /// (<see cref="Player.PlayerCamera"/>). Basamak yumusatmasindan AYRI bir kanal:
        /// ziplamada dikey hareket gercek, geride birakilacak bir sey yok.
        /// </summary>
        public bool JumpedLastFrame { get; private set; }

        /// <summary>
        /// Bu karede yere inildiyse inis aninda ki dusey hiz (pozitif, u/s). Inmediyse 0.
        /// Kamera cokme miktarini bununla olcekliyor — yuksekten dusus daha sert.
        /// </summary>
        public float LandingImpactLastFrame { get; private set; }

        /// <summary>Yatay hiz (u/s) — HUD'un gosterdigi sayi.</summary>
        public float HorizontalSpeed { get { return _state.HorizontalSpeed; } }

        public bool Grounded { get { return _state.Grounded; } }

        /// <summary>
        /// Oyuncu isinlandiginda tetiklenir (spawn, checkpoint, BSPTeleport, rubber-band).
        /// Ag katmani bunu dinleyip uzak client'lara "arayi interpolate etme" der;
        /// aksi halde oyuncu haritanin bir ucundan digerine kayarak gidiyor gorunur.
        /// </summary>
        public event System.Action<Vector3> Teleported;

        /// <summary>Aktif goz yuksekligi (kamera bunu kullanir).</summary>
        public float EyeHeight
        {
            get
            {
                if (Config == null) return 64f;
                return _state.Ducking ? Config.DuckedEyeHeight : Config.EyeHeight;
            }
        }

        void Awake()
        {
            if (Hull == null) Hull = GetComponent<PlayerHull>();
            _state = MoveState.Spawn(transform.position);
            SyncHull();
        }

        void OnEnable()
        {
            _accumulator = 0f;
        }

        /// <summary>
        /// Movement preset'ini degistirir. Hull olculeri farkli olabilecegi icin
        /// collider da senkronlanir. Hiz ve konum korunur — degisim aninda hissedilir.
        /// </summary>
        public void ApplyPreset(SourceMovementConfig preset)
        {
            if (preset == null) return;
            Config = preset;
            SyncHull();
        }

        /// <summary>Oyuncuyu isinlar. Spawn, teleport ve rubber-band bunu kullanir.</summary>
        public void Teleport(Vector3 position, bool resetVelocity = true)
        {
            _state.Position = position;
            if (resetVelocity) _state.Velocity = Vector3.zero;
            _state.Grounded = false;
            _accumulator = 0f;
            transform.position = position;

            if (Teleported != null) Teleported(position);
        }

        /// <summary>
        /// Gecen sureyi sabit tick'lere boler ve simule eder.
        /// Ayni <paramref name="input"/> o karedeki tum tick'lere uygulanir (Source usercmd mantigi).
        /// </summary>
        public void AdvanceTime(MoveInput input, float deltaTime)
        {
            if (Config == null || Hull == null) { TicksLastFrame = 0; return; }

            AdoptExternalMove();

            float dt = Config.TickInterval;
            _accumulator += deltaTime;

            int ticks = 0;
            StepChangeLastFrame = 0f;
            JumpedLastFrame = false;
            LandingImpactLastFrame = 0f;
            while (_accumulator >= dt && ticks < MaxCatchUpTicks)
            {
                _accumulator -= dt;

                // Inisi yakalamak icin tick ONCESI durumu sakla: CategorizePosition
                // tick sonunda Grounded'i true yapip Velocity.y'yi sifirliyor, yani
                // carpma hizi tick'ten SONRA okunamaz.
                bool wasAirborne = !_state.Grounded;
                float fallSpeed = -_state.Velocity.y;

                SimulateSingleTick(input, dt);

                StepChangeLastFrame += _state.LastStepChange;
                if (_state.JumpedThisTick) JumpedLastFrame = true;
                if (wasAirborne && _state.Grounded && !_state.JumpedThisTick && fallSpeed > 0f)
                    LandingImpactLastFrame = Mathf.Max(LandingImpactLastFrame, fallSpeed);

                ticks++;
            }

            // Cok geride kaldiysak birikeni at, yoksa spiral of death.
            if (_accumulator > dt * MaxCatchUpTicks) _accumulator = 0f;

            TicksLastFrame = ticks;
            transform.position = _state.Position;
        }

        /// <summary>Tek bir tick — test runner ve server dogrulamasi dogrudan bunu cagirir.</summary>
        public void SimulateSingleTick(MoveInput input, float dt)
        {
            bool wasDucking = _state.Ducking;
            MovementTick.Simulate(ref _state, input, Config, Hull, dt, Hull, Hull);
            if (wasDucking != _state.Ducking) SyncHull();
        }

        /// <summary>
        /// Transform bizim disimizda tasindiysa (BSPTeleport, editor surukleme, ileride
        /// sunucu rubber-band'i) state'i ona uydurur. Aksi halde bir sonraki tick
        /// oyuncuyu eski yerine geri isinlar ve teleport hicbir sey yapmamis gorunur.
        /// </summary>
        void AdoptExternalMove()
        {
            Vector3 current = transform.position;
            if ((current - _state.Position).sqrMagnitude <= ExternalMoveEpsilon * ExternalMoveEpsilon)
                return;

            _state.Position = current;
            _state.Grounded = false;
            _state.OnLadder = false;
            _accumulator = 0f;

            // Hull ASLA donmemeli — teleport hedefinin rotasyonunu geri al.
            if (transform.rotation != Quaternion.identity)
                transform.rotation = Quaternion.identity;

            if (Teleported != null) Teleported(current);
        }

        void SyncHull()
        {
            if (Hull == null || Config == null) return;
            Hull.SetHalfExtents(_state.Ducking ? Config.DuckedHalfExtents : Config.StandingHalfExtents);
        }
    }
}
