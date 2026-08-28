using UnityEngine;
#if !DISABLESTEAMWORKS
using Steamworks;
#endif

namespace BhopGame.Net
{
    /// <summary>
    /// Steam API'sini ayaga kaldirir ve callback'leri pompalar.
    ///
    /// Steamworks.NET'in UPM paketinde hazir bir SteamManager YOK (GitHub deposundaki
    /// Assets klasorunde var, pakette degil) — bu yuzden init/RunCallbacks/Shutdown
    /// dongusunu burada kendimiz kuruyoruz.
    ///
    /// Gelistirme icin proje kokundeki <c>steam_appid.txt</c> = 480 (Spacewar).
    /// Steam client acik olmali; degilse <see cref="Ready"/> false doner ve oyun
    /// sessizce IP tabanli transport'a duser.
    /// </summary>
    [DisallowMultipleComponent]
    public class SteamRuntime : MonoBehaviour
    {
        static bool _initialized;
        static bool _attempted;
        static string _failure;

        /// <summary>Steam kullanilabilir mi?</summary>
        public static bool Ready { get { return _initialized; } }

        /// <summary>Init denendi mi (denenmediyse Ready'nin false olmasi bir sey ifade etmez).</summary>
        public static bool Attempted { get { return _attempted; } }

        /// <summary>Init basarisizsa sebebi.</summary>
        public static string Failure { get { return _failure; } }

        public static string LocalName
        {
            get
            {
#if !DISABLESTEAMWORKS
                return _initialized ? SteamFriends.GetPersonaName() : "";
#else
                return "";
#endif
            }
        }

        public static ulong LocalId
        {
            get
            {
#if !DISABLESTEAMWORKS
                return _initialized ? SteamUser.GetSteamID().m_SteamID : 0UL;
#else
                return 0UL;
#endif
            }
        }

        /// <summary>
        /// Steam'i baslatir (bir kez). Transport secimi bunu <see cref="Awake"/>'ten
        /// once bilmek zorunda oldugu icin statik ve cagrilabilir.
        /// </summary>
        public static bool EnsureInitialized()
        {
            if (_attempted) return _initialized;
            _attempted = true;

            // Otomatik ag testi ve headless sunucu Steam'e hic dokunmamali:
            // ayni hesapla iki Steam client'i acilamaz, test de bu yuzden IP kullaniyor.
            string skip = SkipReason();
            if (skip != null) { _failure = skip; return false; }

#if DISABLESTEAMWORKS
            _failure = "DISABLESTEAMWORKS tanimli";
            return false;
#else
            try
            {
                if (!Packsize.Test())   { _failure = "Packsize testi basarisiz (yanlis platform hedefi)"; return false; }
                if (!DllCheck.Test())   { _failure = "steam_api dll'leri eksik/yanlis"; return false; }

                _initialized = SteamAPI.Init();
                if (!_initialized)
                    _failure = "SteamAPI.Init() false — Steam client kapali ya da steam_appid.txt okunamadi";
            }
            catch (System.DllNotFoundException e)
            {
                _failure = "steam_api native kutuphanesi bulunamadi: " + e.Message;
                _initialized = false;
            }
            return _initialized;
#endif
        }

        /// <summary>Steam atlanmali mi? Atlanmaliysa sebebi, degilse null.</summary>
        static string SkipReason()
        {
            if (Application.isBatchMode) return "batchmode — Steam atlandi";

            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-bhopNoSteam") return "-bhopNoSteam verildi";
                if (args[i] == "-bhopTransport" && i + 1 < args.Length && args[i + 1] == "direct")
                    return "-bhopTransport direct verildi";
            }
            return null;
        }

        /// <summary>Sahneler arasi yasayan tek ornek.</summary>
        static SteamRuntime s_Instance;

        void Awake()
        {
            // SAHNE DEGISIMINE DAYANMALI. Aksi halde menuye her donuste bu nesne yok
            // olup OnDestroy Steam'i kapatiyordu; ayni surecte SteamAPI.Init() bir daha
            // basarili olmadigi icin "Steam kapali" yazip OYUN KUR / ARKADASA KATIL
            // butonlari kalici olarak sonuk kaliyordu.
            if (s_Instance != null && s_Instance != this) { Destroy(gameObject); return; }
            s_Instance = this;
            if (transform.parent == null) DontDestroyOnLoad(gameObject);

            EnsureInitialized();
            if (!_initialized)
                Debug.LogWarning("[Steam] kullanilamiyor — " + _failure + " (IP transport'una dusuluyor)");
            else
                Debug.Log("[Steam] hazir: " + LocalName + " (" + LocalId + ")");
        }

        void Update()
        {
#if !DISABLESTEAMWORKS
            if (_initialized) SteamAPI.RunCallbacks();
#endif
        }

        void OnApplicationQuit()
        {
            Shutdown();
        }

        void OnDestroy()
        {
            // YALNIZCA gercek ornek olunurken kapat. Sahne degisiminde yok edilen bir
            // kopya Steam'i kapatirsa lobiden ayrilan oyuncu bir daha lobi kuramiyor.
            if (s_Instance != this) return;
            s_Instance = null;

            // Editor'de play mode'dan cikisla kapatmak SART, yoksa bir sonraki
            // girisde Init() basarisiz olur.
            Shutdown();
        }

        static void Shutdown()
        {
#if !DISABLESTEAMWORKS
            if (!_initialized) return;
            SteamAPI.Shutdown();
#endif
            _initialized = false;
            _attempted = false;
            _failure = null;
        }

        public static string Describe()
        {
            if (!_attempted) return "Steam: init denenmedi";
            return _initialized
                ? "Steam: hazir — " + LocalName + " (" + LocalId + ")"
                : "Steam: YOK — " + _failure;
        }
    }
}
