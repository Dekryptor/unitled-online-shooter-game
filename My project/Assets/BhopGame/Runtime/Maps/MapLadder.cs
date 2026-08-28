using System.Collections.Generic;
using UnityEngine;

namespace BhopGame.Maps
{
    /// <summary>
    /// Bir func_ladder hacmini oyun tarafina tanitir. CS16Importer bunlari
    /// <c>BSPTriggerVolume</c> olarak uretiyor; <see cref="MapFlowController"/>
    /// harita yuklenince ClassName == "func_ladder" olanlara bu bileseni ekliyor.
    ///
    /// Unity trigger olaylarina guvenmiyoruz — movement kendi tick'inde
    /// AABB kesisimi ile soruyor, boylece 128 Hz simulasyonla ayni karede calisiyor.
    /// </summary>
    /// <remarks>
    /// [ExecuteAlways] sart: Unity edit mode'da OnEnable cagirmaz, dolayisiyla
    /// editor testlerinde merdiven listesi bos kalirdi.
    /// </remarks>
    [ExecuteAlways]
    [RequireComponent(typeof(Collider))]
    [DisallowMultipleComponent]
    public class MapLadder : MonoBehaviour
    {
        static readonly List<MapLadder> s_Active = new List<MapLadder>();

        /// <summary>Sahnedeki aktif merdivenler.</summary>
        public static IReadOnlyList<MapLadder> Active { get { return s_Active; } }

        Collider _collider;

        public Bounds WorldBounds
        {
            get
            {
                if (_collider == null) _collider = GetComponent<Collider>();
                return _collider != null ? _collider.bounds : new Bounds(transform.position, Vector3.one);
            }
        }

        void OnEnable()
        {
            _collider = GetComponent<Collider>();
            if (!s_Active.Contains(this)) s_Active.Add(this);
        }

        void OnDisable()
        {
            s_Active.Remove(this);
        }

        /// <summary>
        /// Merdiven yuzeyinin normali: hacmin INCE yatay ekseni duvara diktir,
        /// isaret oyuncuya dogru secilir.
        /// </summary>
        public Vector3 OutwardNormal(Vector3 point)
        {
            Bounds b = WorldBounds;
            Vector3 d = point - b.center;

            bool thinX = b.extents.x <= b.extents.z;
            float along = thinX ? d.x : d.z;
            float sign = along >= 0f ? 1f : -1f;

            return thinX ? new Vector3(sign, 0f, 0f) : new Vector3(0f, 0f, sign);
        }
    }
}
