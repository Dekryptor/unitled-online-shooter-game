using UnityEngine;
using CS16Importer;

namespace BhopGame.Maps
{
    /// <summary>
    /// GoldSrc <c>func_door</c> ve <c>func_door_rotating</c>.
    ///
    /// Kayan kapi: gorunmez bir dogru boyunca kayar. Ne kadar kayacagi GoldSrc kuralidir —
    /// kapinin o yondeki kalinligi eksi <c>lip</c>. Yani kapi tam kendi boyu kadar
    /// kayip duvarin icinde kaybolur.
    ///
    /// Donen kapi: bir eksen etrafinda <c>distance</c> derece doner.
    /// </summary>
    [DisallowMultipleComponent]
    public class MapDoor : MonoBehaviour, IMapUsable
    {
        public enum DoorKind { Sliding, Rotating }

        [Header("Tur")]
        public DoorKind Kind = DoorKind.Sliding;

        [Header("Kayan kapi")]
        [Tooltip("Kayma yonu (birim vektor, Unity uzayinda).")]
        public Vector3 MoveDirection = Vector3.up;

        [Tooltip("Kayma mesafesi (unit). Otomatik hesaplanir ama elle degistirilebilir.")]
        public float MoveDistance = 64f;

        [Header("Donen kapi")]
        [Tooltip("Donus ekseni.")]
        public Vector3 RotationAxis = Vector3.up;

        [Tooltip("Donus acisi (derece).")]
        public float RotationAngle = 90f;

        [Header("Ortak")]
        [Tooltip("Hiz: kayan kapida u/s, donen kapida derece/s.")]
        public float Speed = 100f;

        [Tooltip("Acik kalma suresi (sn). -1 = elle kapatilana kadar acik kalir.")]
        public float AutoCloseDelay = 4f;

        [Tooltip("E ile kullanilabilir mi? Kapali ise sadece dugme/tetik acabilir.")]
        public bool UsableByHand = true;

        public string UseLabel { get { return "Kapi"; } }
        public bool CanUse { get { return UsableByHand && !_moving; } }

        Vector3 _closedPos;
        Quaternion _closedRot;
        bool _open;
        bool _moving;
        float _closeAt = -1f;

        void Awake()
        {
            _closedPos = transform.position;
            _closedRot = transform.rotation;
        }

        public void ConfigureFrom(BSPEntityInfo info)
        {
            if (info == null) return;

            float speed = ReadFloat(info, "speed", 100f);
            if (speed > 0f) Speed = speed;

            AutoCloseDelay = ReadFloat(info, "wait", 4f);

            if (string.Equals(info.ClassName, "func_door_rotating", System.StringComparison.OrdinalIgnoreCase))
            {
                Kind = DoorKind.Rotating;
                RotationAngle = ReadFloat(info, "distance", 90f);
                RotationAxis = Vector3.up;      // GoldSrc varsayilani: dikey eksen
            }
            else
            {
                Kind = DoorKind.Sliding;
                MoveDirection = MapPush.DirectionFromAngles(info.Get("angles", "0 -1 0"));

                // GoldSrc: mesafe = kapinin o yondeki kalinligi - lip.
                float lip = ReadFloat(info, "lip", 0f);
                MoveDistance = Mathf.Max(1f, ThicknessAlong(MoveDirection) - lip);
            }
        }

        public void Use()
        {
            if (_moving) return;
            Toggle();
        }

        /// <summary>Dugme/tetik de bunu cagirir.</summary>
        public void Toggle()
        {
            _open = !_open;
            _moving = true;
            _closeAt = (_open && AutoCloseDelay >= 0f) ? Time.time + AutoCloseDelay : -1f;
        }

        void Update()
        {
            if (_moving) StepToward();
            else if (_open && _closeAt > 0f && Time.time >= _closeAt) Toggle();
        }

        void StepToward()
        {
            if (Kind == DoorKind.Sliding)
            {
                Vector3 target = _open
                    ? _closedPos + MoveDirection.normalized * MoveDistance
                    : _closedPos;

                transform.position = Vector3.MoveTowards(transform.position, target, Speed * Time.deltaTime);
                if ((transform.position - target).sqrMagnitude < 0.0001f) _moving = false;
            }
            else
            {
                Quaternion target = _open
                    ? _closedRot * Quaternion.AngleAxis(RotationAngle, RotationAxis)
                    : _closedRot;

                transform.rotation = Quaternion.RotateTowards(transform.rotation, target, Speed * Time.deltaTime);
                if (Quaternion.Angle(transform.rotation, target) < 0.05f) _moving = false;
            }
        }

        float ThicknessAlong(Vector3 dir)
        {
            var col = GetComponentInChildren<Collider>(true);
            if (col == null) return 64f;

            Vector3 e = col.bounds.extents * 2f;
            dir = dir.normalized;
            return Mathf.Abs(dir.x) * e.x + Mathf.Abs(dir.y) * e.y + Mathf.Abs(dir.z) * e.z;
        }

        static float ReadFloat(BSPEntityInfo info, string key, float fallback)
        {
            float v;
            return float.TryParse(info.Get(key, ""), System.Globalization.NumberStyles.Float,
                                  System.Globalization.CultureInfo.InvariantCulture, out v) ? v : fallback;
        }
    }
}
