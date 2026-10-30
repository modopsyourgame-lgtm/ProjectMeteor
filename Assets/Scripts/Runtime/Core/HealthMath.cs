using System;

namespace ProjectMeteor
{
    /// <summary>수리 올림과 사망 손실 내림. 지갑이나 월드 상태를 바꾸지 않는다.</summary>
    public static class HealthMath
    {
        public static ResourceCost RepairCost(ResourceCost basis, float missingRatio, float repairRatio)
        {
            float missing = UnitRatio(missingRatio);
            float repair = UnitRatio(repairRatio);
            if (missing <= 0f || repair <= 0f) return ResourceCost.Zero;
            // float 설정의 0.3 등이 15.000001로 곱해져 비용이 한 단위 늘지 않게 십진 비율로 계산한다.
            decimal multiplier = (decimal)missing * (decimal)repair;
            return new ResourceCost(RepairPart(basis.Wood, multiplier), RepairPart(basis.Ore, multiplier));
        }

        public static ResourceCost DeathLoss(ResourceCost balance, float lossRatio)
        {
            decimal ratio = (decimal)UnitRatio(lossRatio);
            return new ResourceCost(LossPart(balance.Wood, ratio), LossPart(balance.Ore, ratio));
        }

        /// <summary>실제 HP의 분자/분모를 유지해 100/150 같은 비율의 float 반올림이 수리비를 올리지 않게 한다.</summary>
        public static ResourceCost RepairCostForHealth(ResourceCost basis, float currentHp, float maxHp, float repairRatio)
        {
            float repair = UnitRatio(repairRatio);
            if (!(maxHp > 0f) || float.IsInfinity(maxHp) || float.IsNaN(currentHp) || float.IsInfinity(currentHp) || repair <= 0f)
                return ResourceCost.Zero;
            float current = Math.Max(0f, Math.Min(maxHp, currentHp));
            if (current >= maxHp) return ResourceCost.Zero;

            decimal maximum, remaining;
            if (maxHp >= 1e-18f && maxHp <= 1e18f)
            {
                maximum = (decimal)maxHp;
                remaining = (decimal)current;
            }
            else
            {
                // 극단적인 사용자 HP도 decimal 곱셈 범위를 넘지 않도록 이 경우만 단위 크기로 정규화한다.
                maximum = 1m;
                remaining = (decimal)((double)current / maxHp);
            }
            decimal missing = maximum - remaining;
            decimal rate = (decimal)repair;
            return new ResourceCost(HealthRepairPart(basis.Wood, missing, maximum, rate), HealthRepairPart(basis.Ore, missing, maximum, rate));
        }

        static float UnitRatio(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f) return 0f;
            return Math.Min(1f, value);
        }

        static int RepairPart(int amount, decimal multiplier)
        {
            if (amount <= 0) return 0;
            return Math.Max(1, (int)decimal.Ceiling(amount * multiplier));
        }

        static int LossPart(int amount, decimal ratio)
        {
            return amount > 0 ? (int)decimal.Floor(amount * ratio) : 0;
        }

        static int HealthRepairPart(int amount, decimal missing, decimal maximum, decimal repair)
        {
            if (amount <= 0) return 0;
            return Math.Max(1, (int)decimal.Ceiling(amount * missing * repair / maximum));
        }
    }
}
