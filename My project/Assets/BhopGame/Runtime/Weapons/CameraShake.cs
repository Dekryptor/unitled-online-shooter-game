using UnityEngine;

namespace BhopGame.Weapons
{
    /// <summary>
    /// Ates edince ekranin sarsilmasi ve nisangahin yukari kalkmasi (recoil).
    ///
    /// Iki ayri sey var, karistirmamak lazim:
    /// - **Sarsinti**: sadece gorseldir, nisan aldigin yeri degistirmez, hizla soner.
    /// - **Recoil**: nisani gercekten yukari iter ve yavasca geri oturur (CS'teki gibi).
    ///
    /// <see cref="BhopGame.Player.PlayerCamera"/> bu degerleri okuyup bakis acisina ekler.
    /// </summary>
    [DisallowMultipleComponent]
    public class CameraShake : MonoBehaviour
    {
        [Tooltip("Sarsintinin titresim hizi.")]
        public float ShakeFrequency = 34f;

        [Tooltip("Recoil'in geri oturma hizi (derece/sn).")]
        public float RecoilRecovery = 14f;

        float _shakeAmplitude;
        float _shakeTimeLeft;
        float _shakeDuration;

        float _recoilPitch;
        float _recoilYaw;

        /// <summary>Bakis acisina eklenecek dikey sapma (derece, negatif = yukari).</summary>
        public float PitchOffset { get; private set; }

        /// <summary>Bakis acisina eklenecek yatay sapma (derece).</summary>
        public float YawOffset { get; private set; }

        /// <summary>Ates edildi: sars ve nisani ittir.</summary>
        public void Kick(float amplitude, float duration, float recoilPitch, float recoilYaw)
        {
            _shakeAmplitude = amplitude;
            _shakeDuration = Mathf.Max(0.01f, duration);
            _shakeTimeLeft = _shakeDuration;

            _recoilPitch += recoilPitch;
            _recoilYaw += Random.Range(-recoilYaw, recoilYaw);
        }

        void LateUpdate()
        {
            // Recoil yavasca sifira doner.
            _recoilPitch = Mathf.MoveTowards(_recoilPitch, 0f, RecoilRecovery * Time.deltaTime);
            _recoilYaw = Mathf.MoveTowards(_recoilYaw, 0f, RecoilRecovery * Time.deltaTime);

            float shake = 0f;
            if (_shakeTimeLeft > 0f)
            {
                _shakeTimeLeft -= Time.deltaTime;
                float fade = Mathf.Clamp01(_shakeTimeLeft / _shakeDuration);
                shake = Mathf.Sin(Time.time * ShakeFrequency) * _shakeAmplitude * fade;
            }

            // Recoil yukari iter (pitch negatif = yukari bakis).
            PitchOffset = -_recoilPitch + shake;
            YawOffset = _recoilYaw + shake * 0.4f;
        }
    }
}
