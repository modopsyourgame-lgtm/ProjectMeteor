using System;
using UnityEngine;

namespace ProjectMeteor
{
    [Serializable]
    public sealed class HeadquartersConfig
    {
        [Min(0f)] public float production = 20f;
        [Min(0)] public int repairReferenceCost = 200;
        [Min(0)] public int repairReferenceWood = 100;
    }
}
