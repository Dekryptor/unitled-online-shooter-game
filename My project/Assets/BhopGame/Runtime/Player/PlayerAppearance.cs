using UnityEngine;

namespace BhopGame.Player
{
    /// <summary>
    /// Oyuncunun rengini govdesine uygular.
    ///
    /// Renk <see cref="MaterialPropertyBlock"/> ile veriliyor: <c>renderer.material</c>
    /// kullanmak her oyuncu icin materyal KOPYASI uretir ve URP'de batch'i bozar;
    /// property block ise paylasilan materyale dokunmaz.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerAppearance : MonoBehaviour
    {
        [Header("Referanslar")]
        [Tooltip("Bos birakilirsa cocuklardaki tum Renderer'lar kullanilir.")]
        public Renderer[] Targets;

        [Tooltip("Renk paleti (Assets/BhopGame/Settings/Player).")]
        public PlayerColorPalette Palette;

        [Header("Shader alanlari")]
        [Tooltip("URP/Lit'te taban renk alani.")]
        public string ColorProperty = "_BaseColor";

        [Tooltip("Built-in / bazi shader'lar bunu kullanir — ikisi de yazilir.")]
        public string FallbackColorProperty = "_Color";

        [Header("Durum (salt okunur)")]
        [SerializeField] int _colorIndex = -1;
        [SerializeField] Color _color = Color.white;

        public int ColorIndex { get { return _colorIndex; } }
        public Color Color { get { return _color; } }

        [Header("Hasar parlamasi")]
        [Tooltip("Vurulunca govdenin donecegi renk. Diger oyuncular isabeti bundan anlar.")]
        public Color DamageColor = new Color(1f, 0.12f, 0.08f);

        [Tooltip("Parlamanin sonme hizi (1/sn). Kucuk = daha uzun kirmizi kalir.")]
        public float DamageFadeSpeed = 2.6f;

        MaterialPropertyBlock _block;
        float _damageFlash;

        void Awake()
        {
            if (Targets == null || Targets.Length == 0)
                Targets = GetComponentsInChildren<Renderer>(true);
        }

        void Update()
        {
            if (_damageFlash <= 0f) return;

            _damageFlash = Mathf.MoveTowards(_damageFlash, 0f, DamageFadeSpeed * Time.deltaTime);
            PushColor(Color.Lerp(_color, DamageColor, _damageFlash));
        }

        /// <summary>
        /// Govdeyi kisa sureligine kizartir. Oyuncunun ASIL rengi (_color) korunur —
        /// parlama sonunce takim/slot rengine geri doner.
        /// </summary>
        public void FlashDamage(float strength)
        {
            _damageFlash = Mathf.Clamp01(strength);
            PushColor(Color.Lerp(_color, DamageColor, _damageFlash));
        }

        /// <summary>Palet index'ine gore rengi uygular.</summary>
        public void ApplyIndex(int index)
        {
            _colorIndex = index;
            Apply(Palette != null ? Palette.Get(index) : UnityEngine.Color.white);
        }

        public void Apply(Color color)
        {
            _color = color;
            PushColor(color);
        }

        /// <summary>Rengi renderer'lara yazar. _color'a DOKUNMAZ (hasar parlamasi icin).</summary>
        void PushColor(Color color)
        {
            if (Targets == null || Targets.Length == 0)
                Targets = GetComponentsInChildren<Renderer>(true);
            if (_block == null) _block = new MaterialPropertyBlock();

            for (int i = 0; i < Targets.Length; i++)
            {
                var r = Targets[i];
                if (r == null) continue;

                r.GetPropertyBlock(_block);
                if (!string.IsNullOrEmpty(ColorProperty)) _block.SetColor(ColorProperty, color);
                if (!string.IsNullOrEmpty(FallbackColorProperty)) _block.SetColor(FallbackColorProperty, color);
                r.SetPropertyBlock(_block);
            }
        }
    }
}
