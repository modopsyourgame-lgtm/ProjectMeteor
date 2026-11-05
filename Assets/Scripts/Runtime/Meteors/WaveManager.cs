using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 운석 이벤트 타이머. 이벤트마다 "운석대" 중심을 현재 낙하 허용 구역(DropZone) 안에서 하나 정하고, 운석마다 그 주변 원뿔(beltHalfAngleDeg) 안에서
    /// 충돌 목표를 뽑는다 (구역 밖이면 다시 뽑음). beltHalfAngleDeg = 180 이면 원뿔이 구 전체가 되어 구역 전체에서 균일하게 뽑는다.
    /// 운석대와 충돌 목표는 모두 '행성 로컬' 방향(행성 표면에 고정된 점)이다. 운석은 월드에서 행성 중심으로 곧게 떨어지고 그동안 행성이 자전하므로,
    /// 실제로 만드는 순간(spawnSpreadSeconds 만큼 늦어질 수 있다) 낙하 시간 동안의 자전만큼 미리 돌린 월드 방향에서 생성한다 (DropZoneMath.SpawnDirection).
    /// </summary>
    public sealed class WaveManager : MonoBehaviour
    {
        struct Pending
        {
            public double Time;
            public MeteorSize Size;
            public Vector3 LocalTarget; // 충돌 목표 방향 (행성 로컬). 월드 생성 방향은 실제 생성 시각에 계산한다.
        }

        GameConfig cfg;
        GameManager gm;
        System.Random rng;
        // 5차 1단계: float 누적은 30분(1800초)쯤 되면 한 칸이 1.2e-4 초가 되고 1/60 초를 더할 때마다 한쪽으로 치우쳐 PlayTime(double)과 어긋난다. double 로 누적한다.
        double elapsed;
        double nextDeadline;
        readonly List<Pending> pending = new List<Pending>();

        /// <summary>지금까지 시작한 운석 이벤트 수. 기존 공개 이름은 보존한다.</summary>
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
            nextDeadline = elapsed + cfg.wave.PickDelay(rng, true);
            TimeToNextWave = (float)System.Math.Max(0.0, nextDeadline - elapsed);
        }

        void Update()
        {
            if (SimulationLoop.IsDriving) return; // 5차 1단계: 시간 배속 중에는 SimulationLoop 가 하위 스텝마다 Tick 을 부른다
            Tick(Time.deltaTime);
        }

        /// <summary>
        /// 대기 중(웨이브가 정했지만 아직 생성되지 않은) 운석 중 가장 먼저 지표에 닿을 것의 남은 시간 (초) = (생성까지 남은 시간) + 낙하 시간.
        /// 대기 중인 운석이 없으면 +무한대. HUD 의 "운석 착탄까지" 가 이미 떨어지는 운석과 함께 최솟값을 고른다 (생성 흩어짐 12초 동안에는 대기 중인 소형이 떨어지는 중형 · 대형보다 먼저 닿을 수 있다).
        /// </summary>
        public float EarliestPendingImpactSeconds
        {
            get
            {
                if (cfg == null || pending.Count == 0) return float.PositiveInfinity;
                float best = float.PositiveInfinity;
                for (int i = 0; i < pending.Count; i++)
                {
                    MeteorConfig ms = cfg.GetMeteor(pending[i].Size);
                    if (!(ms.fallSpeed > 0f)) continue; // 떨어지지 않는 운석(낙하 속도 0 · NaN)은 착탄 시간이 없다 - 살아 있는 운석 경로(Meteor.SecondsToImpact 가 +무한대)와 같게
                    float untilSpawn = (float)System.Math.Max(0.0, pending[i].Time - elapsed);
                    float seconds = untilSpawn + DropZoneMath.FallSeconds(cfg.wave.spawnAltitude, ms.visualRadius, ms.fallSpeed);
                    if (seconds < best) best = seconds;
                }
                return best;
            }
        }

        /// <summary>
        /// 다음 웨이브의 첫 운석이 지표에 닿을 시간의 예상 (초) = (다음 웨이브까지 남은 시간) + (다음 웨이브에 나올 수 있는 크기 중 가장 빨리 떨어지는 크기의 낙하 시간).
        /// 크기와 생성 시각은 웨이브가 시작될 때 뽑으므로 실제 값은 이 예상보다 같거나 늦다 (하한). 웨이브가 멈춰 있거나 설정이 없으면 +무한대.
        /// </summary>
        public float NextWaveImpactEstimateSeconds
        {
            get
            {
                if (!Running || cfg == null) return float.PositiveInfinity;
                double untilEvent = System.Math.Max(0.0, nextDeadline - elapsed);
                double eventGameTime = gm.PlayTime + untilEvent;
                float fastest = float.PositiveInfinity;
                bool anyEligible = false;
                for (int i = 0; i < cfg.meteors.Length; i++)
                {
                    MeteorConfig meteor = cfg.meteors[i];
                    if (!(PositiveEventWeight(meteor, eventGameTime) > 0.0)) continue;
                    anyEligible = true;
                    if (!(meteor.fallSpeed > 0f)) continue;
                    float fall = DropZoneMath.FallSeconds(cfg.wave.spawnAltitude, meteor.visualRadius, meteor.fallSpeed);
                    if (fall < fastest) fastest = fall;
                }
                if (!anyEligible)
                {
                    // PickSize also chooses Small only when every size has zero effective weight.
                    MeteorConfig small = cfg.GetMeteor(MeteorSize.Small);
                    fastest = DropZoneMath.FallSeconds(cfg.wave.spawnAltitude, small.visualRadius, small.fallSpeed);
                }
                return (float)untilEvent + fastest;
            }
        }

        public void Tick(float dt)
        {
            if (!Running || cfg == null || dt < 0f || float.IsNaN(dt) || float.IsInfinity(dt)) return;
            double elapsedEnd = elapsed + (double)dt;
            elapsed = elapsedEnd;
            FlushDue();

            while (nextDeadline <= elapsedEnd)
            {
                double eventElapsedDeadline = nextDeadline;
                double eventGameTime = gm.PlayTime - (elapsedEnd - eventElapsedDeadline);
                StartWaveAt(eventGameTime, eventElapsedDeadline);
                // A positive saved interval can still round back to the same double deadline.
                double interval = cfg.wave.PickDelay(rng, false);
                double next = eventElapsedDeadline + interval;
                if (!(next > eventElapsedDeadline) || !(elapsedEnd + interval > elapsedEnd))
                    next = eventElapsedDeadline + WaveConfig.DefaultEventMinimumSeconds;
                nextDeadline = next > eventElapsedDeadline ? next : double.PositiveInfinity;
            }
            TimeToNextWave = (float)System.Math.Max(0.0, nextDeadline - elapsed);
        }

        /// <summary>현재 게임 시각에 이벤트 하나를 수동 시작한다. 자동 타이머의 기한은 바꾸지 않는다.</summary>
        public void StartWave()
        {
            StartWaveAt(gm.PlayTime, elapsed);
        }

        /// <summary>자동/수동 이벤트가 같은 개수·크기·구역·생성 대기 경로를 사용한다.</summary>
        void StartWaveAt(double eventGameTime, double eventElapsedDeadline)
        {
            WaveNumber++;
            gm.Stats.WavesStarted++;

            DropZone zone = gm.DropZone;
            BeltCenter = zone.SampleBeltCenter(eventGameTime, rng);
            int count = cfg.wave.CountForEvent(rng, WaveNumber);
            for (int i = 0; i < count; i++)
            {
                pending.Add(new Pending
                {
                    Time = eventElapsedDeadline + (double)((float)rng.NextDouble() * Mathf.Max(0f, cfg.wave.spawnSpreadSeconds)),
                    Size = PickSize(eventGameTime),
                    LocalTarget = zone.SampleTarget(BeltCenter, cfg.wave.beltHalfAngleDeg, eventGameTime, rng),
                });
            }
            // Late events spawn at the present celestial pose through the existing compensation path.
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

        double PositiveEventWeight(MeteorConfig meteor, double gameSeconds)
        {
            double weight = meteor.EventWeight(gameSeconds, cfg.wave.sizeWeightRampSeconds);
            return weight > 0.0 && !double.IsInfinity(weight) && !double.IsNaN(weight) ? weight : 0.0;
        }

        /// <summary>이벤트가 시작하는 논리 게임 시각의 유효 가중치로 크기를 추첨한다.</summary>
        public MeteorSize PickSize(double gameSeconds)
        {
            double total = 0.0;
            for (int i = 0; i < cfg.meteors.Length; i++) total += PositiveEventWeight(cfg.meteors[i], gameSeconds);
            if (!(total > 0.0)) return MeteorSize.Small;

            double roll = rng.NextDouble() * total;
            MeteorSize lastEligible = MeteorSize.Small;
            for (int i = 0; i < cfg.meteors.Length; i++)
            {
                double weight = PositiveEventWeight(cfg.meteors[i], gameSeconds);
                if (!(weight > 0.0)) continue;
                lastEligible = (MeteorSize)i;
                if (roll < weight) return lastEligible;
                roll -= weight;
            }
            return lastEligible;
        }

        /// <summary>
        /// 행성 로컬 방향 localTarget 에 떨어지도록 운석을 만든다. 지금(생성 순간)의 행성 자전 각도에 낙하 시간 동안의 자전(자전 속도 x 낙하 시간)을 더한 회전으로
        /// 목표를 돌린 월드 방향, 지표 위 spawnAltitude 높이에서 생성한다. 자전 속도가 0 이면 보정은 없다.
        /// </summary>
        public Meteor SpawnMeteorToTarget(MeteorSize size, Vector3 localTarget)
            => SpawnMeteorToTarget(size, localTarget, null, cfg.wave.spawnAltitude);

        /// <summary>
        /// 위와 같되 이 운석 하나만 custom 설정(샌드박스가 지름 · 체력 · 낙하 속도를 바꾼 복제본)을 쓰고 생성 고도를 altitude(m, 지표 위)로 한다.
        /// custom 이 null 이고 altitude 가 wave.spawnAltitude 면 위 동작과 완전히 같다.
        /// </summary>
        public Meteor SpawnMeteorToTarget(MeteorSize size, Vector3 localTarget, MeteorConfig custom, float altitude)
        {
            Planet planet = gm.Planet;
            MeteorConfig ms = custom ?? cfg.GetMeteor(size);
            float fallSeconds = DropZoneMath.FallSeconds(altitude, ms.visualRadius, ms.fallSpeed);
            float spinRate = planet.IsDead ? 0f : planet.RotationSpeedDeg; // 죽은 행성은 더 돌지 않는다
            Vector3 worldDirection = DropZoneMath.SpawnDirection(localTarget, planet.Axis, planet.SpinDegrees, spinRate, fallSeconds);
            Meteor meteor = SpawnMeteorAt(size, planet.Center + worldDirection.normalized * (planet.Radius + altitude), custom);
            if (meteor != null) meteor.SetPredictedImpact(localTarget);
            return meteor;
        }

        /// <summary>행성 중심에서 dir(월드) 방향, 지표 위 spawnAltitude 높이에 운석을 만든다. 자전 보정은 하지 않는다 (보정은 SpawnMeteorToTarget).</summary>
        public Meteor SpawnMeteor(MeteorSize size, Vector3 direction)
        {
            Vector3 position = gm.Planet.Center + direction.normalized * (gm.Planet.Radius + cfg.wave.spawnAltitude);
            return SpawnMeteorAt(size, position);
        }

        public Meteor SpawnMeteorAt(MeteorSize size, Vector3 worldPosition) => SpawnMeteorAt(size, worldPosition, null);

        /// <summary>위와 같되 custom 이 있으면 이 운석 하나만 그 설정을 쓴다 (샌드박스 소환).</summary>
        public Meteor SpawnMeteorAt(MeteorSize size, Vector3 worldPosition, MeteorConfig custom)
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
            meteor.Init(size, gm, custom);
            gm.Stats.MeteorsSpawned++;
            return meteor;
        }
    }
}
