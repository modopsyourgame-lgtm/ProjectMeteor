using System;

namespace ProjectMeteor
{
    // Serialized IDs are stable. Future craftable items append IDs instead of renumbering these.
    public enum ItemId { Empty = 0, Pistol = 1, GatherTool = 2, Wood = 3, Ore = 4 }
    public enum ItemUseKind { None = 0, Pistol = 1, Gather = 2 }
    public enum InventoryArea { Storage = 0, Hotbar = 1 }
    public enum ResourceDropSource { Loot = 0, Refund = 1, Starting = 2 }
    public enum GatherFailure { None = 0, Unavailable = 1, InventoryFull = 2 }

    public readonly struct ItemStack : IEquatable<ItemStack>
    {
        public ItemId Id { get; }
        public int Count { get; }
        public bool IsEmpty => Id == ItemId.Empty || Count <= 0;
        public ItemStack(ItemId id, int count) { Id = id; Count = count; }
        public bool Equals(ItemStack other) => Id == other.Id && Count == other.Count;
        public override bool Equals(object obj) => obj is ItemStack other && Equals(other);
        public override int GetHashCode() => ((int)Id * 397) ^ Count;
        public static bool operator ==(ItemStack a, ItemStack b) => a.Equals(b);
        public static bool operator !=(ItemStack a, ItemStack b) => !a.Equals(b);
    }

    public readonly struct SlotRef : IEquatable<SlotRef>
    {
        public InventoryArea Area { get; }
        public int Index { get; }
        public SlotRef(InventoryArea area, int index) { Area = area; Index = index; }
        public bool Equals(SlotRef other) => Area == other.Area && Index == other.Index;
        public override bool Equals(object obj) => obj is SlotRef other && Equals(other);
        public override int GetHashCode() => ((int)Area * 397) ^ Index;
        public static bool operator ==(SlotRef a, SlotRef b) => a.Equals(b);
        public static bool operator !=(SlotRef a, SlotRef b) => !a.Equals(b);
    }
}
