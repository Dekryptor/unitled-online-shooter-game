using UnityEngine;

namespace BhopGame.UI
{
    /// <summary>
    /// Oyuncunun ayarlari. PlayerPrefs'te saklanir, oyun kapanip acilinca kalir.
    ///
    /// Tek yer olmasi onemli: hem ana menudeki ayarlar ekrani hem ESC menusu
    /// ayni degerleri okuyup yaziyor, ve <see cref="Apply"/> onlari sahnedeki
    /// oyuncuya tasiyor.
    /// </summary>
    public static class GameSettings
    {
        const string KeySensitivity = "bhop.sensitivity";
        const string KeyFov = "bhop.fov";
        const string KeyVolume = "bhop.volume";
        const string KeyName = "bhop.name";

        /// <summary>CS:GO'daki sensitivity ile ayni anlamda.</summary>
        public static float Sensitivity
        {
            get { return PlayerPrefs.GetFloat(KeySensitivity, 2.0f); }
            set { PlayerPrefs.SetFloat(KeySensitivity, Mathf.Clamp(value, 0.1f, 10f)); }
        }

        /// <summary>Yatay FOV (4:3 referansli, CS gibi).</summary>
        public static float Fov
        {
            get { return PlayerPrefs.GetFloat(KeyFov, 90f); }
            set { PlayerPrefs.SetFloat(KeyFov, Mathf.Clamp(value, 60f, 120f)); }
        }

        public static float Volume
        {
            get { return PlayerPrefs.GetFloat(KeyVolume, 0.7f); }
            set { PlayerPrefs.SetFloat(KeyVolume, Mathf.Clamp01(value)); }
        }

        public static string PlayerName
        {
            get { return PlayerPrefs.GetString(KeyName, ""); }
            set { PlayerPrefs.SetString(KeyName, value ?? ""); }
        }

        /// <summary>Ayarlari sahnedeki oyuncuya ve sese uygular.</summary>
        public static void Apply()
        {
            AudioListener.volume = Volume;

            var local = Net.NetworkPlayer.Local;
            if (local == null) return;

            var reader = local.GetComponent<Player.PlayerInputReader>();
            if (reader != null) reader.Sensitivity = Sensitivity;

            var cam = local.GetComponentInChildren<Player.PlayerCamera>(true);
            if (cam != null) cam.HorizontalFov = Fov;
        }

        public static void Save()
        {
            PlayerPrefs.Save();
        }
    }
}
