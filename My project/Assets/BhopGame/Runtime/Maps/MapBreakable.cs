using UnityEngine;
using CS16Importer;

namespace BhopGame.Maps
{
    /// <summary>
    /// GoldSrc <c>func_breakable</c> — camlar, kasalar, tahta paneller.
    ///
    /// Kullanicinin istegi: kirilma animasyonu gerekmiyor, vurunca **aninda yok olsun**.
    /// Yaptigimiz tam olarak bu: renderer'lar ve collider'lar kapatilir, yerine kisa
    /// omurlu bir parca efekti birakilir.
    ///
    /// Sunucu yetkilidir: karar sunucuda verilir, herkese ayni anda bildirilir
    /// (bkz. <see cref="MapBreakableSync"/>).
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class MapBreakable : MonoBehaviour
    {
        [Tooltip("Dayaniklilik. Bu kadar hasar alinca kirilir. Entity'nin 'health' anahtari.")]
        public float Health = 1f;

        [Tooltip("Tek kursunda kirilsin mi? Acikken Health yok sayilir — CS'teki cam gibi.")]
        public bool OneShot = true;

        [Tooltip("Kirilinca birakilan parca efekti (opsiyonel). Bos ise sadece yok olur.")]
        public GameObject BreakEffect;

        [Tooltip("Bu entity'nin haritadaki benzersiz numarasi. Ag uzerinden hangi nesnenin " +
                 "kirildigini bu sayiyla soyluyoruz — isim degil, cunku isimler tekrar edebilir.")]
        public int EntityIndex = -1;

        public bool Broken { get; private set; }

        float _remaining;

        void Awake()
        {
            _remaining = Health;
        }

        public void ConfigureFrom(BSPEntityInfo info)
        {
            if (info == null) return;

            EntityIndex = info.EntityIndex;

            float hp;
            if (float.TryParse(info.Get("health", "0"), System.Globalization.NumberStyles.Float,
                               System.Globalization.CultureInfo.InvariantCulture, out hp) && hp > 0f)
                Health = hp;

            _remaining = Health;
        }

        /// <summary>Hasar uygula. Kirildiysa true doner.</summary>
        public bool ApplyDamage(float amount)
        {
            if (Broken) return false;

            if (OneShot) { Break(); return true; }

            _remaining -= amount;
            if (_remaining > 0f) return false;

            Break();
            return true;
        }

        /// <summary>Nesneyi yok eder. Destroy DEGIL — round basinda geri getirebilelim diye kapatiyoruz.</summary>
        public void Break()
        {
            if (Broken) return;
            Broken = true;

            if (BreakEffect != null)
            {
                var fx = Instantiate(BreakEffect, Bounds().center, Quaternion.identity);
                Destroy(fx, 3f);
            }

            SetVisible(false);
        }

        /// <summary>Kirilani geri getirir (round restart / harita basi).</summary>
        public void Restore()
        {
            Broken = false;
            _remaining = Health;
            SetVisible(true);
        }

        void SetVisible(bool on)
        {
            var renderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = on;

            var colliders = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                // Trigger'lar (varsa) kirilmadan etkilenmez.
                if (colliders[i].isTrigger) continue;
                colliders[i].enabled = on;
            }
        }

        Bounds Bounds()
        {
            var col = GetComponentInChildren<Collider>(true);
            if (col != null) return col.bounds;
            var ren = GetComponentInChildren<Renderer>(true);
            if (ren != null) return ren.bounds;
            return new Bounds(transform.position, Vector3.one);
        }
    }
}
