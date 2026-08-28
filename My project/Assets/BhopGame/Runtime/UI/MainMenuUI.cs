using UnityEngine;
using UnityEngine.SceneManagement;
using BhopGame.Maps;
using BhopGame.Net;

namespace BhopGame.UI
{
    /// <summary>
    /// Ana menu. Oyun acilinca ilk bunu gorursun.
    ///
    /// - OYNA          : secili haritayi tek basina acar (Steam gerekmez)
    /// - OYUN KUR      : Steam lobisi acar, arkadaslarini davet edebilirsin (FFA deathmatch)
    /// - ARKADASA KATIL: Steam davetini bekler
    /// - HARITA SEC    : rotasyondaki haritalar, modlariyla birlikte
    /// - AYARLAR       : hassasiyet, FOV, ses
    /// - CIKIS
    ///
    /// Sahne yukleme yolu KASITLI olarak degistirilmedi: once
    /// <see cref="BhopBootstrap.EnsureReady"/>, sonra duz <c>SceneManager.LoadScene</c>.
    /// Steam lobisi bu sirayla calisiyor (host'un sahnesi lobiden ONCE hazir olmali);
    /// harita secimi yalnizca "hangi sahne adi" sorusunu degistiriyor.
    /// </summary>
    [DisallowMultipleComponent]
    public class MainMenuUI : MonoBehaviour
    {
        [Header("Sahne")]
        [Tooltip("Rotasyon okunamazsa kullanilacak yedek harita.")]
        public string LobbyScene = "css_dust2se_go";

        [Tooltip("Bos birakilirsa BhopBootstrapConfig'in rotasyonu kullanilir.")]
        public MapRotation RotationOverride;

        [Tooltip("Menu acilinca hangi harita secili gelsin? " +
                 "Acik: rotasyondaki ILK deathmatch haritasi (oyunun asil modu). " +
                 "Kapali: rotasyonun ilk haritasi.")]
        public bool PreferDeathmatchOnStart = true;

        MapRotation _rotation;
        int _selected = -1;

        [Header("Gorunum")]
        public string GameTitle = "BHOP";
        public string Subtitle = "CS movement · online";

        [Tooltip("Arkaplan resmi (opsiyonel).")]
        public Texture2D Background;

        enum Page { Root, Maps, Settings, Lan }
        Page _page = Page.Root;
        string _status = "";

        [Header("LAN (Steam'siz)")]
        [Tooltip("LAN'a katilirken varsayilan adres. Ayni PC'de test icin 127.0.0.1.")]
        public string LanAddress = Net.LanSession.Loopback;

        void Start()
        {
            Player.PlayerInputReader.SetCursorLocked(false);
            GameSettings.Apply();

            LoadRotation();

            if (SteamLobbyManager.Instance != null)
                SteamLobbyManager.Instance.StatusChanged += OnStatus;
            Net.LanSession.StatusChanged += OnStatus;

            // Agdan atildiysak sebebini soyle — eskiden client sessizce menude
            // buluyordu kendini ve neden atildigini bilmiyordu.
            if (!string.IsNullOrEmpty(BhopNetworkManager.LastDisconnectReason))
            {
                _status = BhopNetworkManager.LastDisconnectReason;
                BhopNetworkManager.LastDisconnectReason = null;
            }
        }

        // ------------------------------------------------------------------ harita listesi

        void LoadRotation()
        {
            _rotation = RotationOverride;
            if (_rotation == null)
            {
                var config = BhopBootstrapConfig.Load();
                if (config != null) _rotation = config.Rotation;
            }
            if (_rotation == null || _rotation.Count == 0) return;

            // Once kayitli sahne adiyla esles; yoksa istenen varsayilana dus.
            int i = _rotation.IndexOfScene(LobbyScene);

            if (PreferDeathmatchOnStart)
            {
                for (int k = 0; k < _rotation.Count; k++)
                {
                    var m = _rotation.Get(k);
                    if (m != null && m.IsDeathmatch) { i = k; break; }
                }
            }

            _selected = i >= 0 ? i : 0;
        }

