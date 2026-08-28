using UnityEngine;

namespace BhopGame.Weapons
{
    /// <summary>
    /// Antrenman kuklasi. Ates edip nisan alistirmak icin — oyuncu gibi vurulur,
    /// canı bitince yikilir, bir sure sonra ayaga kalkar.
    ///
    /// Ag yok: kukla tamamen yerel. Herkes kendi ekranindaki kuklayi vuruyor.
    /// Antrenman hedefi icin dogru olan bu; senkron etmek gereksiz trafik olurdu.
    /// </summary>
    [DisallowMultipleComponent]
    public class TargetDummy : MonoBehaviour, IDamageable
    {
        [Header("Can")]
        public float MaxHealth = 100f;

        [Tooltip("Yikildiktan kac saniye sonra tekrar ayaga kalkar.")]
        public float RespawnDelay = 3f;

        [Header("Gorunum")]
        [Tooltip("Normal renk.")]
        public Color BodyColor = new Color(0.85f, 0.72f, 0.45f);

        [Tooltip("Vurulunca kisa sureligine bu renge doner.")]
        public Color FlashColor = new Color(1f, 0.35f, 0.25f);

        [Tooltip("Yikilinca devrilme acisi (derece).")]
        public float FallAngle = 85f;

        public float Health { get; private set; }
        public bool IsDead { get; private set; }

        /// <summary>Bu kuklaya toplam kac isabet alindi (denetim icin).</summary>
        public int HitCount { get; private set; }

        Renderer[] _renderers;
        MaterialPropertyBlock _block;
        Quaternion _standRotation;
        float _deadUntil;
        float _flash;

        void Awake()
        {
            _renderers = GetComponentsInChildren<Renderer>(true);
            _block = new MaterialPropertyBlock();
            _standRotation = transform.rotation;
            Health = MaxHealth;
            ApplyColor(BodyColor);
        }

        void Update()
        {
            if (IsDead)
            {
                // Yavasca devril.
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation, _standRotation * Quaternion.Euler(FallAngle, 0f, 0f),
                    260f * Time.deltaTime);

                if (Time.time >= _deadUntil) Revive();
                return;
            }

            if (_flash > 0f)
            {
                _flash = Mathf.MoveTowards(_flash, 0f, Time.deltaTime * 5f);
                ApplyColor(Color.Lerp(BodyColor, FlashColor, _flash));
            }
        }

        public void TakeDamage(float amount, PlayerHealth attacker)
        {
            if (IsDead) return;

            HitCount++;
            Health -= amount;
            _flash = 1f;

            if (Health > 0f) return;

            IsDead = true;
            _deadUntil = Time.time + RespawnDelay;
            SetCollidersEnabled(false);
        }

        void Revive()
        {
            IsDead = false;
            Health = MaxHealth;
            transform.rotation = _standRotation;
            SetCollidersEnabled(true);
            ApplyColor(BodyColor);
        }

        void SetCollidersEnabled(bool on)
        {
            var cols = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++) cols[i].enabled = on;
        }

        /// <summary>
        /// Rengi MaterialPropertyBlock ile veriyoruz — renderer.material kullanmak
        /// her kukla icin materyal kopyasi uretip batch'i bozardi.
        /// </summary>
        void ApplyColor(Color c)
        {
            if (_renderers == null) return;

            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] == null) continue;
                _renderers[i].GetPropertyBlock(_block);
                _block.SetColor("_BaseColor", c);
                _block.SetColor("_Color", c);
                _renderers[i].SetPropertyBlock(_block);
            }
        }
    }
}
