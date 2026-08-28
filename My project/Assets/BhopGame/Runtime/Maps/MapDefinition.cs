using UnityEngine;
using BhopGame.Movement;

namespace BhopGame.Maps
{
    /// <summary>Haritanin spawn noktasinin nasil secilecegi.</summary>
    public enum SpawnSelection
    {
        /// <summary>Sahnedeki ilk BSPSpawnPoint.</summary>
        FirstSpawnPoint = 0,

        /// <summary>Belirli bir BSPSpawnPoint index'i.</summary>
        ByIndex = 1,

        /// <summary>Elle girilen dunya konumu — importer'in spawn'i kotuyse.</summary>
        ExplicitPosition = 2,
    }

    /// <summary>
    /// Haritanin oyun modu. Bu tek alan spawn dagitimini, takim kavramini ve
    /// menudeki etiketi belirler — harita ADINA bakan hicbir yer olmamali,
    /// yoksa yeni bir harita eklendiginde davranis sessizce yanlis olur.
    /// </summary>
    public enum GameMode
    {
        /// <summary>
        /// Parkur (bhop/surf). Takim yok ama FFA dagitimi da yok: herkes
        /// parkurun BASINDA baslar, cunku yaris ayni noktadan baslamali.
        /// </summary>
        Parkour = 0,

        /// <summary>
        /// Free-for-all deathmatch. Takim yok, tum spawn noktalari tek havuz,
        /// yeni gelen mevcut oyunculara EN UZAK noktada dogar (spawn kill'i azaltir).
        /// </summary>
        Deathmatch = 1,
    }

    /// <summary>
    /// Tek bir haritanin oyun tarafindaki tanimi: hangi sahne, hangi movement preset'i,
    /// oyuncunun nereden baslayacagi. Lobi listesi ve <see cref="MapRotation"/> bunlari kullanir.
    /// </summary>
    [CreateAssetMenu(fileName = "Map", menuName = "Bhop/Map Definition", order = 10)]
    public class MapDefinition : ScriptableObject
    {
        [Header("Sahne")]
        [Tooltip("Build Settings'teki sahne adi. Asagidaki alana sahneyi surukleyince otomatik dolar.")]
        public string SceneName;

        [Tooltip("Sahnenin proje yolu (bilgi amacli).")]
        public string ScenePath;

#if UNITY_EDITOR
        [Tooltip("Sahne asset'ini buraya surukle — SceneName ve ScenePath otomatik dolar.")]
        public UnityEditor.SceneAsset SceneAsset;
#endif

        [Header("Gorunum")]
        [Tooltip("Lobide ve HUD'da gorunen ad.")]
        public string DisplayName;

        [Tooltip("Lobi listesindeki onizleme gorseli (opsiyonel).")]
        public Sprite Preview;

        [Header("Movement")]
        [Tooltip("Bu haritada kullanilacak preset. Bos ise kutuphanenin varsayilani kullanilir.")]
        public SourceMovementConfig MovementPreset;

        [Header("Spawn")]
        public SpawnSelection SpawnMode = SpawnSelection.FirstSpawnPoint;

        [Tooltip("SpawnMode = ByIndex ise kullanilacak BSPSpawnPoint index'i.")]
        public int SpawnIndex;

        [Tooltip("SpawnMode = ExplicitPosition ise oyuncunun AYAKLARININ konacagi dunya konumu.")]
        public Vector3 ExplicitPosition;

        [Tooltip("SpawnMode = ExplicitPosition ise baslangic bakis yonu (derece).")]
        public float ExplicitYaw;

        [Tooltip("Spawn noktasina eklenecek dikey kaydirma. GoldSrc'de info_player_start " +
                 "hull'un MERKEZINDE durur (zeminden ~36 unit yukarida); hull origin'imiz " +
                 "ayaklarda oldugu icin 0 birakmak oyuncuyu guvenli sekilde biraz yukaridan dusurur.")]
        public float SpawnHeightOffset = 0f;

        [Tooltip("Spawn'da hull bu mesafeye kadar asagi supurulup zemine oturtulur — " +
                 "oyuncu havada baslamasin diye. 0 = kapali.")]
        public float SnapToGroundDistance = 256f;

        [Tooltip("Haritada hem T hem CT spawn'i varsa oyuncular sirayla farkli baselere " +
                 "dagitilsin mi? (1. oyuncu T, 2. CT, 3. T ...) Bhop haritalarinda tek " +
                 "takim spawn'i oldugu icin bu ayar kendiliginden devre disi kalir ve " +
                 "herkes parkurun basinda baslar.\n\n" +
                 "Mode = Deathmatch ise bu alan HIC OKUNMAZ: FFA'da takim yoktur.")]
        public bool UseTeamSpawns = true;

        [Tooltip("Takim spawn'i kullanilirken ilk oyuncunun hangi takima gidecegi.")]
        public CS16Importer.BspTeam FirstTeam = CS16Importer.BspTeam.Terrorist;

        [Header("Oyun modu")]
        [Tooltip("Parkour  : bhop/surf parkuru — herkes parkurun basinda baslar, takim yok.\n" +
                 "Deathmatch: free-for-all — takim yok, tum spawn noktalari tek havuz, " +
                 "yeni gelen mevcut oyunculara EN UZAK noktada dogar.\n\n" +
                 "Bu alan haritanin ADINDAN cikarilmaz; asagidaki menu ogesi ile yazilir: " +
                 "Tools > Bhop > Harita Modlarini Ayarla.")]
        public GameMode Mode = GameMode.Parkour;

        /// <summary>
        /// FFA mi? Spawn dagitimi ve menu etiketi bunu okur.
        /// Ayri bir bool alan ACILMADI: iki ayri alan zamanla birbirine ters duser.
        /// </summary>
        public bool IsDeathmatch { get { return Mode == GameMode.Deathmatch; } }

        [Header("Dovus")]
        [Tooltip("Bu haritada silah var mi?\n" +
                 "Acik  : sol tik ates eder, R sarjor doldurur, olunce rastgele spawn'da dogarsin.\n" +
                 "Kapali: saf bhop parkuru — silah yok, R seni son checkpoint'e dondurur.")]
        public bool CombatEnabled;

        [Header("Dusme sinirinin altina inince respawn")]
        [Tooltip("Acikken asagidaki deger kullanilir; kapaliyken harita geometrisinin " +
                 "en alt noktasindan KillYMargin kadar asagisi otomatik hesaplanir.")]
        public bool UseCustomKillY;

        public float CustomKillY = -10000f;

        [Tooltip("Otomatik hesapta haritanin en alt noktasina eklenecek pay (unit).")]
        public float KillYMargin = 512f;

        [Header("Zone (Faz 5)")]
        [Tooltip("Bu haritada atanmis start/finish/checkpoint sayisi — Map Zone Setup doldurur.")]
        public int AssignedZoneCount;

        public string Label
        {
            get { return string.IsNullOrEmpty(DisplayName) ? SceneName : DisplayName; }
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            if (SceneAsset != null)
            {
                SceneName = SceneAsset.name;
                ScenePath = UnityEditor.AssetDatabase.GetAssetPath(SceneAsset);
            }
            if (string.IsNullOrEmpty(DisplayName)) DisplayName = SceneName;
        }
#endif
    }
}
