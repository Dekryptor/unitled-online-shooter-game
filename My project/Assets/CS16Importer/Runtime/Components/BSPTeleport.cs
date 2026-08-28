using System.Collections.Generic;
using UnityEngine;

namespace CS16Importer
{
    /// <summary>
    /// trigger_teleport converted to a working Unity trigger. Moves whatever enters it
    /// to the linked destination, exactly like the GoldSrc entity does.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    [AddComponentMenu("CS 1.6 Importer/Teleport")]
    public class BSPTeleport : MonoBehaviour
    {
        public string TargetName;
        public Transform Destination;

        [Tooltip("Keep the incoming velocity (bhop maps rely on this).")]
        public bool PreserveVelocity = true;

        [Tooltip("Rotate the incoming velocity by the destination's rotation difference.")]
        public bool RotateVelocity = false;

        public float Cooldown = 0.25f;

        readonly Dictionary<Transform, float> _lastUse = new Dictionary<Transform, float>();

        void Reset()
        {
            var c = GetComponent<Collider>();
            if (c != null) c.isTrigger = true;
        }

        void OnTriggerEnter(Collider other)
        {
            if (Destination == null || other == null) return;

            Transform root = other.attachedRigidbody != null
                ? other.attachedRigidbody.transform
                : other.transform.root;

            if (_lastUse.TryGetValue(root, out float last) && Time.time - last < Cooldown) return;
            _lastUse[root] = Time.time;

            var cc = root.GetComponent<CharacterController>();
            var rb = other.attachedRigidbody;

            Vector3 velocity = rb != null ? rb.linearVelocity : Vector3.zero;
            Quaternion delta = RotateVelocity
                ? Destination.rotation * Quaternion.Inverse(root.rotation)
                : Quaternion.identity;

            bool ccWasEnabled = cc != null && cc.enabled;
            if (ccWasEnabled) cc.enabled = false;

            root.SetPositionAndRotation(Destination.position, Destination.rotation);

            if (ccWasEnabled) cc.enabled = true;

            if (rb != null)
            {
                rb.position = Destination.position;
                rb.linearVelocity = PreserveVelocity
                    ? (RotateVelocity ? delta * velocity : velocity)
                    : Vector3.zero;
            }
        }

        void OnDrawGizmosSelected()
        {
            if (Destination == null) return;
            Gizmos.color = new Color(0.4f, 1f, 0.6f);
            Gizmos.DrawLine(transform.position, Destination.position);
            Gizmos.DrawWireSphere(Destination.position, 0.25f);
        }
    }
}
