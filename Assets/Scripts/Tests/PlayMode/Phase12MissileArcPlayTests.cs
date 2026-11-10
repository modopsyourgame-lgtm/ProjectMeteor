using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 12차 1단계: 발사대 로켓의 비행 궤적. 비행 중 진행 방향의 변화율(도/초)을 재고(<c>[P12TURN]</c> 줄), 명중률이 떨어지지 않았는지 본다.
    /// 변화율은 연속한 두 스텝의 이동 벡터 사이 각도 / dt 다 (고정 dt = 1/60초).
    /// </summary>
    public sealed class Phase12MissileArcPlayTests
    {
        const float Dt = 1f / 60f;
        TestWorld world;
        [TearDown] public void Cleanup() { world?.Dispose(); world = null; }

        struct Flight
        {
            public MissileOutcome Outcome;
            public float MaxRate, MaxAccel, Age, Miss, MaxAltitude, LaunchElevation;
            public int Steps, MaxRateStep;
            public System.Collections.Generic.List<float> Rates;
        }

        static void Track(ref Flight f, Vector3 previous, Vector3 current, ref Vector3 lastDelta, ref float lastRate, float dt)
        {
            Vector3 delta = current - previous;
            if (delta.sqrMagnitude < 1e-8f) return;
            if (lastDelta.sqrMagnitude > 1e-8f)
            {
                float rate = Vector3.Angle(lastDelta, delta) / dt;
                if (f.Rates == null) f.Rates = new System.Collections.Generic.List<float>();
                f.Rates.Add(rate);
                if (rate > f.MaxRate) f.MaxRateStep = f.Steps;
                f.MaxRate = Mathf.Max(f.MaxRate, rate);
                f.MaxAccel = Mathf.Max(f.MaxAccel, Mathf.Abs(rate - lastRate) / dt);
                lastRate = rate;
            }
            lastDelta = delta;
        }

        /// <summary>지상 표적(거미)을 발사대에서 meters 앞에 세우고 원격 레이더로 호 비행 사격을 시킨다. motion: 0 정지 / 1 옆으로 걷는다 / 2 멀어진다 / 3 발사대 쪽으로 다가온다.</summary>
        Flight GroundShot(float meters, int motion, EnemyKind kind = EnemyKind.Spider)
        {
            world = TestWorld.Create(c => { c.planet.rotationSpeedDeg = 0f; c.enemy.Get(kind).hitPoints = 100000; });
            Planet body = world.Planet;
            MissileLauncher launcher = world.SpawnMissileLauncher(Vector3.up);
            world.Gm.Power.Connect(world.SpawnExtractor(world.Offset(Vector3.up, 30, Vector3.back), 2, 1), launcher);
            Vector3 towards = world.Offset(Vector3.up, meters, Vector3.forward);
            Enemy target = Enemy.Spawn(world.Gm, kind, body, body.transform.InverseTransformDirection(towards));
            Assert.IsNotNull(target);
            Radar radar = world.SpawnRadar(world.Offset(towards, 40, Vector3.right));
            world.Gm.Power.Connect(world.SpawnExtractor(world.Offset(towards, 75, Vector3.right), 2, 1), radar);
            world.Gm.Detection.Refresh();
            Physics.SyncTransforms();
            launcher.Tick(0);
            Assert.AreEqual(1, launcher.MissilesLaunched, "the launcher fires at " + meters + " m");
            Missile missile = Missile.Active[0];
            Assert.IsTrue(missile.IsSurfaceFlight, "far ground targets are lobbed");
            if (motion != 0)
            {
                Vector3 way = motion == 1 ? Vector3.right : motion == 2 ? Vector3.forward : Vector3.back;
                target.Mover.SetDestination(body.transform.InverseTransformDirection(world.Offset(towards, Mathf.Min(400f, meters * .4f + 60f), way)), 0);
            }
            var f = new Flight { Outcome = MissileOutcome.Flying };
            Vector3 previous = missile.transform.position, lastDelta = default; float lastRate = 0;
            int limit = Mathf.CeilToInt(90 / Dt) + 2;
            Vector3 up = (previous - body.Center).normalized;
            while (missile.Outcome == MissileOutcome.Flying && f.Steps++ < limit)
            {
                body.Step(Dt); target.Mover.SimStep(Dt); Physics.SyncTransforms();
                missile.Step(Dt);
                Vector3 now = missile.transform.position;
                Track(ref f, previous, now, ref lastDelta, ref lastRate, Dt);
                if (f.Steps == 1) f.LaunchElevation = Vector3.Angle(now - previous, Vector3.ProjectOnPlane(now - previous, up).sqrMagnitude < 1e-8f ? up : Vector3.ProjectOnPlane(now - previous, up));
                f.MaxAltitude = Mathf.Max(f.MaxAltitude, (now - body.Center).magnitude - (float)body.Radius);
                previous = now;
            }
            f.Outcome = missile.Outcome; f.Age = missile.Age;
            f.Miss = Vector3.Distance(missile.HitPoint, target.TargetPosition);
            return f;
        }

        /// <summary>공중 표적: 큰 운석을 발사대 위 120m · 앞 30m 에 세운다 (falling 이면 400m 위에서 떨어지게 한다)</summary>
        Flight AirShot(bool falling, float height = 120f, float side = 30f)
        {
            world = TestWorld.Create(c =>
            {
                c.planet.rotationSpeedDeg = 0f;
                c.meteors[2].health = 1e9f; c.meteors[2].fallSpeed = falling ? 30f : 0f;
            });
            MissileLauncher launcher = world.SpawnMissileLauncher(Vector3.up);
            world.PowerUp(launcher);
            // 떨어지는 운석은 레이더가 덮는 구역에 들어와야 탐지된다(IsTargetable): 옆 1200m 의 400m 위 운석은 기본 구역 밖이라 사선이 열려 있어도 발사대가 쏘지 못한다 - 시험 장면에 전력 레이더를 둔다
            if (falling) height += 280f;
            Meteor target = world.SpawnMeteor(MeteorSize.Large, launcher.transform.position + launcher.transform.up * height + launcher.transform.forward * side);
            world.Gm.Detection.Refresh();
            if (falling && side == 1200f)
            {
                Assert.IsFalse(target.IsDetected, "the far falling meteor starts above the unaided detection ceiling");
                launcher.Tick(0);
                Assert.Zero(launcher.MissilesLaunched, "without a radar this is a detection failure, before guidance starts");
            }
            if (falling)
            {
                world.PowerUp(world.SpawnRadar(Vector3.Normalize(Vector3.up + Vector3.right * .03f)));
                world.Gm.Detection.Refresh();
            }
            Assert.IsTrue(target.IsTargetable, "the flight measurement requires a detected target");
            Physics.SyncTransforms();
            launcher.Tick(0);
            Assert.AreEqual(1, launcher.MissilesLaunched);
            Missile missile = Missile.Active[0];
            Assert.IsFalse(missile.IsSurfaceFlight);
            var f = new Flight();
            Vector3 previous = missile.transform.position, lastDelta = default; float lastRate = 0;
            while (missile.Outcome == MissileOutcome.Flying && f.Steps++ < 600)
            {
                if (target != null) target.Advance(Dt);
                missile.Step(Dt);
                Vector3 now = missile.transform.position;
                Track(ref f, previous, now, ref lastDelta, ref lastRate, Dt);
                previous = now;
            }
            f.Outcome = missile.Outcome; f.Age = missile.Age;
            f.Miss = Vector3.Distance(missile.HitPoint, target.TargetPosition);
            return f;
        }

        static string Series(Flight f)
        {
            if (f.Rates == null) return "";
            var sb = new System.Text.StringBuilder();
            int stride = Mathf.Max(1, f.Rates.Count / 14);
            for (int i = 0; i < f.Rates.Count; i += stride) sb.Append(f.Rates[i].ToString("F0")).Append(',');
            sb.Append("|first");
            for (int i = 0; i < Mathf.Min(5, f.Rates.Count); i++) sb.Append(',').Append(f.Rates[i].ToString("F0"));
            sb.Append("|last");
            for (int i = Mathf.Max(0, f.Rates.Count - 6); i < f.Rates.Count; i++) sb.Append(',').Append(f.Rates[i].ToString("F0"));
            return sb.ToString();
        }

        static void Log(string label, Flight f)
            => Metric.Log("[P12TURN] " + label + " outcome=" + f.Outcome + " maxRateDegPerSec=" + f.MaxRate.ToString("F1") + " maxAccelDegPerSec2=" + f.MaxAccel.ToString("F0")
                + " atStep=" + f.MaxRateStep + " rates=" + Series(f) + " age=" + f.Age.ToString("F2") + " peakAltitude=" + f.MaxAltitude.ToString("F1") + " missM=" + f.Miss.ToString("F3") + " steps=" + f.Steps);

        // Regression bounds for the 1/60 s trajectory samples.
        const float GroundCeiling = 362f;   // groundTurnSpeedDeg(360) + 부동소수 · 프레임 경계 여유
        const float AirCeiling = 120f;      // 앞서 겨눈 뒤 최대 69 도/초 (측정), 예전 290

        /// <summary>표적이 정지 · 옆으로 · 멀어지며 · 다가오며 움직이고 거리가 가까운 곳에서 먼 곳까지: 모두 맞고(예전 호 비행은 항상 맞혔다) 방향 회전율이 한도 이하다.</summary>
        [TestCase(250f, 0)] [TestCase(250f, 1)] [TestCase(250f, 2)]
        [TestCase(400f, 0)] [TestCase(400f, 1)] [TestCase(400f, 3)]
        [TestCase(600f, 0)] [TestCase(600f, 1)] [TestCase(600f, 2)] [TestCase(600f, 3)]
        [TestCase(1000f, 0)] [TestCase(1000f, 1)] [TestCase(1000f, 2)]
        [TestCase(1500f, 0)] [TestCase(1500f, 1)] [TestCase(1500f, 2)] [TestCase(1500f, 3)]
        [TestCase(3000f, 0)] [TestCase(3000f, 1)] [TestCase(3000f, 2)]
        [TestCase(5000f, 0)] [TestCase(5000f, 1)] [TestCase(5000f, 2)] [TestCase(5000f, 3)]
        public void GroundShot_Hits_WithoutAnyKink(float meters, int motion)
        {
            Flight f = GroundShot(meters, motion);
            Log("ground range=" + meters + " motion=" + motion, f);
            Assert.AreEqual(MissileOutcome.Hit, f.Outcome, "ground shot at " + meters + " m motion=" + motion);
            Assert.Less(f.Miss, .01f, "예전처럼 맞은 점 오차 0 (표적 위치로 옮겨 맞힌다)");
            Assert.LessOrEqual(f.MaxRate, GroundCeiling, "max heading change rate (deg/s) at " + meters + " m motion=" + motion + " = " + f.MaxRate);
        }

        /// <summary>정점은 거리에 비례한다: 가까우면 낮게, 멀면 높게 (표적 정지)</summary>
        [Test]
        public void GroundShot_PeakAltitude_GrowsWithTheRange()
        {
            float previous = 0;
            foreach (float meters in new[] { 400f, 800f, 1600f, 3200f })
            {
                Flight f = GroundShot(meters, 0);
                world.Dispose(); world = null;
                Assert.AreEqual(MissileOutcome.Hit, f.Outcome);
                Assert.Greater(f.MaxAltitude, previous, "farther -> higher at " + meters + " m (" + f.MaxAltitude + " m)");
                Assert.That(f.MaxAltitude / meters, Is.InRange(.12f, .30f), "peak / range at " + meters + " m = " + f.MaxAltitude / meters);
                previous = f.MaxAltitude;
            }
        }

        [TestCase(false, 120f, 30f)] [TestCase(true, 120f, 30f)] [TestCase(false, 150f, 600f)] [TestCase(false, 100f, 1100f)] [TestCase(true, 150f, 800f)] [TestCase(true, 120f, 1200f)]
        public void AirShot_Hits_WithoutAnyKink(bool falling, float height, float side)
        {
            Flight f = AirShot(falling, height, side);
            Log("air falling=" + falling + " height=" + height + " side=" + side, f);
            Assert.AreEqual(MissileOutcome.Hit, f.Outcome);
            Assert.LessOrEqual(f.MaxRate, AirCeiling, "air chase heading change rate (deg/s) = " + f.MaxRate);
        }
    }
}
