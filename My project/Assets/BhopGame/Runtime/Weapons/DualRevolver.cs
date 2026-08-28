using UnityEngine;
using Mirror;
using BhopGame.Maps;
using BhopGame.Movement;

namespace BhopGame.Weapons
{
    /// <summary>
    /// Cift revolver. Sol tik siradaki eli atesler (sol, sag, sol, sag...),
    /// R doldurur. Toplam 12 mermi.
    ///
    /// Ag modeli: **sunucu yetkilidir**. Client "su noktadan su yone atis yaptim" der,
    /// sunucu isini KENDI raycast'iyle bulur ve hasari o uygular. Client'in
    /// "kafadan vurdum" demesi yeterli degildir.
    ///
    /// Yayilim (spread) kurali — kullanicinin istedigi gibi:
    ///   comelip hareketsiz  -> 0 derece (dumduz gider)
    ///   ayakta hareketsiz   -> cok az
    ///   kosarken            -> orta
    ///   havada (bhop)       -> en fazla, ama tavani var
    /// </summary>
    [DisallowMultipleComponent]
    public class DualRevolver : NetworkBehaviour
    {
        [Header("Ayarlar")]
        public WeaponConfig Config;

        [Header("Referanslar")]
        public WeaponView View;
        public Camera AimCamera;
        public SourcePlayerMovement Movement;
        public PlayerHealth Health;

        [Tooltip("Govdeye bagli ucuncu sahis silahlari. UZAK kopyada calisir: " +
                 "birinci sahis silahlari kamera kokuyle birlikte kapali oldugu icin " +
                 "karsi tarafta ne model ne de animasyon gorunuyordu.")]
        public ThirdPersonWeapons ThirdPerson;

        [Tooltip("Mermi izinin materyali (parlak, unlit bir materyal iyi durur).")]
        public Material TracerMaterial;

        [Tooltip("Raycast'in carpacagi katmanlar.")]
        public LayerMask HitMask = ~0;

        [Tooltip("Kursun deligi efekti (opsiyonel). Bos ise sadece iz cizilir.")]
        public GameObject ImpactDecal;

        [Tooltip("Oyuncuya/kuklaya isabette birakilan kan izi. Bos ise kan izi cikmaz.")]
        public GameObject BloodDecal;

        [Header("Parcacik efektleri")]
        [Tooltip("Oyuncuya isabette cikan kan patlamasi. Bos ise efekt yok.")]
        public GameObject BloodParticle;

        [Tooltip("Namludan cikan atis parlamasi. Bos ise efekt yok.")]
        public GameObject MuzzleParticle;

        [Tooltip("Duvara isabette cikan toz/kivilcim. Bos ise efekt yok.")]
        public GameObject ImpactParticle;

        [Tooltip("Kan izinin sahnede kalma suresi (sn).")]
        public float BloodDecalLifetime = 25f;

        [Header("Doldurma")]
        [Tooltip("Acikken SADECE atesle bosalan hazneler doldurulur: 1 el ates ettiysen " +
                 "1 mermi takilir ve doldurma o kadar kisa surer. Kapaliyken eski " +
                 "davranis — her seferinde tam sarjor.")]
        public bool PartialReload = true;

        [Tooltip("Animator yoksa kullanilacak sure carpani: Config.ReloadTime bu " +
                 "carpanla mermi basina paylastirilir. Animator varsa animasyonun " +
                 "kendi suresi gecerlidir.")]
        public bool ScaleFallbackReloadTime = true;

        [Header("Durum (salt okunur)")]
        [Tooltip("Sol eldeki mermi.")]
        [SyncVar] public int AmmoLeft = 5;

        [Tooltip("Sag eldeki mermi.")]
        [SyncVar] public int AmmoRight = 5;

        [SyncVar] public bool Reloading;

        /// <summary>Iki elin toplami — HUD bunu gosterir.</summary>
        public int Ammo { get { return AmmoLeft + AmmoRight; } }

