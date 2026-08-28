using UnityEngine;
using Mirror;
#if !DISABLESTEAMWORKS
using Steamworks;
#endif

namespace BhopGame.Net
{
    /// <summary>
    /// Steam lobisi ve davet akisi (spec §4.3).
    ///
    ///  1) Host : CreateLobby(FriendsOnly) → lobi verisine kendi SteamID'sini yaz → StartHost
    ///  2) Davet: SteamFriends.ActivateGameOverlayInviteDialog (Steam overlay'i acar)
    ///  3) Kabul : GameLobbyJoinRequested → JoinLobby
    ///  4) Giris : LobbyEnter → lobi verisinden host adresini oku → StartClient
    ///
    /// Host migration Faz 1 kapsaminda DEGIL: host ayrilirsa herkes baglantiyi kaybeder.
    /// </summary>
    [DisallowMultipleComponent]
    public class SteamLobbyManager : MonoBehaviour
    {
        /// <summary>Lobi verisinde host'un SteamID'sini tuttugumuz anahtar.</summary>
        public const string HostAddressKey = "BhopHostAddress";

        public static SteamLobbyManager Instance { get; private set; }

        [Header("Lobi")]
        [Tooltip("Lobiye kac kisi girebilir.")]
        [Range(2, 32)] public int MaxPlayers = 8;

        [Tooltip("Acik ise lobi sadece arkadas listesindekilere gorunur/davet edilebilir.")]
        public bool FriendsOnly = true;

        [Header("Durum (salt okunur)")]
        [SerializeField] string _lobbyId;
        [SerializeField] string _status = "lobi yok";

        public string LobbyId { get { return _lobbyId; } }
        public string Status { get { return _status; } }
        public bool InLobby { get { return !string.IsNullOrEmpty(_lobbyId); } }

        /// <summary>Durum degistiginde tetiklenir (HUD dinler).</summary>
        public event System.Action<string> StatusChanged;

#if !DISABLESTEAMWORKS
        CSteamID _lobby;
        Callback<LobbyCreated_t> _onCreated;
        Callback<GameLobbyJoinRequested_t> _onJoinRequested;
        Callback<LobbyEnter_t> _onEntered;
#endif

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;

            // Sahne degisiminde yok olmamali: yok olursa Steam callback'leri
            // (OnLobbyCreated / OnLobbyEntered / davet) kopar ve menuye donen oyuncu
            // ikinci bir lobi kuramaz, davete de giremez.
            if (transform.parent == null) DontDestroyOnLoad(gameObject);
        }

        void OnEnable()
        {
#if !DISABLESTEAMWORKS
            if (!SteamRuntime.EnsureInitialized()) { SetStatus("Steam yok — IP ile oynanabilir"); return; }

            _onCreated       = Callback<LobbyCreated_t>.Create(OnLobbyCreated);
            _onJoinRequested = Callback<GameLobbyJoinRequested_t>.Create(OnJoinRequested);
            _onEntered       = Callback<LobbyEnter_t>.Create(OnLobbyEntered);
            SetStatus("Steam hazir — " + SteamRuntime.LocalName);

            TryJoinFromLaunchArgs();
#endif
        }

        void OnDisable()
        {
#if !DISABLESTEAMWORKS
            if (_onCreated != null)       { _onCreated.Dispose();       _onCreated = null; }
            if (_onJoinRequested != null) { _onJoinRequested.Dispose(); _onJoinRequested = null; }
            if (_onEntered != null)       { _onEntered.Dispose();       _onEntered = null; }
#endif
            if (Instance == this) Instance = null;
        }

        /// <summary>HostLobby'ye verilen, lobi kurulunca gecilecek harita.</summary>
        string _pendingScene;

        // ------------------------------------------------------------------ host

        /// <summary>
        /// Steam lobisi kurar; lobi hazir olunca host otomatik baslar ve
        /// <paramref name="targetScene"/> **Mirror'in sahne senkronuyla** yuklenir.
        ///
        /// Sahneyi Mirror'a yuklettmek sart: yalnizca boyle <c>networkSceneName</c>
        /// kurulur ve SONRADAN KATILAN bir client hangi haritaya gidecegini ogrenir.
        /// Sahneyi elle yukleyip host baslatmak, client'i menude asili birakiyordu.
        /// Bos gecilirse mevcut sahnede kalinir (BhopNetHud'un F5'i boyle cagiriyor).
        /// </summary>
        public void HostLobby(string targetScene = null)
        {
#if !DISABLESTEAMWORKS
            if (!SteamRuntime.Ready) { SetStatus("Steam kapali — lobi kurulamaz"); return; }
            if (NetworkServer.active) { SetStatus("zaten host'sun"); return; }

            _pendingScene = targetScene;

            // LAN testinden sonra Steam'e donuluyor olabilir — transport zorlamasini
            // birak ve secimi yeniden yaptir, yoksa "Steam lobisi" KCP uzerinden
            // acilir ve davet edilen kimse baglanamaz. Ayni cagri NetworkManager +
            // MapFlowController'i da kuruyor (NetSession.Prepare).
            if (NetSession.Prepare(false) == null)
            { SetStatus("NetworkManager kurulamadi (BhopBootstrapConfig?)"); return; }

            SetStatus("lobi kuruluyor...");
            SteamMatchmaking.CreateLobby(
                FriendsOnly ? ELobbyType.k_ELobbyTypeFriendsOnly : ELobbyType.k_ELobbyTypePublic,
                MaxPlayers);
#else
            SetStatus("Steam derlemede kapali");
#endif
        }

#if !DISABLESTEAMWORKS
        void OnLobbyCreated(LobbyCreated_t cb)
        {
            if (cb.m_eResult != EResult.k_EResultOK)
            {
                SetStatus("lobi kurulamadi: " + cb.m_eResult);
                return;
            }

            _lobby = new CSteamID(cb.m_ulSteamIDLobby);
            _lobbyId = _lobby.m_SteamID.ToString();

            // Katilanlar host'a nasil baglanacagini buradan okuyacak.
            SteamMatchmaking.SetLobbyData(_lobby, HostAddressKey, SteamUser.GetSteamID().ToString());

            // LAN ile BIREBIR ayni yol: hazirlik → StartHost → ServerChangeScene.
            // Sahneyi Mirror'a yuklettmek sart, yoksa sonradan katilan client
            // hangi haritaya gidecegini ogrenemiyor ve menude asili kaliyor.
            string error;
            if (!NetSession.BeginHost(false, null, _pendingScene, out error))
            { SetStatus(error); _pendingScene = null; return; }
            _pendingScene = null;

            SetStatus("lobi acik (" + _lobbyId + ") — arkadaslarini davet edebilirsin");
        }