        MapDefinition Selected
        {
            get
            {
                if (_rotation == null || _selected < 0 || _selected >= _rotation.Count) return null;
                return _rotation.Get(_selected);
            }
        }

        /// <summary>Yuklenecek sahne adi. Rotasyon okunamadiysa yedege duser.</summary>
        string TargetScene
        {
            get
            {
                var map = Selected;
                return (map != null && !string.IsNullOrEmpty(map.SceneName)) ? map.SceneName : LobbyScene;
            }
        }

        string SelectedLabel
        {
            get
            {
                var map = Selected;
                return map != null ? map.Label : LobbyScene;
            }
        }

        /// <summary>Modun ekranda gorunen adi — oyuncu neye girdigini bilmeli.</summary>
        static string ModeText(MapDefinition map)
        {
            if (map == null) return "?";
            return map.IsDeathmatch ? "deathmatch (FFA)" : "parkur";
        }

        void OnDestroy()
        {
            if (SteamLobbyManager.Instance != null)
                SteamLobbyManager.Instance.StatusChanged -= OnStatus;
            Net.LanSession.StatusChanged -= OnStatus;
        }

        void OnStatus(string s) { _status = s; }

        void OnGUI()
        {
            DrawBackground();

            float w = 420f;
            float x = (Screen.width - w) * 0.5f;
            float y = Screen.height * 0.30f;

            GUI.Label(new Rect(0f, Screen.height * 0.12f, Screen.width, 70f), GameTitle, MenuStyle.Title);
            var sub = MenuStyle.Small;
            sub.alignment = TextAnchor.MiddleCenter;
            GUI.Label(new Rect(0f, Screen.height * 0.12f + 66f, Screen.width, 24f), Subtitle, sub);
            sub.alignment = TextAnchor.UpperLeft;

            if (_page == Page.Root) DrawRoot(x, y, w);
            else if (_page == Page.Maps) DrawMaps(x, y, w);
            else if (_page == Page.Lan) DrawLan(x, y, w);
            else DrawSettings(x, y, w);

            DrawStatusBar();
        }

        void DrawRoot(float x, float y, float w)
        {
            const float h = 54f, gap = 10f;
            bool steam = SteamRuntime.Ready;
            var map = Selected;

            if (MenuStyle.Button(new Rect(x, y, w, h), "OYNA  (tek basina)"))
                LoadLobby();
            y += h + gap;

            if (MenuStyle.Button(new Rect(x, y, w, h), "OYUN KUR  (Steam lobisi)", steam))
                HostSteam();
            y += h + gap;

            if (MenuStyle.Button(new Rect(x, y, w, h), "ARKADASA KATIL", steam))
                _status = "Steam'den bir davet bekleniyor — arkadasin seni davet etsin.";
            y += h + gap;

            // Secili harita, hem OYNA'nin hem OYUN KUR'un hedefi — bu yuzden
            // ikisinin de altinda, tek satirda gorunuyor.
            if (MenuStyle.Button(new Rect(x, y, w, h),
                                 "HARITA:  " + SelectedLabel +
                                 (map != null ? "   [" + ModeText(map) + "]" : "")))
                _page = Page.Maps;
            y += h + gap;

            if (MenuStyle.Button(new Rect(x, y, w, h), "LAN / IP  (Steam'siz)"))
                _page = Page.Lan;
            y += h + gap;

            if (MenuStyle.Button(new Rect(x, y, w, h), "AYARLAR"))
                _page = Page.Settings;
            y += h + gap;

            if (MenuStyle.Button(new Rect(x, y, w, h), "CIKIS"))
                Quit();

            if (!steam)
            {
                y += h + gap * 2f;
                GUI.Label(new Rect(x, y, w, 40f),
                          "Steam kapali — cevrimici secenekler devre disi.\n" + SteamRuntime.Failure,
                          MenuStyle.Small);
            }
        }

