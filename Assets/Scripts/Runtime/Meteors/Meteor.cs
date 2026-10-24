using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 낙하하는 운석. 행성 중심을 향해 일직선으로 떨어지고, 체력이 0이 되면 격추되어 파편을 떨어뜨리며,
    /// 지표에 닿으면 크기별 피해 반경 안의 시설을 부수고 행성 생명력을 깎는다.
    /// </summary>
    public sealed class Meteor : MonoBehaviour, IDamageable
    {
        /// <summary>떠 있는 모든 운석. 포탑의 표적 탐색이 이 목록을 쓴다.</summary>
        public static readonly List<Meteor> Active = new List<Meteor>();

        Planet planet;
        GameConfig config;
        Vector3 spinAxis = Vector3.up;

        public MeteorSize Size { get; private set; }
        public MeteorConfig Settings { get; private set; }
        public float Health { get; private set; }
        public bool IsAlive { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Active.Clear();

        public void Init(MeteorSize size, GameManager gm)
        {
            Size = size;
            config = gm.Config;
            Settings = config.GetMeteor(size);
            planet = gm.Planet;
            Health = Settings.health;
            IsAlive = true;
            transform.localScale = Vector3.one * (Settings.visualRadius * 2f);
            spinAxis = Random.onUnitSphere;
            if (!Active.Contains(this)) Active.Add(this);
        }

        void OnEnable()
        {
            if (IsAlive && !Active.Contains(this)) Active.Add(this);
        }

        void OnDisable()
        {
            Active.Remove(this);
        }

        void Update()
        {
            Advance(Time.deltaTime);
        }

        /// <summary>낙하 진행. 지표에 닿는 순간 충돌 처리까지 한다.</summary>
        public void Advance(float dt)
        {
            if (!IsAlive || planet == null) return;

            Vector3 toCenter = planet.Center - transform.position;
            float dist = toCenter.magnitude;
            float contact = planet.Radius + Settings.visualRadius; // 구체가 지표에 닿는 거리
            float step = Settings.fallSpeed * dt;

            if (dist - step <= contact)
            {
                Impact();
                return;
            }

            transform.position += toCenter / dist * step;
            transform.Rotate(spinAxis, config.fx.meteorSpinDeg * dt, Space.World);
        }

        public void TakeDamage(float amount)
        {
            if (!IsAlive || amount <= 0f) return;
            Health -= amount;
            if (Health <= 0f) ShootDown();
        }

        /// <summary>격추: 그 자리 아래 지표로 파편을 떨어뜨린다.</summary>
        void ShootDown()
        {
            IsAlive = false;
            Active.Remove(this);

            GameManager gm = GameManager.Instance;
            if (gm != null) gm.Stats.MeteorsShotDown++;
            Fx.Spark(transform.position);
            Debris.Spawn(transform.position, Settings.debrisAmount);
            Destroy(gameObject);
        }

        /// <summary>지표 충돌: 피해 반경 안 시설 파괴 + 행성 생명력 감소.</summary>
        public void Impact()
        {
            if (!IsAlive) return;
            IsAlive = false;
            Active.Remove(this);

            Vector3 point = planet.SurfacePointBelow(transform.position);
            Fx.Impact(point, Settings.damageRadius);
            ImpactResolver.Resolve(planet, point, Settings.damageRadius, Settings.planetDamage);

            GameManager gm = GameManager.Instance;
            if (gm != null) gm.Stats.MeteorImpacts++;
            Destroy(gameObject);
        }
    }
}
