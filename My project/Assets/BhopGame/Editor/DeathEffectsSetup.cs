using System.Text;
using UnityEditor;
using UnityEngine;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// <see cref="Weapons.PlayerDeathEffects"/>'i oyuncu prefab'ina takar ve
    /// referanslarini baglar.
    ///
    /// Bileşen TEMEL <c>Player.prefab</c>'a konuyor: gorsel/fiziksel her sey temel
    /// prefab'ta, ag mantigi variant'ta (CLAUDE.md prefab ayrimi). Olum olayini
    /// <see cref="Weapons.PlayerHealth"/>'ten aliyor — o variant'ta, ama calisma
    /// zamaninda ayni GameObject uzerinde oldugu icin <c>GetComponent</c> buluyor.
    ///
    /// Kurulum araci var olan AYARLARI ezmez (CLAUDE.md altin kurali): yalnizca
    /// bos referanslari doldurur. Ayarlari sifirlamak icin bileseni Inspector'dan
    /// kaldirip komutu tekrar calistir.
    /// </summary>
    public static class DeathEffectsSetup
    {
        const string BasePlayerPrefab = "Assets/BhopGame/Prefabs/Player/Player.prefab";

        [MenuItem("Tools/Bhop/Olum Efektlerini Kur (kamera ragdoll + silah dusurme)", false, 64)]
        public static void Setup()
        {
            var report = new StringBuilder("[Olum] kurulum\n");

            var root = PrefabUtility.LoadPrefabContents(BasePlayerPrefab);
            if (root == null) { Debug.LogError("[Olum] prefab yok: " + BasePlayerPrefab); return; }

            var fx = root.GetComponent<Weapons.PlayerDeathEffects>();
            bool created = fx == null;
            if (created) fx = root.AddComponent<Weapons.PlayerDeathEffects>();

            // Referanslar — yalnizca BOS olanlar doldurulur.
            if (fx.CameraRoot == null)
            {
                var cam = root.GetComponentInChildren<Camera>(true);
                if (cam != null) fx.CameraRoot = cam.transform;
            }
            if (fx.ThirdPerson == null)
                fx.ThirdPerson = root.GetComponentInChildren<Weapons.ThirdPersonWeapons>(true);
            if (fx.FirstPerson == null)
                fx.FirstPerson = root.GetComponentInChildren<Weapons.WeaponView>(true);
            if (fx.Body == null)
            {
                // NetworkPlayer.Visual variant'ta; temel prefabda ada gore buluyoruz.
                var visual = root.transform.Find("Visual");
                if (visual != null) fx.Body = visual;
            }

            report.AppendFormat("  bilesen: {0}\n", created ? "EKLENDI" : "zaten vardi");
            report.AppendFormat("  CameraRoot   = {0}\n", fx.CameraRoot != null ? fx.CameraRoot.name : "YOK");
            report.AppendFormat("  ThirdPerson  = {0}\n", fx.ThirdPerson != null ? fx.ThirdPerson.name : "YOK");
            report.AppendFormat("    LeftGun    = {0}\n",
                fx.ThirdPerson != null && fx.ThirdPerson.LeftGun != null ? fx.ThirdPerson.LeftGun.name : "YOK");
            report.AppendFormat("    RightGun   = {0}\n",
                fx.ThirdPerson != null && fx.ThirdPerson.RightGun != null ? fx.ThirdPerson.RightGun.name : "YOK");
            report.AppendFormat("  FirstPerson  = {0}\n", fx.FirstPerson != null ? fx.FirstPerson.name : "YOK");
            report.AppendFormat("  Body         = {0}  olcek={1}\n",
                fx.Body != null ? fx.Body.name : "YOK",
                fx.Body != null ? fx.Body.localScale.ToString("F0") : "-");
            if (fx.Body != null)
                report.AppendFormat("    yatinca yukseklik = {0:F1} unit (localScale.z / 2)\n",
                    Mathf.Abs(fx.Body.localScale.z) * 0.5f);

            EditorUtility.SetDirty(fx);
            PrefabUtility.SaveAsPrefabAsset(root, BasePlayerPrefab);
            PrefabUtility.UnloadPrefabContents(root);
            AssetDatabase.SaveAssets();

            // DOGRULAMA: diskten geri oku. Yesil log kanit degil.
            var check = AssetDatabase.LoadAssetAtPath<GameObject>(BasePlayerPrefab)
                                     .GetComponent<Weapons.PlayerDeathEffects>();
            report.AppendFormat("  diskten dogrulama: bilesen={0} CameraRoot={1} ThirdPerson={2}\n",
                                check != null,
                                check != null && check.CameraRoot != null,
                                check != null && check.ThirdPerson != null);

            // Variant'in da mirasi aldigini goster.
            var variant = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/BhopGame/Prefabs/Player/NetworkPlayer.prefab");
            report.AppendFormat("  NetworkPlayer.prefab (variant): bilesen={0}\n",
                                variant != null && variant.GetComponent<Weapons.PlayerDeathEffects>() != null);

            Debug.Log(report.ToString());
        }
    }
}
