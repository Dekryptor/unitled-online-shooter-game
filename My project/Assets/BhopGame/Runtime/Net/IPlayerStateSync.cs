using UnityEngine;

namespace BhopGame.Net
{
    /// <summary>
    /// Oyuncunun pozisyon/bakis replikasyonunu soyutlar.
    ///
    /// Spec §4.2: Faz 1'de Mirror'in <c>NetworkTransformUnreliable</c>'i kullaniliyor,
    /// ama oyunun geri kalani onu DOGRUDAN gormemeli — ileride kendi snapshot
    /// interpolation'imizla degistirebilelim diye her sey bu arayuzun arkasinda.
    /// Tek implementasyon: <see cref="MirrorTransformSync"/>.
    /// </summary>
    public interface IPlayerStateSync
    {
        /// <summary>Bu oyuncuyu bu makine mi suruyor? (sahibi olan client / host)</summary>
        bool HasAuthority { get; }

        /// <summary>Saniyede kac kez durum gonderiliyor.</summary>
        int SendRateHz { get; }

        /// <summary>Uzak oyuncularin geride oynatildigi tampon (saniye).</summary>
        float InterpolationBuffer { get; }

        /// <summary>
        /// Isinlanmayi diger makinelere "kesik" olarak bildirir.
        /// Bu cagrilmazsa uzak oyuncu iki nokta arasinda kayarak gider.
        /// </summary>
        void BroadcastTeleport(Vector3 position);

        /// <summary>Gonderim hizi ve interpolation'i calisma zamaninda ayarlar.</summary>
        void Configure(int sendRateHz, bool interpolate);

        /// <summary>Denetim ciktisi — test runner bunu yazdirir.</summary>
        string Describe();
    }
}
