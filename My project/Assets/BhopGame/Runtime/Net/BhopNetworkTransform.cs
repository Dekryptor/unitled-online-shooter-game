using UnityEngine;
using Mirror;

namespace BhopGame.Net
{
    /// <summary>
    /// Mirror'in <see cref="NetworkTransformUnreliable"/>'inin bhop'a uyarlanmis hali.
    ///
    /// Tek fark, ama kritik: Mirror'in <c>RpcTeleport</c>'u isinlanmayi SAHIBINE de geri
    /// yollar (Mirror'in kendi kaynagindaki TODO da bunu isaret ediyor). Sahibi o arada
    /// hareket etmis oldugu icin echo onu geri ceker; geri cekilme "disaridan tasindi"
    /// sayilip yeniden isinlanma olarak yayinlanir ve oyuncu saniyede onlarca kez
    /// spawn'a firlayan sonsuz bir donguye girer. Sahibinde echo'yu uygulamiyoruz —
    /// zaten dogru yerdeyiz, sadece interpolation tamponunu temizlemek yeterli.
    /// </summary>
    [AddComponentMenu("Bhop/Bhop Network Transform")]
    public class BhopNetworkTransform : NetworkTransformUnreliable
    {
        /// <summary>Son uygulanan/gorulen isinlanmanin zamani (NetworkTime.localTime).</summary>
        public double LastTeleportTime { get; private set; }

        /// <summary>Son isinlanmanin hedefi.</summary>
        public Vector3 LastTeleportDestination { get; private set; }

        protected override void OnTeleport(Vector3 destination)
        {
            LastTeleportTime = NetworkTime.localTime;
            LastTeleportDestination = destination;

            if (IsClientWithAuthority) { ResetState(); return; }
            base.OnTeleport(destination);
        }

        protected override void OnTeleport(Vector3 destination, Quaternion rotation)
        {
            LastTeleportTime = NetworkTime.localTime;
            LastTeleportDestination = destination;

            if (IsClientWithAuthority) { ResetState(); return; }
            base.OnTeleport(destination, rotation);
        }
    }
}
