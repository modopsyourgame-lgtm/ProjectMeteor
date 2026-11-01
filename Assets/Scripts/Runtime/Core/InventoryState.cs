using System;
using System.Collections.Generic;

namespace ProjectMeteor
{
    /// <summary>가방과 핫바의 실제 슬롯만 보관한다. 검사와 commit을 나눠 pair 연산을 원자적으로 적용한다.</summary>
    public sealed class InventoryState
    {
        readonly Dictionary<ItemId, ItemDefinition> definitions = new Dictionary<ItemId, ItemDefinition>();
        ItemStack[] slots, work;
        public int StorageCount { get; private set; }
        public int HotbarCount { get; }
        public int Version { get; private set; }
        public event Action Changed;
        public int SelectedIndex { get; private set; }
        public ItemUseKind SelectedUse
        {
            get
            {
                ItemStack item = slots[StorageCount + SelectedIndex];
                ItemDefinition definition = GetDefinition(item.Id);
                return item.IsEmpty || definition == null ? ItemUseKind.None : definition.useKind;
            }
        }
        public ResourceCost Balance => new ResourceCost(Count(ItemId.Wood), Count(ItemId.Ore));

        public InventoryState(InventoryConfig config, bool initializeTools = true)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (config.storageSlots < 1 || config.hotbarSlots < 2) throw new ArgumentOutOfRangeException(nameof(config), "가방은 1칸 이상, 핫바는 2칸 이상이어야 합니다");
            if (config.items == null) throw new ArgumentException("아이템 정의가 없습니다", nameof(config));
            foreach (ItemDefinition definition in config.items)
            {
                if (definition == null || definition.id == ItemId.Empty || definition.maxStack <= 0 || definitions.ContainsKey(definition.id))
                    throw new ArgumentException("아이템 정의의 id/최대 stack이 유효하지 않거나 중복입니다", nameof(config));
                definitions.Add(definition.id, definition);
            }
            if (!definitions.ContainsKey(ItemId.Pistol) || !definitions.ContainsKey(ItemId.GatherTool)
                || !definitions.ContainsKey(ItemId.Wood) || !definitions.ContainsKey(ItemId.Ore))
                throw new ArgumentException("필수 아이템 정의가 없습니다", nameof(config));
            StorageCount = config.storageSlots; HotbarCount = config.hotbarSlots;
            slots = new ItemStack[checked(StorageCount + HotbarCount)]; work = new ItemStack[slots.Length];
            if (initializeTools)
            {
                slots[StorageCount] = new ItemStack(ItemId.Pistol, 1);
                slots[StorageCount + 1] = new ItemStack(ItemId.GatherTool, 1);
            }
        }

