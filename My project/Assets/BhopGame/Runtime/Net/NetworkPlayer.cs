using UnityEngine;
using Mirror;
using BhopGame.Maps;
using BhopGame.Movement;
using BhopGame.Player;

namespace BhopGame.Net
{
    /// <summary>
    /// Bir oyuncu nesnesinin ag kimligi ve YETKI KAPISI.
    ///
    /// Ayni prefab hem senin oyuncun hem de ekrandaki digerleri icin kullaniliyor;
    /// fark tek bir seyde: <c>isOwned</c>. Sahibi olan makinede girdi okunur, movement
    /// simule edilir, kamera ve HUD calisir. Uzak kopyada bunlarin HEPSI kapatilir —
    /// yoksa iki AudioListener, iki kamera ve simulasyonla NetworkTransform'un
    /// birbiriyle kavga ettigi bir nesne olusur.
    /// </summary>
    [RequireComponent(typeof(NetworkIdentity))]
    [DisallowMultipleComponent]
    public class NetworkPlayer : NetworkBehaviour
    {
        [Header("Referanslar (bos ise kendi uzerinden bulunur)")]
        public PlayerController Controller;
        public PlayerInputReader InputReader;
        public SourcePlayerMovement Movement;
        public PlayerCheckpoints Checkpoints;
        public PlayerRespawnGuard Guard;
        public MovementPresetSwitcher PresetSwitcher;
        public MirrorTransformSync StateSync;
        public PlayerAppearance Appearance;

        [Tooltip("Kamera + AudioListener'in bulundugu cocuk nesne. Uzak oyuncuda kapatilir.")]
        public GameObject CameraRoot;

        [Tooltip("Oyuncunun govdesi. Sahibi kendi govdesini birinci sahista gormemeli.")]
        public GameObject Visual;

        [Tooltip("Govdeye bagli UCUNCU SAHIS silahlari. Birinci sahis silahlari " +
                 "kameranin altinda oldugu ve kamera koku uzak oyuncuda kapatildigi " +
                 "icin karsi taraf silahsiz gorunuyordu. Bu kok TAM TERSI calisir: " +
                 "uzakta ACIK, yerelde KAPALI.")]
        public Weapons.ThirdPersonWeapons ThirdPersonWeapons;

        [Header("Ayarlar")]
        [Tooltip("Kendi govdeni gizle (birinci sahis). Kapatirsan kendini de gorursun — debug icin.")]
        public bool HideOwnVisual = true;

        [Header("Sunucudan gelen spawn")]
        [SyncVar] public Vector3 SpawnFeet;
        [SyncVar] public float SpawnYaw;
        [SyncVar] public int PlayerSlot = -1;

        [Tooltip("Hangi base'de dogdu (dust2/mirage gibi iki takimli haritalarda).")]
        [SyncVar] public CS16Importer.BspTeam Team = CS16Importer.BspTeam.None;

        [Tooltip("Palet index'i — oyuncularin birbirini ayirt etmesi icin.")]
        [SyncVar(hook = nameof(OnColorIndexChanged))] public int ColorIndex = -1;

        /// <summary>
        /// Oyuncunun ekranda gorunen adi — **Steam kullanici adi**.
        ///
        /// Steam ID'yi sunucu ogrenemez (client-auth, transport IP olabilir), o yuzden
        /// adi SAHIBI bildiriyor: yetki gelir gelmez <see cref="CmdSetName"/> ile
        /// gonderiliyor, sunucu temizleyip SyncVar'a yaziyor ve herkese dagiliyor.
        /// Steam kapaliysa (LAN testi, editor) Windows kullanici adina, o da yoksa
        /// "Oyuncu N"e duser — yani hicbir zaman bos kalmaz.
        /// </summary>
        [SyncVar] public string DisplayName;

        /// <summary>
        /// Skor tablosu ve kill feed'in kullandigi ad. Ad henuz gelmediyse
        /// (spawn ile CmdSetName arasindaki birkac kare) slot adina duser —
        /// iki yer de AYNI metni gostersin diye tek kapi.
        /// </summary>
        public string Label
        {
            get
            {
                return string.IsNullOrEmpty(DisplayName)
                       ? "Oyuncu " + (PlayerSlot + 1)
                       : DisplayName;
            }
        }