        /// <summary>Mermi/doldurma degisince tetiklenir — HUD dinler.</summary>
        public event System.Action<int, int, bool> AmmoChanged;

        /// <summary>
        /// Birine isabet ettirdik. Parametre: kafadan mi vurduk.
        /// Nisangahtaki carpi isaretini (hitmarker) bu tetikler.
        ///
        /// Sunucunun onayini BEKLEMIYORUZ — yerel raycast ne dediyse o. Bir atisin
        /// isabet ettigini 100 ms sonra ogrenmek oyunu lastikli hissettirir.
        /// </summary>
        public event System.Action<bool> Hit;

        float _nextFireLeft;
        float _nextFireRight;
        float _reloadEndTime;
        float _shotSpread;              // atislardan biriken ceza

        /// <summary>Su anki toplam yayilim (derece) — crosshair bunu kullanip acilir.</summary>
        public float CurrentSpread { get; private set; }

        /// <summary>Iki elin toplam kapasitesi.</summary>
        public int MagazineSize { get { return Config != null ? Config.MagazineSize : 10; } }

        /// <summary>Tek elin kapasitesi (silindirdeki hazne sayisi).</summary>
        public int PerHand { get { return Config != null ? Config.PerHand : 5; } }

        public override void OnStartServer()
        {
            AmmoLeft = PerHand;
            AmmoRight = PerHand;
        }

        void Awake()
        {
            if (AimCamera == null) AimCamera = GetComponentInChildren<Camera>(true);
            if (Movement == null) Movement = GetComponent<SourcePlayerMovement>();
            if (Health == null) Health = GetComponent<PlayerHealth>();
            if (ThirdPerson == null) ThirdPerson = GetComponentInChildren<ThirdPersonWeapons>(true);
        }

        // ------------------------------------------------------------------ girdi

        /// <summary>
        /// PlayerController her karede cagirir. Sadece SAHIBI cagirmali —
        /// uzak kopyalar ates etmez.
        /// </summary>
        public void Tick(bool leftPressed, bool rightPressed, bool reloadPressed)
        {
            UpdateSpread();

            if (Reloading)
            {
                if (Time.time >= _reloadEndTime) FinishReload();
                return;
            }

            if (reloadPressed && Ammo < MagazineSize) { BeginReload(); return; }

            // Iki el BAGIMSIZ: sol tik sol silahi, sag tik sag silahi atesler.
            // Ikisine ayni anda basilirsa ikisi de ates eder.
            if (leftPressed && CanFire(true)) Fire(WeaponView.Hand.Left);
            if (rightPressed && CanFire(false)) Fire(WeaponView.Hand.Right);
        }

        bool CanFire(bool left)
        {
            if (Config == null || AimCamera == null) return false;
            if (Health != null && Health.Dead) return false;

            if ((left ? AmmoLeft : AmmoRight) <= 0)
            {
                // O el bosaldi. Ikisi de bostaysa kendiliginden doldur.
                if (Ammo <= 0) BeginReload();
                return false;
            }

            return Time.time >= (left ? _nextFireLeft : _nextFireRight);
        }

        // ------------------------------------------------------------------ yayilim

        void UpdateSpread()
        {
            if (Config == null) return;

            // Atislardan biriken ceza zamanla soner.
            _shotSpread = Mathf.MoveTowards(_shotSpread, 0f, Config.SpreadRecovery * Time.deltaTime);

            float baseSpread = Config.StandingStillSpread;

            if (Movement != null)
            {
                var s = Movement.State;
                float speed = s.HorizontalSpeed;
                float moveT = Mathf.Clamp01(speed / Mathf.Max(1f, Config.SpreadSaturationSpeed));

                if (!s.Grounded)
                {
                    // Havada: bhop yaparken sekiyor ama tavani var.
                    baseSpread = Mathf.Lerp(Config.StandingStillSpread, Config.AirborneSpread, moveT);
                }
                else if (s.Ducking && speed < 10f)
                {
                    // Comelip duruyorsan dumduz gider — kullanicinin acikca istedigi sey.
                    baseSpread = Config.CrouchedStillSpread;
                }
                else
                {
                    baseSpread = Mathf.Lerp(Config.StandingStillSpread, Config.RunningSpread, moveT);
                }
            }

            CurrentSpread = Mathf.Min(Config.MaxSpread, baseSpread + _shotSpread);
        }

