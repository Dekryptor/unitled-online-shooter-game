using UnityEngine;

namespace BhopGame.Movement
{
    /// <summary>
    /// MovementTick'in dunyayla tek temas noktasi. Donmeyen bir AABB'yi supurur.
    /// Gercek implementasyon PlayerHull; testler kendi sahte casterlarini verebilir.
    /// </summary>
    public interface IHullCaster
    {
        /// <summary>
        /// <paramref name="feet"/> konumundaki hull'u <paramref name="delta"/> kadar supurur.
        /// Carpisma varsa true doner ve <paramref name="hit"/> doldurulur.
        /// Cikis <paramref name="endFeet"/> her zaman gecerli (carpisma yoksa feet+delta).
        /// </summary>
        bool SweepHull(Vector3 feet, Vector3 halfExtents, Vector3 delta,
                       out Vector3 endFeet, out Vector3 hitNormal, out float fraction);

        /// <summary>Hull verilen konumda dunyayla ic ice mi?</summary>
        bool HullOverlaps(Vector3 feet, Vector3 halfExtents);

        /// <summary>Ic ice gecmeyi ComputePenetration ile cozer, duzeltilmis konumu doner.</summary>
        Vector3 Depenetrate(Vector3 feet, Vector3 halfExtents);
    }
}
