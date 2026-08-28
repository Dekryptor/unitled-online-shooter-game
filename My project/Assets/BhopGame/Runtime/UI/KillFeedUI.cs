using UnityEngine;
using BhopGame.Net;

namespace BhopGame.UI
{
    /// <summary>
    /// Kill feed: "A → B" satirlari, ekranin SAG USTUNDE birkac saniye durur.
    ///
    /// Olayin nereden geldigini <see cref="KillFeed"/> bilir; burasi yalnizca cizer.
    /// Ayni HUD prefab'ina <see cref="CombatHud"/> ve <see cref="ScoreboardUI"/> ile
    /// yan yana konur — hepsi OnGUI, ayri Canvas gerekmiyor.
    ///
    /// Sag ust kosede: nisangah ortada, can/mermi altta, skor tablosu ortada acilir.
    /// Sag ust, deathmatch'te gozun ates ederken en az takildigi yer.
    /// </summary>
    [DisallowMultipleComponent]
    public class KillFeedUI : MonoBehaviour
    {
        [Header("Gorunurluk")]
        public bool Show = true;

        [Tooltip("Bir satirin ekranda kalma suresi (sn).")]
        public float LineDuration = 5f;

        [Tooltip("Sonmenin son kac saniyede olacagi.")]
        public float FadeDuration = 0.6f;

        [Tooltip("Ayni anda gosterilecek en fazla satir.")]
        public int MaxLines = 5;

        [Header("Yerlesim")]
        [Tooltip("Ekranin sag kenarindan bosluk (piksel).")]
        public float RightMargin = 24f;

        [Tooltip("Ekranin ust kenarindan bosluk (piksel). Lobi bildirimi 46px'te — altinda kalsin.")]
        public float TopMargin = 84f;

        public float RowHeight = 26f;

        [Tooltip("Metnin iki yanindaki bosluk. Satir genisligi metne gore hesaplanir — " +
                 "sabit bir genislik uzun Steam adlarinda tasiyordu.")]
        public float Padding = 10f;

        public int FontSize = 18;

        [Header("Renkler")]
        [Tooltip("Satirin arka plani. Alfa 0 verilirse arka plan cizilmez.")]
        public Color RowBackground = new Color(0.04f, 0.05f, 0.07f, 0.55f);

        [Tooltip("Isimlerin arasindaki ok / metin rengi.")]
        public Color SeparatorColor = new Color(0.75f, 0.8f, 0.85f);

        [Tooltip("Yerel oyuncunun karistigi satirin arka plani — kendi kill'ini gormek onemli.")]
        public Color LocalRowBackground = new Color(0.35f, 0.26f, 0.05f, 0.7f);

        [Tooltip("Olduren yoksa (dusme vb.) kullanilacak metin.")]
        public string NoKillerText = "oldu";

        [Tooltip("Isimlerin arasindaki isaret.")]
        public string Separator = "  >  ";

        GUIStyle _style;
        Texture2D _bg;

        void OnEnable()
        {
            // HUD DontDestroyOnLoad — harita degisince eski haritanin satirlari
            // yeni haritada birkac saniye asili kalirdi.
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        }

        void OnDisable()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        void OnSceneLoaded(UnityEngine.SceneManagement.Scene s,
                           UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            if (mode == UnityEngine.SceneManagement.LoadSceneMode.Single) KillFeed.Clear();
        }

        void Update()
        {
            // SyncVar izleme adimi. KillFeed acik bildirim aliyorsa kendisi erken doner.
            KillFeed.Poll();
        }

