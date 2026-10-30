using System;
using UnityEngine;
namespace ProjectMeteor
{
    public enum ResourceKind { Wood, Ore }
    public readonly struct ResourceCost : IEquatable<ResourceCost>
    {
        public readonly int Wood, Ore;
        public ResourceCost(int wood, int ore) { Wood = wood; Ore = ore; }
        public static ResourceCost Zero => default;
        public int Total => Wood + Ore;
        public bool IsZero => Wood == 0 && Ore == 0;
        public bool IsValid => Wood >= 0 && Ore >= 0;
        public static ResourceCost FromTotal(int total, int wood)
        {
            total = Mathf.Max(0, total); wood = Mathf.Clamp(wood, 0, total);
            return new ResourceCost(wood, total - wood);
        }
        public ResourceCost ScaleRounded(float ratio)
        {
            if (float.IsNaN(ratio) || float.IsInfinity(ratio)) return Zero;
            return new ResourceCost(Mathf.RoundToInt(Wood * ratio), Mathf.RoundToInt(Ore * ratio));
        }
        public ResourceCost NonNegative() => new ResourceCost(Mathf.Max(0, Wood), Mathf.Max(0, Ore));
        public static ResourceCost operator +(ResourceCost a, ResourceCost b) => new ResourceCost(a.Wood + b.Wood, a.Ore + b.Ore);
        public static ResourceCost operator -(ResourceCost a, ResourceCost b) => new ResourceCost(a.Wood - b.Wood, a.Ore - b.Ore);
        public bool Equals(ResourceCost other) => Wood == other.Wood && Ore == other.Ore;
        public override bool Equals(object obj) => obj is ResourceCost other && Equals(other);
        public override int GetHashCode() => unchecked(Wood * 397 ^ Ore);
        public static bool operator ==(ResourceCost a, ResourceCost b) => a.Equals(b);
        public static bool operator !=(ResourceCost a, ResourceCost b) => !a.Equals(b);
        public override string ToString() => "나무 " + Wood + " · 광석 " + Ore;
    }
}
