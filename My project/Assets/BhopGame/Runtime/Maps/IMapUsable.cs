namespace BhopGame.Maps
{
    /// <summary>
    /// "E" ile kullanilabilen harita nesnesi (kapi, dugme).
    /// <see cref="BhopGame.Player.PlayerInteractor"/> onune bakip bunu arar.
    /// </summary>
    public interface IMapUsable
    {
        /// <summary>HUD'da gosterilecek kisa metin ("Kapi", "Dugme").</summary>
        string UseLabel { get; }

        /// <summary>Su an kullanilabilir mi? (hareket halindeki kapi degildir)</summary>
        bool CanUse { get; }

        /// <summary>E'ye basildi.</summary>
        void Use();
    }
}
