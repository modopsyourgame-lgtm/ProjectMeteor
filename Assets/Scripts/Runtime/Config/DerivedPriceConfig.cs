using System;
using UnityEngine;

namespace ProjectMeteor
{
    [Serializable]
    public sealed class DerivedPriceBasis
    {
        public BuildingKind kind;
        public bool enabled = true;
        [Min(0)] public int total;
        [Min(0)] public int wood;
        public DerivedPriceBasis(BuildingKind kind, int total, int wood)
        { this.kind = kind; this.total = total; this.wood = wood; }
    }

    /// <summary>Migration calculation references, never a second wallet or payment path.</summary>
    [Serializable]
    public sealed class DerivedPriceConfig
    {
        public bool initialized;
        [Min(0)] public int scaleTwentieths = 217;
        public DerivedPriceBasis[] bases =
        {
            new DerivedPriceBasis(BuildingKind.Extractor, 60, 20),
            new DerivedPriceBasis(BuildingKind.Turret, 80, 20),
            new DerivedPriceBasis(BuildingKind.MissileLauncher, 120, 20),
            new DerivedPriceBasis(BuildingKind.Laser, 100, 10),
            new DerivedPriceBasis(BuildingKind.ShieldGenerator, 150, 30),
            new DerivedPriceBasis(BuildingKind.Radar, 90, 30),
            new DerivedPriceBasis(BuildingKind.Pylon, 70, 50),
            new DerivedPriceBasis(BuildingKind.LaunchPad, 100, 60),
            new DerivedPriceBasis(BuildingKind.Transmitter, 200, 40),
            new DerivedPriceBasis(BuildingKind.Receiver, 200, 40),
            new DerivedPriceBasis(BuildingKind.WirePoleMk1, 20, 15),
            new DerivedPriceBasis(BuildingKind.WirePoleMk2, 40, 30),
            new DerivedPriceBasis(BuildingKind.WirePoleMk3, 70, 50),
            new DerivedPriceBasis(BuildingKind.NukeSilo, 600, 100),
            new DerivedPriceBasis(BuildingKind.ExtractorTier2, 240, 80),
            new DerivedPriceBasis(BuildingKind.ExtractorTier3, 720, 240),
            new DerivedPriceBasis(BuildingKind.Headquarters, 200, 100),
        };

        public void Resolve(BuildingKind kind, ResourceCost currentCost, out ResourceCost baseCost, out int scale)
        {
            baseCost = currentCost;
            scale = 20;
            if (bases == null) return;
            for (int i = 0; i < bases.Length; i++)
            {
                DerivedPriceBasis entry = bases[i];
                if (entry == null || entry.kind != kind) continue;
                if (!entry.enabled) return;
                ResourceCost reference = ResourceCost.FromTotal(entry.total, entry.wood);
                if (PriceScaleMath.Scale(reference, scaleTwentieths) != currentCost) return;
                baseCost = reference;
                scale = scaleTwentieths;
                return;
            }
        }
    }
}
