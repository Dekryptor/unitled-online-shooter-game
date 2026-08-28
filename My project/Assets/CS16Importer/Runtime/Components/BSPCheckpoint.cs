using System.Collections.Generic;
using UnityEngine;

namespace CS16Importer
{
    /// <summary>
    /// A bhop / surf style checkpoint. Remembers the last checkpoint each transform
    /// touched so a respawn system can send the player back to it.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    [AddComponentMenu("CS 1.6 Importer/Checkpoint")]
    public class BSPCheckpoint : MonoBehaviour
    {
        public int Order;
        public string TargetName;

        static readonly Dictionary<Transform, BSPCheckpoint> Last = new Dictionary<Transform, BSPCheckpoint>();

        public static BSPCheckpoint GetLast(Transform who)
            => who != null && Last.TryGetValue(who, out var cp) ? cp : null;

        public static void Clear() => Last.Clear();

        void OnTriggerEnter(Collider other)
        {
            Transform root = other.attachedRigidbody != null
                ? other.attachedRigidbody.transform
                : other.transform.root;
            Last[root] = this;
        }
    }
}
