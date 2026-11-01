using System;
namespace ProjectMeteor
{
    public sealed class Wallet
    {
        public InventoryState Inventory { get; }
        public int Wood => Inventory.Count(ItemId.Wood);
        public int Ore => Inventory.Count(ItemId.Ore);
        public int Amount => Wood + Ore;
        public ResourceCost Balance => Inventory.Balance;
        public event Action<ResourceCost> Changed;
        readonly Func<bool> bypass;
        ResourceCost lastNotified;
        public Wallet(ResourceCost initial, Func<bool> spendBypass = null) : this(Standalone(initial), spendBypass) { }
        public Wallet(InventoryState inventory, Func<bool> spendBypass = null)
        {
            Inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            bypass = spendBypass; lastNotified = Balance;
            Inventory.Changed += OnInventoryChanged;
        }
        static InventoryState Standalone(ResourceCost initial)
        {
            if (!initial.IsValid) throw new ArgumentOutOfRangeException(nameof(initial));
            var config = new InventoryConfig();
            int woodStack = 0, oreStack = 0;
            foreach (ItemDefinition definition in config.items)
            {
                if (definition.id == ItemId.Wood) woodStack = definition.maxStack;
                if (definition.id == ItemId.Ore) oreStack = definition.maxStack;
            }
            long required = ((long)initial.Wood + woodStack - 1) / woodStack + ((long)initial.Ore + oreStack - 1) / oreStack;
            config.storageSlots = Math.Max(config.storageSlots, checked((int)Math.Max(1L, required - config.hotbarSlots)));
            var inventory = new InventoryState(config, false);
            if (!inventory.TryAdd(initial)) throw new InvalidOperationException("초기 지갑 수량을 보관하지 못했습니다");
            return inventory;
        }
        void OnInventoryChanged()
        {
            ResourceCost balance = Balance;
            if (balance == lastNotified) return;
            lastNotified = balance; Changed?.Invoke(balance);
        }
        public bool CanAfford(ResourceCost cost) => cost.IsValid && ((bypass != null && bypass()) || Inventory.CanTake(cost));
        public bool CanAdd(ResourceCost amount) => Inventory.CanAdd(amount);
        public bool TryAdd(ResourceCost amount) => Inventory.TryAdd(amount);
        public ResourceCost AddPartial(ResourceCost amount) => Inventory.AddPartial(amount);
        public void Add(ResourceCost amount)
        {
            if (!amount.IsValid) throw new ArgumentOutOfRangeException(nameof(amount));
            if (!TryAdd(amount)) throw new InvalidOperationException("인벤토리에 자원 전량을 보관할 공간이 없습니다");
        }
        public bool TrySpend(ResourceCost cost)
        {
            return TrySpend(cost, out _);
        }
        public bool TrySpend(ResourceCost cost, out ResourceCost paid)
        {
            paid = default;
            if (!cost.IsValid) return false;
            if (bypass != null && bypass()) return true;
            if (!TrySpendNormally(cost)) return false;
            paid = cost;
            return true;
        }
        public bool TrySpendNormally(ResourceCost cost)
        {
            return Inventory.TryTake(cost);
        }
    }
}
