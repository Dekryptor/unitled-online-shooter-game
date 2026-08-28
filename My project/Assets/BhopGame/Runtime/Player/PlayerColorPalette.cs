using UnityEngine;

namespace BhopGame.Player
{
    /// <summary>
    /// Oyuncularin birbirinden ayirt edilmesini saglayan renk paleti.
    /// Sunucu her oyuncuya bir index verir, index SyncVar ile tasinir —
    /// yani rengi herkes ayni gorur.
    ///
    /// Renkler bilerek doygun ve birbirinden uzak tonlarda: bhop haritalarinda
    /// oyuncular saniyede 1000+ unit gidiyor, ayirt etme bir bakista olmali.
    /// </summary>
    [CreateAssetMenu(fileName = "PlayerColors", menuName = "Bhop/Player Color Palette", order = 14)]
    public class PlayerColorPalette : ScriptableObject
    {
        [Tooltip("Sirayla dagitilir; oyuncu sayisi paleti asarsa basa doner.")]
        public Color[] Colors =
        {
            new Color(0.95f, 0.26f, 0.21f),   // kirmizi
            new Color(0.13f, 0.59f, 0.95f),   // mavi
            new Color(0.30f, 0.85f, 0.39f),   // yesil
            new Color(1.00f, 0.76f, 0.03f),   // sari
            new Color(0.61f, 0.15f, 0.69f),   // mor
            new Color(1.00f, 0.44f, 0.00f),   // turuncu
            new Color(0.00f, 0.84f, 0.83f),   // turkuaz
            new Color(0.96f, 0.45f, 0.71f),   // pembe
        };

        public int Count { get { return Colors != null ? Colors.Length : 0; } }

        public Color Get(int index)
        {
            if (Colors == null || Colors.Length == 0) return Color.white;
            if (index < 0) index = 0;
            return Colors[index % Colors.Length];
        }

        /// <summary>Palet doluysa basa doner — renk cakismasi kabul, oyuncu sayisi zaten az.</summary>
        public int Wrap(int index)
        {
            if (Colors == null || Colors.Length == 0) return 0;
            if (index < 0) index = 0;
            return index % Colors.Length;
        }
    }
}
