using UnityEngine;
using BhopGame.Weapons;

namespace BhopGame.UI
{
    /// <summary>
    /// Dovus HUD'u: nisangah (crosshair), can ve mermi.
    ///
    /// Nisangah **dinamiktir**: silahin o anki yayilimi kadar acilir. Comelip
    /// durunca kapanir (atis dumduz gider), bhop yaparken acilir. Yani ekranda
    /// gordugun sey silahin gercek dogrulugudur.
    ///
    /// OnGUI ile ciziliyor — boylece prefab'da tek bir bilesen var, tum ayarlar
    /// Inspector'dan degistirilebiliyor, ayri bir Canvas kurmaya gerek yok.
    /// </summary>
    [DisallowMultipleComponent]
    public class CombatHud : MonoBehaviour
    {
        [Header("Hedef (bos ise yerel oyuncu bulunur)")]
        public DualRevolver Weapon;
        public PlayerHealth Health;

        [Header("Nisangah (RDR2 / GTA5 tarzi)")]
        public bool ShowCrosshair = true;

        [Tooltip("Cizgilerin rengi — ince beyaz.")]
        public Color CrosshairColor = new Color(1f, 1f, 1f, 0.92f);

        [Tooltip("Arkasindaki koyu golge. Beyaz duvarda nisangahin kaybolmasini engeller — " +
                 "RDR2/GTA'daki nisangahlarin okunakli olmasinin sebebi tam olarak budur.")]
        public Color OutlineColor = new Color(0f, 0f, 0f, 0.55f);

        [Tooltip("Golgenin cizgiden kac piksel tasacagi.")]
        public float OutlineWidth = 1f;

        [Tooltip("Cizgi kalinligi (piksel).")]
        public float Thickness = 2f;

        [Tooltip("Cizgi uzunlugu (piksel).")]
        public float Length = 6f;

        [Tooltip("Merkeze en yakin bosluk (piksel) — yayilim 0 iken.")]
        public float MinGap = 4f;

        [Tooltip("1 derece yayilim kac piksel bosluk demek.")]
        public float PixelsPerDegree = 26f;

        [Tooltip("Ortada nokta olsun mu?")]
        public bool CenterDot = true;

        [Header("Isabet isareti (hitmarker)")]
        [Tooltip("Govdeden vurunca yanip sonen carpi.")]
        public Color BodyHitColor = Color.white;

        [Tooltip("Kafadan vurunca yanip sonen carpi.")]
        public Color HeadHitColor = new Color(1f, 0.25f, 0.2f);

        [Tooltip("Carpinin ekranda kalma suresi (sn).")]
        public float HitMarkerDuration = 0.35f;

        [Tooltip("Carpinin kol uzunlugu (piksel).")]
        public float HitMarkerSize = 11f;

        [Tooltip("Carpinin merkeze uzakligi (piksel).")]
        public float HitMarkerGap = 5f;

        [Header("Lobi bildirimi")]
        [Tooltip("Steam lobi durumunu ekranin ustunde gosterir. Menudeki mesaj sahne " +
                 "degisince kayboluyordu; oyuncu lobinin acilip acilmadigini goremiyordu.")]
        public bool ShowLobbyStatus = true;

        [Tooltip("Bildirimin ekranda kalma suresi (sn).")]
        public float LobbyStatusDuration = 6f;

        float _hitTimer;
        bool _hitWasHead;
        DualRevolver _boundWeapon;

        [Header("Hasar alinca ekran")]
        [Tooltip("Vurulunca ekranin kenarlarindan yayilan kirmizilik.")]
        public Color DamageTint = new Color(0.65f, 0.02f, 0.02f);

        [Tooltip("Kizarmanin sonme suresi (sn).")]
        public float DamageFlashDuration = 0.7f;

        [Tooltip("Can dustukce ekranda kalici bir kirmizilik olsun mu? " +
                 "(CS'te yok ama olumun yaklastigini anlamayi kolaylastiriyor)")]
        public bool LowHealthTint = true;

        string _lobbyStatus = "";
        float _lobbyStatusTimer;
        Net.SteamLobbyManager _boundLobby;

        float _damageFlash;
        PlayerHealth _boundHealth;
        Texture2D _vignette;

