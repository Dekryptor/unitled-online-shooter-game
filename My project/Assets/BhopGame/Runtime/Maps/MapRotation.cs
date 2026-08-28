using System.Collections.Generic;
using UnityEngine;

namespace BhopGame.Maps
{
    /// <summary>
    /// Haritalarin oynanma sirasi. Faz 7'deki oylama/auto-advance de bu sirayi kullanacak.
    /// </summary>
    [CreateAssetMenu(fileName = "MapRotation", menuName = "Bhop/Map Rotation", order = 11)]
    public class MapRotation : ScriptableObject
    {
        [Tooltip("Oynanma sirasi. Ilk sirada bhop haritalari, sonra normal haritalar.")]
        public List<MapDefinition> Maps = new List<MapDefinition>();

        [Tooltip("Son haritadan sonra basa donsun mu?")]
        public bool Loop = true;

        public int Count { get { return Maps != null ? Maps.Count : 0; } }

        public MapDefinition Get(int index)
        {
            if (Maps == null || Maps.Count == 0) return null;
            index = Wrap(index);
            return Maps[index];
        }

        /// <summary>Index'i listeye sarar (Loop kapaliysa uclarda sabitler).</summary>
        public int Wrap(int index)
        {
            if (Maps == null || Maps.Count == 0) return 0;
            if (Loop) return ((index % Maps.Count) + Maps.Count) % Maps.Count;
            return Mathf.Clamp(index, 0, Maps.Count - 1);
        }

        /// <summary>
        /// Rotasyondaki ILK deathmatch haritasi; yoksa ilk harita.
        /// Menu, LAN testi ve otomatik host ayni haritada bulussun diye tek yerde.
        /// </summary>
        public MapDefinition FirstDeathmatch()
        {
            if (Maps == null || Maps.Count == 0) return null;
            for (int i = 0; i < Maps.Count; i++)
                if (Maps[i] != null && Maps[i].IsDeathmatch) return Maps[i];
            return Maps[0];
        }

        /// <summary>Sahne adina gore haritanin index'ini bulur; yoksa -1.</summary>
        public int IndexOfScene(string sceneName)
        {
            if (Maps == null || string.IsNullOrEmpty(sceneName)) return -1;
            for (int i = 0; i < Maps.Count; i++)
            {
                var m = Maps[i];
                if (m != null && string.Equals(m.SceneName, sceneName,
                                               System.StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }
    }
}