        /// <summary>
        /// Harita secimi. Rotasyondaki her harita, MODUYLA birlikte listeleniyor:
        /// oyuncu deathmatch'e mi parkura mi girdigini butona basmadan gormeli.
        /// </summary>
        void DrawMaps(float x, float y, float w)
        {
            const float h = 46f, gap = 8f;

            if (_rotation == null || _rotation.Count == 0)
            {
                GUI.Label(new Rect(x, y, w, 60f),
                          "Harita rotasyonu bulunamadi — yedek sahne kullanilacak: " + LobbyScene,
                          MenuStyle.Small);
                y += 60f;
                if (MenuStyle.Button(new Rect(x, y, w, 48f), "GERI")) _page = Page.Root;
                return;
            }

            for (int i = 0; i < _rotation.Count; i++)
            {
                var map = _rotation.Get(i);
                if (map == null) continue;

                bool current = i == _selected;
                string label = (current ? "> " : "   ") + map.Label + "   [" + ModeText(map) + "]";

                if (MenuStyle.Button(new Rect(x, y, w, h), label))
                {
                    _selected = i;
                    _page = Page.Root;
                }
                y += h + gap;
            }

            y += gap;
            GUI.Label(new Rect(x, y, w, 40f),
                      "Deathmatch: takim yok, herkes herkese karsi. Oyuncular birbirine " +
                      "EN UZAK spawn noktasinda dogar.\nParkur: silah yok, herkes " +
                      "parkurun basinda baslar.", MenuStyle.Small);
            y += 46f;

            if (MenuStyle.Button(new Rect(x, y, w, 48f), "GERI")) _page = Page.Root;
        }

        void DrawSettings(float x, float y, float w)
        {
            const float h = 40f, gap = 8f;

            MenuStyle.Fill(new Rect(x - 20f, y - 20f, w + 40f, h * 5f + gap * 5f + 60f), MenuStyle.Panel);

            GameSettings.Sensitivity = MenuStyle.Slider(
                new Rect(x, y, w, h), "Fare hassasiyeti", GameSettings.Sensitivity, 0.1f, 8f);
            y += h + gap;

            GameSettings.Fov = MenuStyle.Slider(
                new Rect(x, y, w, h), "Gorus acisi (FOV)", GameSettings.Fov, 60f, 120f, "F0");
            y += h + gap;

            GameSettings.Volume = MenuStyle.Slider(
                new Rect(x, y, w, h), "Ses", GameSettings.Volume, 0f, 1f);
            y += h + gap * 2f;

            GUI.Label(new Rect(x, y, w, 20f),
                      "FOV, CS gibi 4:3 ekrana gore olculur — genis ekranda yanlara " +
                      "kendiliginden genisler.", MenuStyle.Small);
            y += 30f + gap;

            if (MenuStyle.Button(new Rect(x, y, w, 48f), "GERI"))
            {
                GameSettings.Save();
                GameSettings.Apply();
                _page = Page.Root;
            }
        }

        void DrawStatusBar()
        {
            if (string.IsNullOrEmpty(_status)) return;
            var r = new Rect(0f, Screen.height - 42f, Screen.width, 42f);
            MenuStyle.Fill(r, MenuStyle.Panel);

            var style = MenuStyle.Label;
            style.alignment = TextAnchor.MiddleCenter;
            GUI.Label(r, _status, style);
            style.alignment = TextAnchor.UpperLeft;
        }

        void DrawBackground()
        {
            var full = new Rect(0f, 0f, Screen.width, Screen.height);
            if (Background != null) GUI.DrawTexture(full, Background, ScaleMode.ScaleAndCrop);
            else MenuStyle.Fill(full, new Color(0.06f, 0.07f, 0.09f));

            // Basligin okunmasi icin ustten asagi hafif bir karartma.
            MenuStyle.Fill(full, new Color(0f, 0f, 0f, 0.35f));
        }

        // ------------------------------------------------------------------ eylemler

        void LoadLobby()
        {
            GameSettings.Apply();
            Maps.BhopBootstrap.EnsureReady();      // harita akisi sahne yuklenmeden ONCE hazir olmali
            SceneManager.LoadScene(TargetScene, LoadSceneMode.Single);
        }

