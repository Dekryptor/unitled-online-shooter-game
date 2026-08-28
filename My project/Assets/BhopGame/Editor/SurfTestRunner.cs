using System.Text;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using BhopGame.Movement;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// **Surf / slope hareketi olcum araci.**
    ///
    /// Kullanicinin sikayeti: "surf mekanigi calismiyor, yukari dogru bakinca karakter
    /// direkt duruyor; normal CS'de karakter ivmeyle ordan ucuyor."
    ///
    /// Tek bir rampayla bu soru cevaplanamaz. Kritik esik
    /// <see cref="SourceMovementConfig.GroundNormalThreshold"/> (0.7 = 45.57 derece):
    /// bu esigin altinda kalan bir rampa **yurunebilir zemin** sayilir, oyuncu
    /// <c>WalkMove</c>'a girer, friction yer ve DURUR. Ustundeyse havada sayilir ve
    /// gercek surf calisir. O yuzden esigin iki yanini tariyoruz.
    ///
    /// Her rampa icin IKI olcum yapiliyor:
    ///  1. **Pasif kayma** — hic girdi yok. Yercekimi rampa boyunca ne kadar hizlandiriyor?
    ///  2. **Hava strafe** — surf'un asil mekanigi: hiz vektorune dik bakip yana basmak.
    ///     Gercek surf'te hiz burada ARTAR. Artmiyorsa mekanik bozuktur.
    ///
    /// Play mode gerekmez; <see cref="MovementTick"/> dogrudan cagriliyor.
    /// Once "Rebuild Movement Test Scene" calistirilmali (rampalar orada kuruluyor) —
    /// sahne kurulumu ve fizik sorgusu AYNI cagride yapilamaz, PhysX collider'lari
    /// o frame icinde islemiyor.
    /// </summary>
    public static class SurfTestRunner
    {
        [MenuItem("Tools/Bhop/Surf Rampalarini Olc", priority = 22)]
        public static void RunMenu()
        {
            Debug.Log(RunAll());
        }

        /// <summary>Her rampada kac saniye simule edilecek.</summary>
        const float SimSeconds = 4f;

        public static string RunAll()
        {
            var cfg = AssetDatabase.LoadAssetAtPath<SourceMovementConfig>(
                          "Assets/BhopGame/Settings/Movement/surf.asset");
            if (cfg == null) return "HATA: surf preset bulunamadi.";

            if (EditorSceneManager.GetActiveScene().path != MovementTestSceneBuilder.ScenePath)
                EditorSceneManager.OpenScene(MovementTestSceneBuilder.ScenePath, OpenSceneMode.Single);

            var hull = Object.FindAnyObjectByType<PlayerHull>();
            if (hull == null) return "HATA: sahnede PlayerHull yok.";

            // SART. Sahne yeni kurulduysa PhysX collider'larin donuk halini henuz
            // gormemis olur ve TUM sorgular sessizce iska geciyor — olcum "surf hic
            // calismiyor" gibi gorunur (olculdu: 4 sn'de tam serbest dusus, 3200 u/s).
            Physics.SyncTransforms();

            float dt = cfg.TickInterval;
            int ticks = Mathf.RoundToInt(SimSeconds / dt);

            var sb = new StringBuilder();
            sb.AppendLine("=== SURF / SLOPE OLCUMU ===");
            sb.AppendFormat("preset={0}  GroundNormalThreshold={1:F3}  (esik acisi {2:F2} derece)\n",
                            cfg.DisplayName, cfg.GroundNormalThreshold,
                            Mathf.Acos(cfg.GroundNormalThreshold) * Mathf.Rad2Deg);
            sb.AppendFormat("her rampada {0:F1} sn ({1} tick) simulasyon\n\n", SimSeconds, ticks);
            sb.AppendLine("aci   normal.y  zemin?  | pasif: hiz_son  dusus | strafe: hiz_son  kazanc  yerdeydi");
            sb.AppendLine("----------------------------------------------------------------------------------");

            var angles = MovementTestSceneBuilder.RampAngles;
            for (int i = 0; i < angles.Length; i++)
            {
                float angle = angles[i];
                Vector3 normal = MovementTestSceneBuilder.RampNormalFor(i);
                bool countsAsGround = normal.y >= cfg.GroundNormalThreshold;

                // Spawn'i rampanin YUZEYINDEN acikca uzaga koy. Yuzeye yapisik
                // baslarsak hull kutusu rampaya YANDAN girer (yokus yukari kose iceride
                // kalir), PhysX bunu "initial overlap" sayip BoxCast'i bos dondurur ve
                // olculen sey surf degil depenetration olur. 80 unit hull yarisindan buyuk.
                Vector3 spawn = MovementTestSceneBuilder.RampSpawnFor(i) + normal * 80f;

                // --- 1) pasif kayma: hicbir tusa basilmiyor ---
                var passive = MoveState.Spawn(spawn);
                passive.SurfaceFriction = 1f;
                float startY = passive.Position.y;
                for (int t = 0; t < ticks; t++)
                    MovementTick.Simulate(ref passive, MoveInput.None, cfg, hull, dt);
                float passiveSpeed = passive.Velocity.magnitude;
                float drop = startY - passive.Position.y;

                // --- 2) hava strafe: surf'un asil mekanigi ---
                // Hiz vektorune DIK bak ve o yone basili tut. Source'ta wishDir sadece
                // YAW'dan uretilir (pitch movement'i etkilemez), bu yuzden "yukari bakinca
                // duruyor" sikayetinin kaynagi bakis acisi OLAMAZ — burada dogruluyoruz.
                // Surf gercekte durarak baslamaz — oyuncu rampaya bir hizla girer ve
                // strafe ile hizini BUYUTUR. Sifirdan baslatmak "kazanc" sutununu
                // anlamsiz kilardi.
                Vector3 downSlope = MovementTestSceneBuilder.RampRotationFor(i) * Vector3.right;
                downSlope.y = 0f;
                downSlope.Normalize();

                var strafe = MoveState.Spawn(spawn);
                strafe.SurfaceFriction = 1f;
                strafe.Velocity = downSlope * 250f;
                float strafeStart = strafe.Velocity.magnitude;
                bool everGrounded = false;
                for (int t = 0; t < ticks; t++)
                {
                    Vector3 v = strafe.Velocity;
                    v.y = 0f;
                    // Yatay hiz yoksa rampanin asagi yonunu hedef al ki strafe baslasin.
                    if (v.sqrMagnitude < 1f) v = Vector3.right;

                    float heading = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
                    // Hizin 90 derece sagina bakip A'ya basmak = klasik surf strafe'i.
                    var input = new MoveInput { Yaw = heading + 90f, Side = -1f };
                    MovementTick.Simulate(ref strafe, input, cfg, hull, dt);
                    if (strafe.Grounded) everGrounded = true;
                }
                float strafeSpeed = strafe.Velocity.magnitude;

                sb.AppendFormat("{0,4:F0}  {1,7:F3}  {2,-6} | {3,13:F1} {4,6:F0} | {5,13:F1} {6,7:F1}  {7}\n",
                                angle, normal.y, countsAsGround ? "EVET" : "hayir",
                                passiveSpeed, drop,
                                strafeSpeed, strafeSpeed - strafeStart,
                                everGrounded ? "EVET" : "hayir");
            }

            sb.AppendLine();
            sb.AppendLine("Okuma: 'zemin? EVET' olan bir rampa yurunebilir sayilir → friction yer → surf OLMAZ.");
            sb.AppendLine("Saglikli surf: 'zemin?' hayir, 'strafe kazanc' belirgin pozitif, 'yerdeydi' hayir.");
            return sb.ToString();
        }
    }
}
