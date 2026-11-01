using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 파편(자원). 격추된 자리에서 가장 가까운 천체의 중심 방향 중력으로 떨어져 지표에 놓이고, E키로 줍는다.
    /// 떨어지는 동안에도 그 천체의 움직임(자전/공전)을 따라 움직여서, 격추 지점 바로 아래 지표에 떨어진다.
    /// 낙하 중 위치는 천체 로컬 좌표(방향 + 중심까지 거리)로 들고 있다가 천체의 현재 포즈에서 월드 위치를 매번 다시 계산한다.
    /// (월드 좌표에 델타를 곱해 가면 반지름 6000m 에서는 프레임마다 반올림 오차가 쌓인다)
    /// </summary>
    public sealed class Debris : MonoBehaviour
    {
        public static readonly List<Debris> All = new List<Debris>();

        CelestialBody body;
        FxConfig fx;
        float fallSpeed;
        Vector3 spinAxis = Vector3.up;
        Vector3 localDir = Vector3.up;   // 천체 로컬에서 중심 -> 파편 방향 (단위 벡터)
        float localRadius;               // 천체 중심에서의 거리

        public int Amount { get; private set; }
        public ItemId Id { get; private set; } = ItemId.Ore;
        public ResourceDropSource Source { get; private set; } = ResourceDropSource.Loot;
        public bool Landed { get; private set; }
        public bool Collected { get; private set; }

        /// <summary>이 파편이 떨어지는(착지하는) 천체</summary>
        public CelestialBody Body => body;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();

        public static Debris Spawn(Vector3 position, int amount)
        {
            GameManager gm = GameManager.Instance;
            return SpawnItem(gm, null, position, ItemId.Ore, amount, ResourceDropSource.Loot, false);
        }

        /// <summary>새 적의 드롭만 같은 천체의 착지 파편에 합친다. 지급은 기존 Collect 경로를 쓴다.</summary>
        public static Debris SpawnMerged(GameManager gm, CelestialBody body, Vector3 position, int amount)
            => SpawnMerged(gm, body, position, ItemId.Ore, amount, ResourceDropSource.Loot, false);

        public static Debris SpawnMerged(GameManager gm, CelestialBody body, Vector3 position, ItemId id, int amount,
            ResourceDropSource source, bool landImmediately = false)
        {
            if (gm == null || body == null || amount <= 0) return null;
            float radius = gm.Config.enemy.dropMergeRadius;
            if (!(radius >= 0) || float.IsInfinity(radius)) radius = 0;
            for (int i = 0; i < All.Count; i++)
            {
                Debris existing = All[i];
                if (existing == null || !existing.isActiveAndEnabled || existing.Collected || !existing.Landed || existing.Body != body
                    || existing.Id != id || existing.Source != source
                    || (existing.transform.position - position).sqrMagnitude > radius * radius) continue;
                if (amount > int.MaxValue - existing.Amount) continue;
                existing.Amount += amount;
                return existing;
            }
            return SpawnItem(gm, body, position, id, amount, source, landImmediately);
        }

        public static Debris SpawnItem(GameManager gm, CelestialBody body, Vector3 position, ItemId id, int amount,
            ResourceDropSource source = ResourceDropSource.Loot, bool landImmediately = false)
        {
            if (gm == null || gm.Catalog == null || gm.Catalog.debrisPrefab == null || amount <= 0) return null;
            if (id != ItemId.Wood && id != ItemId.Ore) throw new System.ArgumentOutOfRangeException(nameof(id));
            GameObject go = Instantiate(gm.Catalog.debrisPrefab, position, Random.rotation);
            Debris debris = go.GetComponent<Debris>();
            if (debris == null) { Destroy(go); return null; }
            debris.Init(amount, gm, body, id, source);
            if (landImmediately && debris.body != null) debris.Land();
            return debris;
        }

        void Init(int amount, GameManager gm, CelestialBody explicitBody, ItemId id, ResourceDropSource source)
        {
            Amount = amount; Id = id; Source = source;
            body = explicitBody != null ? explicitBody : CelestialBody.Nearest(transform.position);
            if (body == null) body = gm.Planet;
            fx = gm.Config.fx;
            spinAxis = Random.onUnitSphere;
            if (body != null)
            {
                Vector3 local = body.transform.InverseTransformPoint(transform.position);
                localRadius = local.magnitude;
                localDir = localRadius > 1e-6f ? local / localRadius : Vector3.up;
                body.Moved += OnBodyMoved;
            }
        }

        void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
        }

        void OnDisable()
        {
            All.Remove(this);
        }

        void OnDestroy()
        {
            if (body != null) body.Moved -= OnBodyMoved;
        }

        void OnBodyMoved(Matrix4x4 delta)
        {
            if (Landed || body == null) return; // 착지 후에는 천체의 자식이라 자동으로 같이 움직인다.
            Place();
        }

        /// <summary>천체 로컬 상태(방향, 거리)를 천체의 현재 포즈로 월드 위치에 옮긴다.</summary>
        void Place()
        {
            transform.position = body.transform.TransformPoint(localDir * localRadius);
        }

        void Update()
        {
            if (!SimulationLoop.IsDriving) Fall(Time.deltaTime); // 5차 1단계: 시간 배속 중에는 낙하를 SimulationLoop 가 하위 스텝마다 돌리고, 자전 연출만 여기서 한다
            if (fx != null) transform.Rotate(spinAxis, fx.debrisSpinDeg * Time.deltaTime, Space.World);
        }

        /// <summary>중력으로 낙하. 지표에 닿으면 천체의 자식으로 붙어 천체와 함께 움직인다.</summary>
        public void Fall(float dt)
        {
            if (Landed || body == null) return;

            float restRadius = body.Radius + fx.debrisRestHeight;

            fallSpeed += body.Gravity * dt;
            localRadius -= fallSpeed * dt;
            if (localRadius <= restRadius)
            {
                localRadius = restRadius;
                Landed = true;
                body.Moved -= OnBodyMoved;
            }
            Place();
            if (Landed) transform.SetParent(body.transform, true);
        }

        void Land()
        {
            localRadius = body.Radius + fx.debrisRestHeight;
            fallSpeed = 0; Landed = true; body.Moved -= OnBodyMoved;
            Place(); transform.SetParent(body.transform, true);
        }

        /// <summary>가방에 들어가는 만큼 줍고 받은 수량 합계를 반환한다. 전량 수집 때만 사라진다.</summary>
        public int Collect(Wallet wallet)
            => CollectResources(wallet).Total;

        /// <summary>들어가는 수량만 지급한다. 공간이 없거나 이미 수집됐으면 원본을 바꾸지 않는다.</summary>
        public ResourceCost CollectResources(Wallet wallet)
        {
            if (wallet == null || Collected || Amount <= 0) return ResourceCost.Zero;
            ResourceCost requested = Id == ItemId.Wood ? new ResourceCost(Amount, 0) : new ResourceCost(0, Amount);
            ResourceCost gained = wallet.AddPartial(requested);
            if (gained.IsZero) return gained;
            Amount -= gained.Total;
            if (Amount == 0)
            {
                Collected = true; All.Remove(this); Destroy(gameObject);
            }
            return gained;
        }
    }
}
