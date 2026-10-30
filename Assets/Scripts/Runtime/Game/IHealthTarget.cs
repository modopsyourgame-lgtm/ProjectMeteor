using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>적이 공격할 수 있는 아군. 권총/방어시설의 IDamageable 표적과 구분한다.</summary>
    public interface IHealthTarget
    {
        bool IsAlive { get; }
        float HitPoints { get; }
        float MaxHitPoints { get; }
        Vector3 HitPosition { get; }
        CelestialBody Body { get; }
        void TakeHit(float amount);
    }
}
