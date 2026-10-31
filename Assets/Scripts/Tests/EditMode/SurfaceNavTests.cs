using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public class SurfaceNavTests
    {
        const float Radius = 6000f;

        static double Angle(Vector3 a, Vector3 b)
        {
            double x = (double)a.y * b.z - (double)a.z * b.y;
            double y = (double)a.z * b.x - (double)a.x * b.z;
            double z = (double)a.x * b.y - (double)a.y * b.x;
            return Math.Atan2(Math.Sqrt(x * x + y * y + z * z), (double)a.x * b.x + (double)a.y * b.y + (double)a.z * b.z);
        }

        static Vector3 At(float x, float z) => Quaternion.AngleAxis(Mathf.Sqrt(x * x + z * z) / Radius * Mathf.Rad2Deg, Vector3.Cross(Vector3.up, new Vector3(x, 0, z)).normalized) * Vector3.up;

        static double SegmentDistance(Vector3 a, Vector3 b, Vector3 point)
        {
            double endpoint = Math.Min(Angle(a, point), Angle(b, point));
            Vector3 normal = Vector3.Cross(a, b);
            if (normal.sqrMagnitude < 1e-16f) return endpoint * Radius;
            normal.Normalize();
            Vector3 projected = (point - normal * Vector3.Dot(point, normal)).normalized;
            if (projected.sqrMagnitude > 0 && Angle(a, projected) + Angle(projected, b) <= Angle(a, b) + 1e-7)
                endpoint = Math.Min(endpoint, Angle(point, projected));
            return endpoint * Radius;
        }

        [TestCase(6000f)]
        [TestCase(150f)]
        public void ArcDistance_MatchesIndependentAtan2_ForCoincidentQuarterAndAntipodalDirections(float radius)
        {
            foreach (var pair in new[] { (Vector3.up, Vector3.up), (Vector3.up, Vector3.right), (Vector3.up, Vector3.down), (Vector3.one.normalized, new Vector3(-.7f, .3f, .2f).normalized) })
            {
                double expected = Angle(pair.Item1, pair.Item2) * radius;
                Assert.That(SurfaceNav.ArcDistance(pair.Item1, pair.Item2, radius), Is.EqualTo(expected).Within(.002));
            }
        }

        [Test]
        public void TangentToward_IsUnitPerpendicular_AndHasDeterministicFallbackAtTheAntipode()
        {
            Vector3 up = Vector3.one.normalized;
            Vector3 target = new Vector3(.3f, -.7f, .2f).normalized;
            Vector3 tangent = SurfaceNav.TangentToward(up, target, Vector3.forward);
            Assert.That(tangent.magnitude, Is.EqualTo(1f).Within(1e-6));
            Assert.That(Vector3.Dot(up, tangent), Is.EqualTo(0f).Within(1e-6));
            Assert.Greater(Vector3.Dot(tangent, target), 0f);
            Assert.That(Vector3.Distance(Vector3.forward, SurfaceNav.TangentToward(Vector3.up, Vector3.down, Vector3.forward)), Is.LessThan(1e-5f));
            Vector3 first = SurfaceNav.TangentToward(Vector3.up, Vector3.down, Vector3.up);
            Assert.AreEqual(first, SurfaceNav.TangentToward(Vector3.up, Vector3.down, Vector3.up));
            Assert.That(first.magnitude, Is.EqualTo(1f).Within(1e-6));
            Assert.That(Vector3.Dot(first, Vector3.up), Is.EqualTo(0f).Within(1e-6));
        }

        [Test]
        public void GreatCircleAdvance_TransportsHeading_AndKeepsTheAnalyticalSpeed()
        {
            Vector3 up = Vector3.forward, heading = Vector3.right;
            SurfaceNav.Advance(ref up, ref heading, Radius * Mathf.PI * .5f, Radius);
            Assert.That(Angle(up, Vector3.right) * Radius, Is.LessThan(.003));
            Assert.That(Angle(heading, Vector3.back), Is.LessThan(1e-6));
            up = Vector3.up; heading = Vector3.forward;
            for (int i = 0; i < 1000; i++) SurfaceNav.Advance(ref up, ref heading, .4f, Radius);
            Vector3 exact = new Vector3(0, (float)Math.Cos(400.0 / Radius), (float)Math.Sin(400.0 / Radius));
            Assert.That(Angle(up, exact) * Radius, Is.LessThan(.05));
            Assert.That(up.magnitude, Is.EqualTo(1f).Within(1e-6));
            Assert.That(heading.magnitude, Is.EqualTo(1f).Within(1e-6));
            Assert.That(Vector3.Dot(up, heading), Is.EqualTo(0f).Within(1e-6));
        }

        [Test]
        public void ContinuousArcRejectsAThinObstacle_AlthoughBothEndpointsAreClear()
        {
            Vector3 start = At(0, -10), end = At(0, 10);
            var obstacles = new List<NavObstacle> { new NavObstacle(Vector3.up, .5f) };
            Assert.Greater(Angle(start, Vector3.up) * Radius, 9.99);
            Assert.Greater(Angle(end, Vector3.up) * Radius, 9.99);
            Assert.That(SegmentDistance(start, end, Vector3.up), Is.LessThan(.001));
            Assert.IsFalse(SurfaceNav.ClearArc(start, end, Radius, .5f, .1f, obstacles));
            obstacles[0] = new NavObstacle(At(1.2f, 0), .5f);
            Assert.IsTrue(SurfaceNav.ClearArc(start, end, Radius, .5f, .1f, obstacles));
            obstacles[0] = new NavObstacle(At(1.05f, 0), .5f);
            Assert.IsFalse(SurfaceNav.ClearArc(start, end, Radius, .5f, .1f, obstacles));
        }

        [Test]
        public void Steering_ReturnsAnActuallyClearLookahead_AndCommitsTheSameSide()
        {
            var obstacles = new List<NavObstacle> { new NavObstacle(At(0, 5), 2f) };
            int side = 0;
            Vector3 heading = SurfaceNav.ChooseHeading(Vector3.up, Vector3.forward, Radius, .5f, .1f, 8f, obstacles, ref side);
            Assert.That(heading.sqrMagnitude, Is.GreaterThan(.9f));
            Vector3 end = Vector3.up, transported = heading;
            SurfaceNav.Advance(ref end, ref transported, 8f, Radius);
            Assert.GreaterOrEqual(SegmentDistance(Vector3.up, end, obstacles[0].LocalDirection), 2.595);
            int chosen = side;
            Vector3 again = SurfaceNav.ChooseHeading(Vector3.up, Vector3.forward, Radius, .5f, .1f, 8f, obstacles, ref side);
            Assert.AreEqual(chosen, side);
            Assert.AreEqual(heading, again);
        }

        [Test]
        public void LocalPath_ExitsAConcaveCup_AndEveryReturnedSegmentIsIndependentlyClear()
        {
            var obstacles = new List<NavObstacle>();
            for (int z = -4; z <= 16; z += 4)
            {
                obstacles.Add(new NavObstacle(At(-6, z), 2));
                obstacles.Add(new NavObstacle(At(6, z), 2));
            }
            obstacles.Add(new NavObstacle(At(-2, -4), 2));
            obstacles.Add(new NavObstacle(At(2, -4), 2));
            var path = new List<Vector3>();
            Vector3 start = At(0, 2), goal = At(0, -18);
            Assert.IsTrue(SurfaceNav.FindPath(start, goal, Radius, .5f, .1f, obstacles, 41, 1.5f, new NavWorkspace(), path));
            Assert.Greater(path.Count, 1);
            Assert.That(Angle(path[path.Count - 1], goal) * Radius, Is.LessThan(.005));
            Vector3 previous = start;
            double length = 0, minimum = double.PositiveInfinity;
            foreach (Vector3 next in path)
            {
                length += Angle(previous, next) * Radius;
                foreach (NavObstacle obstacle in obstacles) minimum = Math.Min(minimum, SegmentDistance(previous, next, obstacle.LocalDirection) - obstacle.Radius - .5f - .1f);
                previous = next;
            }
            Assert.Greater(length, 40, "직선20m 대신 컵의 열린 쪽으로 나와 돌아가야 한다");
            Assert.GreaterOrEqual(minimum, -.005);
            Metric.Log($"독립U컵 경로: {path.Count}waypoints, 길이{length:F3}m, 최소여유{minimum:F4}m");
        }

        [Test]
        public void AGoalInsideAnObstacle_IsNotReportedAsAReachablePath()
        {
            var path = new List<Vector3> { Vector3.up };
            var obstacles = new List<NavObstacle> { new NavObstacle(At(0, 15), 3) };
            Assert.IsFalse(SurfaceNav.FindPath(Vector3.up, At(0, 15), Radius, .5f, .1f, obstacles, 41, 1.5f, new NavWorkspace(), path));
            Assert.IsEmpty(path, "실패 때 이전 경로를 재사용하지 않는다");
        }
    }
}
