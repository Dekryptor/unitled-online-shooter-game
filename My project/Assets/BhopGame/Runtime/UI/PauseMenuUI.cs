using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Mirror;
using BhopGame.Net;

namespace BhopGame.UI
{
    /// <summary>
    /// Oyun ici ESC menusu. Acikken imlec serbest kalir ve oyuncunun girdisi kesilir
    /// (aksi halde menude tiklarken karakter de ates ederdi).
    ///
    /// Oyun DURDURULMAZ (Time.timeScale'e dokunulmaz): cevrimici bir oyunda tek
    /// kisinin zamani durdurmasi anlamsizdir, digerleri oynamaya devam eder.
    /// </summary>
    [DisallowMultipleComponent]
    public class PauseMenuUI : MonoBehaviour
    {
        [Header("Tus")]
        public Key ToggleKey = Key.Escape;

        [Header("Sahne")]
        [Tooltip("'Ana menuye don' hangi sahneyi acacak.")]
        public string MainMenuScene = "MainMenu";

        enum Page { Root, Settings }
        Page _page = Page.Root;

        public bool Open { get; private set; }

        void Update()
        {
            // Ana menudeyken ESC duraklatma menusunu ACMAMALI — HUD prefab'i
            // DontDestroyOnLoad oldugu icin bu bilesen menude de yasiyor.
            if (!HudGate.InGame) { if (Open) SetOpen(false); return; }

            var kb = Keyboard.current;
            if (kb == null || !kb[ToggleKey].wasPressedThisFrame) return;

            if (Open && _page == Page.Settings) { _page = Page.Root; return; }
            SetOpen(!Open);
        }

        void SetOpen(bool open)
        {
            Open = open;
            _page = Page.Root;

            Player.PlayerInputReader.SetCursorLocked(!open);

            // Menu acikken oyuncu girdi almasin.
            var local = NetworkPlayer.Local;
            if (local != null && local.Controller != null) local.Controller.AcceptInput = !open;

            if (!open)
            {
                GameSettings.Save();
                GameSettings.Apply();
            }
        }

        void OnGUI()
        {
            if (!Open || !HudGate.InGame) return;

            MenuStyle.Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.6f));

            float w = 400f;
            float x = (Screen.width - w) * 0.5f;
            float y = Screen.height * 0.28f;

            if (_page == Page.Root) DrawRoot(x, y, w);
            else DrawSettings(x, y, w);
        }

        void DrawRoot(float x, float y, float w)
        {
            const float h = 52f, gap = 10f;

            MenuStyle.Fill(new Rect(x - 24f, y - 30f, w + 48f, h * 4f + gap * 3f + 60f), MenuStyle.Panel);

            var title = MenuStyle.Label;
            title.alignment = TextAnchor.MiddleCenter;
            GUI.Label(new Rect(x, y - 26f, w, 24f), "DURAKLATILDI", title);
            title.alignment = TextAnchor.UpperLeft;

            if (MenuStyle.Button(new Rect(x, y, w, h), "DEVAM ET")) SetOpen(false);
            y += h + gap;

            if (MenuStyle.Button(new Rect(x, y, w, h), "AYARLAR")) _page = Page.Settings;
            y += h + gap;

            bool online = NetworkClient.active || NetworkServer.active;
            if (MenuStyle.Button(new Rect(x, y, w, h), online ? "OYUNDAN AYRIL" : "ANA MENU"))
                LeaveToMenu();
            y += h + gap;

            if (MenuStyle.Button(new Rect(x, y, w, h), "OYUNDAN CIK")) MainMenuUI.Quit();
        }

        void DrawSettings(float x, float y, float w)
        {
            const float h = 40f, gap = 8f;

            MenuStyle.Fill(new Rect(x - 24f, y - 24f, w + 48f, h * 4f + gap * 4f + 40f), MenuStyle.Panel);

            GameSettings.Sensitivity = MenuStyle.Slider(
                new Rect(x, y, w, h), "Fare hassasiyeti", GameSettings.Sensitivity, 0.1f, 8f);
            y += h + gap;

            GameSettings.Fov = MenuStyle.Slider(
                new Rect(x, y, w, h), "Gorus acisi (FOV)", GameSettings.Fov, 60f, 120f, "F0");
            y += h + gap;

            GameSettings.Volume = MenuStyle.Slider(
                new Rect(x, y, w, h), "Ses", GameSettings.Volume, 0f, 1f);
            y += h + gap * 2f;

            if (MenuStyle.Button(new Rect(x, y, w, 46f), "GERI"))
            {
                GameSettings.Save();
                GameSettings.Apply();
                _page = Page.Root;
            }
        }

        void LeaveToMenu()
        {
            // Once agdan temiz cikis, sonra sahne degisimi.
            if (SteamLobbyManager.Instance != null) SteamLobbyManager.Instance.Leave();
            else if (NetworkServer.active && NetworkClient.isConnected) NetworkManager.singleton.StopHost();
            else if (NetworkClient.isConnected) NetworkManager.singleton.StopClient();
            else if (NetworkServer.active) NetworkManager.singleton.StopServer();

            SetOpen(false);
            SceneManager.LoadScene(MainMenuScene, LoadSceneMode.Single);
        }
    }
}
