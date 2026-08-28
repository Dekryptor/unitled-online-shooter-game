using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using BhopGame.Net;
using BhopGame.Weapons;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// UCUNCU SAHIS silahlarini kurar: govdeye bagli, uzak oyuncularda gorunen
    /// iki revolver.
    ///
    /// Neden ayri bir kok gerekiyor: birinci sahis silahlari
    /// <c>Player → Camera → Weapons</c> altinda ve KAMERAYA gore yerlestirilmis.
    /// <see cref="NetworkPlayer.ApplyRole"/> uzak oyuncuda kamera kokunu tamamen
    /// kapatiyor (iki kamera / iki AudioListener olmasin diye), dolayisiyla
    /// silahlar da kapaniyordu — karsi taraf silahsiz bir kutu goruyordu.
    ///
    /// Yerlesim: **her sey temel Player.prefab'ta** (gorsel/fiziksel her sey temelde,
    /// ag mantigi variant'ta — proje kurali). Bilesen bir <c>NetworkBehaviour</c>
    /// DEGIL, o yuzden temel prefab'a girmesinde sakinca yok.
    ///
    /// Menu: Tools → Bhop → Ucuncu Sahis Silahlarini Kur
    /// </summary>
    public static class ThirdPersonWeaponSetup
    {
        const string BasePlayerPrefab = "Assets/BhopGame/Prefabs/Player/Player.prefab";
        const string NetPlayerPrefab  = "Assets/BhopGame/Prefabs/Player/NetworkPlayer.prefab";
        const string RevolverModel    = "Assets/BhopGame/Prefabs/Weapons/revolver.fbx";

        const string RootName = "ThirdPersonWeapons";

        /// <summary>Varsayilanlar SADECE yeni olusturulan nesneye yazilir.</summary>
        static readonly Vector3 RootRestPos = new Vector3(0f, 50f, 0f);
        static readonly Vector3 LeftRestPos = new Vector3(-13f, 0f, 20f);
        static readonly Vector3 RightRestPos = new Vector3(13f, 0f, 20f);
        static readonly Vector3 LeftRestEuler = new Vector3(0f, 4f, 0f);
        static readonly Vector3 RightRestEuler = new Vector3(0f, -4f, 0f);
        /// <summary>
        /// Ucuncu sahis silahinin olcegi.
        ///
        /// **34 -> 56.** Olculdu: 34'te silahin dunya boyutu 14,46 unit, yani
        /// oyuncu hull'unun (72 unit = 1,80 m) tam 1/5'i — GERCEK boyut. Ama
        /// burada silahi tutan bir kol/el modeli yok, havada duran bir cisim var
        /// ve 30+ metreden okunmuyordu ("digerlerinin silahini cok kucuk goruyorum").
        /// Karsilastirma icin birinci sahis silahi 44,23 unit, yani 3 kat buyuk.
        /// 56'da ucuncu sahis 23,8 unit oluyor (gercegin ~1,65 kati, govdenin 1/3'u):
        /// uzaktan secilebiliyor, yakinda abartili durmuyor.
        ///
        /// Degistirmek icin prefab'taki
        /// <c>ThirdPersonWeapons/RevolverLeft|Right</c> olcegini Inspector'dan yaz;
        /// bu sabit yalnizca YENI kurulan rig'e ve "olcegi sifirla" komutuna uygulanir.
        /// </summary>
        const float GunScale = 56f;

        /// <summary>Kurulum araci var olan yerlesimi ezmesin diye bayrak.</summary>
        static bool _reset;

        [MenuItem("Tools/Bhop/Ucuncu Sahis Silahlarini Kur", false, 61)]
        public static void Setup() { Run(false); }

        /// <summary>
        /// SADECE ucuncu sahis silahlarinin olcegini <see cref="GunScale"/>'e ceker.
        /// Konum ve donuse dokunmaz — kullanicinin Inspector'da yaptigi yerlesim kalsin.
        ///
        /// Ayri bir komut olmasinin sebebi CLAUDE.md'deki altin kural: kurulum araci
        /// var olan nesnenin transformunu ezmez, dolayisiyla koddaki varsayilani
        /// degistirmek prefab'a yansimaz. Bu tur bir degeri DEGISTIRMEK istiyorsak
        /// acikca yazmak zorundayiz.
        /// </summary>
        [MenuItem("Tools/Bhop/Ucuncu Sahis Silah Olcegini Uygula", false, 63)]
        public static void ApplyGunScale()
        {
            int changed = 0;
            var report = new System.Text.StringBuilder();

            foreach (string path in new[] { BasePlayerPrefab, NetPlayerPrefab })
            {
                var root = UnityEditor.PrefabUtility.LoadPrefabContents(path);
                if (root == null) { report.AppendLine("  YOK " + path); continue; }

                var holder = root.transform.Find(RootName);
                if (holder == null)
                {
                    UnityEditor.PrefabUtility.UnloadPrefabContents(root);
                    report.AppendLine("  " + RootName + " yok: " + path);
                    continue;
                }

                foreach (string gun in new[] { "RevolverLeft", "RevolverRight" })
                {
                    var t = holder.Find(gun);
                    if (t == null) continue;

                    float before = t.localScale.x;
                    t.localScale = Vector3.one * GunScale;
                    changed++;

                    report.AppendLine(string.Format("  {0}/{1}: {2:F0} -> {3:F0}",
                                                    System.IO.Path.GetFileName(path), gun, before, GunScale));
                }

                UnityEditor.PrefabUtility.SaveAsPrefabAsset(root, path);
                UnityEditor.PrefabUtility.UnloadPrefabContents(root);
            }

            UnityEditor.AssetDatabase.SaveAssets();
            Debug.Log("[TP silah] olcek uygulandi (" + changed + " nesne)\n" + report);
        }

        [MenuItem("Tools/Bhop/Ucuncu Sahis Silahlarini Kur (yerlesimi sifirla)", false, 62)]
        public static void SetupReset()
        {
            if (!EditorUtility.DisplayDialog(
                    "Ucuncu sahis silahlari",
                    "Mevcut ThirdPersonWeapons yerlesimi SILINIP varsayilana donecek. " +
                    "Inspector'dan yaptigin ayarlar kaybolur. Devam edilsin mi?",
                    "Sifirla", "Vazgec"))
                return;
            Run(true);
        }

        static void Run(bool reset)
        {
            _reset = reset;
            var sb = new StringBuilder();
            sb.AppendLine("=== Ucuncu sahis silahlari" + (reset ? " (SIFIRLA)" : "") + " ===");

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(RevolverModel);
            if (model == null)
            {
                Debug.LogError("[3P] revolver modeli bulunamadi: " + RevolverModel);
                return;
            }

            BuildOnBasePrefab(model, sb);
            WireVariantReferences(sb);

            AssetDatabase.SaveAssets();
            Debug.Log(sb.ToString());
        }

        // =====================================================================
        //  temel prefab
        // =====================================================================

        static void BuildOnBasePrefab(GameObject model, StringBuilder sb)
        {
            var root = PrefabUtility.LoadPrefabContents(BasePlayerPrefab);
            if (root == null) { sb.AppendLine("HATA: Player.prefab acilamadi"); return; }

            try
            {
                var existing = root.transform.Find(RootName);
                if (existing != null && _reset) { Object.DestroyImmediate(existing.gameObject); existing = null; }

                bool rootIsNew = existing == null;
                Transform holder;
                if (rootIsNew)
                {
                    var go = new GameObject(RootName);
                    go.transform.SetParent(root.transform, false);
                    go.transform.localPosition = RootRestPos;
                    go.transform.localRotation = Quaternion.identity;
                    go.transform.localScale = Vector3.one;
                    holder = go.transform;
                }
                else holder = existing;

                var view = holder.GetComponent<ThirdPersonWeapons>();
                if (view == null) view = holder.gameObject.AddComponent<ThirdPersonWeapons>();

                int bonesLeft, bonesRight, chambersLeft, chambersRight;
                view.LeftGun = BuildGun(holder, "RevolverLeft", model, LeftRestPos, LeftRestEuler,
                                        out view.LeftAnimator, out view.LeftMuzzle,
                                        out bonesLeft, out chambersLeft);
                view.RightGun = BuildGun(holder, "RevolverRight", model, RightRestPos, RightRestEuler,
                                         out view.RightAnimator, out view.RightMuzzle,
                                         out bonesRight, out chambersRight);

                PrefabUtility.SaveAsPrefabAsset(root, BasePlayerPrefab);

                sb.AppendLine("Player.prefab (temel):");
                sb.AppendLine("  kok '" + RootName + "' " + (rootIsNew ? "OLUSTURULDU" : "zaten vardi (dokunulmadi)") +
                              "  konum=" + holder.localPosition.ToString("F1") +
                              "  olcek=" + holder.localScale.x.ToString("F2"));
                sb.AppendLine("  RevolverLeft : kemik=" + bonesLeft + "/6  hazne=" + chambersLeft +
                              "  konum=" + view.LeftGun.localPosition.ToString("F1") +
                              "  olcek=" + view.LeftGun.localScale.x.ToString("F0") +
                              "  muzzle=" + (view.LeftMuzzle != null ? "var" : "YOK"));
                sb.AppendLine("  RevolverRight: kemik=" + bonesRight + "/6  hazne=" + chambersRight +
                              "  konum=" + view.RightGun.localPosition.ToString("F1") +
                              "  olcek=" + view.RightGun.localScale.x.ToString("F0") +
                              "  muzzle=" + (view.RightMuzzle != null ? "var" : "YOK"));
                sb.AppendLine("  nisan takibi=" + view.FollowAim + "  donme hizi=" +
                              view.TurnSpeed.ToString("F0") + " derece/sn  comelme carpani=" +
                              view.DuckHeightScale.ToString("F2"));
                sb.AppendLine("  toplam nesne (kok dahil)=" +
                              holder.GetComponentsInChildren<Transform>(true).Length);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>
        /// Birinci sahisla AYNI kanonik pivot yapisi:
        ///   RevolverLeft   &lt;- pivot: +Z namlu yonu
        ///     Model        &lt;- FBX; modelin kendi carpik donusunu duzelten (0,90,0) SADECE burada
        ///     Muzzle       &lt;- pivotun +Z'sinde, namlunun ucunda
        /// </summary>
        static Transform BuildGun(Transform parent, string name, GameObject model,
                                  Vector3 restPos, Vector3 restEuler,
                                  out RevolverAnimator animator, out Transform muzzle,
                                  out int bones, out int chambers)
        {
            var existing = parent.Find(name);
            if (existing != null && _reset) { Object.DestroyImmediate(existing.gameObject); existing = null; }

            Transform pivot;
            if (existing == null)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = restPos;
                go.transform.localRotation = Quaternion.Euler(restEuler);
                go.transform.localScale = Vector3.one * GunScale;
                pivot = go.transform;
            }
            else pivot = existing;

            var modelT = pivot.Find("Model");
            if (modelT == null)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(model, pivot);
                go.name = "Model";
                modelT = go.transform;
                modelT.localPosition = Vector3.zero;
                modelT.localScale = Vector3.one;
            }

            // Modelin namlusu kendi -X'ine bakiyor (olculdu). Pivotun +Z'sine
            // hizalayan duzeltme SADECE burada durur.
            modelT.localRotation = Quaternion.Euler(0f, 90f, 0f);

            animator = modelT.GetComponent<RevolverAnimator>();
            if (animator == null) animator = modelT.gameObject.AddComponent<RevolverAnimator>();
            BindBones(animator, modelT, out bones, out chambers);

            bool muzzleIsNew = pivot.Find("Muzzle") == null;
            muzzle = FindOrCreate(pivot, "Muzzle");
            if (muzzleIsNew)
            {
                muzzle.localPosition = new Vector3(0f, 0.09f, 0.23f);
                muzzle.localRotation = Quaternion.identity;
                muzzle.localScale = Vector3.one;
            }
            animator.MuzzleReference = muzzle;

            return pivot;
        }

        /// <summary>
        /// Kemikleri isimlerinden bulup baglar ve OLCULMUS eksenleri ACIKCA yazar.
        /// Eksenler tahmin degil: 'cylinder' kemigi Blender'dan 90 derece donuk geldigi
        /// icin silindirin kendi ekseni kemik yerelinde -Y; horoz/tetik/kirilma
        /// silahin duzleminde oldugu icin Z. (Olcum CLAUDE.md'de.)
        ///
        /// Degerlerin acikca yazilmasi sart: prefab bir kez kaydedildikten sonra
        /// C# tarafindaki alan varsayilanini degistirmek serilestirilmis degeri
        /// DEGISTIRMEZ.
        /// </summary>
        static void BindBones(RevolverAnimator animator, Transform root,
                              out int bones, out int chambers)
        {
            animator.Body = FindDeep(root, "body");
            animator.Hammer = FindDeep(root, "hammer");
            animator.Trigger = FindDeep(root, "trigger");
            animator.BreakAction = FindDeep(root, "breakaction");
            animator.BreakActionRelease = FindDeep(root, "breakactionrelease");
            animator.CylinderArm = FindDeep(root, "cylinder") ?? FindDeep(root, "cylinderarm");
            animator.CylinderRelease = FindDeep(root, "cylinderrelease");
            animator.CylinderClear = FindDeep(root, "cylinderclear");

            var bullets = new List<Transform>();
            for (int i = 1; i <= 8; i++)
            {
                var b = FindDeep(root, "bullet" + i);
                if (b != null) bullets.Add(b);
            }
            animator.Bullets = bullets.ToArray();
            chambers = bullets.Count;
            if (chambers > 0) animator.CylinderStepAngle = 360f / chambers;

            // OLCULMUS eksenler — birinci sahis rig'iyle birebir ayni.
            animator.CylinderAxis = Vector3.down;
            animator.HammerAxis = Vector3.forward;
            animator.TriggerAxis = Vector3.forward;
            animator.BreakOpenAxis = Vector3.forward;
            animator.SpinAxis = Vector3.forward;
            animator.TiltAxis = Vector3.forward;

            // Sureler birinci sahisla AYNI olmali: iki ekranda ayni anda baslayan
            // animasyon farkli surerse doldurma bitisi tutmaz.
            animator.HammerCockAngle = 26f;
            animator.TriggerPullAngle = 14f;
            animator.FireAnimTime = 0.42f;
            animator.CylinderTurnSpan = 0.85f;
            animator.KeepReleaseStill = true;
            animator.MuzzleDownAngle = -95f;
            animator.BulletDropDistance = 0.11f;
            animator.BulletSlideOut = 0.02f;
            animator.BulletScatter = 0.012f;
            animator.SpinTurns = 1f;
            animator.OpenTime = 0.5f;
            animator.EjectTime = 0.6f;
            animator.InsertTime = 1.2f;
            animator.CloseTime = 0.55f;
            animator.SpinTime = 0.45f;
            animator.TiltTime = 0.35f;

            bones = 0;
            if (animator.Body != null) bones++;
            if (animator.Hammer != null) bones++;
            if (animator.Trigger != null) bones++;
            if (animator.BreakAction != null) bones++;
            if (animator.BreakActionRelease != null) bones++;
            if (animator.CylinderArm != null) bones++;
        }

        // =====================================================================
        //  variant referanslari
        // =====================================================================

        /// <summary>
        /// <see cref="NetworkPlayer"/> ve <see cref="DualRevolver"/> yalnizca
        /// variant'ta duruyor (ikisi de NetworkBehaviour). Referanslari Awake'te
        /// kendileri de buluyor, ama serilestirilmis olmasi hem Inspector'da
        /// gorunur olmasini hem de denetlenebilmesini sagliyor.
        /// </summary>
        static void WireVariantReferences(StringBuilder sb)
        {
            var root = PrefabUtility.LoadPrefabContents(NetPlayerPrefab);
            if (root == null) { sb.AppendLine("HATA: NetworkPlayer.prefab acilamadi"); return; }

            try
            {
                var tp = root.GetComponentInChildren<ThirdPersonWeapons>(true);
                var np = root.GetComponent<NetworkPlayer>();
                var gun = root.GetComponent<DualRevolver>();

                if (np != null) np.ThirdPersonWeapons = tp;
                if (gun != null) gun.ThirdPerson = tp;

                PrefabUtility.SaveAsPrefabAsset(root, NetPlayerPrefab);

                sb.AppendLine("NetworkPlayer.prefab (variant):");
                sb.AppendLine("  ThirdPersonWeapons bulundu=" + (tp != null));
                sb.AppendLine("  NetworkPlayer.ThirdPersonWeapons=" +
                              (np != null && np.ThirdPersonWeapons != null ? "bagli" : "YOK"));
                sb.AppendLine("  DualRevolver.ThirdPerson=" +
                              (gun != null && gun.ThirdPerson != null ? "bagli" : "YOK"));
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // =====================================================================
        //  yardimcilar
        // =====================================================================

        static Transform FindOrCreate(Transform parent, string name)
        {
            var t = parent.Find(name);
            if (t != null) return t;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        /// <summary>Isme gore derin arama (buyuk/kucuk harf duyarsiz).</summary>
        static Transform FindDeep(Transform root, string name)
        {
            var all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
                if (string.Equals(all[i].name, name, System.StringComparison.OrdinalIgnoreCase))
                    return all[i];
            return null;
        }
    }
}
