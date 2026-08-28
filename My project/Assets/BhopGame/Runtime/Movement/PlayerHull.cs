using UnityEngine;

namespace BhopGame.Movement
{
    /// <summary>
    /// Oyuncunun AABB hull'u ve dunyayla tek carpisma temasi.
    /// CharacterController KULLANILMIYOR — Source'un collide-and-slide'i
    /// <see cref="MovementTick"/> icinde, buradaki supurmelerle cozuluyor.
    /// Bu transform ASLA donmez; kamera ayri bir child olarak doner.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    [DisallowMultipleComponent]
    public class PlayerHull : MonoBehaviour, IHullCaster, ILadderProbe, IPushProbe
    {
        [Header("Carpisma")]
        [Tooltip("Hull'un carpisacagi katmanlar. Player katmani disarida birakilmali.")]
        public LayerMask WorldMask = ~(1 << 3);

        [Tooltip("Supurme kutusunu bu kadar kucultup baslangic temasi hatalarini onler.")]
        public float CastShrink = 0.01f;

        [Tooltip("Supurmeyi bu kadar geriden baslatir. PhysX, baslangicta TEMAS eden collider'i " +
                 "yok sayar; bu olmadan yuzeye yaslanmis hull (ozellikle surf rampasi) hicbir " +
                 "carpisma bildirmez ve oyuncu icinden gecer.")]
        public float SweepBackoff = 0.5f;

        [Tooltip("Ic ice gecmeyi cozmek icin maksimum iterasyon.")]
        public int DepenetrationIterations = 4;

        [Header("Gorsellestirme")]
        public bool DrawHullGizmo = true;

        BoxCollider _box;
        Vector3 _halfExtents = new Vector3(16f, 36f, 16f);
        static readonly Collider[] s_Overlaps = new Collider[16];

        /// <summary>Aktif hull'un yari boyutlari (x, y, z).</summary>
        public Vector3 HalfExtents { get { return _halfExtents; } }

        /// <summary>
        /// Edit mode'da (test runner) Awake calismaz — bu yuzden tembel cozum.
        /// </summary>
        BoxCollider Box
        {
            get
            {
                if (_box == null) _box = GetComponent<BoxCollider>();
                return _box;
            }
        }

        void Awake()
        {
            ApplyHullToCollider();
        }

        /// <summary>Hull boyutunu degistirir (comelme). Collider da guncellenir.</summary>
        public void SetHalfExtents(Vector3 halfExtents)
        {
            _halfExtents = halfExtents;
            ApplyHullToCollider();
        }

        void ApplyHullToCollider()
        {
            BoxCollider box = Box;
            if (box == null) return;
            box.size = _halfExtents * 2f;
            box.center = new Vector3(0f, _halfExtents.y, 0f);   // origin = ayaklar
        }

        // ------------------------------------------------------------- IHullCaster

        public bool SweepHull(Vector3 feet, Vector3 halfExtents, Vector3 delta,
                              out Vector3 endFeet, out Vector3 hitNormal, out float fraction)
        {
            endFeet = feet + delta;
            hitNormal = Vector3.up;
            fraction = 1f;

            float dist = delta.magnitude;
            if (dist < 1e-6f) return false;

            Vector3 dir = delta / dist;
            Vector3 center = feet + Vector3.up * halfExtents.y;
            Vector3 castHalf = halfExtents - Vector3.one * CastShrink;

            // Geriden basla: yuzeye yaslanmis hull'da PhysX aksi halde "initial overlap"
            // sayip hicbir sey dondurmez.
            float backoff = Mathf.Max(0f, SweepBackoff);
            Vector3 origin = center - dir * backoff;

            RaycastHit hit;
            bool blocked = Physics.BoxCast(origin, castHalf, dir, out hit, Quaternion.identity,
                                           dist + backoff, WorldMask, QueryTriggerInteraction.Ignore);
            if (!blocked) return false;

            // Unity, kutu baslangicta ic iceyken distance=0 ve normal=0 dondurebilir.
            if (hit.normal.sqrMagnitude < 0.5f)
            {
                hitNormal = ResolveNormalFromPenetration(feet, halfExtents, hit.collider, dir);
                fraction = 0f;
                endFeet = feet;
                return true;
            }

            float travel = Mathf.Max(0f, (hit.distance - backoff) - MovementTick.DistEpsilon);
            if (travel > dist) return false;                 // carpisma supurme menzilinin otesinde

            fraction = Mathf.Clamp01(travel / dist);
            endFeet = feet + dir * travel;
            hitNormal = hit.normal;
            return true;
        }

        public bool HullOverlaps(Vector3 feet, Vector3 halfExtents)
        {
            Vector3 center = feet + Vector3.up * halfExtents.y;
            Vector3 checkHalf = halfExtents - Vector3.one * (CastShrink * 2f);
            return Physics.CheckBox(center, checkHalf, Quaternion.identity, WorldMask,
                                    QueryTriggerInteraction.Ignore);
        }

