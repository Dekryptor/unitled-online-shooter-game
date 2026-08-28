using UnityEngine;
using BhopGame.Movement;

namespace BhopGame.Maps
{
    /// <summary>
    /// Oyunun calisma zamanindaki tek giris noktasi. Resources altinda durur ki
    /// <see cref="BhopBootstrap"/> hicbir sahne referansi olmadan yukleyebilsin.
    /// Faz 3'te ag yoneticisi de buradaki prefab'lari kullanacak.
    /// </summary>
    [CreateAssetMenu(fileName = "BhopBootstrapConfig", menuName = "Bhop/Bootstrap Config", order = 12)]
    public class BhopBootstrapConfig : ScriptableObject
    {
        public const string ResourceName = "BhopBootstrapConfig";

        [Header("Prefab'lar")]
        [Tooltip("Assets/BhopGame/Prefabs/Player/Player.prefab")]
        public GameObject PlayerPrefab;

        [Tooltip("Assets/BhopGame/Prefabs/UI/Hud.prefab — sahneler arasi kalicidir.")]
        public GameObject HudPrefab;

        [Tooltip("Assets/BhopGame/Prefabs/Net/BhopNetworkManager.prefab — " +
                 "sahnede yoksa bootstrap kurar. Bos ise oyun tamamen cevrimdisi calisir.")]
        public GameObject NetworkManagerPrefab;

        [Header("Harita akisi")]
        public MapRotation Rotation;

        [Tooltip("Harita bir preset belirtmezse buradaki varsayilan kullanilir.")]
        public MovementPresetLibrary PresetLibrary;

        [Header("Otomatik baslatma")]
        [Tooltip("Acik ise, rotasyondaki herhangi bir haritada Play'e basmak yeterli — " +
                 "MapFlowController kendini kurar, oyuncuyu ve HUD'i spawn eder.")]
        public bool AutoBootstrap = true;

        [Tooltip("Bu sahnelerde otomatik baslatma yapilmaz (kendi oyuncusu olan test sahneleri).")]
        public string[] IgnoredScenes = { "MovementTest" };

        /// <summary>Resources'tan yukler. Yoksa null.</summary>
        public static BhopBootstrapConfig Load()
        {
            return Resources.Load<BhopBootstrapConfig>(ResourceName);
        }

        public bool IsIgnored(string sceneName)
        {
            if (IgnoredScenes == null) return false;
            for (int i = 0; i < IgnoredScenes.Length; i++)
                if (string.Equals(IgnoredScenes[i], sceneName, System.StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }
    }
}
