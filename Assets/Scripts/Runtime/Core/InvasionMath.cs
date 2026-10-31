using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    public static class InvasionMath
    {
        public static float ChanceAt(double seconds, InvasionConfig c)
        {
            if (c == null || double.IsNaN(seconds) || seconds < Math.Max(0, c.firstInvasionSeconds)) return 0;
            double age = Math.Max(0, seconds - Math.Max(0, c.firstInvasionSeconds));
            float p = c.chanceRampSeconds > 0 ? (float)Math.Min(1, age / c.chanceRampSeconds) : 1;
            float start = Probability(c.initialChance), end = Probability(c.maxChance);
            return Mathf.Lerp(start, end, p);
        }

        public static int TroopsAt(double seconds, InvasionConfig c)
        {
            if (c == null || double.IsNaN(seconds) || seconds < Math.Max(0, c.firstInvasionSeconds)) return 0;
            int maximum = Math.Max(0, c.maxTroops), initial = Math.Max(0, c.initialTroops);
            double age = Math.Max(0, seconds - Math.Max(0, c.firstInvasionSeconds));
            double growth = c.troopGrowthSeconds > 0 ? Math.Floor(age / c.troopGrowthSeconds) : 0;
            return (int)Math.Min(maximum, initial + growth);
        }

        public static int WeightedIndex(IReadOnlyList<int> weights, double sample)
        {
            if (weights == null || double.IsNaN(sample)) return -1;
            long total = 0;
            for (int i = 0; i < weights.Count; i++) total += Math.Max(0, weights[i]);
            if (total == 0) return -1;
            double value = Math.Max(0, Math.Min(1, sample)) * total;
            long sum = 0;
            int last = -1;
            for (int i = 0; i < weights.Count; i++)
            {
                int weight = Math.Max(0, weights[i]);
                if (weight == 0) continue;
                last = i; sum += weight;
                if (value < sum) return i;
            }
            return last;
        }

        static float Probability(float value) => float.IsNaN(value) ? 0 : Mathf.Clamp01(value);
    }
}
