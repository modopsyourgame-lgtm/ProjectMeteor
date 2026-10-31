using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 포탑 조준 기준 (2차 3단계): 같은 장면에서 모드별로 다른 운석을 조준 / 표적을 매 틱 다시 고름 / 실제 낙하와 일치 / 실제 사격 / T키 / 새 포탑의 config 기본값.
    /// 기하: 포탑은 지표 위(행성 반지름 6000m)에 서 있고 운석은 포탑 위 고도(m)와 수평 거리(m)로 놓는다. 운석은 Update 가 돌지 않는 [Test] 안에서는 제자리에 있다.
    /// </summary>
    public class TurretTargetingPlayTests
    {
        TestWorld world;

        [TearDown]
        public void TearDown() => world?.Dispose();

        // ── 도우미 ──────────────────────────────────────────────

        /// <summary>도착 순서 판정에 쓰는 독립 계산: 운석 중심에서 행성 중심까지 거리(double 성분 계산)에서 (행성 반지름 + 운석 반지름)을 뺀 값 / 낙하 속도</summary>
        static double ExpectedSeconds(TestWorld w, Meteor m)
        {
            Vector3 p = m.transform.position - w.Planet.Center;
            double d = Math.Sqrt((double)p.x * p.x + (double)p.y * p.y + (double)p.z * p.z);
            return Math.Max(0.0, (d - (w.Planet.Radius + m.Settings.visualRadius)) / m.Settings.fallSpeed);
        }

        static float MuzzleDistance(Turret t, Meteor m) => Vector3.Distance(t.MuzzleWorldPosition, m.transform.position);

        /// <summary>포탑 base 위 고도 altitude(m), 포탑 앞쪽(forward) 수평 거리 horizontal(m) 지점에 운석을 둔다</summary>
        Meteor MeteorAbove(Turret turret, MeteorSize size, float altitude, float horizontal = 0f)
        {
            Vector3 p = turret.transform.position + turret.transform.up * altitude + turret.transform.forward * horizontal;
            return world.SpawnMeteor(size, p);
        }

        /// <summary>전력 없이 지표에 선 포탑 둘(5m 간격). 쏘지 않고 조준만 한다. a = 기준점 위치, b = 오른쪽으로 6m</summary>
        void TwoUnpoweredTurrets(out Turret a, out Turret b)
        {
            a = world.SpawnTurret(TestWorld.Dir(0f, 90f));
            b = world.SpawnTurret(world.Offset(TestWorld.Dir(0f, 90f), 6f, Vector3.right));
        }

        // ── 같은 장면에서 모드별로 다른 운석 ───────────────────

        [Test]
        public void TwoTurrets_NearestAndEarliestImpact_AimAtDifferentMeteors_InTheSameScene()
        {
            world = TestWorld.Create();
            TwoUnpoweredTurrets(out Turret turretA, out Turret turretB);
            turretA.TargetMode = TurretTargetMode.Nearest;
            turretB.TargetMode = TurretTargetMode.EarliestImpact;

            Meteor slowHigh = MeteorAbove(turretA, MeteorSize.Large, 30f);          // 가까움, 느림(20m/s), 높음
            Meteor fastLow = MeteorAbove(turretA, MeteorSize.Small, 12f, 50f);      // 멀음, 빠름(45m/s), 낮음

            double secondsSlow = ExpectedSeconds(world, slowHigh);
            double secondsFast = ExpectedSeconds(world, fastLow);
            Assert.That(slowHigh.SecondsToImpact, Is.EqualTo(secondsSlow).Within(1e-3), "Meteor.SecondsToImpact = 접촉 판정 식");
            Assert.That(fastLow.SecondsToImpact, Is.EqualTo(secondsFast).Within(1e-3));
            Assert.Greater(secondsSlow, secondsFast, "구성: 빠르고 낮은 운석이 먼저 닿는다");
            Assert.Less(MuzzleDistance(turretA, slowHigh), MuzzleDistance(turretA, fastLow), "구성: 느린 운석이 포탑 A 에 더 가깝다");
            Assert.Less(MuzzleDistance(turretB, slowHigh), MuzzleDistance(turretB, fastLow), "구성: 느린 운석이 포탑 B 에도 더 가깝다");
            float aToSlow = MuzzleDistance(turretA, slowHigh), aToFast = MuzzleDistance(turretA, fastLow);
            float bToSlow = MuzzleDistance(turretB, slowHigh), bToFast = MuzzleDistance(turretB, fastLow);

            turretA.Tick(0.01f);
            turretB.Tick(0.01f);
            Assert.AreSame(slowHigh, turretA.Target, "포탑 A(Nearest) = 가까운 운석");
            Assert.AreSame(fastLow, turretB.Target, "포탑 B(EarliestImpact) = 먼저 닿을 운석");
            Assert.AreNotSame(turretA.Target, turretB.Target);

            // 포신이 돌아 총구 위치가 움직여도 표적이 흔들리지 않는다
            for (int i = 0; i < 60; i++)
            {
                turretA.Tick(1f / 60f);
                turretB.Tick(1f / 60f);
                Assert.AreSame(slowHigh, turretA.Target, "틱 " + i);
                Assert.AreSame(fastLow, turretB.Target, "틱 " + i);
            }

            // 모드는 포탑마다 따로: 서로 바꾸면 표적도 서로 바뀐다
            turretA.TargetMode = TurretTargetMode.EarliestImpact;
            turretB.TargetMode = TurretTargetMode.Nearest;
            turretA.Tick(0.01f);
            turretB.Tick(0.01f);
            Assert.AreSame(fastLow, turretA.Target);
            Assert.AreSame(slowHigh, turretB.Target);

            Metric.Log($"포탑 두 기준 조준: 운석 '느림' 지표까지 {secondsSlow:F4}초(Meteor.SecondsToImpact {slowHigh.SecondsToImpact:F4}초) / '빠름' {secondsFast:F4}초({fastLow.SecondsToImpact:F4}초), 총구 거리 A→느림 {aToSlow:F4}m A→빠름 {aToFast:F4}m B→느림 {bToSlow:F4}m B→빠름 {bToFast:F4}m -> A(Nearest)='느림', B(EarliestImpact)='빠름' (60틱 동안 유지), 기준을 서로 바꾸면 A='빠름' B='느림'");
        }

        // ── 표적을 매 틱 다시 고른다 (스티키 표적 제거) ─────────

        [Test]
        public void Nearest_SwitchesToACloserMeteorThatAppears_AndBackWhenItLeavesTheRange()
        {
            world = TestWorld.Create();
            Turret turret = world.SpawnTurret(TestWorld.Dir(0f, 90f));
            float range = world.Config.turret.range;

            Meteor first = MeteorAbove(turret, MeteorSize.Large, 40f);
            float firstDistance = MuzzleDistance(turret, first);
            turret.Tick(0.01f);
            Assert.AreSame(first, turret.Target);

            Meteor closer = MeteorAbove(turret, MeteorSize.Large, 20f, 5f);
            float closerDistance = MuzzleDistance(turret, closer);
            Assert.Less(closerDistance, firstDistance);
            turret.Tick(0.01f);
            Assert.AreSame(closer, turret.Target, "더 가까운 운석이 나타나면 붙들고 있던 표적을 놓고 그쪽으로 (이전 방식은 첫 표적을 유지했다)");

            closer.transform.position = turret.transform.position + turret.transform.up * (range + 30f);
            turret.Tick(0.01f);
            Assert.AreSame(first, turret.Target, "가까운 운석이 사거리 밖으로 나가면 다시 첫 운석");

            first.TakeDamage(1e9f);
            Assert.IsFalse(first.IsAlive);
            turret.Tick(0.01f);
            Assert.IsNull(turret.Target, "사거리 안에 표적이 될 운석이 없다");
            Metric.Log($"Nearest 매 틱 재선정: 첫 표적(총구에서 {firstDistance:F4}m) -> 더 가까운 운석 등장({closerDistance:F4}m, 표적 교체) -> 사거리 {range}m 밖으로 이동(첫 운석으로 복귀) -> 첫 운석 격추(표적 null)");
        }

        [Test]
        public void EarliestImpact_SwitchesToAMeteorThatWillLandSooner_AndBackWhenItLeavesTheRange()
        {
            world = TestWorld.Create();
            Turret turret = world.SpawnTurret(TestWorld.Dir(0f, 90f));
            turret.TargetMode = TurretTargetMode.EarliestImpact;
            float range = world.Config.turret.range;

            Meteor slow = MeteorAbove(turret, MeteorSize.Large, 30f);
            turret.Tick(0.01f);
            Assert.AreSame(slow, turret.Target);

            Meteor sooner = MeteorAbove(turret, MeteorSize.Small, 10f, 40f); // 더 멀리 있지만 더 낮고 빠르다
            float slowSeconds = slow.SecondsToImpact, soonerSeconds = sooner.SecondsToImpact;
            float slowDistance = MuzzleDistance(turret, slow), soonerDistance = MuzzleDistance(turret, sooner);
            Assert.Less(soonerSeconds, slowSeconds);
            Assert.Greater(soonerDistance, slowDistance);
            turret.Tick(0.01f);
            Assert.AreSame(sooner, turret.Target, "먼저 닿을 운석이 나타나면 그쪽으로");

            sooner.transform.position = turret.transform.position + turret.transform.up * (range + 30f);
            turret.Tick(0.01f);
            Assert.AreSame(slow, turret.Target, "사거리 밖으로 나가면 다시 첫 운석");
            Metric.Log($"EarliestImpact 매 틱 재선정: 첫 표적 {slowSeconds:F4}초(총구 {slowDistance:F4}m) -> 더 일찍 닿을 운석 등장({soonerSeconds:F4}초, 총구 {soonerDistance:F4}m 로 더 멂) 표적 교체 -> 사거리 {range}m 밖으로 이동(첫 운석으로 복귀)");
        }

        // ── 표적 흔들림 (실제 포탑: 포신이 돌면 총구 = 선택 기준점도 움직인다) ──

        [TestCase(TurretTargetMode.Nearest)]
        [TestCase(TurretTargetMode.EarliestImpact)]
        public void WithTwoMeteorsOfEqualRank_TheRealTurretDoesNotFlipFlop_WhileTheBarrelTurns(TurretTargetMode mode)
        {
            // 포탑 중심에서 좌우로 같은 거리(30m)에 같은 크기·높이의 운석 둘 -> 두 모드 모두 거의 동률이다.
            // 총구는 포신 끝(머리에서 1.85m 앞)이라 포신이 한쪽으로 돌면 그쪽이 더 가까워진다: 처음 고른 쪽이 계속 유지돼야 한다(양의 되먹임).
            world = TestWorld.Create();
            Turret turret = world.SpawnTurret(TestWorld.Dir(0f, 90f));
            turret.TargetMode = mode;
            Vector3 right = turret.transform.right;
            Meteor left = world.SpawnMeteor(MeteorSize.Medium, turret.transform.position + turret.transform.up * 20f - right * 30f);
            Meteor rightMeteor = world.SpawnMeteor(MeteorSize.Medium, turret.transform.position + turret.transform.up * 20f + right * 30f);
            Vector3 muzzleStart = turret.MuzzleWorldPosition;

            turret.Tick(1f / 60f);
            Meteor first = turret.Target;
            Assert.IsNotNull(first);
            int switches = 0;
            for (int i = 0; i < 240; i++)
            {
                Meteor before = turret.Target;
                turret.Tick(1f / 60f);
                if (turret.Target != before) switches++;
            }
            float muzzleShift = Vector3.Distance(muzzleStart, turret.MuzzleWorldPosition);
            Assert.AreEqual(0, switches, "처음 고른 표적을 계속 유지한다");
            Assert.AreSame(first, turret.Target);
            Assert.Greater(muzzleShift, 1f, "포신이 실제로 돌아 총구가 움직였다 (이 점검의 전제)");
            Metric.Log($"실제 포탑 표적 흔들림({mode}): 좌우 30m 동률 운석 둘, 240틱(4초) 동안 표적 전환 {switches}회, 총구 이동 {muzzleShift:F4}m, 선택 '{(first == left ? "왼쪽" : first == rightMeteor ? "오른쪽" : "?")}'");
        }

        // ── 비용: 표적을 매 틱 다시 고르면 틱마다 모든 운석을 훑는다 ──

        [Test]
        public void ReselectingEveryTick_CostsLittle_WithManyTurretsAndMeteors()
        {
            world = TestWorld.Create();
            const int turretCount = 10, meteorCount = 240, frames = 200;
            Vector3 center = TestWorld.Dir(0f, 90f);
            var turrets = new Turret[turretCount];
            for (int i = 0; i < turretCount; i++) turrets[i] = world.SpawnTurret(world.Offset(center, i * 10f, Vector3.right));
            // 운석 240개: 절반은 포탑 근처 낮은 고도(5~60m, 일부가 사거리 안), 나머지는 높은 고도(웨이브 생성 고도 8000m 까지)
            for (int i = 0; i < meteorCount; i++)
            {
                Vector3 dir = world.Offset(center, (i % 24) * 6f - 20f, Vector3.right);
                float altitude = i % 2 == 0 ? 5f + (i % 12) * 5f : 100f + i * 33f;
                world.SpawnMeteor((MeteorSize)(i % 3), world.Planet.Center + dir * (world.Planet.Radius + altitude));
            }
            Assert.AreEqual(meteorCount, Meteor.Active.Count);

            double[] msPerFrame = new double[2];
            int[] withTarget = new int[2];
            var modes = new[] { TurretTargetMode.Nearest, TurretTargetMode.EarliestImpact };
            for (int m = 0; m < modes.Length; m++)
            {
                foreach (Turret t in turrets) t.TargetMode = modes[m];
                for (int f = 0; f < 20; f++) foreach (Turret t in turrets) t.Tick(1f / 60f); // 워밍업
                var watch = System.Diagnostics.Stopwatch.StartNew();
                for (int f = 0; f < frames; f++) foreach (Turret t in turrets) t.Tick(1f / 60f);
                watch.Stop();
                msPerFrame[m] = watch.Elapsed.TotalMilliseconds / frames;
                foreach (Turret t in turrets) if (t.Target != null) withTarget[m]++;
            }
            Assert.Greater(withTarget[0], 0, "구성: 표적을 가진 포탑이 있어야 비용이 의미 있다");
            Assert.Less(msPerFrame[0], 5.0, "Nearest: 포탑 10개 x 운석 240개 한 프레임");
            Assert.Less(msPerFrame[1], 5.0, "EarliestImpact: 포탑 10개 x 운석 240개 한 프레임");
            Metric.Log($"표적 매 틱 재선정 비용(포탑 {turretCount}개 x 운석 {meteorCount}개, 에디터 PlayMode 테스트 {frames}프레임 평균): Nearest 프레임당 {msPerFrame[0]:F4}ms (포탑당 {msPerFrame[0] / turretCount * 1000.0:F2}µs, 표적 있는 포탑 {withTarget[0]}개), EarliestImpact 프레임당 {msPerFrame[1]:F4}ms (포탑당 {msPerFrame[1] / turretCount * 1000.0:F2}µs, 표적 있는 포탑 {withTarget[1]}개)");
        }

        // ── Meteor.SecondsToImpact ─────────────────────────────

        [Test]
        public void Meteor_SecondsToImpact_FollowsTheFall_TheExternalMove_AndTheEnd()
        {
            world = TestWorld.Create();
            Planet planet = world.Planet;
            Vector3 up = Vector3.up;
            Meteor meteor = world.SpawnMeteor(MeteorSize.Large, planet.Center + up * (planet.Radius + 100f));
            MeteorConfig ms = meteor.Settings;

            double start = ExpectedSeconds(world, meteor);
            Assert.That(start, Is.EqualTo((100.0 - ms.visualRadius) / ms.fallSpeed).Within(1e-3), "고도 100m: (100 - 운석 반지름) / 낙하 속도");
            Assert.That(meteor.SecondsToImpact, Is.EqualTo(start).Within(1e-3));

            meteor.Advance(1f);
            Assert.That(meteor.SecondsToImpact, Is.EqualTo(start - 1.0).Within(1e-3), "1초 낙하하면 남은 시간이 정확히 1초 줄어든다");

            meteor.transform.position = planet.Center + up * (planet.Radius + 50f); // 외부 이동: 다음 Advance 가 받아들일 위치에서 센다
            double moved = (50.0 - ms.visualRadius) / ms.fallSpeed;
            Assert.That(meteor.SecondsToImpact, Is.EqualTo(moved).Within(1e-3), "옮긴 위치 기준");

            meteor.transform.position = planet.Center + up * (planet.Radius + ms.visualRadius - 1f); // 파고든 위치
            Assert.AreEqual(0f, meteor.SecondsToImpact, "이미 닿았으면 0");

            meteor.transform.position = planet.Center + up * (planet.Radius + 30f);
            double seconds = meteor.SecondsToImpact;
            Assert.IsTrue(meteor.IsTargetable);
            meteor.Advance(1000f); // 지표 충돌
            Assert.IsFalse(meteor.IsAlive);
            Assert.IsFalse(meteor.IsTargetable, "끝난 운석은 표적이 될 수 없다");
            Assert.IsTrue(float.IsPositiveInfinity(meteor.SecondsToImpact), "끝난 운석 = +무한대");

            // 떠 있는 운석(낙하 속도 0)은 닿을 때까지 +무한대
            world.Config.meteors[(int)MeteorSize.Small].fallSpeed = 0f;
            Meteor hover = world.SpawnMeteor(MeteorSize.Small, planet.Center + up * (planet.Radius + 40f));
            Assert.IsTrue(float.IsPositiveInfinity(hover.SecondsToImpact));
            Metric.Log($"Meteor.SecondsToImpact: 고도 100m 대형(20m/s) {start:F4}초 -> 1초 낙하 뒤 {start - 1.0:F4}초, 외부로 고도 50m 로 옮기면 {moved:F4}초, 파고든 위치 0초, 고도 30m 로 옮기면 {seconds:F4}초 -> 지표 충돌 뒤 IsTargetable=false · +무한대, 낙하 속도 0 은 +무한대");
        }

        // ── 실제로 낙하시켜 확인 ───────────────────────────────

        [TestCase(MeteorSize.Large, 30f, 0f, MeteorSize.Small, 12f, 50f, TestName = "RealFall_NearSlowHigh_vs_FarFastLow")]
        [TestCase(MeteorSize.Small, 40f, 0f, MeteorSize.Large, 8f, 45f, TestName = "RealFall_NearFastHigh_vs_FarSlowLow")]
        public void RealFall_TheMeteorChosenByEarliestImpact_IsTheOneThatActuallyLandsFirst(
            MeteorSize nearSize, float nearAltitude, float nearHorizontal, MeteorSize farSize, float farAltitude, float farHorizontal)
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0f); // 행성이 돌면 포탑과 운석의 상대 위치가 변한다: 선택 시점의 기하를 그대로 두려고
            TwoUnpoweredTurrets(out Turret nearestTurret, out Turret earliestTurret);
            nearestTurret.TargetMode = TurretTargetMode.Nearest;
            earliestTurret.TargetMode = TurretTargetMode.EarliestImpact;
            Meteor near = MeteorAbove(nearestTurret, nearSize, nearAltitude, nearHorizontal);
            Meteor far = MeteorAbove(nearestTurret, farSize, farAltitude, farHorizontal);
            Assert.Less(MuzzleDistance(nearestTurret, near), MuzzleDistance(nearestTurret, far), "구성: near 가 총구에 더 가깝다");
            Assert.Less(MuzzleDistance(earliestTurret, near), MuzzleDistance(earliestTurret, far));

            nearestTurret.Tick(0.01f);
            earliestTurret.Tick(0.01f);
            Meteor nearestPick = nearestTurret.Target;
            Meteor earliestPick = earliestTurret.Target;
            double predictedNear = ExpectedSeconds(world, near);
            double predictedFar = ExpectedSeconds(world, far);
            float nearestPickDistance = MuzzleDistance(nearestTurret, nearestPick);   // 낙하(충돌 처리) 전에 재 둔다
            float earliestPickDistance = MuzzleDistance(earliestTurret, earliestPick);
            string nearLabel = near.Settings.label, farLabel = far.Settings.label;
            Assert.AreSame(near, nearestPick, "Nearest 는 가까운 운석");
            Assert.AreSame(far, earliestPick, "EarliestImpact 는 (멀지만) 먼저 닿을 운석");
            Assert.AreNotSame(nearestPick, earliestPick);
            Assert.Less(predictedFar, predictedNear, "구성: 먼 운석이 먼저 닿는다");

            // 실제 낙하: 두 운석을 끝까지 빨리 감아 어느 쪽이 먼저 지표에 닿는지 (끝난 시각의 시뮬레이션 시계와 함께) 기록한다
            DropZoneTestUtil.Clock = 0.0;
            using (var recorder = new EndRecorder(world.Planet))
            {
                DropZoneTestUtil.FastFall(world.Planet);
                Assert.AreEqual(2, recorder.Records.Count);
                EndRecorder.Record firstLanded = recorder.Records[0];
                EndRecorder.Record secondLanded = recorder.Records[1];

                Assert.IsTrue(firstLanded.End.Impacted && secondLanded.End.Impacted, "두 운석 모두 지표에 닿아 끝난다");
                Assert.AreSame(earliestPick, firstLanded.End.Meteor, "EarliestImpact 가 고른 운석이 실제로 먼저 지표에 닿는다");
                Assert.AreSame(nearestPick, secondLanded.End.Meteor, "Nearest 가 고른 운석은 나중에 닿는다");
                Assert.That(firstLanded.Time, Is.EqualTo(predictedFar).Within(2e-3), "먼저 닿은 시각 = SecondsToImpact 예측");
                Assert.That(secondLanded.Time, Is.EqualTo(predictedNear).Within(2e-3), "나중에 닿은 시각 = SecondsToImpact 예측");
                Metric.Log($"실제 낙하 순서({nearLabel} 고도 {nearAltitude}m 수평 {nearHorizontal}m vs {farLabel} 고도 {farAltitude}m 수평 {farHorizontal}m): Nearest 선택 '{nearLabel}'(총구 {nearestPickDistance:F4}m 예측 {predictedNear:F4}초), EarliestImpact 선택 '{farLabel}'(총구 {earliestPickDistance:F4}m 예측 {predictedFar:F4}초) -> 실제로 먼저 닿은 쪽 '{firstLanded.End.Size}' {firstLanded.Time:F4}초, 나중 '{secondLanded.End.Size}' {secondLanded.Time:F4}초");
            }
        }

        // ── 실제 사격 ──────────────────────────────────────────

        [TestCase(TurretTargetMode.Nearest)]
        [TestCase(TurretTargetMode.EarliestImpact)]
        public void ThePoweredTurret_FiresAtTheMeteorItsModeChose(TurretTargetMode mode)
        {
            // 체력은 float 이라 1e9 에서는 5 피해가 반올림으로 사라진다(ULP 64). 몇 초 쏴도 안 죽고 피해가 보이도록 1e5 로 둔다.
            world = TestWorld.Create(c => { c.meteors[0].health = 1e5f; c.meteors[2].health = 1e5f; });
            Turret turret = world.SpawnTurret(TestWorld.Dir(0f, 90f));
            world.Gm.Power.Connect(world.SpawnExtractor(TestWorld.Dir(40f, 80f), 2, 1), turret);
            turret.TargetMode = mode;
            Meteor slowHigh = MeteorAbove(turret, MeteorSize.Large, 30f);
            Meteor fastLow = MeteorAbove(turret, MeteorSize.Small, 12f, 50f);
            float slowBefore = slowHigh.Health, fastBefore = fastLow.Health;

            for (int i = 0; i < 100; i++) turret.Tick(0.02f);

            float slowDamage = slowBefore - slowHigh.Health;
            float fastDamage = fastBefore - fastLow.Health;
            if (mode == TurretTargetMode.Nearest)
            {
                Assert.Greater(slowDamage, 0f, "Nearest: 가까운 운석을 맞춘다");
                Assert.AreEqual(0f, fastDamage, "Nearest: 먼저 닿을 운석은 건드리지 않는다");
            }
            else
            {
                Assert.Greater(fastDamage, 0f, "EarliestImpact: 먼저 닿을 운석을 맞춘다");
                Assert.AreEqual(0f, slowDamage, "EarliestImpact: 가까운 운석은 건드리지 않는다");
            }
            Assert.Greater(turret.ShotsFired, 0);
            Metric.Log($"포탑 사격({mode}): 2초간 {turret.ShotsFired}발 -> 가깝고 느린 운석 피해 {slowDamage}, 멀고 빠른 운석 피해 {fastDamage}");
        }

        // ── 새 포탑의 기본값 ───────────────────────────────────

        [TestCase(TurretTargetMode.Nearest)]
        [TestCase(TurretTargetMode.EarliestImpact)]
        public void NewTurrets_StartWithTheConfigDefault_OnBothConstructionPaths(TurretTargetMode configured)
        {
            world = TestWorld.Create(c => c.turret.defaultTargetMode = configured);
            TestWorld.Fund(world.Gm.Wallet, 500, 500);

            Turret spawned = world.SpawnTurret(TestWorld.Dir(0f, 90f)); // 프리팹을 바로 세운 경로
            TurretTargetMode spawnedStart = spawned.TargetMode;
            Assert.AreEqual(configured, spawnedStart);

            // 건설 경로(배치 판정 + BuildingService.Place): 비스듬히 위에서 지표를 내려다보는 광선
            Vector3 normal = TestWorld.Dir(120f, 10f);
            Vector3 target = world.SurfacePoint(normal);
            Vector3 tangent = Vector3.ProjectOnPlane(Vector3.up, normal).normalized;
            Vector3 origin = target + normal * 30f + tangent * 20f;
            Placement p = world.Gm.Buildings.Evaluate(new Ray(origin, (target - origin).normalized), null, Vector3.forward, BuildingKind.Turret);
            Assert.AreEqual(PlaceResult.Ok, p.Result);
            var built = (Turret)world.Gm.Buildings.Place(BuildingKind.Turret, p);
            Assert.IsNotNull(built);
            TurretTargetMode builtStart = built.TargetMode;
            Assert.AreEqual(configured, builtStart);

            // 한 포탑의 기준을 바꿔도 설정과 다른 포탑, 나중에 짓는 포탑에는 영향이 없다
            spawned.TargetMode = TargetSelector.Next(spawned.TargetMode);
            Assert.AreNotEqual(configured, spawned.TargetMode);
            Assert.AreEqual(configured, world.Config.turret.defaultTargetMode);
            Assert.AreEqual(configured, built.TargetMode, "다른 포탑은 그대로");
            Turret later = world.SpawnTurret(TestWorld.Dir(240f, 10f));
            Assert.AreEqual(configured, later.TargetMode, "나중에 지은 포탑도 설정의 기본값으로 시작");
            Metric.Log($"새 포탑 기본 조준 기준: 설정 {configured} -> 직접 세운 포탑 {spawnedStart}, 건설 경로(Place) 포탑 {builtStart}; 직접 세운 포탑을 {spawned.TargetMode} 로 바꾼 뒤에도 설정 {world.Config.turret.defaultTargetMode} / 건설 경로 포탑 {built.TargetMode} / 나중에 지은 포탑 {later.TargetMode}");
        }

        [Test]
        public void TheRealConfigAsset_MakesNewTurretsStartAsNearest()
        {
            world = TestWorld.Create(); // GameConfig.asset 의 복사본
            Assert.AreEqual(TurretTargetMode.Nearest, world.Config.turret.defaultTargetMode, "에셋 값 = 가장 가까운 운석");
            Turret turret = world.SpawnTurret(TestWorld.Dir(0f, 90f));
            Assert.AreEqual(TurretTargetMode.Nearest, turret.TargetMode);
            Metric.Log($"GameConfig.asset 기준 새 포탑: 기본 조준 기준 {world.Config.turret.defaultTargetMode}, 새로 세운 포탑 {turret.TargetMode}");
        }

        // ── T키 ────────────────────────────────────────────────

        [UnityTest]
        public IEnumerator PressingT_CyclesTheModeOfTheAimedTurretOnly_AndDoesNothingForOtherBuildingsOrNothing()
        {
            world = TestWorld.Create();
            var input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var interactor = player.GetComponent<PlayerInteractor>();
            var rig = player.GetComponent<PlayerCameraRig>();
            var build = player.GetComponent<BuildController>();
            Vector3 forward = player.transform.forward;
            Vector3 aimedDirection = world.Offset(Vector3.up, 6f, forward);
            Turret aimed = world.SpawnTurret(aimedDirection);                          // 정면 6m
            Turret other = world.SpawnTurret(world.Offset(Vector3.up, 12f, -forward));  // 등 뒤
            other.TargetMode = TurretTargetMode.EarliestImpact;                         // 조준한 포탑과 다른 값에서 시작: 둘 다 바뀌는 오류를 잡으려고
            GameManager gm = world.Gm;

            yield return null;
            yield return null; // 카메라 배치 -> 조준 대상 갱신
            Assert.AreSame(aimed, interactor.AimedBuilding, "정면 6m 앞의 포탑을 바라보고 있다");
            Assert.AreEqual(TurretTargetMode.Nearest, aimed.TargetMode);

            // T 를 누르지 않으면 아무 일도 없다
            gm.Toast("대기");
            yield return null;
            Assert.AreEqual(TurretTargetMode.Nearest, aimed.TargetMode);
            Assert.AreEqual("대기", gm.ToastText);

            // T: Nearest -> EnemyFirst
            input.TargetModePressed = true;
            yield return null;
            input.TargetModePressed = false;
            Assert.AreEqual(TurretTargetMode.EnemyFirst, aimed.TargetMode, "T 1회");
            Assert.AreEqual(TurretTargetMode.EarliestImpact, other.TargetMode, "다른 포탑은 안 바뀐다");
            Assert.AreEqual("포탑 조준 기준: 적 우선", gm.ToastText);
            Assert.IsTrue(gm.ToastVisible);

            // T: EnemyFirst -> EarliestImpact
            input.TargetModePressed = true;
            yield return null;
            input.TargetModePressed = false;
            Assert.AreEqual(TurretTargetMode.EarliestImpact, aimed.TargetMode, "T 2회");
            Assert.AreEqual(TurretTargetMode.EarliestImpact, other.TargetMode, "다른 포탑은 안 바뀐다");
            Assert.AreEqual("포탑 조준 기준: 운석 우선", gm.ToastText);

            input.TargetModePressed = true;
            yield return null;
            input.TargetModePressed = false;
            Assert.AreEqual(TurretTargetMode.Nearest, aimed.TargetMode, "T 3회: 제자리");
            Assert.AreEqual(TurretTargetMode.EarliestImpact, other.TargetMode, "다른 포탑은 안 바뀐다");
            Assert.AreEqual("포탑 조준 기준: 가장 가까운 것", gm.ToastText);

            // 누르고 있지 않은 프레임에는 계속 가만히 있다
            yield return null;
            yield return null;
            Assert.AreEqual(TurretTargetMode.Nearest, aimed.TargetMode);

            // 건설 메뉴가 열려 있고 전선 도구를 든 채로도 T 는 포탑 기준만 바꾼다 (도구 상태 · U 와 충돌하지 않는다)
            build.OpenMenu();
            build.SelectTool(BuildTool.Wire);
            yield return null;
            int walletBefore = gm.Wallet.Amount;
            input.UpgradePressed = true; // U: 포탑은 업그레이드 대상이 아니다 -> 기준도 건드리지 않는다
            yield return null;
            input.UpgradePressed = false;
            Assert.AreEqual(TurretTargetMode.Nearest, aimed.TargetMode, "U 는 조준 기준과 무관");
            input.TargetModePressed = true;
            yield return null;
            input.TargetModePressed = false;
            Assert.AreEqual(TurretTargetMode.EnemyFirst, aimed.TargetMode, "메뉴가 열려 있어도 T 는 동작");
            Assert.AreEqual(BuildTool.Wire, build.Tool, "T 는 도구 상태를 바꾸지 않는다");
            Assert.IsTrue(build.MenuOpen);
            Assert.IsNull(build.WireFirst, "T 로 전선 선택이 일어나지 않는다");
            Assert.AreEqual(walletBefore, gm.Wallet.Amount, "T 와 U 는 자원을 쓰지 않는다");
            build.CloseMenu();

            // 포탑이 아닌 건물을 바라볼 때: 아무 일도 없다
            aimed.Dismantle();
            yield return null;
            yield return null;
            Extractor extractor = world.SpawnExtractor(aimedDirection, 1, 1);
            yield return null;
            yield return null;
            Assert.AreSame(extractor, interactor.AimedBuilding, "같은 자리에 추출기를 세웠다");
            gm.Toast("대기");
            input.TargetModePressed = true;
            yield return null;
            input.TargetModePressed = false;
            Assert.AreEqual(TurretTargetMode.EarliestImpact, other.TargetMode, "추출기를 보고 누르면 어떤 포탑도 안 바뀐다");
            Assert.AreEqual("대기", gm.ToastText, "알림도 없다");
            Assert.AreEqual(1, extractor.Level, "T 는 업그레이드가 아니다");

            // 아무것도 안 볼 때(하늘): 아무 일도 없다
            rig.SetPitch(70f);
            yield return null;
            yield return null;
            Assert.IsNull(interactor.AimedBuilding);
            input.TargetModePressed = true;
            yield return null;
            input.TargetModePressed = false;
            Assert.AreEqual(TurretTargetMode.EarliestImpact, other.TargetMode, "하늘을 보고 누르면 아무 일도 없다");
            Assert.AreEqual("대기", gm.ToastText);
            Metric.Log("T키 조준 기준 전환: Nearest -> EnemyFirst -> EarliestImpact -> Nearest; 등 뒤 포탑 유지, 메뉴/도구/자원 불변, 추출기/하늘 무동작");
        }
    }
}
