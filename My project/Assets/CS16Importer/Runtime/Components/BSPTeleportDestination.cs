using UnityEngine;

namespace CS16Importer
{
    /// <summary>info_teleport_destination / info_target - where a teleport sends you.</summary>
    [AddComponentMenu("CS 1.6 Importer/Teleport Destination")]
    public class BSPTeleportDestination : MonoBehaviour
    {
        public string DestinationName;

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.4f, 1f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, 0.3f);
            Gizmos.DrawRay(transform.position, transform.forward);
        }
    }
}