        void OnGUI()
        {
            if (!HudGate.InGame) return;
            if (!Show) return;
            if (KillFeed.Entries.Count == 0) return;

            EnsureStyles();

            float now = Time.unscaledTime;

            // En yeni ustte. Listenin sonundan geriye dogru MaxLines kadar tara.
            float y = TopMargin;
            int drawn = 0;

            for (int i = KillFeed.Entries.Count - 1; i >= 0 && drawn < MaxLines; i--)
            {
                var e = KillFeed.Entries[i];
                float age = now - e.Time;
                if (age > LineDuration) break;      // liste zaman sirali — daha eskisi de gecmistir

                float alpha = FadeDuration <= 0f
                              ? 1f
                              : Mathf.Clamp01((LineDuration - age) / FadeDuration);

                DrawRow(y, e, alpha);

                y += RowHeight + 3f;
                drawn++;
            }
        }

        /// <summary>
        /// Bir satiri cizer. **Genislik metne gore hesaplanir**, sabit degil.
        ///
        /// Eskiden arka plan kutusu sabit <c>RowWidth</c> (420 px) idi ve metin
        /// kutunun SAG kenarindan geriye dogru yaziliyordu. Isimler "Oyuncu 1" gibi
        /// kisa oldugu surece sorun cikmiyordu; Steam kullanici adlarina gecince
        /// (bazilari 20+ karakter, iki isim yan yana) metin kutunun solundan
        /// **tasip** ekrana oturmuyordu. Simdi once olculuyor, kutu ona gore
        /// aciliyor, sonra icine soldan saga yaziliyor.
        ///
        /// Ekrana sigmayan asiri uzun bir satirda kutu sol kenardan 8 px'te
        /// durduruluyor — tasmak yerine sola dogru buyur.
        /// </summary>
        void DrawRow(float y, KillFeedEntry e, float alpha)
        {
            string mid = e.NoKiller ? "  " + NoKillerText : Separator;
            string killer = e.NoKiller ? "" : e.KillerName;

            float wKiller = killer.Length > 0 ? Width(killer) : 0f;
            float wMid = Width(mid);
            float wVictim = Width(e.VictimName);

            float content = wKiller + wMid + wVictim;
            float boxW = content + Padding * 2f;

            float x = Screen.width - RightMargin - boxW;
            if (x < 8f) { x = 8f; boxW = Mathf.Min(boxW, Screen.width - 16f); }

            var box = new Rect(x, y, boxW, RowHeight);

            Color bg = e.LocalInvolved ? LocalRowBackground : RowBackground;
            if (bg.a > 0.001f)
            {
                Color old = GUI.color;
                GUI.color = new Color(bg.r, bg.g, bg.b, bg.a * alpha);
                GUI.DrawTexture(box, _bg);
                GUI.color = old;
            }

            // "Oldu" satirinda olduren yok: kurban solda, "oldu" sagda.
            float cursor = box.x + Padding;
            if (e.NoKiller)
            {
                cursor = DrawSegment(cursor, y, e.VictimName, wVictim, e.VictimColor, alpha);
                DrawSegment(cursor, y, mid, wMid, SeparatorColor, alpha);
                return;
            }

            cursor = DrawSegment(cursor, y, killer, wKiller, e.KillerColor, alpha);
            cursor = DrawSegment(cursor, y, mid, wMid, SeparatorColor, alpha);
            DrawSegment(cursor, y, e.VictimName, wVictim, e.VictimColor, alpha);
        }

        /// <summary>Metni verilen sol kenardan cizer; bir sonraki sol kenari dondurur.</summary>
        float DrawSegment(float x, float y, string text, float w, Color color, float alpha)
        {
            if (string.IsNullOrEmpty(text)) return x;
            _style.normal.textColor = new Color(color.r, color.g, color.b, alpha);
            GUI.Label(new Rect(x, y, w, RowHeight), text, _style);
            return x + w;
        }

        float Width(string text)
        {
            return string.IsNullOrEmpty(text) ? 0f : _style.CalcSize(new GUIContent(text)).x;
        }

        void EnsureStyles()
        {
            if (_bg == null) _bg = Texture2D.whiteTexture;

            if (_style == null)
                _style = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };

            _style.fontSize = FontSize;
            _style.alignment = TextAnchor.MiddleLeft;
        }
    }
}
