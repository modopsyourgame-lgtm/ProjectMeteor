using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>바라보는 건물을 찾고(업그레이드/전선 대상), E키로 근처 파편을 줍는다.</summary>
    public sealed class PlayerInteractor : MonoBehaviour
    {
        PlayerCameraRig rig;
        readonly List<Debris> scratch = new List<Debris>();

        /// <summary>십자선이 가리키는 건물(사거리 안). 없으면 null.</summary>
        public Building AimedBuilding { get; private set; }

        public int NearbyDebrisCount { get; private set; }
        public int NearbyDebrisAmount { get; private set; }

        void Awake()
        {
            rig = GetComponent<PlayerCameraRig>();
        }

        void Update()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || rig == null || rig.Cam == null) return;

            AimedBuilding = FindAimedBuilding(gm.Config.player.interactRange);
            CountNearbyDebris(gm.Config.player.pickupRadius);

            if (gm.PlayerControlActive && GameInput.InteractPressed) CollectNearby();
        }

        Building FindAimedBuilding(float range)
        {
            if (!Hitscan.Cast(rig.AimRay, range, transform, out RaycastHit h)) return null;
            return h.collider.GetComponentInParent<Building>();
        }

        void CountNearbyDebris(float radius)
        {
            NearbyDebrisCount = 0;
            NearbyDebrisAmount = 0;
            Vector3 p = transform.position;
            for (int i = 0; i < Debris.All.Count; i++)
            {
                Debris d = Debris.All[i];
                if (d == null || !d.Landed || d.Collected) continue;
                if ((d.transform.position - p).sqrMagnitude > radius * radius) continue;
                NearbyDebrisCount++;
                NearbyDebrisAmount += d.Amount;
            }
        }

        /// <summary>반경 안에 놓인 파편을 전부 줍는다. 얻은 자원 합계를 반환.</summary>
        public int CollectNearby()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return 0;

            float radius = gm.Config.player.pickupRadius;
            Vector3 p = transform.position;
            scratch.Clear();
            scratch.AddRange(Debris.All);

            int total = 0;
            for (int i = 0; i < scratch.Count; i++)
            {
                Debris d = scratch[i];
                if (d == null || !d.Landed || d.Collected) continue;
                if ((d.transform.position - p).sqrMagnitude > radius * radius) continue;
                total += d.Collect(gm.Wallet);
            }

            if (total > 0)
            {
                gm.Stats.ResourcesCollected += total;
                gm.Toast("자원 +" + total);
            }
            return total;
        }
    }
}
