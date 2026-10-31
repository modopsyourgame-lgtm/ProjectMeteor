using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    public struct NukeAim
    {
        public Vector3 Point, Velocity;
        public float FlightSeconds;
        public int Count;
        public int Score;
    }

    /// <summary>공용 IsTargetable/사거리 규칙 위에 얹는 범위 무기 조준 정책. 배열은 재사용한다.</summary>
    public sealed class NukeTargeting
    {
        readonly List<ICombatTarget> targets = new List<ICombatTarget>(32);
        readonly List<Vector3> points = new List<Vector3>(32);
        readonly List<Vector3> velocities = new List<Vector3>(32);
        readonly List<int> weights = new List<int>(32);

        public bool TrySelect(Vector3 origin, NukeConfig c, float warning, out NukeAim aim)
        {
            aim = default;
            targets.Clear();
            float averageTime = 0;
            int totalScore = 0, minimum = Mathf.Max(1, c.minimumTargets);
            foreach (Meteor m in Meteor.Active)
            {
                if (m == null || !NukeWarhead.Vaporizes(m.Size) || !TargetSelector.IsEligible(m, origin, c.range)) continue;
                targets.Add(m);
                totalScore++;
                averageTime += Vector3.Distance(origin, m.TargetPosition) / Mathf.Max(1, c.missileSpeed);
            }
            foreach (InvasionShip ship in InvasionShip.Active)
            {
                if (!CombatTargets.Present(ship) || !TargetSelector.IsEligible(ship, origin, c.range)) continue;
                targets.Add(ship); totalScore += minimum;
                averageTime += Vector3.Distance(origin, ship.TargetPosition) / Mathf.Max(1, c.missileSpeed);
            }
            if (targets.Count == 0 || totalScore < minimum) return false;
            float flight = averageTime / targets.Count;
            Vector3 center = default;
            int count = 0, score = 0;
            var planet = GameManager.Instance != null ? GameManager.Instance.Planet : null;
            for (int iteration = 0; iteration < Mathf.Max(1, c.predictionIterations); iteration++)
            {
                points.Clear(); velocities.Clear(); weights.Clear();
                float horizon = Mathf.Max(0, warning) + flight;
                foreach (ICombatTarget target in targets)
                {
                    if (!CombatTargets.Present(target) || target.SecondsToImpact <= horizon) continue;
                    Vector3 velocity = target.Velocity;
                    points.Add(target.TargetPosition + velocity * horizon);
                    velocities.Add(velocity);
                    weights.Add(target.Kind == CombatTargetKind.InvasionShip ? minimum : 1);
                }
                score = LargestWeightedCluster(points, weights, origin, c.range, c.blastRadius, out center, out count,
                    planet != null ? planet.Center : Vector3.zero, planet != null ? planet.Radius : 0);
                if (score < minimum) return false;
                flight = Vector3.Distance(origin, center) / Mathf.Max(1, c.missileSpeed);
            }
            Vector3 meanVelocity = Vector3.zero;
            int included = 0;
            for (int i = 0; i < points.Count; i++)
            {
                if (!Inside(points[i], center, c.blastRadius)) continue;
                meanVelocity += velocities[i]; included++;
            }
            aim = new NukeAim { Point = center, Velocity = meanVelocity / Mathf.Max(1, included), FlightSeconds = flight, Count = count, Score = score };
            return score >= minimum;
        }

        public static bool Inside(Vector3 point, Vector3 center, float radius)
        {
            Vector3 d = point - center;
            double squared = (double)d.x * d.x + (double)d.y * d.y + (double)d.z * d.z;
            return squared <= (double)radius * radius + Math.Max(1e-6, (double)radius * radius * 1e-6);
        }

        // 같은 개수면 먼저 본 중심을 유지한다. 평균→점→쌍→구 세 개 교차점 순서라 조밀한 무리는 즉시 끝난다.
        // 고정 반경 구가 만드는 교차 영역의 꼭짓점도 열거하므로 운석 중심만 겨누는 방식이 놓치는 삼각형/입체 무리를 찾는다.
        public static int LargestCluster(IReadOnlyList<Vector3> p, Vector3 origin, float range, float radius, out Vector3 center,
            Vector3 bodyCenter = default, float bodyRadius = 0)
        {
            LargestWeightedCluster(p, null, origin, range, radius, out center, out int count, bodyCenter, bodyRadius);
            return count;
        }

        /// <summary>가중 점수와 실제 개수는 별개다. 운석만의 기존 공개 군집 함수는 모두 가중치1로 위임한다.</summary>
        public static int LargestWeightedCluster(IReadOnlyList<Vector3> p, IReadOnlyList<int> weights,
            Vector3 origin, float range, float radius, out Vector3 center, out int actualCount,
            Vector3 bodyCenter = default, float bodyRadius = 0)
        {
            Vector3 best = origin;
            int bestCount = 0, bestScore = 0, totalScore = 0;
            int Weight(int index) => weights == null ? 1 : Math.Max(0, weights[index]);
            for (int i = 0; i < p.Count; i++) totalScore += Weight(i);
            void Consider(Vector3 candidate)
            {
                if (!Inside(candidate, origin, range) || (bodyRadius > 0 && Inside(candidate, bodyCenter, bodyRadius))) return;
                int count = 0, score = 0;
                for (int i = 0; i < p.Count; i++) if (Inside(p[i], candidate, radius)) { count++; score += Weight(i); }
                if (score > bestScore) { bestScore = score; bestCount = count; best = candidate; }
            }
            Vector3 mean = Vector3.zero;
            for (int i = 0; i < p.Count; i++) mean += p[i];
            if (p.Count > 0) Consider(mean / p.Count);
            Consider(origin);
            for (int i = 0; i < p.Count && bestScore < totalScore; i++) Consider(p[i]);
            for (int i = 0; i < p.Count && bestScore < totalScore; i++)
            for (int j = i + 1; j < p.Count && bestScore < totalScore; j++)
            {
                if (!Inside(p[i], p[j], radius * 2)) continue;
                Consider((p[i] + p[j]) * .5f);
                // 사거리 구 경계에 걸친 무리도 검사한다.
                if (ThreeSpheres(origin, range, p[i], radius, p[j], radius, out var ra, out var rb)) { Consider(ra); Consider(rb); }
                for (int k = j + 1; k < p.Count && bestScore < totalScore; k++)
                {
                    if (!Inside(p[i], p[k], radius * 2) || !Inside(p[j], p[k], radius * 2)) continue;
                    if (ThreeSpheres(p[i], radius, p[j], radius, p[k], radius, out var a, out var b)) { Consider(a); Consider(b); Consider((a + b) * .5f); }
                }
            }
            center = best;
            actualCount = bestCount;
            return bestScore;
        }

        static bool ThreeSpheres(Vector3 a, float ar, Vector3 b, float br, Vector3 c, float cr, out Vector3 first, out Vector3 second)
        {
            first = second = default;
            Vector3 ab = b - a;
            double d = ab.magnitude;
            if (d < 1e-5) return false;
            Vector3 ex = ab / (float)d, ac = c - a;
            double i = Vector3.Dot(ex, ac);
            Vector3 perpendicular = ac - ex * (float)i;
            double j = perpendicular.magnitude;
            if (j < 1e-5) return false;
            Vector3 ey = perpendicular / (float)j, ez = Vector3.Cross(ex, ey);
            double x = ((double)ar * ar - (double)br * br + d * d) / (2 * d);
            double y = ((double)ar * ar - (double)cr * cr + i * i + j * j - 2 * i * x) / (2 * j);
            double z2 = (double)ar * ar - x * x - y * y;
            if (z2 < -1e-3) return false;
            Vector3 middle = a + ex * (float)x + ey * (float)y;
            Vector3 offset = ez * (float)Math.Sqrt(Math.Max(0, z2));
            first = middle + offset; second = middle - offset;
            return true;
        }

        /// <summary>일정 속도 표적의 요격 시간. 미사일보다 빠른/잘못된 설정은 현재 지점으로 물러난다.</summary>
        public static float InterceptSeconds(Vector3 from, Vector3 target, Vector3 velocity, float speed)
        {
            Vector3 d = target - from;
            double a = Vector3.Dot(velocity, velocity) - (double)speed * speed;
            double b = 2.0 * Vector3.Dot(d, velocity), c = Vector3.Dot(d, d);
            double disc = b * b - 4 * a * c;
            if (disc < 0 || Math.Abs(a) < 1e-8) return 0;
            double first = (-b - Math.Sqrt(disc)) / (2 * a), second = (-b + Math.Sqrt(disc)) / (2 * a);
            double t = first >= 0 ? first : second >= 0 ? second : 0;
            return (float)t;
        }
    }
}
