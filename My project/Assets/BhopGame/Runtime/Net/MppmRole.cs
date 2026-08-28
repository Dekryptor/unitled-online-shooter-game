using UnityEngine;

namespace BhopGame.Net
{
    /// <summary>
    /// Bu Unity ornegi bir MPPM "sanal oyuncusu" mu?
    ///
    /// Unity 6'nin **Multiplayer Play Mode** paketi (com.unity.multiplayer.playmode)
    /// ayni proje uzerinde 4 editor sureci acabiliyor: 1 ana editor + 3 sanal oyuncu.
    /// ParrelSync'in yaptigi isi resmi ve bakimli sekilde yapiyor — bu yuzden onu
    /// degil bunu kullaniyoruz.
    ///
    /// Buradaki tek is ROL BELIRLEMEK. Kural:
    ///
    ///  - Ana editor  → hicbir sey otomatik yapmaz (normal Play bozulmasin diye).
    ///                   Menudeki "LAN OYUN KUR" butonuna basilir.
    ///  - Sanal oyuncu → otomatik olarak 127.0.0.1'e baglanmaya calisir, host
    ///                   ayaga kalkana kadar yeniden dener.
    ///
    /// Etiketle (MPPM penceresindeki Tags) zorlanabilir: <c>Host</c> / <c>Client</c>.
    ///
    /// **Steam'e hic dokunulmaz.** Ayni Steam hesabiyla iki client acilamayacagi icin
    /// sanal oyuncularda transport zorla KCP'ye (IP) cekilir; Steam yalnizca
    /// build alinca devreye girer.
    /// </summary>
    public static class MppmRole
    {
        public enum Role { None, Host, Client }

        /// <summary>MPPM sanal oyuncusu muyuz? (ana editor ve build'de false)</summary>
        public static bool IsVirtualPlayer { get; private set; }

        /// <summary>Etiketlerden ya da varsayilandan cikan rol.</summary>
        public static Role Assigned { get; private set; }

        /// <summary>MPPM etiketleri — denetim ciktisi icin.</summary>
        public static string[] Tags { get; private set; }

        /// <summary>Insan okuyabilir ozet (test penceresi ve loglar icin).</summary>
        public static string Describe()
        {
            string tags = (Tags == null || Tags.Length == 0) ? "-" : string.Join(",", Tags);
            return string.Format("MPPM: sanalOyuncu={0} rol={1} etiketler={2}",
                                 IsVirtualPlayer, Assigned, tags);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Detect()
        {
            IsVirtualPlayer = false;
            Assigned = Role.None;
            Tags = null;

#if UNITY_EDITOR
            // Unity.Multiplayer.PlayMode.CurrentPlayer, UnityEngine.MultiplayerModule
            // icinde duruyor — motorun kendi modulu, ayri bir asmdef referansi gerekmiyor.
            try
            {
                IsVirtualPlayer = !Unity.Multiplayer.PlayMode.CurrentPlayer.IsMainEditor;
                Tags = Unity.Multiplayer.PlayMode.CurrentPlayer.ReadOnlyTags();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[MPPM] rol okunamadi: " + e.Message);
                return;
            }

            // Etiket her seyi ezer.
            if (HasTag("Host")) Assigned = Role.Host;
            else if (HasTag("Client")) Assigned = Role.Client;
            else if (IsVirtualPlayer) Assigned = Role.Client;   // varsayilan

            if (Assigned != Role.None) Debug.Log("[MPPM] " + Describe());
#endif
        }

        static bool HasTag(string tag)
        {
            if (Tags == null) return false;
            for (int i = 0; i < Tags.Length; i++)
                if (string.Equals(Tags[i], tag, System.StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }
    }
}
