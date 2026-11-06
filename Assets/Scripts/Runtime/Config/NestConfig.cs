using System;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>둥지 고리 하나 (7차 3단계): 본부에서 지표를 따라 distance(m) 떨어진 곳에 둥지 count 개.</summary>
    [Serializable]
    public sealed class NestRingConfig
    {
        public float distance = 1000f;
        public int count = 4;
        public NestRingConfig() { }
        public NestRingConfig(float distance, int count) { this.distance = distance; this.count = count; }
    }

    /// <summary>프리팹 외형. 위치와 도형 크기는 둥지 점유 반경에 대한 비율이다.</summary>
    [Serializable]
    public sealed class NestAppearanceConfig
    {
        public Color moundColor = new Color(.17f, .065f, .26f);
        public Color entranceColor = new Color(.025f, .012f, .035f);
        public float baseHeight = .45f, moundHeight = .8f, crownHeight = 1.13f;
        public Vector3 baseScale = new Vector3(1.95f, .9f, 1.95f);
        public Vector3 moundScale = new Vector3(1.5f, .78f, 1.5f);
        public Vector3 crownScale = new Vector3(.9f, .68f, .9f);
        public Vector3 entrancePosition = new Vector3(0, .33f, .9f);
        public Vector3 entranceScale = new Vector3(.60f, .60f, .18f);
    }

    [Serializable]
    public sealed class NestConfig
    {
        public int seed = 20261031, count = 317, oreReward = 30, placementAttempts = 4096;
        public float minHeadquartersDistance = 1200f, minSpacing = 500f, hitPoints = 300f, footprintRadius = 3f;
        [Tooltip("플레이어 또는 탑승 우주선에서 둥지 바닥 중심까지의 직선 발견 거리(m)")] [Min(0)] public float discoveryRange = 200f;
        public float spawnRing = 6f, firstSpawnDelay = 1f, stageSeconds = 150f;   // 11차 2단계: 8차 180
        public float[] spawnIntervals = { 150f, 150f, 150f, 150f };   // 11차 2단계: 8차 180 x4
        // Per nest, per deadline. A first-stage global budget of two therefore uses two approaches.
        public int[] groupSizes = { 1, 2, 2, 2, 2, 3, 3, 3, 4, 4, 4 };   // 11차 2단계: 8차 { 1, 2, 2, 2 }
        public int[] populationCaps = { 2, 5, 9, 14, 18, 22, 26, 30, 34, 38, 42 };   // 11차 2단계: 8차 { 2, 6, 12, 20 }
        public int spawnAttempts = 32;
        public NestAppearanceConfig appearance = new NestAppearanceConfig();

        // ── 7차 3단계: 거리 고리 배치 ────────────────────────────────────────────────
        // 둥지를 본부 기준 거리 고리로 의도적으로 놓는다 (6차까지는 구 전체에 해시로 흩뿌려 317개를 만들었고, '첫 무리 3~5분'은 StableId 316이 HQ에서 1215m에 떨어진 배치 우연이었다).
        // 첫 무리 도착 ≈ (고리 거리 - 50) / nav.groundSpeed + firstSpawnDelay 초: 가까운 고리(첫 고리)는 4m/s 에서 첫 무리가 3~5분(180~300초)에 닿는 거리이고, 바깥 고리는 이후 무리다.
        // rings 가 비어 있으면 예전의 흩뿌림 배치(count · minHeadquartersDistance · placementAttempts)를 그대로 쓴다 (옛 값을 고정한 시험 fixture 용).
        // 고리 안의 위치는 seed 와 (고리, 순번, 시도)의 해시로만 정한다: 같은 설정이면 언제나 같은 배치다. minSpacing · footprintRadius 는 고리 배치에도 적용한다.
        [Tooltip("고리 목록. 가까운 고리부터 적는다 (StableId 는 고리 순서대로). 비우면 예전 흩뿌림 배치")]
        public NestRingConfig[] rings = DefaultRings();
        [Tooltip("고리 안에서 둥지를 결정적으로 흩뜨리는 폭: 거리 ±(m)")] public float ringDistanceJitter = 40f;
        [Tooltip("고리 안에서 둥지를 결정적으로 흩뜨리는 폭: 방위 ±(도)")] public float ringBearingJitterDegrees = 8f;
        // 기본 270도의 근거 (7차 3단계, 기본 세계 = 시드 0): 채집 봇은 가만히 채집해서 쫓아오는 첫 무리에 막히면 첫 도착(HQ50)이 10분 넘게 밀린다. 회전 8개(0·45·...·315도)를 무방어 탐침으로 보면 시드 0은 135·180·225·270도에서,
        // 시드 1은 135~315도에서 막히지 않았다. 방어 흐름(기본 방어 · 포탑 1기)까지 실제 세 방식으로 보면 기본 세계에서 135 · 180 · 225도는 첫 무리가 봇에게 막혀 기준(180~300초)을 벗어났고 270도만 세 방식이 모두 통과했다.
        // 시드마다 막히는 방향이 달라서(10시드 탐침: 회전 0도 7/10, 200도 5/10 통과) 이 값은 '기본 세계에서 세 방식이 통과하는 값'일 뿐 모든 세계의 보장이 아니다 - 보고서의 5시드 분포를 볼 것.
        [Tooltip("모든 고리를 함께 돌리는 각도(도). 고리마다의 시작 방위는 씨앗 해시로 정해지고 이 값이 더해진다 - 첫 무리의 접근 방향을 플레이어의 채집 경로 밖으로 옮기는 손잡이다 (7차 3단계)")] public float ringRotationDegrees = 270f;

        /// <summary>
        /// 기본 고리 5개, 둥지 40개. 첫 고리 1050m x 7이 처음 네 번의 생성 주기(무리 1 · 2 · 3 · 4개, 주기 180초)의 가까운 둥지를 모두 맡는다(일곱 번째 둥지까지).
        /// 한 주기에서 가장 먼저 닿는 무리는 가장 가까운 둥지의 것이고 도착 = 주기 시작 + (거리 - 50) / 4 + 1 초다: 첫 무리 약 241~253초 = 3~5분(180~300초)의 가운데(앞뒤 여유 50초 이상).
        /// 같은 고리라서 주기 사이 간격은 180 ± 20초이다 (난이도 기준: 무리 사이 2~4분 = 120~240초). 한 고리 안은 방위를 360/개수 로 고르게 나누므로(±8도 흔들림) 둥지 사이가 minSpacing 500m 를 넘고,
        /// 고리 사이는 500m 넘게 떨어져(흔들림 ±40m 포함) 서로 간격 검사에 걸리지 않는다 - 촘촘한 고리 여러 개로 나누면 간격 때문에 자리가 모자란다(모의 실험: 40개 중 1~2개가 빠졌다).
        /// 실제 도착은 이 식보다 빠를 수 없고 늦기만 한다: 접근로 근처에서 채집하는 플레이어를 둥지 무리가 쫓아가면(감지 반경 180m) 수 분 늦어진다. 7차 3단계 실측(채집 봇, 시드 10개):
        /// 약 3분의 1이 그렇게 쫓겨 첫 무리가 10분 넘게 플레이어를 공격했다 - 고리 거리를 900m 로 당겨도 같았다. 그래서 첫 도착이 기준을 벗어나는 것은 배치가 아니라 쫓김 때문이다(ringRotationDegrees 로 접근 방향을 옮길 수 있다).
        /// 바깥 고리 4개(1650 · 2400 · 3400 · 4600m)는 개체 상한이 오르거나 방어가 죽여 빈 자리가 생긴 뒤 순서대로 쓰이는 뒤쪽 무리의 둥지다 (도착까지 7~19분).
        /// </summary>
        public static NestRingConfig[] DefaultRings() => new[]
        {
            new NestRingConfig(1050f, 7), new NestRingConfig(1650f, 8), new NestRingConfig(2400f, 10),
            new NestRingConfig(3400f, 8), new NestRingConfig(4600f, 7),
        };
    }
}
