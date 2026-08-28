using UnityEngine;
using UnityEngine.SceneManagement;
using Mirror;
using BhopGame.Maps;
using BhopGame.Player;

namespace BhopGame.Net
{
    /// <summary>
    /// Oyunun Mirror NetworkManager'i.
    ///
    /// Iki isi var:
    ///  1) Ag ayarlarini spec §4.2'ye gore kurar (60 Hz gonderim, ~100 ms interpolation
    ///     tamponu) — client-auth modelin gerektirdigi degerler.
    ///  2) Oyuncuyu SUNUCUDA dogru spawn noktasina koyar. Spawn cozumu
    ///     <see cref="PlayerSpawnService"/> ile tek oyunculudakiyle AYNI koddur;
    ///     boylece tek basina oynarken gordugun spawn ile online'daki ayni olur.
    /// </summary>
    public class BhopNetworkManager : NetworkManager
    {
        public enum TransportMode
        {
            /// <summary>Steam varsa Steam, yoksa IP.</summary>
            Auto,
            Steam,
            Direct
        }

        [Header("Transport")]
        [Tooltip("Steam uzerinden oynamak icin FizzySteamworks; IP/LAN icin KCP.")]
        public TransportMode PreferredTransport = TransportMode.Auto;

        [Tooltip("FizzySteamworks bileseni.")]
        public Transport SteamTransport;

        [Tooltip("KcpTransport bileseni — Steam yoksa ve otomatik testlerde kullanilir.")]
        public Transport DirectTransport;

        /// <summary>Secilen transport'un adi (denetim ciktisi icin).</summary>
        public static string ActiveTransportName { get; private set; }

        /// <summary>
        /// Steam'e HIC dokunmadan IP transport'u kullan. <see cref="LanSession"/>
        /// bunu prefab olusturulmadan once yaziyor: ayni Steam hesabiyla iki client
        /// acilamadigi icin ayni PC'de iki editorle test yalnizca boyle mumkun.
        /// </summary>
        public static bool ForceDirectTransport;

        /// <summary>
        /// Transport'u yeniden secer. NetworkManager DontDestroyOnLoad oldugu icin
        /// Awake bir kez calisir; menuye donup bu sefer LAN ile kurmak istedigimizde
        /// secimin tekrarlanmasi gerekiyor. Ag ayaktayken hicbir sey yapmaz —
        /// calisan bir baglantinin transport'unu degistirmek onu koparir.
        /// </summary>
        public void ReselectTransport()
        {
            if (NetworkActive) return;
            SelectTransport();
        }

        [Header("Bhop ayarlari")]
        [Tooltip("Saniyede kac durum paketi (spec §4.2: 30-60).")]
        [Range(10, 128)] public int StateSendRate = 60;

        [Tooltip("Uzak oyuncularin geriden oynatildigi tampon (ms). " +
                 "Dusuk = daha az gecikme, cok dusuk = titreme.")]
        public float InterpolationBufferMs = 100f;

        [Tooltip("Oyuncu spawn'inda hull'un zemine oturtulacagi maksimum mesafe. " +
                 "0 ise haritanin kendi degeri kullanilir.")]
        public float SnapToGroundOverride;

        [Tooltip("Oyuncularin birbirinden ayirt edilmesi icin renk paleti.")]
        public BhopGame.Player.PlayerColorPalette ColorPalette;

        /// <summary>Baglanti → slot. Slot hem rengi hem hangi base'de doğacagini belirler.</summary>
        readonly System.Collections.Generic.Dictionary<int, int> _slots =
            new System.Collections.Generic.Dictionary<int, int>();

        /// <summary>Tipi cozulmus singleton.</summary>
        public static BhopNetworkManager Bhop { get { return singleton as BhopNetworkManager; } }

        /// <summary>Ag katmani calisiyor mu? (host, client ya da sunucu)</summary>
        public static bool NetworkActive
        {
            get { return NetworkServer.active || NetworkClient.active; }
        }

        /// <summary>Oyuncuyu bu makine mi spawn ediyor? Ag acikken MapFlowController karismaz.</summary>
        public static bool OwnsPlayerSpawning { get { return NetworkActive; } }

        public override void Awake()
        {
            // Transport secimi base.Awake()'ten ONCE olmali — Mirror orada
            // Transport.active'i bu alandan okuyor.
            SelectTransport();
            base.Awake();
            ApplyBhopConfiguration();
        }

