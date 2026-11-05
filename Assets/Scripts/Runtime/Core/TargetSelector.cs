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
            => SelectForDefense(owner, muzzle, mode, null);

        /// <summary>
        /// scan 이 있으면 아무것도 못 골랐을 때 '가장 가까운 걸린 후보가 왜 걸렸나'를 거기에 남긴다 (미사일 발사대의 쏘지 않는 이유 표시용).
        /// 탐색이 후보마다 이미 하는 거리 · 레이더 · 사선 판정의 결과를 적을 뿐이다. 이유를 가르는 레이더 구역 조회만 가장 가까운 걸린 후보 하나에 한 번 더 하고(<see cref="DefenseScan.IsNearer"/>), 할당은 없다.
        /// </summary>
        public static ICombatTarget SelectForDefense(Building owner, Vector3 muzzle, TurretTargetMode mode, DefenseScan scan)
            => owner != null ? SelectWorld(muzzle, 0, mode, owner.transform, owner, scan) : null;

        static ICombatTarget SelectWorld(Vector3 origin, float range, TurretTargetMode mode, Transform owner, Building defense, DefenseScan scan = null)
        {
            ICombatTarget best = null;
            float bestSqr = 0f;   // best 가 운석이 아닐 때 best 까지 거리^2 (BetterCombat 이 매번 best.TargetPosition 을 다시 읽지 않게)
            MissileLauncher launcher = defense as MissileLauncher;
            GroundPlanner ground = launcher != null ? new GroundPlanner(launcher) : default;   // 발사대 쪽 값은 탐색당 한 번만 구한다 (후보마다 다시 구하지 않는다)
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
                else
                {
                    if (!CombatTargets.Present(candidate) || !candidate.IsTargetable) return;
                    if (launcher != null && !IsAir(candidate))
                    {
                        // 10차 1단계: 위치는 후보당 한 번만 읽는다 (콜라이더 경계 조회라 비싸다). 이미 표적이 있고 둘 다 운석이 아니면 BetterCombat 은 거리 비교뿐이므로,
                        // 거리에서 밀리는 후보는 Plan · 사선을 보지 않고 버린다 (scan 의 이유 기록은 표적을 못 골랐을 때만 쓰이고, 표적이 한 번 정해지면 끝까지 남는다 - 결과가 같다).
                        Vector3 position = candidate.TargetPosition;
                        float candidateSqr = (position - origin).sqrMagnitude;
                        bool bestIsGroundLike = best != null && best.Kind != CombatTargetKind.Meteor;
                        if (bestIsGroundLike && !(candidateSqr < bestSqr)) return;
                        // 지상 표적(병력 · 둥지): 직사 범위 · 레이더 구역을 한 번에 보고, 직사면 사선을 본다
                        GroundFire plan = ground.Plan(candidate, position, out double arc, out CelestialBody targetBody, out Vector3 local);
                        if (plan == GroundFire.OutOfRange)
                        {
                            // 쏘지 못하는 이유는 가장 가까운 걸린 후보 하나만 쓰이므로, 더 가까운 후보일 때만 레이더 구역을 한 번 더 본다.
                            // 다른 천체의 후보와 아직 발견하지 못한 둥지는 기록하지 않는다 (HUD 가 숨은 둥지의 존재를 드러내면 안 된다).
                            if (scan != null && targetBody != null && targetBody == launcher.Body && IsKnown(candidate) && scan.IsNearer((float)arc))
                                scan.Note(UnreachableReason(targetBody, local), candidate, (float)arc);
                            return;
                        }
                        if (!bestIsGroundLike && !BetterCombat(candidate, best, origin, mode)) return;
                        if (plan == GroundFire.Loft || HasLineOfFireAt(candidate, position, origin, owner)) { best = candidate; bestSqr = candidateSqr; }
                        else if (scan != null && IsKnown(candidate) && scan.IsNearer((float)arc)) scan.Note(FireBlock.LineBlocked, candidate, (float)arc);
                        return;
                    }
                    if (!InDefenseRange(defense, candidate, origin)) return;
                }
                if (!BetterCombat(candidate, best, origin, mode)) return;
                if (HasLineOfFire(candidate, origin, owner)) { best = candidate; bestSqr = (candidate.TargetPosition - origin).sqrMagnitude; }
                else if (scan != null && IsKnown(candidate)) scan.Note(FireBlock.LineBlocked, candidate, (candidate.TargetPosition - origin).magnitude);
            }
        }

        static bool IsAir(ICombatTarget target) => target.Kind == CombatTargetKind.Meteor || target.Kind == CombatTargetKind.InvasionShip;

        /// <summary>플레이어가 아는 후보인가: 아직 발견하지 못한 둥지는 아니다 (쏘지 못하는 이유 표시가 숨은 둥지를 알려 주지 않게)</summary>
        static bool IsKnown(ICombatTarget candidate) => !(candidate is Nest nest) || nest.IsDiscovered;

        /// <summary>직사 범위 밖의 지상 후보를 왜 못 쏘는가: 구역을 덮는 레이더가 있는데 전력이 없으면 '레이더 전력 없음', 아무 레이더도 덮지 않으면 '레이더 구역 밖'</summary>
        static FireBlock UnreachableReason(CelestialBody body, Vector3 local)
        {
            GameManager gm = GameManager.Instance;
            DetectionSystem detection = gm != null ? gm.Detection : null;
            return detection != null && detection.HasRadarCoverage(body, local) ? FireBlock.RadarUnpowered : FireBlock.OutsideRadarZone;
        }

        /// <summary>미사일 발사대가 지상 표적(병력 · 둥지)을 어떻게 쏘는가 (9차 5단계)</summary>
        enum GroundFire : byte
        {
            /// <summary>직사: 사선이 트여야 쏜다</summary>
            Direct,
            /// <summary>호 비행: 사선을 보지 않는다 (전력이 들어간 레이더 구역 안)</summary>
            Loft,
            /// <summary>쏠 수 없다: 레이더 구역 밖이거나 다른 천체</summary>
            OutOfRange,
        }

        /// <summary>
        /// 거리(발사대 바닥에서 표적 지표 투영까지 지표를 따라 잰 호 길이)와 레이더로 지상 표적의 사격 방식을 정한다.
        /// 직사 범위(groundDirectRange, 경계 포함) 안이면 레이더 없이 쏜다. 밖이면 전력이 들어간 레이더 구역 안일 때만 쏘고 호 비행이다.
        /// 호 비행 하한(groundLoftMinDistance)보다 먼 표적은 레이더가 덮을 때 호 비행이고(8차와 같다), 레이더가 덮지 않은 직사 범위 안의 표적은 호 하한을 넘어도 직사다.
        /// 발사대 쪽 값(천체 · 로컬 단위 방향 · 반지름 · 두 사거리 · 레이더 판정기)을 한 번만 구해 두고 후보마다 쓴다 - 후보 수백 x 발사대 여럿 x 틱으로 도는 길이라 후보마다 다시 구하지 않는다.
        /// 이 구조체를 한 번 만들어 후보 하나만 묻는 것도 같은 결과다 (<see cref="InDefenseRange"/>).
        /// </summary>
        readonly struct GroundPlanner
        {
            readonly CelestialBody body;
            readonly DVec3 launchUnit;
            readonly double radius, directRange, loftMin, farChord;
            readonly DetectionSystem detection;
            readonly bool valid;

            public GroundPlanner(MissileLauncher owner)
            {
                body = null; launchUnit = default; radius = directRange = loftMin = farChord = 0; detection = null; valid = false;
                GameManager gm = GameManager.Instance;
                if (gm == null || owner == null || owner.Body == null) return;
                if (!CompassMath.TryUnit(owner.Body.transform.InverseTransformPoint(owner.transform.position), out DVec3 unit)) return;
                MissileLauncherConfig cfg = gm.Config.missileLauncher;
                body = owner.Body; launchUnit = unit; radius = body.Radius;
                directRange = cfg.groundDirectRange; loftMin = cfg.groundLoftMinDistance;
                farChord = System.Math.Max(directRange, loftMin) + .5;   // 이보다 먼 현 길이면 호 길이는 두 경계보다 확실히 멀다 (호 >= 현, 현 계산 오차는 1mm 이하)
                detection = gm.Detection; valid = true;
            }

            /// <summary>
            /// arc 는 발사대에서 표적 지표 투영까지의 호 길이 (m; 다른 천체 · 지상 표적이 아니면 +무한대).
            /// 가까운 후보(두 경계 근처)는 정확한 값이고, 먼 후보는 현 길이(항상 호 이하, 600m 에서 0.04% 작다)다 - 먼 후보는 어느 경계와도 견주지 않아 순서를 매기는 데만 쓰인다.
            /// </summary>
            public GroundFire Plan(ICombatTarget target, out double arc, out CelestialBody targetBody, out Vector3 local)
            {
                arc = double.PositiveInfinity;
                if (!TryGetTroopSurface(target, out targetBody, out local) || !valid || targetBody != body) return GroundFire.OutOfRange;
                return PlanOnSurface(local, ref arc, targetBody);
            }

            /// <summary>같은 판정을 후보 위치를 이미 읽어 둔 채로 (position == target.TargetPosition 이어야 한다)</summary>
            public GroundFire Plan(ICombatTarget target, Vector3 position, out double arc, out CelestialBody targetBody, out Vector3 local)
            {
                arc = double.PositiveInfinity;
                if (!TryGetTroopSurface(target, position, out targetBody, out local) || !valid || targetBody != body) return GroundFire.OutOfRange;
                return PlanOnSurface(local, ref arc, targetBody);
            }

            GroundFire PlanOnSurface(Vector3 local, ref double arc, CelestialBody targetBody)
            {
                if (!CompassMath.TryUnit(local, out DVec3 unit)) return GroundFire.OutOfRange;
                double chord = (launchUnit - unit).Length * radius;
                if (chord > farChord)
                {
                    arc = chord;
                    return detection != null && detection.HasPoweredRadarCoverage(targetBody, local) ? GroundFire.Loft : GroundFire.OutOfRange;
                }
                arc = System.Math.Atan2(DVec3.Cross(launchUnit, unit).Length, DVec3.Dot(launchUnit, unit)) * radius;   // MapMath.SurfaceDistance 와 같은 식
                if (arc <= System.Math.Min(directRange, loftMin)) return GroundFire.Direct;   // 어느 쪽이든 직사다: 레이더를 볼 필요가 없다
                bool powered = detection != null && detection.HasPoweredRadarCoverage(targetBody, local);
                if (!powered && arc > directRange) return GroundFire.OutOfRange;
                return powered && arc > loftMin ? GroundFire.Loft : GroundFire.Direct;
            }
        }

        // Drones fly but are enemy troops. Altitude-based detection and the air range apply only to meteors and descending ships.
        public static bool TryGetTroopSurface(ICombatTarget target, out CelestialBody body, out Vector3 localDirection)
        {
            body = target is Enemy enemy && enemy != null ? enemy.Body : target is Nest nest && nest != null ? nest.Body : null;
            localDirection = body != null ? body.transform.InverseTransformPoint(target.TargetPosition).normalized : Vector3.zero;
            return body != null && localDirection != Vector3.zero;
        }

        /// <summary>위 판정을 target.TargetPosition 을 이미 읽어 둔 채로 (10차 1단계: 후보마다 콜라이더 경계를 다시 읽지 않는다)</summary>
        static bool TryGetTroopSurface(ICombatTarget target, Vector3 position, out CelestialBody body, out Vector3 localDirection)
        {
            body = target is Enemy enemy && enemy != null ? enemy.Body : target is Nest nest && nest != null ? nest.Body : null;
            localDirection = body != null ? body.transform.InverseTransformPoint(position).normalized : Vector3.zero;
            return body != null && localDirection != Vector3.zero;
        }

        /// <summary>
        /// 호 비행(사선을 보지 않고 지표 위를 날아가는 사격)으로 쏘는 표적인가. 호 길이가 groundLoftMinDistance(200m)보다 먼 같은 천체의 지상 표적이다.
        /// 9차 5단계: 직사 범위(300m) 안에서는 전력이 들어간 레이더가 덮을 때만 호 비행이고, 레이더가 없으면 직사다 (밖은 레이더가 있어야 쏘므로 언제나 호 비행).
        /// </summary>
        public static bool UsesLoft(MissileLauncher owner, ICombatTarget target)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || owner == null || !TryGetTroopSurface(target, out CelestialBody body, out Vector3 local) || body != owner.Body) return false;
            MissileLauncherConfig cfg = gm.Config.missileLauncher;
            double arc = MapMath.SurfaceDistance(body.transform.InverseTransformPoint(owner.transform.position), local, body.Radius);
            if (!(arc > cfg.groundLoftMinDistance)) return false;
            return arc > cfg.groundDirectRange || gm.Detection != null && gm.Detection.HasPoweredRadarCoverage(body, local);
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
                    if (!air) return owner is MissileLauncher launcher && new GroundPlanner(launcher).Plan(candidate, out _, out _, out _) != GroundFire.OutOfRange;   // 9차 5단계: 직사 범위 안은 레이더 없이, 밖은 전력이 들어간 레이더 구역 안일 때만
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
            return HasLineOfFireAt(candidate, candidate.TargetPosition, origin, owner);
        }

        /// <summary><see cref="HasLineOfFire"/> 의 지상 후보 부분을 위치(candidate.TargetPosition)를 이미 읽어 둔 채로 (후보가 있고 운석이 아닐 때만 부른다)</summary>
        static bool HasLineOfFireAt(ICombatTarget candidate, Vector3 position, Vector3 origin, Transform owner)
        {
            Vector3 delta = position - origin;
            float distance = delta.magnitude;
            if (!(distance > 0f)) return true;
            if (Hitscan.Cast(new Ray(origin, delta / distance), distance, owner, out RaycastHit hit) &&
                !(candidate is Component component && component != null && hit.collider.transform.IsChildOf(component.transform))) return false;
            ResourceField field = GameManager.Instance != null ? GameManager.Instance.Resources : null;
            return field == null || !TryGetTroopSurface(candidate, position, out CelestialBody body, out _) ||
                !field.TreeBlocksSegment(body, origin, position);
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