        /// <summary>Bu makinedeki oyuncunun adi. Steam > Windows > bos.</summary>
        public static string LocalDisplayName()
        {
            string steam = SteamRuntime.Ready ? SteamRuntime.LocalName : null;
            if (!string.IsNullOrEmpty(steam)) return steam;

            string os = System.Environment.UserName;
            return string.IsNullOrEmpty(os) ? "" : os;
        }

        /// <summary>Ad uzunlugu ve satir sonu temizligi — sunucuda uygulanir.</summary>
        public const int MaxNameLength = 24;

        [Command]
        void CmdSetName(string requested)
        {
            if (string.IsNullOrEmpty(requested)) return;

            // Satir sonu ve sekme HUD yerlesimini bozar; asiri uzun ad kill feed'i tasirir.
            requested = requested.Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ').Trim();
            if (requested.Length > MaxNameLength) requested = requested.Substring(0, MaxNameLength);
            if (requested.Length == 0) return;

            DisplayName = MakeUnique(requested);
        }

        /// <summary>
        /// Ayni ad zaten kullaniliyorsa sonuna " (2)", " (3)" ekler.
        ///
        /// Iki oyuncunun Steam adi ayni olabilir (Steam bunu engellemiyor) ve o
        /// durumda skor tablosu ile kill feed okunamaz hale gelir: "whitefox
        /// whitefox'u oldurdu" kimin kimi vurdugunu soylemez. Olculdu — ayni hesapla
        /// yapilan iki-instance testinde tam olarak bu cikti.
        /// </summary>
        string MakeUnique(string wanted)
        {
            bool Taken(string candidate)
            {
                for (int i = 0; i < All.Count; i++)
                {
                    var other = All[i];
                    if (other == null || other == this) continue;
                    if (other.DisplayName == candidate) return true;
                }
                return false;
            }

            if (!Taken(wanted)) return wanted;

            for (int n = 2; n <= 32; n++)
            {
                string candidate = wanted + " (" + n + ")";
                if (!Taken(candidate)) return candidate;
            }
            return wanted;
        }

        /// <summary>
        /// Oyuncu comelmis mi. **Replike ediliyor**: NetworkTransform yalnizca konum ve
        /// donusu tasir, hull boyutunu tasimaz — bu yuzden karsi taraf comelen bir
        /// oyuncuyu hep ayakta goruyordu. Comelme hem gorsel hem de TAKTIK bir bilgi
        /// (kucuk hedef), o yuzden gorunmesi sart.
        /// </summary>
        [SyncVar(hook = nameof(OnDuckingChanged))] public bool Ducking;

        /// <summary>Sahibin son gonderdigi comelme durumu — her karede Cmd yollamamak icin.</summary>
        bool _lastSentDucking;

        /// <summary>
        /// Sahibinin bakis acisi (x = yaw, y = pitch). **Replike ediliyor**: kok
        /// transformun donusu senkronize DEGIL (`syncRotation: 0`) ve bakis acisi
        /// yalnizca KAMERA nesnesinde duruyor — o da uzak oyuncuda kapali. Yani
        /// karsi taraf, oyuncunun nereye nisan aldigini hic bilmiyordu; ucuncu sahis
        /// silahlari bu olmadan herkeste dunya +Z'sine bakan bir sopa gibi dururdu.
        /// </summary>
        [SyncVar(hook = nameof(OnAimChanged))] public Vector2 Aim;

        [Header("Nisan replikasyonu")]
        [Tooltip("Nisan acisinin gonderim araligi (sn). 0,05 = saniyede 20 paket.")]
        public float AimSendInterval = 0.05f;

        [Tooltip("Bu kadar dereceden az degisirse hic gonderilmez — duran oyuncu " +
                 "sifir trafik uretir.")]
        public float AimSendThreshold = 1.5f;

        Vector2 _lastSentAim;
        float _nextAimSend;
        bool _aimSentOnce;

        /// <summary>Bu makinedeki kendi oyuncumuz. HUD ve testler buradan bulur.</summary>
        public static NetworkPlayer Local { get; private set; }