        // ------------------------------------------------------------------ ates

        void Fire(WeaponView.Hand hand)
        {
            bool left = hand == WeaponView.Hand.Left;
            if (left) _nextFireLeft = Time.time + Config.FireInterval;
            else _nextFireRight = Time.time + Config.FireInterval;

            _shotSpread += Config.SpreadPerShot;

            Vector3 origin = AimCamera.transform.position;
            Vector3 direction = ApplySpread(AimCamera.transform.forward, CurrentSpread);

            // Yerel geri bildirim ANINDA olmali — sunucunun cevabini beklemek
            // silahi lastikli gibi hissettirir.
            PlayLocalShot(hand, origin, direction);

            if (Networked)
            {
                CmdFire(origin, direction, left);
                return;
            }

            // Ag yokken (tek basina Play'e basinca) ayni isi burada yapiyoruz;
            // aksi halde tek oyunculu testte silah hicbir sey vurmazdi.
            if (left) AmmoLeft--; else AmmoRight--;
            RaycastHit hit;
            if (TraceIgnoringSelf(origin, direction, out hit)) ResolveHitLocal(hit);
            Notify();
        }

        /// <summary>Gercekten bir aga bagli miyiz? Degilsek Command/Rpc cagrilamaz.</summary>
        bool Networked { get { return NetworkClient.active || NetworkServer.active; } }

        /// <summary>Yonu koni icinde rastgele saptirir. 0 derece = sapma yok.</summary>
        public static Vector3 ApplySpread(Vector3 forward, float degrees)
        {
            if (degrees <= 0.0001f) return forward;

            // Koni icinde duzgun dagilim: rastgele aci + rastgele donme.
            float angle = Random.Range(0f, degrees);
            float roll = Random.Range(0f, 360f);

            Vector3 axis = Vector3.Cross(forward, Mathf.Abs(forward.y) < 0.99f ? Vector3.up : Vector3.right).normalized;
            Vector3 tilted = Quaternion.AngleAxis(angle, axis) * forward;
            return Quaternion.AngleAxis(roll, forward) * tilted;
        }

        /// <summary>
        /// Isini gonderir ve KENDIMIZI atlar. Kamera kendi hull'umuzun icinde
        /// oldugu icin duz bir Raycast her zaman once kendi hitbox'imizi bulur —
        /// yani her atis kendini vurmus sayilirdi.
        /// </summary>
        bool TraceIgnoringSelf(Vector3 origin, Vector3 direction, out RaycastHit best)
        {
            best = default(RaycastHit);

            var hits = Physics.RaycastAll(origin, direction, Config.Range, HitMask,
                                          QueryTriggerInteraction.Ignore);
            if (hits == null || hits.Length == 0) return false;

            float nearest = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider == null) continue;
                if (hits[i].collider.transform.IsChildOf(transform)) continue;   // kendimiz
                if (IsMovementHull(hits[i].collider)) continue;                  // asagiya bak
                if (hits[i].distance >= nearest) continue;

