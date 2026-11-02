using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 보호막 발생기 (2차 4단계): 돔에 닿은 운석 소멸 + 보호막 감소(= 운석 남은 체력) / 관통 잔여 체력 / 회복 시작 3초 / 600초 재가동 / 전력 효율 /
    /// 큰 dt 에서 뚫고 지나가지 않음(선분 판정) / 행성이 도는 동안의 돔 / 겹친 돔의 처리 순서 / 플레이어 사격을 막지 않음 / 돔 연출 값이 GameConfig 에서 오는가 /
    /// 실제 Update 루프에서 자전하는 행성 위 돔이 웨이브 운석을 흡수하는가.
    /// 기하: 보호막 발생기는 (0, 6000, 0) 지표 위(위쪽 = +Y), 돔 반지름 30m, 운석은 돔 중심 위 고도(m)와 수평 거리(m)로 놓는다.
    /// 운석이 돔에 닿는 거리 = 돔 반지름 + 운석 반지름 (소형 31.2m, 중형 32.5m, 대형 35m).
    /// </summary>
    public class ShieldGeneratorPlayTests
    {
        TestWorld world;

        [TearDown]
        public void TearDown() => world?.Dispose();

        static readonly Vector3 ShieldDir = new Vector3(0f, 1f, 0f);

        /// <summary>보호막 발생기 + 추출기 2단 Lv.1(전력 90)를 이어 전력 효율 100% 로 만든다 (소비 15)</summary>
        ShieldGenerator PoweredShield(Vector3 direction, float extractorLon = 40f)
        {
            ShieldGenerator shield = world.SpawnShield(direction);
            world.Gm.Power.Connect(world.SpawnExtractor(TestWorld.Dir(extractorLon, 80f), 2, 1), shield);
            return shield;
        }

        Meteor MeteorAbove(ShieldGenerator shield, MeteorSize size, float altitude, float horizontal = 0f)
        {
            Vector3 p = shield.Center + Vector3.up * altitude + Vector3.right * horizontal;
            return world.SpawnMeteor(size, p);
        }

        /// <summary>운석이 사라질 때까지 프레임 길이 dt 로 Advance 한다. 프레임 수와 끝났을 때의 운석 체력(관통했다면 관통 뒤 체력)을 돌려준다.</summary>
        static (int frames, float lastHealth) Fall(Meteor meteor, float dt, int maxFrames = 100000)
        {
            int frames = 0;
            while (meteor.IsAlive && frames < maxFrames)
            {
                meteor.Advance(dt);
                frames++;
            }
            return (frames, meteor.Health); // 끝난 운석도 Health 는 마지막 값 그대로 읽힌다 (일반 C# 속성)
        }

        /// <summary>시작점이 이미 돔 안인 정지한 운석을 만들어 한 번 Advance 시킨다 -> 그 프레임 시작에 닿은 것으로 보고 흡수/관통된다</summary>
        Meteor HitOnce(ShieldGenerator shield, MeteorSize size)
        {
            Meteor meteor = world.SpawnMeteor(size, shield.Center + Vector3.up * 10f);
            meteor.Advance(0.001f);
            return meteor;
        }

        sealed class EndLog : IDisposable
        {
            public readonly List<MeteorEnd> Ends = new List<MeteorEnd>();
            public EndLog() => Meteor.Ended += OnEnd;
            void OnEnd(MeteorEnd e) => Ends.Add(e);
            public void Dispose() => Meteor.Ended -= OnEnd;
        }

        // ── 흡수: 보호막 감소 = 운석 남은 체력, 운석 소멸 ───────

        [Test]
        public void AMeteorTouchingTheDome_VanishesAndTheShieldLosesItsRemainingHealth()
        {
            world = TestWorld.Create();
            ShieldGenerator shield = PoweredShield(ShieldDir);
            MeteorConfig ms = world.Config.GetMeteor(MeteorSize.Medium);
            float contactRadius = world.Config.shield.radius + ms.visualRadius;
            Assert.AreEqual(400f, shield.MaxHealth);
            Assert.AreEqual(400f, shield.Health);
            Assert.IsTrue(shield.IsActive);
            Planet planet = world.Planet;
            float lifeBefore = planet.Life;

            Assert.AreEqual(80f, shield.Radius);
            Assert.AreEqual(160f, shield.Dome.localScale.x, 1e-4f);
            float startAltitude = contactRadius + 47.5f;
            Meteor meteor = MeteorAbove(shield, MeteorSize.Medium, startAltitude);
            using (var log = new EndLog())
            {
                (int frames, float lastHealth) = Fall(meteor, 1f / 60f);

                Assert.IsFalse(meteor.IsAlive, "돔에 닿으면 사라진다");
                Assert.AreEqual(ms.health, lastHealth, "소멸 직전까지 체력은 그대로");
                Assert.AreEqual(400f - ms.health, shield.Health, 1e-4f, "보호막 감소량 = 운석 남은 체력(120)");
                Assert.AreEqual(1, shield.AbsorbedCount);
                Assert.AreEqual(0, shield.PiercedCount);
                Assert.IsFalse(shield.IsOffline);
                float contactDistance = Vector3.Distance(shield.LastHitPoint, shield.Center);
                Assert.AreEqual(contactRadius, contactDistance, 0.02f, "닿은 순간 운석 중심은 돔 중심에서 돔 반지름 + 운석 반지름 만큼");

                // 격추도 지표 충돌도 아니다: 파편 없음, 격추/충돌 통계 없음, 행성 피해 없음, 건물 무사
                Assert.AreEqual(1, world.Gm.Stats.MeteorsAbsorbed);
                Assert.AreEqual(0, world.Gm.Stats.MeteorsShotDown, "흡수는 격추가 아니다");
                Assert.AreEqual(0, world.Gm.Stats.MeteorImpacts, "지표 충돌도 아니다");
                Assert.AreEqual(0, Debris.All.Count, "파편 없음");
                Assert.AreEqual(lifeBefore, planet.Life, "행성 피해 없음");
                Assert.IsFalse(shield.IsDestroyed);
                Assert.AreEqual(1, log.Ends.Count);
                Assert.IsTrue(log.Ends[0].Absorbed);
                Assert.IsFalse(log.Ends[0].Impacted);
                Assert.AreSame(meteor, log.Ends[0].Meteor);

                float fallenToContact = startAltitude - contactRadius;
                Metric.Log($"보호막 흡수(중형 운석 체력 {ms.health}, 30m/s 낙하, 고도 {startAltitude}m 에서 1/60초 프레임): {frames}프레임({frames / 60f:F3}초)에 소멸, 접촉 거리 {contactDistance:F4}m (기대 돔 {shield.Radius} + 운석 {ms.visualRadius} = {contactRadius}m), 낙하 {fallenToContact}m = {fallenToContact / ms.fallSpeed:F3}초 / 보호막 400 -> {shield.Health} (감소 {400f - shield.Health} = 운석 체력), 파편 {Debris.All.Count}·격추 통계 {world.Gm.Stats.MeteorsShotDown}·충돌 통계 {world.Gm.Stats.MeteorImpacts}·흡수 통계 {world.Gm.Stats.MeteorsAbsorbed}·행성 생명력 {planet.Life}");
            }
        }

        [Test]
        public void ThreeMediumMeteorsAreAbsorbed_TheFourthPiercesWithTheRemainder()
        {
            world = TestWorld.Create();
            ShieldGenerator shield = PoweredShield(ShieldDir);
            MeteorConfig ms = world.Config.GetMeteor(MeteorSize.Medium);
            Planet planet = world.Planet;
            var healths = new List<float>();

            // 돔 가장자리(수평 25m)로 떨어뜨려 파괴 반경(중형 16m)을 피한다
            for (int i = 0; i < 3; i++)
            {
                Meteor m = MeteorAbove(shield, MeteorSize.Medium, 80f, 25f);
                Fall(m, 1f / 60f);
                Assert.IsFalse(m.IsAlive);
                healths.Add(shield.Health);
            }
            Assert.AreEqual(280f, healths[0], 1e-3f);
            Assert.AreEqual(160f, healths[1], 1e-3f);
            Assert.AreEqual(40f, healths[2], 1e-3f);
            Assert.AreEqual(3, shield.AbsorbedCount);
            Assert.IsFalse(shield.IsOffline);
            float lifeBefore = planet.Life;

            Meteor fourth = MeteorAbove(shield, MeteorSize.Medium, 80f, 25f);
            (int frames, float lastHealth) = Fall(fourth, 1f / 60f);
            Assert.AreEqual(1, shield.PiercedCount, "넷째는 뚫는다");
            Assert.AreEqual(40f, ms.health - lastHealth, 1e-3f, "관통한 운석 체력 = 120 - 40 = 80");
            Assert.AreEqual(ms.health - 40f, lastHealth, 1e-3f);
            Assert.AreEqual(0f, shield.Health);
            Assert.IsTrue(shield.IsOffline, "보호막 0 이면 꺼진다");
            Assert.AreEqual(world.Config.shield.restartSeconds, shield.RestartRemaining);
            Assert.AreEqual(3, world.Gm.Stats.MeteorsAbsorbed, "넷째는 흡수가 아니다");
            Assert.AreEqual(1, world.Gm.Stats.MeteorImpacts, "관통한 운석은 계속 낙하해 지표에 부딪힌다");
            Assert.AreEqual(lifeBefore - ms.planetDamage, planet.Life, 1e-3f);
            Assert.IsFalse(shield.IsDestroyed, "충돌 지점이 25m 떨어져 있어 발생기는 무사(피해 반경 16m)");
            Metric.Log($"보호막 400 vs 중형 4개(체력 120): 흡수 3개 후 보호막 {string.Join(" -> ", healths)} -> 넷째 관통: 잔여 체력 {lastHealth} (= 120 - 40), 보호막 {shield.Health}·오프라인(재가동 {shield.RestartRemaining}초), 넷째는 지표 충돌(행성 생명력 {lifeBefore} -> {planet.Life})");
        }

        [Test]
        public void APiercingMeteor_KeepsFallingWithTheDifference_AndTheOfflineDomeNeverHitsItAgain()
        {
            world = TestWorld.Create(c => { c.shield.radius = 30f; c.shield.maxHp = 100f; });
            ShieldGenerator shield = PoweredShield(ShieldDir);
            MeteorConfig ms = world.Config.GetMeteor(MeteorSize.Medium);
            Planet planet = world.Planet;
            float lifeBefore = planet.Life;

            Meteor meteor = MeteorAbove(shield, MeteorSize.Medium, 80f, 25f);
            using (var log = new EndLog())
            {
                var healthAtFrame = new List<float>();
                int frames = 0;
                while (meteor.IsAlive && frames < 100000)
                {
                    meteor.Advance(1f / 60f);
                    frames++;
                    if (meteor.IsAlive) healthAtFrame.Add(meteor.Health);
                }
                Assert.IsFalse(meteor.IsAlive);
                Assert.AreEqual(ms.health, healthAtFrame[0], "닿기 전에는 원래 체력");
                float finalHealth = healthAtFrame[healthAtFrame.Count - 1];
                Assert.AreEqual(ms.health - 100f, finalHealth, 1e-4f, "관통 잔여 체력 = 운석 체력 - 보호막 체력 = 120 - 100");
                int changes = 0;
                for (int i = 1; i < healthAtFrame.Count; i++) if (healthAtFrame[i] != healthAtFrame[i - 1]) changes++;
                Assert.AreEqual(1, changes, "체력은 돔에 닿는 한 번만 바뀐다 (같은 돔에서 다시 맞지 않는다)");

                Assert.AreEqual(1, shield.PiercedCount);
                Assert.AreEqual(0, shield.AbsorbedCount);
                Assert.IsTrue(shield.IsOffline);
                Assert.AreEqual(0f, shield.Health);
                Assert.AreEqual(0, world.Gm.Stats.MeteorsAbsorbed);
                Assert.AreEqual(1, world.Gm.Stats.MeteorImpacts);
                Assert.AreEqual(lifeBefore - ms.planetDamage, planet.Life, 1e-3f, "관통한 운석은 지표에 닿아 행성 피해");
                Assert.AreEqual(1, log.Ends.Count);
                Assert.IsTrue(log.Ends[0].Impacted);
                Assert.IsFalse(log.Ends[0].Absorbed);
                Metric.Log($"보호막 관통(보호막 100 vs 중형 {ms.health}): 운석 잔여 체력 {finalHealth} (기대 {ms.health - 100f}), 체력 변화 {changes}회(같은 돔에서 재충돌 없음), 보호막 {shield.Health}·오프라인, 지표 충돌 후 행성 생명력 {lifeBefore} -> {planet.Life}");
            }
        }

        [Test]
        public void ADomeWithoutPower_BlocksNothing_AndStartsBlockingWhenPowerReturns()
        {
            world = TestWorld.Create();
            ShieldGenerator shield = world.SpawnShield(ShieldDir); // 전선 없음
            Extractor extractor = world.SpawnExtractor(TestWorld.Dir(40f, 80f), 2, 1);
            Assert.AreEqual(0f, shield.Efficiency);
            Assert.IsFalse(shield.IsActive, "효율 0 이면 돔이 꺼진다");
            Assert.AreEqual(ShieldState.NoPower, shield.State);

            Meteor passing = MeteorAbove(shield, MeteorSize.Medium, 80f, 25f);
            Fall(passing, 1f / 60f);
            Assert.AreEqual(400f, shield.Health, "전력이 없으면 아무것도 막지 않는다");
            Assert.AreEqual(1, world.Gm.Stats.MeteorImpacts, "그대로 지표에 부딪힌다");
            Assert.AreEqual(0, world.Gm.Stats.MeteorsAbsorbed);

            // 전력이 돌아왔을 때 이미 돔 안에 있던 운석은 그 프레임 시작에 닿은 것으로 본다
            Meteor inside = world.SpawnMeteor(MeteorSize.Small, shield.Center + Vector3.up * 5f);
            inside.Advance(0.001f);
            Assert.IsTrue(inside.IsAlive, "전력이 없는 동안은 돔 안에 있어도 그대로");
            world.Gm.Power.Connect(extractor, shield);
            Assert.IsTrue(shield.IsActive);
            inside.Advance(0.001f);
            Assert.IsFalse(inside.IsAlive, "전력이 돌아오면 돔이 켜져 안에 있던 운석을 막는다");
            Assert.AreEqual(375f, shield.Health, 1e-4f, "400 - 소형 25");
            Metric.Log($"보호막 무전력: 효율 0 이면 돔 꺼짐(상태 {ShieldState.NoPower}), 중형 운석 통과·지표 충돌 {world.Gm.Stats.MeteorImpacts}회·보호막 400 그대로 / 전력 연결 후 돔 안에 있던 소형 운석 흡수, 보호막 {shield.Health}");
        }

        // ── 회복 / 재가동 ───────────────────────────────────────

        [Test]
        public void Regeneration_StartsThreeSecondsAfterTheLastHit_AtTheGridEfficiency()
        {
            world = TestWorld.Create();
            ShieldGenerator shield = PoweredShield(ShieldDir);
            HitOnce(shield, MeteorSize.Medium); // 400 -> 280
            Assert.AreEqual(280f, shield.Health, 1e-4f);
            Assert.AreEqual(ShieldState.Holding, shield.State);
            float regen = world.Config.shield.regenPerSecond;

            for (int i = 1; i <= 12; i++)
            {
                shield.Tick(0.25f);
                Assert.AreEqual(280f, shield.Health, 1e-4f, "충돌 뒤 " + i * 0.25f + "초: 회복 없음");
            }
            Assert.AreEqual(3f, shield.SecondsSinceLastHit, 1e-5f);
            shield.Tick(0.25f);
            Assert.AreEqual(280f + regen * 0.25f, shield.Health, 1e-3f, "3초 직후 첫 0.25초: +5");
            Assert.AreEqual(ShieldState.Regenerating, shield.State);

            // 회복이 끝나면 최대 체력에서 멈춘다
            for (int i = 0; i < 100; i++) shield.Tick(0.25f);
            Assert.AreEqual(400f, shield.Health, 1e-3f);
            Assert.AreEqual(ShieldState.Ready, shield.State);
            Metric.Log($"보호막 회복 시작(전력 효율 100%): 충돌 뒤 0~3.00초 체력 280 유지, 3.25초 {280f + regen * 0.25f} (+5, 회복 {regen}/초), 이후 최대 체력 {shield.Health} 에서 멈춤");
        }

        [Test]
        public void RegenerationAndRestart_AreProportionalToThePowerSatisfaction()
        {
            // 효율 0.5: 소비 20 / 추출기 Lv1 생산 10
            world = TestWorld.Create(c => { c.shield.energyConsumption = 20f; c.shield.maxHp = 100f; });
            ShieldGenerator shield = world.SpawnShield(ShieldDir);
            world.Config.energy.outputByTier[0] = 10f; // 아래 소비 20과 함께 정확히 효율 50%인 시험 공급량.
            world.Gm.Power.Connect(world.SpawnExtractor(TestWorld.Dir(40f, 80f), 1, 1), shield);
            Assert.AreEqual(0.5f, shield.Efficiency, 1e-6f);
            float regen = world.Config.shield.regenPerSecond;

            shield.SetHealth(50f);
            HitOnce(shield, MeteorSize.Small); // 50 -> 25 (소형 25), 타이머 0
            Assert.AreEqual(25f, shield.Health, 1e-4f);
            shield.Tick(3f);
            Assert.AreEqual(25f, shield.Health, 1e-4f, "효율이 0.5 여도 지연은 실시간 3초");
            shield.Tick(1f);
            Assert.AreEqual(25f + regen * 0.5f, shield.Health, 1e-3f, "회복 20/초 x 효율 0.5 x 1초 = +10");

            // 오프라인: 효율 0.5 라 재가동까지 1200초
            shield.SetHealth(0f);
            Assert.IsTrue(shield.IsOffline);
            Assert.AreEqual(600f, shield.RestartRemaining);
            for (int i = 0; i < 1199; i++) shield.Tick(1f);
            Assert.IsTrue(shield.IsOffline, "1199초: 아직 오프라인");
            Assert.AreEqual(0.5f, shield.RestartRemaining, 1e-3f, "카운트다운은 초당 0.5 씩 줄었다");
            shield.Tick(1f);
            Assert.IsFalse(shield.IsOffline, "1200초: 재가동");
            Assert.AreEqual(100f, shield.Health, "최대 체력으로 복구");
            Metric.Log($"보호막 효율 비례(효율 {shield.Efficiency:P0}): 회복 1초에 +{regen * 0.5f} (20 x 0.5, 3초 지연은 실시간), 재가동 카운트다운 1199초 시점 남은 0.5 -> 1200초에 재가동");
        }

        [Test]
        public void AnOfflineShield_RestartsAfterTenMinutes_WithFullHealth_AndTheRemainingTimeIsShown()
        {
            world = TestWorld.Create(c => c.shield.maxHp = 100f);
            ShieldGenerator shield = PoweredShield(ShieldDir);
            Meteor meteor = HitOnce(shield, MeteorSize.Medium); // 120 > 100: 관통, 보호막 0
            Assert.IsTrue(shield.IsOffline);
            Assert.AreEqual(ShieldState.Offline, shield.State);
            Assert.AreEqual(0f, shield.Health);
            Assert.IsFalse(shield.IsActive, "오프라인이면 아무것도 막지 않는다");
            Assert.IsTrue(meteor.IsAlive, "관통한 운석은 (남은 체력 20 으로) 계속 낙하한다");
            Assert.AreEqual(20f, meteor.Health, 1e-4f);
            string first = HudView.ShieldHealthText(shield.Health, shield.MaxHealth, shield.IsOffline, shield.RestartRemaining, shield.Efficiency);
            StringAssert.Contains("재가동까지 10:00", first, "남은 시간 UI: 10:00");

            var texts = new List<string> { HudView.MinutesSeconds(shield.RestartRemaining) };
            for (int second = 1; second <= 599; second++)
            {
                shield.Tick(1f);
                Assert.IsTrue(shield.IsOffline, "경과 " + second + "초");
                if (second == 1 || second == 60 || second == 300 || second == 599) texts.Add(HudView.MinutesSeconds(shield.RestartRemaining));
            }
            Assert.AreEqual(1f, shield.RestartRemaining, 1e-3f);
            Assert.AreEqual(0f, shield.Health, "오프라인 동안 회복 없음");

            // 오프라인 동안 운석이 지나가도 막지 못한다
            Meteor passing = MeteorAbove(shield, MeteorSize.Small, 80f, 25f);
            Fall(passing, 1f / 60f);
            Assert.AreEqual(0, world.Gm.Stats.MeteorsAbsorbed);

            shield.Tick(1f); // 600초
            Assert.IsFalse(shield.IsOffline, "600초에 재가동");
            Assert.AreEqual(100f, shield.Health, "최대 체력으로 복구");
            Assert.IsTrue(shield.IsActive);
            Assert.AreEqual(ShieldState.Ready, shield.State);
            Meteor again = MeteorAbove(shield, MeteorSize.Small, 80f, 25f);
            Fall(again, 1f / 60f);
            Assert.AreEqual(1, world.Gm.Stats.MeteorsAbsorbed, "재가동 뒤에는 다시 막는다");
            Assert.AreEqual(75f, shield.Health, 1e-3f, "100 - 소형 25");
            Metric.Log($"보호막 재가동 600초: 오프라인(체력 0) 남은 시간 표시 {string.Join(" -> ", texts)} (0·1·60·300·599초 경과), 599초 시점 남은 {1f}초·체력 0, 600초에 재가동·체력 100(최대), 재가동 후 소형 운석 흡수 보호막 {shield.Health}");
        }

        [Test]
        public void TheOfflineCountdownStopsWithoutPower()
        {
            world = TestWorld.Create(c => c.shield.maxHp = 100f);
            ShieldGenerator shield = world.SpawnShield(ShieldDir);
            Extractor extractor = world.SpawnExtractor(TestWorld.Dir(40f, 80f), 2, 1);
            world.Gm.Power.Connect(extractor, shield);
            shield.SetHealth(0f);
            for (int i = 0; i < 100; i++) shield.Tick(1f);
            Assert.AreEqual(500f, shield.RestartRemaining, 1e-3f);

            world.Gm.Power.Disconnect(extractor, shield);
            for (int i = 0; i < 2000; i++) shield.Tick(1f);
            Assert.IsTrue(shield.IsOffline);
            Assert.AreEqual(500f, shield.RestartRemaining, 1e-3f, "전력이 없으면 카운트다운도 멈춘다");
            string text = HudView.ShieldHealthText(shield.Health, shield.MaxHealth, true, shield.RestartRemaining, shield.Efficiency);
            StringAssert.Contains("재가동 정지", text);

            world.Gm.Power.Connect(extractor, shield);
            for (int i = 0; i < 499; i++) shield.Tick(1f);
            Assert.IsTrue(shield.IsOffline);
            shield.Tick(1f);
            Assert.IsFalse(shield.IsOffline);
            Metric.Log($"보호막 무전력 카운트다운: 오프라인 100초 진행(남은 500) -> 전력 끊고 2000초 동안 남은 {500f} 그대로 -> 전력 복구 후 500초에 재가동");
        }

        // ── 큰 dt (터널링 방지) ─────────────────────────────────

        [TestCase(1f / 60f)]
        [TestCase(0.25f)]
        [TestCase(1f)]
        [TestCase(2f)]
        [TestCase(4f)]
        public void AMeteorIsStoppedAtEveryFrameLength_EvenWhenOneFrameCrossesMoreThanTheDomeDiameter(float dt)
        {
            world = TestWorld.Create();
            ShieldGenerator shield = PoweredShield(ShieldDir);
            // 소형 운석 45m/s: 고도 150m 에서 시작. dt 4초면 한 프레임에 180m(돔 지름 160m 보다 큼) 움직인다.
            Meteor meteor = MeteorAbove(shield, MeteorSize.Small, 150f, 20f);
            float speed = meteor.Settings.fallSpeed;
            (int frames, _) = Fall(meteor, dt);

            Assert.IsFalse(meteor.IsAlive);
            Assert.AreEqual(1, world.Gm.Stats.MeteorsAbsorbed, "프레임 길이 " + dt + "초에서도 돔에 막힌다");
            Assert.AreEqual(0, world.Gm.Stats.MeteorImpacts);
            Assert.AreEqual(375f, shield.Health, 1e-4f);
            Metric.Log($"보호막 큰 dt: 프레임 {dt:F4}초(한 프레임 {speed * dt:F2}m 이동, 돔 지름 {shield.Radius * 2f}m) -> {frames}프레임에 흡수, 보호막 {shield.Health}, 지표 충돌 {world.Gm.Stats.MeteorImpacts}");
        }

        [Test]
        public void ABigHitch_WhileThePlanetSpins_TheDomeSweepsThroughAHoveringMeteor()
        {
            // 행성은 자전한다: 지표의 돔은 자전축에서 먼 곳에서 초당 수십 m 로 움직인다. 정지한 운석(떠 있음) 아래로 돔이 한 프레임에 200m 가까이 쓸고 지나가는 히치.
            world = TestWorld.Create(c => { c.shield.radius = 30f; c.meteors[1].fallSpeed = 0f; });
            Planet planet = world.Planet;
            Vector3 localDir = DropZoneTestUtil.ZoneCenterFor(planet, 1);
            ShieldGenerator shield = PoweredShield(localDir);
            Vector3 c0 = shield.Center;

            const float rotation = 2f; // 한 프레임에 자전 2도 (0.8도/초 기준 2.5초짜리 히치)
            Quaternion half = SphereMath.SpinRotation(planet.Axis, rotation * 0.5);
            Vector3 midGround = planet.Center + half * (c0 - planet.Center);
            Vector3 up = (midGround - planet.Center).normalized;
            Vector3 hover = midGround + up * 8f;
            Meteor hit = world.SpawnMeteor(MeteorSize.Medium, hover);

            // 대조군: 돔이 지나가는 호에서 옆으로 60m 비켜난 운석
            Vector3 along = (SphereMath.SpinRotation(planet.Axis, rotation) * (c0 - planet.Center) - (c0 - planet.Center)).normalized;
            Vector3 side = Vector3.Cross(along, up).normalized;
            Meteor miss = world.SpawnMeteor(MeteorSize.Medium, hover + side * 60f);

            planet.Rotate(rotation);
            Vector3 c1 = shield.Center;
            float contactRadius = shield.Radius + hit.Settings.visualRadius;
            float sweep = Vector3.Distance(c0, c1);
            float startToMeteor = Vector3.Distance(c0, hover);
            float endToMeteor = Vector3.Distance(c1, hover);
            Assert.Greater(sweep, 150f, "구성: 돔 중심이 한 프레임에 150m 넘게 움직인다");
            Assert.Greater(startToMeteor, contactRadius * 2f, "구성: 프레임 시작 위치의 돔은 운석에서 멀다");
            Assert.Greater(endToMeteor, contactRadius * 2f, "구성: 프레임 끝 위치의 돔도 운석에서 멀다 (끝 위치 표본으로는 놓친다)");

            hit.Advance(0.0001f);
            miss.Advance(0.0001f);

            Assert.IsFalse(hit.IsAlive, "프레임 중간에 돔이 운석을 덮었다 -> 막힌다");
            Assert.AreEqual(1, shield.AbsorbedCount);
            Assert.AreEqual(280f, shield.Health, 1e-3f, "400 - 중형 120");
            Assert.IsTrue(miss.IsAlive, "옆으로 60m 비켜난 운석은 막히지 않는다");
            Assert.AreEqual(1, shield.AbsorbedCount);
            Metric.Log($"보호막 히치+자전: 한 프레임에 자전 {rotation}도 -> 돔 중심 이동 {sweep:F2}m, 정지한 운석(돔 호의 한가운데 위 8m)과의 거리: 프레임 시작 {startToMeteor:F2}m·끝 {endToMeteor:F2}m (접촉 반경 {contactRadius}m 밖) -> 프레임 중간에 덮여 흡수(보호막 {shield.Health}), 60m 비켜난 운석은 통과");
        }

        // ── 자전하는 행성 위: 웨이브가 겨냥한 운석 ──────────────

        struct WaveFallResult
        {
            public bool Absorbed;
            public bool Impacted;
            public double Time;
            public float ShieldHealth;
            public int Absorbs;
            public Vector3 LocalPoint;
        }

        /// <summary>
        /// 행성 로컬 방향 localDir 에 보호막 발생기를 세우고(powered 면 전력 연결) 그 지점을 겨냥한 웨이브 운석(소형)을 만들어 프레임 길이 frameDt 로 끝까지 낙하시킨다.
        /// 행성은 실제 속도(0.8도/초)로 자전하고, 운석은 낙하 시간 동안의 자전을 미리 돌린 방향에서 생성된다 (WaveManager.SpawnMeteorToTarget).
        /// </summary>
        WaveFallResult SimulateWaveMeteor(float frameDt, bool powered)
        {
            world?.Dispose();
            world = TestWorld.Create();
            Planet planet = world.Planet;
            Vector3 localDir = DropZoneTestUtil.ZoneCenterFor(planet, 0);
            ShieldGenerator shield = world.SpawnShield(localDir);
            if (powered) world.Gm.Power.Connect(world.SpawnExtractor(TestWorld.Dir(150f, 10f), 2, 1), shield);
            Meteor meteor = world.Gm.Waves.SpawnMeteorToTarget(MeteorSize.Small, localDir);
            Assert.IsNotNull(meteor);

            DropZoneTestUtil.Clock = 0;
            using (var rec = new EndRecorder(planet))
            {
                DropZoneTestUtil.FrameFall(planet, _ => frameDt);
                Assert.AreEqual(1, rec.Records.Count);
                EndRecorder.Record r = rec.Records[0];
                return new WaveFallResult
                {
                    Absorbed = r.End.Absorbed,
                    Impacted = r.End.Impacted,
                    Time = r.Time,
                    ShieldHealth = shield != null ? shield.Health : -1f,
                    Absorbs = world.Gm.Stats.MeteorsAbsorbed,
                    LocalPoint = r.End.LocalPoint,
                };
            }
        }

        [TestCase(1f / 60f)]
        [TestCase(0.1f)]
        [TestCase(1f / 3f)]
        [TestCase(1f)]
        public void AWaveMeteorAimedAtTheDome_OnTheSpinningPlanet_IsAbsorbedBeforeItReachesTheGround(float frameDt)
        {
            // 대조군: 돔에 전력이 없으면(꺼져 있으면) 같은 운석이 겨냥한 지점에 충돌한다
            WaveFallResult control = SimulateWaveMeteor(frameDt, false);
            Assert.IsTrue(control.Impacted, "대조군: 돔이 꺼져 있으면 충돌");
            Assert.IsFalse(control.Absorbed);

            WaveFallResult shielded = SimulateWaveMeteor(frameDt, true);
            Assert.IsTrue(shielded.Absorbed, "돔이 켜져 있으면 지표에 닿기 전에 흡수된다");
            Assert.IsFalse(shielded.Impacted);
            Assert.AreEqual(1, shielded.Absorbs);
            Assert.AreEqual(375f, shielded.ShieldHealth, 1e-3f, "400 - 소형 25");

            Planet planet = world.Planet;
            Vector3 localDir = DropZoneTestUtil.ZoneCenterFor(planet, 0);
            double groundSpeed = DropZoneTestUtil.SurfaceSpeed(planet, localDir);
            MeteorConfig ms = world.Config.GetMeteor(MeteorSize.Small);
            double contactRadius = world.Config.shield.radius + ms.visualRadius;
            // 돔은 지표 속도로 움직이고 운석은 월드에서 수직으로 떨어진다. 충돌 예정 시각(운석 중심이 지표 위 운석 반지름 높이에 닿는 때)의 tau 초 전에
            // 돔 중심과 운석 중심 사이 거리 = sqrt((운석 반지름 + 낙하 속도 x tau)² + (지표 속도 x tau)²) 가 접촉 반경과 같아진다 -> tau 에 대한 이차 방정식
            double a = groundSpeed * groundSpeed + (double)ms.fallSpeed * ms.fallSpeed;
            double b = 2.0 * ms.visualRadius * ms.fallSpeed;
            double c = (double)ms.visualRadius * ms.visualRadius - contactRadius * contactRadius;
            double tau = (-b + Math.Sqrt(b * b - 4.0 * a * c)) / (2.0 * a);
            double early = control.Time - shielded.Time;
            if (frameDt <= 0.1f) Assert.AreEqual(tau, early, frameDt + 0.01, "흡수 시각 = 충돌 예정 시각 - 상대 접근에 걸리는 시간");
            Assert.Greater(early, -1e-9, "흡수는 충돌보다 늦지 않다");
            Metric.Log($"보호막+자전(소형 웨이브 운석, 지표 속도 {groundSpeed:F2}m/s, 프레임 {frameDt:F4}초): 돔 꺼짐 -> 충돌 {control.Time:F3}초 / 돔 켜짐 -> 흡수 {shielded.Time:F3}초 ({early:F3}초 일찍; 기대 {tau:F3}초 = 접촉 반경 {contactRadius:F1}m 에 상대 접근하는 시간), 보호막 {shielded.ShieldHealth}, 지표 충돌 없음");
        }

        // ── 겹친 돔의 순서 ──────────────────────────────────────

        [TestCase(true, false)]
        [TestCase(false, false)]
        [TestCase(true, true)]
        [TestCase(false, true)]
        public void WithOverlappingDomes_TheFirstDomeTheMeteorTouchesIsHandledFirst(bool weakDomeTouchedFirst, bool oneBigFrame)
        {
            world = TestWorld.Create(c => c.shield.radius = 30f); // Retain the original geometric regression fixture.
            // B(A 의 오른쪽 20m)를 먼저 만든다 -> 목록 순서는 B, A.
            // 운석이 A 위 수평 +6m 쪽에서 떨어지면 A 중심에서는 6m, B 중심에서는 14m 라서 A 의 돔에 먼저 닿고(고도 31.9m) B 의 돔에 나중에 닿는다(고도 29.3m).
            // 그래서 닿는 순서(A, B)는 목록 순서(B, A)와 반대다 - 목록 순서로 처리하면 결과가 달라진다.
            ShieldGenerator domeB = world.SpawnShield(world.Offset(Vector3.up, 20f, Vector3.right));
            ShieldGenerator domeA = world.SpawnShield(ShieldDir);
            Extractor extractor = world.SpawnExtractor(TestWorld.Dir(40f, 80f), 2, 1);
            world.Gm.Power.Connect(extractor, domeA);
            world.Gm.Power.Connect(extractor, domeB);
            Assert.AreSame(domeB, ShieldGenerator.Generators[0], "목록 순서는 B, A");

            ShieldGenerator first = domeA, second = domeB;
            ShieldGenerator weak = weakDomeTouchedFirst ? first : second;
            ShieldGenerator strong = weakDomeTouchedFirst ? second : first;
            weak.SetHealth(50f);

            MeteorConfig ms = world.Config.GetMeteor(MeteorSize.Medium);
            Meteor meteor = MeteorAbove(domeA, MeteorSize.Medium, oneBigFrame ? 60f : 90f, 6f);
            if (oneBigFrame) meteor.Advance(2.5f); // 30m/s x 2.5초 = 75m: 두 돔을 한 번에 지난다 (끝은 지표 접촉)
            else Fall(meteor, 1f / 60f);

            Assert.IsFalse(meteor.IsAlive);
            Assert.AreEqual(1, world.Gm.Stats.MeteorsAbsorbed, "결국 흡수된다");
            Assert.AreEqual(0, world.Gm.Stats.MeteorImpacts);
            if (weakDomeTouchedFirst)
            {
                Assert.AreEqual(0f, weak.Health, "약한 돔(A)이 먼저 닿아 뚫린다");
                Assert.IsTrue(weak.IsOffline);
                Assert.AreEqual(1, weak.PiercedCount);
                Assert.AreEqual(400f - (ms.health - 50f), strong.Health, 1e-3f, "남은 체력 120 - 50 = 70 을 강한 돔(B)이 흡수");
            }
            else
            {
                Assert.AreEqual(400f - ms.health, strong.Health, 1e-3f, "강한 돔(A)이 먼저 닿아 120 전부 흡수");
                Assert.AreEqual(50f, weak.Health, "나중에 닿는 약한 돔(B)은 건드리지 않는다");
                Assert.IsFalse(weak.IsOffline);
            }
            Metric.Log($"겹친 돔(A·B 20m 간격, 목록 순서 B,A, 닿는 순서 A,B): 먼저 닿는 돔이 {(weakDomeTouchedFirst ? "약함(50)" : "강함(400)")}, {(oneBigFrame ? "한 프레임 2.5초" : "1/60초 프레임")} -> 약한 돔 {weak.Health}, 강한 돔 {strong.Health}, 흡수 {world.Gm.Stats.MeteorsAbsorbed}개");
        }

        // ── 플레이어 사격 / 건물 ────────────────────────────────

        [Test]
        public void TheDome_HasNoCollider_AndDoesNotBlockHitscan()
        {
            world = TestWorld.Create(c => { c.shield.radius = 30f; c.meteors[2].health = 1e5f; c.meteors[2].fallSpeed = 0f; });
            ShieldGenerator shield = PoweredShield(ShieldDir);
            Assert.IsNotNull(shield.Dome);
            Assert.AreEqual(0, shield.Dome.GetComponentsInChildren<Collider>().Length, "돔에는 콜라이더가 없다");
            Assert.AreEqual(60f, shield.Dome.localScale.x, 1e-4f, "돔 지름 = 설정 반지름 30 x 2");

            // 플레이어가 돔 안쪽 가장자리(발생기에서 25m)에 서서 돔 밖의 운석을 쏜다: 사격 광선이 돔 표면을 지나간다
            Vector3 playerDir = world.Offset(Vector3.up, 25f, Vector3.right);
            PlayerController player = world.SpawnPlayer(playerDir);
            Vector3 eye = player.transform.position + player.transform.up * world.Config.player.eyeHeight;
            Vector3 target = shield.Center + Vector3.up * 30f + Vector3.right * 45f; // 발생기에서 수평 45m, 고도 30m = 돔 밖 (거리 54m)
            Assert.Greater(Vector3.Distance(target, shield.Center), shield.Radius + 5f, "구성: 표적은 돔 밖");
            Assert.Less(Vector3.Distance(eye, shield.Center), shield.Radius, "구성: 사격 위치는 돔 안");
            Meteor meteor = world.SpawnMeteor(MeteorSize.Large, target);
            var pistol = player.GetComponent<PistolWeapon>();
            float before = meteor.Health;

            Assert.IsTrue(Hitscan.Cast(new Ray(eye, (target - eye).normalized), 200f, player.transform, out RaycastHit hit));
            Assert.AreSame(meteor, hit.collider.GetComponentInParent<Meteor>(), "광선이 돔을 지나 운석에 닿는다");
            Assert.IsTrue(pistol.Fire(new Ray(eye, (target - eye).normalized)));
            Assert.AreEqual(world.Config.pistol.damage, before - meteor.Health, 1e-3f, "사격 피해가 돔 때문에 줄지 않는다");
            Metric.Log($"보호막 돔과 사격: 돔 콜라이더 {shield.Dome.GetComponentsInChildren<Collider>().Length}개, 돔 안(발생기에서 {Vector3.Distance(eye, shield.Center):F1}m)에서 돔 밖 운석({Vector3.Distance(target, shield.Center):F1}m)을 쏘면 명중, 피해 {before - meteor.Health}");
        }

        [Test]
        public void ADestroyedGenerator_NoLongerProtects_AndItsDomeIsGone()
        {
            world = TestWorld.Create();
            ShieldGenerator shield = PoweredShield(ShieldDir);
            Assert.AreEqual(1, ShieldGenerator.Generators.Count);
            shield.Break();
            Assert.IsTrue(shield.IsDestroyed);
            Assert.IsFalse(shield.IsActive);

            Meteor meteor = MeteorAbove(shield, MeteorSize.Small, 80f, 25f);
            Fall(meteor, 1f / 60f);
            Assert.AreEqual(0, world.Gm.Stats.MeteorsAbsorbed);
            Assert.AreEqual(1, world.Gm.Stats.MeteorImpacts, "부서진 발생기의 돔은 막지 못한다");
        }

        // ── 비용 ────────────────────────────────────────────────

        [Test]
        public void TheDomeCheck_AddsLittleCostPerFrame_With240MeteorsAndFiveDomes()
        {
            // 운석 240개가 동시에 떠 있는 부하(MeteorLoadPlayTests 와 같은 규모)에서 돔 판정이 Advance 에 더하는 프레임당 비용. 운석은 모두 고도 8000m 라 돔에 닿지 않고 기하 판정만 거친다.
            double MillisecondsPerFrame(int domes)
            {
                world?.Dispose();
                world = TestWorld.Create();
                Extractor extractor = world.SpawnExtractor(TestWorld.Dir(100f, 20f), 2, 1);
                for (int i = 0; i < domes; i++)
                {
                    ShieldGenerator s = world.SpawnShield(TestWorld.Dir(i * 25f, 70f));
                    world.Gm.Power.Connect(extractor, s);
                }
                var rng = new System.Random(7);
                for (int i = 0; i < 240; i++)
                {
                    world.Gm.Waves.SpawnMeteor(MeteorSize.Small, SphereMath.RandomUnitVector(rng));
                }
                Assert.AreEqual(240, Meteor.Active.Count);
                var all = new List<Meteor>(Meteor.Active);
                const float dt = 1f / 60f;
                for (int f = 0; f < 20; f++) foreach (Meteor m in all) m.Advance(dt); // 예열
                var watch = System.Diagnostics.Stopwatch.StartNew();
                const int frames = 300;
                for (int f = 0; f < frames; f++) foreach (Meteor m in all) m.Advance(dt);
                watch.Stop();
                return watch.Elapsed.TotalMilliseconds / frames;
            }

            double none = MillisecondsPerFrame(0);
            double five = MillisecondsPerFrame(5);
            double extra = five - none;
            Assert.Less(extra, 1.5, "돔 5개 판정이 프레임당 1.5ms 이상 더하지 않는다");
            Metric.Log($"보호막 판정 비용(운석 240개 Advance 300프레임 평균, 에디터 PlayMode 테스트): 돔 0개 프레임당 {none:F4}ms / 돔 5개 {five:F4}ms (추가 {extra:F4}ms)");
        }

        // ── 표시 ────────────────────────────────────────────────

        [Test]
        public void DomeVisual_FollowsTheShieldState_AndTheStateMachineWalksThroughItsStates()
        {
            world = TestWorld.Create(c => c.shield.maxHp = 100f);
            ShieldGenerator shield = world.SpawnShield(ShieldDir);
            Extractor extractor = world.SpawnExtractor(TestWorld.Dir(40f, 80f), 2, 1);
            Renderer dome = shield.Dome.GetComponent<Renderer>();

            shield.Tick(0.1f);
            Assert.AreEqual(ShieldState.NoPower, shield.State);
            Assert.IsFalse(dome.enabled, "전력 없음: 돔 표시 꺼짐");

            world.Gm.Power.Connect(extractor, shield);
            shield.Tick(0.1f);
            Assert.AreEqual(ShieldState.Ready, shield.State);
            Assert.IsTrue(dome.enabled, "가동 중: 돔 표시 켜짐");

            HitOnce(shield, MeteorSize.Small); // 100 -> 75
            Assert.AreEqual(ShieldState.Holding, shield.State);
            shield.Tick(3.5f);
            Assert.AreEqual(ShieldState.Regenerating, shield.State);
            for (int i = 0; i < 20; i++) shield.Tick(1f);
            Assert.AreEqual(ShieldState.Ready, shield.State);

            shield.SetHealth(0f);
            shield.Tick(0.1f);
            Assert.AreEqual(ShieldState.Offline, shield.State);
            Assert.IsFalse(dome.enabled, "오프라인: 돔 표시 꺼짐");
            shield.Tick(600f);
            Assert.AreEqual(ShieldState.Ready, shield.State);
            Assert.IsTrue(dome.enabled);
        }

        // ── 돔 연출 값은 GameConfig 에서 온다 ────────────────────

        [Test]
        public void TheDomeFlashAndFade_UseTheValuesInTheConfig()
        {
            // 일부러 기본값과 다른 값: 연출 지속 2초, 발광 최대 (1 + 5)배, 알파 +0.2, 체력 0 에서 알파 0.25배 · 발광 0.4배
            world = TestWorld.Create(c =>
            {
                c.shield.maxHp = 100f;
                c.shield.hitFlashSeconds = 2f;
                c.shield.hitFlashEmissionBoost = 5f;
                c.shield.hitFlashAlphaBoost = 0.2f;
                c.shield.lowHealthAlphaScale = 0.25f;
                c.shield.lowHealthEmissionScale = 0.4f;
            });
            ShieldGenerator shield = PoweredShield(ShieldDir);
            Renderer dome = shield.Dome.GetComponent<Renderer>();
            Color baseColor = dome.sharedMaterial.GetColor("_BaseColor");
            Color baseEmission = dome.sharedMaterial.GetColor("_EmissionColor");
            var block = new MaterialPropertyBlock();

            (float alpha, float emission) Read()
            {
                dome.GetPropertyBlock(block);
                return (block.GetColor("_BaseColor").a, block.GetColor("_EmissionColor").b);
            }

            shield.Tick(0.01f); // 가득 찬 체력, 충돌 없음: 평소 값
            (float alpha, float emission) idle = Read();
            Assert.AreEqual(baseColor.a, idle.alpha, 1e-5f, "평소 알파 = 재질 알파");
            Assert.AreEqual(baseEmission.b, idle.emission, 1e-5f, "평소 발광 = 재질 발광");

            HitOnce(shield, MeteorSize.Small); // 100 -> 75, 충돌 순간 flash = 1
            float ratio = shield.HealthRatio;
            Assert.AreEqual(0.75f, ratio, 1e-4f);
            float emissionFactor = Mathf.Lerp(0.4f, 1f, ratio);                 // 체력 비율에 따른 옅어짐 (설정 0.4)
            float alphaFactor = Mathf.Lerp(0.25f, 1f, ratio);                   // 설정 0.25
            (float alpha, float emission) hit = Read();
            Assert.AreEqual(baseEmission.b * (emissionFactor + 5f), hit.emission, 1e-4f, "충돌 순간 발광 = 평소 x (체력 비율 배수 + 설정 5)");
            Assert.AreEqual(baseColor.a * alphaFactor + 0.2f, hit.alpha, 1e-5f, "충돌 순간 알파 = 평소 x 체력 비율 배수 + 설정 0.2");

            shield.Tick(1f); // 설정 2초의 절반: flash 0.5
            (float alpha, float emission) half = Read();
            Assert.AreEqual(baseEmission.b * (emissionFactor + 2.5f), half.emission, 1e-4f, "1초 뒤: 연출 지속 2초의 절반이 남았다");
            Assert.AreEqual(baseColor.a * alphaFactor + 0.1f, half.alpha, 1e-5f);

            shield.Tick(1f); // 2초: 끝
            (float alpha, float emission) after = Read();
            Assert.AreEqual(baseEmission.b * emissionFactor, after.emission, 1e-4f, "2초 뒤: 연출이 끝나고 체력에 따른 옅어짐만 남는다");
            Assert.AreEqual(baseColor.a * alphaFactor, after.alpha, 1e-5f);
            Metric.Log($"보호막 돔 연출(설정 값): 지속 2초·발광 +5·알파 +0.2·체력 비율 배수(알파 0.25~1, 발광 0.4~1) -> 평소 발광 {idle.emission:F4}/알파 {idle.alpha:F4}, 충돌 순간 발광 {hit.emission:F4}/알파 {hit.alpha:F4}, 1초 뒤 발광 {half.emission:F4}/알파 {half.alpha:F4}, 2초 뒤 발광 {after.emission:F4}/알파 {after.alpha:F4}");
        }

        [Test]
        public void TheDomeFlashPeak_WithTheAssetValues_StaysUnderTheOverexposureLimit()
        {
            // 톤맵이 없어 발광 피크가 1.8 을 넘기면 흰색으로 잘린다 (DevNotes 6장). 에셋의 돔 재질 발광 x (1 + 충돌 순간 최대 증가)도 1.8 이하여야 한다.
            world = TestWorld.Create();
            ShieldGenerator shield = PoweredShield(ShieldDir);
            ShieldConfig cfg = world.Config.shield;
            float basePeak = shield.Dome.GetComponent<Renderer>().sharedMaterial.GetColor("_EmissionColor").maxColorComponent;
            float flashPeak = basePeak * (1f + cfg.hitFlashEmissionBoost);
            Assert.LessOrEqual(flashPeak, 1.8f, "돔 충돌 순간 발광 피크 (재질 피크 x (1 + 설정))");
            Assert.Greater(cfg.hitFlashSeconds, 0f);
            Metric.Log($"보호막 돔 충돌 순간 발광 피크: 재질 {basePeak:F3} x (1 + {cfg.hitFlashEmissionBoost}) = {flashPeak:F3} (한계 1.8), 지속 {cfg.hitFlashSeconds}초·알파 +{cfg.hitFlashAlphaBoost}·체력 0 일 때 알파 {cfg.lowHealthAlphaScale}배·발광 {cfg.lowHealthEmissionScale}배");
        }

        // ── 실제 Update 루프: 자전하는 행성 위 돔이 웨이브 운석을 흡수 ──

        sealed class LiveWaveRun
        {
            public bool Ended, Absorbed, Impacted;
            public double SimSeconds;
            public int Frames;
            public float MaxDt, DtAtEnd, ShieldHealth, PlanetLife, PlanetMaxLife;
            public Vector3 HitPoint, DomeCenterAtEnd;
            public int Absorbs, Impacts, DebrisCount;
            public double GroundSpeed, ContactRadius;
            public MeteorConfig Small;
        }

        /// <summary>
        /// 새 세계에서 자전하는 행성(0.8도/초) 위 localDir 에 보호막 발생기를 세우고(powered 면 전력 연결) 그 지점을 겨냥한 웨이브 운석(소형, 자전 보정 생성)을 만들어
        /// 실제 Update 루프(60fps 로 맞춘 가변 Time.deltaTime)로 끝날 때까지 돌린다. 생성 고도를 150m 로 낮춰 몇 초 만에 끝난다.
        /// </summary>
        IEnumerator RunLiveWave(bool powered, LiveWaveRun run)
        {
            world?.Dispose();
            world = TestWorld.Create(c => c.wave.spawnAltitude = 150f);
            world.LimitFrameRate(60);
            Planet planet = world.Planet;
            Vector3 localDir = DropZoneTestUtil.ZoneCenterFor(planet, 0);
            ShieldGenerator shield = world.SpawnShield(localDir);
            if (powered) world.Gm.Power.Connect(world.SpawnExtractor(TestWorld.Dir(150f, 10f), 2, 1), shield);
            run.GroundSpeed = DropZoneTestUtil.SurfaceSpeed(planet, localDir);
            run.Small = world.Config.GetMeteor(MeteorSize.Small);
            run.ContactRadius = world.Config.shield.radius + run.Small.visualRadius;
            run.PlanetMaxLife = planet.MaxLife;
            yield return null;
            yield return null; // 첫 프레임들(길 수 있다)은 건너뛴다

            Action<MeteorEnd> onEnd = e =>
            {
                // 흡수/충돌이 일어난 Meteor.Update 안에서 읽는다: 돔은 이 프레임 끝 자세(행성 Update 가 이미 돌려 놓았다)다
                run.Ended = true;
                run.Absorbed = e.Absorbed;
                run.Impacted = e.Impacted;
                run.DtAtEnd = Time.deltaTime;
                run.HitPoint = shield.LastHitPoint;
                run.DomeCenterAtEnd = shield.Center;
                run.ShieldHealth = shield.Health;
            };
            Meteor.Ended += onEnd;
            try
            {
                Meteor meteor = world.Gm.Waves.SpawnMeteorToTarget(MeteorSize.Small, localDir);
                Assert.IsNotNull(meteor);
                float started = Time.realtimeSinceStartup;
                while (!run.Ended && run.SimSeconds < 30.0 && Time.realtimeSinceStartup - started < 60f)
                {
                    yield return null;
                    run.Frames++;
                    run.SimSeconds += Time.deltaTime;
                    run.MaxDt = Mathf.Max(run.MaxDt, Time.deltaTime);
                }
            }
            finally
            {
                Meteor.Ended -= onEnd;
            }
            run.Absorbs = world.Gm.Stats.MeteorsAbsorbed;
            run.Impacts = world.Gm.Stats.MeteorImpacts;
            run.DebrisCount = Debris.All.Count;
            run.PlanetLife = planet.Life;
        }

        [UnityTest]
        [Timeout(180000)]
        public IEnumerator RealUpdateLoop_AWaveMeteorOnTheSpinningPlanet_IsAbsorbedByTheDome_WhereTheControlHitsTheGround()
        {
            // 위의 돔 테스트들은 프레임 순서를 직접 흉내 낸다(행성 회전 후 Advance). 이 테스트는 실제 Unity Update 루프
            // (Planet.Update -100 -> Meteor.Update -> 돔 판정, 가변 Time.deltaTime, 새로 만든 운석의 첫 Update 는 다음 프레임)에서 같은 보장이 성립하는지 본다.
            var control = new LiveWaveRun();
            yield return RunLiveWave(false, control);
            Assert.IsTrue(control.Ended, "대조군 운석이 시간 안에 끝났다");
            Assert.IsTrue(control.Impacted, "대조군: 돔에 전력이 없으면 같은 운석이 겨냥한 지점에 충돌한다");
            Assert.IsFalse(control.Absorbed);
            Assert.AreEqual(1, control.Impacts);
            Assert.AreEqual(0, control.Absorbs);
            Assert.AreEqual(400f, control.ShieldHealth, "대조군: 꺼진 돔은 아무것도 막지 않았다");

            var shielded = new LiveWaveRun();
            yield return RunLiveWave(true, shielded);
            Assert.IsTrue(shielded.Ended, "운석이 시간 안에 끝났다");
            Assert.IsTrue(shielded.Absorbed, "돔이 켜져 있으면 실제 Update 루프에서도 지표에 닿기 전에 흡수된다");
            Assert.IsFalse(shielded.Impacted);
            Assert.AreEqual(1, shielded.Absorbs);
            Assert.AreEqual(0, shielded.Impacts, "지표 충돌 없음");
            Assert.AreEqual(0, shielded.DebrisCount, "파편 없음");
            Assert.AreEqual(375f, shielded.ShieldHealth, 1e-3f, "400 - 소형 25");
            Assert.AreEqual(shielded.PlanetMaxLife, shielded.PlanetLife, "행성 피해 없음");

            // 닿은 순간의 위치: 운석 중심은 (그 순간의) 돔 중심에서 돔 반지름 + 운석 반지름 만큼. 읽은 시점은 프레임 끝 자세라 돔이 그 프레임에 움직인 거리(지표 속도 x 프레임 길이) 이내로 어긋날 수 있다.
            float contactDistance = Vector3.Distance(shielded.HitPoint, shielded.DomeCenterAtEnd);
            float slack = (float)shielded.GroundSpeed * shielded.DtAtEnd + 0.02f;
            Assert.AreEqual((float)shielded.ContactRadius, contactDistance, slack, "접촉 거리 = 돔 반지름 + 운석 반지름 (± 그 프레임의 돔 이동량)");

            // 더 엄밀하게: 닿은 프레임에서 돔 중심은 '프레임 끝 자세'에서 '그 프레임의 실제 자전량(자전 속도 x Time.deltaTime)만큼 되돌린 자세' 사이를 지나왔다.
            // 운석 중심(HitPoint)이 이 선분 위의 어느 한 점(비율 t)에서 정확히 접촉 반경만큼 떨어져 있어야 한다 - 운석이 기억한 '지난 Advance 때의 자전 각도'가 실제 루프의 지난 프레임과 어긋나 있으면 이 값이 커진다.
            Planet livePlanet = world.Planet;
            Quaternion back = SphereMath.SpinRotation(livePlanet.Axis, -(double)(livePlanet.RotationSpeedDeg * shielded.DtAtEnd));
            Vector3 domeEnd = shielded.DomeCenterAtEnd;
            Vector3 domeStart = livePlanet.Center + back * (domeEnd - livePlanet.Center);
            float bestError = float.MaxValue, bestT = 0f;
            for (int i = 0; i <= 4000; i++)
            {
                float t = i / 4000f;
                float error = Mathf.Abs(Vector3.Distance(shielded.HitPoint, Vector3.Lerp(domeStart, domeEnd, t)) - (float)shielded.ContactRadius);
                if (error < bestError)
                {
                    bestError = error;
                    bestT = t;
                }
            }
            float frameSweep = Vector3.Distance(domeStart, domeEnd);
            Assert.Greater(frameSweep, 0.5f, "구성: 돔이 그 프레임에 0.5m 넘게 움직였다 (자전이 실제로 돌고 있다)");
            Assert.Less(bestError, 0.02f, "닿은 순간의 돔 중심(그 프레임의 자전 구간 위)과 운석 중심의 거리가 접촉 반경과 정확히 같은 지점이 있다");
            Assert.Greater(Vector3.Distance(shielded.HitPoint, world.Planet.Center) - world.Planet.Radius, 5f, "공중에서 막았다 (지표 5m 이상 위)");

            // 시각: 돔은 지표 속도로 운석 쪽으로 움직여 오므로 충돌 예정 시각보다 tau 일찍 닿는다 (DropZone/보호막 테스트와 같은 닫힌 식). 두 실행의 프레임 길이가 달라 ± 프레임 길이.
            MeteorConfig ms = shielded.Small;
            double a = shielded.GroundSpeed * shielded.GroundSpeed + (double)ms.fallSpeed * ms.fallSpeed;
            double b = 2.0 * ms.visualRadius * ms.fallSpeed;
            double c = (double)ms.visualRadius * ms.visualRadius - shielded.ContactRadius * shielded.ContactRadius;
            double tau = (-b + Math.Sqrt(b * b - 4.0 * a * c)) / (2.0 * a);
            double early = control.SimSeconds - shielded.SimSeconds;
            double tolerance = Math.Max(control.DtAtEnd, shielded.DtAtEnd) + 0.015;
            Assert.AreEqual(tau, early, tolerance, "흡수 시각 = 충돌 시각 - 상대 접근에 걸리는 시간");
            Metric.Log($"실제 Update 루프(60fps 제한, 자전 0.8도/초, 생성 고도 150m, 지표 속도 {shielded.GroundSpeed:F2}m/s): 돔 꺼짐 -> 충돌 {control.SimSeconds:F3}초({control.Frames}프레임) / 돔 켜짐 -> 흡수 {shielded.SimSeconds:F3}초({shielded.Frames}프레임, 최대 프레임 길이 {shielded.MaxDt * 1000f:F1}ms) = {early:F3}초 일찍 (기대 {tau:F3}초 ± {tolerance:F3}), 접촉 거리 {contactDistance:F3}m (기대 {shielded.ContactRadius:F1}m ± {slack:F3}m, 그 프레임 돔 이동 한도), 그 프레임의 돔 이동 {frameSweep:F3}m 위 비율 {bestT:F4} 에서 접촉 반경과의 차이 {bestError:E2}m, 보호막 {shielded.ShieldHealth}, 지표 충돌 {shielded.Impacts}·파편 {shielded.DebrisCount}");
        }
    }
}
