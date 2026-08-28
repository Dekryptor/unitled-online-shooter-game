using System.Collections.Generic;
using UnityEngine;

namespace BhopGame.Weapons
{
    /// <summary>
    /// Olum aninin gorseli: **kamera govdeden kopup yere savrulur, silahlar elden duser.**
    /// Dirilince ikisi de eski yerine doner.
    ///
    /// Eskiden olum yalnizca ekranin kosesinde "OLDUN" yazisiydi; kamera oyuncunun
    /// icinde donmus halde kaliyordu. Buradaki fikir CS'in olum kamerasi: bakis
    /// acisi bedenden ayrilir, fizige birakilir, oyuncu ne olduguna disaridan bakar.
    ///
    /// **Hicbir sey ag uzerinden gonderilmiyor.** Olay zaten replike olan
    /// <see cref="PlayerHealth.Dead"/> SyncVar'inin hook'undan geliyor, yani her
    /// makine kendi gorselini kendi uretiyor. Dusen silahlar da yereldir: onlar
    /// oyunun kurallarina degil, hisse ait. Ag trafigi = 0.
    ///
    /// Bilesen TEMEL <c>Player.prefab</c>'ta durur (gorsel/fiziksel her sey orada);
    /// <see cref="PlayerHealth"/>'i bulamazsa sessizce hicbir sey yapmaz.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerDeathEffects : MonoBehaviour
    {
        [Header("Referanslar (bos ise kendi uzerinden bulunur)")]
        [Tooltip("Kamera + AudioListener'in bulundugu cocuk. Olunce bu kopariliyor.")]
        public Transform CameraRoot;

        [Tooltip("Ucuncu sahis silah koku — dusen silahlarin kopyasi buradan alinir.")]
        public ThirdPersonWeapons ThirdPerson;

        [Tooltip("Birinci sahis silah gorunumu. Olunce gizlenir (silah artik yerde).")]
        public WeaponView FirstPerson;

        [Tooltip("Oyuncunun govdesi (kup). Olunce yere yatirilir. " +
                 "Sahibi kendi govdesini gormedigi icin bunu YALNIZCA digerleri gorur.")]
        public Transform Body;

        [Header("Govde devrilmesi")]
        [Tooltip("Olunce govde yere yatsin mi.")]
        public bool TipOverBody = true;

        [Tooltip("Devrilme suresi (sn). Kisa tutulunca 'kapandi' gibi, uzun tutulunca " +
                 "agir agir deviriliyor gibi durur.")]
        public float BodyFallDuration = 0.45f;

        [Tooltip("Devrilme acisi. 90 = tam yere yatar.")]
        public float BodyFallAngle = 90f;

        [Tooltip("Devrilirken govdenin ekseni etrafinda alacagi rastgele sapma (derece). " +
                 "0 verirsen herkes tipatip ayni yone devrilir.")]
        public float BodyFallYawJitter = 35f;

        [Header("Olunce hareket")]
        [Tooltip("Olunce oyuncu hareket edemesin. Girdi kapatilir; yercekimi ve " +
                 "surtunme calismaya devam eder, yani ceset dusup yerine oturur.")]
        public bool FreezeMovement = true;

        [Tooltip("Olum aninda hiz sifirlansin mi. Kapaliysa oyuncu oldugu andaki " +
                 "hiziyla kayarak devam eder.")]
        public bool FreezeVelocity = true;

        [Header("Kamera ragdoll")]
        [Tooltip("Olunce kamera fizige birakilsin mi.")]
        public bool RagdollCamera = true;

        [Tooltip("Kameranin carpisma kuresinin yaricapi (unit).")]
        public float CameraRadius = 6f;

        [Tooltip("Kameraya verilen ilk itme (unit/sn). Oyuncunun BAKTIGI yonun tersine, " +
                 "yani 'geriye devrilme' hissi.")]
        public float CameraLaunchSpeed = 190f;

        [Tooltip("Yukari bileseni — sadece geri degil, biraz da havalanip dussun.")]
        public float CameraLaunchUp = 120f;

        [Tooltip("Takla hizi (derece/sn). Kamerayi tamamen serbest birakmak mide " +
                 "bulandiriyor; bu deger sinirli tutuluyor.")]
        public float CameraSpin = 140f;

        [Tooltip("Kamera surtunmesi — yere degince yuvarlanmayi kessin.")]
        public float CameraDrag = 1.2f;
        public float CameraAngularDrag = 2.5f;

        [Header("Dusen silahlar")]
        [Tooltip("Olunce silahlar yere dussun mu.")]
        public bool DropWeapons = true;

        [Tooltip("Silahlara verilen atma hizi (unit/sn).")]
        public float WeaponThrowSpeed = 130f;

        [Tooltip("Silahlarin donme hizi (derece/sn).")]
        public float WeaponSpin = 320f;

        [Tooltip("Dusen silahin carpisma kutusunun yari boyutu (unit).")]
        public Vector3 WeaponColliderExtents = new Vector3(10f, 4f, 5f);

        // ------------------------------------------------------------------ durum

        PlayerHealth _health;

        /// <summary>Kameranin dinlenme pozu — Awake'te bir kez okunur, dirilince geri yazilir.</summary>
        Transform _cameraParent;
        Vector3 _cameraLocalPos;
        Quaternion _cameraLocalRot;
        bool _cameraCaptured;

        Rigidbody _cameraBody;
        SphereCollider _cameraCollider;

        /// <summary>Govdenin dinlenme pozu — Awake'te bir kez okunur.</summary>
        Quaternion _bodyRestRot;
        Vector3 _bodyRestPos;
        bool _bodyCaptured;

        bool _bodyFalling;
        float _fallT;
        Quaternion _fallFromRot, _fallToRot;
        Vector3 _fallFromPos, _fallToPos;
        Player.PlayerCamera _playerCamera;
        int _cameraLayer;

        readonly List<GameObject> _dropped = new List<GameObject>();

        bool _dead;

        Player.PlayerController _controller;
        bool _inputFrozen;

        void Awake()
        {
            if (CameraRoot == null)
            {
                var cam = GetComponentInChildren<Camera>(true);
                if (cam != null) CameraRoot = cam.transform;
            }
            if (ThirdPerson == null) ThirdPerson = GetComponentInChildren<ThirdPersonWeapons>(true);
            if (FirstPerson == null) FirstPerson = GetComponentInChildren<WeaponView>(true);

            if (Body == null)
            {
                var np = GetComponent<Net.NetworkPlayer>();
                if (np != null && np.Visual != null) Body = np.Visual.transform;
                if (Body == null)
                {
                    var t = transform.Find("Visual");
                    if (t != null) Body = t;
                }
            }

            CaptureCameraRest();
            CaptureBodyRest();

            _health = GetComponent<PlayerHealth>();
            _controller = GetComponent<Player.PlayerController>();
        }

        /// <summary>
        /// Kameranin dinlenme pozunu saklar. Awake'te yapiliyor: bu andan sonra
        /// <see cref="Player.PlayerCamera"/> her karede yeni bir yukseklik yaziyor
        /// (comelme, basamak yumusatma) ve olum aninda okunan deger "dinlenme" olmaz.
        /// </summary>
        void CaptureCameraRest()
        {
            if (_cameraCaptured || CameraRoot == null) return;
            _cameraCaptured = true;
            _cameraParent = CameraRoot.parent;
            _cameraLocalPos = CameraRoot.localPosition;
            _cameraLocalRot = CameraRoot.localRotation;
            _cameraLayer = CameraRoot.gameObject.layer;
        }

        void OnEnable()
        {
            if (_health == null) _health = GetComponent<PlayerHealth>();
            if (_health == null) return;

            _health.Died += OnDied;
            _health.Respawned += OnRespawned;
        }

        void OnDisable()
        {
            if (_health == null) return;
            _health.Died -= OnDied;
            _health.Respawned -= OnRespawned;
        }

        void OnDestroy() { ClearDropped(); }

        // ------------------------------------------------------------------ olum

        void OnDied()
        {
            if (_dead) return;
            _dead = true;

            if (FreezeMovement) FreezeInput();
            if (DropWeapons) SpawnDroppedWeapons();
            if (RagdollCamera) ReleaseCamera();
            if (TipOverBody) BeginBodyFall();
        }

        void OnRespawned()
        {
            if (!_dead) return;
            _dead = false;

            UnfreezeInput();
            ClearDropped();
            RestoreCamera();
            RestoreBody();
        }

        // ------------------------------------------------------------------ hareket kilidi

        /// <summary>
        /// Olen oyuncunun girdisini keser. <see cref="Player.PlayerController"/>
        /// zaten hem hareketi hem atesi hem de kullanmayi (E) ayni
        /// <c>AcceptInput</c> kapisinin arkasinda tutuyor — tek bayrak yetiyor.
        ///
        /// <c>AcceptInput</c> DEGIL ayri bir <c>Frozen</c> bayragi kullaniliyor:
        /// ESC menusu ve harita secimi de <c>AcceptInput</c>'i yaziyor, yani
        /// oluyken ESC acip kapatmak kilidi sessizce aciyordu.
        ///
        /// Hareket simulasyonu durdurulmuyor, sadece istek sifirlaniyor: yercekimi
        /// ve surtunme calismaya devam ediyor, yani ceset havadaysa duser, yerdeyse
        /// kayip durur. Simulasyonu tamamen kessek olen oyuncu havada asili kalirdi.
        /// </summary>
        void FreezeInput()
        {
            if (_inputFrozen) return;
            if (_controller == null) _controller = GetComponent<Player.PlayerController>();
            if (_controller == null) return;

            _controller.Frozen = true;
            _inputFrozen = true;

            if (FreezeVelocity && _controller.Movement != null)
            {
                _controller.Movement.StateRef.Velocity = Vector3.zero;
                _controller.Movement.StateRef.BaseVelocity = Vector3.zero;
            }
        }

        void UnfreezeInput()
        {
            if (!_inputFrozen) return;
            _inputFrozen = false;
            if (_controller != null) _controller.Frozen = false;
        }

        // ------------------------------------------------------------------ govde

        /// <summary>
        /// Govdeyi yere yatirir.
        ///
        /// Govde birim kupun hull boyutuna olceklenmis hali: konum (0, 36, 0),
        /// olcek (32, 72, 32) ve ayaklar kokte. Yani DIK duruyor.
        ///
        /// Yerel X ekseni etrafinda 90 derece cevirince uzun kenar (72) yatay
        /// hale geliyor ve kutunun yuksekligi eski DERINLIGI kadar kaliyor —
        /// yani <c>localScale.z</c>. Merkez de onun yarisina inmeli, yoksa govde
        /// yatarken zeminin icine gomuluyor ya da havada asili kaliyor.
        /// Sayi sabit yazilmiyor, olcekten turetiliyor: comelmis bir oyuncu
        /// olurse de dogru yukseklige oturuyor.
        ///
        /// Bunu **her client kendi** hesapliyor (olay replike SyncVar'dan geliyor),
        /// ag uzerinden bir sey gonderilmiyor. Sahibi kendi govdesini gizledigi
        /// icin devrilmeyi yalnizca KARSI taraf goruyor — istenen de buydu.
        /// </summary>
        void BeginBodyFall()
        {
            if (Body == null) return;
            CaptureBodyRest();

            float yaw = BodyFallYawJitter > 0f
                        ? Random.Range(-BodyFallYawJitter, BodyFallYawJitter)
                        : 0f;

            _fallFromRot = Body.localRotation;
            _fallFromPos = Body.localPosition;

            _fallToRot = _bodyRestRot * Quaternion.Euler(BodyFallAngle, yaw, 0f);

            Vector3 p = _bodyRestPos;
            p.y = Mathf.Abs(Body.localScale.z) * 0.5f;
            _fallToPos = p;

            _fallT = 0f;
            _bodyFalling = true;
        }

        void RestoreBody()
        {
            _bodyFalling = false;
            if (Body == null || !_bodyCaptured) return;

            Body.localRotation = _bodyRestRot;
            Body.localPosition = _bodyRestPos;
        }

        void CaptureBodyRest()
        {
            if (_bodyCaptured || Body == null) return;
            _bodyCaptured = true;
            _bodyRestRot = Body.localRotation;
            _bodyRestPos = Body.localPosition;
        }

        void Update()
        {
            if (!_bodyFalling || Body == null) return;

            _fallT += Time.deltaTime / Mathf.Max(0.01f, BodyFallDuration);
            float k = Mathf.Clamp01(_fallT);

            // Devrilme ivmelenerek baslar, yere carpinca durur: t^2 giris,
            // sonda hafif bir yumusama. Dogrusal lerp "asansorle iniyor" gibiydi.
            float e = k * k * (3f - 2f * k);
            e = Mathf.Lerp(k * k, e, 0.65f);

            Body.localRotation = Quaternion.Slerp(_fallFromRot, _fallToRot, e);
            Body.localPosition = Vector3.Lerp(_fallFromPos, _fallToPos, e);

            if (k >= 1f) _bodyFalling = false;
        }

        // ------------------------------------------------------------------ kamera

        /// <summary>
        /// Kamerayi govdeden koparir ve fizige birakir.
        ///
        /// Kamerayi oyuncunun ALTINDA birakip sadece Rigidbody eklemek ise yaramaz:
        /// oyuncu hull'u <see cref="Movement.SourcePlayerMovement"/> tarafindan her
        /// tick tasindigi icin kamera onunla birlikte suruklenir. Bu yuzden once
        /// <c>SetParent(null)</c>.
        /// </summary>
        void ReleaseCamera()
        {
            if (CameraRoot == null) return;
            CaptureCameraRest();

            Vector3 forward = CameraRoot.forward;
            CameraRoot.SetParent(null, true);

            // PlayerCamera'yi SUSTUR. O her LateUpdate'te kamerayi oyuncunun goz
            // hizasina yaziyor; sadece SetParent(null) demek yetmiyor, kamera
            // koparildigi halde govdeyi takip etmeye devam ediyor.
            // Olculdu: olumden sonra kameraPos hep govdePos + 64 kaldi.
            _playerCamera = CameraRoot.GetComponent<Player.PlayerCamera>();
            if (_playerCamera != null) _playerCamera.enabled = false;

            // Kamera oyuncunun hareket sweep'ine takilmasin: oyuncu katmani
            // movement tarafindan zaten yok sayiliyor.
            SetLayerRecursive(CameraRoot.gameObject, gameObject.layer);

            if (_cameraCollider == null)
            {
                _cameraCollider = CameraRoot.gameObject.AddComponent<SphereCollider>();
                _cameraCollider.radius = CameraRadius;
            }
            _cameraCollider.enabled = true;

            // Kamera KENDI govdemize carpmasin. Oyuncu hull'u 32x72x32 ve kamera
            // onun tam ortasinda doguyor; yok sayilmazsa fizik motoru kamerayi
            // aninda disari firlatiyor ve savrulma yonu tamamen rastgele oluyor.
            foreach (var own in GetComponentsInChildren<Collider>(true))
            {
                if (own == null || own == _cameraCollider) continue;
                Physics.IgnoreCollision(_cameraCollider, own, true);
            }

            if (_cameraBody == null)
            {
                _cameraBody = CameraRoot.gameObject.AddComponent<Rigidbody>();
                _cameraBody.useGravity = true;
                _cameraBody.interpolation = RigidbodyInterpolation.Interpolate;
                _cameraBody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }
            _cameraBody.isKinematic = false;
            _cameraBody.linearDamping = CameraDrag;
            _cameraBody.angularDamping = CameraAngularDrag;

            // Baktigin yonun TERSINE savrul: vurulup geriye devrilme hissi.
            Vector3 impulse = -forward * CameraLaunchSpeed + Vector3.up * CameraLaunchUp;
            _cameraBody.linearVelocity = impulse;

            // Takla ekseni rastgele ama sinirli — tamamen serbest birakmak
            // okunamayan bir goruntu uretiyor.
            _cameraBody.angularVelocity = Random.onUnitSphere * (CameraSpin * Mathf.Deg2Rad);

            // Birinci sahis silahlari kamerayla birlikte ucmasin: onlar artik yerde.
            if (FirstPerson != null) FirstPerson.gameObject.SetActive(false);
        }

        /// <summary>Kamerayi govdeye ve dinlenme pozuna geri koyar.</summary>
        void RestoreCamera()
        {
            if (CameraRoot == null) return;

            if (_cameraBody != null)
            {
                // Yok etmek yerine kinematik yapiyoruz: Destroy bir kare gecikiyor ve
                // o kare icinde SetParent yapilirsa fizik motoru kamerayi geri cekiyor.
                _cameraBody.linearVelocity = Vector3.zero;
                _cameraBody.angularVelocity = Vector3.zero;
                _cameraBody.isKinematic = true;
            }
            if (_cameraCollider != null) _cameraCollider.enabled = false;

            CameraRoot.SetParent(_cameraParent, false);
            CameraRoot.localPosition = _cameraLocalPos;
            CameraRoot.localRotation = _cameraLocalRot;
            CameraRoot.localScale = Vector3.one;
            SetLayerRecursive(CameraRoot.gameObject, _cameraLayer);

            if (_playerCamera != null) { _playerCamera.enabled = true; _playerCamera = null; }
            if (FirstPerson != null) FirstPerson.gameObject.SetActive(true);
        }

        // ------------------------------------------------------------------ silahlar

        /// <summary>
        /// Ucuncu sahis silahlarinin GORSEL kopyasini alip fizige birakir.
        ///
        /// Kopya alinmasinin sebebi: asil silahlar oyuncunun cocugu ve oyuncu
        /// dirilince yerinde durmali. Kopyadan <see cref="RevolverAnimator"/> ve
        /// diger davranislar sokuluyor — yerde duran bir silahin horozunu kurmasi
        /// gerekmiyor.
        ///
        /// Ucuncu sahis koku YEREL oyuncuda kapali olabilir; transformlarin dunya
        /// pozu yine de gecerlidir, bu yuzden kopya dogru yerde doguyor.
        /// </summary>
        void SpawnDroppedWeapons()
        {
            if (ThirdPerson == null) return;

            DropOne(ThirdPerson.LeftGun, -1f);
            DropOne(ThirdPerson.RightGun, 1f);
        }

        void DropOne(Transform gun, float sideSign)
        {
            if (gun == null) return;

            var copy = Instantiate(gun.gameObject, gun.position, gun.rotation);
            copy.name = "DusenSilah";
            copy.transform.localScale = gun.lossyScale;
            copy.SetActive(true);

            // Davranis bilesenlerini sok — yalnizca mesh kalsin.
            foreach (var mb in copy.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb);

            // Iskeletli mesh'i statik hale getirmeye calismiyoruz; SkinnedMeshRenderer
            // kendi kemikleriyle birlikte kopyalandigi icin oldugu gibi cizilir.
            var body = copy.AddComponent<Rigidbody>();
            body.useGravity = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            // Carpisma kutusu MODELIN kendi boyutundan turetiliyor, sabit bir sayidan
            // degil. Silah zinciri agir olcekli (pivot 56, model icinde 100'ler) —
            // yerel birimlerle yazilan bir kutu ya gorunmez ya da devasa olurdu.
            var box = copy.AddComponent<BoxCollider>();
            Bounds? world = null;
            foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
            {
                if (world == null) world = r.bounds;
                else { var b = world.Value; b.Encapsulate(r.bounds); world = b; }
            }
            if (world.HasValue)
            {
                box.center = copy.transform.InverseTransformPoint(world.Value.center);
                Vector3 s = copy.transform.lossyScale;
                box.size = new Vector3(
                    world.Value.size.x / Mathf.Max(0.0001f, Mathf.Abs(s.x)),
                    world.Value.size.y / Mathf.Max(0.0001f, Mathf.Abs(s.y)),
                    world.Value.size.z / Mathf.Max(0.0001f, Mathf.Abs(s.z)));
            }
            else
            {
                box.size = WeaponColliderExtents * 2f;
            }

            // Dusen silah oyuncunun HAREKET SWEEP'ine takilmamali.
            //
            // `Physics.IgnoreCollision` bunun icin YETMEZ: o yalnizca temas
            // cozumunu kapatir, `BoxCast`/`CheckBox` gibi SORGULARI etkilemez.
            // PlayerHull hareketi sweep ile cozdugu icin, oyuncunun tam dibinde
            // dogan silah kopyasi ona duvar gibi gorunuyordu.
            //
            // Olculdu: oyuncu olur olmaz kaymaya basliyor, zeminden gecip killY'nin
            // altina dusuyor, respawn guard onu spawn'a atiyor ve dongu ~0,45 sn'de
            // bir tekrarliyordu.
            //
            // Dogru cozum katman: oyuncu katmanini movement zaten yok sayiyor.
            SetLayerRecursive(copy, gameObject.layer);

            Vector3 outward = gun.right * sideSign + Vector3.up * 0.6f + gun.forward * 0.25f;
            body.linearVelocity = outward.normalized * WeaponThrowSpeed;
            body.angularVelocity = Random.onUnitSphere * (WeaponSpin * Mathf.Deg2Rad);

            _dropped.Add(copy);
        }

        static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            for (int i = 0; i < go.transform.childCount; i++)
                SetLayerRecursive(go.transform.GetChild(i).gameObject, layer);
        }

        void ClearDropped()
        {
            for (int i = 0; i < _dropped.Count; i++)
                if (_dropped[i] != null) Destroy(_dropped[i]);
            _dropped.Clear();
        }
    }
}
