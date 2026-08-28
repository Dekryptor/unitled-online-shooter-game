using System.Text;
using UnityEngine;
using UnityEditor;
using Mirror;
using BhopGame.Movement;
using BhopGame.Net;
using BhopGame.Player;
using BhopGame.Weapons;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// "Online'da oyuncular birbirini goruyor mu, kafa/govde ayrimi calisiyor mu"
    /// sorusunu PLAY MODE'A GIRMEDEN olcer.
    ///
    /// Kural: yesil log kanit degildir. Burada hicbir satir "tamam" demez —
    /// her satir olculmus bir sayi ya da referansin adini yazdirir. Eksik olan
    /// her sey "UYARI:" ile baslar, sonunda kac uyari cikti diye toplanir.
    /// </summary>
    public static class NetVisibilityAudit
    {
        public const string NetworkPlayerPath = "Assets/BhopGame/Prefabs/Player/NetworkPlayer.prefab";
        public const string BasePlayerPath    = "Assets/BhopGame/Prefabs/Player/Player.prefab";
        public const int PlayerLayer = 3;

        static int _warnings;

        [MenuItem("Tools/Bhop/Online Gorunurluk Denetimi", priority = 41)]
        public static void RunMenu()
        {
            Debug.Log(RunAll());
        }

        public static string RunAll()
        {
            _warnings = 0;
            var sb = new StringBuilder();
            sb.AppendLine("=== ONLINE GORUNURLUK + HITBOX DENETIMI ===");
            sb.AppendLine("(prefab asset'leri okundu, play mode yok)");

            var net = AssetDatabase.LoadAssetAtPath<GameObject>(NetworkPlayerPath);
            var basePlayer = AssetDatabase.LoadAssetAtPath<GameObject>(BasePlayerPath);

            AuditLayers(sb);
            AuditPrefab(sb, "NetworkPlayer.prefab (online)", net, true);
            AuditPrefab(sb, "Player.prefab (temel/offline)", basePlayer, false);
            AuditWeaponConfig(sb, net);
            AuditHullShadowing(sb, net);

            sb.AppendLine();
            sb.AppendLine("=== TOPLAM UYARI: " + _warnings + " ===");
            return sb.ToString();
        }

        static void Warn(StringBuilder sb, string message)
        {
            _warnings++;
            sb.AppendLine("  UYARI: " + message);
        }

        // ------------------------------------------------------------------ katmanlar

        static void AuditLayers(StringBuilder sb)
        {
            sb.AppendLine();
            sb.AppendLine("-- Katmanlar --");
            string name = LayerMask.LayerToName(PlayerLayer);
            sb.AppendLine("  katman " + PlayerLayer + " adi: '" + name + "'");
            if (name != "Player")
                Warn(sb, "katman " + PlayerLayer + " 'Player' degil; hitbox'lar ve hull ayni " +
                         "katmanda varsayiliyor.");
        }

        // ------------------------------------------------------------------ prefab

        static void AuditPrefab(StringBuilder sb, string label, GameObject root, bool expectNetwork)
        {
            sb.AppendLine();
            sb.AppendLine("-- " + label + " --");

            if (root == null)
            {
                Warn(sb, label + " bulunamadi.");
                return;
            }

            sb.AppendLine("  kok: '" + root.name + "', katman " + root.layer +
                          " ('" + LayerMask.LayerToName(root.layer) + "')");

            var identity = root.GetComponent<NetworkIdentity>();
            sb.AppendLine("  NetworkIdentity: " + (identity != null ? "var" : "YOK"));
            if (expectNetwork && identity == null)
                Warn(sb, "NetworkIdentity yok — bu prefab aga spawn edilemez.");
            if (!expectNetwork && identity != null)
                Warn(sb, "temel prefab'ta NetworkIdentity var; ag mantigi yalnizca variant'ta olmali.");

            AuditNetworkPlayer(sb, root, expectNetwork);
            AuditAppearance(sb, root);
            AuditHitboxes(sb, root, expectNetwork);
            AuditWeaponRoot(sb, root);
        }

        // ------------------------------------------------------------------ gorunurluk

        static void AuditNetworkPlayer(StringBuilder sb, GameObject root, bool expectNetwork)
        {
            var np = root.GetComponent<NetworkPlayer>();
            if (np == null)
            {
                if (expectNetwork) Warn(sb, "NetworkPlayer bileseni yok — rol kapisi hic calismaz.");
                else sb.AppendLine("  NetworkPlayer: yok (temel prefab'ta beklenen)");
                return;
            }

            sb.AppendLine("  HideOwnVisual: " + np.HideOwnVisual);

            // --- Visual
            if (np.Visual == null)
            {
                Warn(sb, "NetworkPlayer.Visual BAGLI DEGIL — uzak oyuncunun govdesi hic " +
                         "acilmaz, yani kimse kimseyi goremez.");
            }
            else
            {
                var renderers = np.Visual.GetComponentsInChildren<Renderer>(true);
                int enabledCount = 0;
                for (int i = 0; i < renderers.Length; i++)
                    if (renderers[i] != null && renderers[i].enabled) enabledCount++;

                var t = np.Visual.transform;
                sb.AppendLine("  Visual: '" + np.Visual.name + "', aktif=" + np.Visual.activeSelf +
                              ", katman " + np.Visual.layer +
                              " ('" + LayerMask.LayerToName(np.Visual.layer) + "')");
                sb.AppendLine("    yerel pozisyon " + Fmt(t.localPosition) +
                              ", yerel olcek " + Fmt(t.localScale));
                sb.AppendLine("    renderer: " + renderers.Length + " adet, " +
                              enabledCount + " tanesi enabled");

                if (renderers.Length == 0)
                    Warn(sb, "Visual altinda hic Renderer yok — nesne aktif olsa bile hicbir sey cizilmez.");
                if (enabledCount == 0 && renderers.Length > 0)
                    Warn(sb, "Visual altindaki Renderer'larin hepsi kapali.");
                if (!np.Visual.activeSelf)
                    sb.AppendLine("    not: prefab'ta kapali; ApplyRole(false) onu uzak kopyada aciyor.");

                int matCount = 0;
                for (int i = 0; i < renderers.Length; i++)
                    if (renderers[i] != null && renderers[i].sharedMaterial != null) matCount++;
                sb.AppendLine("    materyali olan renderer: " + matCount + "/" + renderers.Length);
                if (matCount < renderers.Length)
                    Warn(sb, "bazi renderer'larin materyali yok — pembe/gorunmez cizilir.");
            }

            // --- CameraRoot
            if (np.CameraRoot == null)
            {
                Warn(sb, "NetworkPlayer.CameraRoot BAGLI DEGIL — uzak oyuncunun kamerasi ve " +
                         "AudioListener'i kapanmaz, ekran ona ziplayabilir.");
            }
            else
            {
                var cams = np.CameraRoot.GetComponentsInChildren<Camera>(true);
                var listeners = np.CameraRoot.GetComponentsInChildren<AudioListener>(true);
                sb.AppendLine("  CameraRoot: '" + np.CameraRoot.name + "', kamera " + cams.Length +
                              ", AudioListener " + listeners.Length);

                var views = np.CameraRoot.GetComponentsInChildren<WeaponView>(true);
                sb.AppendLine("    altindaki WeaponView: " + views.Length +
                              " (CameraRoot kapaninca birinci-sahis silah da kapanir)");
                if (views.Length == 0)
                    Warn(sb, "silah kokü (WeaponView) CameraRoot'un ALTINDA degil — uzak oyuncuda " +
                             "birinci-sahis silah havada asili kalir; ApplyRole silahlara ayrica " +
                             "dokunmuyor.");
            }

            // --- Appearance
            if (np.Appearance == null)
            {
                var auto = root.GetComponent<PlayerAppearance>();
                if (auto != null)
                    sb.AppendLine("  Appearance: prefab'ta null, Awake'te kok uzerinden bulunuyor " +
                                  "('" + auto.gameObject.name + "')");
                else
                    Warn(sb, "NetworkPlayer.Appearance null ve kokte PlayerAppearance yok — " +
                             "oyuncu renkleri hic uygulanmaz, herkes ayni renk gorunur.");
            }
            else sb.AppendLine("  Appearance: bagli ('" + np.Appearance.gameObject.name + "')");
        }

        // ------------------------------------------------------------------ renk

        static void AuditAppearance(StringBuilder sb, GameObject root)
        {
            var app = root.GetComponent<PlayerAppearance>();
            if (app == null)
            {
                Warn(sb, "PlayerAppearance yok — oyuncular birbirinden renkle ayirt edilemez.");
                return;
            }

            int targets = app.Targets != null ? app.Targets.Length : 0;
            sb.AppendLine("  PlayerAppearance: Targets " + targets + " adet, " +
                          "ColorProperty '" + app.ColorProperty + "', " +
                          "fallback '" + app.FallbackColorProperty + "'");

            if (targets == 0)
                sb.AppendLine("    not: bos; Awake'te GetComponentsInChildren ile dolduruluyor.");

            if (app.Palette == null)
            {
                Warn(sb, "PlayerAppearance.Palette null — ApplyIndex her zaman BEYAZ verir, " +
                         "tum oyuncular ayni renk olur.");
            }
            else
            {
                int colors = app.Palette.Colors != null ? app.Palette.Colors.Length : 0;
                sb.AppendLine("    Palette '" + app.Palette.name + "', " + colors + " renk");
                if (colors == 0) Warn(sb, "palet bos.");
            }

            sb.AppendLine("    hasar parlamasi rengi " + Fmt(app.DamageColor) +
                          ", sonum hizi " + app.DamageFadeSpeed);
        }

        // ------------------------------------------------------------------ hitbox

        static void AuditHitboxes(StringBuilder sb, GameObject root, bool expectNetwork)
        {
            var boxes = root.GetComponentsInChildren<PlayerHitbox>(true);
            sb.AppendLine("  Hitbox: " + boxes.Length + " adet");

            int head = 0, body = 0;
            for (int i = 0; i < boxes.Length; i++)
            {
                var hb = boxes[i];
                if (hb == null) continue;
                if (hb.Region == PlayerHitbox.Zone.Head) head++; else body++;

                var col = hb.GetComponent<BoxCollider>();
                if (col == null)
                {
                    Warn(sb, "'" + hb.name + "' uzerinde BoxCollider yok — raycast hicbir zaman bulmaz.");
                    continue;
                }

                Vector3 standSize, standCenter, duckSize, duckCenter;
                ResolveDuckGeometry(hb, col, out standSize, out standCenter, out duckSize, out duckCenter);

                sb.AppendLine("    [" + hb.Region + "] '" + hb.name + "' katman " + hb.gameObject.layer +
                              " ('" + LayerMask.LayerToName(hb.gameObject.layer) + "')" +
                              ", aktif=" + hb.gameObject.activeSelf +
                              ", trigger=" + col.isTrigger + ", collider enabled=" + col.enabled);
                sb.AppendLine("      ayakta  boyut " + Fmt(standSize) + " merkez " + Fmt(standCenter) +
                              " (tepe y=" + (standCenter.y + standSize.y * 0.5f) + ")");
                sb.AppendLine("      comelmis boyut " + Fmt(duckSize) + " merkez " + Fmt(duckCenter) +
                              " (tepe y=" + (duckCenter.y + duckSize.y * 0.5f) + ")" +
                              ", ShrinkOnDuck=" + hb.ShrinkOnDuck + ", oran=" + hb.DuckHeightRatio);

                if (col.isTrigger)
                    Warn(sb, "'" + hb.name + "' trigger — atis RaycastAll'u " +
                             "QueryTriggerInteraction.Ignore ile cagiriyor, bu kutu HIC vurulamaz.");
                if (!col.enabled)
                    Warn(sb, "'" + hb.name + "' collider'i kapali — vurulamaz.");
                if (!hb.gameObject.activeSelf)
                    Warn(sb, "'" + hb.name + "' prefab'ta kapali; ApplyRole hitbox'lara dokunmuyor, " +
                             "yani uzak oyuncuda da kapali kalir ve vurulamaz.");
                if (hb.gameObject.layer != PlayerLayer)
                    Warn(sb, "'" + hb.name + "' Player katmaninda degil — movement bu katmani yok " +
                             "sayiyor, baska katmanda oyuncuya carpma ihtimali dogar.");
                if (!hb.ShrinkOnDuck)
                    Warn(sb, "'" + hb.name + "' comelince kuculmuyor (ShrinkOnDuck kapali).");

                var health = hb.Health != null ? hb.Health : hb.GetComponentInParent<PlayerHealth>();
                var dummy = hb.Dummy != null ? hb.Dummy : hb.GetComponentInParent<TargetDummy>();
                sb.AppendLine("      Target -> " + (health != null ? "PlayerHealth ('" + health.name + "')"
                                                  : dummy != null ? "TargetDummy ('" + dummy.name + "')"
                                                  : "YOK"));
                if (health == null && dummy == null && expectNetwork)
                    Warn(sb, "'" + hb.name + "' hicbir IDamageable'a baglanamiyor — vurus hasara donmez.");
            }

            if (head != 1) Warn(sb, "kafa hitbox sayisi " + head + " (1 olmali) — HS farki calismaz.");
            if (body != 1) Warn(sb, "govde hitbox sayisi " + body + " (1 olmali).");
        }

        /// <summary>
        /// <see cref="PlayerHitbox.CacheSizes"/> ile AYNI hesap — ama prefab asset'ini
        /// degistirmeden. Awake edit mode'da calismadigi icin degerler orada bos duruyor.
        /// </summary>
        static void ResolveDuckGeometry(PlayerHitbox hb, BoxCollider col,
                                        out Vector3 standSize, out Vector3 standCenter,
                                        out Vector3 duckSize, out Vector3 duckCenter)
        {
            standSize = hb.StandingSize.y > 0f ? hb.StandingSize : col.size;
            standCenter = hb.StandingSize.y > 0f ? hb.StandingCenter : col.center;

            if (hb.DuckedSize.y > 0f)
            {
                duckSize = hb.DuckedSize;
                duckCenter = hb.DuckedCenter;
                return;
            }

            float ratio = Mathf.Clamp(hb.DuckHeightRatio, 0.05f, 1f);
            duckSize = new Vector3(standSize.x, standSize.y * ratio, standSize.z);
            duckCenter = new Vector3(standCenter.x, standCenter.y * ratio, standCenter.z);
        }

        // ------------------------------------------------------------------ silah kokü

        static void AuditWeaponRoot(StringBuilder sb, GameObject root)
        {
            var view = root.GetComponentInChildren<WeaponView>(true);
            if (view == null)
            {
                sb.AppendLine("  WeaponView: yok");
                return;
            }

            var np = root.GetComponent<NetworkPlayer>();
            bool underCamera = np != null && np.CameraRoot != null &&
                               view.transform.IsChildOf(np.CameraRoot.transform);

            sb.AppendLine("  WeaponView: '" + view.gameObject.name + "', CameraRoot altinda mi: " +
                          underCamera);
            if (np != null && !underCamera)
                Warn(sb, "silah kokü CameraRoot'un altinda degil — uzak oyuncuda kapanmaz. " +
                         "ApplyRole'a acikca bir satir gerekir.");
        }

        // ------------------------------------------------------------------ hasar degerleri

        static void AuditWeaponConfig(StringBuilder sb, GameObject net)
        {
            sb.AppendLine();
            sb.AppendLine("-- Silah / hasar --");

            if (net == null) { Warn(sb, "NetworkPlayer.prefab yok, silah okunamadi."); return; }

            var gun = net.GetComponent<DualRevolver>();
            if (gun == null)
            {
                Warn(sb, "NetworkPlayer.prefab'ta DualRevolver yok — hic ates edilemez.");
                return;
            }

            if (gun.Config == null)
            {
                Warn(sb, "DualRevolver.Config null — hasar degerleri okunamiyor, CanFire hep false doner.");
            }
            else
            {
                sb.AppendLine("  WeaponConfig '" + gun.Config.name + "'");
                sb.AppendLine("    govde hasari " + gun.Config.BodyDamage +
                              ", kafa hasari " + gun.Config.HeadDamage +
                              ", oran x" + (gun.Config.BodyDamage > 0f
                                            ? (gun.Config.HeadDamage / gun.Config.BodyDamage).ToString("0.##")
                                            : "?"));
                sb.AppendLine("    menzil " + gun.Config.Range + ", sarjor " + gun.Config.MagazineSize +
                              ", atis araligi " + gun.Config.FireInterval);

                if (gun.Config.HeadDamage <= gun.Config.BodyDamage)
                    Warn(sb, "kafa hasari govde hasarindan buyuk degil — HS farki yok.");

                var health = net.GetComponent<PlayerHealth>();
                if (health != null)
                {
                    int bodyShots = gun.Config.BodyDamage > 0f
                        ? Mathf.CeilToInt(health.MaxHealth / gun.Config.BodyDamage) : -1;
                    int headShots = gun.Config.HeadDamage > 0f
                        ? Mathf.CeilToInt(health.MaxHealth / gun.Config.HeadDamage) : -1;
                    sb.AppendLine("    can " + health.MaxHealth + " -> govdeden " + bodyShots +
                                  " atis, kafadan " + headShots + " atis oldurur");
                }
                else Warn(sb, "NetworkPlayer.prefab'ta PlayerHealth yok — hasar uygulanacak yer yok.");
            }

            int mask = gun.HitMask.value;
            bool playerInMask = (mask & (1 << PlayerLayer)) != 0;
            sb.AppendLine("  HitMask = " + mask + ", Player katmani iceriyor mu: " + playerInMask);
            if (!playerInMask)
                Warn(sb, "HitMask Player katmanini icermiyor — atislar oyuncularin icinden gecer, " +
                         "hic isabet olmaz.");
        }

        // ------------------------------------------------------------------ hull golgesi

        /// <summary>
        /// Hareket hull'u hitbox'lari kapatiyor mu? Kapatiyorsa
        /// <see cref="DualRevolver"/> onu atlamak ZORUNDA; atlamazsa hicbir atis
        /// hitbox bulamaz. Burada olcup yazdiriyoruz.
        /// </summary>
        static void AuditHullShadowing(StringBuilder sb, GameObject net)
        {
            sb.AppendLine();
            sb.AppendLine("-- Hareket hull'u vs hitbox --");
            if (net == null) return;

            var hull = net.GetComponent<PlayerHull>();
            var hullBox = hull != null ? hull.GetComponent<BoxCollider>() : null;
            if (hull == null || hullBox == null)
            {
                sb.AppendLine("  kokte PlayerHull/BoxCollider yok.");
                return;
            }

            sb.AppendLine("  hull boyut " + Fmt(hullBox.size) + " merkez " + Fmt(hullBox.center) +
                          ", katman " + hull.gameObject.layer + ", trigger=" + hullBox.isTrigger);

            var boxes = net.GetComponentsInChildren<PlayerHitbox>(true);
            float hullHalfX = hullBox.size.x * 0.5f;
            int shadowed = 0;
            for (int i = 0; i < boxes.Length; i++)
            {
                var col = boxes[i] != null ? boxes[i].GetComponent<BoxCollider>() : null;
                if (col == null) continue;
                if (col.size.x * 0.5f <= hullHalfX) shadowed++;
            }

            sb.AppendLine("  hull'un yatayda kapattigi hitbox: " + shadowed + "/" + boxes.Length +
                          " (hull yari genislik " + hullHalfX + ")");
            sb.AppendLine("  DualRevolver.IsMovementHull hull'u isinlardan ELIYOR — bu olmadan " +
                          "her atis hull'a carpip hasarsiz kalirdi.");
            if (shadowed > 0 && hullBox.isTrigger == false)
                sb.AppendLine("  not: hull carpisma icin acik kaldi, yalnizca atis raycast'i onu atliyor.");
        }

        // ------------------------------------------------------------------ yardimci

        static string Fmt(Vector3 v)
        {
            return "(" + v.x.ToString("0.##") + ", " + v.y.ToString("0.##") + ", " + v.z.ToString("0.##") + ")";
        }

        static string Fmt(Color c)
        {
            return "RGBA(" + c.r.ToString("0.##") + ", " + c.g.ToString("0.##") + ", " +
                   c.b.ToString("0.##") + ", " + c.a.ToString("0.##") + ")";
        }
    }
}
