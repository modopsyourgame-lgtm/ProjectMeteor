using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 건물 종류. 값은 뒤에 추가한다 (2차 4단계: 미사일 발사대 / 레이저 / 보호막 발생기, 5단계: 레이더, 6단계: 송전탑, 8단계: 로켓 발사대(3차 2단계에서 우주선 건조소), 9단계: 송신기 / 수신기,
    /// 3차 3단계: 전선 기둥 Mk1 / Mk2 / Mk3 - 같은 모델에 Accent 색만 다르고 연결 수 4 / 7 / 10).
    /// </summary>
    public enum BuildingKind { Extractor, Turret, MissileLauncher, Laser, ShieldGenerator, Radar, Pylon, LaunchPad, Transmitter, Receiver, WirePoleMk1, WirePoleMk2, WirePoleMk3, NukeSilo, ExtractorTier2, ExtractorTier3, Headquarters }

    /// <summary>지표에 세우는 시설의 공통 기반. 전력망의 노드이기도 하다.</summary>
    public abstract class Building : MonoBehaviour, IHealthTarget
    {
        /// <summary>살아 있는 모든 시설. 운석 충돌 판정/배치 간격 판정/전력망 계산이 이 목록을 쓴다.</summary>
        public static readonly List<Building> All = new List<Building>();
        public static int StructureVersion { get; private set; }

        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        static readonly BuildingHealthConfig FallbackHealth = new BuildingHealthConfig();

        [SerializeField] Transform wireAnchor;

        MaterialPropertyBlock block;
        Renderer[] renderers;
        CelestialBody body;
        Collider hitCollider;
        bool hitColliderSearched;
        bool hitPointsInitialized;
        float hitPoints;

        public abstract BuildingKind Kind { get; }
        public abstract string DisplayName { get; }

        /// <summary>지금 생산하는 전력. 소비 전용 시설은 0.</summary>
        public virtual float Production => 0f;

        /// <summary>지금 소비하는 전력. 생산 전용 시설은 0.</summary>
        public virtual float Consumption => 0f;

        public bool IsDestroyed { get; private set; }

        /// <summary>건물 본체 체력. 종류별 최대값을 처음 읽을 때 초기화하고 설정 변경으로 저절로 회복하지 않는다.</summary>
        public float HitPoints
        {
            get
            {
                EnsureHitPoints();
                return hitPoints;
            }
        }

        public float MaxHitPoints
        {
            get
            {
                GameManager gm = GameManager.Instance;
                BuildingHealthConfig settings = gm != null && gm.Config.health != null ? gm.Config.health : FallbackHealth;
                return settings.MaximumFor(Kind);
            }
        }

        public float HitPointRatio => HitPoints / MaxHitPoints;
        public bool IsDamaged => !IsDestroyed && HitPoints < MaxHitPoints;
        public bool IsAlive => !IsDestroyed && HitPoints > 0f;

        public Vector3 HitPosition
        {
            get
            {
                if (!hitColliderSearched)
                {
                    hitCollider = GetComponent<Collider>();
                    hitColliderSearched = true;
                }
                return hitCollider != null && hitCollider.enabled && gameObject.activeInHierarchy ? hitCollider.bounds.center : transform.position;
            }
        }

        void EnsureHitPoints()
        {
            if (IsDestroyed) { hitPoints = 0f; return; }
            float maximum = MaxHitPoints;
            if (!hitPointsInitialized)
            {
                hitPoints = maximum;
                hitPointsInitialized = true;
            }
            else hitPoints = Mathf.Min(hitPoints, maximum);
        }

        /// <summary>유한한 양수 피해만 받는다. 마지막 피해도 기존 파괴 경로를 한 번만 통과한다.</summary>
        public void TakeHit(float amount)
        {
            if (!(amount > 0f) || float.IsInfinity(amount) || !IsAlive) return;
            float before = hitPoints;
            hitPoints = Mathf.Max(0f, before - amount);
            RecordDamage(GameManager.Instance, before - hitPoints);
            if (hitPoints <= 0f) Break();
        }

        /// <summary>수리 결제를 마친 서비스가 호출한다. 이미 제거된 건물은 복구하지 않는다.</summary>
        public void RestoreHitPoints()
        {
            if (IsDestroyed) return;
            hitPoints = MaxHitPoints;
            hitPointsInitialized = true;
        }

        void RecordDamage(GameManager gm, float amount)
        {
            if (gm == null || !(amount > 0f)) return;
            gm.Stats.BuildingDamageTaken += amount;
            if (Kind == BuildingKind.Headquarters) gm.Stats.HeadquartersDamageTaken += amount;
        }

        /// <summary>이 시설이 세워진 천체. 건물은 천체의 자식이므로 부모 체인에서 찾아 캐시한다. 천체 밖에 있으면 null.</summary>
        public CelestialBody Body
        {
            get
            {
                if (body == null) body = GetComponentInParent<CelestialBody>();
                return body;
            }
        }

        public int NodeId => GetInstanceID();

        /// <summary>
        /// 전선 고정점의 월드 위치. 3차 3단계부터 건물 모델의 전원 단자 <c>Socket_Power</c> (송전탑 · 전선 기둥은 <c>Socket_Wire</c>)다 - 건물 옆에 자동으로 서 있던 전선 기둥은 없어졌다.
        /// 고정점이 없으면(프리팹에 연결되지 않은 시험용 건물) 건물 위쪽 1.5m.
        /// </summary>
        public Vector3 WireAnchorPosition =>
            wireAnchor != null ? wireAnchor.position : transform.position + transform.up * 1.5f;

        /// <summary>
        /// 이 시설에 이을 수 있는 전선 수 (3차 3단계, 설정 <c>wire</c>): 일반 건물(송수신기 포함) 1, 송전탑 4, 전선 기둥 Mk1 / Mk2 / Mk3 = 4 / 7 / 10.
        /// 전선 도구(<see cref="WireService"/>)가 이 한도를 지킨다. 송전탑의 근접 자동 연결과 송수신기 짝은 세지 않는다.
        /// </summary>
        public virtual int WireCapacity => WireSettings().buildingCapacity;

        /// <summary>전선 설정 (게임이 없으면 코드 기본값)</summary>
        protected static WireConfig WireSettings()
        {
            GameManager gm = GameManager.Instance;
            return gm != null ? gm.Config.wire : new WireConfig();
        }

        /// <summary>점유 반경에 쓰는 추출기 레벨 (추출기 말고는 1)</summary>
        protected virtual int FootprintLevel => 1;

        /// <summary>이 건물의 점유 반경 (m): 설정 build.footprint (모델 바닥 크기에서 정한 값). 새 건물을 지을 때 중심 거리가 두 반경의 합 + 여백 이상이어야 한다.</summary>
        public float FootprintRadius
        {
            get
            {
                GameManager gm = GameManager.Instance;
                FootprintConfig footprint = gm != null ? gm.Config.build.footprint : new FootprintConfig();
                return footprint.RadiusOf(Kind, FootprintLevel);
            }
        }

        /// <summary>이 시설이 속한 전력망. 게임이 없으면 null.</summary>
        public PowerGrid Grid
        {
            get
            {
                GameManager gm = GameManager.Instance;
                return gm != null ? gm.Power.GetGrid(this) : null;
            }
        }

        /// <summary>전력망 충족률 0~1. 전력망이 없으면 0.</summary>
        public float PowerSatisfaction
        {
            get
            {
                PowerGrid g = Grid;
                return g != null ? g.Satisfaction : 0f;
            }
        }

        /// <summary>
        /// 플레이어가 이 건물을 철거할 수 없는 사유 문장 (5차 1단계). 철거할 수 있으면 null - 기본은 언제나 철거할 수 있다.
        /// 경보 · 발사 중인 핵 사일로(<see cref="NukeSilo"/>)가 사유를 돌려주고, 본부(5단계)도 이것을 override 한다. 철거 규칙(<see cref="BuildingService.CanDemolish"/>)이 읽는다.
        /// 사유는 상수 문자열이라 프레임마다 읽어도 할당이 없다. 플레이어의 철거만 막는다 - 파괴(<see cref="Break"/>)와 업그레이드 교체(<see cref="Dismantle"/>)는 이 사유와 무관하다.
        /// </summary>
        public virtual string DemolishBlockReason => null;

        /// <summary>
        /// 이 건물에 업그레이드로 쓴 누적 비용 (5차 1단계). 철거하면 <c>demolish.upgradeRefundRatio</c> (50%) 만큼 돌려준다 (<see cref="BuildingService.RefundOf"/>).
        /// 제자리 업그레이드의 실제 나무·광석 지출을 성분별로 누적한다. 업그레이드가 없는 건물은 두 성분 모두0.
        /// </summary>
        public ResourceCost UpgradeSpent { get; set; }

        /// <summary>
        /// 이 건물을 세울 때 <b>실제로 낸</b> 비용 (7차 2단계). <see cref="BuildingService.Place"/> 가 지불액을 적는다: 정상 설치는 가격, F6 무료 건설은 0.
        /// 철거 환불(<see cref="BuildingService.RefundOf"/>)은 가격표가 아니라 이 값을 기준으로 한다 - 무료로 지은 건물을 철거해도 실물 자원이 생기지 않는다.
        /// null = 지불 기록이 없는 건물(씬에 미리 둔 건물 · 시험이 프리팹을 직접 만든 건물): 가격표(<see cref="BuildingService.CostOf"/>) 기준으로 환불한다.
        /// 플레이어가 세우는 건물은 모두 <see cref="BuildingService.Place"/> 를 거치므로 실제 게임에서 철거할 수 있는 건물에는 항상 기록이 있다.
        /// </summary>
        public ResourceCost? InstallPaid { get; set; }

        public event Action<Building> Destroyed;

        /// <summary>
        /// 상태에 따라 소비/생산 전력이 바뀌는 건물(레이저: 빔을 유지하는 동안만 소비)이 값을 바꾼 직후에 부른다.
        /// 전력망은 프레임당 한 번만 다시 계산하므로, 알리지 않으면 같은 프레임(또는 프레임이 없는 직접 틱 호출)에서 낡은 충족률이 쓰인다.
        /// </summary>
        protected void NotifyPowerChanged()
        {
            GameManager gm = GameManager.Instance;
            if (gm != null) gm.Power.MarkDirty();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { All.Clear(); StructureVersion = 0; }

        // 건물이 생기거나 사라질 때는 송전탑 근접 간선도 다시 계산해야 한다 (2차 6단계): MarkLinksDirty = 간선 재계산 표시 + MarkDirty.
        // 재계산 자체는 다음 질의 때 한 번만 한다 (생성 직후 위치가 정해진 뒤에 읽고, 한꺼번에 여럿이 생겨도 한 번).
        protected virtual void OnEnable()
        {
            if (!All.Contains(this)) { All.Add(this); unchecked { StructureVersion++; } }
            GameManager gm = GameManager.Instance;
            if (gm != null)
            {
                gm.Power.MarkLinksDirty();
                if (gm.Resources != null) gm.Resources.ClearDisc(Body, transform.position, FootprintRadius);
            }
        }

        protected virtual void OnDisable()
        {
            UnregisterStructure();
            GameManager gm = GameManager.Instance;
            if (gm == null) return;
            // 파괴(Break)/철거(Dismantle)된 건물은 그 호출에서 이미 표시했다. 프레임 끝에 Destroy 가 반영되며 불리는 OnDisable 에서 또 표시하면
            // 같은 파괴로 근접 간선을 두 번 계산하게 된다. 외부 Destroy(Break 를 거치지 않은 제거)만 여기서 표시한다.
            if (IsDestroyed) gm.Power.MarkDirty();
            else gm.Power.MarkLinksDirty();
        }

        /// <summary>
        /// 파괴(<see cref="Break"/>)나 철거(<see cref="Dismantle"/>)로 건물이 사라지는 호출 안에서 한 번 불린다. 정적 목록을 가진 건물(레이더)이
        /// Destroy 의 OnDisable 호출 시점에 기대지 않고 바로 그 자리에서 목록에서 빠지게 하는 통로다
        /// (Destroy 는 프레임 끝에 반영된다는 것이 이 프로젝트의 규칙이고, 이 Unity 버전의 PlayMode 테스트에서는 Destroy 호출 직후에 OnDisable 이 이미 불렸지만 그 동작에 의존하지 않는다).
        /// </summary>
        protected virtual void OnRemoved()
        {
        }

        void UnregisterStructure()
        {
            if (All.Remove(this)) { unchecked { StructureVersion++; } }
        }

        /// <summary>운석 충돌 등으로 파괴된다. 연결된 전선도 함께 사라지고 지불액을 돌려주지만 건물 자체의 설치비는 돌려주지 않는다 (5차 1단계의 설치비 환불은 플레이어의 철거 <see cref="BuildingService.TryDemolish"/> 에만 있다).</summary>
        public void Break()
        {
            if (IsDestroyed) return;
            float remainingHitPoints = HitPoints;
            IsDestroyed = true;
            hitPoints = 0f;
            UnregisterStructure();
            OnRemoved();

            GameManager gm = GameManager.Instance;
            if (gm != null)
            {
                RecordDamage(gm, remainingHitPoints);
                gm.Power.RemoveBuilding(this);
                gm.Stats.BuildingsDestroyed++;
            }
            Fx.Spark(transform.position + transform.up);
            Destroyed?.Invoke(this);
            Destroy(gameObject);
        }

        /// <summary>
        /// 업그레이드 교체처럼 연출 없이 조용히 제거한다. 붙은 전선은 함께 지우고 지불액을 돌려주지만 건물 자체의 설치비는 돌려주지 않는다 -
        /// 5차 1단계에서 전선 기둥 본체도 100% 돌려받게 된 것은 플레이어의 철거(<see cref="BuildingService.TryDemolish"/>)에만 해당하고, 이 호출(시험의 정리 · 업그레이드 교체 · 기둥 롤백)은 그대로다.
        /// </summary>
        public void Dismantle()
        {
            if (IsDestroyed) return;
            IsDestroyed = true;
            hitPoints = 0f;
            UnregisterStructure();
            OnRemoved();

            GameManager gm = GameManager.Instance;
            // 붙은 전선도 함께 지우고 환불한다 (3차 3단계: 기둥이 철거되면 전선도 제거되고 지불액을 돌려준다. 업그레이드는 Replace 로 전선을 먼저 새 시설로 옮겨 여기서는 지울 전선이 없다).
            // 철거한 송전탑을 거치던 근접 연결도 즉시 사라지게 다시 계산을 표시한다 (RemoveBuilding 이 MarkLinksDirty 를 부른다 - Destroy 의 OnDisable 시점에 기대지 않는다)
            if (gm != null) gm.Power.RemoveBuilding(this);
            Destroy(gameObject);
        }

        /// <summary>조준/선택 표시용으로 발광색을 덮어쓴다. null이면 원래대로.</summary>
        public void SetHighlight(Color? emission)
        {
            if (renderers == null) renderers = HighlightRenderers();
            if (block == null) block = new MaterialPropertyBlock();
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null) continue;
                if (emission.HasValue)
                {
                    renderers[i].GetPropertyBlock(block);
                    block.SetColor(EmissionColorId, emission.Value);
                    renderers[i].SetPropertyBlock(block);
                }
                else
                {
                    renderers[i].SetPropertyBlock(null);
                }
            }
            if (!emission.HasValue) OnHighlightCleared();
        }
        /// <summary>
        /// 강조할 렌더러: 건물 본체뿐이다. 발사관에 얹힌 미사일(9차 5단계)은 쏘면 떠나고 재장전하면 새로 얹히는데, 캐시는 한 번만 만들어서
        /// 넣으면 떠난 미사일이 강조색을 단 채 날고 새로 얹힌 미사일은 강조되지 않는다. 그래서 <see cref="Missile"/> 아래 렌더러는 캐시에 넣지 않는다.
        /// </summary>
        Renderer[] HighlightRenderers()
        {
            Renderer[] all = GetComponentsInChildren<Renderer>();
            int count = 0;
            for (int i = 0; i < all.Length; i++)
                if (all[i].GetComponentInParent<Missile>(true) == null) all[count++] = all[i];
            if (count == all.Length) return all;
            var body = new Renderer[count];
            System.Array.Copy(all, body, count);
            return body;
        }

        protected virtual void OnHighlightCleared() { }
    }
}
