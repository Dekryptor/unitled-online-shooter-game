using UnityEngine;

namespace BhopGame.Movement
{
    /// <summary>
    /// Hull'un bir merdivene (func_ladder) degip degmedigini soyler.
    /// <see cref="MovementTick"/> dunyaya bu arayuz uzerinden sorar; testler null gecebilir.
    /// </summary>
    public interface ILadderProbe
    {
        /// <summary>
        /// Hull merdivene degiyorsa true doner ve <paramref name="normal"/>'i
        /// merdivenden oyuncuya dogru bakan yatay normal ile doldurur.
        /// </summary>
        bool TryGetLadder(Vector3 feet, Vector3 halfExtents, out Vector3 normal);
    }
}