        /// <summary>Sahnedeki tum ag oyunculari (yerel + uzak).</summary>
        public static readonly System.Collections.Generic.List<NetworkPlayer> All =
            new System.Collections.Generic.List<NetworkPlayer>();

        bool _rolesApplied;

        void Awake()
        {
            if (Controller == null) Controller = GetComponent<PlayerController>();
            if (InputReader == null) InputReader = GetComponent<PlayerInputReader>();
            if (Movement == null) Movement = GetComponent<SourcePlayerMovement>();
            if (Checkpoints == null) Checkpoints = GetComponent<PlayerCheckpoints>();
            if (Guard == null) Guard = GetComponent<PlayerRespawnGuard>();
            if (PresetSwitcher == null) PresetSwitcher = GetComponent<MovementPresetSwitcher>();
            if (StateSync == null) StateSync = GetComponent<MirrorTransformSync>();
            if (Appearance == null) Appearance = GetComponent<PlayerAppearance>();
            if (ThirdPersonWeapons == null)
                ThirdPersonWeapons = GetComponentInChildren<Weapons.ThirdPersonWeapons>(true);

            // Yetki belli olana kadar HICBIR sey calismasin: uzak bir oyuncu bir kare
            // bile kendi kamerasini acarsa ekran o oyuncuya ziplar.
            ApplyRole(false);
        }

        void Start()
        {
            // AG YOKKEN (tek basina Play'e basinca) OnStartAuthority hic cagrilmaz,
            // dolayisiyla yukaridaki ApplyRole(false) kalici olur: kamera kapali,
            // girdi kapali — ekranda hicbir sey olmaz. Bu durumda sahibi biziz.
            if (!NetworkClient.active && !NetworkServer.active)
            {
                _offlineOwner = true;
                Local = this;
                if (!All.Contains(this)) All.Add(this);
                ApplyRole(true);

                if (Movement != null) Movement.Teleported += OnLocalTeleported;
                if (MapFlowController.Instance != null)
                    MapFlowController.Instance.AdoptPlayer(gameObject);
            }
        }

        /// <summary>
        /// Ag KAPALIYKEN spawn edildik ve kendimizi yerel oyuncu ilan ettik mi.
        /// Sonradan host/client baslarsa bu nesne bir HAYALETTIR — gercek oyuncuyu
        /// Mirror spawn eder ve bunun yasamaya devam etmesi iki kamera, iki girdi
        /// okuyucusu ve iki ates eden silah demektir.
        /// </summary>
        bool _offlineOwner;

        void Update()
        {
            // Ikinci savunma hatti. Asil temizlik MapFlowController.ReleaseOfflinePlayer'da
            // yapiliyor; burasi o yol herhangi bir sebeple calismazsa (baska bir sahne
            // akisi, elle baslatilan host) hayaletin sessizce yasamasini engelliyor.
            ReportDucking();
            ReportAim();

            if (!_offlineOwner) return;
            if (!NetworkClient.active && !NetworkServer.active) return;
            if (netId != 0) { _offlineOwner = false; return; }   // meger gercekmisiz

            Debug.LogWarning("[NetworkPlayer] cevrimdisi hayalet oyuncu ag acilinca kaldirildi.");
            if (Local == this) Local = null;
            All.Remove(this);
            Destroy(gameObject);
        }

        public override void OnStartClient()
        {
            if (!All.Contains(this)) All.Add(this);
            ApplyRole(isOwned);
            ApplyColor();
            ApplyDuckVisual(Ducking);   // SyncVar dolu geldiginde hook TETIKLENMEZ
            ApplyAim(Aim);              // ayni sebep: spawn aninda hook calismaz
            gameObject.name = isOwned
                ? "Player (yerel, slot " + PlayerSlot + ")"
                : "Player (uzak, slot " + PlayerSlot + ")";
        }

        void OnColorIndexChanged(int oldIndex, int newIndex) { ApplyColor(); }

        /// <summary>
        /// Rengi govdeye uygular. Hem SyncVar hook'undan hem OnStartClient'ten cagriliyor:
        /// nesne spawn olurken SyncVar zaten dolu geldigi icin hook TETIKLENMEZ.
        /// </summary>
        void ApplyColor()
        {
            if (Appearance == null || ColorIndex < 0) return;
            Appearance.ApplyIndex(ColorIndex);
        }

