using UnityEngine;
using UnityEngine.SceneManagement;

namespace BhopGame.Maps
{
    /// <summary>
    /// Hangi haritada Play'e basilirsa basilsin oyunu ayaga kaldirir.
    /// Ayri bir Boot sahnesi gerektirmez — gelistirirken herhangi bir haritayi acip
    /// Play demek yeterli olsun diye boyle.
    /// </summary>
    public static class BhopBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void OnGameStart()
        {
            // Online oyunda pencere odagi kaybolunca client DONMAMALI — yoksa
            // simulasyon durur ve baglanti/senkron bozulur.
            Application.runInBackground = true;

            var config = BhopBootstrapConfig.Load();
            if (config == null || !config.AutoBootstrap) return;

            string sceneName = SceneManager.GetActiveScene().name;
            if (config.IsIgnored(sceneName)) return;

            // Rotasyonda olmayan bir sahnedeysek (ornegin bos bir test sahnesi) karisma.
            if (config.Rotation == null || config.Rotation.IndexOfScene(sceneName) < 0) return;

            EnsureNetworkManager(config);
            EnsureMapFlow(config, bootstrapNow: true);
        }

        /// <summary>
        /// Ag yoneticisini ve harita akisini ayaga kaldirir — HANGI sahnede olursak olalim.
        ///
        /// Ana menuden cagriliyor: menu sahnesi rotasyonda olmadigi icin yukaridaki
        /// otomatik kurulum orada calismaz, dolayisiyla menuden bir haritaya gecince
        /// haritayi kuracak kimse olmazdi (oyuncu spawn olmaz, harita kamerasi acik kalirdi).
        /// Harita akisinin sahne yukleme olayina ONCEDEN abone olmasi sart.
        /// </summary>
        public static void EnsureReady()
        {
            var config = BhopBootstrapConfig.Load();
            if (config == null) return;

            EnsureNetworkManager(config);
            EnsureMapFlow(config, bootstrapNow: false);
        }

        static void EnsureMapFlow(BhopBootstrapConfig config, bool bootstrapNow)
        {
            if (MapFlowController.Instance != null) return;

            var go = new GameObject("BhopMapFlow");
            var flow = go.AddComponent<MapFlowController>();
            flow.Config = config;
            flow.Rotation = config.Rotation;

            // Menuden cagrildiginda mevcut sahne menudur — onu harita sanip kurmaya
            // calismasin; bir sonraki sahne yuklenince kendi olayi devreye girecek.
            if (bootstrapNow) flow.BootstrapCurrentScene();
        }

        /// <summary>
        /// Ag yoneticisini ayakta tutar. Sahneye elle koymak gerekmesin diye burada;
        /// kendisi DontDestroyOnLoad oldugu icin bir kez kurulur. Host/client baslatma
        /// KULLANICI eylemidir — bootstrap kimseye baglanmaz.
        /// </summary>
        static void EnsureNetworkManager(BhopBootstrapConfig config)
        {
            if (config.NetworkManagerPrefab == null) return;
            if (Mirror.NetworkManager.singleton != null) return;

            // `singleton`'a GUVENMEK YETMIYOR. Mirror onu kendi kapanis yolunda
            // (Shutdown/OnDestroy) temizleyebiliyor; nesne DontDestroyOnLoad olarak
            // sahnede DURUYOR ama alan null oluyor. O aralikta buraya girilirse
            // IKINCI bir NetworkManager kuruluyor ve Mirror
            // "Multiple NetworkManagers detected" deyip yenisini yok ediyor.
            //
            // Zararsiz gorunuyor ama degil: ayni prefab'in uzerinde SteamLobbyManager
            // var. Yok edilen kopya OnDisable'inda Instance'i sifirlayabiliyor ve
            // menuye donen oyuncu bir daha lobi kuramiyor — sessizce, hicbir hata
            // vermeden. Olculdu: host ayrildiktan sonra client logunda bu satir
            // iki kez gorundu.
            //
            // Bu yuzden sahneye de bakiyoruz. Bulunan varsa singleton'i onarip cikiyoruz.
            var existing = Object.FindAnyObjectByType<Mirror.NetworkManager>(FindObjectsInactive.Include);
            if (existing != null)
            {
                Debug.Log("[Bootstrap] NetworkManager zaten var (singleton bostu) — yenisi kurulmadi.");
                return;
            }

            var go = Object.Instantiate(config.NetworkManagerPrefab);
            go.name = config.NetworkManagerPrefab.name;
        }
    }
}
