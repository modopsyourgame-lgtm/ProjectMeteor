using System;

namespace ProjectMeteor
{
    /// <summary>One final price scaling: round the total upward, round wood upward, and give ore the remainder.</summary>
    public static class PriceScaleMath
    {
        public static ResourceCost Scale(ResourceCost cost, int scaleTwentieths)
        {
            if (scaleTwentieths <= 0) return ResourceCost.Zero;
            long wood = Math.Max(0, cost.Wood), ore = Math.Max(0, cost.Ore);
            long scaledTotal = ((wood + ore) * scaleTwentieths + 19) / 20;
            long scaledWood = (wood * scaleTwentieths + 19) / 20;
            int total = (int)Math.Min(int.MaxValue, scaledTotal);
            int finalWood = (int)Math.Min(total, scaledWood);
            return new ResourceCost(finalWood, total - finalWood);
        }
    }
}
