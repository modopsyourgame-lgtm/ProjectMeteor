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
            return candidate != null && candidate.IsTargetable && range >= 0f &&
                (candidate.TargetPosition - origin).sqrMagnitude <= range * range;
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

                if (mode == TurretTargetMode.EarliestImpact)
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
            return mode == TurretTargetMode.Nearest ? TurretTargetMode.EarliestImpact : TurretTargetMode.Nearest;
        }

        /// <summary>기준의 표시 이름 (정보 패널과 알림이 같이 쓴다)</summary>
        public static string Label(TurretTargetMode mode)
        {
            return mode == TurretTargetMode.EarliestImpact ? "가장 먼저 지표에 닿을 운석" : "가장 가까운 운석";
        }
    }
}