                nearest = hits[i].distance;
                best = hits[i];
                found = true;
            }
            return found;
        }

        /// <summary>
        /// Bu collider bir oyuncunun HAREKET HULL'u mu?
        ///
        /// Kok nesnedeki hull 32x72x32 ve Player katmaninda; iki hitbox'i da
        /// (kafa 22x18 y=63, govde 32x54 y=27) TAMAMEN icine aliyor. Uzerinde
        /// <see cref="PlayerHitbox"/> olmadigi icin isabet cozumu null donuyor,
        /// yani her atis "bir yuzeye carpti" sayilip hasarsiz kaliyordu — online'da
        /// ne can iniyor ne de kafa/govde ayrimi olusuyordu. Kafa kutusu hull'dan
        /// 5 unit daha dar oldugu icin isin HER ZAMAN once hull'a degiyordu.
        ///
        /// Hull'u mermilere gorunmez yapiyoruz; carpisma icin hala duruyor.
        /// </summary>
        static bool IsMovementHull(Collider collider)
        {
            return collider.GetComponent<PlayerHull>() != null;
        }

        void PlayLocalShot(WeaponView.Hand hand, Vector3 origin, Vector3 direction)
        {
            Vector3 end = origin + direction * Config.Range;

            RaycastHit hit;
            if (TraceIgnoringSelf(origin, direction, out hit))
            {
                end = hit.point;

                // Cana denk geldiyse delik acmiyoruz, carpi isareti gosteriyoruz.
                var box = hit.collider.GetComponentInParent<PlayerHitbox>();
                bool hitSomeone = box != null && box.Target != null && !ReferenceEquals(box.Health, Health);

                if (hitSomeone)
                {
                    if (Hit != null) Hit(box.Region == PlayerHitbox.Zone.Head);

                    // Kan izi VURULANIN UZERINE yapissin — dunyada sabit kalirsa
                    // oyuncu iki adim atinca kan havada asili kaliyor.
                    //
                    // Hitbox'a DEGIL govde kokune bagliyoruz: comelince
                    // PlayerHitbox.ApplyDuckToHierarchy hitbox'lari OLCEKLIYOR ve
                    // ona bagli kan izi de onunla birlikte kuculuyor/buyuyordu.
                    Transform attach = box.Health != null ? box.Health.transform
                                     : (box.Dummy != null ? box.Dummy.transform : box.transform);
                    SpawnBlood(hit.point, hit.normal, attach);
                    SpawnParticle(BloodParticle, hit.point, hit.normal, attach);

                    // Kuklalar tamamen yerel — hasari burada uyguluyoruz.
                    // Oyuncularin hasarini SUNUCU verir (CmdFire icinde).
                    if (box.Dummy != null) box.Dummy.TakeDamage(box.DamageFrom(Config), Health);
                }
                else
                {
                    SpawnDecal(hit.point, hit.normal);
                    SpawnParticle(ImpactParticle, hit.point, hit.normal, null);
                }
            }

            SpawnTracer(hand, origin, end);
            SpawnMuzzle(hand);

            if (View != null) View.PlayFire(hand);

            var shake = AimCamera != null ? AimCamera.GetComponent<CameraShake>() : null;
            if (shake != null) shake.Kick(Config.ShakeAmplitude, Config.ShakeDuration,
                                          Config.RecoilPitch, Config.RecoilYaw);
        }

        void SpawnTracer(WeaponView.Hand hand, Vector3 origin, Vector3 end)
        {
            // Uzak oyuncuda birinci sahis silahi kapali bir hiyerarside duruyor ve
            // kamera nesnesi hic dondurulmedigi icin namlusu gercekte nereye baktigimizla
            // ilgisiz bir noktada. Gorunen silah hangisiyse iz de ondan cikmali.
            Vector3 from = origin;
            if (ThirdPerson != null && ThirdPerson.Visible)
                from = ThirdPerson.MuzzlePosition(hand, origin);
            else if (View != null)
                from = View.MuzzlePosition(hand, origin);

            BulletTracer.Spawn(from, end, Config, TracerMaterial);
        }

        // ------------------------------------------------------------------ ag

        /// <summary>
        /// Sunucu atisi kendi dunyasinda tekrar cozer. Client'in bildirdigi tek sey
        /// nereden nereye bakti — isabet ve hasar burada belirlenir.
        /// </summary>
        [Command]
        void CmdFire(Vector3 origin, Vector3 direction, bool leftHand)
        {
            if (Reloading) return;
            if (Health != null && Health.Dead) return;
            if ((leftHand ? AmmoLeft : AmmoRight) <= 0) return;

            if (leftHand) AmmoLeft--; else AmmoRight--;

            Vector3 end = origin + direction * Config.Range;
            Vector3 normal = -direction;

            RaycastHit hit;
            bool hitPlayer = false;
            if (TraceIgnoringSelf(origin, direction, out hit))
            {
                end = hit.point;
                normal = hit.normal;

                // Bir oyuncuya/kuklaya mi denk geldik — uzak client'lar duvar deligi
                // yerine kan izi cizsin diye bunu ayrica bildiriyoruz.
                var box = hit.collider.GetComponentInParent<PlayerHitbox>();
                hitPlayer = box != null && box.Target != null && !ReferenceEquals(box.Health, Health);

                ResolveHit(hit);
            }

            // Kurban NESNESI de gonderiliyor: uzak client'lar kani onun uzerine
            // yapistiracak. Sadece "bir oyuncuya vurdum" bilgisi yetmiyordu.
            var victimBox = hitPlayer ? hit.collider.GetComponentInParent<PlayerHitbox>() : null;
            var victim = victimBox != null ? victimBox.Health : null;
            RpcShotFired(origin, end, normal, leftHand, victim);
        }

        [Server]
        void ResolveHit(RaycastHit hit)
        {
            // 1) Oyuncuya mi denk geldi? (Kuklalara sunucu karismaz, onlar yerel.)
            var box = hit.collider.GetComponentInParent<PlayerHitbox>();
            if (box != null && box.Health != null && box.Health != Health)
            {
                box.Health.ServerTakeDamage(box.DamageFrom(Config), Health);
                return;
            }

            // 2) Kirilabilir bir seye mi? (mirage'daki camlar)
            var breakable = hit.collider.GetComponentInParent<MapBreakable>();
            if (breakable != null && breakable.ApplyDamage(Config.BodyDamage))
                RpcBreak(breakable.EntityIndex);
        }

        /// <summary>Ag yokken kullanilan surum — Rpc yollamaz, sadece yerel dunyaya uygular.</summary>
        void ResolveHitLocal(RaycastHit hit)
        {
            var breakable = hit.collider.GetComponentInParent<MapBreakable>();
            if (breakable != null) breakable.ApplyDamage(Config.BodyDamage);
        }

        /// <summary>Digerleri de atisi gorsun: iz, namlu parlamasi, animasyon.</summary>
        [ClientRpc(includeOwner = false)]
        void RpcShotFired(Vector3 origin, Vector3 end, Vector3 normal, bool leftHand,
                          PlayerHealth victim)
        {
            var hand = leftHand ? WeaponView.Hand.Left : WeaponView.Hand.Right;
            SpawnTracer(hand, origin, end);

            // Oyuncuya isabette duvar deligi degil KAN birakilir — aksi halde
            // vurulan kisinin uzerinde kursun deligi beliriyordu.
            if (victim != null)
            {
                SpawnBlood(end, normal, victim.transform);
                SpawnParticle(BloodParticle, end, normal, victim.transform);
            }
            else
            {
                SpawnDecal(end, normal);
                SpawnParticle(ImpactParticle, end, normal, null);
            }

            SpawnMuzzle(hand);

            // Karsi taraftaki oyuncunun silahi da oynasin: horoz, tetik, silindir.
            if (ThirdPerson != null) ThirdPerson.PlayFire(hand);

            // Birinci sahis gorunumu bu kopyada KAPALI bir hiyerarside; PlayFire
            // animatorde StartCoroutine cagirdigi icin kapali nesnede hata verir.
            if (View != null && View.gameObject.activeInHierarchy) View.PlayFire(hand);
        }

        /// <summary>
        /// Doldurma BASLADI — uzak client'lar animasyonu ayni mermi sayisiyla oynasin.
        /// Sayi sart: <see cref="RevolverAnimator"/> kismi doldurma yapiyor, yani
        /// 1 mermi atildiysa tek hazne degisiyor. <c>Reloading</c> SyncVar'i yalnizca
        /// "doluyor" der, KAC mermi dolduruldugunu tasimaz.
        /// </summary>
        [ClientRpc(includeOwner = false)]
        void RpcReloadStarted(int spentLeft, int spentRight)
        {
            if (ThirdPerson != null) ThirdPerson.PlayReload(spentLeft, spentRight);
        }

        /// <summary>Kursun deligi. Duvarda kalir, bir sure sonra silinir.</summary>
        void SpawnDecal(Vector3 point, Vector3 normal)
        {
            if (ImpactDecal == null) return;

            // Yuzeyin biraz onunde dursun, yoksa z-fighting ile titrer.
            var go = Instantiate(ImpactDecal,
                                 point + normal * 0.15f,
                                 Quaternion.LookRotation(-normal));
            Destroy(go, 20f);
        }

        /// <summary>
        /// Kan izi. Kursun deliginden AYRI bir prefab: delik duvara acilir, kan ise
        /// oyuncuya isabette birakilir ve daha buyuk/duzensiz olur.
        /// Rastgele donduruluyor ki ust uste gelen isabetler ayni desene benzemesin.
        /// </summary>
        void SpawnBlood(Vector3 point, Vector3 normal, Transform attachTo)
        {
            if (BloodDecal == null) return;

            var rot = Quaternion.LookRotation(-normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            var go = Instantiate(BloodDecal, point + normal * 0.2f, rot);
            go.transform.localScale *= Random.Range(0.8f, 1.35f);

            // VURULANIN UZERINE yapistir. Dunyada sabit birakmak, hedef iki adim
            // atinca kani havada asili birakiyordu; kukla devrilince de kan
            // kuklanin eski yerinde kaliyordu.
            // worldPositionStays: true — kan tam vurdugumuz noktada dogsun.
            if (attachTo != null) go.transform.SetParent(attachTo, true);

            Destroy(go, BloodDecalLifetime);
        }

        /// <summary>
        /// Parcacik efekti dogurur. <paramref name="attachTo"/> verilirse efekt
        /// hedefe baglanir, yani hareket eden oyuncunun uzerinde kalir.
        /// Prefab'lari <c>Tools > Bhop > Parcacik Efektlerini Kur</c> uretiyor.
        /// </summary>
        /// <summary>
        /// Namlu parlamasi. Efekt namlunun COCUGU olarak doguyor: silah geri
        /// tepip sallanirken alev onunla birlikte hareket etsin, havada asili
        /// kalmasin. Hangi namlu — birinci sahis mi ucuncu sahis mi — o anda
        /// hangisi gorunuyorsa o.
        /// </summary>
        void SpawnMuzzle(WeaponView.Hand hand)
        {
            if (MuzzleParticle == null) return;

            Transform muzzle = null;
            if (ThirdPerson != null && ThirdPerson.Visible)
                muzzle = hand == WeaponView.Hand.Left ? ThirdPerson.LeftMuzzle : ThirdPerson.RightMuzzle;
            if (muzzle == null && View != null && View.gameObject.activeInHierarchy)
                muzzle = View.MuzzleTransform(hand);
            if (muzzle == null) return;

            var go = Instantiate(MuzzleParticle, muzzle.position, muzzle.rotation, muzzle);
            go.transform.localScale = Vector3.one;

            float life = 1f;
            var ps = go.GetComponent<ParticleSystem>();
            if (ps != null) life = ps.main.duration + ps.main.startLifetime.constantMax;
            Destroy(go, life);
        }

        void SpawnParticle(GameObject prefab, Vector3 point, Vector3 normal, Transform attachTo)
        {
            if (prefab == null) return;

            var go = Instantiate(prefab, point, Quaternion.LookRotation(normal));
            if (attachTo != null) go.transform.SetParent(attachTo, true);

            float life = 3f;
            var ps = go.GetComponent<ParticleSystem>();
            if (ps != null) life = ps.main.duration + ps.main.startLifetime.constantMax;
            Destroy(go, life);
        }

        /// <summary>Kirilan nesneyi herkeste yok et.</summary>
        [ClientRpc]
        void RpcBreak(int entityIndex)
        {
            var all = Object.FindObjectsByType<MapBreakable>(FindObjectsInactive.Include,
                                                             FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].EntityIndex == entityIndex) all[i].Break();
        }

        // ------------------------------------------------------------------ doldurma

        void BeginReload()
        {
            if (Reloading || Ammo >= MagazineSize) return;

            // Her el KENDI eksigi kadar doldurulur. Sol elle 1 el ates ettiysen
            // sadece o tek hazne degisir, sag el hic acilmaz.
            int spentLeft = Mathf.Max(0, PerHand - AmmoLeft);
            int spentRight = Mathf.Max(0, PerHand - AmmoRight);
            if (!PartialReload) { spentLeft = PerHand; spentRight = PerHand; }
            if (spentLeft <= 0 && spentRight <= 0) return;

            _reloadEndTime = Time.time + PlayReloadAnimation(spentLeft, spentRight);

            // Sunucuya "doluyorum" demek yetmiyor: uzaktaki kopyanin animasyonu
            // KAC mermi doldurulacagini bilmek zorunda.
            if (Networked) CmdBeginReload(spentLeft, spentRight);
            else Reloading = true;

            Notify();
        }

        /// <summary>
        /// Iki elin doldurma animasyonunu baslatir ve BITIS suresini dondurur.
        /// Sure = iki elden UZUN olani; ikisi ayni anda dolduruluyor.
        ///
        /// WeaponView.PlayReload() her iki eli de tam doldurdugu icin animatorlere
        /// dogrudan gidiyoruz — mermi sayisi ancak boyle gecirilebiliyor.
        /// </summary>
        float PlayReloadAnimation(int spentLeft, int spentRight)
        {
            if (View == null) return FallbackReloadTime(Mathf.Max(spentLeft, spentRight));

            float time = 0f;
            bool played = false;

            if (View.LeftAnimator != null && spentLeft > 0)
            {
                View.LeftAnimator.PlayReload(spentLeft);
                time = Mathf.Max(time, View.LeftAnimator.ReloadTimeFor(spentLeft));
                played = true;
            }

            if (View.RightAnimator != null && spentRight > 0)
            {
                View.RightAnimator.PlayReload(spentRight);
                time = Mathf.Max(time, View.RightAnimator.ReloadTimeFor(spentRight));
                played = true;
            }

            if (played && time > 0.01f) return time;

            // Animator bagli degil: gorsel yok, sadece sureyi bekliyoruz.
            return FallbackReloadTime(Mathf.Max(spentLeft, spentRight));
        }

        /// <summary>Animator yokken kullanilan sure. Istenirse mermi sayisiyla olceklenir.</summary>
        float FallbackReloadTime(int spent)
        {
            float full = Config != null ? Config.ReloadTime : 2f;
            if (!ScaleFallbackReloadTime || PerHand <= 0) return full;

            return full * Mathf.Clamp01(spent / (float)PerHand);
        }

        void FinishReload()
        {
            if (Networked) { CmdReloadDone(); return; }

            AmmoLeft = PerHand;
            AmmoRight = PerHand;
            Reloading = false;
            Notify();
        }

        [Command] void CmdSetReloading(bool value) { Reloading = value; }

        [Command]
        void CmdBeginReload(int spentLeft, int spentRight)
        {
            Reloading = true;
            RpcReloadStarted(Mathf.Clamp(spentLeft, 0, PerHand),
                             Mathf.Clamp(spentRight, 0, PerHand));
        }

        [Command]
        void CmdReloadDone()
        {
            AmmoLeft = PerHand;
            AmmoRight = PerHand;
            Reloading = false;
        }

        void Notify()
        {
            if (AmmoChanged != null) AmmoChanged(Ammo, MagazineSize, Reloading);
        }
    }
}
