using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using Mirror;
using BhopGame.Movement;
using BhopGame.Player;

namespace BhopGame.Net
{
    /// <summary>
    /// Faz 3'un bitis kriterini OLCEN kosum: iki ayri surec (host + client) baslatilir,
    /// biri hareket eder, ikisi de gordugunu bir dosyaya yazar. Sonra iki dosya
    /// karsilastirilir — "birbirini goruyor" iddiasi boylece sayiya doner.
    ///
    /// Komut satiri: -bhopRole host|client  [-bhopAddress localhost]  [-bhopLog yol]
    /// Editor'de calismaz; yalnizca build edilmis test sahnesinde is gorur.
    /// </summary>
    [DisallowMultipleComponent]
    public class NetTestHarness : MonoBehaviour
    {
        [Header("Zaman cizelgesi (sn)")]
        [Tooltip("Bu ana kadar iki oyuncu da kimseye dokunmadan bekler — ust uste durup " +
                 "birbirini itip itmediklerini olcuyoruz.")]
        public float MoveStart = 3f;

        [Tooltip("Bu andan itibaren ziplama da basili tutulur. Once yerde 250 u/s'e " +
                 "cikmak gerekiyor — duruken ziplamak bhop'ta hiz kazandirmaz, her " +
                 "hopta yalnizca tek tick yer temasi olur.")]
        public float JumpStart = 4f;

        [Tooltip("Client bu ana kadar ileri kosar.")]
        public float MoveEnd = 9f;

        [Tooltip("Kosum bu surenin sonunda biter ve surec kapanir.")]
        public float Duration = 11f;

        [Tooltip("Olcum araligi.")]
        public float SampleInterval = 0.25f;

        string _role = "host";
        string _address = "localhost";
        string _logPath;
        StringBuilder _log = new StringBuilder();
        float _t;
        float _nextSample;
        bool _finished;
        Vector3 _localSpawn;
        bool _spawnCaptured;
        float _peakSpeed;

        void Awake()
        {
            Application.runInBackground = true;
            ParseArgs();
        }