        /// <summary>
        /// **Oyun KAPALIYKEN gelen daveti karsilar.**
        ///
        /// Steam overlay'inden davet kabul edildiginde oyun zaten aciksa
        /// <see cref="OnJoinRequested"/> tetiklenir. Ama oyun kapaliysa Steam onu
        /// <c>bhop.exe +connect_lobby &lt;lobbyID&gt;</c> ile BASLATIR ve hicbir
        /// callback gelmez — davet sessizce ana menude olur. Arkadasin "davete
        /// tikladim, oyun acildi ama menude kaldim" dedigi durum budur.
        ///
        /// Menudeki "ARKADASA KATIL" butonu da bunu cozmuyordu: o yalnizca
        /// "oyun zaten acikken bir davet bekle" diyor.
        /// </summary>
        void TryJoinFromLaunchArgs()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] != "+connect_lobby" && args[i] != "-connect_lobby") continue;

                ulong id;
                if (!ulong.TryParse(args[i + 1], out id) || id == 0) continue;

                SetStatus("davetle acildi, lobiye giriliyor: " + id);
                SteamMatchmaking.JoinLobby(new CSteamID(id));
                return;
            }
        }

        void OnJoinRequested(GameLobbyJoinRequested_t cb)
        {
            SetStatus("davet kabul edildi, lobiye giriliyor...");
            SteamMatchmaking.JoinLobby(cb.m_steamIDLobby);
        }

        void OnLobbyEntered(LobbyEnter_t cb)
        {
            _lobby = new CSteamID(cb.m_ulSteamIDLobby);
            _lobbyId = _lobby.m_SteamID.ToString();

            // Host zaten kendi lobisine "girer" — ikinci kez baglanmaya calisma.
            if (NetworkServer.active) return;

            string hostAddress = SteamMatchmaking.GetLobbyData(_lobby, HostAddressKey);
            if (string.IsNullOrEmpty(hostAddress))
            {
                SetStatus("lobide host adresi yok — eski/bozuk lobi?");
                return;
            }

            // LAN ile BIREBIR ayni yol. Eskiden burada dogrudan StartClient
            // cagriliyordu: ne BhopBootstrap.EnsureReady (→ MapFlowController yok,
            // HUD/entity kurulumu hic calismiyor) ne de transport yeniden secimi
            // (→ Transport.active bayat kalabiliyor) yapiliyordu. Steam'den katilan
            // arkadasta HUD'un olmamasi ve ates edememesi tam olarak buydu.
            string error;
            if (!NetSession.BeginClient(false, hostAddress, out error)) { SetStatus(error); return; }
            SetStatus("baglaniliyor: " + hostAddress);
        }
#endif

        // ------------------------------------------------------------------ davet / ayril

        /// <summary>Steam overlay'indeki davet penceresini acar.</summary>
        public void InviteFriends()
        {
#if !DISABLESTEAMWORKS
            if (!InLobby) { SetStatus("once lobi kur"); return; }
            SteamFriends.ActivateGameOverlayInviteDialog(_lobby);
            SetStatus("davet penceresi acildi");
#endif
        }

        /// <summary>Lobiden ve agdan ayrilir.</summary>
        public void Leave()
        {
#if !DISABLESTEAMWORKS
            if (InLobby) SteamMatchmaking.LeaveLobby(_lobby);
            _lobby = CSteamID.Nil;
#endif
            _lobbyId = null;

            LanSessionRunner.CancelRetry();
            NetSession.Stop();
            // Durumu TAM sifirla. Aksi halde ayrildiktan sonra ikinci bir lobiye
            // girilemiyordu: eski callback'ler ve yarim kalan ag durumu yuzunden
            // OnLobbyEntered "zaten host'sun"a dusuyor ya da StartClient sessizce
            // hicbir sey yapmiyordu.
            _pendingScene = null;
            SetStatus("lobiden ayrildin");
        }

        void SetStatus(string message)
        {
            _status = message;
            Debug.Log("[Steam] " + message);
            if (StatusChanged != null) StatusChanged(message);
        }
    }
}
