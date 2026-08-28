using UnityEngine;

namespace BhopGame.Weapons
{
    /// <summary>
    /// Revolver'in kemiklerini KODDAN surer. AnimationClip yerine kod tercih edildi
    /// cunku boylece her sure ve aci Inspector'dan degistirilebiliyor — animasyon
    /// programi acmaya gerek kalmiyor.
    ///
    /// Modeldeki kemikler (kullanicinin rig'i):
    ///   body, hammer, trigger, cylinderrelease, cylinderarm, cylinder,
    ///   breakaction, breakactionrelease, bullet1..bullet5
    ///
    /// Reload sirasi (SADE — kilit / hazneyi serbest birakma hareketi KALDIRILDI):
    ///   1. silah KIRILIR (breakaction)
    ///   2. namlu ASAGI cevrilir
    ///   3. SADECE atesle bosalmis hazneler dokulur
    ///   4. silah geri DUZ cevrilir
    ///   5. ayni sayida mermi tek tek TAKILIR
    ///   6. silah KAPANIR, silindir bir tur DONER
    ///   7. (istege bagli) silah elde doner
    ///
    /// Silindiri yana savurma animasyonu kaldirildi: kullanicinin acik istegi.
    /// cylinderrelease / cylinderclear kemiklerine artik hicbir hareket verilmiyor —
    /// yalnizca YERINDE tutuluyorlar. Silindirin cocugu olduklari icin hicbir sey
    /// yazilmazsa silindirle birlikte firil firil donerlerdi; "acayip donuyorlar"
    /// sikayetinin diger yarisi buydu.
    ///
    /// **Eksenler kemigin YEREL uzayindadir ve olculerek bulundu** — tahmin etme.
    /// Modeldeki kemikler Blender'dan geldigi icin dondurulmus durumda: ornegin
    /// 'cylinder' kemigi 90 derece donuk, bu yuzden silindirin gercek donme ekseni
    /// kemik yerelinde -Y. Yanlis eksen verilirse parca kendi etrafinda donmez,
    /// silahin etrafinda savrulur.
    /// </summary>
    [DisallowMultipleComponent]
    public class RevolverAnimator : MonoBehaviour
    {
        [Header("Kemikler (modelden surukle)")]
        public Transform Body;
        public Transform Hammer;
        public Transform Trigger;
        public Transform BreakAction;
        public Transform BreakActionRelease;
        public Transform CylinderArm;

        [Tooltip("Silindir uzerindeki kilit/mandal. ARTIK ANIMASYONU YOK — sadece " +
                 "silindir donerken yerinde SABIT tutulmasi icin gerekiyor.")]
        public Transform CylinderRelease;

        [Tooltip("Silindir uzerindeki ikinci parca. Bunun da animasyonu yok.")]
        public Transform CylinderClear;

        [Tooltip("bullet1..bullet5 — sirayla.")]
        public Transform[] Bullets = new Transform[5];

        [Tooltip("Namlu ucu. Mermilerin hazneden hangi yone cikacagi BURADAN hesaplaniyor: " +
                 "namludan silindire dogru olan yon = haznenin acik tarafi.\n" +
                 "Elle bir eksen yazmiyoruz cunku model dondurulmus geliyor ve yanlis " +
                 "eksen mermileri namludan disari firlatiyor.")]
        public Transform MuzzleReference;

        [Header("Ates animasyonu")]
        [Tooltip("Horozun geriye yatma acisi (derece). Gercek bir revolverde bu aci " +
                 "kucuktur; abartmak cizgi film gibi gosterir.")]
        public float HammerCockAngle = 26f;

        [Tooltip("Tetigin cekilme acisi (derece).")]
        public float TriggerPullAngle = 14f;

        [Tooltip("Ates animasyonunun suresi (sn). Uzun sure = agir mekanizma ve " +
                 "okunabilir bir silindir donusu.")]
        public float FireAnimTime = 0.42f;

        [Tooltip("Silindir donusunun ates animasyonunun ne kadarina yayilacagi (0-1). " +
                 "Kucuk deger donusu bir anda bitirir ve goz secemez.")]
        [Range(0.2f, 1f)] public float CylinderTurnSpan = 0.85f;

