using System.Text;
using UnityEditor;
using UnityEngine;
using BhopGame.Maps;
using BhopGame.UI;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// F1 harita secim panelini (<see cref="MapSelectUI"/>) HUD prefab'ina takar.
    ///
    /// Neden HUD prefab'i, <see cref="MapFlowController"/> yani degil: MapFlow
    /// calisma aninda <c>new GameObject</c> ile kuruluyor, yani Inspector'dan
    /// ayarlanabilecek bir yeri yok. HUD prefab'i ise diskte duruyor ve zaten
    /// ayni "sahneler arasi yasayan" nesne (MapFlow onu DontDestroyOnLoad ediyor),
    /// ustelik ESC menusu de orada — panelin catismamasi gereken sey tam olarak o.
    ///
    /// **Mevcut degerleri EZMEZ.** Bilesen zaten varsa hicbir alanina dokunulmaz;
    /// varsayilanlar yalnizca YENI eklenen bilesene yazilir.
    ///
    /// Menu: Tools → Bhop → Harita Secim Panelini Kur (F1)
    /// </summary>
    public static class MapSelectSetup
    {
        const string HudPrefab = "Assets/BhopGame/Prefabs/UI/Hud.prefab";

        [MenuItem("Tools/Bhop/Harita Secim Panelini Kur (F1)", priority = 48)]
        public static void RunMenu()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== Harita secim paneli (F1) ===");

            var root = PrefabUtility.LoadPrefabContents(HudPrefab);
            if (root == null)
            {
                Debug.LogError("[MapSelect] HUD prefab'i bulunamadi: " + HudPrefab);
                return;
            }

            bool created = false;
            var panel = root.GetComponent<MapSelectUI>();
            if (panel == null)
            {
                panel = root.AddComponent<MapSelectUI>();
                created = true;

                // Varsayilanlar SADECE burada yazilir — mevcut bir bilesenin
                // Inspector'da ayarlanmis degerleri korunur (Faz 11 altin kurali).
                panel.ToggleKey = UnityEngine.InputSystem.Key.F1;
                panel.AllowHotkey = true;
                panel.Width = 560f;
                panel.RowHeight = 46f;
                panel.MaxListHeight = 460f;
            }

            sb.AppendLine("MapSelectUI: " + (created ? "EKLENDI" : "zaten vardi (dokunulmadi)"));
            sb.AppendLine("  tus            = " + panel.ToggleKey);
            sb.AppendLine("  genislik       = " + panel.Width.ToString("F0"));
            sb.AppendLine("  satir yuksek.  = " + panel.RowHeight.ToString("F0"));
            sb.AppendLine("  liste tavani   = " + panel.MaxListHeight.ToString("F0"));

            // Panel ESC menusunu OnDisable/Update'te ariyor; ayni nesnede olmasi sart degil
            // ama olmazsa iki menu ust uste acilir — sayiyla dokelim.
            sb.AppendLine("ayni nesnedeki PauseMenuUI: " +
                          (root.GetComponent<PauseMenuUI>() != null ? "VAR" : "YOK (ESC catismasi olabilir)"));

            PrefabUtility.SaveAsPrefabAsset(root, HudPrefab);
            PrefabUtility.UnloadPrefabContents(root);

            ReportRotation(sb);

            AssetDatabase.SaveAssets();
            Debug.Log(sb.ToString());
        }

        /// <summary>
        /// Panelin calisma aninda ne listeleyecegini onceden gosterir. Liste kodda
        /// SABIT DEGIL — rotasyon asset'i neyse o cizilir, yeni harita import edilince
        /// kendiliginden gorunur.
        /// </summary>
        static void ReportRotation(StringBuilder sb)
        {
            var config = BhopBootstrapConfig.Load();
            var rotation = config != null ? config.Rotation : null;
            if (rotation == null)
            {
                sb.AppendLine("UYARI: BhopBootstrapConfig.Rotation atanmamis — panel bos gorunur.");
                return;
            }

            int parkour = 0, deathmatch = 0, broken = 0;
            sb.AppendLine("rotasyon (" + rotation.Count + " harita):");
            for (int i = 0; i < rotation.Count; i++)
            {
                var map = rotation.Get(i);
                if (map == null || string.IsNullOrEmpty(map.SceneName)) { broken++; continue; }
                if (map.IsDeathmatch) deathmatch++; else parkour++;
                sb.AppendLine(string.Format("  {0,2}. {1,-28} {2}",
                                            i + 1, map.Label,
                                            map.IsDeathmatch ? "DEATHMATCH" : "PARKUR"));
            }
            sb.AppendLine(string.Format("toplam={0} parkur={1} deathmatch={2} bozuk={3}",
                                        rotation.Count, parkour, deathmatch, broken));
        }
    }
}