        /// <summary>
        /// Steam ile IP arasinda secim yapar ve kullanilmayan transport bilesenini
        /// kapatir (FizzySteamworks acikken Steam relay'i kurmaya calisir).
        /// Komut satirindan zorlanabilir: <c>-bhopTransport steam|direct</c> —
        /// otomatik ag testi bunu kullanip Steam'e hic dokunmuyor.
        /// </summary>
        void SelectTransport()
        {
            TransportMode mode = PreferredTransport;

            // MPPM sanal oyuncusu ve acikca istenen LAN oturumu Steam'i hic acmaz.
            if (ForceDirectTransport || MppmRole.IsVirtualPlayer) mode = TransportMode.Direct;

            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] != "-bhopTransport") continue;
                if (args[i + 1] == "steam") mode = TransportMode.Steam;
                else if (args[i + 1] == "direct") mode = TransportMode.Direct;
            }

            bool useSteam;
            if (mode == TransportMode.Direct) useSteam = false;
            else if (mode == TransportMode.Steam) useSteam = true;
            else useSteam = SteamRuntime.EnsureInitialized();     // Auto

            if (useSteam && SteamTransport == null)
            {
                Debug.LogWarning("[Net] Steam transport bileseni atanmamis — IP'ye dusuluyor.");
                useSteam = false;
            }
            if (!useSteam && DirectTransport == null && SteamTransport != null)
                useSteam = true;   // elimizde sadece Steam varsa onu kullan

            Transport chosen = useSteam ? SteamTransport : DirectTransport;
            Transport other  = useSteam ? DirectTransport : SteamTransport;

            if (chosen == null)
            {
                Debug.LogError("[Net] Hicbir transport atanmamis!");
                return;
            }

            if (other != null) other.enabled = false;
            chosen.enabled = true;
            transport = chosen;

            // MIRROR'IN OKUDUGU ALAN BU. `transport` yalnizca NetworkManager'in
            // kendi alani; Mirror her yerde statik `Transport.active`'i kullaniyor
            // ve onu SADECE `NetworkManager.Awake()` bir kez yaziyor.
            //
            // Awake'ten sonra yeniden secim yaptigimizda (LAN oturumu) bunu
            // yazmazsak alan ile gercek birbirinden ayrilir: log "KcpTransport"
            // der, `nm.transport` Kcp'yi gosterir, ama sunucu hala
            // FizzySteamworks uzerinden dinler. Olculdu — "Starting server
            // [SteamSockets]" satiri tam olarak buydu. Sessiz, cunku her iki
            // taraf da kendi icinde tutarli gorunuyor.
            Transport.active = chosen;

            ActiveTransportName = chosen.GetType().Name;

            Debug.Log("[Net] transport = " + ActiveTransportName +
                      (useSteam ? "  (Steam)" : "  (IP/LAN)"));
        }

        public override void OnValidate()
        {
            base.OnValidate();
            ApplyBhopConfiguration();
        }

        void ApplyBhopConfiguration()
        {
            sendRate = Mathf.Clamp(StateSendRate, 10, 128);

            // bufferTime = sendInterval * bufferTimeMultiplier  (NetworkClient)
            // Istedigimiz tamponu carpana cevir.
            float sendInterval = 1f / sendRate;
            double multiplier = (InterpolationBufferMs / 1000f) / sendInterval;
            snapshotSettings.bufferTimeMultiplier = System.Math.Max(2.0, multiplier);
        }

        // ------------------------------------------------------------------ cevrimdisi → ag gecisi

        public override void OnStartServer()
        {
            base.OnStartServer();
            ReleaseOfflinePlayer();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ReleaseOfflinePlayer();
        }

        /// <summary>
        /// Play'e basildiginda MapFlowController tek oyunculu bir oyuncu spawn ediyor.
        /// Host/client baslarken onu kaldiriyoruz — yoksa ekranda biri ag kimlikli,
        /// biri kimliksiz iki oyuncu olur ve iki kamera catisir.
        /// </summary>
        void ReleaseOfflinePlayer()
        {
            var flow = MapFlowController.Instance;
            if (flow != null) flow.ReleaseOfflinePlayer();
        }

        // ------------------------------------------------------------------ spawn

        public override void OnServerAddPlayer(NetworkConnectionToClient conn)
        {
            int slot = TakeSlot(conn.connectionId);

            Vector3 feet;
            float yaw;
            float snap;
            CS16Importer.BspTeam team;
            if (!ResolveSpawn(slot, out feet, out yaw, out snap, out team))
            {
                Debug.LogError("[Net] Spawn noktasi cozulemedi — oyuncu origin'e konuyor.");
                feet = Vector3.zero;
                yaw = 0f;
                snap = 0f;
                team = CS16Importer.BspTeam.None;
            }

            // Tek oyuncudakiyle AYNI yerlestirme (zemine oturtma dahil).
            GameObject go = PlayerSpawnService.Spawn(playerPrefab, feet, yaw, snap);
            if (go == null)
            {
                Debug.LogError("[Net] playerPrefab bos — oyuncu spawn edilemedi.");
                return;
            }

            var np = go.GetComponent<NetworkPlayer>();
            if (np != null)
            {
                // SyncVar'lar AddPlayerForConnection'dan ONCE yazilmali ki
                // ilk spawn paketiyle birlikte gitsinler.
                np.SpawnFeet = go.transform.position;
                np.SpawnYaw = yaw;
                np.PlayerSlot = slot;
                np.Team = team;
                np.ColorIndex = ColorPalette != null ? ColorPalette.Wrap(slot) : slot;
            }

            NetworkServer.AddPlayerForConnection(conn, go);

            Debug.Log(string.Format(
                "[Net] oyuncu slot={0} takim={1} renk={2} spawn={3} yaw={4:F0} (baglanti {5})",
                slot, team, np != null ? np.ColorIndex : -1,
                go.transform.position.ToString("F0"), yaw, conn.connectionId));
        }

        public override void OnServerDisconnect(NetworkConnectionToClient conn)
        {
            _slots.Remove(conn.connectionId);
            base.OnServerDisconnect(conn);
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            _slots.Clear();
        }

        /// <summary>
        /// Baglantiya kalici bir slot numarasi verir. <c>numPlayers</c> kullanamiyoruz:
        /// biri ayrilinca sayi geri duser ve yeni gelen, hâlâ oyunda olan birinin
        /// rengini/base'ini alir. Bunun yerine en kucuk BOS slot dagitiliyor.
        /// </summary>
        int TakeSlot(int connectionId)
        {
            int existing;
            if (_slots.TryGetValue(connectionId, out existing)) return existing;

            int slot = 0;
            while (_slots.ContainsValue(slot)) slot++;
            _slots[connectionId] = slot;
            return slot;
        }

        /// <summary>
        /// Aktif haritanin spawn noktasini cozer. Harita tanimi yoksa (dogrudan bir
        /// sahnede test ediliyorsa) sahnedeki ilk BSP spawn noktasina duser.
        /// </summary>
        public bool ResolveSpawn(int slot, out Vector3 feet, out float yaw, out float snapToGround,
                                 out CS16Importer.BspTeam team)
        {
            feet = Vector3.zero;
            yaw = 0f;
            team = CS16Importer.BspTeam.None;
            snapToGround = SnapToGroundOverride;

            Scene scene = SceneManager.GetActiveScene();
            var flow = MapFlowController.Instance;
            MapDefinition map = flow != null ? flow.CurrentMap : null;

            if (map != null)
            {
                if (snapToGround <= 0f) snapToGround = map.SnapToGroundDistance;
                if (PlayerSpawnService.ResolveForSlot(map, scene, slot, out feet, out yaw, out team))
                    return true;
            }

            var spawns = PlayerSpawnService.FindSpawns(scene);
            if (spawns != null && spawns.Length > 0)
            {
                feet = spawns[0].transform.position;
                yaw = spawns[0].transform.eulerAngles.y;
                return true;
            }

            return false;
        }

        // ------------------------------------------------------------------ harita gecisi

        /// <summary>
        /// Harita degistirir. Sunucudaysak Mirror'in sahne senkronunu kullanir
        /// (herkes birlikte gecer); degilsek false doner ve cagiran taraf
        /// tek oyunculu yukleme yapar.
        /// </summary>
        public static bool TryChangeScene(string sceneName)
        {
            if (!NetworkServer.active || singleton == null) return false;
            singleton.ServerChangeScene(sceneName);
            return true;
        }

        public override void OnServerSceneChanged(string sceneName)
        {
            base.OnServerSceneChanged(sceneName);
            Debug.Log("[Net] sunucu sahnesi degisti: " + sceneName);
        }

        /// <summary>
        /// Client yeni sahneye girdi. **Harita kurulumunu burada tetikliyoruz.**
        ///
        /// Mirror sahneyi kendi yukledigi icin <see cref="MapFlowController"/>'in
        /// normal sahne-yuklendi olayi client'ta beklendigi gibi calismiyordu:
        /// client'in haritasi hic kurulmuyordu. Gorunen sonuclari — HUD yok, bhop
        /// haritasinda silah gorunuyor, merdivenler calismiyor, harita entity'leri
        /// baglanmamis — hep buydu.
        /// </summary>
        public override void OnClientSceneChanged()
        {
            base.OnClientSceneChanged();

            var flow = MapFlowController.Instance;
            if (flow != null) flow.BootstrapCurrentScene();

            Debug.Log("[Net] client sahnesi kuruldu: " +
                      UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        }

        /// <summary>
        /// Baglanti koptu — host cikti, sunucu kapandi ya da ag hatasi.
        ///
        /// Eskiden burasi HIC ele alinmiyordu: sunucu kapaninca client oldugu yerde
        /// kalakaliyordu ("donuyor"), cunku ag oyuncusunun girdisi/kamerasi duruyor
        /// ama onu surecek sunucu yok. Artik temizlenip ana menuye donuluyor.
        /// </summary>
        public override void OnClientDisconnect()
        {
            base.OnClientDisconnect();

            // HENUZ HIC BAGLANMADIYSAK bu bir "kopma" degil, sadece BASARISIZ bir
            // deneme: host daha ayaga kalkmamis. Menuye donmek de temizlik yapmak
            // da yanlis olur — ustelik ReturnToMainMenu yeniden deneme dongusunu
            // iptal ediyor, yani ikinci bir deneme HIC olmuyordu. Olculdu: client
            // build'i "deneme 1"den sonra susuyordu.
            if (LanSessionRunner.Retrying)
            {
                Debug.Log("[Net] baglanti kurulamadi — yeniden denenecek.");
                return;
            }

            Debug.Log("[Net] baglanti koptu — ana menuye donuluyor.");
            ReturnToMainMenu("sunucuyla baglanti koptu");
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            if (LanSessionRunner.Retrying) return;

            // Host kendi sunucusunu kapattiginda da ayni temizlik gerekiyor.
            if (!NetworkServer.active) ReturnToMainMenu(null);
        }

        /// <summary>
        /// Agdan cikisin ortak temizligi. Sahnedeki ag oyuncularini birakir,
        /// harita akisini sifirlar ve ana menuyu yukler.
        /// Zaten menudeysek hicbir sey yapmaz — iki kez yuklemek menuyu sifirlardi.
        /// </summary>
        public static void ReturnToMainMenu(string reason)
        {
            // Yeniden GIRIS korumasi. Steam lobisinden ayrilmak StopHost/StopClient
            // tetikler, onlar da OnStopClient uzerinden buraya geri doner — koruma
            // olmadan sahne yukleme cagrisi ic ice girer.
            if (_returningToMenu) return;
            _returningToMenu = true;
            try
            {
                if (!string.IsNullOrEmpty(reason)) LastDisconnectReason = reason;

                // Oturum durumunun TAMAMI sifirlanmali. Eskiden yalnizca sahne
                // degistiriliyordu; geride kalan Steam lobisi, kill feed satirlari
                // ve LAN transport zorlamasi yuzunden menuye donen oyuncu ikinci bir
                // oyun kuramiyordu.
                LanSessionRunner.CancelRetry();
                KillFeed.Clear();

                var lobby = SteamLobbyManager.Instance;
                if (lobby != null && lobby.InLobby) lobby.Leave();

                var flow = MapFlowController.Instance;
                if (flow != null) flow.ResetForDisconnect();

                string active = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                if (active == MainMenuScene) return;

                // Bir kopma genellikle IKI olay uretir: OnClientDisconnect ve
                // OnStopClient. `LoadScene` bu karenin SONUNDA calisiyor, yani
                // ikinci cagrida aktif sahne HALA eski harita — kontrol tutmuyor ve
                // menu IKI KEZ yukleniyor. Olculdu: client logunda pes pese iki
                // sahne yuklemesi ve iki "Multiple NetworkManagers" uyarisi.
                if (_menuRequested) return;
                _menuRequested = true;

                UnityEngine.SceneManagement.SceneManager.sceneLoaded += ClearMenuLatch;
                UnityEngine.SceneManagement.SceneManager.LoadScene(
                    MainMenuScene, UnityEngine.SceneManagement.LoadSceneMode.Single);
            }
            finally { _returningToMenu = false; }
        }

        static void ClearMenuLatch(UnityEngine.SceneManagement.Scene s,
                                   UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= ClearMenuLatch;
            _menuRequested = false;
        }

        static bool _returningToMenu;

        /// <summary>Menu yuklemesi istendi ama henuz tamamlanmadi.</summary>
        static bool _menuRequested;

        /// <summary>Ana menu sahnesinin adi — Build Settings'te 0. sahne.</summary>
        public const string MainMenuScene = "MainMenu";

        /// <summary>Menu bunu okuyup kullaniciya neden atildigini gosterir.</summary>
        public static string LastDisconnectReason;

        /// <summary>Denetim ciktisi — test runner bunu yazdirir.</summary>
        public string Describe()
        {
            return string.Format(
                "transport={0} sendRate={1}Hz bufferMult={2:F1} (~{3:F0}ms) maxConn={4} " +
                "playerPrefab={5} server={6} client={7} oyuncu={8}",
                transport != null ? transport.GetType().Name : "YOK",
                sendRate, snapshotSettings.bufferTimeMultiplier,
                snapshotSettings.bufferTimeMultiplier * (1000f / sendRate),
                maxConnections,
                playerPrefab != null ? playerPrefab.name : "YOK",
                NetworkServer.active, NetworkClient.active,
                NetworkServer.active ? numPlayers : 0);
        }
    }
}
