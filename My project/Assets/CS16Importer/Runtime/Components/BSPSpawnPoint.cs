using UnityEngine;

namespace CS16Importer
{
    /// <summary>A player start converted from info_player_start / info_player_deathmatch.</summary>
    [AddComponentMenu("CS 1.6 Importer/Spawn Point")]
    public class BSPSpawnPoint : MonoBehaviour
    {
        public BspTeam Team = BspTeam.None;
        public string SourceClassName;
        public int Order;

        [Tooltip("Drawn in the scene view so spawns are easy to find.")]
        public float GizmoHeight = 1.8f;

        /// <summary>Moves a transform onto this spawn point (CharacterController safe).</summary>
        public void Apply(Transform target)
        {
            if (target == null) return;
            var cc = target.GetComponent<CharacterController>();
            bool had = cc != null && cc.enabled;
            if (had) cc.enabled = false;
            target.SetPositionAndRotation(transform.position, transform.rotation);
            if (had) cc.enabled = true;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = Team == BspTeam.CounterTerrorist ? new Color(0.35f, 0.6f, 1f)
                        : Team == BspTeam.Terrorist ? new Color(1f, 0.75f, 0.3f)
                        : Color.white;
            Vector3 p = transform.position;
            Gizmos.DrawWireCube(p + Vector3.up * (GizmoHeight * 0.5f),
                new Vector3(0.8f, GizmoHeight, 0.8f));
            Gizmos.DrawRay(p + Vector3.up * (GizmoHeight * 0.5f), transform.forward);
        }
    }
}
