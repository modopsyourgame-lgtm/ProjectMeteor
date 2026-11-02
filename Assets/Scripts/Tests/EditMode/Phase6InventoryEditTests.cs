using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public sealed class Phase6InventoryEditTests
    {
        static readonly SlotRef S0 = new SlotRef(InventoryArea.Storage, 0);
        static readonly SlotRef S1 = new SlotRef(InventoryArea.Storage, 1);
        static readonly SlotRef H0 = new SlotRef(InventoryArea.Hotbar, 0);
        static readonly SlotRef H1 = new SlotRef(InventoryArea.Hotbar, 1);
        static readonly SlotRef H2 = new SlotRef(InventoryArea.Hotbar, 2);

        static InventoryConfig Small(int storage = 2, int hotbar = 3)
            => new InventoryConfig { storageSlots = storage, hotbarSlots = hotbar };
        static ItemDefinition Definition(InventoryConfig config, ItemId id)
        {
            foreach (ItemDefinition item in config.items) if (item != null && item.id == id) return item;
            throw new InvalidOperationException("missing test definition");
        }
        static void AssertSlots(InventoryState state)
        {
            int wood = 0, ore = 0;
            for (int area = 0; area < 2; area++)
            for (int i = 0; i < (area == 0 ? state.StorageCount : state.HotbarCount); i++)
            {
                ItemStack stack = state.GetSlot(new SlotRef((InventoryArea)area, i));
                if (stack.IsEmpty) { Assert.AreEqual(ItemId.Empty, stack.Id); Assert.AreEqual(0, stack.Count); continue; }
                Assert.Greater(stack.Count, 0); Assert.LessOrEqual(stack.Count, state.GetDefinition(stack.Id).maxStack);
                if (stack.Id == ItemId.Wood) wood += stack.Count;
                if (stack.Id == ItemId.Ore) ore += stack.Count;
            }
            Assert.AreEqual(new ResourceCost(wood, ore), state.Balance, "derive totals independently from every actual slot");
        }

        [Test]
        public void DefaultStateHasThirtyStorageNineHotbarAndTwoRealTools()
        {
            var state = new InventoryState(new InventoryConfig());
            Assert.AreEqual(30, state.StorageCount); Assert.AreEqual(9, state.HotbarCount);
            Assert.AreEqual(new ItemStack(ItemId.Pistol, 1), state.GetSlot(H0));
            Assert.AreEqual(new ItemStack(ItemId.GatherTool, 1), state.GetSlot(H1));
            Assert.AreEqual(0, state.SelectedIndex); Assert.AreEqual(ItemUseKind.Pistol, state.SelectedUse);
            Assert.AreEqual(ResourceCost.Zero, state.Balance);
            Assert.AreEqual(500, state.GetDefinition(ItemId.Wood).maxStack);
            Assert.AreEqual(500, state.GetDefinition(ItemId.Ore).maxStack);
            Assert.AreEqual(1, state.GetDefinition(ItemId.Pistol).maxStack);
            Assert.IsNull(state.GetDefinition(ItemId.Empty)); AssertSlots(state);
        }

        [TestCase(499, 1, 499, 0)]
        [TestCase(500, 1, 500, 0)]
        [TestCase(501, 2, 500, 1)]
        public void WoodStacksHaveAnExactFiveHundredLimit(int amount, int used, int first, int second)
        {
            var state = new InventoryState(new InventoryConfig());
            Assert.IsTrue(state.TryAdd(ItemId.Wood, amount));
            Assert.AreEqual(new ItemStack(ItemId.Wood, first), state.GetSlot(S0));
            Assert.AreEqual(second == 0 ? default : new ItemStack(ItemId.Wood, second), state.GetSlot(S1));
            int count = 0;
            for (int i = 0; i < state.StorageCount; i++) if (!state.GetSlot(new SlotRef(InventoryArea.Storage, i)).IsEmpty) count++;
            Assert.AreEqual(used, count); Assert.AreEqual(amount, state.Count(ItemId.Wood)); AssertSlots(state);
        }

        [Test]
        public void TheLastEmptySlotCannotBeReservedForBothResourceKinds()
        {
            var state = new InventoryState(Small(1, 2));
            int changes = 0; state.Changed += () => changes++;
            int version = state.Version;
            Assert.IsFalse(state.CanAdd(new ResourceCost(1, 1)));
            Assert.IsFalse(state.TryAdd(new ResourceCost(1, 1)));
            Assert.AreEqual(version, state.Version); Assert.AreEqual(0, changes);
            Assert.AreEqual(ResourceCost.Zero, state.Balance);
            Assert.IsTrue(state.TryAdd(new ResourceCost(500, 0)));
            Assert.IsFalse(state.TryAdd(new ResourceCost(0, 1)));
            Assert.AreEqual(new ResourceCost(500, 0), state.Balance);
            Assert.AreEqual(1, changes); AssertSlots(state);
        }

        [Test]
        public void DefinitionArrayOrderDoesNotChangeStableIdsOrCustomStackRules()
        {
            var config = new InventoryConfig();
            Definition(config, ItemId.Wood).maxStack = 7;
            Array.Reverse(config.items);
            var state = new InventoryState(config);
            Assert.AreEqual(new ItemStack(ItemId.Pistol, 1), state.GetSlot(H0));
            Assert.AreEqual(new ItemStack(ItemId.GatherTool, 1), state.GetSlot(H1));
            Assert.IsTrue(state.TryAdd(new ResourceCost(8, 0)));
            Assert.AreEqual(new ItemStack(ItemId.Wood, 7), state.GetSlot(S0));
            Assert.AreEqual(new ItemStack(ItemId.Wood, 1), state.GetSlot(S1)); AssertSlots(state);
        }

        [Test]
        public void PartialDeliveryReturnsOnlyWhatFitsWithoutLosingTheRemainder()
        {
            var state = new InventoryState(Small(1, 2));
            Assert.IsTrue(state.TryAdd(new ResourceCost(499, 0)));
            int changes = 0; state.Changed += () => changes++;
            ResourceCost requested = new ResourceCost(8, 9);
            ResourceCost accepted = state.AddPartial(requested);
            Assert.AreEqual(new ResourceCost(1, 0), accepted);
            Assert.AreEqual(new ResourceCost(7, 9), requested - accepted);
            Assert.AreEqual(new ResourceCost(500, 0), state.Balance);
            Assert.AreEqual(1, changes); AssertSlots(state);
        }

        [TestCase(3, 4, 4, 2)]
        [TestCase(3, 4, 2, 5)]
        public void AShortComponentDoesNotMutateAnySlotOrNotify(int wood, int ore, int neededWood, int neededOre)
        {
            var state = new InventoryState(Small()); var wallet = new Wallet(state);
            Assert.IsTrue(state.TryAdd(new ResourceCost(wood, ore)));
            ItemStack a = state.GetSlot(S0), b = state.GetSlot(S1);
            int changes = 0; wallet.Changed += _ => changes++; int version = state.Version;
            Assert.IsFalse(wallet.TrySpend(new ResourceCost(neededWood, neededOre), out ResourceCost paid));
            Assert.AreEqual(ResourceCost.Zero, paid); Assert.AreEqual(new ResourceCost(wood, ore), wallet.Balance);
            Assert.AreEqual(a, state.GetSlot(S0)); Assert.AreEqual(b, state.GetSlot(S1));
            Assert.AreEqual(version, state.Version); Assert.AreEqual(0, changes); AssertSlots(state);
        }

        [Test]
        public void SmallCustomStacksAreAuthoritativeAndAnExactPaymentNotifiesOnceAtTheFinalPair()
        {
            InventoryConfig config = Small();
            Definition(config, ItemId.Wood).maxStack = 2; Definition(config, ItemId.Ore).maxStack = 2;
            var state = new InventoryState(config); var wallet = new Wallet(state);
            Assert.IsTrue(state.TryAdd(new ResourceCost(3, 2)));
            Assert.AreEqual(new ItemStack(ItemId.Wood, 2), state.GetSlot(S0));
            Assert.AreEqual(new ItemStack(ItemId.Wood, 1), state.GetSlot(S1));
            Assert.AreEqual(new ItemStack(ItemId.Ore, 2), state.GetSlot(H2));
            int changes = 0;
            wallet.Changed += balance => { changes++; Assert.AreEqual(new ResourceCost(1, 0), balance); Assert.AreEqual(balance, state.Balance); };
            Assert.IsTrue(wallet.TrySpend(new ResourceCost(2, 2)));
            Assert.AreEqual(1, changes); Assert.AreEqual(new ResourceCost(1, 0), wallet.Balance); AssertSlots(state);
        }

        [Test]
        public void MoveMergeSwapAndHotbarSpendingConserveTheRealSlots()
        {
            var state = new InventoryState(Small()); var wallet = new Wallet(state);
            Assert.IsTrue(wallet.TryAdd(new ResourceCost(499, 0)));
            Assert.IsTrue(state.TryMoveOrMergeOrSwap(S0, H2));
            Assert.IsTrue(wallet.TryAdd(new ResourceCost(5, 0)));
            int events = 0; wallet.Changed += _ => events++;
            Assert.IsTrue(state.TryMoveOrMergeOrSwap(S0, H2));
            Assert.AreEqual(new ItemStack(ItemId.Wood, 500), state.GetSlot(H2));
            Assert.AreEqual(new ItemStack(ItemId.Wood, 4), state.GetSlot(S0));
            Assert.AreEqual(0, events, "same totals must not appear as new income or spending");
            Assert.IsTrue(state.TryAdd(new ResourceCost(0, 9))); events = 0;
            Assert.IsTrue(state.TryMoveOrMergeOrSwap(S0, S1));
            Assert.AreEqual(new ItemStack(ItemId.Ore, 9), state.GetSlot(S0));
            Assert.AreEqual(new ItemStack(ItemId.Wood, 4), state.GetSlot(S1));
            Assert.AreEqual(0, events);
            Assert.IsTrue(state.SelectHotbar(2)); Assert.AreEqual(ItemUseKind.None, state.SelectedUse);
            Assert.IsTrue(wallet.TrySpend(new ResourceCost(504, 9)));
            Assert.IsTrue(state.GetSlot(H2).IsEmpty); Assert.AreEqual(ResourceCost.Zero, state.Balance);
            Assert.AreEqual(1, events); AssertSlots(state);
        }

        [Test]
        public void QuickMoveNeedsTheWholeStackToFitInTheOppositeArea()
        {
            var state = new InventoryState(Small(1, 3));
            Assert.IsTrue(state.TryAdd(new ResourceCost(499, 0)));
            Assert.IsTrue(state.TryQuickMove(S0));
            Assert.AreEqual(new ItemStack(ItemId.Wood, 499), state.GetSlot(H2));
            Assert.IsTrue(state.TryAdd(new ResourceCost(0, 1)));
            int version = state.Version;
            Assert.IsFalse(state.TryQuickMove(H2)); Assert.AreEqual(version, state.Version);
            Assert.AreEqual(new ItemStack(ItemId.Ore, 1), state.GetSlot(S0));
            Assert.IsTrue(state.TryTake(new ResourceCost(0, 1)));
            Assert.IsTrue(state.TryQuickMove(H2));
            Assert.IsTrue(state.GetSlot(H2).IsEmpty); Assert.AreEqual(new ItemStack(ItemId.Wood, 499), state.GetSlot(S0));
            AssertSlots(state);
        }

        [Test]
        public void SelectionTracksTheActualItemAndWrapsWithoutCreatingATool()
        {
            var state = new InventoryState(new InventoryConfig());
            state.CycleHotbar(1); Assert.AreEqual(1, state.SelectedIndex); Assert.AreEqual(ItemUseKind.Gather, state.SelectedUse);
            Assert.IsTrue(state.TryMoveOrMergeOrSwap(H1, S0));
            Assert.AreEqual(ItemUseKind.None, state.SelectedUse);
            Assert.AreEqual(new ItemStack(ItemId.GatherTool, 1), state.GetSlot(S0));
            Assert.IsTrue(state.SelectHotbar(0)); state.CycleHotbar(-1); Assert.AreEqual(8, state.SelectedIndex);
            Assert.IsFalse(state.SelectHotbar(9)); Assert.IsFalse(state.SelectHotbar(-1));
            Assert.AreEqual(8, state.SelectedIndex); AssertSlots(state);
        }

        [TestCase(-1, 0)]
        [TestCase(0, -1)]
        public void InvalidResourcePairsNeverPartiallyChangeInventory(int wood, int ore)
        {
            var state = new InventoryState(new InventoryConfig());
            var negative = new ResourceCost(wood, ore); int version = state.Version;
            Assert.IsFalse(state.CanAdd(negative)); Assert.IsFalse(state.TryAdd(negative));
            Assert.IsFalse(state.CanTake(negative)); Assert.IsFalse(state.TryTake(negative));
            Assert.Throws<ArgumentOutOfRangeException>(() => state.AddPartial(negative));
            Assert.AreEqual(version, state.Version); Assert.AreEqual(ResourceCost.Zero, state.Balance); AssertSlots(state);
        }

        [Test]
        public void InvalidDefinitionsAreRejectedBeforeAStateCanSilentlyLoseItems()
        {
            var duplicate = new InventoryConfig(); duplicate.items[3].id = ItemId.Wood;
            Assert.Catch<ArgumentException>(() => new InventoryState(duplicate));
            var missing = new InventoryConfig(); missing.items = new[] { missing.items[0], missing.items[1], missing.items[2] };
            Assert.Catch<ArgumentException>(() => new InventoryState(missing));
            var zero = new InventoryConfig(); zero.items[2].maxStack = 0;
            Assert.Catch<ArgumentException>(() => new InventoryState(zero));
            var small = new InventoryConfig { hotbarSlots = 1 };
            Assert.Catch<ArgumentException>(() => new InventoryState(small));
        }

        [Test]
        public void StandaloneWalletCompatibilityStillStoresLargeInitialFundsInNormalActualStacks()
        {
            var wallet = new Wallet(new ResourceCost(20000, 1000));
            Assert.AreEqual(new ResourceCost(20000, 1000), wallet.Inventory.Balance);
            AssertSlots(wallet.Inventory);
            var realDefault = new InventoryState(new InventoryConfig());
            Assert.IsFalse(realDefault.TryAdd(new ResourceCost(20000, 1000)));
            Assert.AreEqual(30, realDefault.StorageCount); Assert.AreEqual(9, realDefault.HotbarCount);
        }

        [Test]
        public void Migration32PreservesCustomDefinitionsAndZeroValues_AndOnlyFillsAMissingGroup()
        {
            GameConfig config = GameConfig.CreateDefault();
            try
            {
                Assert.AreEqual(32, GameConfigMigrations.Steps[31].Version);
                config.inventory.storageSlots = 47; config.inventory.hotbarSlots = 12;
                Definition(config.inventory, ItemId.Wood).maxStack = 777;
                Definition(config.inventory, ItemId.Ore).name = "custom ore";
                config.planetSurface.gridEmissionMultiplier = 0;
                string before = JsonUtility.ToJson(config);
                GameConfigMigrations.Steps[31].Apply(config);
                Assert.AreEqual(before, JsonUtility.ToJson(config));
                config.inventory = null; GameConfigMigrations.Steps[31].Apply(config);
                Assert.AreEqual(JsonUtility.ToJson(new InventoryConfig()), JsonUtility.ToJson(config.inventory));
                config.schemaVersion = 31;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 31, GameConfigMigrations.Apply(config));
                string once = JsonUtility.ToJson(config); Assert.AreEqual(0, GameConfigMigrations.Apply(config));
                Assert.AreEqual(once, JsonUtility.ToJson(config)); Assert.AreEqual(0, config.planetSurface.gridEmissionMultiplier);
            }
            finally { Object.DestroyImmediate(config); }
        }

        [TestCase(31, false)]
        [TestCase(31, true)]
        [TestCase(32, false)]
        [TestCase(32, true)]
        public void Inventory32AndMap33MigrationsPreserveBothCustomGroupsAndExplicitZeros(int fromVersion, bool zeros)
        {
            GameConfig config = GameConfig.CreateDefault();
            try
            {
                Assert.AreEqual(32, GameConfigMigrations.Steps[31].Version);
                Assert.AreEqual(33, GameConfigMigrations.Steps[32].Version);
                InventoryConfig inventory = config.inventory;
                MapConfig map = config.map;
                inventory.storageSlots = zeros ? 0 : 47; inventory.hotbarSlots = zeros ? 0 : 12;
                Definition(inventory, ItemId.Wood).maxStack = zeros ? 0 : 777;
                Definition(inventory, ItemId.Ore).name = zeros ? "" : "user ore";
                Definition(inventory, ItemId.GatherTool).useKind = ItemUseKind.None;
                map.panelWidth = zeros ? 0 : 977; map.renderTextureSize = zeros ? 0 : 512;
                map.initialZoom = zeros ? 0 : 2.25f; map.compassHeight = zeros ? 0 : 83;
                map.compassDistanceRowHeight = zeros ? 0 : 27; map.compassRowGap = zeros ? 0 : 7;
                config.planetSurface.gridEmissionMultiplier = 0;
                string inventoryBefore = JsonUtility.ToJson(inventory), mapBefore = JsonUtility.ToJson(map);
                config.schemaVersion = fromVersion;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - fromVersion, GameConfigMigrations.Apply(config));
                Assert.AreEqual(GameConfigMigrations.LatestVersion, config.schemaVersion);
                Assert.AreSame(inventory, config.inventory); Assert.AreSame(map, config.map);
                Assert.AreEqual(inventoryBefore, JsonUtility.ToJson(config.inventory));
                Assert.AreEqual(mapBefore, JsonUtility.ToJson(config.map));
                Assert.AreEqual(0, config.planetSurface.gridEmissionMultiplier);
                string once = JsonUtility.ToJson(config);
                Assert.AreEqual(0, GameConfigMigrations.Apply(config));
                Assert.AreEqual(once, JsonUtility.ToJson(config), "reapplying must not normalize or replace either user group");
            }
            finally { Object.DestroyImmediate(config); }
        }

        [Test]
        public void MigratingFrom31FillsBothMissingGroups_WithoutChangingTheirOtherExistingSettings()
        {
            GameConfig config = GameConfig.CreateDefault();
            try
            {
                config.inventory = null; config.map = null; config.schemaVersion = 31;
                config.planetSurface.gridEmissionMultiplier = 0;
                config.economy.startingResources = 501; config.economy.startingWood = 0;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 31, GameConfigMigrations.Apply(config));
                Assert.AreEqual(GameConfigMigrations.LatestVersion, config.schemaVersion);
                Assert.AreEqual(JsonUtility.ToJson(new InventoryConfig()), JsonUtility.ToJson(config.inventory));
                Assert.AreEqual(JsonUtility.ToJson(new MapConfig()), JsonUtility.ToJson(config.map));
                Assert.AreEqual(0, config.planetSurface.gridEmissionMultiplier);
                Assert.AreEqual(501, config.economy.startingResources); Assert.AreEqual(0, config.economy.startingWood);
                string once = JsonUtility.ToJson(config); Assert.AreEqual(0, GameConfigMigrations.Apply(config));
                Assert.AreEqual(once, JsonUtility.ToJson(config));
            }
            finally { Object.DestroyImmediate(config); }
        }

        [Test]
        public void SavedDefaultDefinitionsUsePersistentDistinctIcons_AndConfigClonesDoNotMutateTheAsset()
        {
            GameConfig asset = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/Settings/GameConfig.asset");
            Assert.IsNotNull(asset); Assert.AreEqual(30, asset.inventory.storageSlots); Assert.AreEqual(9, asset.inventory.hotbarSlots);
            var hashes = new HashSet<string>();
            foreach (ItemDefinition item in asset.inventory.items)
            {
                Assert.IsNotNull(item.icon); Assert.IsTrue(AssetDatabase.Contains(item.icon));
                string path = AssetDatabase.GetAssetPath(item.icon);
                Assert.IsTrue(File.Exists(path));
                using (SHA256 sha = SHA256.Create()) hashes.Add(BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))));
            }
            Assert.AreEqual(4, hashes.Count, "temporary letter icons must actually differ");
            GameConfig clone = Object.Instantiate(asset);
            try
            {
                Assert.AreNotSame(asset.inventory, clone.inventory); Assert.AreNotSame(asset.inventory.items, clone.inventory.items);
                ItemDefinition original = Definition(asset.inventory, ItemId.Wood), copied = Definition(clone.inventory, ItemId.Wood);
                Assert.AreNotSame(original, copied); Assert.AreSame(original.icon, copied.icon);
                copied.maxStack = 777; copied.name = "clone only";
                Assert.AreEqual(500, original.maxStack); Assert.AreEqual("나무", original.name);
            }
            finally { Object.DestroyImmediate(clone); }
        }
    }
}
