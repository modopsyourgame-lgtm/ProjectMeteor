using UnityEngine;

namespace ProjectMeteor
{
    public enum CombatTargetKind { Meteor, GroundEnemy, AirEnemy, InvasionShip, Nest }

    public interface ICombatTarget : ITargetCandidate, IDamageable
    {
        CombatTargetKind Kind { get; }
        float Health { get; }
        float HitRadius { get; }
        Vector3 Velocity { get; }
        bool IsPresent { get; }
    }

    public interface IPrioritizedDefense
    {
        TurretTargetMode TargetMode { get; }
        void CycleTargetMode();
    }

    public static class CombatTargets
    {
        public static bool Alive(IDamageable target)
        {
            if (target == null || target is Object obj && obj == null) return false;
            return target.IsAlive;
        }
        public static bool Present(ICombatTarget target) => Alive(target) && target.IsPresent;
    }
}
