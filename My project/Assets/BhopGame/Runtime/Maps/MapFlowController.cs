using UnityEngine;
using UnityEngine.SceneManagement;
using BhopGame.Movement;
using BhopGame.Player;
using BhopGame.UI;

namespace BhopGame.Maps
{
    /// <summary>
    /// Harita akisi: hangi haritadayiz, siradakine nasil geciyoruz, sahne yuklenince
    /// oyuncu ve HUD nasil kuruluyor. Sahneler arasi kalicidir (DontDestroyOnLoad).
    ///
    /// Harita degistirme kapisi <see cref="LoadMap"/>: F1 paneli (MapSelectUI) ve
    /// Faz 7'nin oylama / auto-advance akisi ayni metodu cagirir.
    /// </summary>
    [DisallowMultipleComponent]
    public class MapFlowController : MonoBehaviour
    {
        public static MapFlowController Instance { get; private set; }

        [Header("Veri")]
        public BhopBootstrapConfig Config;
        public MapRotation Rotation;

        // Kisayol alani KALKTI: harita degistirme tusu artik MapSelectUI.ToggleKey
        // (HUD prefab'inda, Inspector'dan ayarlanir). Burada duran olu bir bayrak
        // "kapattim ama hala calisiyor" yanilgisi uretirdi.

        [Header("Durum (salt okunur)")]
        [SerializeField] int _currentIndex = -1;
        [SerializeField] string _currentScene;

        GameObject _player;
        HudUI _hud;
        bool _loading;
        float _killY = -100000f;

        public int CurrentIndex { get { return _currentIndex; } }

        /// <summary>
        /// Su an oynanan harita. Henuz bir haritaya girilmediyse (menudeyken) null.
        ///
        /// DIKKAT: index -1 iken dogrudan Rotation.Get(-1) cagirmak Wrap yuzunden
        /// SON haritayi dondurur (6 haritada -1 -> 5). Menudeyken "su an surf_ski_2
        /// oynuyoruz" demek olurdu — bu yuzden acikca null donuyoruz.
        /// </summary>
        public MapDefinition CurrentMap
        {
            get { return (Rotation != null && _currentIndex >= 0) ? Rotation.Get(_currentIndex) : null; }
        }

        /// <summary>Rotasyondaki bir haritada miyiz? (menude degil)</summary>
        public bool InRotationScene { get { return _currentIndex >= 0; } }

        /// <summary>
        /// Su anki haritada silah var mi? **Her client'in HER oyuncu icin** sormasi
        /// gereken soru: ucuncu sahis silahlari uzak oyuncularin uzerinde duruyor ve
        /// onlari <see cref="Net.NetworkPlayer.ApplyRole"/> aciyor — o da eskiden
        /// haritaya hic bakmiyordu. Sonucu: bhop/parkur haritalarinda kendi silahin
        /// gizleniyor ama KARSINDAKILERIN silahi elinde duruyordu.
        ///
        /// Harita bilinmiyorsa (menu, bootstrap'siz test sahnesi) false doner —
        /// yanlislikla silah gostermektense gostermemek dogru.
        /// </summary>
        public static bool CombatEnabledNow
        {
            get
            {
                var flow = Instance;
                if (flow == null) return false;
                var map = flow.CurrentMap;
                return map != null && map.CombatEnabled;
            }
        }

        /// <summary>Bir harita gecisi surerken true — UI bu sirada yeni istek almasin.</summary>
        public bool Loading { get { return _loading; } }
        public GameObject Player { get { return _player; } }

