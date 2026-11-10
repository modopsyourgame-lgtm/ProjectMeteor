using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 12차 1단계: 발사대 로켓의 지상 호 비행(<see cref="ArcFlight"/>)의 순수 수학. 반지름 6000m 행성 위에서 표적이 지표 위에 있을 때
    /// (a) 진행 방향이 초당 회전 한도보다 빨리 꺾이지 않고 (b) 정점이 거리에 비례하며 (c) 정지 · 이동 표적, 가까운 곳 · 먼 곳을 모두 맞히고 (d) 프레임 길이와 무관하다.
    /// </summary>
    public sealed class Phase12ArcFlightTests
    {
        const double Radius = 6000, Speed = 600, PeakRatio = .2, TurnLimit = 360;

        struct Result
        {
            public bool Hit;
            public double MaxRate, PeakAltitude, Seconds, MissMeters, ClosestMeters;
            public override string ToString() => "hit=" + Hit + " seconds=" + Seconds.ToString("F2") + " closest=" + ClosestMeters.ToString("F1") + " peak=" + PeakAltitude.ToString("F1") + " maxRate=" + MaxRate.ToString("F1");
        }

        static Vector3 OnSurface(double angleRadians, double lateralMeters = 0)
            => new Vector3((float)(lateralMeters), (float)(Radius * Math.Cos(angleRadians)), (float)(Radius * Math.Sin(angleRadians)));

        /// <summary>발사대(위쪽 극, 수직 발사)에서 앞쪽 range 미터(호 길이) 지표 위 표적으로. targetVelocity 는 표적의 지표 속도(m/s, 천체 로컬 +x 방향으로 걷는다).</summary>
        static Result Fly(double range, double dt, double targetSpeed = 0, double hitRadius = 2.0, Action<int, ArcFlight> each = null, Func<double, Vector3, Vector3> reposition = null)
        {
            var arc = new ArcFlight(new Vector3(0, (float)Radius + 2f, 0), Vector3.up, Speed, PeakRatio, TurnLimit);
            double angle = range / Radius, walked = 0, t = 0;
            Vector3 previousMove = default, previous = arc.LocalPosition, target = default;
            var r = new Result { ClosestMeters = double.MaxValue };
            for (int i = 0; i < 20000 && t < 120; i++)
            {
                walked += targetSpeed * dt;
                target = OnSurface(angle, walked);
                if (reposition != null) target = reposition(t, target);
                bool hit = arc.Step(dt, target, hitRadius, out double used, out Vector3 hitPoint);
                t += used;
                Vector3 now = hit ? hitPoint : arc.LocalPosition;
                Vector3 move = now - previous;
                if (!hit && move.sqrMagnitude > 1e-8f && previousMove.sqrMagnitude > 1e-8f)
                    r.MaxRate = Math.Max(r.MaxRate, Vector3.Angle(previousMove, move) / dt);
                if (move.sqrMagnitude > 1e-8f && !hit) previousMove = move;
                previous = now;
                r.PeakAltitude = Math.Max(r.PeakAltitude, now.magnitude - Radius);
                r.ClosestMeters = Math.Min(r.ClosestMeters, Vector3.Distance(now, target));
                each?.Invoke(i, arc);
                if (hit) { r.Hit = true; r.MissMeters = Vector3.Distance(hitPoint, target); break; }
            }
            r.Seconds = t;
            return r;
        }

        [TestCase(250.0)] [TestCase(400.0)] [TestCase(600.0)] [TestCase(1000.0)] [TestCase(1500.0)] [TestCase(3000.0)] [TestCase(5000.0)] [TestCase(9000.0)]
        public void AStillTarget_IsHit_AndTheHeadingNeverTurnsFasterThanTheLimit(double range)
        {
            Result r = Fly(range, 1.0 / 60);
            Assert.IsTrue(r.Hit, "hit at " + range + " m: " + r);
            Assert.LessOrEqual(r.MaxRate, TurnLimit * 1.001, "max heading change rate at " + range + " m = " + r.MaxRate);
            Assert.LessOrEqual(r.MissMeters, 2.0 + 1e-3, "the hit point is inside the hit radius");
        }

        [TestCase(250.0)] [TestCase(600.0)] [TestCase(1500.0)] [TestCase(5000.0)]
        public void AMovingTarget_IsHit_AndTheLimitStillHolds(double range)
        {
            foreach (double speed in new[] { 6.0, -6.0, 14.0 })
            {
                Result r = Fly(range, 1.0 / 60, speed);
                Assert.IsTrue(r.Hit, "hit at " + range + " m, target walking " + speed + " m/s sideways");
                Assert.LessOrEqual(r.MaxRate, TurnLimit * 1.001, "range " + range + " speed " + speed + " rate " + r.MaxRate);
            }
        }

        [Test]
        public void ThePeakAltitude_GrowsWithTheRange_AndIsProportionalToIt()
        {
            double previous = 0;
            foreach (double range in new[] { 500.0, 1000.0, 2000.0, 4000.0, 8000.0 })
            {
                Result r = Fly(range, 1.0 / 60);
                Assert.IsTrue(r.Hit, range + " m: " + r);
                Assert.Greater(r.PeakAltitude, previous, "farther shots fly higher (" + range + " m -> " + r.PeakAltitude + " m)");
                Assert.That(r.PeakAltitude / range, Is.InRange(PeakRatio * .7, PeakRatio * 1.3), "peak / range at " + range + " m = " + r.PeakAltitude / range);
                previous = r.PeakAltitude;
            }
        }

        [TestCase(1.0 / 120)] [TestCase(1.0 / 60)] [TestCase(1.0 / 20)]
        public void TheResult_DoesNotDependOnTheFrameLength(double dt)
        {
            Result r = Fly(3000, dt);
            Result reference = Fly(3000, 1.0 / 240);
            Assert.IsTrue(r.Hit && reference.Hit);
            Assert.AreEqual(reference.Seconds, r.Seconds, reference.Seconds * .03, "flight time at dt=" + dt);
            Assert.AreEqual(reference.PeakAltitude, r.PeakAltitude, reference.PeakAltitude * .08, "peak at dt=" + dt);
            Assert.LessOrEqual(r.MaxRate, TurnLimit * 1.001);
        }

        [Test]
        public void EvenWhenTheTargetJumpsAcrossTheSky_TheHeadingStillTurnsNoFasterThanTheLimit()
        {
            // 표적이 날아가는 도중 반대편으로 순간이동 -> 로켓은 한도 안에서만 돌고(맞히지 못해도 된다) 급꺾임이 없다
            Result r = Fly(2000, 1.0 / 60, 0, 2.0, null, (t, p) => t > 1.2 ? OnSurface(-.15, 0) : p);
            Assert.LessOrEqual(r.MaxRate, TurnLimit * 1.001, "rate after the jump = " + r.MaxRate);
        }

        [Test]
        public void ANonPositiveStep_DoesNothing()
        {
            var arc = new ArcFlight(new Vector3(0, (float)Radius + 2f, 0), Vector3.up, Speed, PeakRatio, TurnLimit);
            Vector3 before = arc.LocalPosition;
            Assert.IsFalse(arc.Step(0, OnSurface(.1), 2, out double used, out _));
            Assert.AreEqual(0, used); Assert.AreEqual(before, arc.LocalPosition);
            Assert.IsFalse(arc.Step(-1, OnSurface(.1), 2, out used, out _));
            Assert.AreEqual(0, used); Assert.AreEqual(before, arc.LocalPosition);
        }

        [Test]
        public void TheLaunchHeading_BendsInGradually_NotInOneStep()
        {
            // 수직 발사 -> 포물선 기울기: 첫 프레임의 회전은 한도(6도/프레임) 이하이고, 회전율이 0 에서 서서히 올라간다 (먼 사격)
            var rates = new List<double>();
            Vector3 previousMove = default, previous = new Vector3(0, (float)Radius + 2f, 0);
            Fly(5000, 1.0 / 60, 0, 2.0, (i, arc) =>
            {
                Vector3 move = arc.LocalPosition - previous;
                if (previousMove.sqrMagnitude > 1e-8f && move.sqrMagnitude > 1e-8f && rates.Count < 6) rates.Add(Vector3.Angle(previousMove, move) * 60);
                previousMove = move; previous = arc.LocalPosition;
            });
            Assert.GreaterOrEqual(rates.Count, 5);
            Assert.Less(rates[0], 60, "the first frame turns by a tiny angle, not the whole bend");
            for (int i = 1; i < 5; i++) Assert.GreaterOrEqual(rates[i], rates[i - 1] - 1e-6, "the turn rate ramps up while the launch bend begins");
        }

        [Test]
        public void TheDefaultConfig_CarriesTheArcValues_AndTheSpeedAndRangeRulesAreUntouched()
        {
            var c = new MissileLauncherConfig();
            Assert.AreEqual(.2f, c.groundArcPeakRatio); Assert.AreEqual(360f, c.groundTurnSpeedDeg);
            Assert.AreEqual(600f, c.groundFlightSpeed, "12차는 속도를 바꾸지 않는다"); Assert.AreEqual(90f, c.groundLifetime);
            Assert.AreEqual(200f, c.groundLoftMinDistance); Assert.AreEqual(300f, c.groundDirectRange);
            Assert.AreEqual(2.5f, c.reloadSeconds); Assert.AreEqual(300f, c.damage);
        }

        [Test]
        public void Step47_ChangesNoValue_KeepsTheUsersLauncherSettings_AndIsIdempotent()
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 46;
                c.missileLauncher.reloadSeconds = 4f; c.missileLauncher.groundArcPeakRatio = .35f; c.missileLauncher.groundTurnSpeedDeg = 200f; c.missileLauncher.damage = 150f;
                GameConfigMigrations.Apply(c);
                Assert.AreEqual(GameConfigMigrations.LatestVersion, c.schemaVersion);
                Assert.GreaterOrEqual(c.schemaVersion, 47);
                Assert.AreEqual(4f, c.missileLauncher.reloadSeconds); Assert.AreEqual(150f, c.missileLauncher.damage);
                Assert.AreEqual(.35f, c.missileLauncher.groundArcPeakRatio, "사용자가 고친 값은 그대로"); Assert.AreEqual(200f, c.missileLauncher.groundTurnSpeedDeg);
                GameConfigMigrations.Apply(c);
                Assert.AreEqual(.35f, c.missileLauncher.groundArcPeakRatio, "두 번째 적용은 아무것도 바꾸지 않는다");
            }
            finally { UnityEngine.Object.DestroyImmediate(c); }
        }

        [Test]
        public void Schema46AssetWithoutArcFields_DefaultsOnImportAndPreservesExistingLauncherValues()
        {
            string path = "Assets/Settings/__P12Arc_" + Guid.NewGuid().ToString("N") + ".asset";
            string yaml = File.ReadAllText("Assets/Settings/GameConfig.asset");
            yaml = Regex.Replace(yaml, @"(?m)^  schemaVersion: \d+", "  schemaVersion: 46");
            yaml = Regex.Replace(yaml, @"(?m)^    (groundArcPeakRatio|groundTurnSpeedDeg):[^\n]*\n", "");
            yaml = Regex.Replace(yaml, @"(?m)^    groundCruiseHeight: [^\r\n]*", "    groundCruiseHeight: 312.5");
            try
            {
                File.WriteAllText(path, yaml);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var config = AssetDatabase.LoadAssetAtPath<GameConfig>(path);
                Assert.AreEqual(46, config.schemaVersion);
                string originalLauncher = JsonUtility.ToJson(config.missileLauncher);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 46, GameConfigMigrations.Apply(config), "46 이후의 모든 단계(47 + 이후 단계)가 적용된다");
                Assert.AreEqual(GameConfigMigrations.LatestVersion, config.schemaVersion);
                Assert.AreEqual(.2f, config.missileLauncher.groundArcPeakRatio);
                Assert.AreEqual(360f, config.missileLauncher.groundTurnSpeedDeg);
                Assert.AreEqual(312.5f, config.missileLauncher.groundCruiseHeight);
                Assert.AreEqual(originalLauncher, JsonUtility.ToJson(config.missileLauncher));
                Assert.AreEqual(0, GameConfigMigrations.Apply(config));
            }
            finally { AssetDatabase.DeleteAsset(path); }
        }
    }
}