        public ItemDefinition GetDefinition(ItemId id) => definitions.TryGetValue(id, out ItemDefinition definition) ? definition : null;
        int Address(SlotRef slot)
        {
            if (slot.Index < 0) return -1;
            if (slot.Area == InventoryArea.Storage) return slot.Index < StorageCount ? slot.Index : -1;
            if (slot.Area == InventoryArea.Hotbar) return slot.Index < HotbarCount ? StorageCount + slot.Index : -1;
            return -1;
        }
        public ItemStack GetSlot(SlotRef slot)
        {
            int address = Address(slot);
            if (address < 0) throw new ArgumentOutOfRangeException(nameof(slot));
            return slots[address];
        }
        public int Count(ItemId id)
        {
            if (id == ItemId.Empty) return 0;
            int count = 0;
            for (int i = 0; i < slots.Length; i++) if (slots[i].Id == id) count = checked(count + slots[i].Count);
            return count;
        }
        void Prepare() => Array.Copy(slots, work, slots.Length);
        void Commit()
        {
            Array.Copy(work, slots, slots.Length);
            unchecked { Version++; }
            Changed?.Invoke();
        }
        int PutInArea(ItemId id, int amount, int start, int length)
        {
            int maximum = GetDefinition(id)?.maxStack ?? 0;
            if (maximum <= 0) return amount;
            int end = start + length;
            for (int i = start; i < end && amount > 0; i++)
            {
                ItemStack item = work[i];
                if (item.Id != id || item.IsEmpty || item.Count >= maximum) continue;
                int added = Math.Min(amount, maximum - item.Count);
                work[i] = new ItemStack(id, item.Count + added); amount -= added;
            }
            for (int i = start; i < end && amount > 0; i++)
            {
                if (!work[i].IsEmpty) continue;
                int added = Math.Min(amount, maximum);
                work[i] = new ItemStack(id, added); amount -= added;
            }
            return amount;
        }
        int Put(ItemId id, int amount)
        {
            amount = PutInArea(id, amount, 0, StorageCount);
            return PutInArea(id, amount, StorageCount, HotbarCount);
        }
        bool RoomForTotal(ItemId id, int amount) => amount >= 0 && amount <= int.MaxValue - Count(id);
        public bool CanAdd(ResourceCost amount)
        {
            if (!amount.IsValid || !RoomForTotal(ItemId.Wood, amount.Wood) || !RoomForTotal(ItemId.Ore, amount.Ore)) return false;
            Prepare();
            return Put(ItemId.Wood, amount.Wood) == 0 && Put(ItemId.Ore, amount.Ore) == 0;
        }
        public bool TryAdd(ResourceCost amount)
        {
            if (!CanAdd(amount)) return false;
            if (!amount.IsZero) Commit();
            return true;
        }
        public bool TryAdd(ItemId id, int amount)
        {
            if (GetDefinition(id) == null || !RoomForTotal(id, amount)) return false;
            if (amount == 0) return true;
            Prepare(); if (Put(id, amount) != 0) return false;
            Commit(); return true;
        }
        public ResourceCost AddPartial(ResourceCost amount)
        {
            if (!amount.IsValid) throw new ArgumentOutOfRangeException(nameof(amount));
            if (amount.IsZero) return ResourceCost.Zero;
            Prepare();
            int wood = Math.Min(amount.Wood, int.MaxValue - Count(ItemId.Wood));
            int ore = Math.Min(amount.Ore, int.MaxValue - Count(ItemId.Ore));
            wood -= Put(ItemId.Wood, wood); ore -= Put(ItemId.Ore, ore);
            var accepted = new ResourceCost(wood, ore);
            if (!accepted.IsZero) Commit();
            return accepted;
        }
        public bool CanTake(ResourceCost amount) => amount.IsValid && Count(ItemId.Wood) >= amount.Wood && Count(ItemId.Ore) >= amount.Ore;
        void Take(ItemId id, int amount)
        {
            for (int i = 0; i < work.Length && amount > 0; i++)
            {
                ItemStack item = work[i]; if (item.Id != id) continue;
                int removed = Math.Min(item.Count, amount), remaining = item.Count - removed;
                work[i] = remaining > 0 ? new ItemStack(id, remaining) : default; amount -= removed;
            }
        }
        public bool TryTake(ResourceCost amount)
        {
            if (!CanTake(amount)) return false;
            if (amount.IsZero) return true;
            Prepare(); Take(ItemId.Wood, amount.Wood); Take(ItemId.Ore, amount.Ore); Commit(); return true;
        }
        public bool TryMoveOrMergeOrSwap(SlotRef from, SlotRef to)
        {
            int a = Address(from), b = Address(to);
            if (a < 0 || b < 0 || a == b || slots[a].IsEmpty) return false;
            Prepare(); ItemStack source = work[a], target = work[b];
            if (!target.IsEmpty && source.Id == target.Id)
            {
                int added = Math.Min(source.Count, Math.Max(0, GetDefinition(source.Id).maxStack - target.Count));
                if (added == 0) return false;
                work[b] = new ItemStack(target.Id, target.Count + added);
                work[a] = source.Count > added ? new ItemStack(source.Id, source.Count - added) : default;
            }
            else { work[a] = target.IsEmpty ? default : target; work[b] = source; }
            Commit(); return true;
        }
        public bool TryQuickMove(SlotRef from)
        {
            int address = Address(from); if (address < 0 || slots[address].IsEmpty) return false;
            Prepare(); ItemStack item = work[address]; work[address] = default;
            int remaining = from.Area == InventoryArea.Storage ? PutInArea(item.Id, item.Count, StorageCount, HotbarCount)
                : PutInArea(item.Id, item.Count, 0, StorageCount);
            if (remaining != 0) return false;
            Commit(); return true;
        }
        public bool SelectHotbar(int index)
        {
            if (index < 0 || index >= HotbarCount) return false;
            SelectedIndex = index; return true;
        }
        public void CycleHotbar(int direction)
        {
            if (direction > 0) SelectedIndex = (SelectedIndex + 1) % HotbarCount;
            else if (direction < 0) SelectedIndex = (SelectedIndex + HotbarCount - 1) % HotbarCount;
        }

#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
        /// <summary>큰 준비금을 정상 stack 여러 개에 넣는 fixture 전용 통로. 정상 게임은 호출하지 않는다.</summary>
        public void EnsureStorageCapacityForFixture(ResourceCost incoming)
        {
            if (!incoming.IsValid) throw new ArgumentOutOfRangeException(nameof(incoming));
            if (!RoomForTotal(ItemId.Wood, incoming.Wood) || !RoomForTotal(ItemId.Ore, incoming.Ore)) throw new OverflowException();
            Prepare(); int wood = Put(ItemId.Wood, incoming.Wood), ore = Put(ItemId.Ore, incoming.Ore);
            long extra = ((long)wood + GetDefinition(ItemId.Wood).maxStack - 1) / GetDefinition(ItemId.Wood).maxStack
                + ((long)ore + GetDefinition(ItemId.Ore).maxStack - 1) / GetDefinition(ItemId.Ore).maxStack;
            if (extra == 0) return;
            int newStorage = checked(StorageCount + (int)extra);
            var expanded = new ItemStack[checked(newStorage + HotbarCount)];
            Array.Copy(slots, 0, expanded, 0, StorageCount);
            Array.Copy(slots, StorageCount, expanded, newStorage, HotbarCount);
            StorageCount = newStorage; slots = expanded; work = new ItemStack[slots.Length];
            unchecked { Version++; } Changed?.Invoke();
        }
#endif
    }
}