        [Tooltip("Silindiri tasiyan kilit/mandal (cylinderrelease) silindirin COCUGU " +
                 "oldugu icin onunla birlikte donuyor. Ters donus uygulanip yerinde " +
                 "SABIT tutulur — kendi animasyonu YOK.")]
        public bool KeepReleaseStill = true;

        [Tooltip("Her atista silindirin donme acisi (360 / hazne sayisi).")]
        public float CylinderStepAngle = 72f;

        [Tooltip("Silindirin KENDI donme ekseni — KEMIGIN yerel uzayinda.\n" +
                 "OLCULDU: mermi kemikleri (bullet1..5) dunya YZ duzleminde bir cember " +
                 "olusturuyor, yani silindirin ekseni dunya X'i. 'cylinder' kemigi 90 derece " +
                 "donuk oldugu icin bu, kemik yerelinde -Y'ye denk geliyor.\n" +
                 "Yanlis eksen verilirse silindir kendi etrafinda donmez, silahin " +
                 "etrafinda savrulur.")]
        public Vector3 CylinderAxis = Vector3.down;

        [Tooltip("Horozun donme ekseni (kemik yerelinde). OLCULDU: horoz silahin " +
                 "DUZLEMINDE hareket eder, ekseni silahin kalinlik yonu = kemik yerel Z.")]
        public Vector3 HammerAxis = Vector3.forward;

        [Tooltip("Tetigin donme ekseni (kemik yerelinde). Horozla ayni duzlem.")]
        public Vector3 TriggerAxis = Vector3.forward;

        [Header("Reload animasyonu — sureler (sn)")]
        [Tooltip("Silahin kirilip acilmasi. Agir bir mekanizma yavas acilir. " +
                 "Kac mermi doldurulursa doldurulsun bu sure SABITTIR.")]
        public float OpenTime = 0.5f;

        [Tooltip("TAM sarjor dokulurken gecen sure. Kismi doldurmada mermi basina " +
                 "EjectTime/hazne kadar surer — 1 mermi atildiysa 1 mermilik zaman.")]
        public float EjectTime = 0.6f;

        [Tooltip("TAM sarjor takilirken gecen sure. Kismi doldurmada mermi basina " +
                 "InsertTime/hazne kadar surer.")]
        public float InsertTime = 1.2f;

        [Tooltip("Kapanma + silindir turu. Mermi sayisindan bagimsiz, SABIT.")]
        public float CloseTime = 0.55f;

        [Tooltip("Silahin elde donmesi. 0 verirsen o adim tamamen atlanir.")]
        public float SpinTime = 0.45f;

        [Header("Reload animasyonu — miktarlar")]
        [Tooltip("Silahin kirilma acisi (derece).")]
        public float BreakOpenAngle = 45f;

        [Tooltip("Kirilma mentesesinin ekseni. Namlunun ONU ASAGI inmeli (yana degil), " +
                 "bu yuzden eksen namluya DIK olmali: modelin Z ekseni.")]
        public Vector3 BreakOpenAxis = Vector3.forward;

        [Tooltip("Kapanirken silindirin attigi tur (derece). 0 = hic donmesin.")]
        public float CloseTurnDegrees = 360f;

        [Tooltip("Mermilerin dusme mesafesi — KEMIGIN yerel olceginde.\n" +
                 "DIKKAT: kemik zincirinde olcek carpiliyor. Olculdu: 1 yerel birim " +
                 "yaklasik 635 dunya unit'i ediyor, yani 0,11 -> ~70 unit dusus. " +
                 "0,9 verildiginde mermiler 572 unit (14 metre) asagi ucuyordu.")]
        public float BulletDropDistance = 0.11f;

        [Tooltip("Merminin once hazneden DISARI siyrilma mesafesi (yerel olcek).")]
        public float BulletSlideOut = 0.02f;

        [Tooltip("Mermilerin yana dagilmasi — hepsi ayni cizgide dusunce oyuncak gibi duruyor.")]
        public float BulletScatter = 0.012f;

        [Header("Reload — silahi ters cevirme")]
        [Tooltip("Mermileri dokerken silahin namlusunu ASAGI cevirme acisi (derece).\n" +
                 "Boylece mermiler gercekten asagi dokuluyor gibi gorunuyor. " +
                 "Ters yone donuyorsa isareti degistir.")]
        public float MuzzleDownAngle = -95f;

