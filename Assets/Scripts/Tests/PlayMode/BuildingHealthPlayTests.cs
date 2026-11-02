using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public class BuildingHealthPlayTests
    {
        TestWorld world;
        static readonly Vector3 Home = TestWorld.Dir(30, 20);
        BuildingService Service => world.Gm.Buildings;

        [TearDown] public void Cleanup() => world?.Dispose();
        void Make() => world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0f);

        [TestCase(BuildingKind.Extractor, 150f, 55, 108)]
        [TestCase(BuildingKind.Turret, 150f, 55, 162)]
        [TestCase(BuildingKind.MissileLauncher, 150f, 55, 271)]
        [TestCase(BuildingKind.Laser, 150f, 33, 250)]
        [TestCase(BuildingKind.ShieldGenerator, 200f, 87, 326)]
        [TestCase(BuildingKind.Radar, 120f, 87, 163)]
        [TestCase(BuildingKind.Pylon, 100f, 142, 54)]
        [TestCase(BuildingKind.LaunchPad, 400f, 163, 109)]
        [TestCase(BuildingKind.Transmitter, 100f, 109, 434)]
        [TestCase(BuildingKind.Receiver, 100f, 109, 434)]
        [TestCase(BuildingKind.WirePoleMk1, 40f, 44, 22)]
        [TestCase(BuildingKind.WirePoleMk2, 60f, 87, 33)]
        [TestCase(BuildingKind.WirePoleMk3, 80f, 142, 54)]
        [TestCase(BuildingKind.NukeSilo, 500f, 272, 1356)]
        [TestCase(BuildingKind.ExtractorTier2, 300f, 217, 434)]
        [TestCase(BuildingKind.ExtractorTier3, 600f, 651, 1302)]
        [TestCase(BuildingKind.Headquarters, 1000f, 272, 271)]
        public void EveryKind_HasItsIndependentMaximum_AndHalfDamageRepairUsesTheIndependentPair(BuildingKind kind, float maximum, int repairWood, int repairOre)
        {
            Make();
            Building building = world.SpawnBuilding(kind, Home);
            IHealthTarget health = building;
            Assert.IsNull(building.GetComponent<IDamageable>(), "아군 건물은 권총의 적대 피해 대상이 아니다");
            Assert.IsNull(building.GetComponentInChildren<IDamageable>(true));
            Assert.AreSame(world.Planet, health.Body);
            Assert.AreEqual(maximum, health.MaxHitPoints);
            Assert.AreEqual(maximum, health.HitPoints);
            Assert.IsTrue(health.IsAlive);
            health.TakeHit(maximum * .5f);
            Assert.AreEqual(maximum * .5f, health.HitPoints);
            Assert.AreEqual(.5f, building.HitPointRatio);
            Assert.IsTrue(building.IsDamaged);
            var expected = new ResourceCost(repairWood, repairOre);
            Assert.AreEqual(expected, Service.RepairCostOf(building), "옛 설치기준의 실제 수리pair를 먼저 계산하고 총점/나무를217/20올림, 광석은차액 (HQ옛기준100/100)");
            world.SetFunds(repairWood, repairOre);
            int changes = 0;
            world.Gm.Wallet.Changed += _ => changes++;
            Assert.IsTrue(Service.TryRepair(building, out string message), message);
            Assert.AreEqual(maximum, building.HitPoints);
            Assert.IsFalse(building.IsDamaged);
            Assert.AreEqual(ResourceCost.Zero, world.Gm.Wallet.Balance);
            Assert.AreEqual(1, changes, "두 성분 결제는 한 번의 지갑 변경이다");
            Assert.IsFalse(Service.TryRepair(building, out _), "완전한 건물은 반복 결제하지 않는다");
            Assert.AreEqual(1, changes);
        }

        [TestCase(ResourceKind.Wood)]
        [TestCase(ResourceKind.Ore)]
        public void Repair_WithOneComponentShort_IsAtomic_DespiteAnAbundanceOfTheOther(ResourceKind lacking)
        {
            Make();
            Building building = world.SpawnTurret(Home);
            building.TakeHit(75);
            Assert.AreEqual(new ResourceCost(55, 162), Service.RepairCostOf(building));
            world.SetFunds(lacking == ResourceKind.Wood ? 54 : 999, lacking == ResourceKind.Ore ? 161 : 999);
            ResourceCost before = world.Gm.Wallet.Balance;
            int changes = 0;
            world.Gm.Wallet.Changed += _ => changes++;
            Assert.IsFalse(Service.TryRepair(building, out _));
            Assert.AreEqual(75f, building.HitPoints);
            Assert.AreEqual(before, world.Gm.Wallet.Balance);
            Assert.AreEqual(0, changes);
            Assert.IsTrue(building.IsAlive);
        }

        [Test]
        public void SmallFractionalDamage_CeilsBothRepairComponents_AndChangingTheRatioIsObserved()
        {
            Make();
            // Explicit old basis preserves the exact fractional-rounding regression.
            world.Config.build.turretCost = 80; world.Config.build.turretWood = 20;
            Building building = world.SpawnTurret(Home);
            building.TakeHit(7.5f); // HP5%: 20*.05*.5=.5 ->1, 60*.05*.5=1.5 ->2
            Assert.AreEqual(new ResourceCost(1, 2), Service.RepairCostOf(building));
            world.Config.health.repairRatio = 1f;
            Assert.AreEqual(new ResourceCost(1, 3), Service.RepairCostOf(building));
            world.Config.health.repairRatio = 0f;
            world.Drain();
            Assert.IsTrue(Service.TryRepair(building, out _));
            Assert.AreEqual(150f, building.HitPoints);
            Assert.AreEqual(ResourceCost.Zero, world.Gm.Wallet.Balance);
        }

        [TestCase(100f, 7, 20)]
        [TestCase(50f, 4, 10)]
        [TestCase(149f, 10, 30)]
        public void ActualHitPointFractions_DoNotOverchargeAtAnExactResourceBoundary(float damage, int wood, int ore)
        {
            Make();
            // Explicit old basis preserves the exact fractional-rounding regression.
            world.Config.build.turretCost = 80; world.Config.build.turretWood = 20;
            Building turret = world.SpawnTurret(Home);
            turret.TakeHit(damage);
            // 손실100/최대150에서 광석60*.5*100/150은 정확히20이다. float 비율을 먼저 만들면21로 올림될 수 있다.
            Assert.AreEqual(new ResourceCost(wood, ore), Service.RepairCostOf(turret));
            world.SetFunds(wood, ore);
            Assert.IsTrue(Service.TryRepair(turret, out string message), message);
            Assert.AreEqual(ResourceCost.Zero, world.Gm.Wallet.Balance);
            Assert.AreEqual(150f, turret.HitPoints);
        }

        // These are actual old rounded repair pairs scaled once, not repairs derived from the new install pair.
        [TestCase(.001f, 11, 11)]
        [TestCase(7.5f, 11, 22)]
        [TestCase(50f, 44, 108)]
        [TestCase(75f, 55, 162)]
        [TestCase(100f, 76, 217)]
        [TestCase(149f, 109, 325)]
        public void DefaultRepair_ScalesTheOldActualRoundedPairBeforePayingExactlyOnce(float damage, int wood, int ore)
        {
            Make(); Building turret = world.SpawnTurret(Home); turret.TakeHit(damage);
            Assert.AreEqual(new ResourceCost(wood, ore), Service.RepairCostOf(turret));
            world.SetFunds(wood, ore); int changes = 0; world.Gm.Wallet.Changed += _ => changes++;
            Assert.IsTrue(Service.TryRepair(turret, out string message), message);
            Assert.AreEqual(ResourceCost.Zero, world.Gm.Wallet.Balance); Assert.AreEqual(1, changes); Assert.AreEqual(150f, turret.HitPoints);
        }
        [TestCase(1f, 11, 11)]
        [TestCase(400f, 217, 217)]
        [TestCase(500f, 272, 271)]
        public void HeadquartersRepair_UsesTheOldReferencePairThenScalesTheActualRepair(float damage, int wood, int ore)
        {
            Make(); Building headquarters = world.SpawnBuilding(BuildingKind.Headquarters, Home); headquarters.TakeHit(damage);
            Assert.AreEqual(new ResourceCost(wood, ore), Service.RepairCostOf(headquarters));
            world.SetFunds(wood, ore); Assert.IsTrue(Service.TryRepair(headquarters, out string message), message);
            Assert.AreEqual(ResourceCost.Zero, world.Gm.Wallet.Balance); Assert.AreEqual(1000, headquarters.HitPoints);
        }
        [TestCase(868, 217, 76, 217)] // exact measured pair: legacy20/60, actual old repair7/20, scale217
        [TestCase(868, 218, 73, 217)] // one changed wood component: current218/650, ordinary scale20
        [TestCase(869, 217, 73, 218)] // one changed ore component: current217/652, ordinary scale20
        [TestCase(80, 20, 7, 20)]    // explicitly retained old numeric basis stays unscaled
        [TestCase(0, 0, 0, 0)]
        public void RepairBasisMatchingRequiresBothCurrentComponents_AndPreservesCustomOrZeroPrices(int total, int wood, int expectedWood, int expectedOre)
        {
            Make(); world.Config.build.turretCost = total; world.Config.build.turretWood = wood;
            Building turret = world.SpawnTurret(Home); turret.TakeHit(100);
            Assert.AreEqual(new ResourceCost(expectedWood, expectedOre), Service.RepairCostOf(turret));
        }

        [TestCase(1, 150f, 32, 64, 5, 10)]
        [TestCase(2, 300f, 128, 256, 20, 40)]
        [TestCase(3, 600f, 384, 768, 60, 120)]
        public void InPlaceUpgrades_KeepDamageAndMaximum_AndDoNotIncreaseRepairBasis(int tier, float maximum, int spentWood, int spentOre, int repairWood, int repairOre)
        {
            Make();
            // The old independent numeric basis isolates upgrade spending from changing default prices.
            world.Config.build.extractorCost = 60; world.Config.build.extractorWood = 20;
            world.Config.build.extractorTier2Cost = 240; world.Config.build.extractorTier2Wood = 80;
            world.Config.build.extractorTier3Cost = 720; world.Config.build.extractorTier3Wood = 240;
            Extractor extractor = world.SpawnExtractor(Home, tier);
            extractor.TakeHit(maximum * .5f);
            world.SetFunds(10000, 10000);
            for (int level = 2; level <= 3; level++)
            {
                Assert.IsTrue(Service.TryUpgrade(extractor, out string message), message);
                Assert.AreEqual(level, extractor.Level);
                Assert.AreEqual(maximum, extractor.MaxHitPoints);
                Assert.AreEqual(maximum * .5f, extractor.HitPoints, "승급은 구조 체력을 회복하지 않는다");
            }
            Assert.AreEqual(new ResourceCost(spentWood, spentOre), extractor.UpgradeSpent);
            Assert.AreEqual(new ResourceCost(repairWood, repairOre), Service.RepairCostOf(extractor), "누적 업그레이드 비용은 수리 기준에서 제외한다");
            ResourceCost before = world.Gm.Wallet.Balance;
            Assert.IsTrue(Service.TryRepair(extractor, out _));
            Assert.AreEqual(before - new ResourceCost(repairWood, repairOre), world.Gm.Wallet.Balance);
            Assert.AreEqual(maximum, extractor.HitPoints);
            Assert.AreEqual(3, extractor.Level);
        }

        [Test]
        public void Damage_DoesNotRegenerate_AndFatalDamageRunsTheExistingBreakExactlyOnce()
        {
            Make();
            Building building = world.SpawnTurret(Home);
            int destroyed = 0;
            building.Destroyed += _ => destroyed++;
            building.TakeHit(40);
            building.TakeHit(0); building.TakeHit(-2); building.TakeHit(float.NaN); building.TakeHit(float.PositiveInfinity);
            Assert.AreEqual(110f, building.HitPoints);
            world.StepWorld(30f);
            Assert.AreEqual(110f, building.HitPoints, "건물 체력은 자동 재생하지 않는다");
            building.TakeHit(1000);
            Assert.IsTrue(building.IsDestroyed);
            Assert.IsFalse(building.IsAlive);
            Assert.AreEqual(0f, building.HitPoints);
            CollectionAssert.DoesNotContain(Building.All, building);
            Assert.AreEqual(1, destroyed);
            Assert.AreEqual(1, world.Gm.Stats.BuildingsDestroyed);
            Assert.AreEqual(150f, world.Gm.Stats.BuildingDamageTaken, "초과 피해와 Break에서 중복 집계하지 않는다");
            building.TakeHit(1); building.Break(); building.RestoreHitPoints();
            Assert.AreEqual(0f, building.HitPoints);
            Assert.AreEqual(1, destroyed);
            Assert.AreEqual(1, world.Gm.Stats.BuildingsDestroyed);
            Assert.IsFalse(Service.TryRepair(building, out _));
            Assert.IsFalse(Service.TryRepair(null, out _));
        }

        [Test]
        public void ChangedMaximum_ClampsDownButDoesNotHealWhenItIncreases_AndUnqueriedBuildingsInitializeLazily()
        {
            Make();
            Building building = world.SpawnTurret(Home);
            Assert.AreEqual(150f, building.HitPoints);
            building.TakeHit(40);
            world.Config.health.hitPointsByKind[(int)BuildingKind.Turret] = 300;
            Assert.AreEqual(300f, building.MaxHitPoints);
            Assert.AreEqual(110f, building.HitPoints);
            world.Config.health.hitPointsByKind[(int)BuildingKind.Turret] = 80;
            Assert.AreEqual(80f, building.HitPoints);
            world.Config.health.hitPointsByKind[(int)BuildingKind.Turret] = 300;
            Assert.AreEqual(80f, building.HitPoints);
            Building unqueried = world.SpawnRadar(world.Offset(Home, 30, Vector3.forward));
            world.Config.health.hitPointsByKind[(int)BuildingKind.Radar] = 240;
            Assert.AreEqual(240f, unqueried.HitPoints, "아직 체력을 쓰지 않은 프리팹은 현재 설정으로 초기화한다");
        }

        [Test]
        public void DomeHealthAndBuildingHitPoints_AreIndependent()
        {
            Make();
            ShieldGenerator shield = world.SpawnShield(Home);
            shield.SetHealth(100);
            shield.TakeHit(50);
            Assert.AreEqual(150f, shield.HitPoints);
            Assert.AreEqual(100f, shield.Health);
            shield.RestoreHitPoints();
            Assert.AreEqual(200f, shield.HitPoints);
            Assert.AreEqual(100f, shield.Health, "건물 수리로 보호막을 회복하지 않는다");
            shield.SetHealth(20);
            Assert.AreEqual(200f, shield.HitPoints);
        }

        [TestCase(1f)]
        [TestCase(10000f)]
        public void ActualMeteorImpact_StillBreaksTheBuildingRegardlessOfItsHitPoints(float maximum)
        {
            world = TestWorld.Create(c => { c.planet.rotationSpeedDeg = 0; c.health.hitPointsByKind[(int)BuildingKind.Turret] = maximum; });
            Building building = world.SpawnTurret(Home);
            Building far = world.SpawnTurret(world.Offset(Home, 50, Vector3.forward));
            Assert.AreEqual(maximum, building.HitPoints);
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, building.transform.position + Home * 10);
            meteor.Advance(1f);
            Assert.IsFalse(meteor.IsAlive);
            Assert.IsTrue(building.IsDestroyed, "운석은 HP 비례 피해 대신 기존 범위 내 Break 규칙이다");
            Assert.AreEqual(0f, building.HitPoints);
            Assert.IsTrue(far.IsAlive);
            Assert.AreEqual(maximum, far.HitPoints);
        }
    }
}
