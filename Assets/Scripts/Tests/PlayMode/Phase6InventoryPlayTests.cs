using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>Actual world payment/collection boundaries. Strict-capacity cases never use fixture funding or resizing.</summary>
    public sealed class Phase6InventoryPlayTests
    {
        TestWorld world;
        GameManager Gm => world.Gm;
        InventoryState Inventory => Gm.Inventory;
        Wallet Wallet => Gm.Wallet;
        static SlotRef S(int index) => new SlotRef(InventoryArea.Storage, index);
        static SlotRef H(int index) => new SlotRef(InventoryArea.Hotbar, index);

        [TearDown] public void Cleanup() => world?.Dispose();

        void Create(bool resources = false, bool asteroids = false, bool headquarters = false, bool lockDev = true)
        {
            world = TestWorld.Create(c =>
            {
                c.planet.rotationSpeedDeg = 0;
                c.resources.spawnClearRadius = 0;
                c.resources.oreReserve = 25;
            }, withPlayer: true, withResources: resources, asteroids: asteroids, withHeadquarters: headquarters);
            GameInput.Source = new FakeInput();
            if (lockDev) Gm.Dev.LockForAutomation();
            Assert.IsFalse(Gm.Dev.FlightEnabled); Assert.IsFalse(Gm.Dev.InfiniteResourcesEnabled);
            AssertStrict();
        }
        void AssertStrict()
        {
            Assert.AreEqual(30, Inventory.StorageCount); Assert.AreEqual(9, Inventory.HotbarCount);
            Assert.AreEqual(500, Inventory.GetDefinition(ItemId.Wood).maxStack);
            Assert.AreEqual(500, Inventory.GetDefinition(ItemId.Ore).maxStack);
            Assert.AreEqual(1, Inventory.Count(ItemId.Pistol)); Assert.AreEqual(1, Inventory.Count(ItemId.GatherTool));
        }
        void FillStrict(ResourceCost amount)
        {
            Assert.IsTrue(Wallet.TrySpendNormally(Wallet.Balance));
            Assert.IsTrue(Wallet.TryAdd(amount), "the declared setup must fit the real default slots");
            Assert.AreEqual(amount, Wallet.Balance); AssertStrict();
        }
        ItemStack[] Snapshot()
        {
            var values = new ItemStack[Inventory.StorageCount + Inventory.HotbarCount];
            for (int i = 0; i < Inventory.StorageCount; i++) values[i] = Inventory.GetSlot(S(i));
            for (int i = 0; i < Inventory.HotbarCount; i++) values[Inventory.StorageCount + i] = Inventory.GetSlot(H(i));
            return values;
        }
        ResourceNode FindNode(ResourceKind kind)
        {
            var nodes = new List<ResourceNode>();
            for (int y = 62; y < 72; y++)
            for (int x = 62; x < 72; x++)
            {
                Gm.Resources.GetNodes(world.Planet, new ChunkId(2, Gm.Config.resources.cellDepth, x, y), nodes);
                foreach (ResourceNode node in nodes) if (node.Kind == kind) return node;
            }
            Assert.Fail("positive setup: default resource geometry contains " + kind); return default;
        }
        static ResourceCost Drops(CelestialBody body, ResourceDropSource source)
        {
            ResourceCost amount = ResourceCost.Zero;
            foreach (Debris drop in Debris.All)
            {
                if (drop == null || drop.Collected || drop.Body != body || drop.Source != source) continue;
                Assert.IsTrue(drop.Id == ItemId.Wood || drop.Id == ItemId.Ore);
                amount += drop.Id == ItemId.Wood ? new ResourceCost(drop.Amount, 0) : new ResourceCost(0, drop.Amount);
            }
            return amount;
        }

        [Test]
        public void DefaultWorldStoresRealToolsAndResources_AndActualBuildingPaymentConsumesHotbarWoodAtomically()
        {
            Create();
            Assert.AreSame(Wallet.Inventory, Inventory); Assert.AreEqual(new ResourceCost(250, 434), Wallet.Balance);
            Assert.AreEqual(new ItemStack(ItemId.Pistol, 1), Inventory.GetSlot(H(0)));
            Assert.AreEqual(new ItemStack(ItemId.GatherTool, 1), Inventory.GetSlot(H(1)));
            Assert.AreEqual(0, Inventory.SelectedIndex); Assert.AreEqual(ItemUseKind.Pistol, Inventory.SelectedUse);
            int changes = 0; Wallet.Changed += _ => changes++;
            Assert.AreEqual(new ItemStack(ItemId.Wood, 250), Inventory.GetSlot(S(0)));
            Assert.IsTrue(Inventory.TryMoveOrMergeOrSwap(S(0), H(8)));
            Assert.AreEqual(0, changes, "moving the same resources is neither income nor expenditure");
            Assert.IsTrue(Inventory.GetSlot(S(0)).IsEmpty);
            int version = Inventory.Version;
            Vector3 direction = TestWorld.Dir(30, 20);
            Placement placement = Gm.Buildings.EvaluateAt(world.SurfacePoint(direction), Vector3.forward, null, BuildingKind.Extractor);
            Assert.AreEqual(PlaceResult.Ok, placement.Result);
            Building built = Gm.Buildings.Place(BuildingKind.Extractor, placement, out ResourceCost paid);
            Assert.IsNotNull(built); Assert.AreEqual(new ResourceCost(217, 434), paid);
            Assert.AreEqual(new ResourceCost(33, 0), Wallet.Balance);
            Assert.AreEqual(new ItemStack(ItemId.Wood, 33), Inventory.GetSlot(H(8)));
            Assert.AreEqual(version + 1, Inventory.Version); Assert.AreEqual(1, changes);
            AssertStrict();
        }

        [Test]
        public void StrictDefaultInventory_ActualDerivedUpgradeConsumesTheScaledOldPaymentFromHotbarWoodOnce()
        {
            Create(); Extractor extractor = world.SpawnExtractor(TestWorld.Dir(30,20));
            Assert.AreEqual(new ResourceCost(131,260), extractor.NextUpgradeCost);
            Assert.IsTrue(Inventory.TryMoveOrMergeOrSwap(S(0),H(8)));
            int version = Inventory.Version, changes = 0; Wallet.Changed += _ => changes++;
            Assert.IsTrue(Gm.Buildings.TryUpgrade(extractor,out string message),message);
            Assert.AreEqual(new ResourceCost(119,174),Wallet.Balance);
            Assert.AreEqual(new ItemStack(ItemId.Wood,119),Inventory.GetSlot(H(8)));
            Assert.AreEqual(new ResourceCost(131,260),extractor.UpgradeSpent); Assert.AreEqual(2,extractor.Level);
            Assert.AreEqual(version+1,Inventory.Version); Assert.AreEqual(1,changes); AssertStrict();
        }
        [TestCase(ResourceKind.Wood)]
        [TestCase(ResourceKind.Ore)]
        public void StrictDerivedUpgrade_WithEitherScaledComponentShortChangesNoSlotLevelOrSpent(ResourceKind lacking)
        {
            Create(); Extractor extractor = world.SpawnExtractor(TestWorld.Dir(30,20));
            FillStrict(lacking == ResourceKind.Wood ? new ResourceCost(130,1259) : new ResourceCost(1130,259));
            ItemStack[] slots = Snapshot(); ResourceCost balance = Wallet.Balance; int version = Inventory.Version, changes = 0;
            Wallet.Changed += _ => changes++;
            Assert.IsFalse(Gm.Buildings.TryUpgrade(extractor,out _));
            CollectionAssert.AreEqual(slots,Snapshot()); Assert.AreEqual(balance,Wallet.Balance);
            Assert.AreEqual(version,Inventory.Version); Assert.AreEqual(0,changes); Assert.AreEqual(1,extractor.Level);
            Assert.AreEqual(ResourceCost.Zero,extractor.UpgradeSpent); AssertStrict();
        }
        [Test]
        public void StrictHeadquartersOneHitPointRepair_RequiresBothElevenUnitComponentsAndPaysExactlyOnce()
        {
            Create(headquarters:true); Headquarters headquarters = Gm.Headquarters; headquarters.TakeHit(1);
            Assert.AreEqual(999,headquarters.HitPoints); Assert.AreEqual(new ResourceCost(11,11),Gm.Buildings.RepairCostOf(headquarters));
            FillStrict(new ResourceCost(11,10)); int version = Inventory.Version;
            Assert.IsFalse(Gm.Buildings.TryRepair(headquarters,out _)); Assert.AreEqual(version,Inventory.Version);
            Assert.AreEqual(new ResourceCost(11,10),Wallet.Balance); Assert.AreEqual(999,headquarters.HitPoints);
            FillStrict(new ResourceCost(11,11)); version = Inventory.Version; int changes = 0; Wallet.Changed += _ => changes++;
            Assert.IsTrue(Gm.Buildings.TryRepair(headquarters,out string message),message);
            Assert.AreEqual(ResourceCost.Zero,Wallet.Balance); Assert.AreEqual(version+1,Inventory.Version); Assert.AreEqual(1,changes);
            Assert.AreEqual(1000,headquarters.HitPoints); AssertStrict();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AFullBagRefusesActualGatherWithoutChangingTheNodeOrInventory_EvenWithFreePayments(bool free)
        {
            Create(resources: true, lockDev: false);
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(free));
            ResourceNode tree = FindNode(ResourceKind.Wood);
            var handle = new ResourceHandle(world.Planet, tree.Id);
            FillStrict(new ResourceCost(18500, 0));
            Assert.IsFalse(Wallet.CanAdd(new ResourceCost(1, 0))); Assert.IsFalse(Wallet.CanAdd(new ResourceCost(0, 1)));
            ItemStack[] before = Snapshot(); int version = Inventory.Version, changes = 0;
            int obstacleVersion = Gm.Resources.GetObstacleVersion(world.Planet, tree.Id.Cell);
            Wallet.Changed += _ => changes++;
            Assert.IsFalse(Gm.Resources.TryGather(handle, out ResourceCost gained, out GatherFailure failure));
            Assert.AreEqual(GatherFailure.InventoryFull, failure); Assert.AreEqual(ResourceCost.Zero, gained);
            Assert.AreEqual(20, Gm.Resources.Remaining(handle)); Assert.IsTrue(Gm.Resources.IsAvailable(handle));
            Assert.AreEqual(obstacleVersion, Gm.Resources.GetObstacleVersion(world.Planet, tree.Id.Cell));
            Assert.AreEqual(version, Inventory.Version); CollectionAssert.AreEqual(before, Snapshot());
            Assert.AreEqual(0, changes); Assert.AreEqual(0, Gm.Stats.ResourcesCollected);
            Gm.SetPlayTime(400);
            Assert.AreEqual(20, Gm.Resources.Remaining(handle), "a refused harvest never started a regrowth timer");
            Assert.IsTrue(Wallet.TrySpendNormally(new ResourceCost(20, 0)));
            Assert.IsTrue(Gm.Resources.TryGather(handle, out gained, out failure));
            Assert.AreEqual(GatherFailure.None, failure); Assert.AreEqual(new ResourceCost(20, 0), gained);
            Assert.AreEqual(new ResourceCost(18500, 0), Wallet.Balance); Assert.AreEqual(20, Gm.Stats.ResourcesCollected);
            Assert.AreEqual(0, Gm.Resources.Remaining(handle)); AssertStrict();
        }

        [Test]
        public void TheFinalFiveOreUseTheirActualCapacityRequirement_RatherThanTheNominalTenOrePulse()
        {
            Create(resources: true); ResourceNode ore = FindNode(ResourceKind.Ore);
            var handle = new ResourceHandle(world.Planet, ore.Id);
            Assert.IsTrue(Gm.Resources.TryGather(handle, out _)); Assert.IsTrue(Gm.Resources.TryGather(handle, out _));
            Assert.AreEqual(5, Gm.Resources.Remaining(handle)); Assert.AreEqual(20, Gm.Stats.ResourcesCollected);
            FillStrict(new ResourceCost(18000, 495));
            Assert.IsTrue(Wallet.CanAdd(new ResourceCost(0, 5))); Assert.IsFalse(Wallet.CanAdd(new ResourceCost(0, 10)));
            Assert.IsTrue(Gm.Resources.TryGather(handle, out ResourceCost gained, out GatherFailure failure));
            Assert.AreEqual(GatherFailure.None, failure); Assert.AreEqual(new ResourceCost(0, 5), gained);
            Assert.AreEqual(new ResourceCost(18000, 500), Wallet.Balance);
            Assert.AreEqual(25, Gm.Stats.ResourcesCollected); Assert.AreEqual(0, Gm.Resources.Remaining(handle));
            Assert.IsFalse(Gm.Resources.IsAvailable(handle)); AssertStrict();
        }

        [Test]
        public void ActualNearbyLootPickupCanBeZeroPartialAndComplete_WithoutLosingTheOriginalOrDoubleCounting()
        {
            Create(); FillStrict(new ResourceCost(18000, 500));
            Debris drop = Debris.Spawn(Gm.Player.transform.position + Gm.Player.Up * .3f, 25);
            Assert.IsNotNull(drop); drop.Fall(1); Assert.IsTrue(drop.Landed);
            Assert.AreEqual(ItemId.Ore, drop.Id); Assert.AreEqual(ResourceDropSource.Loot, drop.Source);
            var interactor = Gm.Player.GetComponent<PlayerInteractor>(); int version = Inventory.Version;
            Assert.AreEqual(0, interactor.CollectNearby()); Assert.IsFalse(drop.Collected); Assert.AreEqual(25, drop.Amount);
            Assert.IsTrue(Debris.All.Contains(drop)); Assert.AreEqual(version, Inventory.Version);
            Assert.AreEqual(0, Gm.Stats.ResourcesCollected); Assert.IsTrue(Gm.ToastVisible);
            StringAssert.Contains("인벤토리", Gm.ToastText); StringAssert.Contains("부족", Gm.ToastText);
            Assert.IsTrue(Wallet.TrySpendNormally(new ResourceCost(0, 7)));
            Assert.AreEqual(7, interactor.CollectNearby()); Assert.AreEqual(18, drop.Amount);
            Assert.IsFalse(drop.Collected); Assert.IsTrue(Debris.All.Contains(drop)); Assert.AreEqual(7, Gm.Stats.ResourcesCollected);
            Assert.AreEqual(ResourceCost.Zero, drop.CollectResources(Wallet)); Assert.AreEqual(18, drop.Amount);
            Assert.IsTrue(Wallet.TrySpendNormally(new ResourceCost(0, 18)));
            Assert.AreEqual(18, interactor.CollectNearby()); Assert.IsTrue(drop.Collected); Assert.IsFalse(Debris.All.Contains(drop));
            Assert.AreEqual(25, Gm.Stats.ResourcesCollected); Assert.AreEqual(new ResourceCost(18000, 500), Wallet.Balance);
            Assert.AreEqual(0, drop.Collect(Wallet)); Assert.AreEqual(ResourceCost.Zero, drop.CollectResources(Wallet));
            Assert.AreEqual(25, Gm.Stats.ResourcesCollected); AssertStrict();
        }

        [Test]
        public void PartialDeliveryConservesBothComponents_AndDropsOnlyTheRejectedRemainder()
        {
            Create(); FillStrict(new ResourceCost(18495, 0));
            ResourceCost request = new ResourceCost(7, 11);
            DeliveryResult result = Gm.GiveOrDrop(request, world.Planet, Gm.Player.transform.position);
            Assert.AreEqual(new ResourceCost(5, 0), result.Accepted); Assert.AreEqual(new ResourceCost(2, 11), result.Dropped);
            Assert.AreEqual(request, result.Accepted + result.Dropped);
            Assert.AreEqual(new ResourceCost(18500, 0), Wallet.Balance);
            Assert.AreEqual(result.Dropped, Drops(world.Planet, ResourceDropSource.Refund));
            Assert.AreEqual(0, Gm.Stats.ResourcesCollected); AssertStrict();
        }

        [Test]
        public void FullBagDemolitionAndWireRefundStayOnTheirOriginalAsteroid_AndRecollectionIsNotNewLootIncome()
        {
            Create(asteroids: true);
            // Keep the exact 31/60 overflow and 91-unit recollection oracle on an explicit historical basis.
            Gm.Config.build.turretCost = 80; Gm.Config.build.turretWood = 20; FillStrict(new ResourceCost(18000, 500));
            Asteroid asteroid = Gm.Asteroids[0];
            Assert.AreNotSame(asteroid, Gm.Player.CurrentBody);
            Building building = world.SpawnBuilding(asteroid, BuildingKind.Turret, Vector3.up);
            Vector3 otherUp = Quaternion.AngleAxis(30 / asteroid.Radius * Mathf.Rad2Deg, Vector3.right) * Vector3.up;
            Building pole = world.SpawnBuilding(asteroid, BuildingKind.WirePoleMk1, otherUp);
            Assert.IsTrue(Gm.Power.Connect(building, pole, 11));
            Vector3 point = building.transform.position;
            Vector3 local = asteroid.transform.InverseTransformPoint(point).normalized;
            ResourceCost before = Wallet.Balance;
            Assert.IsTrue(Gm.Buildings.TryDemolish(building, out string message));
            Assert.AreEqual(before, Wallet.Balance); Assert.AreEqual(new ResourceCost(31, 60), Drops(asteroid, ResourceDropSource.Refund));
            Assert.AreEqual(ResourceCost.Zero, Drops(world.Planet, ResourceDropSource.Refund));
            Assert.AreEqual(0, Gm.Power.Links.Count); Assert.AreEqual(1, Gm.Stats.BuildingsDemolished); Assert.AreEqual(0, Gm.Stats.BuildingsDestroyed);
            StringAssert.Contains("나무 20", message); StringAssert.Contains("광석 60", message); StringAssert.Contains("전선 +나무 11", message);
            foreach (Debris drop in Debris.All)
            {
                if (drop.Source != ResourceDropSource.Refund) continue;
                Assert.AreSame(asteroid, drop.Body); Assert.Less(Vector3.Distance(point, drop.transform.position), 2);
                Assert.IsTrue(drop.Landed);
            }
            Assert.IsTrue(Wallet.TrySpendNormally(new ResourceCost(31, 60)));
            Gm.Player.EnterBody(asteroid, local, 0, asteroid.transform.TransformDirection(Vector3.forward));
            Assert.AreEqual(91, Gm.Player.GetComponent<PlayerInteractor>().CollectNearby());
            Assert.AreEqual(before, Wallet.Balance); Assert.AreEqual(ResourceCost.Zero, Drops(asteroid, ResourceDropSource.Refund));
            Assert.AreEqual(0, Gm.Stats.ResourcesCollected, "moving an already earned refund through the floor cannot create loot income");
            AssertStrict();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DeathFloorsTheAggregateAcrossMultipleStacks_AndPreservesBothToolsEvenWhenPaymentsAreFree(bool free)
        {
            Create(headquarters: true, lockDev: false);
            Assert.IsTrue(Wallet.TrySpendNormally(Wallet.Balance));
            Assert.IsTrue(Wallet.TryAdd(new ResourceCost(499, 0)));
            Assert.IsTrue(Inventory.TryMoveOrMergeOrSwap(S(0), H(8)));
            Assert.IsTrue(Wallet.TryAdd(new ResourceCost(1, 499)));
            Assert.IsTrue(Inventory.TryMoveOrMergeOrSwap(S(1), H(7)));
            Assert.IsTrue(Wallet.TryAdd(new ResourceCost(0, 1)));
            Assert.AreEqual(new ItemStack(ItemId.Wood, 499), Inventory.GetSlot(H(8)));
            Assert.AreEqual(new ItemStack(ItemId.Ore, 499), Inventory.GetSlot(H(7)));
            Assert.AreEqual(new ResourceCost(500, 500), Wallet.Balance);
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(free));
            int changes = 0; Wallet.Changed += _ => changes++;
            Gm.PlayerHealth.TakeHit(Gm.PlayerHealth.MaxHitPoints);
            Assert.IsTrue(Gm.PlayerHealth.IsDead); Assert.AreEqual(1, Gm.Stats.PlayerDeaths);
            Assert.AreEqual(new ResourceCost(400, 400), Wallet.Balance, "slot-wise floor would incorrectly leave401/401");
            Assert.AreEqual(1, changes); Assert.AreEqual(0, Inventory.SelectedIndex);
            Assert.AreEqual(new ItemStack(ItemId.Pistol, 1), Inventory.GetSlot(H(0)));
            Assert.AreEqual(new ItemStack(ItemId.GatherTool, 1), Inventory.GetSlot(H(1)));
            Assert.AreEqual(free, Gm.Dev.InfiniteResourcesEnabled); AssertStrict();
        }

        [Test]
        public void OversizedUserStartingFundsRemainStrictAndDropTheExactExcess_WithoutCountingItsPickupAsHarvest()
        {
            world = TestWorld.Create(c => { c.economy.startingResources = 20000; c.economy.startingWood = 20000; }, withPlayer: true);
            GameInput.Source = new FakeInput(); Gm.Dev.LockForAutomation();
            AssertStrict(); Assert.AreEqual(new ResourceCost(18500, 0), Wallet.Balance);
            Assert.AreEqual(new ResourceCost(1500, 0), Drops(world.Planet, ResourceDropSource.Starting));
            Assert.AreEqual(ResourceCost.Zero, Drops(world.Planet, ResourceDropSource.Loot));
            Assert.AreEqual(0, Gm.Stats.ResourcesCollected);
            Assert.IsTrue(Wallet.TrySpendNormally(new ResourceCost(1000, 0)));
            Assert.AreEqual(1000, Gm.Player.GetComponent<PlayerInteractor>().CollectNearby());
            Assert.AreEqual(new ResourceCost(18500, 0), Wallet.Balance);
            Assert.AreEqual(new ResourceCost(500, 0), Drops(world.Planet, ResourceDropSource.Starting));
            Assert.AreEqual(0, Gm.Stats.ResourcesCollected); AssertStrict();
        }

        [Test]
        public void LegacyFixtureFundingExplicitlyExpandsStorage_WhilePreservingNormalStackLimitsAndExactPayments()
        {
            Create(); ResourceCost initial = Wallet.Balance;
            // Deliberately a legacy-preparation test, separate from every strict-capacity case above.
            world.Fund(50000, 50000);
            ResourceCost expected = initial + new ResourceCost(50000, 50000);
            Assert.AreEqual(expected, Wallet.Balance); Assert.Greater(Inventory.StorageCount, 30);
            Assert.AreEqual(9, Inventory.HotbarCount); Assert.AreEqual(1, Inventory.Count(ItemId.Pistol)); Assert.AreEqual(1, Inventory.Count(ItemId.GatherTool));
            foreach (ItemStack item in Snapshot())
                if (!item.IsEmpty) Assert.LessOrEqual(item.Count, Inventory.GetDefinition(item.Id).maxStack);
            int changes = 0; Wallet.Changed += _ => changes++;
            Assert.IsTrue(Wallet.TrySpendNormally(expected)); Assert.AreEqual(ResourceCost.Zero, Wallet.Balance); Assert.AreEqual(1, changes);
            Assert.AreEqual(1, Inventory.Count(ItemId.Pistol)); Assert.AreEqual(1, Inventory.Count(ItemId.GatherTool));
        }
    }
}