        [Tooltip("Ters cevirmenin ekseni (Body kemiginin yerelinde). OLCULDU: silahin " +
                 "duzlemi XY, dolayisiyla cevirme ekseni Z.")]
        public Vector3 TiltAxis = Vector3.forward;

        [Tooltip("Silahi asagi cevirme ve geri kaldirma suresi (sn).")]
        public float TiltTime = 0.3f;

        [Tooltip("Elde kac tur donsun. 2 tur cizgi film gibi duruyordu; 1 tur agir ve " +
                 "kontrollu bir cevirme gibi okunuyor. 0 = hic donme.")]
        public float SpinTurns = 1f;

        [Tooltip("Elde donme ekseni. Silahin duzlemi XY oldugu icin parmakta cevirir gibi " +
                 "donmesi Z ekseni etrafindadir.")]
        public Vector3 SpinAxis = Vector3.forward;

        // Baslangic (rest) pozlari — animasyon hep buraya geri doner.
        struct Pose { public Vector3 pos; public Quaternion rot; }
        Pose _bodyRest, _hammerRest, _triggerRest, _breakRest, _cylRest;
        Pose _releaseRest, _clearRest;
        Pose[] _bulletRest;
        bool _captured;

        float _cylinderAngle;

        // Siradaki (ates edilecek) hazne. Her atista bir ilerler; bosalan hazneleri
        // bundan geriye sayarak buluyoruz, boylece reload SADECE onlara dokunuyor.
        int _chamberIndex;

        /// <summary>Modeldeki hazne sayisi (bullet1..bulletN).</summary>
        public int ChamberCount { get { return Bullets != null ? Bullets.Length : 0; } }

        /// <summary>Elde donme adimi gercekten oynayacak mi — sure hesabi buna bagli.</summary>
        float SpinDuration
        {
            get { return (SpinTime > 0.01f && SpinTurns > 0.01f) ? SpinTime : 0f; }
        }

        /// <summary>
        /// <paramref name="spentCount"/> mermilik doldurmanin suresi.
        /// Formul: SABIT (acilma + iki cevirme + kapanma + spin) + mermi basina sure.
        /// Yani 1 mermi doldurmak, 5 mermi doldurmaktan gercekten kisa surer.
        /// </summary>
        public float ReloadTimeFor(int spentCount)
        {
            int n = ChamberCount;
            if (n <= 0) return 0f;

            int c = Mathf.Clamp(spentCount, 0, n);
            if (c <= 0) return 0f;

            float perBullet = (EjectTime + InsertTime) / n;
            return OpenTime + TiltTime * 2f + CloseTime + SpinDuration + perBullet * c;
        }

        /// <summary>Tam sarjor doldurmanin suresi — WeaponView bunu okuyor.</summary>
        public float TotalReloadTime
        {
            get { return ReloadTimeFor(ChamberCount); }
        }

        void Awake()
        {
            CaptureRest();
        }

        void CaptureRest()
        {
            if (_captured) return;
            _captured = true;

            _bodyRest = Snap(Body);
            _hammerRest = Snap(Hammer);
            _triggerRest = Snap(Trigger);
            _breakRest = Snap(BreakAction);
            _cylRest = Snap(CylinderArm);
            _releaseRest = Snap(CylinderRelease);
            _clearRest = Snap(CylinderClear);

            _bulletRest = new Pose[ChamberCount];
            for (int i = 0; i < _bulletRest.Length; i++) _bulletRest[i] = Snap(Bullets[i]);
        }

        static Pose Snap(Transform t)
        {
            if (t == null) return new Pose { pos = Vector3.zero, rot = Quaternion.identity };
            return new Pose { pos = t.localPosition, rot = t.localRotation };
        }

        // ------------------------------------------------------------------ ates

        /// <summary>Bir atislik animasyon: horoz geri-ileri, tetik cekilir, silindir bir hane doner.</summary>
        public void PlayFire()
        {
            CaptureRest();
            StopAllCoroutines();

            // Bu hazne bosaldi, sira bir sonrakine gecti.
            if (ChamberCount > 0) _chamberIndex = (_chamberIndex + 1) % ChamberCount;

            StartCoroutine(FireRoutine());
        }

