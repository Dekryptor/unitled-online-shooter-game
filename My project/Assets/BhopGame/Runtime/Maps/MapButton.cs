using System.Collections.Generic;
using UnityEngine;
using CS16Importer;

namespace BhopGame.Maps
{
    /// <summary>
    /// GoldSrc <c>func_button</c>. E'ye basilinca <c>target</c> adini tasiyan
    /// nesneleri tetikler (genelde bir kapi).
    /// </summary>
    [DisallowMultipleComponent]
    public class MapButton : MonoBehaviour, IMapUsable
    {
        [Tooltip("Tetiklenecek nesnenin adi (entity'nin 'target' anahtari).")]
        public string Target;

        [Tooltip("Iki basma arasindaki bekleme (sn).")]
        public float Cooldown = 1f;

        public string UseLabel { get { return "Dugme"; } }
        public bool CanUse { get { return Time.time >= _nextUse; } }

        float _nextUse;

        public void ConfigureFrom(BSPEntityInfo info)
        {
            if (info == null) return;
            Target = info.Target;
        }

        public void Use()
        {
            if (!CanUse) return;
            _nextUse = Time.time + Cooldown;

            int fired = Fire(Target);
            Debug.Log("[MapButton] " + name + " -> '" + Target + "' (" + fired + " nesne tetiklendi)");
        }

        /// <summary>Verilen isimdeki tum kapilari acar/kapatir. Tetiklenen sayisini doner.</summary>
        public static int Fire(string targetName)
        {
            if (string.IsNullOrEmpty(targetName)) return 0;

            int count = 0;
            var infos = Object.FindObjectsByType<BSPEntityInfo>(FindObjectsInactive.Include,
                                                                FindObjectsSortMode.None);
            for (int i = 0; i < infos.Length; i++)
            {
                var info = infos[i];
                if (info == null || !string.Equals(info.TargetName, targetName,
                                                   System.StringComparison.OrdinalIgnoreCase))
                    continue;

                var door = info.GetComponent<MapDoor>();
                if (door != null) { door.Toggle(); count++; continue; }

                var breakable = info.GetComponent<MapBreakable>();
                if (breakable != null) { breakable.Break(); count++; }
            }
            return count;
        }

        /// <summary>Su an sahnedeki tum kullanilabilir nesneler (debug/denetim icin).</summary>
        public static List<IMapUsable> FindAll()
        {
            var result = new List<IMapUsable>();
            var all = Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include,
                                                              FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                var usable = all[i] as IMapUsable;
                if (usable != null) result.Add(usable);
            }
            return result;
        }
    }
}
