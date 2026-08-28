using UnityEngine;
using UnityEngine.InputSystem;

namespace BhopGame.Movement
{
    /// <summary>
    /// Oyun icinde preset degistirmeyi saglar — hissiyat karsilastirmasi icin.
    /// Faz 5'te harita basina preset secimi bu bilesenin <see cref="Apply"/> metodunu cagiracak.
    /// </summary>
    [RequireComponent(typeof(SourcePlayerMovement))]
    [DisallowMultipleComponent]
    public class MovementPresetSwitcher : MonoBehaviour
    {
        [Header("Referanslar")]
        public MovementPresetLibrary Library;

        [Tooltip("Bos birakilirsa ayni GameObject'ten alinir.")]
        public SourcePlayerMovement Movement;

        [Header("Girdi")]
        [Tooltip("Bu tusa basinca siradaki preset'e gecer. Test/gelistirme icin.")]
        public Key CycleKey = Key.F1;

        [Tooltip("Kapatilirsa tus dinlenmez (yayin build'inde kapatilabilir).")]
        public bool AllowHotkey = true;

        int _index;

        /// <summary>Aktif preset degistiginde tetiklenir (HUD dinler).</summary>
        public event System.Action<SourceMovementConfig> PresetChanged;

        public SourceMovementConfig Current
        {
            get { return Movement != null ? Movement.Config : null; }
        }

        void Awake()
        {
            if (Movement == null) Movement = GetComponent<SourcePlayerMovement>();
            if (Library != null && Movement != null)
            {
                int found = Library.IndexOf(Movement.Config);
                _index = found >= 0 ? found : 0;
            }
        }

        void Update()
        {
            if (!AllowHotkey || Library == null || Library.Count == 0) return;

            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb[CycleKey].wasPressedThisFrame) Next();
        }

        public void Next()
        {
            if (Library == null || Library.Count == 0) return;
            Apply(_index + 1);
        }

        /// <summary>Kutuphanedeki index'e gore preset uygular.</summary>
        public void Apply(int index)
        {
            if (Library == null || Library.Count == 0 || Movement == null) return;

            _index = ((index % Library.Count) + Library.Count) % Library.Count;
            var preset = Library.Get(_index);
            if (preset == null) return;

            Movement.ApplyPreset(preset);
            if (PresetChanged != null) PresetChanged(preset);
        }

        /// <summary>Ada gore preset uygular (harita tanimindan gelir).</summary>
        public void Apply(string displayName)
        {
            if (Library == null) return;
            var preset = Library.Find(displayName);
            if (preset == null) return;
            Apply(Library.IndexOf(preset));
        }
    }
}