        /// <summary>Harita degistiginde tetiklenir (HUD / lobi dinler).</summary>
        public event System.Action<MapDefinition> MapChanged;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Instance == this) Instance = null;
        }

        // Harita degistirme kisayolu KALDIRILDI: F1 artik siradaki haritaya atlamiyor,
        // MapSelectUI panelini aciyor (o da kendi Update'inde InRotationScene'e bakiyor,
        // yani ana menude yine hicbir sey olmuyor).
        //
        // F3 = "onceki harita" da kaldirildi. Panel varken sirali gezinme, tek tusla
        // HERKESIN haritasini degistirebilen ikinci bir gizli yol demek; kazara basmak
        // online oyunda oyunu boler. Next()/Previous() metodlari duruyor — Faz 7'nin
        // oylama/auto-advance akisi bunlari cagiracak.

        // ------------------------------------------------------------------ akis

        // Henuz bir haritada degilsek (index -1) ilk haritadan basla; aksi halde
        // "onceki" ilk basista listenin SONUNA atlar.
        public void Next() { LoadMap(_currentIndex < 0 ? 0 : _currentIndex + 1); }
        public void Previous() { LoadMap(_currentIndex < 0 ? 0 : _currentIndex - 1); }

        /// <summary>Rotasyondaki index'e gore harita yukler.</summary>
        public void LoadMap(int index)
        {
            if (Rotation == null || Rotation.Count == 0) return;

            int wrapped = Rotation.Wrap(index);
            var map = Rotation.Get(wrapped);
            if (map == null || string.IsNullOrEmpty(map.SceneName))
            {
                Debug.LogError("[MapFlow] Harita tanimi veya sahne adi bos: index " + wrapped);
                return;
            }

            _currentIndex = wrapped;
            _loading = true;

            // Ag acikken herkes birlikte gecmeli — Mirror'in sahne senkronu devreye girer.
            // Sunucu degilsek TryChangeScene false doner; o zaman client tek basina
            // sahne yukleyip baglantiyi kirmasin diye hic yuklemiyoruz.
            if (Net.BhopNetworkManager.TryChangeScene(map.SceneName)) return;
            if (Net.BhopNetworkManager.NetworkActive)
            {
                _loading = false;
                Debug.Log("[MapFlow] Harita gecisini sadece host yapabilir.");
                return;
            }

            SceneManager.LoadScene(map.SceneName, LoadSceneMode.Single);
        }

        public void LoadMap(string sceneName)
        {
            if (Rotation == null) return;
            int i = Rotation.IndexOfScene(sceneName);
            if (i >= 0) LoadMap(i);
        }

        /// <summary>Zaten yuklu olan sahneyi mevcut harita kabul edip kurulumu yapar.</summary>
        public void BootstrapCurrentScene()
        {
            var scene = SceneManager.GetActiveScene();
            if (Rotation != null) _currentIndex = Rotation.IndexOfScene(scene.name);
            SetUpScene(scene);
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _loading = false;
            if (mode != LoadSceneMode.Single) return;
            if (Config != null && Config.IsIgnored(scene.name)) return;

            if (Rotation != null)
            {
                int i = Rotation.IndexOfScene(scene.name);
                if (i >= 0) _currentIndex = i;
            }
            SetUpScene(scene);
        }

        // ------------------------------------------------------------------ sahne kurulumu

        void SetUpScene(Scene scene)
        {
            _currentScene = scene.name;
            var map = CurrentMap;
            if (map == null) return;

            // Haritanin kendi kamerasi/dinleyicisi oyuncununkiyle cakisir — kapat.
            int disabledCameras = DisableMapCameras();

            // Harita entity'lerini oyun bilesenlerine bagla: merdiven, itme (speed boost),
            // kirilabilir, kapi, dugme. Hepsi tek yerden — MapEntityBinder.
            var bound = MapEntityBinder.BindAll();

            // Dunya sinirinin altina dusen oyuncuyu geri gonderebilmek icin esik.
            float killY = ComputeKillY(map);
            _killY = killY;

            // Ag acikken oyuncuyu NetworkManager spawn eder; burada instantiate edersek
            // sahnede ag kimligi olmayan hayalet bir oyuncu kalir.
            bool networkSpawns = Net.BhopNetworkManager.OwnsPlayerSpawning;

            // Sahnede zaten bir oyuncu varsa (elle yerlestirilmis test sahnesi) dokunma.
            _player = null;
            var existing = Object.FindAnyObjectByType<PlayerController>();
            if (existing != null)
            {
                _player = existing.gameObject;
            }
            else if (networkSpawns)
            {
                // Oyuncu gelince NetworkPlayer.OnStartAuthority → AdoptPlayer cagiracak.
                ApplyPreset(map);
                EnsureHud();
                if (MapChanged != null) MapChanged(map);
                Debug.Log(string.Format(
                    "[MapFlow] {0} ({1}/{2}) yuklendi — oyuncuyu ag spawn edecek, " +
                    "kapatilan kamera={3}, {4}, killY={5:F0}",
                    map.Label, _currentIndex + 1, Rotation != null ? Rotation.Count : 0,
                    disabledCameras, bound, killY));
                return;
            }
            else if (Config != null && Config.PlayerPrefab != null)
            {
                Vector3 feet;
                float yaw;
                if (!PlayerSpawnService.Resolve(map, scene, out feet, out yaw))
                {
                    Debug.LogError("[MapFlow] " + map.Label + ": spawn noktasi cozulemedi.");
                    return;
                }
                _player = PlayerSpawnService.Spawn(Config.PlayerPrefab, feet, yaw,
                                                   map.SnapToGroundDistance);
            }

            ApplyPreset(map);
            ApplyKillY(killY);
            EnsureHud();

            if (MapChanged != null) MapChanged(map);

            Debug.Log(string.Format(
                "[MapFlow] {0} ({1}/{2}) yuklendi — preset={3}, kapatilan kamera={4}, {5}, killY={6:F0}",
                map.Label, _currentIndex + 1, Rotation != null ? Rotation.Count : 0,
                ActivePresetName(map), disabledCameras, bound, killY));
        }

        /// <summary>
        /// Cevrimdisi (tek oyunculu) spawn edilmis oyuncuyu kaldirir.
        /// Host/client baslarken cagrilir: Play'e basip sonra "Host" dendiginde
        /// sahnede biri ag kimlikli biri kimliksiz IKI oyuncu kalmasin diye.
        /// Ag kimligi olan bir oyuncuya dokunmaz.
        /// </summary>
        public bool ReleaseOfflinePlayer()
        {
            if (_player == null) return false;

            // DIKKAT: olcut "NetworkIdentity'si var mi" DEGIL, "ag tarafindan spawn
            // edildi mi". Config.PlayerPrefab artik NetworkPlayer.prefab (variant),
            // yani cevrimdisi spawn edilen oyuncunun da NetworkIdentity'si VAR.
            // Eski kontrol bu yuzden hayaleti silemiyordu ve host baslatinca sahnede
            // biri gercek biri hayalet IKI oyuncu kaliyordu: ikisi de kendini "yerel"
            // sanip klavyeyi okuyor (paralel hareket, ayni anda ates), hayalet kendi
            // govdesini gizledigi icin "gorunmez ama silahlari gorunen kopya" oluyordu,
            // ve HUD ilk bulduguna (hayalete) baglandigi icin can bari olu kaliyordu.
            var identity = _player.GetComponent<Mirror.NetworkIdentity>();
            if (identity != null && identity.netId != 0) return false;   // gercekten ag oyuncusu

            Debug.Log("[MapFlow] cevrimdisi oyuncu kaldirildi — yerine ag oyuncusu gelecek.");
            Object.Destroy(_player);
            _player = null;
            if (_hud != null) _hud.Rebind(null);
            return true;
        }

        /// <summary>
        /// Agdan kopunca (host cikti / sunucu kapandi) harita akisini sifirlar.
        /// Ag oyuncusunu Mirror kendi temizler; bizim isimiz ona olan referansi
        /// birakmak ve HUD baglantisini kesmek — yoksa menuye donunce yok edilmis
        /// bir oyuncuya bakan HUD kaliyor.
        /// </summary>
        public void ResetForDisconnect()
        {
            _player = null;
            if (_hud != null) _hud.Rebind(null);
            _currentIndex = -1;
        }

        /// <summary>
        /// Ag tarafindan spawn edilen YEREL oyuncuyu sahiplenir: preset, killY ve HUD
        /// baglantisi tek oyunculudakiyle ayni yoldan kurulur.
        /// <see cref="Net.NetworkPlayer.OnStartAuthority"/> cagirir.
        /// </summary>
        public void AdoptPlayer(GameObject player)
        {
            if (player == null) return;
            _player = player;

            ApplyPreset(CurrentMap);
            ApplyKillY(_killY);

            // SART: silah kapisi burada da uygulanmali. Ag oyuncusu sahne kurulduktan
            // SONRA dogdugu icin SetUpScene'deki ApplyCombatMode(_player == null iken)
            // hicbir sey yapmamisti. Eksikligi client'ta goruluyordu: bhop haritasinda
            // silah gorunuyor, silahli haritada dogru kurulmuyordu.
            ApplyCombatMode(CurrentMap);

            EnsureHud();

            Debug.Log(string.Format("[MapFlow] yerel oyuncu sahiplenildi: {0} killY={1:F0} preset={2}",
                                    player.transform.position.ToString("F0"), _killY,
                                    CurrentMap != null ? ActivePresetName(CurrentMap) : "?"));
        }

        /// <summary>Haritanin en alt noktasindan bir pay asagisi — altina dusen kurtarilir.</summary>
        float ComputeKillY(MapDefinition map)
        {
            if (map != null && map.UseCustomKillY) return map.CustomKillY;

            var colliders = Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude);
            bool any = false;
            float minY = 0f;
            foreach (var c in colliders)
            {
                if (c == null) continue;
                if (c.GetComponentInParent<Player.PlayerController>() != null) continue;   // oyuncunun kendisi
                float y = c.bounds.min.y;
                if (!any || y < minY) { minY = y; any = true; }
            }
            float margin = map != null ? map.KillYMargin : 512f;
            return any ? minY - margin : -100000f;
        }

        void ApplyKillY(float killY)
        {
            if (_player == null) return;
            var guard = _player.GetComponent<Player.PlayerRespawnGuard>();
            if (guard != null) guard.KillY = killY;
        }

        int DisableMapCameras()
        {
            int count = 0;
            var cameras = Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude);
            foreach (var cam in cameras)
            {
                // Oyuncunun kamerasi PlayerCamera tasir — onu birak.
                if (cam.GetComponent<PlayerCamera>() != null) continue;
                cam.gameObject.SetActive(false);
                count++;
            }
            return count;
        }

        void ApplyPreset(MapDefinition map)
        {
            if (_player == null) return;

            // Silahli harita mi? Bu, R tusunun ne yapacagini ve silahin gorunup
            // gorunmeyecegini belirler.
            ApplyCombatMode(map);

            var movement = _player.GetComponent<SourcePlayerMovement>();
            if (movement == null) return;

            var preset = map.MovementPreset;
            if (preset == null && Config != null && Config.PresetLibrary != null)
                preset = Config.PresetLibrary.Default;
            if (preset == null) return;

            var switcher = _player.GetComponent<MovementPresetSwitcher>();
            if (switcher != null && switcher.Library != null)
                switcher.Apply(switcher.Library.IndexOf(preset));
            else
                movement.ApplyPreset(preset);
        }

        /// <summary>
        /// Haritanin silahli olup olmadigini oyuncuya bildirir. Silahsiz haritada
        /// silah modeli gizlenir ve R tusu spawn'a donmeye geri doner.
        /// </summary>
        void ApplyCombatMode(MapDefinition map)
        {
            if (_player == null) return;

            bool combat = map != null && map.CombatEnabled;

            var controller = _player.GetComponent<PlayerController>();
            if (controller != null) controller.CombatMode = combat;

            var weapon = _player.GetComponent<Weapons.DualRevolver>();
            if (weapon != null && weapon.View != null)
                weapon.View.gameObject.SetActive(combat);

            // PARKUR OZELLIKLERI DEATHMATCH'TE KAPATILIR.
            //
            // PlayerCheckpoints yol boyunca otomatik checkpoint biriktiriyor,
            // PlayerRespawnGuard da "son checkpoint'in 192 unit altinda, yerde ve
            // yavassan 1,2 sn sonra geri gonder" kuralini isletiyor. Bhop parkurunda
            // dogru olan bu; dust2/mirage'da FELAKET: yuksek bir yerden asagi inip
            // nisan alirken bekleyen oyuncu kendiliginden yukari isinlaniyor.
            //
            // Kullanicinin "bir anda geri isinlaniyorum" sikayetinin sebebi buydu.
            // Haritadan DUSME kurali (KillY) acik kaliyor — o her modda gerekli.
            var checkpoints = _player.GetComponent<PlayerCheckpoints>();
            if (checkpoints != null)
            {
                checkpoints.AutoRecord = !combat;
                checkpoints.AllowHotkeys = !combat;
                if (combat) checkpoints.Clear();
            }

            var guard = _player.GetComponent<PlayerRespawnGuard>();
            if (guard != null) guard.DetectStuck = !combat;

            // UZAK oyuncularin silahlari da haritaya uymali. Yukaridaki satirlarin
            // hepsi yalnizca _player (yerel oyuncu) icin; bu satir herkesi kapsar.
            Net.NetworkPlayer.RefreshAllWeaponVisibility();
        }

        string ActivePresetName(MapDefinition map)
        {
            if (_player != null)
            {
                var mv = _player.GetComponent<SourcePlayerMovement>();
                if (mv != null && mv.Config != null) return mv.Config.DisplayName;
            }
            return map.MovementPreset != null ? map.MovementPreset.DisplayName : "?";
        }

        void EnsureHud()
        {
            if (_hud == null)
            {
                var found = Object.FindAnyObjectByType<HudUI>();
                if (found != null)
                {
                    _hud = found;
                }
                else if (Config != null && Config.HudPrefab != null)
                {
                    var go = Object.Instantiate(Config.HudPrefab);
                    go.name = Config.HudPrefab.name;
                    DontDestroyOnLoad(go);
                    _hud = go.GetComponent<HudUI>();
                }
            }

            if (_hud != null)
                _hud.Rebind(_player != null ? _player.GetComponent<SourcePlayerMovement>() : null);
        }
    }
}
