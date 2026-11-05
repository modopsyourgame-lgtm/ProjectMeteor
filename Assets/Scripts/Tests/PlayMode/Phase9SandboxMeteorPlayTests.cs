using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 2단계 샌드박스 운석: "N초 뒤 착탄"이 실제 착탄 시각과 한 스텝 안으로 맞는지(배율 1 · 64 비트 동일), 착탄 지점이 겨냥한 곳과 0.05m 안인지,
    /// 지름 · 체력 · 피해 반경 덮어쓰기가 그 운석 하나에만 걸리는지, 생성 고도 · 속도 정책, 줄 세우기(LateUpdate 생성), 소행성 거부.
    /// </summary>
    public sealed class Phase9SandboxMeteorPlayTests
    {
        const float Dt = 1f / 60f;
        const double Eps = 1e-3;
        TestWorld world;
        readonly List<MeteorEnd> ends = new List<MeteorEnd>();
        readonly List<double> endTimes = new List<double>();
        bool subscribed;

        void OnEnded(MeteorEnd end) { ends.Add(end); endTimes.Add(world.Gm.PlayTime); }

        [TearDown]
        public void Cleanup()
        {
            if (subscribed) { Meteor.Ended -= OnEnded; subscribed = false; }
            world?.Dispose(); world = null;
        }

        void Begin(bool spinning, Action<GameConfig> tweak = null, bool asteroids = false)
        {
            ends.Clear(); endTimes.Clear();
            world = TestWorld.Create(c => { c.planet.maxLife = 1e6f; if (!spinning) c.planet.rotationSpeedDeg = 0f; tweak?.Invoke(c); }, asteroids: asteroids);
            Meteor.Ended += OnEnded; subscribed = true;
            world.UseMultiplier(1); // 시험에서는 구동기를 강제로 켜야 RunFrame 이 세계를 돌린다
        }

        SandboxSpot Spot(Vector3 direction) => world.Gm.Sandbox.SpotFromMap(world.Planet, direction);

        // 64스텝씩(= 배율 64의 프레임 하나) 구동기를 돌려 운석이 끝날 때까지
        void RunUntilEnded(int multiplier, int count, double maxSeconds)
        {
            int limit = (int)(maxSeconds / Dt) + 64, steps = 0;
            while (ends.Count < count && steps < limit)
            {
                for (int i = 0; i < 64 / multiplier; i++) world.Gm.Sim.RunFrame(Dt);
                steps += 64;
            }
            Assert.AreEqual(count, ends.Count, "구성: 시간 안에 운석이 끝났다");
        }

        [TestCase(MeteorSize.Small, 5f)]
        [TestCase(MeteorSize.Small, 30f)]
        [TestCase(MeteorSize.Small, 200f)]   // 고도 상한(8000m)에 걸려 느리게 떨어진다
        [TestCase(MeteorSize.Medium, 12f)]
        [TestCase(MeteorSize.Medium, 60f)]
        [TestCase(MeteorSize.Large, 9f)]
        [TestCase(MeteorSize.Large, 45f)]
        [TestCase(MeteorSize.Large, 420f)]   // 고도 상한에 걸림
        public void TheRequestedSecondsToImpact_IsTheRealImpactTimeWithinOneStep_IdenticalAtX1AndX64(MeteorSize size, float seconds)
        {
            double Run(int multiplier)
            {
                Begin(false);
                try
                {
                    world.UseMultiplier(multiplier);
                    double start = world.Gm.PlayTime;
                    SandboxResult result = world.Gm.Sandbox.SpawnMeteorNow(size, null, seconds, Spot(Vector3.up), null, null);
                    Assert.AreEqual(1, result.Count, result.Message);
                    Meteor meteor = Meteor.Active[0];
                    Assert.AreEqual(seconds, meteor.SecondsToImpact, 2e-3 * Math.Max(1f, seconds), "생성 직후 예측 = 요청한 시간");
                    RunUntilEnded(multiplier, 1, seconds + 5);
                    Assert.IsTrue(ends[0].Impacted, "방어시설이 없으니 지표에 닿는다");
                    double predicted = start + seconds, actual = endTimes[0];
                    Assert.LessOrEqual(predicted, actual + Eps, "예측이 실제보다 늦으면 안 된다 (하한)");
                    Assert.Less(actual - predicted, Dt + Eps, "실제 착탄은 예측보다 한 스텝(1/60초) 미만만 늦다 (" + size + " " + seconds + "초)");
                    return actual - start;
                }
                finally { Cleanup(); }
            }
            double x1 = Run(1), x64 = Run(64);
            Assert.AreEqual(x1, x64, "배율 1과 64는 같은 스텝 열이라 결과가 비트까지 같다");
            Metric.Log("[P9SANDBOX] " + size + " requested=" + seconds + "s actual=" + x1.ToString("F4", System.Globalization.CultureInfo.InvariantCulture) + "s");
        }

        [Test]
        public void TheImpactPoint_IsTheAimedPoint_WithinFiveCentimetres_WhileThePlanetSpins_AtX1AndX64()
        {
            foreach (int multiplier in new[] { 1, 64 })
            {
                Begin(true);
                try
                {
                    Assert.Greater(world.Planet.RotationSpeedDeg, 0f, "구성: 행성이 돈다");
                    world.UseMultiplier(multiplier);
                    Vector3 aim = new Vector3(.62f, .35f, .70f).normalized;
                    SandboxResult result = world.Gm.Sandbox.SpawnMeteorNow(MeteorSize.Small, null, 40f, Spot(aim), null, null);
                    Assert.AreEqual(1, result.Count, result.Message);
                    RunUntilEnded(multiplier, 1, 45);
                    Assert.IsTrue(ends[0].HasPrediction); Assert.AreEqual(0f, (ends[0].PredictedLocalDirection - aim).magnitude, 1e-5f);
                    float error = SurfaceNav.ArcDistance(ends[0].LocalPoint.normalized, aim, world.Planet.Radius);
                    Assert.Less(error, .05f, "x" + multiplier + ": 착탄 지점 오차(m)");
                    Metric.Log("[P9SANDBOX] spinning planet impact error x" + multiplier + " = " + error.ToString("F4", System.Globalization.CultureInfo.InvariantCulture) + "m");
                }
                finally { Cleanup(); }
            }
        }

        [Test]
        public void SpawningBeforeTheFramesPlanetRotation_MissesByAboutAFrameOfRotation_WhichIsWhyTheUiQueuesMeteors()
        {
            Begin(true);
            Vector3 axis = world.Planet.Axis;
            Vector3 equator = Vector3.ProjectOnPlane(Mathf.Abs(Vector3.Dot(axis, Vector3.right)) < .9f ? Vector3.right : Vector3.forward, axis).normalized;
            Vector3 aim = world.Planet.transform.InverseTransformDirection(equator).normalized;
            SandboxResult result = world.Gm.Sandbox.SpawnMeteorNow(MeteorSize.Small, null, 40f, Spot(aim), null, null);
            Assert.AreEqual(1, result.Count, result.Message);
            world.Planet.Rotate(world.Planet.RotationSpeedDeg * Dt); // 같은 프레임에서 생성 뒤에 행성이 한 번 더 돈다 (Update 순서 -200 에서 만들었을 때)
            RunUntilEnded(1, 1, 45);
            float error = SurfaceNav.ArcDistance(ends[0].LocalPoint.normalized, aim, world.Planet.Radius);
            Assert.Greater(error, .5f, "양성 대조: 순서를 어기면 적도에서 약 1.4m 빗나간다");
            Assert.Less(error, 3f);
            Metric.Log("[P9SANDBOX] wrong-order spawn error = " + error.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + "m");
        }

        [Test]
        public void DiameterHealthAndDamageRadius_ApplyToThatMeteorOnly()
        {
            Begin(false);
            MeteorConfig medium = world.Config.GetMeteor(MeteorSize.Medium);
            float radius = medium.visualRadius, health = medium.health, damageRadius = medium.damageRadius, speed = medium.fallSpeed;
            SandboxResult result = world.Gm.Sandbox.SpawnMeteorNow(MeteorSize.Medium, 6f, 20f, Spot(Vector3.up), 77f, 3.5f);
            Assert.AreEqual(1, result.Count, result.Message);
            Meteor meteor = Meteor.Active[0];
            Assert.IsTrue(meteor.SandboxSpawned); Assert.AreEqual(MeteorSize.Medium, meteor.Size);
            Assert.AreEqual(3f, meteor.Settings.visualRadius); Assert.AreEqual(6f, meteor.transform.localScale.x, 1e-4f); Assert.AreEqual(3f, meteor.HitRadius);
            Assert.AreEqual(77f, meteor.Health); Assert.AreEqual(3.5f, meteor.Settings.damageRadius);
            Assert.AreNotSame(medium, meteor.Settings, "설정의 복제본을 쓴다");
            Assert.AreEqual(radius, medium.visualRadius); Assert.AreEqual(health, medium.health); Assert.AreEqual(damageRadius, medium.damageRadius); Assert.AreEqual(speed, medium.fallSpeed, "공유 설정은 그대로");
            // 기본 운석(웨이브가 만드는 것)은 영향이 없다
            Meteor normal = world.Gm.Waves.SpawnMeteorAt(MeteorSize.Medium, world.Planet.Center + Vector3.up * (world.Planet.Radius + 600f));
            Assert.AreSame(medium, normal.Settings); Assert.AreEqual(health, normal.Health);
            // 범위 밖 값은 안으로 자른다 (패널은 따로 입력을 거부한다)
            world.Gm.Sandbox.ClearSpawned();
            world.Gm.Sandbox.SpawnMeteorNow(MeteorSize.Small, 1000f, null, Spot(Vector3.up), null, null);
            Assert.AreEqual(SandboxMath.MaxMeteorDiameter * .5f, Meteor.Active.Find(m => m.SandboxSpawned).Settings.visualRadius);
        }

        [Test]
        public void TheLaunchPolicy_KeepsTheDefaultSpeedWhenTheAltitudeFits_AndSlowsDownAtTheCap()
        {
            Begin(false);
            MeteorConfig small = world.Config.GetMeteor(MeteorSize.Small);
            float cap = world.Config.wave.spawnAltitude;
            world.Gm.Sandbox.SpawnMeteorNow(MeteorSize.Small, null, 10f, Spot(Vector3.up), null, null);
            Meteor fast = Meteor.Active[0];
            Assert.AreEqual(small.fallSpeed, fast.Settings.fallSpeed);
            Assert.AreEqual(small.visualRadius + small.fallSpeed * 10f, Vector3.Distance(fast.transform.position, world.Planet.Center) - world.Planet.Radius, .05f, "고도 = 반지름 + 속도 x 시간");
            Assert.AreEqual(1, world.Gm.Sandbox.ClearSpawned());
            world.Gm.Sandbox.SpawnMeteorNow(MeteorSize.Small, null, 300f, Spot(Vector3.up), null, null);
            Meteor slow = Meteor.Active.Find(m => m.IsAlive && m.SandboxSpawned);
            Assert.Less(slow.Settings.fallSpeed, small.fallSpeed); Assert.AreEqual((cap - small.visualRadius) / 300f, slow.Settings.fallSpeed, 1e-3f);
            Assert.AreEqual(cap, Vector3.Distance(slow.transform.position, world.Planet.Center) - world.Planet.Radius, .05f, "고도 상한에 고정");
        }

        [Test]
        public void TheDamageRadiusOverride_DecidesWhichBuildingsTheImpactDestroys()
        {
            // 충돌 지점에서 5m 떨어진 건물: 소형 기본 피해 반경 8m 면 부서지고, 2m 로 줄이면 남는다
            foreach (bool overridden in new[] { false, true })
            {
                Begin(false);
                try
                {
                    Vector3 aim = Vector3.up;
                    world.SpawnWirePole(world.Offset(aim, 5, Vector3.forward));
                    Assert.AreEqual(1, Building.All.Count);
                    world.Gm.Sandbox.SpawnMeteorNow(MeteorSize.Small, null, 4f, Spot(aim), null, overridden ? 2f : (float?)null);
                    RunUntilEnded(1, 1, 10);
                    Assert.IsTrue(ends[0].Impacted);
                    Assert.AreEqual(overridden ? 1 : 0, Building.All.Count, overridden ? "피해 반경 2m: 5m 밖 건물이 남는다" : "기본 피해 반경 8m: 건물이 부서진다 (양성 대조)");
                }
                finally { Cleanup(); }
            }
        }

        [Test]
        public void MeteorsOnlyFallOnThePlanet_AndTheUiQueueIsFlushedLaterAndCleared()
        {
            Begin(false, asteroids: true);
            SandboxSpot onAsteroid = world.Gm.Sandbox.SpotFromMap(world.Gm.Asteroids[0], Vector3.up);
            SandboxResult refused = world.Gm.Sandbox.SpawnMeteorNow(MeteorSize.Small, null, null, onAsteroid, null, null);
            Assert.AreEqual(0, refused.Count); StringAssert.Contains("행성에만", refused.Message);
            Assert.AreEqual(0, world.Gm.Sandbox.QueueMeteor(MeteorSize.Small, null, null, onAsteroid, null, null).Count);
            Assert.AreEqual(0, world.Gm.Sandbox.PendingMeteorCount);

            SandboxResult queued = world.Gm.Sandbox.QueueMeteor(MeteorSize.Small, null, 30f, Spot(Vector3.up), null, null);
            Assert.AreEqual(1, queued.Count); Assert.AreEqual(1, world.Gm.Sandbox.PendingMeteorCount);
            Assert.AreEqual(0, Meteor.Active.Count, "줄만 세웠고 아직 만들지 않았다 (모든 Update 뒤 LateUpdate 에서 만든다)");
            world.Gm.Sandbox.FlushQueued();
            Assert.AreEqual(0, world.Gm.Sandbox.PendingMeteorCount); Assert.AreEqual(1, Meteor.Active.Count); Assert.IsTrue(Meteor.Active[0].SandboxSpawned);
            world.Gm.Sandbox.QueueMeteor(MeteorSize.Small, null, 30f, Spot(Vector3.up), null, null);
            world.Gm.Sandbox.ClearSpawned();
            Assert.AreEqual(0, world.Gm.Sandbox.PendingMeteorCount, "지우기는 줄 선 운석도 지운다");
            world.Gm.Sandbox.FlushQueued();
            Assert.AreEqual(0, Meteor.Active.Count);
        }
    }
}
