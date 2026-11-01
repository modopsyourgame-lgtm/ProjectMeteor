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
        readonly Func<bool> bypass;
        public Wallet(ResourceCost initial, Func<bool> spendBypass = null)
        {
            if (!initial.IsValid) throw new ArgumentOutOfRangeException(nameof(initial));
            bypass = spendBypass;
            Wood = initial.Wood; Ore = initial.Ore;
        }
        public bool CanAfford(ResourceCost cost) => cost.IsValid && ((bypass != null && bypass()) || (Wood >= cost.Wood && Ore >= cost.Ore));
        public void Add(ResourceCost amount)
        {
            if (!amount.IsValid) throw new ArgumentOutOfRangeException(nameof(amount));
            if (amount.IsZero) return;
            Wood += amount.Wood; Ore += amount.Ore; Changed?.Invoke(Balance);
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
            if (!cost.IsValid || Wood < cost.Wood || Ore < cost.Ore) return false;
            Wood -= cost.Wood; Ore -= cost.Ore; Changed?.Invoke(Balance);
            return true;
        }
    }
}