        public Vector3 Depenetrate(Vector3 feet, Vector3 halfExtents)
        {
            BoxCollider box = Box;
            if (box == null) return feet;

            Vector3 pos = feet;
            Vector3 savedSize = box.size;
            Vector3 savedCenter = box.center;
            box.size = halfExtents * 2f;
            box.center = new Vector3(0f, halfExtents.y, 0f);

            for (int it = 0; it < DepenetrationIterations; it++)
            {
                Vector3 center = pos + Vector3.up * halfExtents.y;
                int count = Physics.OverlapBoxNonAlloc(center, halfExtents, s_Overlaps,
                                                       Quaternion.identity, WorldMask,
                                                       QueryTriggerInteraction.Ignore);
                if (count == 0) break;

                bool moved = false;
                for (int i = 0; i < count; i++)
                {
                    Collider col = s_Overlaps[i];
                    if (col == null || col == box) continue;

                    Vector3 n;
                    float d;
                    // DIKKAT: positionA transform pozisyonudur; box.center (0, half.y, 0)
                    // bunun UZERINE eklenir. Buraya kutu merkezini vermek hull'u 36 unit
                    // yukari kaydirir ve depenetration sessizce hicbir sey yapmaz.
                    if (Physics.ComputePenetration(box, pos, Quaternion.identity,
                                                   col, col.transform.position, col.transform.rotation,
                                                   out n, out d))
                    {
                        pos += n * (d + MovementTick.DistEpsilon);
                        moved = true;
                    }
                }
                if (!moved) break;
            }

            box.size = savedSize;
            box.center = savedCenter;
            return pos;
        }

        // ------------------------------------------------------------- ILadderProbe

        public bool TryGetLadder(Vector3 feet, Vector3 halfExtents, out Vector3 normal)
        {
            normal = Vector3.up;

            var ladders = Maps.MapLadder.Active;
            if (ladders == null || ladders.Count == 0) return false;

            var hull = new Bounds(feet + Vector3.up * halfExtents.y, halfExtents * 2f);

            for (int i = 0; i < ladders.Count; i++)
            {
                var ladder = ladders[i];
                if (ladder == null) continue;
                if (!ladder.WorldBounds.Intersects(hull)) continue;

                normal = ladder.OutwardNormal(hull.center);
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------- IPushProbe

        public Vector3 GetPushVelocity(Vector3 feet, Vector3 halfExtents)
        {
            var pushes = Maps.MapPush.Active;
            if (pushes == null || pushes.Count == 0) return Vector3.zero;

            var hull = new Bounds(feet + Vector3.up * halfExtents.y, halfExtents * 2f);

            Vector3 total = Vector3.zero;
            for (int i = 0; i < pushes.Count; i++)
            {
                var push = pushes[i];
                if (push == null) continue;
                if (push.Mode != Maps.MapPush.PushMode.Carry) continue;   // firlatanlar ayri yoldan
                if (!push.WorldBounds.Intersects(hull)) continue;
                total += push.PushVelocity;      // GoldSrc: ust uste binen hacimler toplanir
            }
            return total;
        }

        /// <summary>
        /// Firlatma modlu ilk hacmi bulur. <see cref="GetPushVelocity"/>'den ayri
        /// tutuluyor cunku firlatma hiza BIR KEZ eklenip uzerinde kaliyor; ust uste
        /// binen hacimleri toplamak burada oyuncuyu haritadan cikarirdi.
        ///
        /// Kimlik olarak <c>GetInstanceID</c> kullaniliyor: sahne icinde tekil ve
        /// bileşen yok edilmedigi surece sabit.
        /// </summary>
        public bool TryGetLaunch(Vector3 feet, Vector3 halfExtents, out Vector3 impulse, out int volumeId)
        {
            impulse = Vector3.zero;
            volumeId = 0;

            var pushes = Maps.MapPush.Active;
            if (pushes == null || pushes.Count == 0) return false;

            var hull = new Bounds(feet + Vector3.up * halfExtents.y, halfExtents * 2f);

            for (int i = 0; i < pushes.Count; i++)
            {
                var push = pushes[i];
                if (push == null) continue;
                if (push.Mode != Maps.MapPush.PushMode.Launch) continue;
                if (!push.WorldBounds.Intersects(hull)) continue;

                impulse = push.LaunchImpulse;
                volumeId = push.GetInstanceID();
                return true;
            }
            return false;
        }

        Vector3 ResolveNormalFromPenetration(Vector3 feet, Vector3 halfExtents, Collider other, Vector3 fallbackDir)
        {
            BoxCollider box = Box;
            if (box == null || other == null) return -fallbackDir;

            Vector3 savedSize = box.size;
            Vector3 savedCenter = box.center;
            box.size = halfExtents * 2f;
            box.center = new Vector3(0f, halfExtents.y, 0f);

            Vector3 n;
            float d;
            bool ok = Physics.ComputePenetration(box, feet, Quaternion.identity,
                                                 other, other.transform.position, other.transform.rotation,
                                                 out n, out d);

            box.size = savedSize;
            box.center = savedCenter;

            return ok && n.sqrMagnitude > 1e-6f ? n.normalized : -fallbackDir;
        }

        void OnDrawGizmosSelected()
        {
            if (!DrawHullGizmo) return;
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.35f);
            Vector3 half = Application.isPlaying ? _halfExtents : new Vector3(16f, 36f, 16f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * half.y, half * 2f);
        }
    }
}
