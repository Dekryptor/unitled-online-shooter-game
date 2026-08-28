namespace BhopGame.Weapons
{
    /// <summary>
    /// Vurulabilen her sey. Oyuncular (<see cref="PlayerHealth"/>) ve antrenman
    /// kuklalari (<see cref="TargetDummy"/>) bunu uyguluyor.
    ///
    /// Neden arayuz? Silah "kime vurdum" diye dusunmek zorunda kalmasin diye.
    /// Yeni bir hedef turu (kirilabilir kutu, bot) eklemek istersen sadece bunu
    /// uygulaman yeterli, silah kodu degismez.
    /// </summary>
    public interface IDamageable
    {
        bool IsDead { get; }

        /// <summary>Hasar uygular. <paramref name="attacker"/> null olabilir.</summary>
        void TakeDamage(float amount, PlayerHealth attacker);
    }
}
