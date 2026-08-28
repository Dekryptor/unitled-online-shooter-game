using UnityEngine;
using Mirror;
using CS16Importer;
using BhopGame.Player;

namespace BhopGame.Weapons
{
    /// <summary>
    /// Oyuncunun cani, olumu ve yeniden dogusu. **Sunucu yetkilidir**: hasar da olum de
    /// yeniden dogus noktasi da sunucuda karara baglanir, sonra herkese bildirilir.
    /// Aksi halde her client kendi canini istedigi gibi yazabilirdi.
    ///
    /// Kullanicinin istekleri burada:
    /// - 100 can
    /// - olunce **rastgele** bir spawn noktasinda dogus
    /// - 5 saniye **spawn korumasi** (o sure boyunca hasar almaz)
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerHealth : NetworkBehaviour, IDamageable
    {
        /// <summary><see cref="IDamageable"/> — silah kime vurdugunu bilmek zorunda kalmasin.</summary>
        bool IDamageable.IsDead { get { return Dead; } }

        /// <summary><see cref="IDamageable"/>. Hasar YALNIZCA sunucuda uygulanir.</summary>
        void IDamageable.TakeDamage(float amount, PlayerHealth attacker)
        {
            if (isServer) ServerTakeDamage(amount, attacker);
        }

        [Header("Ayarlar")]
        [Tooltip("Baslangic ve maksimum can.")]
        public float MaxHealth = 100f;

        [Tooltip("Dogduktan sonra kac saniye hasar almaz.")]
        public float SpawnProtectionSeconds = 5f;

        [Tooltip("Olduktan kac saniye sonra yeniden dogar.")]
        public float RespawnDelay = 2f;

        [Header("Can yenilenmesi")]
        [Tooltip("Son hasardan kac saniye sonra can dolmaya baslar. 0 = beklemeden.")]
        public float RegenDelaySeconds = 5f;

        [Tooltip("Saniyede kac can dolar. 0 = yenilenme kapali.")]
        public float RegenPerSecond = 10f;

        /// <summary>
        /// HUD bunu okuyup can barini yenilenirken farkli renkte akitir.
        /// **SyncVar degil**: sunucu bunu ayrica yollamaz, client can DEGERININ
        /// artmasindan anlar (asagidaki hook). Saniyede onlarca kez degisen bir
        /// bool'u aga koymak bosuna trafik olurdu.
        /// </summary>
        public bool Regenerating { get; private set; }

        float _regenVisibleUntil;

        [Header("Durum (salt okunur)")]
        [SyncVar(hook = nameof(OnHealthChanged))]
        public float Health = 100f;

        /// <summary>
        /// Olu mu. **Hook'lu**: client'lar olum/dirilis anini buradan ogreniyor —
        /// <see cref="PlayerDeathEffects"/> kamerayi savurmak ve silahlari dusurmek
        /// icin bu iki olaya baglaniyor. SyncVar'in kendisi zaten replike oluyordu,
        /// eksik olan tek sey ANIN bildirilmesiydi.
        /// </summary>
        [SyncVar(hook = nameof(OnDeadChanged))] public bool Dead;

        /// <summary>Bu oyuncu oldu (her client'ta tetiklenir).</summary>
        public event System.Action Died;

        /// <summary>Bu oyuncu yeniden dogdu (her client'ta tetiklenir).</summary>
        public event System.Action Respawned;

        [SyncVar(hook = nameof(OnProtectionChanged))]
        public bool Protected;

        [Tooltip("Kac kisi oldurdu — skor tablosu bunu gosterir.")]
        [SyncVar] public int Kills;

        [SyncVar] public int Deaths;

        /// <summary>Can degisince tetiklenir (HUD).</summary>
        public event System.Action<float, float> HealthChanged;

        /// <summary>Spawn korumasi acilip kapaninca tetiklenir (gorsel parlama).</summary>
        public event System.Action<bool> ProtectionChanged;

        double _protectionUntil;
        double _respawnAt;
        double _regenAt;

        public float Normalized { get { return MaxHealth <= 0f ? 0f : Mathf.Clamp01(Health / MaxHealth); } }

        public override void OnStartServer()
        {
            Health = MaxHealth;
            Dead = false;
            BeginProtection();
        }

        void Update()
        {
            if (!isServer) return;

            if (Protected && NetworkTime.time >= _protectionUntil) Protected = false;
            if (Dead && NetworkTime.time >= _respawnAt) ServerRespawn();

            ServerRegenTick();
        }

        /// <summary>
        /// Yavas can yenilenmesi. Son hasardan <see cref="RegenDelaySeconds"/> saniye
        /// gecmeden baslamaz; boylece catisma sirasinda degil, catismadan SONRA dolar.
        /// Yalnizca sunucuda hesaplanir, <see cref="Health"/> SyncVar'i ile dagilir.
        /// </summary>
        [Server]
        void ServerRegenTick()
        {
            bool active = !Dead && RegenPerSecond > 0f && Health < MaxHealth
                          && NetworkTime.time >= _regenAt;
            if (!active) return;

            Health = Mathf.Min(MaxHealth, Health + RegenPerSecond * Time.deltaTime);
        }

        // ------------------------------------------------------------------ hasar

        /// <summary>
        /// Hasar uygular. YALNIZCA sunucuda calisir. <paramref name="attacker"/>
        /// kill sayaci icin gerekli; kendini vurmak sayilmaz.
        /// </summary>
        [Server]
        public void ServerTakeDamage(float amount, PlayerHealth attacker)
        {
            if (Dead || Protected || amount <= 0f) return;

            Health = Mathf.Max(0f, Health - amount);
            _regenAt = NetworkTime.time + RegenDelaySeconds;   // catisma sirasinda dolmasin

            // Herkes vurusu GORSUN: gövde kisa sureligine kizarir.
            RpcDamaged(amount, Health <= 0f);

            if (Health > 0f) return;

            Dead = true;
            Deaths++;
            _respawnAt = NetworkTime.time + RespawnDelay;

            if (attacker != null && attacker != this) attacker.Kills++;

            // Kill feed'i SyncVar deltasindan TAHMIN etmek yerine sunucu acikca bildirir.
            // Tahmin yontemi ayni pakette iki olum gelirse katil/kurban eslesmesini
            // ters dusurebiliyordu; bu satir o pencereyi tamamen kapatiyor.
            RpcKilled(attacker != null ? attacker.GetComponent<Net.NetworkPlayer>() : null,
                      GetComponent<Net.NetworkPlayer>());
        }

        // ------------------------------------------------------------------ dogus

        /// <summary>
        /// **T tusu** — oyuncu geometriye sikistiysa kendini yeniden dogurur.
        /// dust2 ve mirage'da bazi kosede sikisma yasandigi icin eklendi.
        /// Olum SAYILMAZ (Deaths artmaz): sikisma zaten yeterince can sikici,
        /// ustune ceza vermek gereksiz. Kotuye kullanim riski dusuk cunku
        /// spawn koruması yeniden baslamaz — sadece konum sifirlanir.
        /// </summary>
        [Command]
        public void CmdRequestUnstuck()
        {
            if (Dead) return;                       // zaten olduysek normal dogus yolu var

            Vector3 feet;
            float yaw;
            if (!TryPickRandomSpawn(out feet, out yaw)) return;

            TargetRespawn(connectionToClient, feet, yaw);
        }

        [Server]
        void ServerRespawn()
        {
            Vector3 feet;
            float yaw;
            if (!TryPickRandomSpawn(out feet, out yaw)) return;

            Health = MaxHealth;
            Dead = false;
            BeginProtection();

            TargetRespawn(connectionToClient, feet, yaw);
        }

        [Server]
        void BeginProtection()
        {
            Protected = SpawnProtectionSeconds > 0f;
            _protectionUntil = NetworkTime.time + SpawnProtectionSeconds;
        }

        /// <summary>
        /// Sunucu nereye dogacagimizi soyler. Isinlanmayi SAHIBI yapar: hareket
        /// simulasyonu onda, pozisyonu disaridan yazmak titremeye yol acardi.
        /// </summary>
        [TargetRpc]
        void TargetRespawn(NetworkConnectionToClient target, Vector3 feet, float yaw)
        {
            var np = GetComponent<Net.NetworkPlayer>();
            if (np != null && np.Movement != null) np.Movement.Teleport(feet, true);
            if (np != null && np.InputReader != null) np.InputReader.SetLook(yaw, 0f);
        }

        /// <summary>Haritadaki tum spawn noktalarindan rastgele biri.</summary>
        static bool TryPickRandomSpawn(out Vector3 feet, out float yaw)
        {
            feet = Vector3.zero;
            yaw = 0f;

            // Deathmatch'te saf rastgele dogus spawn kill uretiyor: oyuncu bir rakibin
            // dibine dogabiliyor. FFA cozumu ilk dogusta zaten var, yeniden dogusta da
            // ayni dagitimi kullaniyoruz — en yakin rakibi en uzak olan nokta secilir.
            var flow = Maps.MapFlowController.Instance;
            var map = flow != null ? flow.CurrentMap : null;
            if (map != null && map.IsDeathmatch &&
                Player.PlayerSpawnService.ResolveFreeForAll(
                    map, UnityEngine.SceneManagement.SceneManager.GetActiveScene(), 0,
                    Player.PlayerSpawnService.OccupiedPositions(), out feet, out yaw))
                return true;

            var spawns = Object.FindObjectsByType<BSPSpawnPoint>(FindObjectsInactive.Include,
                                                                 FindObjectsSortMode.None);
            if (spawns == null || spawns.Length == 0) return false;

            var pick = spawns[Random.Range(0, spawns.Length)];
            if (pick == null) return false;

            feet = pick.transform.position;
            yaw = pick.transform.eulerAngles.y;
            return true;
        }

        // ------------------------------------------------------------------ hasar geri bildirimi

        /// <summary>
        /// Yerel oyuncu hasar aldiginda tetiklenir — ekran kizarmasi icin.
        /// Parametre: alinan hasar.
        /// </summary>
        public event System.Action<float> Damaged;

        /// <summary>
        /// Vurusu HERKESE bildirir. Iki islevi var:
        ///  - vurulanin govdesi kisa sureligine kizarir, diger oyuncular isabeti gorur
        ///  - vurulan kisinin kendi ekrani kararir/kizarir
        /// SyncVar hook'u yerine Rpc: ust uste ayni hasar gelirse hook tetiklenmez
        /// (deger degismemis sayilir) ve vurus gozden kacardi.
        /// </summary>
        [ClientRpc]
        void RpcDamaged(float amount, bool fatal)
        {
            var appearance = GetComponent<Player.PlayerAppearance>();
            if (appearance != null) appearance.FlashDamage(fatal ? 1f : 0.75f);

            if (isOwned && Damaged != null) Damaged(amount);
        }

        /// <summary>
        /// Oldurmeyi herkese bildirir — kill feed bunu dinliyor.
        /// <see cref="Net.KillFeed.Report"/> ilk cagrida SyncVar izlemeyi kendiliginden
        /// kapatiyor, yani ayni olum icin iki satir yazilmaz.
        /// </summary>
        [ClientRpc]
        void RpcKilled(Net.NetworkPlayer killer, Net.NetworkPlayer victim)
        {
            Net.KillFeed.Report(killer, victim);
        }

        // ------------------------------------------------------------------ hook'lar

        void OnHealthChanged(float oldValue, float newValue)
        {
            // Can ARTIYORSA yenileniyoruz. Sunucudan ayrica bayrak yollamaya gerek yok.
            // Kisa bir pencere tutuluyor cunku SyncVar guncellemeleri arasinda bosluk var.
            if (newValue > oldValue) _regenVisibleUntil = Time.time + 0.35f;
            Regenerating = Time.time < _regenVisibleUntil && newValue < MaxHealth;

            if (HealthChanged != null) HealthChanged(newValue, MaxHealth);
        }

        void OnDeadChanged(bool oldValue, bool newValue)
        {
            if (oldValue == newValue) return;

            if (newValue) { if (Died != null) Died(); }
            else { if (Respawned != null) Respawned(); }
        }

        void OnProtectionChanged(bool oldValue, bool newValue)
        {
            if (ProtectionChanged != null) ProtectionChanged(newValue);
        }
    }
}
