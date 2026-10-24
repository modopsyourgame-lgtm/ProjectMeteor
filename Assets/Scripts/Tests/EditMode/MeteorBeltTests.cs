using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public class MeteorBeltTests
    {
        const int Samples = 20000;

        [TestCase(5f)]
        [TestCase(25f)]
        [TestCase(60f)]
        [TestCase(120f)]
        public void Samples_StayInsideConfiguredCone(float halfAngle)
        {
            var rng = new System.Random(1234);
            Vector3 axis = SphereMath.RandomUnitVector(rng);

            float max = 0f;
            double sumCos = 0.0;
            for (int i = 0; i < Samples; i++)
            {
                Vector3 d = MeteorBelt.SampleDirection(axis, halfAngle, rng);
                Assert.That(d.magnitude, Is.EqualTo(1f).Within(1e-4f), "단위 벡터");
                float angle = SphereMath.AngleBetween(d, axis);
                max = Mathf.Max(max, angle);
                sumCos += Mathf.Cos(angle * Mathf.Deg2Rad);
            }

            Assert.LessOrEqual(max, halfAngle + 0.02f, "원뿔 밖으로 나가면 안 된다");
            Assert.GreaterOrEqual(max, halfAngle * 0.98f, "원뿔 가장자리까지 고르게 퍼져야 한다");

            // 면적이 균일한 원뿔이면 cosθ의 평균은 (1 + cos α) / 2
            double expectedMean = (1.0 + Math.Cos(halfAngle * Math.PI / 180.0)) / 2.0;
            Assert.AreEqual(expectedMean, sumCos / Samples, 0.015);

            Metric.Log($"MeteorBelt 반각 {halfAngle}°: 표본 {Samples}개, 최대 각도 {max:F3}° (한계 {halfAngle}°), cos 평균 {sumCos / Samples:F4} (기대 {expectedMean:F4})");
        }

        [Test]
        public void ZeroAngle_AlwaysReturnsTheAxis()
        {
            var rng = new System.Random(5);
            Vector3 axis = new Vector3(0.3f, 0.5f, -0.8f).normalized;
            for (int i = 0; i < 50; i++)
            {
                Vector3 d = MeteorBelt.SampleDirection(axis, 0f, rng);
                Assert.That(SphereMath.AngleBetween(d, axis), Is.LessThan(0.01f));
            }
        }

        [Test]
        public void HalfAngle180_BecomesFullyRandom_OverTheWholeSphere()
        {
            // "설정값 하나(반각 180)"로 완전 무작위로 전환되는지
            var rng = new System.Random(99);
            Vector3 axis = Vector3.up;

            int behind = 0;
            float max = 0f;
            for (int i = 0; i < Samples; i++)
            {
                Vector3 d = MeteorBelt.SampleDirection(axis, 180f, rng);
                float angle = SphereMath.AngleBetween(d, axis);
                max = Mathf.Max(max, angle);
                if (angle > 90f) behind++;
            }

            float fraction = behind / (float)Samples;
            Assert.AreEqual(0.5f, fraction, 0.02f, "구 전체에 균일하면 중심 반대쪽 반구가 절반");
            Assert.Greater(max, 175f, "반대편 끝까지 나와야 한다");
            Metric.Log($"MeteorBelt 반각 180°(완전 무작위): 반대편 반구 비율 {fraction:P1}, 최대 각도 {max:F1}°");
        }

        [Test]
        public void SameSeed_GivesSameDirections()
        {
            Vector3 axis = Vector3.right;
            var a = new System.Random(42);
            var b = new System.Random(42);
            for (int i = 0; i < 100; i++)
            {
                Assert.AreEqual(MeteorBelt.SampleDirection(axis, 30f, a), MeteorBelt.SampleDirection(axis, 30f, b));
            }
        }

        [Test]
        public void ZeroLengthAxis_DoesNotProduceNaN()
        {
            var rng = new System.Random(3);
            Vector3 d = MeteorBelt.SampleDirection(Vector3.zero, 30f, rng);
            Assert.IsFalse(float.IsNaN(d.x) || float.IsNaN(d.y) || float.IsNaN(d.z));
        }
    }
}
