using System.Collections.Generic;
using UnityEngine;
using CS16Importer;

namespace BhopGame.Maps
{
    /// <summary>
    /// GoldSrc <c>trigger_push</c>. Importer bunlari yalnizca <see cref="BSPTriggerVolume"/>
    /// olarak uretiyordu ve hicbir kod okumuyordu — bhop_ytt_neon_light'taki iki itme
    /// bolumu bu yuzden gecilemiyordu.
    ///
    /// GoldSrc semantigi (CTriggerPush::Touch): itme oyuncunun HIZINA eklenmez,
    /// <c>basevelocity</c> olarak verilir. Yani hacmin icindeyken tasinirsin, cikinca
    /// ekstra hiz UZERINDE KALMAZ. Hiza eklemek her tick birikip oyuncuyu haritadan
    /// firlatir — bu yuzden <see cref="MoveState.BaseVelocity"/> ayri tutuluyor.
    /// </summary>
    /// <remarks>
    /// [ExecuteAlways] sart: edit mode'da OnEnable calismaz, editor testlerinde liste
    /// bos kalirdi (bkz. <see cref="MapLadder"/>).
    /// </remarks>
    [ExecuteAlways]
    [RequireComponent(typeof(Collider))]
    [DisallowMultipleComponent]
    public class MapPush : MonoBehaviour
    {
        static readonly List<MapPush> s_Active = new List<MapPush>();

        /// <summary>Sahnedeki aktif itme hacimleri.</summary>
        public static IReadOnlyList<MapPush> Active { get { return s_Active; } }

        /// <summary>Bir itme hacminin oyuncuya ne yaptigi.</summary>
        public enum PushMode
        {
            /// <summary>
            /// **Firlatma (varsayilan).** Hacme girilince hiza BIR KEZ eklenir ve
            /// uzerinde kalir; hacimden cikinca kesilmez. Kullanicinin istedigi
            /// davranis: "firlatması gerekiyor, alandan çıkınca direkt eski hıza dönmemeli".
            /// </summary>
            Launch = 0,

            /// <summary>
            /// **Tasima.** Orijinal GoldSrc semantigi (CTriggerPush::Touch): itme
            /// basevelocity olarak verilir, yalnizca hacmin ICINDE tasir, cikinca
            /// hicbir sey kalmaz. Konveyor bantlari icin dogrusu budur.
            /// </summary>
            Carry = 1,
        }

        [Tooltip("Firlatma mi tasima mi. Varsayilan Firlatma — hiz ustte kalir.")]
        public PushMode Mode = PushMode.Launch;

        [Tooltip("Itme hizi (u/s) — entity'nin 'speed' anahtari.")]
        public float Speed = 400f;

        [Tooltip("Firlatma modunda hiza uygulanan carpan. Haritalarin kendi 'speed' " +
                 "degeri CS 1.6 icin ayarlandigi icin cogu zaman yetersiz kaliyor; " +
                 "bu carpan Inspector'dan yukseltilebilir.")]
        public float LaunchMultiplier = 2f;

        /// <summary>
        /// Firlatma modunda hiza eklenecek impuls. <see cref="LaunchMultiplier"/>
        /// burada uygulanir — <see cref="PushVelocity"/> (tasima modu) etkilenmez.
        /// </summary>
        public Vector3 LaunchImpulse
        {
            get { return Direction.normalized * (Speed * LaunchMultiplier); }
        }

        [Tooltip("Itme yonu (birim vektor, Unity uzayinda) — entity'nin 'angles' anahtarindan.")]
        public Vector3 Direction = Vector3.forward;

        Collider _collider;

        public Vector3 PushVelocity { get { return Direction.normalized * Speed; } }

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
        /// Importer'in biraktigi entity anahtarlarindan (speed / angles) kendini kurar.
        /// false donerse bu hacim bir trigger_push degildir.
        /// </summary>
        public bool ConfigureFrom(BSPEntityInfo info)
        {
            if (info == null) return false;

            float speed;
            if (!float.TryParse(info.Get("speed", "0"), System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out speed) || speed == 0f)
                return false;

            Speed = speed;
            Direction = DirectionFromAngles(info.Get("angles", ""));
            return true;
        }

        /// <summary>
        /// GoldSrc UTIL_SetMovedir: "0 -1 0" yukari, "0 -2 0" asagi, digerleri
        /// AngleVectors(angles).forward. Unity'ye cevrim importer'in kendi
        /// <see cref="BspSpace.AnglesToUnity"/>'siyle ayni olmali.
        /// </summary>
        public static Vector3 DirectionFromAngles(string angles)
        {
            Vector3 a;
            if (!TryParseVector(angles, out a)) return Vector3.forward;

            if (Mathf.Approximately(a.x, 0f) && Mathf.Approximately(a.z, 0f))
            {
                if (Mathf.Approximately(a.y, -1f)) return Vector3.up;
                if (Mathf.Approximately(a.y, -2f)) return Vector3.down;
            }

            return BspSpace.AnglesToUnity(a) * Vector3.forward;
        }

        static bool TryParseVector(string s, out Vector3 v)
        {
            v = Vector3.zero;
            if (string.IsNullOrEmpty(s)) return false;

            string[] parts = s.Split(new[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) return false;

            var ci = System.Globalization.CultureInfo.InvariantCulture;
            float x, y, z;
            if (!float.TryParse(parts[0], System.Globalization.NumberStyles.Float, ci, out x)) return false;
            if (!float.TryParse(parts[1], System.Globalization.NumberStyles.Float, ci, out y)) return false;
            if (!float.TryParse(parts[2], System.Globalization.NumberStyles.Float, ci, out z)) return false;

            v = new Vector3(x, y, z);
            return true;
        }

        void OnDrawGizmosSelected()
        {
            Bounds b = WorldBounds;
            Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.9f);
            Gizmos.DrawWireCube(b.center, b.size);
            Gizmos.DrawRay(b.center, Direction.normalized * Mathf.Max(32f, Speed * 0.2f));
        }
    }
}
