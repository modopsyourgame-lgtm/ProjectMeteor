using System;
namespace ProjectMeteor
{
    public sealed class Wallet
    {
        public int Wood { get; private set; }
        public int Ore { get; private set; }
        public int Amount => Wood + Ore;
        public ResourceCost Balance => new ResourceCost(Wood, Ore);
        public event Action<ResourceCost> Changed;
        public Wallet(ResourceCost initial)
        {
            if (!initial.IsValid) throw new ArgumentOutOfRangeException(nameof(initial));
            Wood = initial.Wood; Ore = initial.Ore;
        }
        public bool CanAfford(ResourceCost cost) => cost.IsValid && Wood >= cost.Wood && Ore >= cost.Ore;
        public void Add(ResourceCost amount)
        {
            if (!amount.IsValid) throw new ArgumentOutOfRangeException(nameof(amount));
            if (amount.IsZero) return;
            Wood += amount.Wood; Ore += amount.Ore; Changed?.Invoke(Balance);
        }
        public bool TrySpend(ResourceCost cost)
        {
            if (!CanAfford(cost)) return false;
            Wood -= cost.Wood; Ore -= cost.Ore; Changed?.Invoke(Balance);
            return true;
        }
    }
}
