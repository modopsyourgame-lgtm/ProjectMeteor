using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectMeteor.Tests
{
    public class NukeTargetingTests
    {
        [Test]
        public void ClusterSearch_FindsTriangleWhoseVerticesAndPairMidpointsMissTheThird_AndIgnoresOutliers()
        {
            float h = Mathf.Sqrt(3) * 690 / 2;
            var points = new[] { new Vector3(-345, 0, 0), new Vector3(345, 0, 0), new Vector3(0, h, 0),
                new Vector3(2000, 2000, 0), new Vector3(-2000, 2000, 0) };
            int count = NukeTargeting.LargestCluster(points, Vector3.zero, 3000, 400, out Vector3 center);
            Assert.AreEqual(3, count);
            for (int i = 0; i < 3; i++) Assert.LessOrEqual(Vector3.Distance(center, points[i]), 400.001f);
            Assert.Greater(Vector3.Distance((points[0] + points[1]) / 2, points[2]), 400);
            Metric.Log("핵 군집: 정삼각형 한 변690m의3개 표적을 반경400m로 포괄, 떨어진2개는 제외");
        }

        [TestCase(399, true)]
        [TestCase(400, true)]
        [TestCase(401, false)]
        public void BlastBoundary_IsInclusive(float distance, bool expected)
            => Assert.AreEqual(expected, NukeTargeting.Inside(Vector3.right * distance, Vector3.zero, 400));

        [Test]
        public void InterceptTime_MatchesClosingSpeed_AndFutureLargeTypesNeverVaporize()
        {
            Assert.AreEqual(1000f / 345f, NukeTargeting.InterceptSeconds(Vector3.zero, Vector3.up * 1000, Vector3.down * 45, 300), .00001f);
            Assert.AreEqual(1000f / 255f, NukeTargeting.InterceptSeconds(Vector3.zero, Vector3.up * 1000, Vector3.up * 45, 300), .00001f);
            Assert.IsTrue(NukeWarhead.Vaporizes(MeteorSize.Small));
            Assert.IsTrue(NukeWarhead.Vaporizes(MeteorSize.Medium));
            Assert.IsFalse(NukeWarhead.Vaporizes(MeteorSize.Large));
            Assert.IsFalse(NukeWarhead.Vaporizes((MeteorSize)3));
            Assert.AreEqual(15, GameInput.NumberFromKeys(key => key == Key.N));
            Assert.IsTrue(BuildController.TryKindOf(BuildTool.NukeSilo, out var kind));
            Assert.AreEqual(BuildingKind.NukeSilo, kind);
        }
    }
}
