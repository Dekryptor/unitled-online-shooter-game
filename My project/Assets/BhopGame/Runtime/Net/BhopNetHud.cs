using UnityEngine;
using UnityEngine.InputSystem;
using Mirror;

namespace BhopGame.Net
{
    /// <summary>
    /// Gecici ag paneli: Steam'de oyun kur / arkadas davet et / IP ile baglan.
    /// Faz 5'te gercek ana menu (uGUI + TextMeshPro) bunun yerini alacak —
    /// simdilik amac gorunum degil, oynanabilirlik.
    ///
    /// Butonlara tiklamak icin imlecin serbest olmasi gerekir (ESC). Tiklamaya
    /// hic guvenmemek icin ayni islerin KISAYOLLARI da var; klavye <see cref="Keyboard"/>
    /// uzerinden okunuyor, cunku proje yeni Input System'e ayarli ve eski
    /// <c>UnityEngine.Input</c> API'si bu modda istisna atar.
    /// </summary>
    [DisallowMultipleComponent]
    public class BhopNetHud : MonoBehaviour
    {
        [Header("Panel")]
        public Vector2 Origin = new Vector2(12f, 12f);
        public float Width = 340f;

        [Tooltip("Panel varsayilan olarak GIZLI. F9 gosterir/gizler — oyun ekrani temiz kalsin diye.")]
        public bool Visible;

        [Header("Kisayollar")]
        [Tooltip("Paneli ac/kapat.")]
        public Key ToggleKey = Key.F9;

        [Tooltip("Steam'de oyun kur.")]
        public Key HostSteamKey = Key.F5;

        [Tooltip("Arkadas davet et (Steam overlay).")]
        public Key InviteKey = Key.F6;

        [Tooltip("Lobiden/oyundan ayril.")]
        public Key LeaveKey = Key.F7;

        public bool AllowHotkeys = true;

        string _address = "localhost";

        void Update()
        {
            if (!AllowHotkeys) return;
            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb[ToggleKey].wasPressedThisFrame) Visible = !Visible;
            else if (kb[HostSteamKey].wasPressedThisFrame) HostSteam();
            else if (kb[InviteKey].wasPressedThisFrame) Invite();
            else if (kb[LeaveKey].wasPressedThisFrame) Leave();
        }

        // ------------------------------------------------------------------ eylemler

        public void HostSteam()
        {
            var lobby = SteamLobbyManager.Instance;
            if (lobby != null) lobby.HostLobby();
            else Debug.LogWarning("[Steam] SteamLobbyManager yok");
        }

        public void Invite()
        {
            var lobby = SteamLobbyManager.Instance;
            if (lobby != null) lobby.InviteFriends();
        }

        public void Leave()
        {
            var lobby = SteamLobbyManager.Instance;
            if (lobby != null) { lobby.Leave(); return; }

            var nm = NetworkManager.singleton;
            if (nm == null) return;
            if (NetworkServer.active && NetworkClient.isConnected) nm.StopHost();
            else if (NetworkClient.isConnected) nm.StopClient();
            else if (NetworkServer.active) nm.StopServer();
        }

        // ------------------------------------------------------------------ cizim

        void OnGUI()
        {
            if (!Visible) return;

            var lobby = SteamLobbyManager.Instance;
            GUILayout.BeginArea(new Rect(Origin.x, Origin.y, Width, 300f), GUI.skin.box);

            GUILayout.Label(SteamRuntime.Describe());
            GUILayout.Label("transport: " + (BhopNetworkManager.ActiveTransportName ?? "?"));
            if (lobby != null) GUILayout.Label("lobi: " + lobby.Status);

            GUILayout.Space(6f);

            if (!NetworkServer.active && !NetworkClient.active)
            {
                if (SteamRuntime.Ready)
                {
                    if (GUILayout.Button("[F5] Steam'de oyun kur")) HostSteam();
                    GUILayout.Label("Sana davet gelirse otomatik baglanirsin.");
                    GUILayout.Space(4f);
                }

                GUILayout.Label("— ya da IP ile —");
                GUILayout.BeginHorizontal();
                // Bu panel de LanSession/Steam ile AYNI govdeden gecmeli
                // (NetSession): dogrudan StartHost/StartClient cagirmak
                // EnsureReady ve transport secimini atlar.
                if (GUILayout.Button("Host")) LanSession.Host(LanSession.DefaultScene());
                if (GUILayout.Button("Baglan")) LanSession.Join(_address);
                GUILayout.EndHorizontal();
                _address = GUILayout.TextField(_address);
            }
            else
            {
                string role = NetworkServer.active && NetworkClient.active ? "HOST"
                            : NetworkServer.active ? "SUNUCU" : "CLIENT";
                GUILayout.Label(role + " — baglanti: " +
                                (NetworkServer.active ? NetworkServer.connections.Count.ToString() : "1"));

                if (NetworkServer.active && SteamRuntime.Ready && lobby != null && lobby.InLobby)
                    if (GUILayout.Button("[F6] Arkadas davet et (Steam overlay)")) Invite();

                if (GUILayout.Button("[F7] Ayril")) Leave();

                if (NetworkServer.active) GUILayout.Label("F1/F3: harita degistir (sadece host)");
            }

            GUILayout.Space(4f);
            GUILayout.Label("F9: bu paneli gizle  •  ESC: imleci serbest birak");
            GUILayout.EndArea();
        }
    }
}
