using UnityEngine;

namespace BhopGame.Movement
{
    /// <summary>
    /// Movement simulasyonunun tum degisken durumu. MonoBehaviour'dan bagimsiz —
    /// headless test runner ve ilerideki server dogrulamasi ayni struct'i simule eder.
    /// </summary>
    [System.Serializable]
    public struct MoveState
    {
        /// <summary>Hull'un TABAN merkezi (Source origin'i gibi: ayaklarin oldugu nokta).</summary>
        public Vector3 Position;

        public Vector3 Velocity;

        public bool Grounded;
        public bool Ducking;

        /// <summary>Bu tick'te ziplandi mi? Friction'i atlamak icin kullanilir.</summary>
        public bool JumpedThisTick;

        /// <summary>Son zemin temasinin normali. Havadayken Vector3.up.</summary>
        public Vector3 GroundNormal;

        /// <summary>Source m_surfaceFriction: normalde 1, dik yuzeyde havadayken 0.25.</summary>
        public float SurfaceFriction;

        /// <summary>Son tick'te TryPlayerMove kac carpisma cozdu (debug/dogrulama).</summary>
        public int LastBumpCount;

        /// <summary>Space bir onceki tick'te de basili miydi? AutoHop kapaliyken gerekli.</summary>
        public bool JumpWasHeld;

        /// <summary>Bu tick merdivende miyiz? (yercekimi ve friction uygulanmaz)</summary>
        public bool OnLadder;

        /// <summary>Merdivenden oyuncuya dogru bakan yatay normal.</summary>
        public Vector3 LadderNormal;

        /// <summary>
        /// GoldSrc basevelocity: trigger_push'un tasima hizi. Hareket icin hiza EKLENIR,
        /// hareketten sonra geri CIKARILIR — yani hacimden cikinca uzerinde kalmaz.
        /// Debug/HUD icin state'te tutuluyor.
        /// </summary>
        public Vector3 BaseVelocity;

        /// <summary>Bu tick bir trigger_push icinde miyiz?</summary>
        public bool Pushed;

        /// <summary>
        /// En son firlatan (Launch modlu) itme hacminin kimligi. Ayni hacim icinde
        /// her tick yeniden firlatilmayi engeller — aksi halde hacimde gecirilen
        /// her 7,8 ms'de bir impuls eklenip oyuncu haritadan cikardi.
        /// 0 = hicbiri.
        /// </summary>
        public int LastLaunchId;

        /// <summary>Firlatmanin tekrar tetiklenebilmesi icin kalan sure (sn).</summary>
        public float LaunchCooldown;

        /// <summary>Bu tick'te firlatildiysa true — test ve HUD icin.</summary>
        public bool LaunchedThisTick;

        /// <summary>
        /// Bu tick'te ayaklarin ZEMINDE KALARAK anlik degisen yuksekligi (basamak / rampa).
        /// StepMove 18 unit'i tek tick'te uygular; kamera bunu dogrudan izlerse merdiven
        /// cikisi "isinlaniyor" gibi gorunur. <c>PlayerCamera</c> bu sayiyi alip goz
        /// yuksekligini geriden takip ettirir.
        /// </summary>
        public float LastStepChange;

        public float HorizontalSpeed
        {
            get { return new Vector2(Velocity.x, Velocity.z).magnitude; }
        }

        public static MoveState Spawn(Vector3 position)
        {
            return new MoveState
            {
                Position = position,
                Velocity = Vector3.zero,
                Grounded = false,
                Ducking = false,
                GroundNormal = Vector3.up,
                SurfaceFriction = 1f,
            };
        }
    }
}
