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
    }

    /// <summary>공용 IsTargetable/사거리 규칙 위에 얹는 범위 무기 조준 정책. 배열은 재사용한다.</summary>
    public sealed class NukeTargeting
    {
        readonly List<Meteor> targets = new List<Meteor>(32);
        readonly List<Vector3> points = new List<Vector3>(32);
        readonly List<Vector3> velocities = new List<Vector3>(32);

        public bool TrySelect(Vector3 origin, NukeConfig c, float warning, out NukeAim aim)
        {
            aim = default;
            targets.Clear();
            float averageTime = 0;
            foreach (Meteor m in Meteor.Active)
            {
                if (m == null || !NukeWarhead.Vaporizes(m.Size) || !TargetSelector.IsEligible(m, origin, c.range)) continue;
                targets.Add(m);
                averageTime += Vector3.Distance(origin, m.TargetPosition) / Mathf.Max(1, c.missileSpeed);
            }
            if (targets.Count < c.minimumTargets) return false;
            float flight = averageTime / targets.Count;
            Vector3 center = default;
            int count = 0;
            var planet = GameManager.Instance != null ? GameManager.Instance.Planet : null;
            for (int iteration = 0; iteration < Mathf.Max(1, c.predictionIterations); iteration++)
            {
                points.Clear(); velocities.Clear();
                float horizon = Mathf.Max(0, warning) + flight;
                foreach (Meteor m in targets)
                {
                    if (m.SecondsToImpact <= horizon) continue;
                    Vector3 velocity = m.FallVelocity;
                    points.Add(m.TargetPosition + velocity * horizon);
                    velocities.Add(velocity);
                }
                count = LargestCluster(points, origin, c.range, c.blastRadius, out center,
                    planet != null ? planet.Center : Vector3.zero, planet != null ? planet.Radius : 0);
                if (count < c.minimumTargets) return false;
                flight = Vector3.Distance(origin, center) / Mathf.Max(1, c.missileSpeed);
            }
            Vector3 meanVelocity = Vector3.zero;
            int included = 0;
            for (int i = 0; i < points.Count; i++)
            {
                if (!Inside(points[i], center, c.blastRadius)) continue;
                meanVelocity += velocities[i]; included++;
            }
            aim = new NukeAim { Point = center, Velocity = meanVelocity / Mathf.Max(1, included), FlightSeconds = flight, Count = count };
            return count >= c.minimumTargets;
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
            Vector3 best = origin;
            int bestCount = 0;
            void Consider(Vector3 candidate)
            {
                if (!Inside(candidate, origin, range) || (bodyRadius > 0 && Inside(candidate, bodyCenter, bodyRadius))) return;
                int count = 0;
                for (int i = 0; i < p.Count; i++) if (Inside(p[i], candidate, radius)) count++;
                if (count > bestCount) { bestCount = count; best = candidate; }
            }
            Vector3 mean = Vector3.zero;
            for (int i = 0; i < p.Count; i++) mean += p[i];
            if (p.Count > 0) Consider(mean / p.Count);
            Consider(origin);
            for (int i = 0; i < p.Count && bestCount < p.Count; i++) Consider(p[i]);
            for (int i = 0; i < p.Count && bestCount < p.Count; i++)
            for (int j = i + 1; j < p.Count && bestCount < p.Count; j++)
            {
                if (!Inside(p[i], p[j], radius * 2)) continue;
                Consider((p[i] + p[j]) * .5f);
                // 사거리 구 경계에 걸친 무리도 검사한다.
                if (ThreeSpheres(origin, range, p[i], radius, p[j], radius, out var ra, out var rb)) { Consider(ra); Consider(rb); }
                for (int k = j + 1; k < p.Count && bestCount < p.Count; k++)
                {
                    if (!Inside(p[i], p[k], radius * 2) || !Inside(p[j], p[k], radius * 2)) continue;
                    if (ThreeSpheres(p[i], radius, p[j], radius, p[k], radius, out var a, out var b)) { Consider(a); Consider(b); Consider((a + b) * .5f); }
                }
            }
            center = best;
            return bestCount;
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