        void ParseArgs()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-bhopRole") _role = args[i + 1];
                else if (args[i] == "-bhopAddress") _address = args[i + 1];
                else if (args[i] == "-bhopLog") _logPath = args[i + 1];
                else if (args[i] == "-bhopDuration")
                    float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out Duration);
            }
            if (string.IsNullOrEmpty(_logPath))
                _logPath = Path.Combine(Application.persistentDataPath, "bhop-net-" + _role + ".log");
        }

        void Start()
        {
            var nm = NetworkManager.singleton;
            if (nm == null) { Write("!! NetworkManager yok"); Finish(); return; }

            nm.networkAddress = _address;

            if (_role == "client") nm.StartClient();
            else nm.StartHost();

            Write("# rol=" + _role + " adres=" + _address);
            Write("# " + (nm as BhopNetworkManager != null ? ((BhopNetworkManager)nm).Describe() : "?"));
            Write("# sutunlar: netTime  t  oyuncuSayisi  yerelPos  uzakPos  yerelHiz  uzakHiz");
        }

        void Update()
        {
            if (_finished) return;
            _t += Time.deltaTime;

            DriveLocalPlayer();

            if (_t >= _nextSample) { _nextSample += SampleInterval; Sample(); }
            if (_t >= Duration) Finish();
        }

        /// <summary>
        /// Yerel oyuncuyu klavye olmadan surer. PlayerController devre disi birakilir ki
        /// ayni karede iki kez AdvanceTime cagrilmasin; simulasyon yine ayni solver.
        /// </summary>
        void DriveLocalPlayer()
        {
            var np = NetworkPlayer.Local;
            if (np == null || np.Movement == null) return;

            if (np.Controller != null && np.Controller.enabled) np.Controller.enabled = false;

            if (!_spawnCaptured) { _localSpawn = np.Movement.State.Position; _spawnCaptured = true; }

            var input = MoveInput.None;
            // Sadece client kosar; host yerinde durur ki uzak hareketi net olculebilsin.
            if (_role == "client" && _t >= MoveStart && _t < MoveEnd)
            {
                input.Forward = 1f;
                input.JumpHeld = _t >= JumpStart;   // once kos, sonra hopla
            }

            np.Movement.AdvanceTime(input, Time.deltaTime);
            if (np.Movement.HorizontalSpeed > _peakSpeed) _peakSpeed = np.Movement.HorizontalSpeed;
        }

        void Sample()
        {
            var local = NetworkPlayer.Local;
            NetworkPlayer remote = null;
            for (int i = 0; i < NetworkPlayer.All.Count; i++)
                if (NetworkPlayer.All[i] != local) { remote = NetworkPlayer.All[i]; break; }

            Write(string.Format(CultureInfo.InvariantCulture,
                "{0:F3}  {1:F2}  {2}  {3}  {4}  {5:F1}  {6:F1}",
                NetworkTime.time, _t, NetworkPlayer.All.Count,
                local != null ? V(local.transform.position) : "-",
                remote != null ? V(remote.transform.position) : "-",
                local != null && local.Movement != null ? local.Movement.HorizontalSpeed : 0f,
                remote != null ? RemoteSpeed(remote) : 0f));
        }

        Vector3 _lastRemote;
        double _lastRemoteTime;

        float RemoteSpeed(NetworkPlayer remote)
        {
            Vector3 p = remote.transform.position;
            double now = NetworkTime.time;
            float dt = (float)(now - _lastRemoteTime);
            float speed = 0f;
            if (dt > 0.001f)
            {
                Vector3 d = p - _lastRemote;
                d.y = 0f;
                speed = d.magnitude / dt;
            }
            _lastRemote = p;
            _lastRemoteTime = now;
            return speed;
        }

        static string V(Vector3 v)
        {
            return string.Format(CultureInfo.InvariantCulture, "({0:F1},{1:F1},{2:F1})", v.x, v.y, v.z);
        }

        void Finish()
        {
            if (_finished) return;
            _finished = true;

            var local = NetworkPlayer.Local;
            NetworkPlayer remote = null;
            for (int i = 0; i < NetworkPlayer.All.Count; i++)
                if (NetworkPlayer.All[i] != local) { remote = NetworkPlayer.All[i]; break; }

            Write("# --- ozet ---");
            Write("# baglanti: server=" + NetworkServer.active + " client=" + NetworkClient.active +
                  " baglantiSayisi=" + (NetworkServer.active ? NetworkServer.connections.Count : 0));
            Write("# gorulen oyuncu sayisi: " + NetworkPlayer.All.Count);
            Write("# yerel en yuksek hiz : " + _peakSpeed.ToString("F1") + " u/s");
            Write("# yerel son konum : " + (local != null ? V(local.transform.position) : "-"));
            Write("# uzak son konum  : " + (remote != null ? V(remote.transform.position) : "-"));
            Write("# yerel spawn'dan sapma: " +
                  (local != null ? Vector3.Distance(local.transform.position, _localSpawn).ToString("F2") : "-"));

            if (local != null && remote != null)
            {
                // Oyuncularin birbirinden ayirt edilebildigini de olcelim.
                var la = local.GetComponent<PlayerAppearance>();
                var ra = remote.GetComponent<PlayerAppearance>();
                Write(string.Format(
                    "# yerel : slot={0} takim={1} renkIndex={2} renk={3} govdeGorunur={4}",
                    local.PlayerSlot, local.Team, local.ColorIndex,
                    la != null ? la.Color.ToString("F2") : "-",
                    local.Visual != null && local.Visual.activeSelf));
                Write(string.Format(
                    "# uzak  : slot={0} takim={1} renkIndex={2} renk={3} govdeGorunur={4}",
                    remote.PlayerSlot, remote.Team, remote.ColorIndex,
                    ra != null ? ra.Color.ToString("F2") : "-",
                    remote.Visual != null && remote.Visual.activeSelf));
                Write("# renkler farkli mi: " + (local.ColorIndex != remote.ColorIndex));

                var sync = remote.GetComponent<MirrorTransformSync>();
                Write("# uzak oyuncunun sync durumu: " + (sync != null ? sync.Describe() : "-"));
                Write("# iki oyuncu arasi mesafe: " +
                      Vector3.Distance(local.transform.position, remote.transform.position).ToString("F2"));
            }

            Flush();
            Application.Quit();
        }

        void Write(string line)
        {
            _log.AppendLine(line);
            Debug.Log("[nettest] " + line);
            if (_log.Length > 4000) Flush();
        }

        void Flush()
        {
            try
            {
                File.AppendAllText(_logPath, _log.ToString());
                _log.Length = 0;
            }
            catch (System.Exception e) { Debug.LogError("[nettest] log yazilamadi: " + e.Message); }
        }

        void OnApplicationQuit() { Flush(); }
    }
}