        [Header("Can / mermi")]
        public bool ShowStats = true;
        public Color HealthColor = new Color(1f, 0.95f, 0.9f);
        public Color LowHealthColor = new Color(1f, 0.3f, 0.25f);
        public Color AmmoColor = new Color(1f, 0.85f, 0.35f);

        [Tooltip("Ekran kenarindan bosluk (piksel).")]
        public float Margin = 28f;

        public int StatFontSize = 34;

        [Header("Can bari")]
        [Tooltip("Sol altta can bari cizilsin mi?")]
        public bool ShowHealthBar = true;

        public float BarWidth = 240f;
        public float BarHeight = 14f;

        [Tooltip("Barin arkasindaki koyu cerceve kalinligi (piksel).")]
        public float BarBorder = 2f;

        [Tooltip("Bos kismin rengi.")]
        public Color BarBackColor = new Color(0f, 0f, 0f, 0.6f);

        [Tooltip("Cercevenin rengi — acik zeminde bar kaybolmasin diye " +
                 "nisangahtaki golge numarasinin aynisi.")]
        public Color BarOutlineColor = new Color(0f, 0f, 0f, 0.75f);

        [Header("Can bari — gecikmeli hasar (chip)")]
        [Tooltip("Can dusunce ANINDA dusen barin arkasinda yavasca yetisen soluk bar. " +
                 "Ne kadar hasar aldigini gozle gormeyi sagliyor (Overwatch/Apex).")]
        public bool ShowChipDamage = true;

        public Color BarChipColor = new Color(0.95f, 0.85f, 0.85f, 0.45f);

        [Tooltip("Hasardan kac saniye sonra soluk bar yetismeye baslar.")]
        public float ChipDelay = 0.45f;

        [Tooltip("Soluk barin yetisme hizi (saniyede kac can).")]
        public float ChipSpeed = 70f;

        [Header("Can bari — renkler")]
        [Tooltip("Tam candayken.")]
        public Color BarHighColor = new Color(0.75f, 0.98f, 0.78f);

        [Tooltip("Orta canda.")]
        public Color BarMidColor = new Color(1f, 0.8f, 0.25f);

        [Tooltip("Dusuk canda.")]
        public Color BarLowColor = new Color(1f, 0.25f, 0.2f);

        [Tooltip("Renk gecisinin orta noktasi (0..1 can).")]
        [Range(0.05f, 0.95f)] public float BarMidPoint = 0.5f;

        [Tooltip("Can yenilenirken barin akacagi renk. PlayerHealth.Regenerating " +
                 "bunun icin var — yenilenmenin GORULMESI gerekiyor.")]
        public Color BarRegenColor = new Color(0.45f, 0.95f, 1f);

        [Tooltip("Spawn korumasi acikken barin kenarina vurulan renk.")]
        public Color BarProtectedColor = new Color(0.5f, 0.8f, 1f, 0.9f);

        [Header("Can bari — dusuk can nabzi")]
        [Tooltip("Bu canin altinda bar (ve ekran vinyeti) nabiz gibi atar.")]
        [Range(0f, 1f)] public float PulseThreshold = 0.3f;

        [Tooltip("Nabiz hizi (Hz'e yakin).")]
        public float PulseSpeed = 4.5f;

        [Tooltip("Nabzin parlaklik genligi (0 = kapali).")]
        [Range(0f, 1f)] public float PulseAmount = 0.3f;

        [Header("Gamefeel")]
        [Tooltip("Rakibi vurunca nisangah kisa sureligine acilir — vurusun HISSEDILMESI " +
                 "isabet isaretinden once gelir.")]
        public float HitCrosshairKick = 5f;

        [Tooltip("Nisangah tepkisinin sonme hizi (1/sn).")]
        public float HitCrosshairRecovery = 9f;

        [Tooltip("Oldurunce ekranin ortasinda kisa bir onay parlamasi.")]
        public bool ShowKillConfirm = true;

        public Color KillConfirmColor = new Color(1f, 0.35f, 0.25f);
        public float KillConfirmDuration = 0.6f;
        public float KillConfirmSize = 22f;

