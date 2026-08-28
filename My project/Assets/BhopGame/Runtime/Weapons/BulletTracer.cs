using UnityEngine;

namespace BhopGame.Weapons
{
    /// <summary>
    /// Mermi izi: namludan carpma noktasina uzanan ince sari isin.
    /// Kisa omurlu — kendi kendini yok eder. "Dev gibi degil, guzel dursun":
    /// genislik ve omur <see cref="WeaponConfig"/>'ten geliyor, Inspector'dan ayarlanir.
    /// </summary>
    [RequireComponent(typeof(LineRenderer))]
    public class BulletTracer : MonoBehaviour
    {
        LineRenderer _line;
        float _life;
        float _age;
        Color _color;

        /// <summary>Yeni bir iz olusturur ve gosterir.</summary>
        public static void Spawn(Vector3 from, Vector3 to, WeaponConfig cfg, Material material)
        {
            if (cfg == null) return;

            var go = new GameObject("BulletTracer");
            var line = go.AddComponent<LineRenderer>();

            line.useWorldSpace = true;
            line.positionCount = 2;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            line.startWidth = cfg.TracerWidth;
            line.endWidth = cfg.TracerWidth * 0.35f;   // uca dogru incelir, daha hizli gorunur
            line.numCapVertices = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;

            if (material != null) line.material = material;
            line.startColor = cfg.TracerColor;
            line.endColor = cfg.TracerColor;

            var tracer = go.AddComponent<BulletTracer>();
            tracer._line = line;
            tracer._life = Mathf.Max(0.01f, cfg.TracerLifetime);
            tracer._color = cfg.TracerColor;
        }

        void Update()
        {
            _age += Time.deltaTime;
            float t = _age / _life;

            if (t >= 1f) { Destroy(gameObject); return; }

            // Sonerken hem saydamlasir hem incelir — goz icin daha temiz.
            var c = _color;
            c.a = 1f - t;
            _line.startColor = c;
            _line.endColor = c;

            _line.widthMultiplier = 1f - t;
        }
    }
}
