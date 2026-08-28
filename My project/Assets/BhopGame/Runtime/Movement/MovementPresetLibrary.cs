using System.Collections.Generic;
using UnityEngine;

namespace BhopGame.Movement
{
    /// <summary>
    /// Oyundaki tum movement preset'lerinin listesi. Lobi harita secimi (Faz 5) ve
    /// <see cref="MovementPresetSwitcher"/> bunun uzerinden calisir.
    /// </summary>
    [CreateAssetMenu(fileName = "MovementPresets", menuName = "Bhop/Movement Preset Library", order = 1)]
    public class MovementPresetLibrary : ScriptableObject
    {
        [Tooltip("Secilebilir preset'ler. Sira lobide gosterilen siradir.")]
        public List<SourceMovementConfig> Presets = new List<SourceMovementConfig>();

        [Tooltip("Harita bir preset belirtmezse kullanilacak olan.")]
        public SourceMovementConfig Default;

        public int Count { get { return Presets != null ? Presets.Count : 0; } }

        public SourceMovementConfig Get(int index)
        {
            if (Presets == null || Presets.Count == 0) return Default;
            index = ((index % Presets.Count) + Presets.Count) % Presets.Count;
            return Presets[index];
        }

        /// <summary>DisplayName ile preset bulur (buyuk/kucuk harf duyarsiz). Yoksa Default.</summary>
        public SourceMovementConfig Find(string displayName)
        {
            if (Presets != null)
            {
                for (int i = 0; i < Presets.Count; i++)
                {
                    var p = Presets[i];
                    if (p != null && string.Equals(p.DisplayName, displayName,
                                                   System.StringComparison.OrdinalIgnoreCase))
                        return p;
                }
            }
            return Default;
        }

        public int IndexOf(SourceMovementConfig preset)
        {
            if (Presets == null || preset == null) return -1;
            return Presets.IndexOf(preset);
        }
    }
}
