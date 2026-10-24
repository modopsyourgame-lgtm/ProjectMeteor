using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>시작점이 자전축의 극(격자선이 한 점으로 모이는 곳)에서 떨어지게 하는 계산</summary>
    public class PolesAndSpawnTests
    {
        static readonly Vector3 Axis = (Quaternion.AngleAxis(23.5f, Vector3.forward) * Vector3.up).normalized;

        [Test]
        public void ADirectionAwayFromThePoles_IsReturnedUnchanged()
        {
            Vector3 dir = new Vector3(0.329f, 0.819f, -0.470f).normalized; // 항성광이 바로 위에서 비치는 지점
            Vector3 result = SphereMath.PushAwayFromPoles(dir, Axis, 25f);

            Assert.That(Vector3.Angle(result, dir), Is.LessThan(0.001f));
            Assert.That(SphereMath.AngleBetween(result, Axis), Is.GreaterThan(25f));
        }

        [TestCase(0f)]      // 북극 한가운데
        [TestCase(10f)]
        [TestCase(180f)]    // 남극 한가운데
        [TestCase(172f)]
        public void ADirectionNearAPole_IsPushedOutToTheClearanceAngle(float angleFromAxisDeg)
        {
            Vector3 side = Vector3.Cross(Axis, Vector3.forward).normalized;
            Vector3 dir = Quaternion.AngleAxis(angleFromAxisDeg, side) * Axis;

            Vector3 result = SphereMath.PushAwayFromPoles(dir, Axis, 25f);

            float fromAxis = SphereMath.AngleBetween(result, Axis);
            float fromNearestPole = Mathf.Min(fromAxis, 180f - fromAxis);
            Assert.That(result.magnitude, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(fromNearestPole, Is.EqualTo(25f).Within(0.01f), "극에서 정확히 최소 각도만큼 떨어진 위도로 이동");
            Metric.Log($"극점 회피: 축에서 {angleFromAxisDeg}° -> {fromAxis:F2}° (극에서 {fromNearestPole:F2}° 떨어짐, 요구 25°)");
        }

        [Test]
        public void ZeroClearance_NeverMovesAnything()
        {
            Vector3 result = SphereMath.PushAwayFromPoles(Axis, Axis, 0f);
            Assert.That(Vector3.Angle(result, Axis), Is.LessThan(0.001f));
        }
    }
}
