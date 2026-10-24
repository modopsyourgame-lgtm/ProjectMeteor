using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 파편(자원). 격추된 자리에서 행성 중심 방향 중력으로 떨어져 지표에 놓이고, E키로 줍는다.
    /// 떨어지는 동안에도 행성의 자전을 따라 돌아서, 격추 지점 바로 아래 지표에 떨어진다.
    /// </summary>
    public sealed class Debris : MonoBehaviour
    {
        public static readonly List<Debris> All = new List<Debris>();

        Planet planet;
        FxConfig fx;
        float fallSpeed;
        Vector3 spinAxis = Vector3.up;

        public int Amount { get; private set; }
        public bool Landed { get; private set; }
        public bool Collected { get; private set; }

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
            planet = gm.Planet;
            fx = gm.Config.fx;
            spinAxis = Random.onUnitSphere;
            planet.Rotated += OnPlanetRotated;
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
            if (planet != null) planet.Rotated -= OnPlanetRotated;
        }

        void OnPlanetRotated(Quaternion q)
        {
            if (Landed) return; // 착지 후에는 행성의 자식이라 자동으로 같이 돈다.
            Vector3 c = planet.Center;
            transform.position = c + q * (transform.position - c);
        }

        void Update()
        {
            Fall(Time.deltaTime);
            if (fx != null) transform.Rotate(spinAxis, fx.debrisSpinDeg * Time.deltaTime, Space.World);
        }

        /// <summary>중력으로 낙하. 지표에 닿으면 행성의 자식으로 붙어 자전과 함께 돈다.</summary>
        public void Fall(float dt)
        {
            if (Landed || planet == null) return;

            Vector3 up = planet.UpAt(transform.position);
            float restRadius = planet.Radius + fx.debrisRestHeight;
            float radius = (transform.position - planet.Center).magnitude;

            fallSpeed += planet.Gravity * dt;
            radius -= fallSpeed * dt;
            if (radius <= restRadius)
            {
                radius = restRadius;
                Landed = true;
                transform.SetParent(planet.transform, true);
            }
            transform.position = planet.Center + up * radius;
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
