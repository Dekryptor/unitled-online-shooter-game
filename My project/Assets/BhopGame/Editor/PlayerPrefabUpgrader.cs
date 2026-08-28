using System.Text;
using UnityEngine;
using UnityEditor;
using BhopGame.Movement;
using BhopGame.Player;
using BhopGame.UI;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// Oyuncu prefab'ini ve preset'leri guncel ozelliklere tasir:
    /// kinematik Rigidbody (trigger olaylari), checkpoint + respawn guard,
    /// HUD'a bildirim etiketi ve bhop preset'inin hizlanma ayari.
    /// Idempotent.
    /// </summary>
    public static class PlayerPrefabUpgrader
    {
        const string PlayerPath = "Assets/BhopGame/Prefabs/Player/Player.prefab";
        const string HudPath = "Assets/BhopGame/Prefabs/UI/Hud.prefab";
        const string BhopPreset = "Assets/BhopGame/Settings/Movement/bhop.asset";

        /// <summary>bhop preset'inin hizlanma tavani. Source varsayilani 30; olculerek secildi.</summary>
        public const float BhopAirMaxWishSpeed = 36f;

        [MenuItem("Tools/Bhop/Upgrade Player + HUD Prefabs", priority = 27)]
        public static void RunMenu()
        {
            Debug.Log(UpgradeAll());
        }

        public static string UpgradeAll()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== Prefab / preset guncellemesi ===");
            sb.AppendLine(UpgradePlayer());
            sb.AppendLine(UpgradeHud());
            sb.AppendLine(TunePresets());
            AssetDatabase.SaveAssets();
            return sb.ToString();
        }

        static string UpgradePlayer()
        {
            var root = PrefabUtility.LoadPrefabContents(PlayerPath);
            if (root == null) return "  oyuncu prefab: yuklenemedi";

            var sb = new StringBuilder();

            // Unity'de trigger olaylari icin taraflardan birinde Rigidbody sart.
            // Kinematik: fizik bizim hareketimize karismaz, sadece trigger'lari acar.
            var rb = root.GetComponent<Rigidbody>();
            bool addedRb = rb == null;
            if (addedRb) rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.None;
            rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
            rb.constraints = RigidbodyConstraints.FreezeRotation;
            sb.AppendLine("  Rigidbody (kinematik, trigger'lar icin): " + (addedRb ? "eklendi" : "guncellendi"));

            var movement = root.GetComponent<SourcePlayerMovement>();
            var reader = root.GetComponent<PlayerInputReader>();
            var controller = root.GetComponent<PlayerController>();

            var cps = root.GetComponent<PlayerCheckpoints>();
            bool addedCp = cps == null;
            if (addedCp) cps = root.AddComponent<PlayerCheckpoints>();
            cps.Movement = movement;
            cps.InputReader = reader;
            sb.AppendLine("  PlayerCheckpoints: " + (addedCp ? "eklendi" : "guncellendi")
                          + " (kaydet=" + cps.SaveKey + ", don=" + cps.LoadKey + ", sifirla=" + cps.ResetKey + ")");

            var guard = root.GetComponent<PlayerRespawnGuard>();
            bool addedGuard = guard == null;
            if (addedGuard) guard = root.AddComponent<PlayerRespawnGuard>();
            guard.Movement = movement;
            guard.Checkpoints = cps;
            guard.Controller = controller;
            sb.AppendLine("  PlayerRespawnGuard: " + (addedGuard ? "eklendi" : "guncellendi")
                          + " (dusme derinligi=" + guard.FallDepth + ", sikisma=" + guard.StuckSeconds + " sn)");

            PrefabUtility.SaveAsPrefabAsset(root, PlayerPath);
            PrefabUtility.UnloadPrefabContents(root);
            return sb.ToString().TrimEnd();
        }

        static string UpgradeHud()
        {
            var root = PrefabUtility.LoadPrefabContents(HudPath);
            if (root == null) return "  HUD prefab: yuklenemedi";

            var hud = root.GetComponent<HudUI>();
            if (hud == null)
            {
                PrefabUtility.UnloadPrefabContents(root);
                return "  HUD prefab: HudUI yok";
            }

            string result;
            if (hud.MessageLabel != null)
            {
                result = "  HUD: bildirim etiketi zaten var";
            }
            else
            {
                var go = new GameObject("MessageLabel", typeof(RectTransform));
                go.transform.SetParent(root.transform, false);

                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0f);
                rt.anchorMax = new Vector2(0.5f, 0f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.anchoredPosition = new Vector2(0f, 250f);
                rt.sizeDelta = new Vector2(900f, 40f);

                var text = go.AddComponent<TMPro.TextMeshProUGUI>();
                text.fontSize = 30f;
                text.color = new Color(1f, 0.85f, 0.4f);
                text.alignment = TMPro.TextAlignmentOptions.Center;
                text.raycastTarget = false;
                text.text = "";

                hud.MessageLabel = text;
                result = "  HUD: bildirim etiketi eklendi";
            }

            PrefabUtility.SaveAsPrefabAsset(root, HudPath);
            PrefabUtility.UnloadPrefabContents(root);
            return result;
        }

        static string TunePresets()
        {
            var bhop = AssetDatabase.LoadAssetAtPath<SourceMovementConfig>(BhopPreset);
            if (bhop == null) return "  bhop preset: bulunamadi";

            float before = bhop.AirMaxWishSpeed;
            bhop.AirMaxWishSpeed = BhopAirMaxWishSpeed;
            EditorUtility.SetDirty(bhop);

            return string.Format("  bhop preset: air_max_wishspeed {0} → {1} (hizlanma ~%{2:F0} artis; "
                               + "surf ve csgo_vanilla Source-dogru 30'da kaldi)",
                                 before, bhop.AirMaxWishSpeed,
                                 (bhop.AirMaxWishSpeed / 30f - 1f) * 100f);
        }
    }
}
