using System;
using UnityEngine;

namespace ProjectMeteor
{
    [Serializable]
    public sealed class HeadquartersConfig
    {
        [Min(0f)] public float production = 20f;
        [Min(0)] public int repairReferenceCost = 2170;
        [Min(0)] public int repairReferenceWood = 1085;
    }
}
