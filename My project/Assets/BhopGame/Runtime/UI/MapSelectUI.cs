using UnityEngine;
using UnityEngine.InputSystem;
using Mirror;
using BhopGame.Maps;
using BhopGame.Net;
using BhopGame.Player;

namespace BhopGame.UI
{
    /// <summary>
    /// F1 ile acilan harita secim paneli. Rotasyondaki haritalari listeler; birine
    /// tiklayinca oraya gecilir (<see cref="MapFlowController.LoadMap(int)"/> →
    /// <see cref="BhopNetworkManager.TryChangeScene"/>, yani ag acikken herkes birlikte gecer).
    ///
    /// Secim yalnizca HOST'ta acik. Client listeyi gorur ama butonlari pasiftir:
    /// "sessizce hicbir sey olmuyor" yerine neden olmadigi yaziyor. Ag hic yoksa
    /// (tek basina Play) elbette secilebilir.
    ///
    /// Oyun DURDURULMAZ (Time.timeScale'e dokunulmaz) — cevrimici bir oyunda tek
    /// kisinin zamani durdurmasi anlamsizdir. Panel acikken sadece imlec serbest
    /// birakilir ve oyuncunun girdisi kesilir; aksi halde harita secerken karakter
    /// de ates ederdi.
    ///
    /// Liste CALISMA ANINDA <see cref="MapRotation"/>'dan okunur — harita sayisina
    /// ya da sirasina bagli hicbir sabit yok, yeni harita import edilince kendiliginden
    /// listede belirir.
    /// </summary>
    [DisallowMultipleComponent]
    public class MapSelectUI : MonoBehaviour
    {
        [Header("Tus")]
        [Tooltip("Paneli acar/kapatir.")]
        public Key ToggleKey = Key.F1;

        [Tooltip("Kapatilirsa tus dinlenmez (yayin build'i / lobi kontrollu oyun).")]
        public bool AllowHotkey = true;

        [Header("Yerlesim")]
        public float Width = 560f;
        public float RowHeight = 46f;
        public float RowGap = 6f;
        public float TopMargin = 80f;
        public float Padding = 22f;

        [Tooltip("Liste bundan uzun olursa kaydirilir — harita sayisi arttikca panel " +
                 "ekrandan tasmasin diye.")]
        public float MaxListHeight = 460f;

        [Header("Renkler")]
        public Color Backdrop = new Color(0f, 0f, 0f, 0.55f);
        public Color Panel = new Color(0.05f, 0.06f, 0.08f, 0.95f);

        [Tooltip("Su an oynanan haritanin satirinin arkasindaki vurgu.")]
        public Color CurrentTint = new Color(1f, 0.78f, 0.25f, 0.18f);

        public Color TitleColor = new Color(1f, 0.78f, 0.25f);
        public Color NoteColor = new Color(0.55f, 0.6f, 0.66f);

        [Header("Metinler")]
        public string Title = "HARITA SEC";
        public string CurrentSuffix = "  (oynaniyor)";
        public string ParkourTag = "PARKUR";
        public string DeathmatchTag = "DEATHMATCH";

        [Tooltip("Client'ta butonlarin neden pasif oldugunu anlatan not.")]
        public string ClientNote = "Harita secimini yalnizca oyunu kuran degistirebilir.";

        [Tooltip("Rotasyon bos ya da atanmamissa gorunen metin.")]
        public string EmptyNote = "Rotasyonda harita yok.";

        public bool Open { get; private set; }

        PauseMenuUI _pause;
        Vector2 _scroll;
        GUIStyle _tag;

        void Awake()
        {
            // Ayni HUD nesnesinde duruyor; ESC menusuyle catismamak icin ona bakiyoruz.
            _pause = GetComponent<PauseMenuUI>();
            if (_pause == null) _pause = Object.FindAnyObjectByType<PauseMenuUI>();
        }

        void OnDisable() { if (Open) SetOpen(false); }

        void Update()
        {
            var flow = MapFlowController.Instance;

            // ESC menusu acilirsa panel cekilir. Imleci KILITLEMIYORUZ: ESC menusu
            // hala acik, imleci geri kilitlemek onu kullanilamaz hale getirirdi.
            if (_pause != null && _pause.Open)
            {
                if (Open) SetOpen(false, restoreCursor: false);
                return;
            }

            // Ana menude (rotasyon disi sahnede) panel yok — MapFlowController gibi
            // bu bilesen de sahneler arasi yasiyor ve menude harita yuklemek yanlis.
            if (flow == null || !flow.InRotationScene)
            {
                if (Open) SetOpen(false);
                return;
            }

            if (!AllowHotkey) return;

            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb[ToggleKey].wasPressedThisFrame) SetOpen(!Open);
        }

        public void SetOpen(bool open) { SetOpen(open, true); }

        void SetOpen(bool open, bool restoreCursor)
        {
            Open = open;
            _scroll = Vector2.zero;

            if (open || restoreCursor) PlayerInputReader.SetCursorLocked(!open);

            var controller = ResolveController();
            if (controller != null) controller.AcceptInput = !open;
        }