        Texture2D _white;
        GUIStyle _statStyle;
        float _smoothGap;

        // --- can barinin animasyon durumu (hepsi 0..MaxHealth olcegin de) ---
        float _barHealth;        // ANINDA takip eden on bar
        float _chipHealth;       // yavasca yetisen soluk bar
        float _chipHold;         // yetismeye baslamadan onceki bekleme
        float _lastSeenHealth = -1f;

        float _hitKick;          // nisangahin vurus tepkisi (piksel)
        float _killFlash;        // oldurme onayi (0..1)
        int _lastKills = -1;

        void Awake()
        {
            _white = Texture2D.whiteTexture;
        }

        void Update()
        {
            if (_hitTimer > 0f) _hitTimer -= Time.deltaTime;

            if (Weapon == null || Health == null)
            {
                var local = Net.NetworkPlayer.Local;
                if (local == null) return;

                if (Weapon == null) Weapon = local.GetComponent<DualRevolver>();
                if (Health == null) Health = local.GetComponent<PlayerHealth>();
            }

            // Isabet olayina abone ol (oyuncu yeniden dogunca silah degisebilir).
            if (Weapon != _boundWeapon)
            {
                if (_boundWeapon != null) _boundWeapon.Hit -= OnHit;
                _boundWeapon = Weapon;
                if (_boundWeapon != null) _boundWeapon.Hit += OnHit;
            }

            BindLobby();
            if (_lobbyStatusTimer > 0f) _lobbyStatusTimer -= Time.deltaTime;

            if (Health != _boundHealth)
            {
                if (_boundHealth != null) _boundHealth.Damaged -= OnDamaged;
                _boundHealth = Health;
                if (_boundHealth != null) _boundHealth.Damaged += OnDamaged;

                // Oyuncu degisti: bar animasyonu eski oyuncunun canindan devam etmesin.
                _lastSeenHealth = -1f;
                _lastKills = -1;
            }

            if (_damageFlash > 0f)
                _damageFlash = Mathf.MoveTowards(_damageFlash, 0f,
                                                 Time.deltaTime / Mathf.Max(0.01f, DamageFlashDuration));

            UpdateHealthBar();
            UpdateKillConfirm();

            // Vurus tepkisi ussel soner: once hizli, sonda yavas. Dogrusal sonum
            // nisangahi "zip-zip" ettiriyordu.
            if (_hitKick > 0.01f)
                _hitKick *= Mathf.Exp(-Mathf.Max(0.01f, HitCrosshairRecovery) * Time.deltaTime);
            else
                _hitKick = 0f;
        }

        /// <summary>
        /// Can barinin iki katmani. On bar cani ANINDA takip eder (vurusun sert
        /// hissedilmesi icin), soluk "chip" bar kisa bir beklemeden sonra yavasca
        /// yetisir — boylece ne kadar hasar yedigin gozle okunuyor.
        /// Can ARTIYORSA (yenilenme/dogus) chip aninda yakalanir, yoksa yenilenirken
        /// soluk bar geride kalip yaniltici bir bosluk gosterirdi.
        /// </summary>
        void UpdateHealthBar()
        {
            if (Health == null) { _lastSeenHealth = -1f; return; }

            float h = Health.Health;

            if (_lastSeenHealth < 0f)
            {
                // Ilk kare (ya da oyuncu degisti): animasyonsuz otur.
                _barHealth = _chipHealth = h;
                _lastSeenHealth = h;
                return;
            }

            if (h < _lastSeenHealth) _chipHold = ChipDelay;      // hasar aldik
            else if (h > _lastSeenHealth) _chipHealth = h;       // yenilendik/dogduk
            _lastSeenHealth = h;

            _barHealth = h;

            if (_chipHold > 0f) _chipHold -= Time.deltaTime;
            else _chipHealth = Mathf.MoveTowards(_chipHealth, h, ChipSpeed * Time.deltaTime);

            if (_chipHealth < h) _chipHealth = h;
        }

