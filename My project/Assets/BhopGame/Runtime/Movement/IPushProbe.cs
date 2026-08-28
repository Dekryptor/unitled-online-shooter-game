using UnityEngine;

namespace BhopGame.Movement
{
    /// <summary>
    /// trigger_push hacimlerini movement'a tanitir.
    ///
    /// Unity'nin OnTriggerStay'ine guvenmiyoruz: itme 128 Hz tick'in ICINDE, kare
    /// hizindan bagimsiz uygulanmali. Aksi halde 60 fps'te ve 300 fps'te farkli
    /// mesafe kat edilir ve harita ya gecilir ya gecilmez.
    /// </summary>
    public interface IPushProbe
    {
        /// <summary>
        /// Hull'un su an icinde bulundugu tum trigger_push'larin toplam itme hizi (u/s).
        /// Hicbiri yoksa <see cref="Vector3.zero"/>.
        /// </summary>
        Vector3 GetPushVelocity(Vector3 feet, Vector3 halfExtents);

        /// <summary>
        /// **Firlatma modu.** Hull'un icinde bulundugu ilk <c>Launch</c> modlu itme
        /// hacmini dondurur.
        ///
        /// <paramref name="impulse"/> hiza BIR KEZ eklenir ve UZERINDE KALIR — hacimden
        /// cikinca kesilmez. Konveyor gibi tasiyan <see cref="GetPushVelocity"/>'den
        /// farki tam olarak budur; kullanici "firlatmasi gerekiyor, alandan cikinca
        /// direkt eski hiza donmemeli" dedigi icin varsayilan mod bu.
        ///
        /// <paramref name="volumeId"/> ayni hacmin her tick tekrar tetiklenmesini
        /// engellemek icin kullanilir (bkz. <see cref="MoveState.LastLaunchId"/>).
        /// Hicbir hacim yoksa false doner.
        /// </summary>
        bool TryGetLaunch(Vector3 feet, Vector3 halfExtents, out Vector3 impulse, out int volumeId);
    }
}
