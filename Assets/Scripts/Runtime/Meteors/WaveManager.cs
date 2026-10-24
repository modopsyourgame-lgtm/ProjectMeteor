using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 웨이브 타이머. 웨이브마다 "운석대" 중심을 현재 낙하 허용 구역(DropZone) 안에서 하나 정하고, 운석마다 그 주변 원뿔(beltHalfAngleDeg) 안에서
    /// 충돌 목표를 뽑는다 (구역 밖이면 다시 뽑음). beltHalfAngleDeg = 180 이면 원뿔이 구 전체가 되어 구역 전체에서 균일하게 뽑는다.
    /// 운석대와 충돌 목표는 모두 '행성 로컬' 방향(행성 표면에 고정된 점)이다. 운석은 월드에서 행성 중심으로 곧게 떨어지고 그동안 행성이 자전하므로,
    /// 실제로 만드는 순간(spawnSpreadSeconds 만큼 늦어질 수 있다) 낙하 시간 동안의 자전만큼 미리 돌린 월드 방향에서 생성한다 (DropZoneMath.SpawnDirection).
    /// </summary>
    public sealed class WaveManager : MonoBehaviour
    {
        struct Pending
        {
            public float Time;
            public MeteorSize Size;
            public Vector3 LocalTarget; // 충돌 목표 방향 (행성 로컬). 월드 생성 방향은 실제 생성 시각에 계산한다.
        }

        GameConfig cfg;
        GameManager gm;
        System.Random rng;
        float elapsed;
        readonly List<Pending> pending = new List<Pending>();

        /// <summary>지금까지 시작한 웨이브 수</summary>
        public int WaveNumber { get; private set; }

        public float TimeToNextWave { get; private set; }

        /// <summary>가장 최근 웨이브의 운석대 중심 방향 (행성 로컬 단위 벡터, 낙하 허용 구역 안)</summary>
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

        /// <summary>웨이브 하나를 시작한다. 운석 수·크기·충돌 목표(행성 로컬)·생성 시각을 정해 대기열에 넣는다.</summary>
        public void StartWave()
        {
            WaveNumber++;
            gm.Stats.WavesStarted++;

            // 구역은 웨이브 시작 시각 기준이다. 구역은 시간이 갈수록 커지기만 하므로(고정된 중심 둘레) 낙하가 끝날 때도 목표는 구역 안이다.
            DropZone zone = gm.DropZone;
            double now = gm.PlayTime;
            BeltCenter = zone.SampleBeltCenter(now, rng);

            int count = cfg.wave.CountForWave(WaveNumber);
            for (int i = 0; i < count; i++)
            {
                pending.Add(new Pending
                {
                    Time = elapsed + (float)rng.NextDouble() * Mathf.Max(0f, cfg.wave.spawnSpreadSeconds),
                    Size = PickSize(WaveNumber),
                    LocalTarget = zone.SampleTarget(BeltCenter, cfg.wave.beltHalfAngleDeg, now, rng),
                });
            }
            FlushDue();
        }

        void FlushDue()
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (pending[i].Time > elapsed) continue;
                SpawnMeteorToTarget(pending[i].Size, pending[i].LocalTarget);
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

        /// <summary>
        /// 행성 로컬 방향 localTarget 에 떨어지도록 운석을 만든다. 지금(생성 순간)의 행성 자전 각도에 낙하 시간 동안의 자전(자전 속도 x 낙하 시간)을 더한 회전으로
        /// 목표를 돌린 월드 방향, 지표 위 spawnAltitude 높이에서 생성한다. 자전 속도가 0 이면 보정은 없다.
        /// </summary>
        public Meteor SpawnMeteorToTarget(MeteorSize size, Vector3 localTarget)
        {
            Planet planet = gm.Planet;
            MeteorConfig ms = cfg.GetMeteor(size);
            float fallSeconds = DropZoneMath.FallSeconds(cfg.wave.spawnAltitude, ms.visualRadius, ms.fallSpeed);
            float spinRate = planet.IsDead ? 0f : planet.RotationSpeedDeg; // 죽은 행성은 더 돌지 않는다
            Vector3 worldDirection = DropZoneMath.SpawnDirection(localTarget, planet.Axis, planet.SpinDegrees, spinRate, fallSeconds);
            Meteor meteor = SpawnMeteor(size, worldDirection);
            if (meteor != null) meteor.SetPredictedImpact(localTarget);
            return meteor;
        }

        /// <summary>행성 중심에서 dir(월드) 방향, 지표 위 spawnAltitude 높이에 운석을 만든다. 자전 보정은 하지 않는다 (보정은 SpawnMeteorToTarget).</summary>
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
