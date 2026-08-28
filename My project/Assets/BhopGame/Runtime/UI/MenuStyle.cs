using UnityEngine;

namespace BhopGame.UI
{
    /// <summary>
    /// Menulerin ortak gorunumu. Iki menu de (ana menu + ESC) buradan cizilir,
    /// boylece renk/yazi tipi tek yerden degisir.
    /// </summary>
    public static class MenuStyle
    {
        public static readonly Color Accent = new Color(1f, 0.78f, 0.25f);
        public static readonly Color Text = new Color(0.92f, 0.94f, 0.96f);
        public static readonly Color Dim = new Color(0.55f, 0.60f, 0.66f);
        public static readonly Color Panel = new Color(0.05f, 0.06f, 0.08f, 0.93f);
        public static readonly Color ButtonIdle = new Color(0.11f, 0.13f, 0.16f, 0.95f);
        public static readonly Color ButtonHover = new Color(0.18f, 0.21f, 0.26f, 0.98f);

        static Texture2D _white;
        static GUIStyle _title, _button, _label, _small;

        public static Texture2D White
        {
            get
            {
                if (_white == null) _white = Texture2D.whiteTexture;
                return _white;
            }
        }

        public static GUIStyle Title
        {
            get
            {
                if (_title == null)
                    _title = new GUIStyle(GUI.skin.label)
                    {
                        fontSize = 56,
                        fontStyle = FontStyle.Bold,
                        alignment = TextAnchor.MiddleCenter,
                    };
                _title.normal.textColor = Accent;
                return _title;
            }
        }

        public static GUIStyle Label
        {
            get
            {
                if (_label == null)
                    _label = new GUIStyle(GUI.skin.label) { fontSize = 18 };
                _label.normal.textColor = Text;
                return _label;
            }
        }

        public static GUIStyle Small
        {
            get
            {
                if (_small == null)
                    _small = new GUIStyle(GUI.skin.label) { fontSize = 14 };
                _small.normal.textColor = Dim;
                return _small;
            }
        }

        public static GUIStyle ButtonStyle
        {
            get
            {
                if (_button == null)
                    _button = new GUIStyle(GUI.skin.label)
                    {
                        fontSize = 22,
                        alignment = TextAnchor.MiddleCenter,
                    };
                return _button;
            }
        }

        public static void Fill(Rect r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, White);
            GUI.color = old;
        }

        /// <summary>Basit ama duzgun gorunen bir buton. Uzerine gelince aydinlanir.</summary>
        public static bool Button(Rect r, string label, bool enabled = true)
        {
            bool hover = enabled && r.Contains(Event.current.mousePosition);

            Fill(r, enabled ? (hover ? ButtonHover : ButtonIdle) : new Color(0.08f, 0.09f, 0.1f, 0.7f));
            Fill(new Rect(r.x, r.y, 3f, r.height), enabled && hover ? Accent : Dim * 0.5f);

            var style = ButtonStyle;
            style.normal.textColor = !enabled ? Dim * 0.7f : (hover ? Accent : Text);
            GUI.Label(r, label, style);

            return enabled && GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        /// <summary>Etiketli kaydiraç. Degeri doner.</summary>
        public static float Slider(Rect r, string label, float value, float min, float max, string format = "F2")
        {
            GUI.Label(new Rect(r.x, r.y, r.width * 0.45f, r.height), label, Label);

            var barRect = new Rect(r.x + r.width * 0.45f, r.y + r.height * 0.3f,
                                   r.width * 0.4f, r.height * 0.4f);
            float result = GUI.HorizontalSlider(barRect, value, min, max);

            var valueStyle = Label;
            valueStyle.alignment = TextAnchor.MiddleRight;
            GUI.Label(new Rect(r.x + r.width * 0.87f, r.y, r.width * 0.13f, r.height),
                      result.ToString(format), valueStyle);
            valueStyle.alignment = TextAnchor.UpperLeft;

            return result;
        }
    }
}
