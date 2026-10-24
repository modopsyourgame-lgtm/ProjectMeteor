using System;
using UnityEngine;

namespace ProjectMeteor
{
    public enum MeteorSize { Small = 0, Medium = 1, Large = 2 }

    /// <summary>
    /// 게임 수치를 전부 모아 둔 단일 설정 파일.
    /// 밸런스는 이 에셋의 인스펙터에서만 조정한다. (모델/머티리얼 참조는 PrefabCatalog)
    /// </summary>
    [CreateAssetMenu(fileName = "GameConfig", menuName = "ProjectMeteor/Game Config")]
    public class GameConfig : ScriptableObject
    {
        public PlanetConfig planet = new PlanetConfig();
        public PlayerConfig player = new PlayerConfig();
        public PistolConfig pistol = new PistolConfig();
        public WaveConfig wave = new WaveConfig();
        [Tooltip("인덱스 = MeteorSize (0 소, 1 중, 2 대)")]
        public MeteorConfig[] meteors = MeteorConfig.CreateDefaults();
        public EnergyConfig energy = new EnergyConfig();
        public TurretConfig turret = new TurretConfig();
        public BuildConfig build = new BuildConfig();
        public EconomyConfig economy = new EconomyConfig();
        public FxConfig fx = new FxConfig();

        public MeteorConfig GetMeteor(MeteorSize size) => meteors[(int)size];

        public static GameConfig CreateDefault() => CreateInstance<GameConfig>();
    }

    [Serializable]
    public class PlanetConfig
    {
        [Tooltip("행성 반지름 (m)")] [Min(1f)] public float radius = 150f;
        [Tooltip("행성 중심 방향 중력 가속도 (m/s²). 플레이어/파편에 적용")] public float gravity = 22f;
        [Tooltip("자전 속도 (도/초). 0이면 정지")] public float rotationSpeedDeg = 0.8f;
        [Tooltip("자전축 기울기 (도)")] public float axisTiltDeg = 23.5f;
        [Tooltip("행성 최대 생명력. 0이 되면 게임오버")] [Min(1f)] public float maxLife = 1000f;
        [Tooltip("플레이어 시작점이 자전축의 극에서 최소한 이만큼(도) 떨어지게 한다. 극 근처는 격자선이 한 점으로 모인다")]
        [Range(0f, 80f)] public float spawnPoleClearanceDeg = 25f;
    }

    [Serializable]
    public class PlayerConfig
    {
        [Min(0.5f)] public float height = 1.8f;
        [Min(0.1f)] public float radius = 0.4f;
        [Tooltip("발 기준 눈 높이 (m)")] public float eyeHeight = 1.65f;
        [Tooltip("걷기 속도 (m/s)")] public float moveSpeed = 8f;
        [Tooltip("지상 가속도 (m/s²)")] public float groundAcceleration = 60f;
        [Tooltip("공중 가속도 (m/s²)")] public float airAcceleration = 12f;
        [Tooltip("점프 높이 (m)")] public float jumpHeight = 2f;
        [Tooltip("마우스 감도 (도/픽셀)")] public float mouseSensitivity = 0.1f;
        [Tooltip("상하 시점 한계 (도)")] [Range(10f, 89f)] public float pitchLimit = 85f;
        public float firstPersonFov = 80f;
        public float thirdPersonFov = 70f;
        [Tooltip("3인칭 카메라 거리 (m)")] public float thirdPersonDistance = 5.5f;
        [Tooltip("3인칭 카메라가 눈 위치보다 올라가는 높이 (m)")] public float thirdPersonHeight = 0.5f;
        [Tooltip("3인칭 카메라 오른쪽 어깨 오프셋 (m)")] public float thirdPersonShoulder = 0.6f;
        [Tooltip("1인칭/3인칭 전환 보간 시간 (초)")] public float cameraBlendSeconds = 0.2f;
        [Tooltip("3인칭 카메라 충돌 반경 (m)")] public float cameraCollisionRadius = 0.25f;
        [Tooltip("조준한 건물을 선택(U/전선)할 수 있는 최대 거리 (m)")] public float interactRange = 14f;
        [Tooltip("E키로 파편을 줍는 반경 (m)")] public float pickupRadius = 5f;
    }

    [Serializable]
    public class PistolConfig
    {
        [Tooltip("발당 피해")] public float damage = 10f;
        [Tooltip("초당 발사 수")] [Min(0.1f)] public float fireRate = 5f;
        [Tooltip("히트스캔 최대 사거리 (m)")] public float range = 400f;
    }

    [Serializable]
    public class WaveConfig
    {
        [Tooltip("게임 시작 후 첫 웨이브까지 (초)")] public float firstWaveDelay = 25f;
        [Tooltip("웨이브 간격 (초)")] [Min(1f)] public float waveInterval = 40f;
        [Tooltip("1웨이브 운석 수")] public int baseMeteorCount = 3;
        [Tooltip("웨이브마다 늘어나는 운석 수")] public int meteorCountGrowth = 1;
        public int maxMeteorCount = 24;
        [Tooltip("한 웨이브의 운석이 이 시간(초) 안에 흩어져 생성됨")] public float spawnSpreadSeconds = 12f;
        [Tooltip("운석대 반각 (도). 웨이브마다 정한 중심 방향에서 이 각도 안에서만 생성. 180 = 완전 무작위(운석대 없음)")]
        [Range(0f, 180f)] public float beltHalfAngleDeg = 25f;
        [Tooltip("운석 생성 고도: 지표 위 몇 m에서 시작하는지")] public float spawnAltitude = 200f;
        [Tooltip("0이면 매번 다른 시드, 0이 아니면 같은 웨이브 재현")] public int randomSeed = 0;

