using UnityEngine;

namespace Until5AM.Combat
{
    /// <summary>
    /// Interface for any enemy, destructible prop, or practice target that can receive weapon damage.
    /// </summary>
    public interface IDamageable
    {
        bool IsAlive { get; }
        void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitNormal, Vector3 hitDirection);
    }
}
