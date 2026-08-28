using System.Text;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using BhopGame.Maps;
using BhopGame.Movement;
using BhopGame.Player;
using CS16Importer;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// Her haritanin spawn noktasini ACIP OLCER: oyuncu geometriye gomulu mu,
    /// zemine oturuyor mu, dunyadan dusuyor mu. Yesil log degil, sayi uretir.
    ///
    /// Sahne acip ayni cagride fizik sorgusu yapmak guvenilmez oldugu icin
    /// harita basina bir cagri yapilir (bkz. CLAUDE.md ortam tuzaklari).
    /// </summary>
    public static class MapSpawnValidator
    {
        const string RotationPath = "Assets/BhopGame/Settings/Maps/MapRotation.asset";

        [MenuItem("Tools/Bhop/Validate Map Spawns", priority = 25)]
        public static void RunMenu()
        {
            var rotation = AssetDatabase.LoadAssetAtPath<MapRotation>(RotationPath);
            if (rotation == null) { Debug.LogError("MapRotation yok"); return; }
            var sb = new StringBuilder();
            for (int i = 0; i < rotation.Count; i++) sb.AppendLine(Validate(i));
            Debug.Log(sb.ToString());
        }

        /// <summary>Tek bir haritayi dogrular ve tek satirlik olcum raporu doner.</summary>
        public static string Validate(int index)
        {
            var rotation = AssetDatabase.LoadAssetAtPath<MapRotation>(RotationPath);
            if (rotation == null) return "HATA: MapRotation yok → " + RotationPath;

            var map = rotation.Get(index);
            if (map == null) return "HATA: harita yok, index " + index;
            string scenePath = map.ScenePath;

            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();

            // DIKKAT: OpenScene kullanilmayan asset'leri bosaltir; yukaridaki 'rotation' ve
            // 'map' referanslari sahte-null'a duser (map == null → true, ama alanlari hala
            // okunabildigi icin hata gorunmez). Sahne acildiktan SONRA yeniden yukle.
            rotation = AssetDatabase.LoadAssetAtPath<MapRotation>(RotationPath);
            map = rotation != null ? rotation.Get(index) : null;
            if (map == null) return "HATA: sahne acildiktan sonra harita tanimi yeniden yuklenemedi.";

            var sb = new StringBuilder();
            sb.AppendLine("### [" + index + "] " + map.Label + "  (" + map.SceneName + ")");

            var spawns = PlayerSpawnService.FindSpawns(scene);
            sb.AppendLine("   spawn noktasi sayisi : " + (spawns == null ? 0 : spawns.Length));

            Vector3 feet;
            float yaw;
            if (!PlayerSpawnService.Resolve(map, scene, out feet, out yaw))
                return sb + "   SPAWN COZULEMEDI !!";

            string cls = "?";
            if (spawns != null)
                foreach (var sp in spawns)
                    if ((sp.transform.position + Vector3.up * map.SpawnHeightOffset - feet).sqrMagnitude < 0.01f)
                    { cls = sp.SourceClassName + "/" + sp.Team; break; }

            sb.AppendLine("   secilen spawn        : pos=" + feet.ToString("F0") + " yaw=" + yaw.ToString("F0")
                          + " (" + cls + ", mod=" + map.SpawnMode + ")");

            // Gecici oyuncu: prefab gercekten instantiate oluyor mu, hull calisiyor mu?
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MovementTestSceneBuilder.PlayerPrefabPath);
            if (prefab == null) return sb + "   OYUNCU PREFABI YOK !!";

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            inst.transform.position = feet;
            var hull = inst.GetComponent<PlayerHull>();
            var cfg = map.MovementPreset;
            if (hull == null || cfg == null)
            {
                Object.DestroyImmediate(inst);
                return sb + "   HULL veya PRESET NULL !!";
            }

            Physics.SyncTransforms();
            Vector3 half = cfg.StandingHalfExtents;

            bool buried = hull.HullOverlaps(feet, half);
            RaycastHit hit;
            bool groundBelow = Physics.Raycast(feet + Vector3.up * 4f, Vector3.down, out hit, 4000f,
                                               hull.WorldMask, QueryTriggerInteraction.Ignore);
            sb.AppendLine("   spawn'da geometriye gomulu mu : " + (buried ? "EVET !!" : "hayir"));
            sb.AppendLine("   altindaki zemin              : " + (groundBelow
                          ? hit.distance.ToString("F1") + " unit (" + hit.collider.name + ")"
                          : "YOK — bosluga bakiyor !!"));

            // Zemine oturtma (MapFlowController spawn'da bunu yapar)
            Vector3 snapped = PlayerSpawnService.SnapToGround(hull, feet, half,
                                  map.SnapToGroundDistance, cfg.GroundNormalThreshold);
            sb.AppendLine("   zemine oturtma               : " + (feet - snapped).y.ToString("F1")
                          + " unit asagi → y=" + snapped.y.ToString("F1"));
            feet = snapped;

            // 3 saniye serbest simulasyon: oturuyor mu, dusuyor mu?
            float dt = cfg.TickInterval;
            MoveState s = MoveState.Spawn(feet);
            s.SurfaceFriction = 1f;
            int landedTick = -1;
            for (int i = 0; i < 384; i++)
            {
                MovementTick.Simulate(ref s, MoveInput.None, cfg, hull, dt);
                if (s.Grounded && landedTick < 0) landedTick = i;
                if (landedTick >= 0 && i > landedTick + 16) break;
            }

            float drop = feet.y - s.Position.y;
            bool ok = landedTick >= 0 && !buried && groundBelow;
            sb.AppendLine("   3 sn simulasyon              : "
                          + (landedTick >= 0 ? "zemine oturdu (" + (landedTick * dt).ToString("F2") + " sn)"
                                             : "OTURMADI — dusmeye devam ediyor !!")
                          + "  dusus=" + drop.ToString("F1") + " unit"
                          + "  son y=" + s.Position.y.ToString("F1")
                          + "  hiz=" + s.Velocity.magnitude.ToString("F1"));
            sb.Append("   SONUC: " + (ok ? "TAMAM" : "SORUNLU"));

            Object.DestroyImmediate(inst);
            return sb.ToString();
        }
    }
}
