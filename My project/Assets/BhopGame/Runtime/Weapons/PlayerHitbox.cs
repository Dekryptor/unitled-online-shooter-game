using UnityEngine;

namespace BhopGame.Weapons
{
    /// <summary>
    /// Bir collider'i "kafa" ya da "govde" olarak isaretler.
    ///
    /// Neden ayri bir bilesen? Raycast bize sadece bir Collider veriyor; oradan
    /// hangi oyuncunun neresine denk geldigini bilmenin tek guvenilir yolu bu.
    ///
    /// COMELME: hull 72 -> 54 kuculurken hitbox'lar da kuculmeli. Aksi halde
    /// comelen bir oyuncunun kafasi hala AYAKTA hizasinda (y=63) vurulabilir,
    /// yani rakip bos havaya atis edip kafadan vurmus olur. Olculdu: varsayilan
    /// oranla (54/72 = 0,75) comelmis kafa kutusunun tepesi tam 54 unit'e oturuyor.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public class PlayerHitbox : MonoBehaviour
    {
        public enum Zone { Body, Head }

        [Tooltip("Bu collider neresi?")]
        public Zone Region = Zone.Body;

        [Tooltip("Hasarin gidecegi can bileseni. Bos ise ust nesnelerde aranir.")]
        public PlayerHealth Health;

        [Tooltip("Oyuncu degil de bir antrenman kuklasiysa burasi dolar.")]
        public TargetDummy Dummy;

        [Header("Comelme")]
        [Tooltip("Comelince bu kutu da kuculsun mu. Kapatirsan kutu sabit kalir.")]
        public bool ShrinkOnDuck = true;

        [Tooltip("Ayaktaki boyut. (0,0,0) birakilirsa collider'in kendi degeri okunur.")]
        public Vector3 StandingSize;

        [Tooltip("Ayaktaki merkez. StandingSize bos ise collider'dan okunur.")]
        public Vector3 StandingCenter;

        [Tooltip("Comelmis boyut. (0,0,0) birakilirsa StandingSize'in Y'si " +
                 "DuckHeightRatio ile olceklenir.")]
        public Vector3 DuckedSize;

        [Tooltip("Comelmis merkez. DuckedSize bos ise StandingCenter'in Y'si ayni oranla olceklenir.")]
        public Vector3 DuckedCenter;

        [Tooltip("Comelmis hull yuksekligi / ayakta hull yuksekligi. Movement config'te " +
                 "54/72 = 0,75. Yalnizca DuckedSize bos birakildiginda kullanilir.")]
        public float DuckHeightRatio = 0.75f;

        BoxCollider _box;
        bool _ducked;

        /// <summary>Bu hitbox'in collider'i. Awake beklemeden de erisilebilir.</summary>
        public BoxCollider Box
        {
            get
            {
                if (_box == null) _box = GetComponent<BoxCollider>();
                return _box;
            }
        }

        /// <summary>Su an comelmis konumda mi.</summary>
        public bool Ducked { get { return _ducked; } }

        /// <summary>
        /// Hasarin gidecegi yer — oyuncu ya da kukla. Silah bu ikisini ayirt etmek
        /// zorunda kalmasin diye tek bir arayuz uzerinden veriliyor.
        /// </summary>
        public IDamageable Target
        {
            get
            {
                if (Health != null) return Health;
                return Dummy;
            }
        }

        void Awake()
        {
            if (Health == null) Health = GetComponentInParent<PlayerHealth>();
            if (Health == null && Dummy == null) Dummy = GetComponentInParent<TargetDummy>();

            CacheSizes();
        }

        /// <summary>
        /// Ayakta/comelmis olculeri hazirlar. Inspector'dan girilmis degerleri
        /// EZMEZ — yalnizca bos (Y &lt;= 0) olanlari doldurur.
        /// </summary>
        public void CacheSizes()
        {
            var box = Box;
            if (box == null) return;

            if (StandingSize.y <= 0f)
            {
                StandingSize = box.size;
                StandingCenter = box.center;
            }

            if (DuckedSize.y <= 0f)
            {
                float ratio = Mathf.Clamp(DuckHeightRatio, 0.05f, 1f);
                DuckedSize = new Vector3(StandingSize.x, StandingSize.y * ratio, StandingSize.z);
                DuckedCenter = new Vector3(StandingCenter.x, StandingCenter.y * ratio, StandingCenter.z);
            }
        }

        /// <summary>
        /// Kutuyu ayakta/comelmis olcusune getirir.
        /// <see cref="Net.NetworkPlayer"/> comelme SyncVar'i degisince bunu cagirmali.
        /// </summary>
        public void SetDucking(bool ducking)
        {
            if (!ShrinkOnDuck) return;

            CacheSizes();
            var box = Box;
            if (box == null) return;

            box.size = ducking ? DuckedSize : StandingSize;
            box.center = ducking ? DuckedCenter : StandingCenter;
            _ducked = ducking;
        }

        /// <summary>
        /// Bir oyuncunun ALTINDAKI tum hitbox'lari tek seferde comeltir/kaldirir.
        /// Kac tanesine dokundugunu dondurur — cagiran taraf sayiyi loglayabilsin diye
        /// ("yesil log kanit degildir").
        /// </summary>
        public static int ApplyDuckToHierarchy(GameObject root, bool ducking)
        {
            if (root == null) return 0;

            var boxes = root.GetComponentsInChildren<PlayerHitbox>(true);
            int touched = 0;
            for (int i = 0; i < boxes.Length; i++)
            {
                if (boxes[i] == null) continue;
                boxes[i].SetDucking(ducking);
                touched++;
            }
            return touched;
        }

        /// <summary>Bu bolgenin hasari.</summary>
        public float DamageFrom(WeaponConfig cfg)
        {
            if (cfg == null) return 0f;
            return Region == Zone.Head ? cfg.HeadDamage : cfg.BodyDamage;
        }
    }
}
