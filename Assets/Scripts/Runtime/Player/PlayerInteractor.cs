using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 바라보는 건물을 찾고(업그레이드/전선 대상), E키를 쓴다 (3차 2단계): <b>우주선의 탑승 소켓 5m 안이면 탑승, 우주선 건조소를 바라보고 있으면(interactRange 안) 우주선 건조 / 호출이 우선</b>이고
    /// (<see cref="SpaceshipSystem.TryInteract"/>), 아니면 근처 파편을 줍는다.
    /// </summary>
    public sealed class PlayerInteractor : MonoBehaviour
    {
        PlayerCameraRig rig;
        PlayerController player;
        readonly List<Debris> scratch = new List<Debris>();

        /// <summary>십자선이 가리키는 건물(사거리 안). 없으면 null.</summary>
        public Building AimedBuilding { get; private set; }

        public int NearbyDebrisCount { get; private set; }
        public int NearbyDebrisAmount { get; private set; }

        void Awake()
        {
            rig = GetComponent<PlayerCameraRig>();
            player = GetComponent<PlayerController>();
        }

        void Update()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || rig == null || rig.Cam == null) return;

            AimedBuilding = FindAimedBuilding(gm.Config.player.interactRange);
            CountNearbyDebris(gm.Config.player.pickupRadius);

            bool riding = player != null && player.IsRiding;
            if (!riding && gm.PlayerControlActive && GameInput.InteractPressed)
            {
                if (!TryUseSpaceship()) CollectNearby();
            }
            // T: 바라보는 포탑의 조준 기준 전환. 건설 메뉴/도구 상태와 U(업그레이드)가 쓰는 키와 겹치지 않으므로 메뉴가 열려 있어도 같은 방식으로 동작한다.
            if (!riding && gm.PlayerControlActive && GameInput.TargetModePressed)
            {
                if (!ToggleAimedNukeAutomatic()) CycleAimedTurretMode();
            }
        }

        /// <summary>
        /// E 키로 우주선을 쓴다: 탑승 소켓 5m 안이면 탑승, 조준 중인 건물이 (살아 있는) 우주선 건조소이면 건조 / 호출 (<see cref="SpaceshipSystem.TryInteract"/>).
        /// 썼으면 true (그러면 E 키로 파편을 줍지 않는다). 우주선 시스템이 없거나 이미 타고 있으면 false.
        /// </summary>
        public bool TryUseSpaceship()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.Ships == null || player == null || player.IsRiding) return false;
            return gm.Ships.TryInteract(player, AimedBuilding);
        }

        /// <summary>
        /// 조준 중인 건물이 포탑이면 그 포탑의 조준 기준을 다음 기준으로 바꾸고 알린다 (다른 포탑은 건드리지 않는다).
        /// 포탑이 아닌 건물이거나 아무것도 안 보고 있으면 아무 일도 없다. 바꿨으면 true.
        /// </summary>
        public bool CycleAimedTurretMode()
        {
            GameManager gm = GameManager.Instance;
            var turret = AimedBuilding as Turret;
            if (gm == null || turret == null || turret.IsDestroyed) return false;
            turret.TargetMode = TargetSelector.Next(turret.TargetMode);
            gm.Toast(TargetModeToast(turret.TargetMode));
            return true;
        }

        public bool ToggleAimedNukeAutomatic()
        {
            var silo = AimedBuilding as NukeSilo;
            var gm = GameManager.Instance;
            if (silo == null || silo.IsDestroyed || gm == null) return false;
            silo.ToggleAutomatic();
            gm.Toast("핵 자동 발사 " + (silo.Automatic ? "켬" : "끔"));
            return true;
        }

        /// <summary>조준 기준을 바꿨을 때 띄우는 알림 문구 (순수 함수)</summary>
        public static string TargetModeToast(TurretTargetMode mode)
        {
            return "포탑 조준 기준: " + TargetSelector.Label(mode);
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
