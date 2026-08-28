using System;
using UnityEngine;

namespace CS16Importer
{
    /// <summary>
    /// Generic trigger volume (trigger_multiple, trigger_once, trigger_push, func_buyzone, ...).
    /// Exposes plain C# events so gameplay code can hook it without a hard dependency.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    [AddComponentMenu("CS 1.6 Importer/Trigger Volume")]
    public class BSPTriggerVolume : MonoBehaviour
    {
        public string ClassName;
        public string TargetName;
        public string Target;
        public bool FireOnce;

        public event Action<BSPTriggerVolume, Collider> Entered;
        public event Action<BSPTriggerVolume, Collider> Exited;

        bool _fired;

        void Reset()
        {
            var c = GetComponent<Collider>();
            if (c != null) c.isTrigger = true;
        }

        void OnTriggerEnter(Collider other)
        {
            if (FireOnce && _fired) return;
            _fired = true;
            Entered?.Invoke(this, other);
        }

        void OnTriggerExit(Collider other) => Exited?.Invoke(this, other);
    }
}
