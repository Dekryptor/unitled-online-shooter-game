using UnityEngine;
using BhopGame.Maps;

namespace BhopGame.Player
{
    /// <summary>
    /// "E" ile kapi acma / dugmeye basma. Kameranin baktigi yone kisa bir isin
    /// gonderir; onunde kullanilabilir bir sey varsa HUD'a yazar ve E'de calistirir.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerInteractor : MonoBehaviour
    {
        [Tooltip("Ne kadar uzaktakine ulasabilir (unit). CS'te ~80.")]
        public float Reach = 80f;

        [Tooltip("Isinin carpacagi katmanlar.")]
        public LayerMask Mask = ~0;

        [Tooltip("Nereden bakiliyor. Bos ise cocuklardaki kamera kullanilir.")]
        public Camera Eye;

        /// <summary>Su an bakilan kullanilabilir nesne (yoksa null). HUD bunu gosterir.</summary>
        public IMapUsable Focus { get; private set; }

        /// <summary>HUD'da gosterilecek metin ("E — Kapi"), yoksa bos.</summary>
        public string Prompt
        {
            get { return Focus != null && Focus.CanUse ? "E — " + Focus.UseLabel : ""; }
        }

        void Awake()
        {
            if (Eye == null) Eye = GetComponentInChildren<Camera>(true);
        }

        /// <summary>PlayerController her karede cagirir.</summary>
        public void Tick(bool usePressed)
        {
            Focus = null;
            if (Eye == null) return;

            RaycastHit hit;
            if (!Physics.Raycast(Eye.transform.position, Eye.transform.forward, out hit,
                                 Reach, Mask, QueryTriggerInteraction.Ignore))
                return;

            Focus = hit.collider.GetComponentInParent<MapDoor>() as IMapUsable
                 ?? hit.collider.GetComponentInParent<MapButton>() as IMapUsable;

            if (usePressed && Focus != null && Focus.CanUse) Focus.Use();
        }
    }
}
