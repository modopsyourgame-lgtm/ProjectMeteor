using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>건물 종류. 값은 뒤에 추가한다 (2차 4단계: 미사일 발사대 / 레이저 / 보호막 발생기).</summary>
    public enum BuildingKind { Extractor, Turret, MissileLauncher, Laser, ShieldGenerator }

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

        protected virtual void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
            GameManager gm = GameManager.Instance;
            if (gm != null) gm.Power.MarkDirty();
        }

        protected virtual void OnDisable()
        {
            All.Remove(this);
            GameManager gm = GameManager.Instance;
            if (gm != null) gm.Power.MarkDirty();
        }

        /// <summary>운석 충돌 등으로 파괴된다. 연결된 전선도 함께 사라진다.</summary>
        public void Break()
        {
            if (IsDestroyed) return;
            IsDestroyed = true;
            All.Remove(this);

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