        /// <summary>
        /// Oldurme onayi. Ayri bir olay yok — <see cref="PlayerHealth.Kills"/> bir
        /// SyncVar ve zaten sunucudan geliyor; artisini izlemek yeni ag trafigi
        /// gerektirmeyen en ucuz yol.
        /// </summary>
        void UpdateKillConfirm()
        {
            if (Health == null) { _lastKills = -1; return; }

            if (_lastKills < 0) _lastKills = Health.Kills;
            else if (Health.Kills > _lastKills)
            {
                _lastKills = Health.Kills;
                _killFlash = 1f;
            }

            if (_killFlash > 0f)
                _killFlash = Mathf.MoveTowards(_killFlash, 0f,
                                               Time.deltaTime / Mathf.Max(0.01f, KillConfirmDuration));
        }

        void OnDamaged(float amount)
        {
            // Buyuk hasar daha cok kizartir; kucuk hasar da gorunur olsun diye taban var.
            _damageFlash = Mathf.Clamp01(0.45f + amount / 100f);
        }

        void BindLobby()
        {
            var lobby = Net.SteamLobbyManager.Instance;
            if (lobby == _boundLobby) return;

            if (_boundLobby != null) _boundLobby.StatusChanged -= OnLobbyStatus;
            _boundLobby = lobby;
            if (_boundLobby != null) _boundLobby.StatusChanged += OnLobbyStatus;
        }

        void OnLobbyStatus(string status)
        {
            _lobbyStatus = status;
            _lobbyStatusTimer = LobbyStatusDuration;
        }

        void OnDestroy()
        {
            if (_boundWeapon != null) _boundWeapon.Hit -= OnHit;
            if (_boundLobby != null) _boundLobby.StatusChanged -= OnLobbyStatus;
            if (_boundHealth != null) _boundHealth.Damaged -= OnDamaged;
        }

        void OnHit(bool headshot)
        {
            _hitWasHead = headshot;
            _hitTimer = HitMarkerDuration;
            _hitKick = HitCrosshairKick;   // nisangah bir an acilir — vurusun kendisi hissedilsin
        }

        void OnGUI()
        {
            // HUD prefab'i DontDestroyOnLoad — menuye donunce de cizmeye devam
            // ediyordu. En gorunur belirtisi menunun ortasinda kalan nisangahti.
            if (!HudGate.InGame) return;

            DrawDamageOverlay();
            if (ShowCrosshair) DrawCrosshair();
            if (ShowStats) DrawStats();
            if (ShowLobbyStatus) DrawLobbyStatus();
        }

        /// <summary>
        /// Hasar alinca ekran. Iki katman var:
        ///  - kenarlardan iceri yayilan kirmizi bir vinyet (vurus ani)
        ///  - can dustukce artan kalici hafif kirmizilik (olum yaklasiyor)
        ///
        /// Vinyet dokusu bir kez uretilip saklaniyor; her karede uretmek cop toplayiciyi
        /// bogar.
        /// </summary>
        void DrawDamageOverlay()
        {
            float lowHealth = 0f;
            if (LowHealthTint && Health != null && !Health.Dead)
            {
                lowHealth = Mathf.Clamp01(1f - Health.Normalized / 0.5f) * 0.35f;

                // Esigin altinda vinyet nabiz gibi atar — "olmek uzeresin" mesaji
                // sayiya bakmadan, cevre gorusle okunuyor.
                if (Health.Normalized < PulseThreshold)
                    lowHealth *= 1f + Mathf.Sin(Time.time * PulseSpeed * Mathf.PI) * PulseAmount;
            }

            float strength = Mathf.Max(_damageFlash, lowHealth);
            if (Health != null && Health.Dead) strength = 0.8f;
            if (strength <= 0.001f) return;

            EnsureVignette();

            Color old = GUI.color;
            var c = DamageTint;
            c.a = strength;
            GUI.color = c;
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _vignette);
            GUI.color = old;
        }

