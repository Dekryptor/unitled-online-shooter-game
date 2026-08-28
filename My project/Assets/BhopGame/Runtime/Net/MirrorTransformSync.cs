using UnityEngine;
using Mirror;

namespace BhopGame.Net
{
    /// <summary>
    /// <see cref="IPlayerStateSync"/>'in Mirror implementasyonu.
    /// Oyunun geri kalani NetworkTransform'u bu sinif uzerinden gorur.
    ///
    /// Kurulum (spec §4.2): <c>syncDirection = ClientToServer</c> — sahibi olan client
    /// otoriterdir, prediction/reconciliation yoktur. Uzak oyuncular interpolation ile
    /// ~<see cref="InterpolationBuffer"/> kadar geriden oynatilir.
    /// </summary>
    [DisallowMultipleComponent]
    public class MirrorTransformSync : MonoBehaviour, IPlayerStateSync
    {
        [Header("Referanslar")]
        [Tooltip("Bos birakilirsa ayni GameObject'ten alinir.")]
        public NetworkTransformBase Transform;

        [Tooltip("Bos birakilirsa ayni GameObject'ten alinir.")]
        public NetworkIdentity Identity;

        [Header("Ayarlar")]
        [Tooltip("Saniyede kac durum paketi gonderilsin (spec: 30-60).")]
        [Range(10, 128)] public int SendRate = 60;

        [Tooltip("Uzak oyuncular yumusatilsin mi? Kapatmak titremeyi gorunur kilar (debug).")]
        public bool Interpolate = true;

        [Tooltip("Isinlanmalar Cmd/Rpc ile ayrica bildirilsin mi? " +
                 "Kapatilirsa uzak oyuncu haritanin bir ucundan digerine kayarak gider.")]
        public bool BroadcastTeleports = true;

        [Tooltip("Agdan GELEN bir isinlanmayi bu sure boyunca geri yayinlamayiz. " +
                 "Sunucunun rubber-band'i ile client'in yaniti arasinda ping-pong olmasin diye.")]
        public float EchoGuardSeconds = 0.3f;

        public bool HasAuthority { get { return Identity != null && Identity.isOwned; } }
        public int SendRateHz { get { return SendRate; } }

        public float InterpolationBuffer
        {
            get { return NetworkClient.active ? (float)NetworkClient.bufferTime : 0f; }
        }

        void Awake()
        {
            if (Transform == null) Transform = GetComponent<NetworkTransformBase>();
            if (Identity == null) Identity = GetComponent<NetworkIdentity>();
            Configure(SendRate, Interpolate);
        }

        public void Configure(int sendRateHz, bool interpolate)
        {
            SendRate = Mathf.Clamp(sendRateHz, 10, 128);
            Interpolate = interpolate;
            if (Transform == null) return;

            // Sahibi olan client otoriter — durum client'tan sunucuya akar.
            Transform.syncDirection = SyncDirection.ClientToServer;
            Transform.syncInterval = 1f / SendRate;

            Transform.syncPosition = true;
            Transform.syncScale = false;
            // Hull ASLA donmez (bakis kameranin isi) — rotasyon gondermek bosa bant.
            Transform.syncRotation = false;

            Transform.interpolatePosition = interpolate;
            Transform.interpolateRotation = interpolate;
        }

        public void BroadcastTeleport(Vector3 position)
        {
            if (!BroadcastTeleports || Transform == null) return;
            if (!NetworkClient.active || !HasAuthority) return;

            // Bu isinlanma bize agdan mi geldi? Oyleyse geri yollamak dongu yaratir.
            var bnt = Transform as BhopNetworkTransform;
            if (bnt != null &&
                NetworkTime.localTime - bnt.LastTeleportTime < EchoGuardSeconds &&
                (position - bnt.LastTeleportDestination).sqrMagnitude < 4f)
                return;

            // Cmd → sunucu → RpcTeleport: herkes snapshot tamponunu temizler,
            // yani arayi interpolate etmez.
            Transform.CmdTeleport(position);
        }

        public string Describe()
        {
            return string.Format(
                "{0} sync={1} rate={2}Hz interval={3:F4}s buffer={4:F0}ms authority={5} pos={6}",
                Transform != null ? Transform.GetType().Name : "YOK",
                Transform != null ? Transform.syncDirection.ToString() : "?",
                SendRate,
                Transform != null ? Transform.syncInterval : 0f,
                InterpolationBuffer * 1000f,
                HasAuthority,
                transform.position.ToString("F1"));
        }
    }
}
