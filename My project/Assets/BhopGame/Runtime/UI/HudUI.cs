using UnityEngine;
using TMPro;
using BhopGame.Movement;

namespace BhopGame.UI
{
    /// <summary>
    /// Oyun ici HUD. Faz 2 kapsami: yatay hiz (bhop'ta en kritik gosterge),
    /// yerde/havada durumu ve aktif preset. Timer / split / siralama alanlari
    /// Faz 6'da bu bilesene eklenecek.
    /// </summary>
    [DisallowMultipleComponent]
    public class HudUI : MonoBehaviour
    {
        [Header("Etiketler")]
        [Tooltip("Yatay hiz — buyuk, ortada-altta.")]
        public TMP_Text SpeedLabel;

        [Tooltip("Yerde / havada gostergesi (debug modda).")]
        public TMP_Text StateLabel;

        [Tooltip("Aktif movement preset'inin adi.")]
        public TMP_Text PresetLabel;

        [Tooltip("Gecici bildirim (checkpoint alindi, otomatik respawn, ...).")]
        public TMP_Text MessageLabel;

        [Header("Hedef")]
        [Tooltip("Bos ise sahnedeki ilk SourcePlayerMovement'a baglanir (tek oyunculu test).")]
        public SourcePlayerMovement Target;

        public bool AutoFindTarget = true;

        [Header("Gorunum")]
        [Tooltip("Yerde/havada satirini goster.")]
        public bool ShowDebugState = true;

        [Tooltip("Hiz bu degerin altindayken kullanilacak renk.")]
        public Color SlowColor = Color.white;

        [Tooltip("Hiz HotSpeed'e ulastiginda kullanilacak renk.")]
        public Color FastColor = new Color(1f, 0.62f, 0.15f);

        [Tooltip("Rengin tam doygunluga ulastigi hiz (u/s).")]
        public float HotSpeed = 1000f;

        [Tooltip("Bildirimin ekranda kalma suresi (sn).")]
        public float MessageDuration = 2f;

        MovementPresetSwitcher _switcher;
        Player.PlayerCheckpoints _checkpoints;
        Player.PlayerRespawnGuard _guard;
        float _messageTimer;

        void Start()
        {
            Rebind(Target);
        }

        void OnDestroy()
        {
            Unsubscribe();
        }

        void Unsubscribe()
        {
            if (_switcher != null) _switcher.PresetChanged -= OnPresetChanged;
            if (_checkpoints != null) _checkpoints.Notified -= ShowMessage;
            if (_guard != null) _guard.Respawned -= ShowMessage;
            _switcher = null;
            _checkpoints = null;
            _guard = null;
        }

        /// <summary>Ekranda gecici bir bildirim gosterir.</summary>
        public void ShowMessage(string message)
        {
            if (MessageLabel == null) return;
            MessageLabel.text = message;
            _messageTimer = MessageDuration;
        }

        /// <summary>
        /// HUD'u bir oyuncuya baglar. Faz 3'te yerel (sahip olunan) oyuncu spawn olunca cagrilacak.
        /// </summary>
        public void Rebind(SourcePlayerMovement target)
        {
            Unsubscribe();

            Target = target;
            if (Target == null && AutoFindTarget)
            {
                // Ag acikken sahnede birden fazla oyuncu var — HUD SADECE bizimkini
                // gostermeli, yoksa ekrandaki hiz baskasinin hizi olur.
                var local = Net.NetworkPlayer.Local;
                Target = local != null
                    ? local.GetComponent<SourcePlayerMovement>()
                    : Object.FindAnyObjectByType<SourcePlayerMovement>();
            }

            if (Target != null)
            {
                _switcher = Target.GetComponent<MovementPresetSwitcher>();
                if (_switcher != null) _switcher.PresetChanged += OnPresetChanged;

                _checkpoints = Target.GetComponent<Player.PlayerCheckpoints>();
                if (_checkpoints != null) _checkpoints.Notified += ShowMessage;

                _guard = Target.GetComponent<Player.PlayerRespawnGuard>();
                if (_guard != null) _guard.Respawned += ShowMessage;
            }

            OnPresetChanged(Target != null ? Target.Config : null);
        }

        void OnPresetChanged(SourceMovementConfig preset)
        {
            if (PresetLabel == null) return;
            PresetLabel.text = preset == null ? "" : "preset: " + preset.DisplayName;
        }

        void LateUpdate()
        {
            if (MessageLabel != null)
            {
                if (_messageTimer > 0f)
                {
                    _messageTimer -= Time.deltaTime;
                    if (_messageTimer <= 0f) MessageLabel.text = "";
                }
            }

            if (Target == null)
            {
                if (AutoFindTarget) Rebind(null);
                return;
            }

            float speed = Target.HorizontalSpeed;

            if (SpeedLabel != null)
            {
                SpeedLabel.text = Mathf.RoundToInt(speed).ToString();
                float t = HotSpeed > 1f ? Mathf.Clamp01(speed / HotSpeed) : 0f;
                SpeedLabel.color = Color.Lerp(SlowColor, FastColor, t);
            }

            if (StateLabel != null)
            {
                StateLabel.enabled = ShowDebugState;
                if (ShowDebugState)
                    StateLabel.text = Target.State.OnLadder ? "MERDIVEN"
                                    : Target.Grounded ? "YERDE" : "HAVADA";
            }

            // Preset kod uzerinden degistirilmis olabilir (harita gecisi) — senkron tut.
            if (PresetLabel != null && Target.Config != null
                && !PresetLabel.text.EndsWith(Target.Config.DisplayName))
                OnPresetChanged(Target.Config);
        }
    }
}
