using UnityEngine;

namespace BhopGame.Movement
{
    /// <summary>
    /// Tek bir tick'e verilen oyuncu girdisi. Source'daki CUserCmd karsiligi.
    /// Ag uzerinden aynen tasinabilecek kadar sade tutuldu.
    /// </summary>
    [System.Serializable]
    public struct MoveInput
    {
        /// <summary>Ileri/geri ekseni, [-1, 1].</summary>
        public float Forward;

        /// <summary>Sag/sol ekseni, [-1, 1].</summary>
        public float Side;

        /// <summary>Kameranin yaw acisi (derece). Hull donmez, sadece wishDir bunu kullanir.</summary>
        public float Yaw;

        /// <summary>Kameranin pitch acisi (derece). Movement'i etkilemez, replikasyon icin tasinir.</summary>
        public float Pitch;

        public bool JumpHeld;
        public bool DuckHeld;

        public static MoveInput None => new MoveInput();

        /// <summary>Yaw'a gore duzlemsel ileri yonu (Unity'de yaw 0 = +Z).</summary>
        public Vector3 ForwardDir
        {
            get
            {
                float r = Yaw * Mathf.Deg2Rad;
                return new Vector3(Mathf.Sin(r), 0f, Mathf.Cos(r));
            }
        }

        /// <summary>Yaw'a gore duzlemsel sag yonu.</summary>
        public Vector3 RightDir
        {
            get
            {
                float r = Yaw * Mathf.Deg2Rad;
                return new Vector3(Mathf.Cos(r), 0f, -Mathf.Sin(r));
            }
        }
    }
}
