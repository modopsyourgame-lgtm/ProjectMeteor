using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>건물 종류. 값은 뒤에 추가한다 (2차 4단계: 미사일 발사대 / 레이저 / 보호막 발생기, 5단계: 레이더, 6단계: 송전탑, 8단계: 로켓 발사대, 9단계: 송신기 / 수신기).</summary>
    public enum BuildingKind { Extractor, Turret, MissileLauncher, Laser, ShieldGenerator, Radar, Pylon, LaunchPad, Transmitter, Receiver }

    /// <summary>지표에 세우는 시설의 공통 기반. 전력망의 노드이기도 하다.</summary>
    public abstract class Building : MonoBehaviour
    {
        /// <summary>살아 있는 모든 시설. 운석 충돌 판정/배치 간격 판정/전력망 계산이 이 목록을 쓴다.</summary>
        public static readonly List<Building> All = new List<Building>();

        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] Transform wireAnchor;

        MaterialPropertyBlock block;
        Renderer[] renderers;
        CelestialBody body;

        public abstract BuildingKind Kind { get; }
        public abstract string DisplayName { get; }

        /// <summary>지금 생산하는 전력. 소비 전용 시설은 0.</summary>
        public virtual float Production => 0f;

        /// <summary>지금 소비하는 전력. 생산 전용 시설은 0.</summary>
        public virtual float Consumption => 0f;

        public bool IsDestroyed { get; private set; }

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

        public Vector3 WireAnchorPosition =>
            wireAnchor != null ? wireAnchor.position : transform.position + transform.up * 1.5f;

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
        static void ResetStatics() => All.Clear();

        // 건물이 생기거나 사라질 때는 송전탑 근접 간선도 다시 계산해야 한다 (2차 6단계): MarkLinksDirty = 간선 재계산 표시 + MarkDirty.
        // 재계산 자체는 다음 질의 때 한 번만 한다 (생성 직후 위치가 정해진 뒤에 읽고, 한꺼번에 여럿이 생겨도 한 번).
        protected virtual void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
            GameManager gm = GameManager.Instance;
            if (gm != null) gm.Power.MarkLinksDirty();
        }

        protected virtual void OnDisable()
        {
            All.Remove(this);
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

        /// <summary>운석 충돌 등으로 파괴된다. 연결된 전선도 함께 사라진다.</summary>
        public void Break()
        {
            if (IsDestroyed) return;
            IsDestroyed = true;
            All.Remove(this);
            OnRemoved();

            GameManager gm = GameManager.Instance;
            if (gm != null)
            {
                gm.Power.RemoveBuilding(this);
                gm.Stats.BuildingsDestroyed++;
            }
            Fx.Spark(transform.position + transform.up);
            Destroyed?.Invoke(this);
            Destroy(gameObject);
        }

        /// <summary>업그레이드 교체처럼 연출/전선 정리 없이 조용히 제거한다.</summary>
        public void Dismantle()
        {
            if (IsDestroyed) return;
            IsDestroyed = true;
            All.Remove(this);
            OnRemoved();

            GameManager gm = GameManager.Instance;
            if (gm != null) gm.Power.MarkLinksDirty(); // 철거한 송전탑을 거치던 근접 연결이 즉시 사라지게 (Destroy 의 OnDisable 시점에 기대지 않는다)
            Destroy(gameObject);
        }

        /// <summary>조준/선택 표시용으로 발광색을 덮어쓴다. null이면 원래대로.</summary>
        public void SetHighlight(Color? emission)
        {
            if (renderers == null) renderers = GetComponentsInChildren<Renderer>();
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
        }
    }
}
