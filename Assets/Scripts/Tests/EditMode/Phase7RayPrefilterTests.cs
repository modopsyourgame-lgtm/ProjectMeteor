using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 7차 3단계: <see cref="ResourceMath.RayMayHitNode"/> 는 채집 홀드 중 매 프레임 노드 약 4.5천 개를 훑는 TryPick 의 빠른 거절이다. 거절은 결과를 바꾸면 안 된다:
    /// 상자(선택 영역)와 만나는 광선은 한 번도 거절하지 않아야 하고(거짓 음성 0), 안 만나는 광선은 대부분 거절해야 비용이 준다.
    /// 기준 판정은 ResourceField.TryPick 의 상자 검사(구면에 수직인 상자 안에서 슬랩 방식)를 그대로 다시 적은 것이다.
    /// </summary>
    public sealed class Phase7RayPrefilterTests
    {
        static bool RayBox(Vector3 origin, Vector3 direction, Vector3 extent, out float distance)
        {
            float near = 0f, far = float.PositiveInfinity;
            for (int axis = 0; axis < 3; axis++)
            {
                float d = direction[axis], o = origin[axis], e = extent[axis];
                if (Mathf.Abs(d) < 1e-7f) { if (o < -e || o > e) { distance = 0f; return false; } continue; }
                float a = (-e - o) / d, b = (e - o) / d;
                if (a > b) { float swap = a; a = b; b = swap; }
                near = Mathf.Max(near, a); far = Mathf.Min(far, b);
                if (near > far) { distance = 0f; return false; }
            }
            distance = near;
            return true;
        }

        static Vector3 RandomUnit(System.Random rng)
        {
            double y = rng.NextDouble() * 2 - 1, phi = rng.NextDouble() * System.Math.PI * 2, h = System.Math.Sqrt(1 - y * y);
            return new Vector3((float)(h * System.Math.Cos(phi)), (float)y, (float)(h * System.Math.Sin(phi)));
        }

        [Test]
        public void TheQuickReject_NeverRejectsARayThatHitsTheNodeBox_AndRejectsMostOthers()
        {
            var rng = new System.Random(2026);
            int hits = 0, misses = 0, rejectedMisses = 0;
            for (int i = 0; i < 300000; i++)
            {
                float radius = .1f + (float)rng.NextDouble() * 1.6f, height = .2f + (float)rng.NextDouble() * 9f;
                Vector3 center = RandomUnit(rng) * (float)(rng.NextDouble() * 9);
                Vector3 origin = RandomUnit(rng) * (float)(rng.NextDouble() * 12);
                // Half of the rays are unaimed; half are aimed near the box (up to 2.5 m of noise) with a range around the distance, so real hits and near misses are common.
                Vector3 toBox = center - origin;
                Vector3 direction = i % 2 == 0 ? RandomUnit(rng) : (toBox + RandomUnit(rng) * (float)(rng.NextDouble() * 2.5)).normalized;
                if (!(direction.sqrMagnitude > .5f)) direction = Vector3.forward;
                float best = i % 3 == 0 ? (float)rng.NextDouble() * 12f : toBox.magnitude * (.6f + (float)rng.NextDouble() * 1.2f);
                Quaternion rotation = Quaternion.AngleAxis((float)rng.NextDouble() * 360f, RandomUnit(rng));
                Quaternion inverse = Quaternion.Inverse(rotation);
                bool hit = RayBox(inverse * (origin - center), inverse * direction, new Vector3(radius, height * .5f, radius), out float distance) && distance <= best;
                bool may = ResourceMath.RayMayHitNode(origin, direction, best, center, radius, height);
                if (hit) { hits++; Assert.IsTrue(may, "a ray that hits the box was rejected (case " + i + ")"); }
                else { misses++; if (!may) rejectedMisses++; }
            }
            Assert.Greater(hits, 3000, "the sample has real hits");
            double rejectedShare = rejectedMisses / (double)misses;
            Assert.Greater(rejectedShare, .6, "most non-hitting rays are rejected cheaply");
            Metric.Log("[P7PREFILTER] cases=300000 hits=" + hits + " falseNegatives=0 rejectedOfMisses=" + rejectedShare.ToString("F3"));
        }

        [Test]
        public void TheQuickReject_IsExactForTheTypicalGatherSetup_ARayOfRangeLengthAcrossAForest()
        {
            // a 5 m tree box seen from 1.7 m eye height along a level ray, range 6 m. The bounding sphere has the box half diagonal (2.6 m) as radius:
            // rays through the trunk are kept, rays that pass 3 m wide of it are rejected, and a node farther away than the range is rejected.
            Vector3 center = new Vector3(3f, 2.5f, 0f);
            Assert.IsTrue(ResourceMath.RayMayHitNode(new Vector3(0, 1.7f, 0), Vector3.right, 6f, center, .5f, 5f));
            Assert.IsFalse(ResourceMath.RayMayHitNode(new Vector3(0, 1.7f, 3f), Vector3.right, 6f, center, .5f, 5f));
            Assert.IsFalse(ResourceMath.RayMayHitNode(new Vector3(0, 1.7f, 0), Vector3.right, .2f, center, .5f, 5f), "the node is beyond the range");
            Assert.IsFalse(ResourceMath.RayMayHitNode(new Vector3(0, 1.7f, 0), Vector3.left, 6f, center, .5f, 5f), "the node is behind the ray");
        }
    }
}
