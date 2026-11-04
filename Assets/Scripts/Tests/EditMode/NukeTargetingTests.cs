using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectMeteor.Tests
{
    public class NukeTargetingTests
    {
        [Test]
        public void OrderedBlastCenterCoversAllThreeTriangleVerticesButNotTheTwoOutliers()
        {
            float h = Mathf.Sqrt(3) * 690 / 2;
            var points = new[] { new Vector3(-345, 0, 0), new Vector3(345, 0, 0), new Vector3(0, h, 0),
                new Vector3(2000, 2000, 0), new Vector3(-2000, 2000, 0) };
            Vector3 center = new Vector3(0, h / 3, 0); // explicitly ordered circumcenter
            int count = 0;
            for (int i = 0; i < points.Length; i++)
            {
                bool included = NukeTargeting.Inside(points[i], center, 400);
                Assert.AreEqual(i < 3, included);
                if (included) count++;
            }
            Assert.AreEqual(3, count);
            for (int i = 0; i < 3; i++) Assert.LessOrEqual(Vector3.Distance(center, points[i]), 400.001f);
            Vector3 midpoint = (points[0] + points[1]) / 2;
            Assert.Greater(Vector3.Distance(midpoint, points[2]), 400);
            Assert.IsFalse(NukeTargeting.Inside(points[2], midpoint, 400), "the order must not move the chosen center to collect another meteor");
            Metric.Log("핵 수동 좌표: 한 변690m 정삼각형은 지정한 외심에서3개, 밑변 중점에서는2개, 먼2개 제외");
        }

        [TestCase(399, true)]
        [TestCase(400, true)]
        [TestCase(401, false)]
        public void BlastBoundary_IsInclusive(float distance, bool expected)
            => Assert.AreEqual(expected, NukeTargeting.Inside(Vector3.right * distance, Vector3.zero, 400));

        [Test]
        public void RadialFlightHandlesTheSameClosingAndRecedingSamples_AndFutureLargeTypesNeverVaporize()
        {
            foreach (float targetSpeed in new[] { -45f, 45f })
            {
                const float speed = 300, separation = 1000;
                double expected = separation / (double)(speed - targetSpeed);
                Vector3 start = Vector3.up;
                var path = new SurfaceFlightPath(start, start.magnitude);
                Vector3 At(double seconds) => start + Vector3.up * (float)(separation + targetSpeed * seconds);
                Assert.IsFalse(path.Advance(At(expected * .5), speed * expected * .5, out double first));
                Assert.IsTrue(path.Advance(At(expected), speed * expected * .5 + .001, out double second));
                Assert.AreEqual(expected, (first + second) / speed, .00001);
                Assert.AreEqual(At(expected), path.LocalPosition);
                // The coordinate preview remains fixed even as the meteor moves away from that coordinate.
                Assert.AreEqual(separation / (double)speed, SurfaceFlightPath.Distance(start, At(0), start.magnitude) / speed, .00001);
            }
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