        /// <summary>
        /// Oyun kurar. **Haritayi ARTIK kendimiz yuklemiyoruz.**
        ///
        /// Eskiden once <c>SceneManager.LoadScene</c> ile harita aciliyor, sonra host
        /// baslatiliyordu. Bunun sonucu sessiz ama yikiciydi: Mirror'in
        /// <c>networkSceneName</c>'i hic kurulmuyordu, dolayisiyla sonradan katilan bir
        /// client'a "hangi haritadayiz" HIC soylenmiyordu. Client menude "sunucuya
        /// baglaniliyor" yazisinda asili kaliyor, ancak host harita degistirince
        /// (o zaman ServerChangeScene calisiyor) iceri girebiliyordu. Girdiginde de
        /// haritasi hic kurulmadigi icin HUD'u, silah kapisi, merdivenleri ve harita
        /// entity'leri olmuyordu.
        ///
        /// Dogrusu: once host'u baslat, haritayi Mirror'in sahne senkronuyla degistir.
        /// Boylece hem host hem de SONRADAN KATILAN herkes ayni yoldan gecer.
        /// </summary>
        void HostSteam()
        {
            // SIRA ONEMLI. SteamLobbyManager, BhopNetworkManager PREFABININ uzerinde
            // duruyor; o prefab da ancak EnsureReady() ile sahneye geliyor. Null
            // kontrolu once yapilirsa menuden lobi HIC kurulamaz — ilk tikta
            // "Steam lobi yoneticisi yok" der, ikinci tikta da ayni, cunku erken
            // donus EnsureReady'yi hic calistirmaz.
            Maps.BhopBootstrap.EnsureReady();

            if (SteamLobbyManager.Instance == null) { _status = "Steam lobi yoneticisi yok."; return; }
            SteamLobbyManager.Instance.HostLobby(TargetScene);
        }

        // ------------------------------------------------------------------ LAN

        /// <summary>
        /// Steam'siz oyun kurma/katilma. Iki isi var:
        ///  1) Gelistirme: ayni PC'de iki editorle (MPPM) client tarafini denemek —
        ///     ayni Steam hesabiyla iki client acilamadigi icin baska yolu yok.
        ///  2) LAN: ayni agdaki iki bilgisayarin Steam olmadan oynamasi.
        /// Akis Steam yoluyla BIREBIR ayni (once host, sonra ServerChangeScene);
        /// yalnizca transport degisiyor.
        /// </summary>
        void DrawLan(float x, float y, float w)
        {
            const float h = 52f, gap = 10f;

            MenuStyle.Fill(new Rect(x - 24f, y - 24f, w + 48f, h * 4f + gap * 6f + 130f),
                           MenuStyle.Panel);

            if (MenuStyle.Button(new Rect(x, y, w, h),
                                 "OYUN KUR (LAN)  ·  " + SelectedLabel))
                Net.LanSession.Host(TargetScene);
            y += h + gap;

            GUI.Label(new Rect(x, y, w * 0.3f, 30f), "Adres:", MenuStyle.Label);
            LanAddress = GUI.TextField(new Rect(x + w * 0.3f, y, w * 0.7f, 30f), LanAddress ?? "");
            y += 30f + gap;

            if (MenuStyle.Button(new Rect(x, y, w, h), "KATIL"))
                Net.LanSession.Join(LanAddress, 15f);
            y += h + gap;

            if (Net.LanSession.Connecting &&
                MenuStyle.Button(new Rect(x, y, w, h), "IPTAL"))
                Net.LanSession.Leave();
            else if (!Net.LanSession.Connecting)
                GUI.Label(new Rect(x, y, w, h),
                          "Ayni PC'de test: 127.0.0.1\n" +
                          "LAN'da: host'un yerel IP'si (ornek 192.168.1.20)",
                          MenuStyle.Small);
            y += h + gap;

            GUI.Label(new Rect(x, y, w, 60f),
                      "Iki editorle test: Window > Multiplayer > Multiplayer Play Mode'dan\n" +
                      "bir sanal oyuncu ac. Sanal oyuncu kendiliginden buraya baglanir;\n" +
                      "sen sadece OYUN KUR (LAN) de.",
                      MenuStyle.Small);
            y += 66f;

            if (MenuStyle.Button(new Rect(x, y, w, 48f), "GERI")) _page = Page.Root;
        }

        public static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