        public override void OnStartAuthority()
        {
            Local = this;
            ApplyRole(true);

            // Adimizi sunucuya bildir — skor tablosu ve kill feed bunu gosterecek.
            CmdSetName(LocalDisplayName());

            // Sunucunun cozdugu spawn'i benimse — Start()'taki Respawn ve R tusu buraya doner.
            if (Controller != null) Controller.SetSpawn(SpawnFeet, SpawnYaw);
            if (Movement != null) Movement.Teleport(SpawnFeet, true);
            if (InputReader != null) InputReader.SetLook(SpawnYaw, 0f);

            // Isinlanmalari uzak client'lara "kesik" olarak bildir.
            if (Movement != null) Movement.Teleported += OnLocalTeleported;

            // Preset / killY / HUD baglantisini harita akisi yapar.
            if (MapFlowController.Instance != null)
                MapFlowController.Instance.AdoptPlayer(gameObject);
        }

        /// <summary>
        /// Comelme durumu DEGISTIGINDE sunucuya bildirir. Her karede degil: bool
        /// degismedigi surece hicbir sey gonderilmez, yani ek trafik pratikte sifir.
        /// </summary>
        void ReportDucking()
        {
            if (!isOwned || Movement == null) return;
            if (!NetworkClient.active) return;

            bool ducking = Movement.State.Ducking;
            if (ducking == _lastSentDucking) return;
            _lastSentDucking = ducking;
            CmdSetDucking(ducking);
        }

        [Command]
        void CmdSetDucking(bool ducking)
        {
            Ducking = ducking;          // SyncVar → herkese dagilir
        }

        /// <summary>
        /// Bakis acisini KISILI gonderir: en fazla <see cref="AimSendInterval"/>
        /// araliginda ve ancak <see cref="AimSendThreshold"/> derecelik bir degisim
        /// olduysa. Her karede gondermek 2-8 kisilik bir oyunda bile bosuna trafik;
        /// silahin yonu icin 20 Hz fazlasiyla yeterli (uzakta ayrica yumusatiliyor).
        /// </summary>
        void ReportAim()
        {
            if (!isOwned || InputReader == null) return;
            if (!NetworkClient.active) return;
            if (Time.time < _nextAimSend) return;

            var aim = new Vector2(InputReader.Yaw, InputReader.Pitch);
            if (_aimSentOnce &&
                Mathf.Abs(Mathf.DeltaAngle(aim.x, _lastSentAim.x)) < AimSendThreshold &&
                Mathf.Abs(Mathf.DeltaAngle(aim.y, _lastSentAim.y)) < AimSendThreshold)
                return;

            _aimSentOnce = true;
            _lastSentAim = aim;
            _nextAimSend = Time.time + AimSendInterval;
            CmdSetAim(aim);
        }

        [Command]
        void CmdSetAim(Vector2 aim)
        {
            Aim = aim;                  // SyncVar → herkese dagilir
        }

        void OnAimChanged(Vector2 oldValue, Vector2 newValue) { ApplyAim(newValue); }

        void ApplyAim(Vector2 aim)
        {
            if (ThirdPersonWeapons != null) ThirdPersonWeapons.SetAim(aim.x, aim.y);
        }

        void OnDuckingChanged(bool oldValue, bool newValue) { ApplyDuckVisual(newValue); }

