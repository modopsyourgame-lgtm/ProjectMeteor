using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 레이저 (2차 4단계): 지속 빔의 누적 피해 = 초당 피해 x 시간 x 전력 효율 / 빔을 유지하는 동안에만 소비전력(전력망 합산이 상태에 따라 바뀌어도 맞는다) /
    /// 전력이 없을 때 깜박이지 않음 / 사거리 / 빔 표시. [Test] 안에서는 Update 가 돌지 않으므로 laser.Tick(dt) 를 직접 부른다.
    /// 운석 체력은 5000 (float 한 칸 0.0005) 으로 두어 누적 피해를 정확히 잰다.
    /// </summary>
    public class LaserPlayTests
    {
        TestWorld world;

        [TearDown]
        public void TearDown() => world?.Dispose();

        static readonly Vector3 LaserDir = new Vector3(0f, 1f, 0f);

        struct LaserRun
        {
            public float Efficiency;
            public double Dealt;      // 운석 체력에서 읽은 실제 감소량
            public double Expected;   // 초당 피해 x 시간 x 효율
            public double Reported;   // 레이저가 센 피해 합계
            public int Ticks;
            public float Seconds;
        }

        /// <summary>
        /// 레이저 한 대가 정지한 대형 운석(체력 meteorHealth, 고도 40m)을 seconds 초 동안 쏜다. extractorLevel 0 이면 전력 없음.
        /// consumption &gt; 0 이면 레이저 소비전력을 그 값으로 바꾼다 (추출기 Lv1 생산 10 에 대해 효율 10/소비 를 만들려고).
        /// </summary>
        LaserRun Run(int extractorLevel, float consumption, float dt, float seconds, float meteorHealth = 5000f)
        {
            world?.Dispose();
            world = TestWorld.Create(c =>
            {
                c.meteors[2].health = meteorHealth;
                c.meteors[2].fallSpeed = 0f;
                if (consumption > 0f) c.laser.energyConsumption = consumption;
                c.energy.outputByTier[0] = 10f; // 부분 효율별 누적 피해를 비교하는 시험 공급량.
            });
            Laser laser = world.SpawnLaser(LaserDir);
            if (extractorLevel > 0) world.Gm.Power.Connect(world.SpawnExtractor(TestWorld.Dir(40f, 80f), extractorLevel == 5 ? 2 : 1, 1), laser);
            Meteor meteor = world.SpawnMeteor(MeteorSize.Large, laser.transform.position + laser.transform.up * 40f);
            float before = meteor.Health;

            int ticks = Mathf.RoundToInt(seconds / dt);
            float efficiency = 0f;
            for (int i = 0; i < ticks; i++)
            {
                laser.Tick(dt);
                if (i == 0) efficiency = laser.Efficiency; // 교전이 시작되어 소비전력이 반영된 뒤의 충족률
            }
            return new LaserRun
            {
                Efficiency = efficiency,
                Dealt = before - meteor.Health,
                Expected = (double)world.Config.laser.damagePerSecond * ticks * dt * efficiency,
                Reported = laser.TotalDamageDealt,
                Ticks = ticks,
                Seconds = ticks * dt,
            };
        }

        // ── 누적 피해 ───────────────────────────────────────────

        [Test]
        public void AccumulatedDamage_IsDamagePerSecond_TimesTime_TimesEfficiency()
        {
            // (a) 효율 100%, 프레임 길이 0.0625초(정확한 이진수): 틱당 2.5 를 80번 -> 오차 0
            LaserRun a = Run(5, 0f, 0.0625f, 5f);
            Assert.AreEqual(1f, a.Efficiency, 1e-6f);
            Assert.AreEqual(200.0, a.Expected, 1e-9);
            Assert.AreEqual(a.Expected, a.Dealt, 1e-6, "dps 40 x 5초 = 200 (정확한 이진수 틱이라 float 오차 없음)");
            Assert.AreEqual(a.Expected, a.Reported, 1e-6);

            // (b) 효율 100%, 실제 프레임 길이 1/60초 x 300틱
            LaserRun b = Run(5, 0f, 1f / 60f, 5f);
            Assert.AreEqual(b.Expected, b.Dealt, 0.5, "float 체력 반올림 누적 오차는 0.5 이내");
            Assert.AreEqual(b.Expected, b.Reported, 0.01);

            // (c) 효율 50% (소비 20 / 생산 10)
            LaserRun c = Run(1, 20f, 1f / 60f, 5f);
            Assert.AreEqual(0.5f, c.Efficiency, 1e-6f);
            Assert.AreEqual(100.0, c.Expected, 0.01);
            Assert.AreEqual(c.Expected, c.Dealt, 0.5, "dps 40 x 5초 x 0.5 = 100");

            // (d) 기본 소비(18)에 추출기 Lv1(10): 충족률 10/18
            LaserRun d = Run(1, 0f, 1f / 60f, 5f);
            Assert.AreEqual(10f / 18f, d.Efficiency, 1e-5f);
            Assert.AreEqual(40.0 * 5.0 * (10.0 / 18.0), d.Expected, 0.01);
            Assert.AreEqual(d.Expected, d.Dealt, 0.5);

            // (e) 전력 없음: 피해 0
            LaserRun e = Run(0, 0f, 1f / 60f, 5f);
            Assert.AreEqual(0f, e.Efficiency);
            Assert.AreEqual(0.0, e.Dealt, "전력이 없으면 피해 0");
            Assert.AreEqual(0.0, e.Reported);

            Metric.Log($"레이저 누적 피해(초당 피해 40, 대형 운석 체력 5000, 5초): 효율 100%·틱 0.0625초 -> 실제 {a.Dealt} 기대 {a.Expected} 오차 {Math.Abs(a.Dealt - a.Expected):E2} / 효율 100%·틱 1/60초({b.Ticks}틱) -> 실제 {b.Dealt:F4} 기대 {b.Expected:F4} 오차 {Math.Abs(b.Dealt - b.Expected):F4} (레이저가 센 합계 {b.Reported:F4}) / 효율 {c.Efficiency:P1} -> 실제 {c.Dealt:F4} 기대 {c.Expected:F4} 오차 {Math.Abs(c.Dealt - c.Expected):F4} / 효율 {d.Efficiency:P2} -> 실제 {d.Dealt:F4} 기대 {d.Expected:F4} 오차 {Math.Abs(d.Dealt - d.Expected):F4} / 전력 없음 -> 피해 {e.Dealt}");
        }

        [Test]
        public void ASmallMeteor_MeltsInHealthOverDamagePerSecond_AndTheBeamTurnsOff()
        {
            world = TestWorld.Create(c => { c.meteors[0].fallSpeed = 0f; });
            Laser laser = world.SpawnLaser(LaserDir);
            world.Gm.Power.Connect(world.SpawnExtractor(TestWorld.Dir(40f, 80f), 2, 1), laser);
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, laser.transform.position + laser.transform.up * 30f);
            float health = meteor.Health;
            float dps = world.Config.laser.damagePerSecond;
            const float dt = 1f / 60f;

            int ticks = 0;
            while (meteor.IsAlive && ticks < 600)
            {
                laser.Tick(dt);
                ticks++;
            }
            int expectedTicks = Mathf.CeilToInt(health / (dps * dt));
            Assert.IsFalse(meteor.IsAlive);
            Assert.AreEqual(expectedTicks, ticks, "체력 25 / (초당 40 x 1/60초) = 37.5 -> 38틱");
            Assert.AreEqual(1, world.Gm.Stats.MeteorsShotDown);
            Assert.AreEqual(1, Debris.All.Count, "레이저로 녹여도 격추: 파편이 떨어진다");
            Assert.IsTrue(laser.BeamActive, "죽인 틱에는 빔이 나갔다");

            laser.Tick(dt);
            Assert.IsNull(laser.Target);
            Assert.IsFalse(laser.IsEngaging, "표적이 사라지면 교전이 끝난다");
            Assert.IsFalse(laser.BeamActive);
            Assert.IsFalse(laser.Beam.enabled, "빔이 꺼진다");
            Assert.AreEqual(0f, laser.Consumption, "소비전력도 0");
            Metric.Log($"레이저 소형 운석(체력 {health}): {ticks}틱({ticks * dt:F4}초)에 격추 (기대 {expectedTicks}틱 = ceil({health} / ({dps} x 1/60))), 누적 피해 {laser.TotalDamageDealt:F4}, 다음 틱에 빔 꺼짐·소비 0, 파편 {Debris.All.Count}");
        }

        // ── 소비전력 ────────────────────────────────────────────

        [Test]
        public void PowerIsConsumedOnlyWhileTheBeamIsHeld_AndTheGridTotalsFollow()
        {
            world = TestWorld.Create(c => { c.meteors[2].health = 1e5f; c.meteors[2].fallSpeed = 0f; });
            LaserConfig cfg = world.Config.laser;
            float turretUse = world.Config.turret.energyConsumption;
            PowerNetwork net = world.Gm.Power;
            world.Config.energy.outputByTier[0] = 10f; // 유휴/교전 소비 변화가 충족률을 바꾸도록 고정한다.
            Extractor extractor = world.SpawnExtractor(TestWorld.Dir(30f, 80f), 1, 1); // 시험 생산 10
            Turret turret = world.SpawnTurret(TestWorld.Dir(0f, 80f));              // 소비 12
            Laser laser = world.SpawnLaser(LaserDir);                                // 빔 유지 중 소비 18
            net.Connect(extractor, turret);
            net.Connect(turret, laser);
            const float dt = 1f / 60f;

            // 표적이 없을 때: 레이저 소비 0 -> 전력망 소비 = 포탑 12
            laser.Tick(dt);
            Assert.IsFalse(laser.IsEngaging);
            Assert.AreEqual(0f, laser.Consumption);
            PowerGrid idle = laser.Grid;
            Assert.AreEqual(turretUse, idle.Consumption, 1e-4f, "빔이 꺼져 있으면 소비 0");
            Assert.AreEqual(10f / 12f, turret.Efficiency, 1e-5f);
            float idleTotal = net.TotalConsumption;

            // 사거리 안에 운석이 나타나 빔을 켠다: 같은 틱 안에 소비가 반영된다 (전력망을 다시 계산하게 알린다)
            Meteor meteor = world.SpawnMeteor(MeteorSize.Large, laser.transform.position + laser.transform.up * 40f);
            laser.Tick(dt);
            Assert.IsTrue(laser.IsEngaging);
            Assert.IsTrue(laser.BeamActive);
            Assert.AreEqual(cfg.energyConsumption, laser.Consumption);
            PowerGrid engaged = laser.Grid;
            Assert.AreEqual(turretUse + cfg.energyConsumption, engaged.Consumption, 1e-4f, "전력망 소비 = 포탑 12 + 레이저 18");
            Assert.AreEqual(10f / (turretUse + cfg.energyConsumption), laser.Efficiency, 1e-5f);
            Assert.AreEqual(laser.Efficiency, turret.Efficiency, 1e-6f, "같은 전력망의 충족률");
            Assert.AreEqual(turretUse + cfg.energyConsumption, net.TotalConsumption, 1e-4f);
            float engagedTotal = net.TotalConsumption;
            float engagedSatisfaction = engaged.Satisfaction;

            // 표적이 사라지면(격추) 다시 0
            meteor.TakeDamage(1e9f);
            laser.Tick(dt);
            Assert.IsFalse(laser.IsEngaging);
            Assert.AreEqual(0f, laser.Consumption);
            Assert.AreEqual(turretUse, laser.Grid.Consumption, 1e-4f);
            Assert.AreEqual(10f / 12f, turret.Efficiency, 1e-5f, "빔이 꺼지면 포탑 충족률이 돌아온다");

            // 사거리 밖 운석은 빔도 소비도 일으키지 않는다
            world.SpawnMeteor(MeteorSize.Large, laser.transform.position + laser.transform.up * (cfg.range + 20f));
            laser.Tick(dt);
            Assert.IsFalse(laser.IsEngaging);
            Assert.AreEqual(turretUse, net.TotalConsumption, 1e-4f);
            Metric.Log($"레이저 소비전력: 표적 없음 -> 레이저 {0} / 전력망 소비 {idleTotal} (포탑 12) 충족률 {10f / 12f:P1} / 빔 유지 중 -> 레이저 {cfg.energyConsumption} / 전력망 소비 {engagedTotal} (포탑 12 + 레이저 18) 충족률 {engagedSatisfaction:P1} (포탑 효율도 같은 값으로 떨어짐) / 표적 소멸 후 전력망 소비 {turretUse}·충족률 {10f / 12f:P1} 복귀 / 사거리 밖 운석 -> 소비 변화 없음");
        }

        [Test]
        public void AnUnpoweredLaser_DoesNotFlicker_ItKeepsAskingForPowerWithoutFiring()
        {
            world = TestWorld.Create(c => { c.meteors[2].health = 1e5f; c.meteors[2].fallSpeed = 0f; });
            Laser laser = world.SpawnLaser(LaserDir); // 전선 없음 -> 생산 0
            Meteor meteor = world.SpawnMeteor(MeteorSize.Large, laser.transform.position + laser.transform.up * 40f);
            float consumption = world.Config.laser.energyConsumption;
            const float dt = 1f / 60f;

            int engagedTicks = 0, beamTicks = 0, transitions = 0;
            bool previous = false;
            for (int i = 0; i < 240; i++)
            {
                laser.Tick(dt);
                if (laser.IsEngaging) engagedTicks++;
                if (laser.BeamActive) beamTicks++;
                if (laser.IsEngaging != previous) transitions++;
                previous = laser.IsEngaging;
                Assert.AreEqual(consumption, laser.Consumption, "교전 중에는 매 틱 소비를 요구한다");
                Assert.AreEqual(0f, laser.Efficiency);
            }
            Assert.AreEqual(240, engagedTicks, "교전 상태가 효율에 따라 깜박이지 않는다");
            Assert.AreEqual(1, transitions, "처음 한 번만 켜진다");
            Assert.AreEqual(0, beamTicks, "전력이 없으니 빔은 나가지 않는다");
            Assert.AreEqual(0.0, laser.TotalDamageDealt);
            Assert.AreEqual(1e5f, meteor.Health);
            Assert.IsFalse(laser.Beam.enabled);
            Assert.AreEqual(consumption, laser.Grid.Consumption, 1e-4f);
            Metric.Log($"레이저 전력 없음: 240틱(4초) 동안 교전 {engagedTicks}틱·빔 {beamTicks}틱·교전 상태 전환 {transitions}회 (깜박임 없음), 전력 요구 {consumption}, 피해 {laser.TotalDamageDealt}");
        }

        // ── 사거리 / 빔 표시 ────────────────────────────────────

        [Test]
        public void TheBeamIsDrawnFromTheEmitterToTheTarget_OnlyInRange()
        {
            world = TestWorld.Create(c => { c.meteors[2].health = 1e5f; c.meteors[2].fallSpeed = 0f; });
            Laser laser = world.SpawnLaser(LaserDir);
            world.Gm.Power.Connect(world.SpawnExtractor(TestWorld.Dir(40f, 80f), 2, 1), laser);
            float range = world.Config.laser.range;
            const float dt = 1f / 60f;

            Assert.IsFalse(laser.Beam.enabled, "처음에는 빔이 꺼져 있다");
            Meteor meteor = world.SpawnMeteor(MeteorSize.Large, laser.transform.position + laser.transform.up * (range + 12f));
            for (int i = 0; i < 60; i++) laser.Tick(dt);
            Assert.IsNull(laser.Target, "사거리 밖");
            Assert.IsFalse(laser.Beam.enabled);
            Assert.AreEqual(1e5f, meteor.Health);

            meteor.transform.position = laser.transform.position + laser.transform.up * 35f + laser.transform.right * 20f;
            // 이 시험은 실제 Meteor.Update 없이 같은 프레임 안에서 Transform을 옮긴다.
            // 사거리600m의 최초 위치612m는 미탐지이므로, 실제 프레임의 탐지 갱신을 명시적으로 재현한다.
            world.Gm.Detection.Refresh();
            laser.Tick(dt);
            Assert.AreSame(meteor, laser.Target);
            Assert.IsTrue(laser.Beam.enabled);
            Assert.AreEqual(2, laser.Beam.positionCount);
            Assert.That(Vector3.Distance(laser.Beam.GetPosition(0), laser.EmitterWorldPosition), Is.LessThan(1e-3f), "빔 시작 = 발사부");
            Assert.That(Vector3.Distance(laser.Beam.GetPosition(1), meteor.transform.position), Is.LessThan(1e-3f), "빔 끝 = 표적");
            Assert.AreEqual(world.Config.laser.beamWidth, laser.Beam.widthMultiplier, 1e-6f);

            meteor.transform.position = laser.transform.position + laser.transform.up * (range + 5f);
            world.Gm.Detection.Refresh();
            laser.Tick(dt);
            Assert.IsNull(laser.Target, "사거리 밖으로 나가면");
            Assert.IsFalse(laser.Beam.enabled, "빔이 꺼진다");
            Assert.IsFalse(laser.IsEngaging);
            Metric.Log($"레이저 빔 표시: 사거리 {range}m 밖 60틱 -> 빔 꺼짐·피해 0, 사거리 안 -> 빔 켜짐(시작 = 발사부 오차 {Vector3.Distance(laser.Beam.GetPosition(0), laser.EmitterWorldPosition):F5}m, 폭 {laser.Beam.widthMultiplier}m), 다시 사거리 밖 -> 꺼짐");
        }

        [Test]
        public void TheLaserShootsTheNearestMeteor_AndMovesOnWhenItDies()
        {
            world = TestWorld.Create(c => { c.meteors[0].fallSpeed = 0f; c.meteors[2].health = 1e5f; c.meteors[2].fallSpeed = 0f; });
            Laser laser = world.SpawnLaser(LaserDir);
            world.Gm.Power.Connect(world.SpawnExtractor(TestWorld.Dir(40f, 80f), 2, 1), laser);
            Meteor farBig = world.SpawnMeteor(MeteorSize.Large, laser.transform.position + laser.transform.up * 50f);
            Meteor nearSmall = world.SpawnMeteor(MeteorSize.Small, laser.transform.position + laser.transform.up * 25f + laser.transform.right * 5f);
            const float dt = 1f / 60f;

            laser.Tick(dt);
            Assert.AreSame(nearSmall, laser.Target, "가장 가까운 운석 고정 (포탑의 T키 전환 대상이 아니다)");
            Assert.That(Vector3.Distance(laser.Beam.GetPosition(1), nearSmall.transform.position), Is.LessThan(1e-3f));
            int ticks = 1;
            while (nearSmall.IsAlive && ticks < 300)
            {
                laser.Tick(dt);
                ticks++;
            }
            Assert.IsFalse(nearSmall.IsAlive);
            Assert.AreEqual(1e5f, farBig.Health, "가까운 운석이 죽을 때까지 먼 운석은 피해를 받지 않는다");
            laser.Tick(dt);
            Assert.AreSame(farBig, laser.Target, "가까운 운석이 사라지면 다음 틱에 다음 운석");
            Assert.Less(farBig.Health, 1e5f);
            Metric.Log($"레이저 표적: 가까운 소형 운석 {ticks}틱에 격추 후 다음 틱에 먼 대형 운석으로 이동(체력 {farBig.Health:F3})");
        }
    }
}
