using UnityEngine;
using UnityEngine.InputSystem;
using BhopGame.Movement;

namespace BhopGame.Player
{
    /// <summary>
    /// Oyuncunun ust duzey orkestrasyonu: girdi oku → movement'i ilerlet → kamerayi yerlestir.
    /// Ag katmani Faz 3'te bu sinifin uzerine gelecek (sahip olan client simule eder).
    /// </summary>
    [RequireComponent(typeof(SourcePlayerMovement))]
    [DisallowMultipleComponent]
    public class PlayerController : MonoBehaviour
    {
        [Header("Referanslar")]
        public SourcePlayerMovement Movement;
        public PlayerInputReader InputReader;
        public PlayerCamera View;

        [Header("Spawn")]
        [Tooltip("R tusuna basilinca donulecek nokta. Bos ise baslangic konumu.")]
        public Transform SpawnPoint;

        [Tooltip("Spawn'da hull'un zeminden bu kadar yukarida birakilmasi.")]
        public float SpawnLift = 2f;

        [Tooltip("SpawnPoint bos ise kullanilacak baslangic bakis acisi (derece).")]
        public float SpawnYaw;

        [Header("Dovus (opsiyonel)")]
        [Tooltip("Silah. Bos ise silahsiz (saf bhop) oynanir.")]
        public Weapons.DualRevolver Weapon;

        [Tooltip("Kapi/dugme kullanma. Bos ise E hicbir sey yapmaz.")]
        public PlayerInteractor Interactor;

        [Tooltip("Acikken R = sarjor doldur, kapaliyken R = spawn'a don.\n" +
                 "Silahli haritalarda (dust2, mirage) acik; bhop parkurlarinda kapali.")]
        public bool CombatMode;

        [Header("Girdi")]
        [Tooltip("Bu kapaliyken girdi okunmaz (menu, scoreboard, uzak oyuncu).")]
        public bool AcceptInput = true;

        /// <summary>
        /// Girdiyi <see cref="AcceptInput"/>'tan BAGIMSIZ olarak kesen ikinci kapi.
        /// Olunce <see cref="Weapons.PlayerDeathEffects"/> bunu kaldirir.
        ///
        /// Neden ayri bir bayrak: <c>AcceptInput</c>'i ESC menusu ve harita secimi
        /// de yaziyor. Olurken onu kapatip dirilirken eski degerini geri yazmak,
        /// arada ESC acilip kapanirsa oluyken hareket edilebilmesine yol aciyordu.
        /// </summary>
        [System.NonSerialized] public bool Frozen;

        Vector3 _spawnPosition;

        void Awake()
        {
            if (Movement == null) Movement = GetComponent<SourcePlayerMovement>();
            if (InputReader == null) InputReader = GetComponent<PlayerInputReader>();
            if (View == null) View = GetComponentInChildren<PlayerCamera>();
            if (Weapon == null) Weapon = GetComponent<Weapons.DualRevolver>();
            if (Interactor == null) Interactor = GetComponent<PlayerInteractor>();

            _spawnPosition = SpawnPoint != null ? SpawnPoint.position : transform.position;
            if (SpawnPoint != null) SpawnYaw = SpawnPoint.eulerAngles.y;
        }

        /// <summary>
        /// Spawn noktasini kod uzerinden belirler (harita gecisi, teleport, ag spawn'i).
        /// <see cref="Respawn"/> bundan sonra buraya doner.
        /// </summary>
        public void SetSpawn(Vector3 feet, float yaw)
        {
            SpawnPoint = null;
            _spawnPosition = feet;
            SpawnYaw = yaw;
            SpawnLift = 0f;
        }

        void Start()
        {
            Respawn();
        }

        void Update()
        {
            MoveInput input = MoveInput.None;

            if (AcceptInput && !Frozen && InputReader != null)
            {
                input = InputReader.Poll();

                var kb = Keyboard.current;
                if (kb != null)
                {
                    // R'nin iki isi var: silahli haritada sarjor doldurur (asagida,
                    // Weapon.Tick icinde), silahsiz parkurda spawn'a dondurur.
                    if (!CombatMode && kb.rKey.wasPressedThisFrame) Respawn();
                    // ESC artik PauseMenuUI'nin isi — imleci de o birakiyor.
                }

                if (Weapon != null && CombatMode)
                    Weapon.Tick(InputReader.FireLeftPressed, InputReader.FireRightPressed,
                                InputReader.ReloadPressed);

                if (Interactor != null) Interactor.Tick(InputReader.UsePressed);
            }
            else if (InputReader != null)
            {
                input.Yaw = InputReader.Yaw;
                input.Pitch = InputReader.Pitch;
            }

            if (Movement != null) Movement.AdvanceTime(input, Time.deltaTime);
            if (View != null) View.SetLook(input.Yaw, input.Pitch);
        }

        /// <summary>Spawn noktasina don, run'i sifirla.</summary>
        public void Respawn()
        {
            Vector3 pos = (SpawnPoint != null ? SpawnPoint.position : _spawnPosition) + Vector3.up * SpawnLift;
            if (Movement != null) Movement.Teleport(pos, true);
            if (InputReader != null)
                InputReader.SetLook(SpawnPoint != null ? SpawnPoint.eulerAngles.y : SpawnYaw, 0f);
        }
    }
}