        public int CountForWave(int wave)
        {
            int n = baseMeteorCount + meteorCountGrowth * Mathf.Max(0, wave - 1);
            return Mathf.Clamp(n, 1, Mathf.Max(1, maxMeteorCount));
        }
    }

    [Serializable]
    public class MeteorConfig
    {
        public string label = "Small";
        [Tooltip("체력")] public float health = 25f;
        [Tooltip("지표 충돌 시 시설을 파괴하는 반경 (지표를 따라 잰 m)")] public float damageRadius = 8f;
        [Tooltip("낙하 속도 (m/s)")] public float fallSpeed = 45f;
        [Tooltip("지표 충돌 시 행성 생명력 감소량")] public float planetDamage = 25f;
        [Tooltip("운석 구체 반지름 (m)")] public float visualRadius = 1.2f;
        [Tooltip("격추 시 떨어뜨리는 파편(자원) 수량")] public int debrisAmount = 15;
        [Tooltip("웨이브에서 이 크기가 선택될 상대 가중치")] public float spawnWeight = 6f;
        [Tooltip("이 웨이브부터 등장")] public int firstWave = 1;

        public static MeteorConfig[] CreateDefaults()
        {
            return new[]
            {
                new MeteorConfig { label = "Small",  health = 25f,  damageRadius = 8f,  fallSpeed = 45f, planetDamage = 25f,  visualRadius = 1.2f, debrisAmount = 15,  spawnWeight = 6f, firstWave = 1 },
                new MeteorConfig { label = "Medium", health = 120f, damageRadius = 16f, fallSpeed = 30f, planetDamage = 80f,  visualRadius = 2.5f, debrisAmount = 55,  spawnWeight = 3f, firstWave = 2 },
                new MeteorConfig { label = "Large",  health = 400f, damageRadius = 30f, fallSpeed = 20f, planetDamage = 220f, visualRadius = 5f,   debrisAmount = 200, spawnWeight = 1f, firstWave = 4 },
            };
        }
    }

    [Serializable]
    public class EnergyConfig
    {
        [Min(1)] public int maxLevel = 5;
        [Tooltip("추출기 레벨별 기본 출력 (인덱스 0 = 레벨 1). 실제 출력 = 이 값 × (현재 행성 생명력 / 최대 생명력)")]
        public float[] outputByLevel = { 10f, 22f, 38f, 60f, 90f };
        [Tooltip("업그레이드 기본비용. 비용 = 기본비용 × 배율^(현재레벨)")] public float upgradeBaseCost = 40f;
        [Tooltip("업그레이드 비용 배율 (지수의 밑)")] public float upgradeCostMultiplier = 1.8f;

        public float GetBaseOutput(int level)
        {
            if (outputByLevel == null || outputByLevel.Length == 0) return 0f;
            return outputByLevel[Mathf.Clamp(level, 1, outputByLevel.Length) - 1];
        }

        public float UpgradeCost(int currentLevel) => EnergyMath.UpgradeCost(upgradeBaseCost, upgradeCostMultiplier, currentLevel);
    }

    [Serializable]
    public class TurretConfig
    {
        [Tooltip("전력 소비량 (전력망 소비 합계에 반영)")] public float energyConsumption = 12f;
        [Tooltip("사거리 (m)")] public float range = 60f;
        [Tooltip("발당 피해")] public float damage = 5f;
        [Tooltip("초당 발사 수 (전력 효율 100% 기준)")] public float fireRate = 12f;
        [Tooltip("포신 회전 속도 (도/초)")] public float turnSpeedDeg = 540f;
        [Tooltip("조준 오차가 이 각도 이내일 때만 발사")] public float aimToleranceDeg = 5f;
    }

    [Serializable]
    public class BuildConfig
    {
        [Tooltip("플레이어로부터 건설/선택 가능한 최대 거리 (m)")] public float buildRange = 30f;
        [Tooltip("건물 사이 최소 간격 (m). 미만이면 배치 불가")] public float minSpacing = 8f;
        public int extractorCost = 60;
        public int turretCost = 80;
    }

    [Serializable]
    public class EconomyConfig
    {
        public int startingResources = 150;
    }

    [Serializable]
    public class FxConfig
    {
        public float tracerSeconds = 0.06f;
        public float tracerWidth = 0.07f;
        public float sparkSeconds = 0.15f;
        public float sparkSize = 0.5f;
        public float impactSeconds = 0.7f;
        [Tooltip("전선이 지표에서 떠 있는 높이 (m)")] public float wireHeight = 1.4f;
        [Tooltip("전선 곡선 분할 간격 (m)")] public float wireSegmentLength = 4f;
        public float wireWidth = 0.12f;
        [Tooltip("HUD 알림 문구 표시 시간 (초)")] public float toastSeconds = 2.5f;
        [Tooltip("운석 자전 속도 (도/초, 시각 효과)")] public float meteorSpinDeg = 40f;
        [Tooltip("파편 자전 속도 (도/초, 시각 효과)")] public float debrisSpinDeg = 90f;
        [Tooltip("파편이 지표에 놓일 때 띄우는 높이 (m)")] public float debrisRestHeight = 0.25f;
        [Tooltip("별 배경 개수")] public int starCount = 900;
        [Tooltip("별 배경 구 반지름 (m)")] public float starRadius = 1500f;
    }
}
