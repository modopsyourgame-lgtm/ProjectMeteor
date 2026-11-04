using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 방어시설의 표적이 될 수 있는 대상 (지금은 운석). 선택기(<see cref="TargetSelector"/>)가 이 세 가지만 본다.
    /// </summary>
    public interface ITargetCandidate
    {
        /// <summary>
        /// 표적이 될 수 있는가를 한 곳에서 판정하는 훅. 지금은 '살아 있음'뿐이다.
        /// 5단계(탐지)는 탐지 조건을 구현체(Meteor.IsTargetable)에만 더하면 이 선택기를 쓰는 모든 방어시설에 적용된다.
        /// </summary>
        bool IsTargetable { get; }

        /// <summary>대상의 중심 (월드 좌표). 사거리와 '가장 가까운' 판정이 이 점을 쓴다.</summary>
        Vector3 TargetPosition { get; }

        /// <summary>지표에 닿기까지 남은 시간 (초). 이미 닿았으면 0, 계산할 수 없으면(낙하 속도 0) +무한대.</summary>
        float SecondsToImpact { get; }
    }

    /// <summary>
    /// 사거리 안 후보 중에서 표적 하나를 고르는 공용 순수 선택기 (2차 3단계). 포탑이 쓰고, 4단계(미사일/레이저)와 5단계(탐지)가 같은 규칙으로 재사용한다.
    /// 규칙:
    ///  - 거르기: <see cref="ITargetCandidate.IsTargetable"/> 가 true 이고 기준점(총구)에서 후보 중심까지 직선거리 &lt;= 사거리인 것만. 두 모드 모두 같다.
    ///  - <see cref="TurretTargetMode.Nearest"/>: 기준점에서 가장 가까운 후보.
    ///  - <see cref="TurretTargetMode.EarliestImpact"/>: <see cref="ITargetCandidate.SecondsToImpact"/> 가 가장 짧은 후보.
    ///  - 동률은 기준점에서 더 가까운 쪽, 그래도 같으면 목록 앞쪽 (결정적).
    ///  - 상태가 없다: 부를 때마다 처음부터 다시 고른다 (표적을 붙들고 있지 않는다).
    /// </summary>
    public static class TargetSelector
    {
        public static bool IsEligible(ITargetCandidate candidate, Vector3 origin, float range)
        {
            return candidate != null && !(candidate is Object obj && obj == null) && candidate.IsTargetable && range >= 0f &&
                (candidate.TargetPosition - origin).sqrMagnitude <= range * range;
        }

        /// <summary>혼합 표적의 순수 선택. 기존 ITargetCandidate 선택기와 그 순수 운석 대역은 유지한다.</summary>
        public static T SelectCombat<T>(IReadOnlyList<T> candidates, Vector3 origin, float range, TurretTargetMode mode)
            where T : class, ICombatTarget
        {
            T best = null;
            if (candidates == null) return null;
            for (int i = 0; i < candidates.Count; i++)
            {
                T candidate = candidates[i];
                if (!CombatEligible(candidate, origin, range)) continue;
                if (BetterCombat(candidate, best, origin, mode)) best = candidate;
            }
            return best;
        }

        /// <summary>원본 목록을 즉시 읽는다. 동률은 Meteor→Enemy→Nest→Ship, 각 목록의 앞쪽이다.</summary>
        public static ICombatTarget SelectCombat(Vector3 origin, float range, TurretTargetMode mode, Transform owner)
            => SelectWorld(origin, range, mode, owner, null);

        public static ICombatTarget SelectForDefense(Building owner, Vector3 muzzle, TurretTargetMode mode)
            => owner != null ? SelectWorld(muzzle, 0, mode, owner.transform, owner) : null;

        static ICombatTarget SelectWorld(Vector3 origin, float range, TurretTargetMode mode, Transform owner, Building defense)
        {
            ICombatTarget best = null;
            for (int i = 0; i < Meteor.Active.Count; i++) Consider(Meteor.Active[i]);
            for (int i = 0; i < Enemy.Active.Count; i++) Consider(Enemy.Active[i]);
            for (int i = 0; i < Nest.Active.Count; i++) Consider(Nest.Active[i]);
            for (int i = 0; i < InvasionShip.Active.Count; i++) Consider(InvasionShip.Active[i]);
            return best;

            void Consider(ICombatTarget candidate)
            {
                if (defense == null)
                {
                    if (!CombatEligible(candidate, origin, range)) return;
                }
                else if (!CombatTargets.Present(candidate) || !candidate.IsTargetable || !InDefenseRange(defense, candidate, origin)) return;
                if (!BetterCombat(candidate, best, origin, mode)) return;
                if (defense is MissileLauncher launcher && UsesLoft(launcher, candidate) || HasLineOfFire(candidate, origin, owner)) best = candidate;
            }
        }

        // Drones fly but are enemy troops. Altitude-based detection and the air range apply only to meteors and descending ships.
        public static bool TryGetTroopSurface(ICombatTarget target, out CelestialBody body, out Vector3 localDirection)
        {
            body = target is Enemy enemy && enemy != null ? enemy.Body : target is Nest nest && nest != null ? nest.Body : null;
            localDirection = body != null ? body.transform.InverseTransformPoint(target.TargetPosition).normalized : Vector3.zero;
            return body != null && localDirection != Vector3.zero;
        }

        public static bool UsesLoft(MissileLauncher owner, ICombatTarget target)
        {
            if (owner == null || !TryGetTroopSurface(target, out CelestialBody body, out Vector3 local) || body != owner.Body) return false;
            Vector3 launch = body.transform.InverseTransformPoint(owner.transform.position);
            return MapMath.SurfaceDistance(launch,local,body.Radius) > GameManager.Instance.Config.missileLauncher.groundLoftMinDistance;
        }

        // Range alone also controls an existing laser reservation after a radar loses its target.
        public static bool InDefenseRange(Building owner, ICombatTarget candidate, Vector3 muzzle)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || owner == null || !CombatTargets.Present(candidate)) return false;
            bool air = candidate.Kind == CombatTargetKind.Meteor || candidate.Kind == CombatTargetKind.InvasionShip;
            float range;
            switch (owner.Kind)
            {
                case BuildingKind.Turret: range = air ? gm.Config.turret.range : gm.Config.turret.groundRange; break;
                case BuildingKind.Laser: range = air ? gm.Config.laser.range : gm.Config.laser.groundRange; break;
                case BuildingKind.MissileLauncher:
                    if (!air) return TryGetTroopSurface(candidate, out CelestialBody body, out Vector3 local) && body == owner.Body &&
                        gm.Detection != null && gm.Detection.HasPoweredRadarCoverage(body,local);
                    range = gm.Config.missileLauncher.range;
                    break;
                default: return false;
            }
            return range >= 0 && (candidate.TargetPosition - muzzle).sqrMagnitude <= range * range;
        }

        public static bool CanEngage(Building owner, ICombatTarget candidate, Vector3 muzzle)
        {
            if (!InDefenseRange(owner, candidate, muzzle) || !candidate.IsTargetable) return false;
            return owner is MissileLauncher launcher && UsesLoft(launcher, candidate) || HasLineOfFire(candidate, muzzle, owner.transform);
        }

        static bool CombatEligible(ICombatTarget candidate, Vector3 origin, float range)
            => CombatTargets.Present(candidate) && IsEligible(candidate, origin, range);

        static bool BetterCombat(ICombatTarget candidate, ICombatTarget best, Vector3 origin, TurretTargetMode mode)
        {
            if (best == null) return true;
            bool meteor = candidate.Kind == CombatTargetKind.Meteor, bestMeteor = best.Kind == CombatTargetKind.Meteor;
            if (mode != TurretTargetMode.Nearest && meteor != bestMeteor)
                return mode == TurretTargetMode.EnemyFirst ? !meteor : meteor;
            float distance = (candidate.TargetPosition - origin).sqrMagnitude;
            float bestDistance = (best.TargetPosition - origin).sqrMagnitude;
            if (meteor && mode != TurretTargetMode.Nearest)
            {
                float seconds = candidate.SecondsToImpact, bestSeconds = best.SecondsToImpact;
                if (float.IsNaN(seconds)) seconds = float.PositiveInfinity;
                if (float.IsNaN(bestSeconds)) bestSeconds = float.PositiveInfinity;
                return seconds < bestSeconds || seconds == bestSeconds && distance < bestDistance;
            }
            return distance < bestDistance;
        }

        /// <summary>운석의 기존 직접 사격 규칙은 유지한다. 새 표적은 실제 지표/건물/다른 충돌체 뒤로 쏘지 않는다.</summary>
        public static bool HasLineOfFire(ICombatTarget candidate, Vector3 origin, Transform owner)
        {
            if (!CombatTargets.Present(candidate)) return false;
            if (candidate.Kind == CombatTargetKind.Meteor) return true;
            Vector3 delta = candidate.TargetPosition - origin;
            float distance = delta.magnitude;
            if (!(distance > 0f)) return true;
            if (Hitscan.Cast(new Ray(origin, delta / distance), distance, owner, out RaycastHit hit) &&
                !(candidate is Component component && component != null && hit.collider.transform.IsChildOf(component.transform))) return false;
            ResourceField field = GameManager.Instance != null ? GameManager.Instance.Resources : null;
            return field == null || !TryGetTroopSurface(candidate, out CelestialBody body, out _) ||
                !field.TreeBlocksSegment(body, origin, candidate.TargetPosition);
        }
        /// <summary>
        /// 구형 천체 위로 곧게 떨어지는 구체가 지표에 닿기까지 남은 시간 (초) = max(0, (중심까지 거리 - (천체 반지름 + 구체 반지름)) / 낙하 속도).
        /// <c>Meteor.Advance</c> 의 접촉 판정(중심까지 거리 - 이동량 &lt;= 천체 반지름 + 운석 시각 반지름)과 같은 식이다.
        /// 낙하 속도가 0 이하이고 아직 닿지 않았으면 +무한대.
        /// </summary>
        public static float SecondsToImpact(double distanceToBodyCenter, double bodyRadius, double sphereRadius, double fallSpeed)
        {
            double remaining = distanceToBodyCenter - (bodyRadius + sphereRadius);
            if (remaining <= 0.0) return 0f;
            if (!(fallSpeed > 0.0)) return float.PositiveInfinity;
            return (float)(remaining / fallSpeed);
        }

        /// <summary>조건에 맞는 후보 하나. 없으면 null.</summary>
        public static T Select<T>(IReadOnlyList<T> candidates, Vector3 origin, float range, TurretTargetMode mode) where T : class, ITargetCandidate
        {
            if (candidates == null || range < 0f) return null;
            float rangeSqr = range * range;

            T best = null;
            float bestSqr = 0f;
            float bestSeconds = 0f;
            for (int i = 0; i < candidates.Count; i++)
            {
                T c = candidates[i];
                if (!IsEligible(c, origin, range)) continue;

                float sqr = (c.TargetPosition - origin).sqrMagnitude;
                if (!(sqr <= rangeSqr)) continue; // 사거리 밖 (NaN 위치도 여기서 걸러진다)

                if (mode == TurretTargetMode.EarliestImpact || mode == TurretTargetMode.EnemyFirst)
                {
                    float seconds = c.SecondsToImpact;
                    if (float.IsNaN(seconds)) seconds = float.PositiveInfinity;
                    // 같은 시간이면 총구에서 더 가까운 쪽. 둘 다 같으면 먼저 본(목록 앞쪽) 후보를 유지한다 (엄격한 부등호).
                    if (best == null || seconds < bestSeconds || (seconds == bestSeconds && sqr < bestSqr))
                    {
                        best = c;
                        bestSeconds = seconds;
                        bestSqr = sqr;
                    }
                }
                else if (best == null || sqr < bestSqr)
                {
                    best = c;
                    bestSqr = sqr;
                }
            }
            return best;
        }

        /// <summary>T키로 순환하는 다음 기준 (가장 가까운 -> 가장 먼저 닿을 -> 가장 가까운 ...)</summary>
        public static TurretTargetMode Next(TurretTargetMode mode)
        {
            return mode == TurretTargetMode.Nearest ? TurretTargetMode.EnemyFirst :
                mode == TurretTargetMode.EnemyFirst ? TurretTargetMode.EarliestImpact : TurretTargetMode.Nearest;
        }

        /// <summary>기준의 표시 이름 (정보 패널과 알림이 같이 쓴다)</summary>
        public static string Label(TurretTargetMode mode)
        {
            return mode == TurretTargetMode.EarliestImpact ? "운석 우선" :
                mode == TurretTargetMode.EnemyFirst ? "적 우선" : "가장 가까운 것";
        }
    }
}
