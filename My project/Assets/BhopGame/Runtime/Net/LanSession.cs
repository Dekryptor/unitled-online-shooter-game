using UnityEngine;
using Mirror;


namespace BhopGame.Net
{
    /// <summary>
    /// **Steam'siz** oyun kurma / katilma. Ayni PC'de iki editorle test etmenin
    /// ve LAN'da oynamanin yolu.
    ///
    /// Neden ayri bir sinif: <see cref="SteamLobbyManager"/> her seyi Steam lobisi
    /// uzerinden yapiyor ve ayni Steam hesabiyla iki client acilamadigi icin
    /// gelistirirken hic kullanilamiyor. Buradaki akis birebir ayni sirayi izler
    /// (once host, sonra <c>ServerChangeScene</c>) — tek fark adresin bir Steam ID
    /// degil bir IP olmasi. Boylece test ederken gectigin yol ile oyuncularin
    /// Steam uzerinden gectigi yol AYNI kod olur; sadece transport degisir.
    ///
    /// Build alinirken hicbir sey degismez: transport secimi hala
    /// <see cref="BhopNetworkManager.SelectTransport"/> icinde ve Auto modda
    /// Steam varsa Steam secilir.
    /// </summary>
    public static class LanSession
    {
        /// <summary>Ayni makinede test icin. LAN'da host'un yerel IP'si yazilir.</summary>
        public const string Loopback = "127.0.0.1";

        /// <summary>Katilirken kullanilacak adres. Menudeki kutu bunu yazar.</summary>
        public static string Address = Loopback;

        public static string Status { get; private set; }
        public static event System.Action<string> StatusChanged;

        /// <summary>Baglanma denemesi suruyor mu? (menu "iptal" gosterir)</summary>
        public static bool Connecting { get { return LanSessionRunner.Retrying; } }

        // ------------------------------------------------------------------ host

        /// <summary>
        /// Yerel/LAN sunucusu kurar ve <paramref name="targetScene"/>'e
        /// **Mirror'in sahne senkronuyla** gecer.
        ///
        /// Sahneyi elle yuklememek sart: yalnizca <c>ServerChangeScene</c> ile
        /// <c>networkSceneName</c> kurulur ve sonradan katilan bir client hangi
        /// haritaya gidecegini ogrenir. Steam yolundaki ayni tuzak.
        /// </summary>
        public static void Host(string targetScene)
        {
            string error;
            // direct = true → KCP. Geri kalan her sey Steam yoluyla AYNI kod.
            if (!NetSession.BeginHost(true, Loopback, targetScene, out error))
            { SetStatus(error); return; }

            SetStatus("LAN sunucusu acik — port " + PortOf(NetworkManager.singleton) +
                      " (ayni PC: 127.0.0.1)");
        }

        // ------------------------------------------------------------------ katil

        /// <summary>
        /// Adrese baglanir. Sunucu henuz ayakta degilse
        /// <paramref name="retrySeconds"/> boyunca yeniden dener — iki editorle
        /// test ederken client'i once acip host'u sonra kurmak serbest olsun diye.
        /// </summary>
        public static void Join(string address, float retrySeconds = 0f)
        {
            if (NetworkClient.active) { SetStatus("zaten baglisin"); return; }

            Address = string.IsNullOrEmpty(address) ? Loopback : address;

            if (retrySeconds > 0f)
            {
                // Yeniden deneme dongusu her denemede NetSession.BeginClient cagirir.
                NetSession.Prepare(true);
                var nm = NetworkManager.singleton;
                if (nm == null) { SetStatus("NetworkManager kurulamadi (BhopBootstrapConfig?)"); return; }
                nm.networkAddress = Address;
                LanSessionRunner.BeginRetry(Address, retrySeconds);
                return;
            }

            string error;
            if (!NetSession.BeginClient(true, Address, out error)) { SetStatus(error); return; }
            SetStatus("baglaniliyor: " + Address);
        }

        /// <summary>Agdan ayrilir ve ana menuye doner.</summary>
        public static void Leave()
        {
            LanSessionRunner.CancelRetry();
            NetSession.Stop();
            SetStatus("agdan ayrildin");
        }

        /// <summary>
        /// Hedef harita verilmediginde nereye gidilecek: rotasyondaki ilk
        /// deathmatch haritasi. Menu de ayni secimi yapiyor.
        /// </summary>
        public static string DefaultScene() { return NetSession.DefaultScene(); }

        static string PortOf(NetworkManager nm)
        {
            var kcp = nm.transport as kcp2k.KcpTransport;
            return kcp != null ? kcp.port.ToString() : "?";
        }

        internal static void SetStatus(string message)
        {
            Status = message;
            Debug.Log("[LAN] " + message);
            if (StatusChanged != null) StatusChanged(message);
        }
    }
}
