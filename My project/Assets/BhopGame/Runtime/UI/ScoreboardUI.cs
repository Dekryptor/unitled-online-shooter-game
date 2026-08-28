using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using BhopGame.Net;
using BhopGame.Weapons;

namespace BhopGame.UI
{
    /// <summary>
    /// TAB basili tutunca acilan skor tablosu: lobideki oyuncular, renkleri,
    /// oldurme ve olum sayilari.
    ///
    /// Renk kutucugu onemli — oyuncular birbirini renkten ayirt ediyor,
    /// tabloda ayni rengi gormek "hangisi kimdi" sorusunu bitiriyor.
    /// </summary>
    [DisallowMultipleComponent]
    public class ScoreboardUI : MonoBehaviour
    {
        [Header("Tus")]
        public Key ToggleKey = Key.Tab;

        [Tooltip("Tusa basmadan surekli goster. Yerlesimi/isimleri Editor'de " +
                 "denetlemek icin — oyunda kapali birak.")]
        public bool ForceShow;

        [Header("Yerlesim")]
        public float Width = 560f;
        public float RowHeight = 30f;
        public float TopMargin = 90f;

        [Header("Renkler")]
        public Color Background = new Color(0.04f, 0.05f, 0.07f, 0.88f);
        public Color HeaderColor = new Color(0.65f, 0.72f, 0.8f);
        public Color TextColor = Color.white;
        public Color LocalRowColor = new Color(1f, 0.85f, 0.35f);

        GUIStyle _header, _cell;
        Texture2D _bg;

        readonly List<NetworkPlayer> _sorted = new List<NetworkPlayer>();

        bool Held
        {
            get
            {
                if (ForceShow) return true;
                var kb = Keyboard.current;
                return kb != null && kb[ToggleKey].isPressed;
            }
        }

        void OnGUI()
        {
            if (!HudGate.InGame) return;
            if (!Held) return;
            if (NetworkPlayer.All == null || NetworkPlayer.All.Count == 0) return;

            EnsureStyles();
            SortPlayers();

            float x = (Screen.width - Width) * 0.5f;
            float height = RowHeight * (_sorted.Count + 2) + 16f;
            var panel = new Rect(x, TopMargin, Width, height);

            GUI.DrawTexture(panel, _bg);

            float rowY = TopMargin + 8f;
            DrawRow(x, rowY, "OYUNCU", "OLDURME", "OLUM", _header, HeaderColor);
            rowY += RowHeight * 1.4f;

            for (int i = 0; i < _sorted.Count; i++)
            {
                var p = _sorted[i];
                if (p == null) continue;

                var health = p.GetComponent<PlayerHealth>();
                bool isLocal = p == NetworkPlayer.Local;

                // Renk kutucugu — oyuncunun oyundaki rengiyle ayni.
                var appearance = p.GetComponent<Player.PlayerAppearance>();
                if (appearance != null)
                {
                    Color old = GUI.color;
                    GUI.color = appearance.Color;
                    GUI.DrawTexture(new Rect(x + 12f, rowY + 7f, 14f, 14f), Texture2D.whiteTexture);
                    GUI.color = old;
                }

                // Ad SyncVar'dan geliyor (Steam kullanici adi). Kill feed ile
                // AYNI kapidan okunuyor ki iki yerde farkli isim gorunmesin.
                string name = p.Label;
                if (isLocal) name += "  (sen)";

                DrawRow(x, rowY, name,
                        health != null ? health.Kills.ToString() : "-",
                        health != null ? health.Deaths.ToString() : "-",
                        _cell, isLocal ? LocalRowColor : TextColor);

                rowY += RowHeight;
            }
        }

        void DrawRow(float x, float y, string a, string b, string c, GUIStyle style, Color color)
        {
            style.normal.textColor = color;

            style.alignment = TextAnchor.MiddleLeft;
            GUI.Label(new Rect(x + 34f, y, Width * 0.55f, RowHeight), a, style);

            style.alignment = TextAnchor.MiddleCenter;
            GUI.Label(new Rect(x + Width * 0.60f, y, Width * 0.18f, RowHeight), b, style);
            GUI.Label(new Rect(x + Width * 0.80f, y, Width * 0.18f, RowHeight), c, style);
        }

        /// <summary>En cok oldurenden aza. Esitlikte az olen ustte.</summary>
        void SortPlayers()
        {
            _sorted.Clear();
            for (int i = 0; i < NetworkPlayer.All.Count; i++)
                if (NetworkPlayer.All[i] != null) _sorted.Add(NetworkPlayer.All[i]);

            _sorted.Sort((a, b) =>
            {
                var ha = a.GetComponent<PlayerHealth>();
                var hb = b.GetComponent<PlayerHealth>();
                int ka = ha != null ? ha.Kills : 0;
                int kb = hb != null ? hb.Kills : 0;
                if (ka != kb) return kb.CompareTo(ka);

                int da = ha != null ? ha.Deaths : 0;
                int db = hb != null ? hb.Deaths : 0;
                return da.CompareTo(db);
            });
        }

        void EnsureStyles()
        {
            if (_bg == null)
            {
                _bg = new Texture2D(1, 1);
                _bg.SetPixel(0, 0, Background);
                _bg.Apply();
            }

            if (_header == null)
            {
                _header = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold };
                _cell = new GUIStyle(GUI.skin.label) { fontSize = 17 };
            }
        }
    }
}
