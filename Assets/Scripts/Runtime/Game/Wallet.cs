using System;

namespace ProjectMeteor
{
    /// <summary>플레이어가 가진 자원(파편). 건설/업그레이드 비용을 여기서 지불한다.</summary>
    public sealed class Wallet
    {
        public int Amount { get; private set; }

        public event Action<int> Changed;

        public Wallet(int startAmount)
        {
            Amount = startAmount;
        }

        public bool CanAfford(int cost) => Amount >= cost;

        public void Add(int amount)
        {
            if (amount == 0) return;
            Amount += amount;
            Changed?.Invoke(Amount);
        }

        /// <summary>충분하면 차감하고 true. 부족하면 아무것도 바꾸지 않고 false.</summary>
        public bool TrySpend(int cost)
        {
            if (cost < 0 || Amount < cost) return false;
            Amount -= cost;
            Changed?.Invoke(Amount);
            return true;
        }
    }
}
