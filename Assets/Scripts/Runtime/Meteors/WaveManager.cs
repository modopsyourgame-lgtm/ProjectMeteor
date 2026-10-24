using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 웨이브 타이머. 웨이브마다 "운석대" 중심 방향을 하나 정하고, 그 주변 원뿔 범위(beltHalfAngleDeg) 안에서 운석을 만든다.
    /// beltHalfAngleDeg = 180 이면 원뿔이 구 전체가 되어 완전 무작위 생성이 된다.
    /// </summary>
    public sealed class WaveManager : MonoBehaviour
    {
        struct Pending
        {
            public float Time;
            public MeteorSize Size;
            public Vector3 Direction;
        }

        GameConfig cfg;
        GameManager gm;
        System.Random rng;
        float elapsed;
        readonly List<Pending> pending = new List<Pending>();

        /// <summary>지금까지 시작한 웨이브 수</summary>
        public int WaveNumber { get; private set; }

        public float TimeToNextWave { get; private set; }

        /// <summary>가장 최근 웨이브의 운석대 중심 방향(월드 기준 단위 벡터)</summary>
        public Vector3 BeltCenter { get; private set; } = Vector3.up;

        public bool Running { get; set; } = true;

        public int PendingCount => pending.Count;

        public void Init(GameManager manager, System.Random random)
        {
            gm = manager;
            cfg = manager.Config;
            rng = random;
            TimeToNextWave = cfg.wave.firstWaveDelay;
        }

        void Update()
        {
            Tick(Time.deltaTime);
        }

        public void Tick(float dt)
        {
            if (!Running || cfg == null) return;
            elapsed += dt;
            FlushDue();

            TimeToNextWave -= dt;
            if (TimeToNextWave <= 0f)
            {
                StartWave();
                TimeToNextWave += cfg.wave.waveInterval;
            }
        }

        /// <summary>웨이브 하나를 시작한다. 운석 수·크기·방향·생성 시각을 정해 대기열에 넣는다.</summary>
        public void StartWave()
        {
            WaveNumber++;
            gm.Stats.WavesStarted++;
            BeltCenter = SphereMath.RandomUnitVector(rng);

            int count = cfg.wave.CountForWave(WaveNumber);
            for (int i = 0; i < count; i++)
            {
                pending.Add(new Pending
                {
                    Time = elapsed + (float)rng.NextDouble() * Mathf.Max(0f, cfg.wave.spawnSpreadSeconds),
                    Size = PickSize(WaveNumber),
                    Direction = MeteorBelt.SampleDirection(BeltCenter, cfg.wave.beltHalfAngleDeg, rng),
                });
            }
            FlushDue();
        }

        void FlushDue()
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (pending[i].Time > elapsed) continue;
                SpawnMeteor(pending[i].Size, pending[i].Direction);
                pending.RemoveAt(i);
            }
        }

        /// <summary>가중치 추첨으로 크기를 고른다. 아직 등장 웨이브가 안 된 크기는 제외.</summary>
        public MeteorSize PickSize(int wave)
        {
            float total = 0f;
            for (int i = 0; i < cfg.meteors.Length; i++)
            {
                if (cfg.meteors[i].firstWave <= wave) total += Mathf.Max(0f, cfg.meteors[i].spawnWeight);
            }
            if (total <= 0f) return MeteorSize.Small;

            float roll = (float)rng.NextDouble() * total;
            for (int i = 0; i < cfg.meteors.Length; i++)
            {
                if (cfg.meteors[i].firstWave > wave) continue;
                roll -= Mathf.Max(0f, cfg.meteors[i].spawnWeight);
                if (roll <= 0f) return (MeteorSize)i;
            }
            return MeteorSize.Small;
        }

        /// <summary>행성 중심에서 dir 방향, 지표 위 spawnAltitude 높이에 운석을 만든다.</summary>
        public Meteor SpawnMeteor(MeteorSize size, Vector3 direction)
        {
            Vector3 position = gm.Planet.Center + direction.normalized * (gm.Planet.Radius + cfg.wave.spawnAltitude);
            return SpawnMeteorAt(size, position);
        }

        public Meteor SpawnMeteorAt(MeteorSize size, Vector3 worldPosition)
        {
            GameObject prefab = gm.Catalog != null ? gm.Catalog.GetMeteorPrefab(size) : null;
            if (prefab == null)
            {
                Debug.LogWarning("PrefabCatalog.meteorPrefabs[" + (int)size + "] 가 비어 있어 운석을 만들지 못했습니다.");
                return null;
            }

            GameObject go = Instantiate(prefab, worldPosition, Random.rotation);
            go.name = prefab.name;
            var meteor = go.GetComponent<Meteor>();
            meteor.Init(size, gm);
            gm.Stats.MeteorsSpawned++;
            return meteor;
        }
    }
}
