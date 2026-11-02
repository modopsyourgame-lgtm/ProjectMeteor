using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 조준 판정 자체는 기존 실제 입력/HUD 시험이 맡는다. 여기서는 AimedBuilding만 고정해 캐시 입력을 하나씩 바꾸고
    /// 같은 순간의 기존 문자열 생성 경로와 정확히 비교한다. 반올림 경계, 숨은 값, 이름 생성, 전력·전선·시설별 상태를 검사한다.
    /// </summary>
    public sealed class HudTargetCachePlayTests
    {
        static readonly PropertyInfo AimProperty = typeof(PlayerInteractor).GetProperty("AimedBuilding");
        TestWorld world;
        HudView hud;
        PlayerInteractor interactor;
        Text label;
        GameManager Gm => world.Gm;

        [UnitySetUp]
        public IEnumerator Setup()
        {
            world = TestWorld.Create(c =>
            {
                foreach (MeteorConfig meteor in c.meteors) { meteor.fallSpeed = 0f; meteor.health = 100000f; }
            }, withPlayer: true, asteroids: true);
            world.Planet.RotationSpeedDeg = 0f;
            GameInput.Source = new FakeInput();
            world.CreateCamera();
            var go = new GameObject("HUD target cache test");
            world.Track(go);
            hud = go.AddComponent<HudView>();
            yield return null;
            yield return null;
            interactor = Gm.Player.GetComponent<PlayerInteractor>();
            interactor.enabled = false;
            label = hud.Canvas.transform.Find("Target/TargetText").GetComponent<Text>();
            world.Fund(10000, 10000);
        }

        [TearDown]
        public void Cleanup() => world?.Dispose();

        void Aim(Building building)
        {
            AimProperty.SetValue(interactor, building);
            hud.RefreshNow();
        }

        void Stable()
        {
            int before = hud.TargetRebuildCount;
            string text = label.text;
            for (int i = 0; i < 20; i++) hud.RefreshNow();
            Assert.AreEqual(before, hud.TargetRebuildCount, "표시값이 그대로이면 재생성하지 않는다");
            Assert.AreSame(text, label.text, "같은 문자열 객체를 쓴다");
        }

        void Change(Action mutation, bool expectedChange = true)
        {
            int before = hud.TargetRebuildCount;
            mutation();
            Gm.Power.MarkDirty();
            Gm.Detection.Invalidate();
            hud.RefreshNow();
            Assert.AreEqual(expectedChange ? 1 : 0, hud.TargetRebuildCount - before, "표시값 변경만 재생성");
            string optimized = label.text;
            hud.LegacyTargetRefresh = true;
            hud.RefreshNow();
            Assert.AreEqual(optimized, label.text, "캐시 결과는 같은 순간의 기존 문자열 경로와 완전히 같다");
            hud.LegacyTargetRefresh = false;
            hud.RefreshNow();
            Stable();
        }

        [Test]
        public void EveryBuildingKindCachesItsNameAndWireUsage_AndMatchesTheLegacyText()
        {
            Extractor helper = world.SpawnExtractor(Vector3.down, 2, 1);
            foreach (BuildingKind kind in Enum.GetValues(typeof(BuildingKind)))
            {
                Building b = world.SpawnBuilding(kind, Vector3.up);
                Aim(b);
                StringAssert.Contains(b.DisplayName, label.text);
                Stable();
                Change(() => Assert.IsTrue(Gm.Power.Connect(b, helper)));
                StringAssert.Contains("전선 연결 1/", label.text);
                Change(() => Assert.IsTrue(Gm.Power.Disconnect(b, helper)));
                StringAssert.Contains("전선 연결 0/", label.text);
                b.Dismantle();
                Aim(null);
                Assert.IsFalse(label.transform.parent.gameObject.activeSelf);
            }
        }

        [Test]
        public void ExtractorKeysCoverVisibleOutputRoundingTierLevelCostAndInPlaceUpgrade()
        {
            // Keep the original cache-key rounding sequence independent of the new balance prices.
            Gm.Config.build.extractorCost = 60; Gm.Config.build.extractorWood = 20;
            Extractor ex = world.SpawnExtractor(Vector3.up);
            Aim(ex);
            Change(() => Gm.Config.energy.outputByTier[0] = 30.01f, false);
            Change(() => Gm.Config.energy.outputByTier[0] = 30.06f);
            Change(() => world.Planet.SetLife(world.Planet.MaxLife * 0.5f));
            Change(() => Gm.Config.energy.upgradeCostRatios[0] = 0.75f);
            StringAssert.Contains("비용 <b>나무 15 · 광석 30</b>", label.text);
            Change(() => Gm.Config.build.extractorCost = 80);
            StringAssert.Contains("비용 <b>나무 15 · 광석 45</b>", label.text);
            int totalCost = Gm.Config.build.extractorCost;
            Change(() => Gm.Config.build.extractorWood += 4);
            Assert.AreEqual(totalCost, Gm.Config.build.extractorCost, "설치 총점은 그대로다");
            StringAssert.Contains("비용 <b>나무 18 · 광석 42</b>", label.text);
            Change(() => Gm.Config.energy.tierMaxLevel = 2);
            Change(() => Gm.Config.energy.tierMaxLevel = 3);
            Change(() => Gm.Config.energy.upgradeBaseCost = 50f, false);
            Change(() => Gm.Config.energy.maxLevel = 4, false);
            Building blocker = null;
            Change(() => blocker = world.SpawnTurret(Vector3.up), false);
            StringAssert.DoesNotContain("공간 부족", label.text);
            Change(() => blocker.Dismantle(), false);
            GameObject sameObject = ex.gameObject;
            Change(() =>
            {
                Assert.IsTrue(Gm.Buildings.TryUpgrade(ex, out string message), message);
                Assert.AreSame(sameObject, ex.gameObject, "업그레이드는 같은 객체에서 진행된다");
            });
            StringAssert.Contains("추출기 1단 Lv.2", label.text);
            Change(() => Gm.Config.energy.upgradeCostRatios[1] = 1.2f);
            Change(() => Gm.Config.energy.tierMaxLevel = 2);
            StringAssert.Contains("최대 레벨", label.text);
            Change(() => Gm.Config.energy.upgradeCostRatios[1] = 1.3f, false);

            foreach (int tier in new[] { 2, 3 })
            {
                Extractor next = world.SpawnExtractor(Vector3.right, tier, 1);
                Aim(next);
                StringAssert.Contains("추출기 " + tier + "단 Lv.1", label.text);
                StringAssert.Contains("비용 <b>" + next.NextUpgradeCost + "</b>", label.text);
                Change(() =>
                {
                    if (tier == 2) Gm.Config.build.extractorTier2Cost += 4;
                    else Gm.Config.build.extractorTier3Cost += 4;
                });
                StringAssert.Contains("비용 <b>" + next.NextUpgradeCost + "</b>", label.text);
                Stable();
            }

            Extractor asteroidEx = (Extractor)world.SpawnBuilding(world.AsteroidNamed("L1"), BuildingKind.Extractor, Vector3.up);
            Aim(asteroidEx);
            Change(() => Gm.Config.asteroid.extractorOutputMultiplier = 0.75f);
            StringAssert.Contains("소행성 ×0.8", label.text);
            Change(() => world.Planet.SetLife(world.Planet.MaxLife * 0.4f), false);
        }

        [Test]
        public void TurretAndMissileKeysTrackModeTargetPowerAndOnlyDisplayedReloadChanges()
        {
            Extractor power = world.SpawnExtractor(Vector3.right, 2, 1);
            Turret turret = world.SpawnTurret(Vector3.up);
            Gm.Power.Connect(power, turret);
            Aim(turret);
            Change(() => turret.TargetMode = TargetSelector.Next(turret.TargetMode));
            Meteor meteor = world.SpawnMeteor(MeteorSize.Large, world.Planet.Center + Vector3.up * (world.Planet.Radius + 120f));
            Change(() => turret.Tick(0.01f));
            StringAssert.Contains("표적  조준 중", label.text);
            Change(() => Gm.Config.turret.energyConsumption = 12.01f, false);
            Change(() => Gm.Config.turret.energyConsumption = 12.06f);
            Change(() => Gm.Power.Disconnect(power, turret));
            StringAssert.Contains("효율  0%", label.text);
            meteor.TakeDamage(meteor.Health);
            Change(() => turret.Tick(0.01f));

            MissileLauncher launcher = world.SpawnMissileLauncher(Vector3.up);
            Gm.Power.Connect(power, launcher);
            meteor = world.SpawnMeteor(MeteorSize.Large, world.Planet.Center + Vector3.up * (world.Planet.Radius + 120f));
            Aim(launcher);
            Change(() => launcher.Tick(0.01f));
            StringAssert.Contains("재장전  3.0초", label.text);
            Change(() => launcher.Tick(0.001f), false);
            Change(() => launcher.Tick(0.11f));
            Change(() => Gm.Power.Disconnect(power, launcher));
            StringAssert.Contains("정지 (전력 없음)", label.text);
            Change(() => launcher.Tick(1f), false);
            Change(() => Gm.Power.Connect(power, launcher));
        }

        [Test]
        public void AReservedLaserDistinguishesUndetectedWaitingFromZeroPowerEvenWhenBothDisplayZeroPercent()
        {
            Gm.Config.detection.baseAltitude = 100f;
            // 출력 30이면 레이더와 레이저 모두 충족되어 처음부터 탐지한다. 부족 상태를 명시해 예약 문구 경계를 지킨다.
            Gm.Config.energy.outputByTier[0] = 10f;
            Laser laser = world.SpawnLaser(Vector3.up);
            Radar radar = world.SpawnRadar(world.Offset(Vector3.up, 40f, Vector3.forward));
            Extractor power = world.SpawnExtractor(world.Offset(Vector3.up, 40f, Vector3.right));
            Gm.Power.Connect(power, radar);
            Gm.Power.Connect(power, laser);
            Meteor meteor = world.SpawnMeteor(MeteorSize.Large, world.Planet.Center + Vector3.up * (world.Planet.Radius + 550f));
            Aim(laser);
            Change(() => laser.Tick(0.01f));
            Assert.IsTrue(laser.IsEngaging);
            Assert.IsFalse(laser.BeamActive);
            StringAssert.Contains("미탐지 · 전력 예약", label.text);
            Change(() => { Gm.Config.energy.outputByTier[0] = 0f; Gm.Power.MarkDirty(); laser.Tick(0.01f); });
            StringAssert.Contains("꺼짐 (전력 없음)", label.text);
            Change(() => { Gm.Config.energy.outputByTier[0] = 0.001f; Gm.Power.MarkDirty(); laser.Tick(0.01f); });
            StringAssert.Contains("효율  0%", label.text);
            StringAssert.Contains("미탐지 · 전력 예약", label.text);
            Change(() => { Gm.Config.energy.outputByTier[0] = 90f; Gm.Power.MarkDirty(); laser.Tick(0.01f); });
            StringAssert.Contains("발사 중", label.text);
            Change(() => Gm.Config.laser.damagePerSecond = 42f);
            meteor.TakeDamage(meteor.Health);
            Change(() => laser.Tick(0.01f));
            StringAssert.Contains("대기 (표적 없음)", label.text);
        }

        [Test]
        public void ShieldKeysTrackHealthRegenAndTheRoundedRestartClock()
        {
            ShieldGenerator shield = world.SpawnShield(Vector3.up);
            Extractor power = world.SpawnExtractor(Vector3.right, 2, 1);
            Gm.Power.Connect(power, shield);
            Aim(shield);
            Change(() => shield.SetHealth(shield.MaxHealth * 0.5f));
            var model = (ShieldModel)typeof(ShieldGenerator).GetField("model", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(shield);
            Change(() => model.Hit(1f));
            StringAssert.Contains("회복 대기", label.text);
            Change(() => shield.Tick(0.001f), false);
            Change(() => shield.Tick(0.11f));
            Change(() => shield.Tick(Gm.Config.shield.regenDelaySeconds));
            StringAssert.Contains("회복 중", label.text);
            Change(() => Gm.Config.shield.regenPerSecond += 1f);
            Change(() => shield.SetHealth(0f));
            StringAssert.Contains("재가동까지", label.text);
            Change(() => shield.Tick(0.001f), false);
            Change(() => shield.Tick(1.1f));
            Change(() => Gm.Power.Disconnect(power, shield));
            StringAssert.Contains("재가동 정지", label.text);
            Change(() => shield.Tick(10f), false);
            Change(() => { Gm.Config.energy.outputByTier[3] = shield.Consumption * 0.5f; Gm.Power.Connect(power, shield); });
            StringAssert.Contains("전력 50%", label.text);
            Change(() => shield.Tick(shield.RestartRemaining * 2f + 1f));
            Assert.IsFalse(shield.IsOffline);
        }

        [Test]
        public void RadarPylonRelayAndWirePoleKeysFollowTheirDisplayedConfigurationAndTopology()
        {
            Extractor power = world.SpawnExtractor(Vector3.down, 2, 1);
            Radar radar = world.SpawnRadar(Vector3.up);
            Gm.Power.Connect(power, radar);
            Aim(radar);
            Change(() => Gm.Config.radar.zoneRadius += 100f);
            Change(() => Gm.Config.radar.altitudeBonus += 100f);
            Change(() => Gm.Config.detection.maxAltitude += 100f);
            Change(() => Gm.Power.Disconnect(power, radar));
            Change(() => Gm.Config.radar.energyConsumption = 0f);
            StringAssert.Contains("효율  100%", label.text);
            Pylon pylon = world.SpawnPylon(Vector3.up);
            Aim(pylon);
            Change(() => { Gm.Config.pylon.radius += 5f; Gm.Power.MarkLinksDirty(); });
            Building neighbor = null;
            Change(() => neighbor = world.SpawnTurret(world.Offset(Vector3.up, 20f, Vector3.forward)));
            Change(() => neighbor.Dismantle());
            WirePole pole = world.SpawnWirePole(Vector3.up, 2);
            Aim(pole);
            Change(() => Gm.Config.wire.poleCapacityMk2++);
            Change(() => Gm.Power.Connect(pole, power));
            Change(() => Gm.Power.Disconnect(pole, power));

            Transmitter tx = (Transmitter)world.SpawnBuilding(BuildingKind.Transmitter, Vector3.up);
            Receiver rx = (Receiver)world.SpawnBuilding(BuildingKind.Receiver, world.Offset(Vector3.up, 40f, Vector3.right));
            Aim(tx);
            Change(() => Gm.Transmission.Pair(tx, rx));
            StringAssert.Contains("짝  수신기", label.text);
            Change(() => Gm.Config.transmission.maxDistance += 100f);
            Change(() => { rx.transform.position += rx.transform.right * 10f; Gm.Transmission.Evaluate(); });
            Change(() => { Gm.Config.transmission.maxDistance = 1f; Gm.Transmission.Evaluate(); });
            StringAssert.Contains("거리 초과", label.text);
            Change(() => Gm.Transmission.Unpair(tx));
            StringAssert.Contains("짝  없음", label.text);
        }
    }
}
