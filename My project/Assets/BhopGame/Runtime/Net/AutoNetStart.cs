using UnityEngine;

namespace BhopGame.Net
{
    /// <summary>
    /// Oyunu acilista **kendiliginden** aga baglar. Iki kaynagi dinler:
    ///
    ///  1. <b>MPPM rolu</b> (<see cref="MppmRole"/>) — Unity 6'nin sanal oyuncusu.
    ///     Ana editorde hicbir sey yapmaz; sanal oyuncu 127.0.0.1'e baglanmayi
    ///     host ayaga kalkana kadar dener.
    ///
    ///  2. <b>Komut satiri</b> — <c>-bhopRole host|client</c> ve
    ///     <c>-bhopAddress &lt;ip&gt;</c>. Build alinmis client'i editordeki host'a
    ///     baglamak icin; MPPM'in olmadigi yerde (gercek .exe) tek yol bu.
    ///
    /// **Iki asamali** calisir ve bunun sebebi olculdu:
    ///
    ///   <see cref="Detect"/> — <c>BeforeSceneLoad</c>. Yalnizca rolu belirler ve
    ///   <see cref="BhopNetworkManager.ForceDirectTransport"/> bayragini koyar.
    ///   Bunun sahne yuklenmeden ONCE olmasi sart: bayrak gec konursa
    ///   NetworkManager prefab'i araya girip <c>Awake</c>'inde Steam'i acabiliyor.
    ///   Olculdu — client build'inin loglari soyle basliyordu:
    ///       [Net] transport = FizzySteamworks  (Steam)
    ///       [Steam] hazir: whitefox
    ///       [AutoNet] otomatik client: 127.0.0.1
    ///   yani Steam, biz "IP kullan" demeden once acilmisti.
    ///
    ///   <see cref="Run"/> — <c>AfterSceneLoad</c>. Asil baglantiyi kurar.
    /// </summary>
    public static class AutoNetStart
    {
        /// <summary>Host'un ayaga kalkmasi icin beklenecek en uzun sure (sn).</summary>
        public const float RetrySeconds = 600f;

        /// <summary>Cozulmus rol: "host", "client" ya da null.</summary>
        public static string Role { get; private set; }

        /// <summary>Client rolunde baglanilacak adres.</summary>
        public static string Address { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Detect()
        {
            Role = null;
            Address = LanSession.Loopback;

            // Komut satiri MPPM'i EZER — bir sanal oyuncuyu bilerek host yapmak
            // istersen bayrak yeter, etiket degistirmen gerekmez.
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-bhopRole") Role = args[i + 1];
                else if (args[i] == "-bhopAddress") Address = args[i + 1];
            }

            if (Role == null)
            {
                if (MppmRole.Assigned == MppmRole.Role.Client) Role = "client";
                else if (MppmRole.Assigned == MppmRole.Role.Host) Role = "host";
            }

            if (Role == "client" || Role == "host")
                BhopNetworkManager.ForceDirectTransport = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Run()
        {
            if (Role == "client")
            {
                Debug.Log("[AutoNet] otomatik client: " + Address);
                LanSession.Join(Address, RetrySeconds);
            }
            else if (Role == "host")
            {
                Debug.Log("[AutoNet] otomatik host");
                LanSession.Host(LanSession.DefaultScene());
            }
        }
    }
}
