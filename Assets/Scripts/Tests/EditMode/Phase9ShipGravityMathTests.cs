using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 6단계: 우주선이 받는 중력 = 천체 표면 중력 x <see cref="SpaceshipConfig.gravityScale"/> (<see cref="SpaceshipMath.ShipGravity"/>).
    /// 기본 배율 0.7 이면 기본 천체 중력 22 가 15.4 m/s² 가 된다. 배율이 숫자가 아니거나 무한(양쪽 부호)이면 코드 기본 0.7, 음수면 0 (중력이 우주선을 위로 밀지 않는다).
    /// 플레이어 · 파편의 중력은 이 배율과 무관하다 (우주선만). 순수 함수라 Unity 장면 없이 값을 직접 넣어 본다.
    /// 실제 낙하 가속도(15.4)가 비행에 나타나는 것은 PlayMode 의 우주선 시험이 본다.
    /// </summary>
    public sealed class Phase9ShipGravityMathTests
    {
        // float 곱셈 한 번의 오차는 결과의 1 ulp (15.4 근처 약 1e-6) 이내다. 그보다 100배 넉넉한 허용 오차로 본다.
        const float Tolerance = 1e-4f;

        static SpaceshipConfig WithScale(float scale) => new SpaceshipConfig { gravityScale = scale };

        [Test]
        public void TheDefaultScale_TurnsTheBodyGravity22Into15Point4()
        {
            var c = new SpaceshipConfig();   // gravityScale 0.7
            // 22 x 0.7 = 15.4. (float 0.7 은 0.69999999 라 곱은 15.39999974 이고, 가장 가까운 float 가 15.4 다)
            Assert.AreEqual(15.4f, SpaceshipMath.ShipGravity(22f, c), Tolerance);
            Assert.AreEqual(15.4f, SpaceshipMath.ShipGravity(new PlanetConfig().gravity, c), Tolerance, "행성 기본 중력 22");
            Assert.AreEqual(15.4f, SpaceshipMath.ShipGravity(new AsteroidConfig().surfaceGravity, c), Tolerance, "소행성 기본 표면 중력 22");
            Assert.Less(SpaceshipMath.ShipGravity(22f, c), 22f, "우주선은 천체 중력보다 약하게 받는다");

            // 70%: 비율은 중력 크기와 무관하다
            foreach (float g in new[] { 1f, 5f, 9.81f, 22f, 100f })
                Assert.AreEqual(0.7f, SpaceshipMath.ShipGravity(g, c) / g, 1e-6f, "중력 " + g + " 의 70%");
            Metric.Log($"우주선 중력(9차 6단계): 천체 22 x 배율 {c.gravityScale} = {SpaceshipMath.ShipGravity(22f, c)} m/s²");
        }

        [Test]
        public void ScaleOneGivesTheFullBodyGravity_ScaleZeroGivesNone_AndScalesAboveOneAreNotClamped()
        {
            Assert.AreEqual(22f, SpaceshipMath.ShipGravity(22f, WithScale(1f)), "배율 1: 천체 중력 그대로 (22 x 1 = 22, 정확히)");
            Assert.AreEqual(0f, SpaceshipMath.ShipGravity(22f, WithScale(0f)), "배율 0: 중력 없음 (22 x 0 = 0, 정확히)");
            Assert.AreEqual(11f, SpaceshipMath.ShipGravity(22f, WithScale(0.5f)), "배율 0.5: 22 x 0.5 = 11 (정확히)");
            Assert.AreEqual(44f, SpaceshipMath.ShipGravity(22f, WithScale(2f)), "배율 2: 위로 막지 않고 그대로 곱한다 (22 x 2 = 44)");
        }

        [TestCase(-0.5f)]
        [TestCase(-1e-6f)]
        [TestCase(-1f)]
        [TestCase(-1000f)]
        [TestCase(float.MinValue)]
        public void ANegativeScale_MeansNoGravity_NeverAnUpwardPush(float scale)
        {
            Assert.AreEqual(0f, SpaceshipMath.ShipGravity(22f, WithScale(scale)), "배율 " + scale + ": 0 (음수 중력으로 우주선이 위로 밀리지 않는다)");
            Assert.AreEqual(0f, SpaceshipMath.ShipGravity(1e6f, WithScale(scale)), "큰 중력에서도 0");
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void ANonFiniteScale_FallsBackToTheCodeDefaultOfSeventyPercent(float scale)
        {
            // 숫자가 아니거나 무한이면 코드 기본 0.7 (음수 처리보다 먼저다: -무한대도 0 이 아니라 0.7)
            Assert.AreEqual(15.4f, SpaceshipMath.ShipGravity(22f, WithScale(scale)), Tolerance, "22 x 0.7 = 15.4");
            Assert.AreEqual(SpaceshipMath.ShipGravity(22f, new SpaceshipConfig()), SpaceshipMath.ShipGravity(22f, WithScale(scale)), "기본 배율을 쓴 것과 같은 값");
            Assert.AreEqual(3.5f, SpaceshipMath.ShipGravity(5f, WithScale(scale)), Tolerance, "5 x 0.7 = 3.5");
            Assert.IsFalse(float.IsNaN(SpaceshipMath.ShipGravity(22f, WithScale(scale))) || float.IsInfinity(SpaceshipMath.ShipGravity(22f, WithScale(scale))), "결과는 항상 유한하다");
        }

        [TestCase(0.7f)]
        [TestCase(1f)]
        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(5f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void AZeroBodyGravity_GivesZero_ForEveryScale_AndNeverNaN(float scale)
        {
            float g = SpaceshipMath.ShipGravity(0f, WithScale(scale));
            Assert.IsFalse(float.IsNaN(g), "0 x 무한대 가 NaN 이 되면 안 된다 (비정상 배율은 먼저 0.7 로 바뀐다)");
            Assert.AreEqual(0f, g, "중력이 없는 곳은 배율과 무관하게 0");
        }

        [Test]
        public void ALargeBodyGravity_StaysProportional_WithoutOverflowForTheDefaultScale()
        {
            var c = new SpaceshipConfig();
            // 1e6 x 0.7 = 700000. float 간격이 0.0625 라 699999.9875 는 700000 으로 반올림된다 (허용 오차 0.1 안)
            Assert.AreEqual(700000f, SpaceshipMath.ShipGravity(1e6f, c), 0.1f, "1e6 x 0.7");
            // 1e30 x 0.7 = 7e29 (상대 오차 1e-6)
            float huge = SpaceshipMath.ShipGravity(1e30f, c);
            Assert.IsFalse(float.IsInfinity(huge) || float.IsNaN(huge), "배율이 1 보다 작으면 큰 값도 넘치지 않는다");
            Assert.AreEqual(7e29f, huge, 7e29f * 1e-6f, "1e30 x 0.7");
            // 작은 중력도 같은 비율: 1e-3 x 0.7 = 7e-4
            Assert.AreEqual(0.0007f, SpaceshipMath.ShipGravity(1e-3f, c), 1e-8f, "1e-3 x 0.7");
        }

        [Test]
        public void TheResult_IsLinearInTheBodyGravity_AndNeverDecreasesWithTheScale()
        {
            float[] scales = { 0f, 0.1f, 0.25f, 0.5f, 0.7f, 1f, 1.5f, 2f };
            float[] gravities = { 0f, 1f, 5f, 22f, 100f };
            foreach (float g in gravities)
            {
                float previous = -1f;
                foreach (float s in scales)
                {
                    float ship = SpaceshipMath.ShipGravity(g, WithScale(s));
                    Assert.AreEqual(g * s, ship, Mathf.Max(1e-6f, g * s * 1e-6f), "중력 " + g + " x 배율 " + s);
                    Assert.GreaterOrEqual(ship, previous, "배율을 올리면 우주선 중력이 줄지 않는다 (중력 " + g + ", 배율 " + s + ")");
                    previous = ship;
                }
            }

            // 같은 배율에서 천체 중력이 센 쪽이 우주선도 더 세게 받는다
            var c = new SpaceshipConfig();
            float last = -1f;
            foreach (float g in gravities)
            {
                float ship = SpaceshipMath.ShipGravity(g, c);
                Assert.GreaterOrEqual(ship, last, "천체 중력 " + g);
                last = ship;
            }
        }

        [Test]
        public void TheFunction_OnlyReadsTheScale_AndNeverChangesTheConfig()
        {
            // 읽기 전용: NaN 이나 음수 배율을 정리된 값으로 고쳐 쓰지 않는다
            SpaceshipConfig nan = WithScale(float.NaN);
            SpaceshipMath.ShipGravity(22f, nan);
            Assert.IsTrue(float.IsNaN(nan.gravityScale), "NaN 을 0.7 로 고쳐 쓰지 않는다");
            SpaceshipConfig negative = WithScale(-2f);
            SpaceshipMath.ShipGravity(22f, negative);
            Assert.AreEqual(-2f, negative.gravityScale, "음수를 0 으로 고쳐 쓰지 않는다");

            // 결과에는 배율만 쓰인다: 다른 설정 값은 영향이 없다
            var other = new SpaceshipConfig { gravityScale = 0.5f, nearAltitude = 1f, assistAccel = 1f, verticalAccel = 1f, altitudeHoldDefaultOn = true };
            Assert.AreEqual(11f, SpaceshipMath.ShipGravity(22f, other), "22 x 0.5 = 11, 다른 필드와 무관");
        }

        // 우주선만 이 배율을 쓴다: 플레이어(PlayerController) · 파편(Debris) · 천체(CelestialBody · Planet · Asteroid)의 중력 코드는 우주선 전용 배율을 모른다.
        // 소스를 읽는 정적 검사다 (주석은 건너뛴다). 파일이 옮겨지면 이 시험의 경로를 고친다.
        [TestCase("Player/PlayerController.cs")]
        [TestCase("Meteors/Debris.cs")]
        [TestCase("Planet/CelestialBody.cs")]
        [TestCase("Planet/Planet.cs")]
        [TestCase("Planet/Asteroid.cs")]
        public void OnlyTheShipUsesTheScale_ThePlayerTheDebrisAndTheBodiesKeepTheUnscaledGravity(string relativePath)
        {
            string path = Path.Combine(Application.dataPath, "Scripts/Runtime/" + relativePath);
            Assert.IsTrue(File.Exists(path), "소스 파일이 없다 (파일이 옮겨졌으면 이 시험의 경로를 고친다): " + path);
            string[] lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                int comment = lines[i].IndexOf("//", StringComparison.Ordinal);
                string code = comment >= 0 ? lines[i].Substring(0, comment) : lines[i];
                StringAssert.DoesNotContain("ShipGravity", code, relativePath + ":" + (i + 1) + " 우주선 전용 중력(ShipGravity)은 우주선만 쓴다");
                StringAssert.DoesNotContain("gravityScale", code, relativePath + ":" + (i + 1) + " 우주선 전용 중력 배율(gravityScale)은 우주선만 쓴다");
            }
        }
    }
}
