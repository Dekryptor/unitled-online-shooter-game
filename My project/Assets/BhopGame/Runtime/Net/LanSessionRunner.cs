using UnityEngine;
using Mirror;

namespace BhopGame.Net
{
    /// <summary>
    /// <see cref="LanSession"/>'in zamana yayilan isleri (yeniden deneme).
    /// Statik bir sinif coroutine calistiramaz; bu gizli nesne onun icin var.
    /// </summary>
    [DisallowMultipleComponent]
    public class LanSessionRunner : MonoBehaviour
    {
        static LanSessionRunner _instance;

        /// <summary>Su an yeniden deneme donguse mi?</summary>
        public static bool Retrying { get; private set; }

        string _address;
        float _deadline;
        float _nextAttempt;
        int _attempts;

        static LanSessionRunner Ensure()
        {
            if (_instance != null) return _instance;
            var go = new GameObject("BhopLanSession");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<LanSessionRunner>();
            return _instance;
        }

        public static void BeginRetry(string address, float seconds)
        {
            var r = Ensure();
            r._address = address;
            r._deadline = Time.realtimeSinceStartup + seconds;
            r._nextAttempt = 0f;
            r._attempts = 0;
            Retrying = true;
        }

        public static void CancelRetry()
        {
            Retrying = false;
            if (_instance != null) _instance._deadline = 0f;
        }

        void Update()
        {
            if (!Retrying) return;

            // Basarili: Mirror baglandi.
            if (NetworkClient.isConnected)
            {
                Retrying = false;
                LanSession.SetStatus("baglandi (" + _address + ", " + _attempts + ". deneme)");
                return;
            }

            // Baglanti kurulmayi bekliyor — bir sonraki denemeyi yapma.
            if (NetworkClient.active && Time.realtimeSinceStartup < _nextAttempt) return;

            if (Time.realtimeSinceStartup > _deadline)
            {
                Retrying = false;
                if (NetworkClient.active) NetworkManager.singleton.StopClient();
                LanSession.SetStatus("baglanilamadi: " + _address + " (" + _attempts + " deneme)");
                return;
            }

            if (Time.realtimeSinceStartup < _nextAttempt) return;

            var nm = NetworkManager.singleton;
            if (nm == null) return;

            // Onceki yarim kalan denemeyi kapat — Mirror ayni anda iki
            // StartClient'i kaldirmiyor, ikincisi sessizce hicbir sey yapiyor.
            if (NetworkClient.active) nm.StopClient();

            _attempts++;
            nm.networkAddress = _address;
            nm.StartClient();
            _nextAttempt = Time.realtimeSinceStartup + 1.5f;
            LanSession.SetStatus("baglaniliyor: " + _address + "  (deneme " + _attempts + ")");
        }
    }
}
