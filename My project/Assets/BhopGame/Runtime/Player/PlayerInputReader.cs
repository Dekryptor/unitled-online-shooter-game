using UnityEngine;
using UnityEngine.InputSystem;
using BhopGame.Movement;

namespace BhopGame.Player
{
    /// <summary>
    /// Klavye/fareyi okuyup <see cref="MoveInput"/> uretir.
    /// Fare hassasiyeti CS:GO ile birebir: derece = pixelDelta * sensitivity * 0.022.
    /// Kendi Update'i yok — <see cref="PlayerController"/> sirayi garantilemek icin Poll() cagirir.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerInputReader : MonoBehaviour
    {
        [Header("Fare")]
        [Tooltip("CS:GO'daki sensitivity degeri ile ayni anlamda.")]
        public float Sensitivity = 2.0f;

        [Tooltip("CS:GO m_yaw / m_pitch. Degistirme.")]
        public float DegreesPerCount = 0.022f;

        public bool InvertY = false;

        [Tooltip("Pitch clamp'i (derece).")]
        public float PitchLimit = 89f;

        [Header("Imlec")]
        public bool LockCursorOnStart = true;

        float _yaw;
        float _pitch;

        public float Yaw { get { return _yaw; } }
        public float Pitch { get { return _pitch; } }

        /// <summary>Bu karede uretilen girdi.</summary>
        public MoveInput Current { get; private set; }

        /// <summary>Spawn/teleport sonrasi bakis yonunu ayarlamak icin.</summary>
        public void SetLook(float yaw, float pitch)
        {
            _yaw = yaw;
            _pitch = Mathf.Clamp(pitch, -PitchLimit, PitchLimit);
        }

        void Start()
        {
            if (LockCursorOnStart) SetCursorLocked(true);
        }

        public static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        /// <summary>Cihazlari okur, bakis acisini gunceller ve girdiyi doner.</summary>
        public MoveInput Poll()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            if (mouse != null && Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 delta = mouse.delta.ReadValue();
                float scale = Sensitivity * DegreesPerCount;
                _yaw += delta.x * scale;
                _pitch += (InvertY ? delta.y : -delta.y) * scale;
                _pitch = Mathf.Clamp(_pitch, -PitchLimit, PitchLimit);
                if (_yaw > 360f) _yaw -= 360f;
                else if (_yaw < -360f) _yaw += 360f;
            }

            var input = new MoveInput
            {
                Yaw = _yaw,
                Pitch = _pitch,
            };

            if (kb != null)
            {
                if (kb.wKey.isPressed) input.Forward += 1f;
                if (kb.sKey.isPressed) input.Forward -= 1f;
                if (kb.dKey.isPressed) input.Side += 1f;
                if (kb.aKey.isPressed) input.Side -= 1f;
                input.JumpHeld = kb.spaceKey.isPressed;
                input.DuckHeld = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed;
            }

            Current = input;
            PollActions(kb, mouse);
            return input;
        }

        // ------------------------------------------------------------------ eylemler

        /// <summary>Sol tik — SOL eldeki revolver.</summary>
        public bool FireLeftPressed { get; private set; }

        /// <summary>Sag tik — SAG eldeki revolver. Ikisine ayni anda basilabilir.</summary>
        public bool FireRightPressed { get; private set; }

        /// <summary>R — sarjor doldur.</summary>
        public bool ReloadPressed { get; private set; }

        /// <summary>E — kapi/dugme kullan.</summary>
        public bool UsePressed { get; private set; }

        /// <summary>TAB basili — skor tablosu.</summary>
        public bool ScoreboardHeld { get; private set; }

        void PollActions(Keyboard kb, Mouse mouse)
        {
            bool locked = Cursor.lockState == CursorLockMode.Locked;

            FireLeftPressed  = locked && mouse != null && mouse.leftButton.wasPressedThisFrame;
            FireRightPressed = locked && mouse != null && mouse.rightButton.wasPressedThisFrame;

            ReloadPressed    = kb != null && kb.rKey.wasPressedThisFrame;
            UsePressed       = kb != null && kb.eKey.wasPressedThisFrame;
            ScoreboardHeld   = kb != null && kb.tabKey.isPressed;
        }
    }
}
