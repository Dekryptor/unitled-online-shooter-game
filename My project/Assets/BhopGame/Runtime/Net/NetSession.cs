using UnityEngine;
using Mirror;
using BhopGame.Maps;

namespace BhopGame.Net
{
    /// <summary>
    /// **Host / client baslatmanin TEK yolu.** Steam de LAN de buradan gecer.
    ///
    /// Neden: LAN yolu (<see cref="LanSession"/>) uc turda sertlestirildi —
    /// <c>BhopBootstrap.EnsureReady()</c>, <c>Transport.active</c> duzeltmesi ve
    /// sahnenin <c>ServerChangeScene</c> ile yuklenmesi. Steam yolu
    /// (<see cref="SteamLobbyManager"/>) bunlarin HICBIRINI yapmiyordu; dogrudan
    /// <c>StartHost</c>/<c>StartClient</c> cagiriyordu. Sonuc: LAN kusursuz
    /// calisirken Steam'den katilan arkadasta HUD yok, ates edilemiyor, harita
    /// kurulmuyordu — yani ilk fazdaki butun client hatalari orada duruyordu.
    ///
    /// Artik iki yol arasindaki tek fark **transport ve adres**:
    ///   LAN   → <c>direct = true</c>,  adres = IP
    ///   Steam → <c>direct = false</c>, adres = host'un SteamID'si
    /// Geri kalan sira birebir aynidir.
    /// </summary>
    public static class NetSession
    {
        /// <summary>
        /// Ag baslatmadan once yapilmasi ZORUNLU olan hazirlik.
        ///
        ///  1) Transport zorlamasi — bayrak NetworkManager prefab'i olusmadan once
        ///     konmali; secim <c>Awake</c>'te yapiliyor.
        ///  2) <c>EnsureReady</c> — NetworkManager + MapFlowController + Steam
        ///     bilesenlerini kurar. Steam yolunda hic cagrilmiyordu: katilan
        ///     oyuncuda harita akisi olmadigi icin HUD/entity kurulumu calismiyordu.
        ///  3) <c>ReselectTransport</c> — NetworkManager zaten ayaktaysa (menuye
        ///     donup tekrar kuruyoruz) Awake bir daha calismaz; hem alan hem
        ///     <c>Transport.active</c> yeniden yazilmali.
        /// </summary>
        public static NetworkManager Prepare(bool direct)
        {
            BhopNetworkManager.ForceDirectTransport = direct;
            BhopBootstrap.EnsureReady();

            var nm = NetworkManager.singleton;
            if (nm == null) return null;

            var bhop = nm as BhopNetworkManager;
            if (bhop != null) bhop.ReselectTransport();
            return nm;
        }

        /// <summary>
        /// Sunucu + yerel client baslatir ve haritaya **Mirror'in sahne senkronuyla**
        /// gecer. Sahneyi elle yuklemek <c>networkSceneName</c>'i kurmadigi icin
        /// sonradan katilan client hangi haritada olundugunu ogrenemiyordu.
        /// </summary>
        public static bool BeginHost(bool direct, string address, string targetScene, out string error)
        {
            error = null;
            if (NetworkServer.active) { error = "zaten sunucusun"; return false; }

            var nm = Prepare(direct);
            if (nm == null) { error = "NetworkManager kurulamadi (BhopBootstrapConfig?)"; return false; }

            if (!string.IsNullOrEmpty(address)) nm.networkAddress = address;
            nm.StartHost();

            if (!string.IsNullOrEmpty(targetScene) &&
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != targetScene)
            {
                nm.ServerChangeScene(targetScene);
            }
            return true;
        }

        /// <summary>Client baslatir. Adres LAN'da IP, Steam'de host'un SteamID'sidir.</summary>
        public static bool BeginClient(bool direct, string address, out string error)
        {
            error = null;
            if (NetworkClient.active) { error = "zaten baglisin"; return false; }

            var nm = Prepare(direct);
            if (nm == null) { error = "NetworkManager kurulamadi (BhopBootstrapConfig?)"; return false; }

            nm.networkAddress = address;
            nm.StartClient();
            return true;
        }

        /// <summary>Ag baglantisini kapatir (host/client/sunucu — hangisi acikse).</summary>
        public static void Stop()
        {
            var nm = NetworkManager.singleton;
            if (nm == null) return;

            if (NetworkServer.active && NetworkClient.isConnected) nm.StopHost();
            else if (NetworkClient.active) nm.StopClient();
            else if (NetworkServer.active) nm.StopServer();
        }

        /// <summary>
        /// Hedef harita verilmediginde nereye gidilecek: rotasyondaki ilk
        /// deathmatch haritasi. Menu de ayni secimi yapiyor.
        /// </summary>
        public static string DefaultScene()
        {
            var config = BhopBootstrapConfig.Load();
            if (config == null || config.Rotation == null) return null;
            var map = config.Rotation.FirstDeathmatch();
            return map != null ? map.SceneName : null;
        }
    }
}