        /// <summary>Ortasi saydam, kenarlari dolu bir vinyet dokusu.</summary>
        void EnsureVignette()
        {
            if (_vignette != null) return;

            const int size = 64;
            _vignette = new Texture2D(size, size, TextureFormat.RGBA32, false);
            _vignette.wrapMode = TextureWrapMode.Clamp;

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // Merkeze uzaklik 0..1; kenara dogru hizla dolar.
                float dx = (x / (size - 1f)) * 2f - 1f;
                float dy = (y / (size - 1f)) * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) / 1.414f;
                float a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((d - 0.35f) / 0.65f));
                _vignette.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            _vignette.Apply();
        }

        /// <summary>Steam lobi durumu — ustte, birkac saniye gorunup kaybolur.</summary>
        void DrawLobbyStatus()
        {
            if (_lobbyStatusTimer <= 0f || string.IsNullOrEmpty(_lobbyStatus)) return;

            if (_statStyle == null) _statStyle = new GUIStyle(GUI.skin.label);
            _statStyle.fontSize = 20;
            _statStyle.fontStyle = FontStyle.Bold;
            _statStyle.alignment = TextAnchor.MiddleCenter;

            float alpha = Mathf.Clamp01(_lobbyStatusTimer);
            _statStyle.normal.textColor = new Color(1f, 0.85f, 0.35f, alpha);

            var r = new Rect(0f, 46f, Screen.width, 30f);

            Color old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.5f * alpha);
            GUI.DrawTexture(new Rect(Screen.width * 0.25f, 44f, Screen.width * 0.5f, 34f), _white);
            GUI.color = old;

            GUI.Label(r, _lobbyStatus, _statStyle);
        }

        // ------------------------------------------------------------------ nisangah

        void DrawCrosshair()
        {
            float spread = Weapon != null ? Weapon.CurrentSpread : 0f;
            float targetGap = MinGap + spread * PixelsPerDegree;

            // Yumusak takip: her atista zıplayan bir nisangah okunmuyor.
            _smoothGap = Mathf.Lerp(_smoothGap, targetGap, 1f - Mathf.Exp(-14f * Time.deltaTime));

            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;

            // Vurus tepkisi yumusatmanin USTUNE eklenir; yoksa lerp onu yutardi.
            float g = _smoothGap + _hitKick;
            float t = Thickness;
            float L = Length;

            var arms = new Rect[]
            {
                new Rect(cx - g - L,    cy - t * 0.5f, L, t),   // sol
                new Rect(cx + g,        cy - t * 0.5f, L, t),   // sag
                new Rect(cx - t * 0.5f, cy - g - L,    t, L),   // ust
                new Rect(cx - t * 0.5f, cy + g,        t, L),   // alt
            };
            var dot = new Rect(cx - t * 0.5f, cy - t * 0.5f, t, t);

            // ONCE koyu golge (biraz buyutulmus), SONRA beyaz cizgi ustune.
            // Iki gecis olmasi sart: tek renkli bir nisangah acik zeminde kayboluyor.
            Color old = GUI.color;

            GUI.color = OutlineColor;
            for (int i = 0; i < arms.Length; i++) GUI.DrawTexture(Grow(arms[i], OutlineWidth), _white);
            if (CenterDot) GUI.DrawTexture(Grow(dot, OutlineWidth), _white);

            GUI.color = CrosshairColor;
            for (int i = 0; i < arms.Length; i++) GUI.DrawTexture(arms[i], _white);
            if (CenterDot) GUI.DrawTexture(dot, _white);

            GUI.color = old;

            DrawHitMarker(cx, cy);
            if (ShowKillConfirm) DrawKillConfirm(cx, cy);
        }

        /// <summary>
        /// Oldurme onayi: isabet carpisinin buyugu, disari acilarak soner.
        /// Kill feed "kimi oldurdun" yazar; buradaki is o degil, oldurmenin
        /// ANINDA hissedilmesi. Sunucunun feed satiri gelene kadar beklemiyoruz.
        /// </summary>
        void DrawKillConfirm(float cx, float cy)
        {
            if (_killFlash <= 0f) return;

            float fade = Mathf.Clamp01(_killFlash);
            float g = HitMarkerGap + (1f - fade) * 14f;   // sonerken disari acilir
            float L = KillConfirmSize;
            float t = Thickness + 1f;

            Color c = KillConfirmColor;
            c.a *= fade;

            Color old = GUI.color;
            var matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, new Vector2(cx, cy));

            var arms = new Rect[]
            {
                new Rect(cx - g - L,    cy - t * 0.5f, L, t),
                new Rect(cx + g,        cy - t * 0.5f, L, t),
                new Rect(cx - t * 0.5f, cy - g - L,    t, L),
                new Rect(cx - t * 0.5f, cy + g,        t, L),
            };

            GUI.color = new Color(0f, 0f, 0f, OutlineColor.a * fade);
            for (int i = 0; i < arms.Length; i++) GUI.DrawTexture(Grow(arms[i], OutlineWidth), _white);

            GUI.color = c;
            for (int i = 0; i < arms.Length; i++) GUI.DrawTexture(arms[i], _white);

            GUI.matrix = matrix;
            GUI.color = old;
        }

        static Rect Grow(Rect r, float by)
        {
            return new Rect(r.x - by, r.y - by, r.width + by * 2f, r.height + by * 2f);
        }

        /// <summary>
        /// Isabet carpisi: govdeden beyaz, kafadan kirmizi. Sonerek kayboluyor,
        /// boylece pes pese atislarda her biri ayri ayri okunuyor.
        /// </summary>
        void DrawHitMarker(float cx, float cy)
        {
            if (_hitTimer <= 0f) return;

            float fade = Mathf.Clamp01(_hitTimer / HitMarkerDuration);
            Color c = _hitWasHead ? HeadHitColor : BodyHitColor;
            c.a *= fade;

            // Sonerken hafifce disari acilir — vurus hissini guclendiriyor.
            float g = HitMarkerGap + (1f - fade) * 3f;
            float L = HitMarkerSize;
            float t = Thickness;

            Color old = GUI.color;
            var matrix = GUI.matrix;

            // Carpi = 45 derece dondurulmus arti.
            GUIUtility.RotateAroundPivot(45f, new Vector2(cx, cy));

            var arms = new Rect[]
            {
                new Rect(cx - g - L,    cy - t * 0.5f, L, t),
                new Rect(cx + g,        cy - t * 0.5f, L, t),
                new Rect(cx - t * 0.5f, cy - g - L,    t, L),
                new Rect(cx - t * 0.5f, cy + g,        t, L),
            };

            GUI.color = new Color(0f, 0f, 0f, OutlineColor.a * fade);
            for (int i = 0; i < arms.Length; i++) GUI.DrawTexture(Grow(arms[i], OutlineWidth), _white);

            GUI.color = c;
            for (int i = 0; i < arms.Length; i++) GUI.DrawTexture(arms[i], _white);

            GUI.matrix = matrix;
            GUI.color = old;
        }

        // ------------------------------------------------------------------ can / mermi

        void DrawStats()
        {
            if (_statStyle == null)
            {
                _statStyle = new GUIStyle(GUI.skin.label);
                _statStyle.fontStyle = FontStyle.Bold;
            }
            _statStyle.fontSize = StatFontSize;

            // Bar en altta, sayi onun ustunde. Ikisi ayni x'ten hizali olunca
            // goz tek bir yere bakiyor.
            float barY = Screen.height - Margin - BarHeight;
            float y = barY - StatFontSize - 6f;

            if (Health != null)
            {
                if (ShowHealthBar) DrawHealthBar(Margin, barY);

                // Sayi kullanicinin ayarladigi renkleri kullanir (bar kendi gecisini yapar).
                bool low = Health.Normalized < 0.34f;
                _statStyle.normal.textColor = low ? LowHealthColor : HealthColor;
                _statStyle.alignment = TextAnchor.MiddleLeft;

                // "OLDUN" yazisi KALDIRILDI. Oldugunu artik kamera soyluyor:
                // <see cref="Weapons.PlayerDeathEffects"/> kamerayi govdeden
                // kopariyor ve yere savuruyor, silahlar elden dusuyor. Ustune bir de
                // yazi koymak hem gereksiz hem de o ani okunmaz kiliyordu.
                string text = Mathf.CeilToInt(Health.Health).ToString();
                if (Health.Protected) text += "  KORUMALI";

                Shadowed(new Rect(Margin, y, 420f, StatFontSize + 8f), text, _statStyle);
            }

            if (Weapon != null)
            {
                _statStyle.normal.textColor = AmmoColor;
                _statStyle.alignment = TextAnchor.MiddleRight;

                // Iki el ayri sayilir: sol tik sol silahi, sag tik sag silahi atesler.
                string text = Weapon.Reloading
                    ? "dolduruluyor..."
                    : Weapon.AmmoLeft + " | " + Weapon.AmmoRight;

                Shadowed(new Rect(Screen.width - Margin - 420f, y, 420f, StatFontSize + 8f),
                         text, _statStyle);
            }
        }

        /// <summary>
        /// Yaziyi once koyu bir kopyayla, sonra kendi rengiyle cizer.
        /// Nisangahtaki golge numarasinin aynisi: tek renkli yazi acik zeminde
        /// (dust2'nin kumu, neon haritanin duvarlari) tamamen kayboluyor.
        /// </summary>
        void Shadowed(Rect r, string text, GUIStyle style)
        {
            Color own = style.normal.textColor;

            var shadow = OutlineColor;
            shadow.a = Mathf.Max(shadow.a, 0.7f) * own.a;
            style.normal.textColor = shadow;

            float d = Mathf.Max(1f, OutlineWidth);
            GUI.Label(new Rect(r.x + d, r.y + d, r.width, r.height), text, style);

            style.normal.textColor = own;
            GUI.Label(r, text, style);
        }

        /// <summary>Cana gore bar rengi: tam canda yesil, ortada sari, dipte kirmizi.</summary>
        Color BarColorFor(float normalized)
        {
            float mid = Mathf.Clamp(BarMidPoint, 0.05f, 0.95f);
            return normalized >= mid
                ? Color.Lerp(BarMidColor, BarHighColor, Mathf.InverseLerp(mid, 1f, normalized))
                : Color.Lerp(BarLowColor, BarMidColor, Mathf.InverseLerp(0f, mid, normalized));
        }

        /// <summary>
        /// Can bari. Ust uste dort katman:
        ///  1. koyu cerceve (acik zeminde barin kayboldugu sorunu)
        ///  2. bos zemin
        ///  3. soluk "chip" bar — yavasca yetisir, ne kadar hasar yedigini gosterir
        ///  4. asil bar — cana gore renk degistirir, yenilenirken farkli akar
        /// </summary>
        void DrawHealthBar(float x, float y)
        {
            float max = Health.MaxHealth <= 0f ? 1f : Health.MaxHealth;
            float w = BarWidth;
            float h = BarHeight;

            Color old = GUI.color;

            // 1 + 2: cerceve ve zemin
            GUI.color = BarOutlineColor;
            GUI.DrawTexture(Grow(new Rect(x, y, w, h), BarBorder), _white);
            GUI.color = BarBackColor;
            GUI.DrawTexture(new Rect(x, y, w, h), _white);

            // 3: gecikmeli hasar
            if (ShowChipDamage && _chipHealth > _barHealth + 0.01f)
            {
                float from = Mathf.Clamp01(_barHealth / max) * w;
                float to = Mathf.Clamp01(_chipHealth / max) * w;
                GUI.color = BarChipColor;
                GUI.DrawTexture(new Rect(x + from, y, to - from, h), _white);
            }

            // 4: asil bar
            float fill = Mathf.Clamp01(_barHealth / max) * w;
            if (fill > 0f)
            {
                // Yenilenirken renk degisir — PlayerHealth.Regenerating tam olarak bunun
                // icin duruyordu; canin dolduğunu sayiya bakmadan anlamak gerekiyor.
                Color c = Health.Regenerating ? BarRegenColor : BarColorFor(_barHealth / max);

                if (_barHealth / max < PulseThreshold)
                    c *= 1f + Mathf.Sin(Time.time * PulseSpeed * Mathf.PI) * PulseAmount;

                c.a = 1f;
                GUI.color = c;
                GUI.DrawTexture(new Rect(x, y, fill, h), _white);
            }

            // Spawn korumasi: barin altina ince bir cizgi. Ekrani doldurmadan
            // "su an hasar almiyorsun" bilgisini veriyor.
            if (Health.Protected)
            {
                GUI.color = BarProtectedColor;
                GUI.DrawTexture(new Rect(x, y + h + BarBorder, w, Mathf.Max(1f, BarBorder)), _white);
            }

            GUI.color = old;
        }
    }
}