        /// <summary>
        /// Girdisi kesilecek oyuncu. Ag acikken yerel ag oyuncusu, tek oyunculuda
        /// harita akisinin spawn ettigi oyuncu.
        /// </summary>
        PlayerController ResolveController()
        {
            var local = NetworkPlayer.Local;
            if (local != null && local.Controller != null) return local.Controller;

            var flow = MapFlowController.Instance;
            if (flow != null && flow.Player != null)
                return flow.Player.GetComponent<PlayerController>();

            return null;
        }

        /// <summary>
        /// Harita degistirmeye yetkimiz var mi? Ag kapaliysa tek oyunculuyuz, serbest.
        /// Acikken sadece sunucu (host) — client'in <see cref="MapFlowController.LoadMap(int)"/>
        /// cagirmasi zaten hicbir sey yapmaz, butonu pasif gostermek dogruyu soyler.
        /// </summary>
        public static bool CanChangeMap
        {
            get { return !BhopNetworkManager.NetworkActive || NetworkServer.active; }
        }

        void OnGUI()
        {
            if (!Open) return;

            var flow = MapFlowController.Instance;
            if (flow == null) return;

            EnsureStyles();

            var rotation = flow.Rotation;
            int count = rotation != null ? rotation.Count : 0;
            bool canSelect = CanChangeMap;

            MenuStyle.Fill(new Rect(0f, 0f, Screen.width, Screen.height), Backdrop);

            float listHeight = Mathf.Min(MaxListHeight, count * (RowHeight + RowGap));
            float noteHeight = canSelect ? 0f : 26f;
            float panelHeight = Padding * 2f + 40f + listHeight + noteHeight + 30f;

            float x = (Screen.width - Width) * 0.5f;
            float y = TopMargin;
            MenuStyle.Fill(new Rect(x, y, Width, panelHeight), Panel);

            float inner = Width - Padding * 2f;
            float cx = x + Padding;
            float cy = y + Padding;

            var title = MenuStyle.Label;
            title.alignment = TextAnchor.MiddleCenter;
            var oldColor = title.normal.textColor;
            title.normal.textColor = TitleColor;
            GUI.Label(new Rect(cx, cy, inner, 28f), Title, title);
            title.normal.textColor = oldColor;
            title.alignment = TextAnchor.UpperLeft;
            cy += 40f;

            if (count == 0)
            {
                GUI.Label(new Rect(cx, cy, inner, 24f), EmptyNote, MenuStyle.Small);
                return;
            }

            DrawList(rotation, flow, canSelect, new Rect(cx, cy, inner, listHeight));
            cy += listHeight + 8f;

            if (!canSelect)
            {
                var note = MenuStyle.Small;
                var oldNote = note.normal.textColor;
                note.normal.textColor = NoteColor;
                GUI.Label(new Rect(cx, cy, inner, 22f), ClientNote, note);
                note.normal.textColor = oldNote;
                cy += 24f;
            }

            GUI.Label(new Rect(cx, cy, inner, 22f),
                      ToggleKey.ToString() + " kapatir", MenuStyle.Small);
        }

        void DrawList(MapRotation rotation, MapFlowController flow, bool canSelect, Rect area)
        {
            int count = rotation.Count;
            float contentHeight = count * (RowHeight + RowGap);
            bool scrolls = contentHeight > area.height + 0.5f;

            var content = new Rect(0f, 0f, area.width - (scrolls ? 18f : 0f), contentHeight);
            _scroll = GUI.BeginScrollView(area, _scroll, content);

            float ry = 0f;
            for (int i = 0; i < count; i++)
            {
                var map = rotation.Get(i);
                if (map == null) continue;

                var row = new Rect(0f, ry, content.width, RowHeight);
                bool current = i == flow.CurrentIndex;

                if (current) MenuStyle.Fill(row, CurrentTint);

                string label = map.Label + (current ? CurrentSuffix : string.Empty);
                if (MenuStyle.Button(row, label, canSelect && !flow.Loading))
                {
                    // Ayni haritaya tekrar tiklamak sahneyi bastan yukler — istenmeyen
                    // bir "restart" olur, sadece paneli kapatiyoruz.
                    if (!current) flow.LoadMap(i);
                    SetOpen(false);
                }

                // Mod etiketi butonun UZERINE cizilir; MenuStyle.Button kendi
                // metnini ortalar, bu yuzden saga hizali ayri bir etiket kullaniyoruz.
                var tagRect = new Rect(row.x + row.width - 130f, row.y, 122f, row.height);
                GUI.Label(tagRect, map.IsDeathmatch ? DeathmatchTag : ParkourTag, _tag);

                ry += RowHeight + RowGap;
            }

            GUI.EndScrollView();
        }

        void EnsureStyles()
        {
            if (_tag == null)
                _tag = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    alignment = TextAnchor.MiddleRight,
                };

            // Renk her karede yazilir — Inspector'dan degistirilince oyun icinde
            // aninda gorunsun diye (stil bir kez kuruluyor, rengi cache'lemiyoruz).
            _tag.normal.textColor = NoteColor;
        }
    }
}
