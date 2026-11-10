using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 바라보는 건물을 찾고(업그레이드/전선 대상), E키를 쓴다 (3차 2단계): <b>우주선의 탑승 소켓 5m 안이면 탑승, 우주선 건조소를 바라보고 있으면(interactRange 안) 우주선 건조 / 호출이 우선</b>이고
    /// (<see cref="SpaceshipSystem.TryInteract"/>), 아니면 근처 파편을 줍는다.
    /// 5차 1단계: <b>바라보는 건물을 X 로 길게 눌러(<c>demolish.holdSeconds</c>, 1초) 철거한다</b> - 진행 규칙은 <see cref="HoldProgress"/>, 철거 규칙은 <see cref="BuildingService.TryDemolish"/>,
    /// 진행 상태는 <see cref="DemolishProgress"/> · <see cref="DemolishHolding"/> · <see cref="DemolishTarget"/> 으로 HUD 에 내놓는다.
    /// </summary>
    public sealed class PlayerInteractor : MonoBehaviour
    {
        PlayerCameraRig rig;
        PlayerController player;
        PlayerHealth health;
        readonly List<Debris> scratch = new List<Debris>();

        // 철거 길게 누르기 (5차 1단계). 시간은 실제 Time.deltaTime 이다 - 시간 배속은 Time.timeScale 을 바꾸지 않으므로 배속과 무관하고, F10 일시정지에서는 0 이다.
        readonly HoldProgress demolishHold = new HoldProgress();
        Building demolishTarget;

        /// <summary>십자선이 가리키는 건물(사거리 안). 없으면 null.</summary>
        public Building AimedBuilding { get; private set; }
        public Spaceship AimedShipForRepair { get; private set; }
        readonly ShipRepairSight repairSight = new ShipRepairSight();

        public int NearbyDebrisCount { get; private set; }
        public int NearbyDebrisAmount { get; private set; }
        public ResourceCost NearbyDebrisResources { get; private set; }

        /// <summary>철거 진행률 0~1 (5차 1단계). X 를 길게 누르는 중이 아니면 0. HUD 의 진행 막대가 읽는다.</summary>
        public float DemolishProgress => demolishHold.Active ? demolishHold.Progress : 0f;

        /// <summary>X 를 길게 눌러 철거를 진행하는 중인가 (5차 1단계). 새로 눌렀을 때 시작 조건에 맞아야 true 가 된다 - <see cref="HoldProgress"/> 규칙.</summary>
        public bool DemolishHolding => demolishHold.Active;

        /// <summary>철거를 진행 중인 건물 (5차 1단계). 진행 중이 아니거나 대상이 이미 사라졌으면 null.</summary>
        public Building DemolishTarget => demolishHold.Active && demolishTarget != null && !demolishTarget.IsDestroyed ? demolishTarget : null;

        void Awake()
        {
            rig = GetComponent<PlayerCameraRig>();
            player = GetComponent<PlayerController>();
            health = GetComponent<PlayerHealth>();
        }

        void OnDisable()
        {
            // 꺼지는 동안 진행 표시가 남지 않게 한다 (누름 상태는 HoldProgress 가 기억하므로 다시 켜져도 누른 채로는 시작하지 않는다)
            demolishHold.Cancel();
            demolishTarget = null;
        }

        public void CancelActions()
        {
            demolishHold.Cancel();
            demolishTarget = null;
            AimedBuilding = null;
            AimedShipForRepair = null;
            NearbyDebrisCount = NearbyDebrisAmount = 0;
            NearbyDebrisResources = ResourceCost.Zero;
        }

        void Update()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || rig == null || rig.Cam == null) return;
            if (health != null && health.IsDead) { CancelActions(); return; }

            RefreshAim();
            CountNearbyDebris(gm.Config.player.pickupRadius);

            bool riding = player != null && player.IsRiding;
            if (!riding && gm.PlayerControlActive && GameInput.RepairPressed)
                TryRepairAimed();
            if (!riding && gm.PlayerControlActive && GameInput.InteractPressed)
            {
                if (!TryUseSpaceship()) CollectNearby();
            }
            // G: 바라보는 우주선 건조소에서 위성 발사 (9차 3단계). 건조소를 바라보지 않으면 아무 일도 없다.
            if (!riding && gm.PlayerControlActive && GameInput.SatelliteLaunchPressed && gm.Satellites != null)
                gm.Satellites.TryLaunch(AimedBuilding as LaunchPad, player, out _);
            // T: 바라보는 포탑의 조준 기준 전환. 건설 메뉴/도구 상태와 U(업그레이드)가 쓰는 키와 겹치지 않으므로 메뉴가 열려 있어도 같은 방식으로 동작한다.
            if (!riding && gm.PlayerControlActive && GameInput.TargetModePressed)
            {
                CycleAimedTurretMode();
            }

            // X: 바라보는 건물을 길게 눌러 철거 (5차 1단계). 우주선을 몰 때의 X 는 감속 보조 토글이라 DemolishAllowed 가 거른다. 건설 메뉴가 열려 있어도 같은 방식으로 동작한다 (U · T 와 같다).
            StepDemolish(DevTools.GameplayDeltaTime(Time.deltaTime), GameInput.DemolishHeld, DemolishAllowed, AimedBuilding);
        }

        public bool TryRepairAimed()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || !gm.PlayerControlActive || (player != null && player.IsRiding) || (health != null && health.IsDead)) return false;
            if (AimedShipForRepair != null) return gm.Ships.TryRepair(AimedShipForRepair);
            bool repaired = gm.Buildings.TryRepair(AimedBuilding, out string message);
            gm.Toast(message);
            return repaired;
        }

        // ── 철거 (5차 1단계) ─────────────────────────────────────

        /// <summary>
        /// 지금 철거를 시작하고 이어 갈 수 있는 상황인가: 조작이 살아 있고(<see cref="GameManager.PlayerControlActive"/>: 모달 · 커서 해제가 아님) 게임 중이고 우주선을 몰고 있지 않을 때.
        /// 우주선에서는 X 가 감속 보조 토글이라 철거와 겹치지 않는다 (타고 있는 동안 허용이 꺼지고, X 를 누른 채 내려도 새로 누르기 전에는 시작하지 않는다).
        /// </summary>
        public bool DemolishAllowed
        {
            get
            {
                GameManager gm = GameManager.Instance;
                bool riding = player != null && player.IsRiding;
                return gm != null && gm.PlayerControlActive && gm.State == GameState.Playing && !riding && (health == null || !health.IsDead);
            }
        }

        /// <summary>
        /// 철거 길게 누르기 한 틱 (5차 1단계): 누름 · 허용 · 조준 건물을 값으로 받는 이음매라 시험이 프레임 없이 직접 부른다 (<see cref="Update"/> 는 실제 입력 · 시간으로 부른다).
        /// 시작과 취소의 규칙은 <see cref="HoldProgress"/> 가 정한다 (새로 누른 순간에 허용 + 건물을 보고 있을 때만 시작, 떼기 · 허용 해제 · 대상 바뀜 · 대상 없음은 취소).
        /// 여기서는 철거할 수 없는 건물(<see cref="BuildingService.CanDemolish"/>)만 더 거른다: 새로 눌렀을 때나 누르는 동안(핵 사일로가 경보를 시작한 경우) 막히면 사유를 한 번 알리고 거둔다 -
        /// 누름 상태는 <see cref="HoldProgress"/> 가 기억하므로 키를 계속 눌러도 다시 시작하지도 다시 알리지도 않는다.
        /// 끝까지 눌렀으면 <see cref="BuildingService.TryDemolish"/> 로 철거한다 - 성공하면 그쪽이 합친 알림("철거: 건물 +A, 전선 +B")을 이미 띄웠으므로 여기서 또 띄우지 않고, 거절되면 사유를 알린다.
        /// 철거를 마쳤으면 true.
        /// </summary>
        /// <param name="dt">지난 실제 시간 (초)</param>
        /// <param name="held">X 를 누르고 있는가</param>
        /// <param name="allowed">조작이 허용되는가 (<see cref="DemolishAllowed"/>)</param>
        /// <param name="aimed">지금 조준한 건물 (없으면 null). 사라진 건물은 조준 대상이 아니다</param>
        public bool StepDemolish(float dt, bool held, bool allowed, Building aimed)
        {
            GameManager gm = GameManager.Instance;
            allowed = allowed && (health == null || !health.IsDead);
            if (gm == null)
            {
                demolishHold.Cancel();
                demolishTarget = null;
                return false;
            }

            // Destroy 는 프레임 끝에 반영되므로 Break/Dismantle 된 건물은 가짜 null 이 되기 전에도 IsDestroyed 로 거른다
            int key = (aimed != null && !aimed.IsDestroyed) ? aimed.NodeId : 0;
            bool wasActive = demolishHold.Active;
            demolishHold.Tick(dt, held, allowed, key, gm.Config.demolish.holdSeconds);

            if (demolishHold.Completed)
            {
                Building target = demolishTarget;
                demolishTarget = null;
                if (target == null) return false;
                bool demolished = gm.Buildings.TryDemolish(target, out string message);
                if (!demolished) gm.ToastDenied(message);   // 소리-2단계: 철거 거절
                return demolished;
            }

            if (!demolishHold.Active)
            {
                demolishTarget = null;   // 시작하지 않았거나 이번 틱에 취소됐다
                return false;
            }

            // 진행 중이다. 방금 시작한 틱에는 지금 조준한 건물이 대상이고, 이어지는 틱에는 처음 잡은 대상이다 (HoldProgress 가 같은 건물인지 이미 확인했다)
            if (!wasActive) demolishTarget = aimed;
            string reason = gm.Buildings.CanDemolish(demolishTarget);   // 상수 문자열을 돌려주므로 프레임마다 불러도 할당이 없다
            if (reason != null)
            {
                demolishHold.Cancel();
                demolishTarget = null;
                gm.ToastDenied(reason);
            }
            return false;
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
            => CycleAimedDefenseMode();

        public bool CycleAimedDefenseMode()
        {
            GameManager gm = GameManager.Instance;
            Building building = AimedBuilding;
            if (gm == null || building == null || building.IsDestroyed || !(building is IPrioritizedDefense defense)) return false;
            defense.CycleTargetMode();
            gm.Toast(building is Turret ? TargetModeToast(defense.TargetMode) :
                building.DisplayName + " 조준 기준: " + TargetSelector.Label(defense.TargetMode));
            return true;
        }


        /// <summary>조준 기준을 바꿨을 때 띄우는 알림 문구 (순수 함수)</summary>
        public static string TargetModeToast(TurretTargetMode mode)
        {
            return "포탑 조준 기준: " + TargetSelector.Label(mode);
        }

        public void RefreshAim()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || rig == null) return;
            float range = gm.Config.player.interactRange;
            Ray ray = rig.AimRay;
            bool hit = Hitscan.Cast(ray, range, transform, out RaycastHit h);
            AimedBuilding = hit ? h.collider.GetComponentInParent<Building>() : null;
            Spaceship ship = gm.Ships.Ship;
            float limit = hit ? h.distance : range;
            AimedShipForRepair = !gm.Ships.IsPiloting && repairSight.Hits(ship, ray, limit) ? ship : null;
            // Resource instances have no colliders. Pay for their picking query only when a hull
            // surface is actually under the crosshair, and let a hull in front of a resource win.
            if (AimedShipForRepair != null && gm.Resources != null && gm.Resources.TryPick(ray, limit, out ResourceHit node)
                && !repairSight.Hits(ship, ray, node.Distance)) AimedShipForRepair = null;
        }

        void CountNearbyDebris(float radius)
        {
            NearbyDebrisCount = 0;
            NearbyDebrisAmount = 0;
            NearbyDebrisResources = ResourceCost.Zero;
            Vector3 p = transform.position;
            for (int i = 0; i < Debris.All.Count; i++)
            {
                Debris d = Debris.All[i];
                if (d == null || !d.Landed || d.Collected) continue;
                if ((d.transform.position - p).sqrMagnitude > radius * radius) continue;
                NearbyDebrisCount++;
                NearbyDebrisAmount += d.Amount;
                NearbyDebrisResources += d.Id == ItemId.Wood ? new ResourceCost(d.Amount, 0) : new ResourceCost(0, d.Amount);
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

            ResourceCost gained = ResourceCost.Zero;
            int loot = 0; bool full = false;
            for (int i = 0; i < scratch.Count; i++)
            {
                Debris d = scratch[i];
                if (d == null || !d.Landed || d.Collected) continue;
                if ((d.transform.position - p).sqrMagnitude > radius * radius) continue;
                ResourceCost received = d.CollectResources(gm.Wallet);
                gained += received;
                if (d.Source == ResourceDropSource.Loot) loot += received.Total;
                if (!d.Collected && d.Amount > 0) full = true;
            }

            if (!gained.IsZero)
            {
                gm.Stats.ResourcesCollected += loot;
                string message = gained.Wood == 0 ? "광석 +" + gained.Ore : gained.Ore == 0 ? "나무 +" + gained.Wood : "획득 +" + gained;
                gm.Toast(full ? message + " (인벤토리 공간 부족)" : message);
                CombatAudio.Pickup();   // 소리-2단계: 바닥 자원을 실제로 얻었을 때 한 번 (한 번에 여러 개를 주워도 한 번)
            }
            else if (full) gm.ToastDenied("인벤토리 공간이 부족합니다");
            return gained.Total;
        }
    }
}