        System.Collections.IEnumerator FireRoutine()
        {
            float t = 0f;
            _cylinderAngle += CylinderStepAngle;

            while (t < FireAnimTime)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / FireAnimTime);

                // Horoz: YAVAS yavas kurulur (animasyonun %60'i), bir an kurulu kalir,
                // sonra tek hamlede carpar. Gozle takip edilebilsin diye genis yayildi.
                float hammer;
                if (k < 0.60f) hammer = EaseOut(k / 0.60f);          // kurulma
                else if (k < 0.70f) hammer = 1f;                     // kurulu bekleme
                else hammer = 1f - EaseIn((k - 0.70f) / 0.15f);      // carparak duser
                Rotate(Hammer, _hammerRest, HammerAxis, HammerCockAngle * Mathf.Clamp01(hammer));

                // Tetik: cekilir ve AGIR agir geri gelir.
                float trig = k < 0.3f ? EaseOut(k / 0.3f)
                                      : 1f - EaseOut(Mathf.Clamp01((k - 0.3f) / 0.7f));
                Rotate(Trigger, _triggerRest, TriggerAxis, TriggerPullAngle * trig);

                // Silindir: animasyonun buyuk kismina YAYILARAK bir hane ilerler.
                // Bir anda bitince goz hangi haznenin geldigini secemiyordu.
                float cyl = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k / CylinderTurnSpan));
                SetCylinder(_cylinderAngle - CylinderStepAngle * (1f - cyl));

                yield return null;
            }

            Rotate(Hammer, _hammerRest, HammerAxis, 0f);
            Rotate(Trigger, _triggerRest, TriggerAxis, 0f);
        }

        // ------------------------------------------------------------------ reload

        /// <summary>Tam doldurma — butun hazneler yenilenir.</summary>
        public void PlayReload()
        {
            PlayReload(ChamberCount);
        }

        /// <summary>
        /// KISMI doldurma: sadece <paramref name="spentCount"/> tane bosalmis hazne
        /// dokulur ve yeniden doldurulur. Dolu hazneler hic kipirdamaz.
        /// 1 el ates edildiyse tek bir mermi degisir.
        /// </summary>
        public void PlayReload(int spentCount)
        {
            CaptureRest();

            int c = Mathf.Clamp(spentCount, 0, ChamberCount);
            if (c <= 0) return;

            StopAllCoroutines();
            StartCoroutine(ReloadRoutine(c));
        }

        /// <summary>
        /// Bosalmis haznelerin indeksleri: siradaki hazneden GERIYE dogru sayilir,
        /// cunku hazneler sirayla ateslenir. Boylece "en son atilan N hazne" bulunur.
        /// </summary>
        int[] SpentChambers(int count)
        {
            int n = ChamberCount;
            var list = new int[count];
            for (int i = 0; i < count; i++)
                list[i] = ((_chamberIndex - 1 - i) % n + n) % n;
            return list;
        }

        System.Collections.IEnumerator ReloadRoutine(int count)
        {
            int[] spent = SpentChambers(count);

            // Mermi basina sure — Eject/InsertTime TAM sarjor icin verilmis degerler.
            float perEject = EjectTime / Mathf.Max(1, ChamberCount);
            float perInsert = InsertTime / Mathf.Max(1, ChamberCount);
            float ejectSpan = perEject * count;
            float insertSpan = perInsert * count;

            // 1) Silah kirilir: namlunun ONU ASAGI iner. Silindiri yana savurma
            //    hareketi burada YOK — kullanicinin istegiyle kaldirildi.
            yield return Phase(OpenTime, k =>
            {
                float e = Mathf.SmoothStep(0f, 1f, k);
                Rotate(BreakActionRelease, Snap(BreakActionRelease), BreakOpenAxis, -12f * e);
                Rotate(BreakAction, _breakRest, BreakOpenAxis, BreakOpenAngle * e);
            });

            // 2) Silahin namlusu ASAGI cevrilir — mermiler yercekimiyle dokulsun diye.
            yield return Phase(TiltTime, k =>
                Rotate(Body, _bodyRest, TiltAxis, MuzzleDownAngle * Mathf.SmoothStep(0f, 1f, k)));

            // 3) SADECE bosalmis hazneler dokulur; dolu olanlara hic dokunulmaz.
            //
            // Onemli: dusme yonu sabit bir YEREL eksen DEGIL, her karede dunya
            // asagisindan hesaplaniyor. Sabit eksen kullanildiginda silah ters
            // cevrildigi icin mermiler YUKARI dusuyordu.
            yield return Phase(ejectSpan, k =>
            {
                for (int j = 0; j < spent.Length; j++)
                {
                    int i = spent[j];
                    if (Bullets[i] == null) continue;

                    var parent = Bullets[i].parent;
                    if (parent == null) continue;

                    // Iki yon de DUNYADAN hesaplanip merminin uzayina cevriliyor:
                    //   out_ = haznenin acik tarafi (namlunun TERSI)
                    //   down = gercek yercekimi
                    Vector3 down = parent.InverseTransformDirection(Vector3.down).normalized;
                    Vector3 out_ = parent.InverseTransformDirection(WorldEjectDirection()).normalized;

                    // Her mermi biraz gecikmeli cikiyor — hepsi ayni anda dusunce kotu duruyor.
                    float delay = j * perEject * 0.5f;
                    float span = Mathf.Max(0.01f, ejectSpan - delay);
                    float local = Mathf.Clamp01((k * ejectSpan - delay) / span);
                    if (local <= 0f) { SetVisible(Bullets[i], true); continue; }

                    // Once kisa bir siyrilma, sonra yercekimi (t^2 ile hizlanan dusus).
                    float slide = Mathf.Min(1f, local / 0.3f);
                    float fall = local * local;

                    // Kucuk bir yana dagilma — mermiler tek cizgide inmesin.
                    float scatter = ((j % 2 == 0) ? 1f : -1f) * BulletScatter * local;

                    Bullets[i].localPosition = _bulletRest[i].pos
                                             + out_ * (BulletSlideOut * slide)
                                             + down * (BulletDropDistance * fall)
                                             + Vector3.right * scatter;

                    SetVisible(Bullets[i], local < 0.9f);
                }
            });

            // 4) Silah tekrar duz cevrilir.
            yield return Phase(TiltTime, k =>
                Rotate(Body, _bodyRest, TiltAxis, MuzzleDownAngle * (1f - Mathf.SmoothStep(0f, 1f, k))));

            // 5) Bosalan hazneler tek tek yeniden SURULUR. Yukaridan gelip yerine
            //    oturuyorlar; hizlari sona dogru yavasliyor (agir bir mermi sekmez).
            yield return Phase(insertSpan, k =>
            {
                float perBullet = 1f / Mathf.Max(1, spent.Length);
                for (int j = 0; j < spent.Length; j++)
                {
                    int i = spent[j];
                    if (Bullets[i] == null) continue;

                    float local = Mathf.Clamp01((k - j * perBullet) / perBullet);
                    SetVisible(Bullets[i], local > 0f);

                    // Mermi haznenin ACIK tarafindan gelip yerine oturur — namludan degil.
                    var parent = Bullets[i].parent;
                    Vector3 inFrom = parent != null
                        ? parent.InverseTransformDirection(WorldEjectDirection()).normalized
                        : Vector3.up;

                    float ease = 1f - (1f - local) * (1f - local);    // sona dogru yavaslar
                    Bullets[i].localPosition = _bulletRest[i].pos
                                             + inFrom * (BulletSlideOut * 3f * (1f - ease));
                }
            });

            // 6) Silah kapanir ve silindir kendi ekseninde bir tur doner.
            yield return Phase(CloseTime, k =>
            {
                float e = Mathf.SmoothStep(0f, 1f, k);
                Rotate(BreakAction, _breakRest, BreakOpenAxis, BreakOpenAngle * (1f - e));
                Rotate(BreakActionRelease, Snap(BreakActionRelease), BreakOpenAxis, 0f);
                SetCylinder(_cylinderAngle + CloseTurnDegrees * e);
            });
            _cylinderAngle += CloseTurnDegrees;

            // 7) Silah elde doner. Basta hizlanip sonda AGIR agir durur — sabit hizla
            //    donmek oyuncak gibi gorunuyordu.
            if (SpinDuration > 0f)
            {
                yield return Phase(SpinDuration, k =>
                {
                    float e = k < 0.25f ? EaseIn(k / 0.25f) * 0.25f
                                        : 0.25f + EaseOut((k - 0.25f) / 0.75f) * 0.75f;
                    Rotate(Body, _bodyRest, SpinAxis, 360f * SpinTurns * e);
                });
            }
            Rotate(Body, _bodyRest, SpinAxis, 0f);

            // Dokundugumuz mermiler yerli yerine. Dolu hazneler zaten hic oynamadi.
            for (int j = 0; j < spent.Length; j++)
            {
                int i = spent[j];
                if (Bullets[i] == null) continue;
                Bullets[i].localPosition = _bulletRest[i].pos;
                SetVisible(Bullets[i], true);
            }

            // Silindir yeniden dolu: sira, en son doldurulan hazneye doner.
            _chamberIndex = spent[spent.Length - 1];
        }

        System.Collections.IEnumerator Phase(float duration, System.Action<float> step)
        {
            if (duration <= 0f) { step(1f); yield break; }

            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                step(Mathf.Clamp01(t / duration));
                yield return null;
            }
            step(1f);
        }

        // ------------------------------------------------------------------ yardimcilar

        /// <summary>
        /// Merminin hazneden CIKIS yonu, dunya uzayinda.
        /// Namludan silindire dogru bakan yon = haznenin acik tarafi, yani mermi
        /// oradan geri cikar. Sabit bir yerel eksen kullanmak hataliydi: model
        /// dondurulmus oldugu icin mermiler namludan disari cikip silahin icinden
        /// geri geciyordu.
        /// </summary>
        Vector3 WorldEjectDirection()
        {
            if (MuzzleReference != null && CylinderArm != null)
            {
                Vector3 d = CylinderArm.position - MuzzleReference.position;
                if (d.sqrMagnitude > 1e-8f) return d.normalized;
            }

            // Yedek: namlu referansi yoksa silahin GERISI.
            return -transform.forward;
        }

        /// <summary>Basta hizli, sonda yavas — agir bir parcanin durmasi gibi.</summary>
        static float EaseOut(float t)
        {
            t = Mathf.Clamp01(t);
            return 1f - (1f - t) * (1f - t);
        }

        /// <summary>Basta yavas, sonda hizli — yercekimi / yaya birakilan parca gibi.</summary>
        static float EaseIn(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t;
        }

        static void Rotate(Transform t, Pose rest, Vector3 axis, float degrees)
        {
            if (t == null) return;
            t.localRotation = rest.rot * Quaternion.AngleAxis(degrees, axis);
        }

        /// <summary>
        /// Silindiri KENDI ekseninde dondurur ve uzerindeki kilit/mandal parcalarini
        /// yerinde sabit tutar.
        ///
        /// cylinderrelease ve cylinderclear, cylinder kemiginin COCUGU. Silindir donunce
        /// onlar da doner ve mandal silahin etrafinda firil firil doner gibi gorunur.
        /// Bir cocugu, donen bir ebeveyne ragmen sabit tutmanin yolu: cocugun yerel
        /// donusune ebeveyne uygulanan donusun TERSINI yazmak. Bunun disinda o
        /// kemiklere HICBIR animasyon uygulanmiyor.
        /// </summary>
        void SetCylinder(float degrees)
        {
            if (CylinderArm == null) return;

            var turn = Quaternion.AngleAxis(degrees, CylinderAxis);
            CylinderArm.localRotation = _cylRest.rot * turn;

            if (!KeepReleaseStill) return;

            var inverse = Quaternion.Inverse(turn);
            if (CylinderRelease != null) CylinderRelease.localRotation = inverse * _releaseRest.rot;
            if (CylinderClear != null) CylinderClear.localRotation = inverse * _clearRest.rot;
        }

        static void SetVisible(Transform t, bool on)
        {
            if (t == null) return;
            var r = t.GetComponent<Renderer>();
            if (r != null) r.enabled = on;
        }
    }
}