        /// <summary>
        /// Comelmeyi govdeye uygular. Govde birim kupun hull boyutuna olceklenmis
        /// hali (olculdu: pozisyon (0,36,0), olcek (32,72,32)) ve ayaklar kokte,
        /// bu yuzden yukseklik ile merkez AYNI oranda kuculuyor.
        /// Sahibin govdesi zaten gizli — bu yalnizca karsi tarafi ilgilendiriyor.
        /// </summary>
        void ApplyDuckVisual(bool ducking)
        {
            if (Visual == null || Movement == null || Movement.Config == null) return;

            float standing = Movement.Config.StandingHullSize.y;
            float ducked = Movement.Config.DuckedHullSize.y;
            if (standing <= 0f) return;

            float height = ducking ? ducked : standing;
            var t = Visual.transform;

            Vector3 scale = t.localScale;
            scale.y = height;
            t.localScale = scale;

            Vector3 pos = t.localPosition;
            pos.y = height * 0.5f;      // ayaklar kokte kalsin
            t.localPosition = pos;

            // Comelince HITBOX'lar da kuculmeli. Yoksa comelen oyuncunun kafasi
            // hala ayakta hizasinda (y=63) vurulabilir — gorsel kucuk, vurus alani
            // buyuk kalirdi. Olculdu: oran 0,75 ile kafa kutusunun tepesi tam
            // comelmis hull yuksekligine (54) oturuyor.
            Weapons.PlayerHitbox.ApplyDuckToHierarchy(gameObject, ducking);

            // Silahlar da govdeyle birlikte insin — yoksa comelen oyuncunun
            // silahlari kafasinin uzerinde asili kalir.
            if (ThirdPersonWeapons != null) ThirdPersonWeapons.SetDucking(ducking);
        }

        public override void OnStopClient()
        {
            All.Remove(this);
            if (Local == this) Local = null;
            if (Movement != null) Movement.Teleported -= OnLocalTeleported;
        }

        void OnLocalTeleported(Vector3 position)
        {
            if (StateSync != null) StateSync.BroadcastTeleport(position);
        }

        /// <summary>
        /// Girdi/kamera/HUD bileşenlerini yetkiye gore acar kapatir.
        /// Uzak oyuncunun transformu NetworkTransform tarafindan surulur; movement
        /// simulasyonu calisirsa ikisi ayni transformu farkli yerlere yazar.
        /// </summary>
        public void ApplyRole(bool local)
        {
            _rolesApplied = true;

            if (Controller != null)
            {
                Controller.AcceptInput = local;
                Controller.enabled = local;
            }
            if (InputReader != null) InputReader.enabled = local;
            if (Checkpoints != null) Checkpoints.enabled = local;
            if (Guard != null) Guard.enabled = local;
            if (PresetSwitcher != null) PresetSwitcher.AllowHotkey = local;

            // Kamera + AudioListener sadece sahibinde.
            if (CameraRoot != null) CameraRoot.SetActive(local);

            // Birinci sahis: kendi govdeni gorme, digerlerininkini gor.
            if (Visual != null) Visual.SetActive(!local || !HideOwnVisual);

            // Ucuncu sahis silahlari birinci sahsin TAM TERSI: uzakta acik, yerelde
            // kapali. Yerelde acik birakmak kameranin onunde ikinci bir silah cifti
            // birakirdi.
            //
            // Ayrica HARITAYA bagli: silahsiz bir bhop haritasinda uzak oyuncularin
            // da silahi olmamali. Eskiden bu kontrol yoktu; kendi silahini
            // gizleyen oyuncu karsisindakini hala silahli goruyordu.
            _localRole = local;
            ApplyWeaponVisibility();
        }

        /// <summary>Son uygulanan rol — harita degisince tekrar gerekiyor.</summary>
        bool _localRole;

        /// <summary>
        /// Ucuncu sahis silahlarinin gorunurlugu = uzak oyuncu VE silahli harita.
        /// Hem <see cref="ApplyRole"/> hem harita degisimi buradan geciyor.
        /// </summary>
        public void ApplyWeaponVisibility()
        {
            if (ThirdPersonWeapons == null) return;
            ThirdPersonWeapons.SetVisible(!_localRole && MapFlowController.CombatEnabledNow);
        }

        /// <summary>
        /// Harita degisince TUM oyuncularin (yerel + uzak) silah gorunurlugunu
        /// tazeler. Oyuncular sahne kurulumundan once ya da sonra dogabilir,
        /// bu yuzden iki yon de kapatilmali.
        /// </summary>
        public static void RefreshAllWeaponVisibility()
        {
            for (int i = 0; i < All.Count; i++)
                if (All[i] != null) All[i].ApplyWeaponVisibility();
        }

        public bool RolesApplied { get { return _rolesApplied; } }
    }
}
