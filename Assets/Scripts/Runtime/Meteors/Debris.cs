using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 파편(자원). 격추된 자리에서 가장 가까운 천체의 중심 방향 중력으로 떨어져 지표에 놓이고, E키로 줍는다.
    /// 떨어지는 동안에도 그 천체의 움직임(자전/공전)을 따라 움직여서, 격추 지점 바로 아래 지표에 떨어진다.
    /// </summary>
    public sealed class Debris : MonoBehaviour
    {
        public static readonly List<Debris> All = new List<Debris>();

        CelestialBody body;
        FxConfig fx;
        float fallSpeed;
        Vector3 spinAxis = Vector3.up;

        public int Amount { get; private set; }
        public bool Landed { get; private set; }
        public bool Collected { get; private set; }

        /// <summary>이 파편이 떨어지는(착지하는) 천체</summary>
        public CelestialBody Body => body;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();

        public static Debris Spawn(Vector3 position, int amount)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.Catalog == null || gm.Catalog.debrisPrefab == null || amount <= 0) return null;

            GameObject go = Instantiate(gm.Catalog.debrisPrefab, position, Random.rotation);
            var d = go.GetComponent<Debris>();
            d.Init(amount, gm);
            return d;
        }

        void Init(int amount, GameManager gm)
        {
            Amount = amount;
            body = CelestialBody.Nearest(transform.position);
            if (body == null) body = gm.Planet;
            fx = gm.Config.fx;
            spinAxis = Random.onUnitSphere;
            if (body != null) body.Moved += OnBodyMoved;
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
            if (Landed) return; // 착지 후에는 천체의 자식이라 자동으로 같이 움직인다.
            transform.position = delta.MultiplyPoint3x4(transform.position);
        }

        void Update()
        {
            Fall(Time.deltaTime);
            if (fx != null) transform.Rotate(spinAxis, fx.debrisSpinDeg * Time.deltaTime, Space.World);
        }

        /// <summary>중력으로 낙하. 지표에 닿으면 천체의 자식으로 붙어 천체와 함께 움직인다.</summary>
        public void Fall(float dt)
        {
            if (Landed || body == null) return;

            Vector3 up = body.UpAt(transform.position);
            float restRadius = body.Radius + fx.debrisRestHeight;
            float radius = (transform.position - body.Center).magnitude;

            fallSpeed += body.Gravity * dt;
            radius -= fallSpeed * dt;
            if (radius <= restRadius)
            {
                radius = restRadius;
                Landed = true;
                body.Moved -= OnBodyMoved;
                transform.SetParent(body.transform, true);
            }
            transform.position = body.Center + up * radius;
        }

        /// <summary>줍기. 자원을 지갑에 넣고 사라진다.</summary>
        public int Collect(Wallet wallet)
        {
            if (Collected) return 0;
            Collected = true;
            All.Remove(this);
            wallet.Add(Amount);
            Destroy(gameObject);
            return Amount;
        }
    }
}
