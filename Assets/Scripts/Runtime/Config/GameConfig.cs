using System;
using UnityEngine;

namespace ProjectMeteor
{
    public enum MeteorSize { Small = 0, Medium = 1, Large = 2 }


    /// <summary>
    /// 방어시설이 사거리 안 운석 중에서 표적을 고르는 기준 (2차 3단계). 포탑마다 하나씩 갖고 T키로 바꾼다. 선택은 <see cref="TargetSelector"/> 가 한다.
    /// 값은 에셋에 숫자로 저장되므로 기존 번호를 바꾸지 말고 새 기준은 뒤에 추가한다.
    /// </summary>
    public enum TurretTargetMode
    {
        /// <summary>가장 가까운 운석 (총구에서 운석 중심까지 직선거리가 가장 짧은 것)</summary>
        Nearest = 0,
        /// <summary>가장 먼저 지표에 닿을 운석 (지표에 닿기까지 남은 시간이 가장 짧은 것)</summary>
        EarliestImpact = 1,
        EnemyFirst = 2,
    }

    /// <summary>
    /// 게임 수치를 전부 모아 둔 단일 설정 파일.
    /// 밸런스는 이 에셋의 인스펙터에서만 조정한다. (모델/머티리얼 참조는 PrefabCatalog)
    /// </summary>
    [CreateAssetMenu(fileName = "GameConfig", menuName = "ProjectMeteor/Game Config")]
    public class GameConfig : ScriptableObject
    {
        [Tooltip("이 에셋에 적용된 마이그레이션 번호. 코드 기본값이 바뀔 때 Editor 의 GameConfigMigrations 가 에셋 값을 한 번만 갱신하는 데 쓴다. 직접 고치지 말 것")]
        public int schemaVersion = 0;

        public PlanetConfig planet = new PlanetConfig();
        public PlanetSurfaceConfig planetSurface = new PlanetSurfaceConfig();
        public PlayerConfig player = new PlayerConfig();
        public PistolConfig pistol = new PistolConfig();
        public WaveConfig wave = new WaveConfig();
        public DropZoneConfig dropZone = new DropZoneConfig();
        [Tooltip("인덱스 = MeteorSize (0 소, 1 중, 2 대)")]
        public MeteorConfig[] meteors = MeteorConfig.CreateImportDefaults();
        public EnergyConfig energy = new EnergyConfig();
        public TurretConfig turret = new TurretConfig();
        public MissileLauncherConfig missileLauncher = new MissileLauncherConfig();
        public NukeConfig nuke = new NukeConfig();
        public RadiationConfig radiation = new RadiationConfig();
        public NukeFxConfig nukeFx = new NukeFxConfig();
        public ShotFeedbackConfig shotFeedback = new ShotFeedbackConfig();
        public AccessibilityConfig accessibility = new AccessibilityConfig();
        public LaserConfig laser = new LaserConfig();
        public DefenseRangeConfig defenseRange = new DefenseRangeConfig();
        public ShieldConfig shield = new ShieldConfig();
        public DetectionConfig detection = new DetectionConfig();
        public RadarConfig radar = new RadarConfig();
        public PylonConfig pylon = new PylonConfig();
        public AsteroidConfig asteroid = new AsteroidConfig();
        [Tooltip("우주선 (3차 2단계): 건조 비용 · 탑승 거리 · 속도 상한 · 착륙 판정 · 추력 · 회전 · 카메라. 로켓(자동 비행)을 대신한다")] public SpaceshipConfig spaceship = new SpaceshipConfig();
        [Tooltip("위성 (9차 3단계): 우주선 건조소에서 G 로 발사하는 관측 위성. 비용 · 최대 수 · 궤도 3개 · 핵 목표 지정 반경 · 위성 시점의 시야각")] public SatelliteConfig satellite = new SatelliteConfig();
        [Tooltip("전투 소리 (9차 4단계): 포탑 · 레이저 · 미사일 · 핵 · 권총 · 적 사격의 3D 소리. 종류별 음량 · 거리 · 동시 상한 · 최소 간격, 보이스 수, 스쳐 가는 탄 판정")] public CombatAudioConfig combatAudio = new CombatAudioConfig();
        public TransmissionConfig transmission = new TransmissionConfig();
        public BuildConfig build = new BuildConfig();
        public EconomyConfig economy = new EconomyConfig();
        public DerivedPriceConfig derivedPrices = new DerivedPriceConfig();
        public FxConfig fx = new FxConfig();
        public HudConfig hud = new HudConfig();
        [Tooltip("기계 부품(추출기 드릴 · 기어 · 피스톤, 레이더 접시)의 움직임 속도 (에셋 연결 4단계)")] public MotionConfig motion = new MotionConfig();
        [Tooltip("플레이어 모델의 자세와 권총 위치 (에셋 연결 5단계)")] public AvatarConfig avatar = new AvatarConfig();
        [Tooltip("전선 (3차 3단계, 새티스팩토리식): 최대 길이 · 길이당 비용 · 연결 수 한도 · 처짐 · 철거 선택. 전선 기둥 건설 비용은 build.wirePoleMk1Cost 등")] public WireConfig wire = new WireConfig();
        [Tooltip("개발 도구 (5차 1단계): 시간 배속([ ] 키). 에디터와 개발 빌드에서만 동작한다 - 출시 빌드에서는 이 값과 무관하게 꺼진다")] public DevToolsConfig devTools = new DevToolsConfig();
        [Tooltip("건물 철거 (5차 1단계): X 를 길게 누르는 시간과 회수 비율")] public DemolishConfig demolish = new DemolishConfig();
        public ResourceConfig resources = new ResourceConfig();
        public BuildingHealthConfig health = new BuildingHealthConfig();
        public HeadquartersConfig headquarters = new HeadquartersConfig();
        public SurfaceNavConfig nav = new SurfaceNavConfig();
        public EnemyConfig enemy = new EnemyConfig();
        public NestConfig nest = new NestConfig();
        public InvasionConfig invasion = new InvasionConfig();
        [Tooltip("6차: 실제 아이템 슬롯과 정의. 인벤토리/핫바 합계가 자원의 유일한 원천이다")]
        public InventoryConfig inventory = new InventoryConfig();
        public MapConfig map = new MapConfig();

        public MeteorConfig GetMeteor(MeteorSize size) => meteors[(int)size];

        // Distinguish a fresh configuration from an older serialized asset before migration 34.
        // Native legacy assets retain initialized=false; their original price pairs are inspected first.
        void OnEnable()
        {
            if (schemaVersion != 0 || derivedPrices == null) return;
#if UNITY_EDITOR
            if (UnityEditor.EditorUtility.IsPersistent(this)) return;
#endif
            // Unity reuses array initializer objects for fields missing from an older native asset.
            // Keep the import sentinel until migration; only genuinely new configurations get defaults here.
            MeteorConfig[] meteorDefaults = MeteorConfig.CreateDefaults();
            if (meteors != null)
                for (int i = 0; i < meteors.Length; i++)
                    if (meteors[i] != null && meteors[i].lateWeightMultiplier == -1f)
                        meteors[i].lateWeightMultiplier = i < meteorDefaults.Length ? meteorDefaults[i].lateWeightMultiplier : 1f;
            derivedPrices.initialized = true;
        }

        public static GameConfig CreateDefault() => CreateInstance<GameConfig>();
    }

    [Serializable]
    public sealed class ItemDefinition
    {
        public ItemId id;
        public string name;
        public Sprite icon;
        [Min(1)] public int maxStack;
        public ItemUseKind useKind;
    }

    [Serializable]
    public sealed class InventoryConfig
    {
        [Min(1)] public int storageSlots = 30;
        [Min(2)] public int hotbarSlots = 9;
        public ItemDefinition[] items =
        {
            new ItemDefinition { id = ItemId.Pistol, name = "권총", maxStack = 1, useKind = ItemUseKind.Pistol },
            new ItemDefinition { id = ItemId.GatherTool, name = "채집 도구", maxStack = 1, useKind = ItemUseKind.Gather },
            new ItemDefinition { id = ItemId.Wood, name = "나무", maxStack = 500, useKind = ItemUseKind.None },
            new ItemDefinition { id = ItemId.Ore, name = "광석", maxStack = 500, useKind = ItemUseKind.None }
        };
    }

    [Serializable]
    public class PlanetConfig
    {
        [Tooltip("행성 반지름 (m)")] [Min(1f)] public float radius = 6000f;
        [Tooltip("행성 중심 방향 중력 가속도 (m/s²). 플레이어/파편에 적용")] public float gravity = 22f;
        [Tooltip("자전 속도 (도/초). 0이면 정지")] public float rotationSpeedDeg = 0.8f;
        [Tooltip("자전축 기울기 (도)")] public float axisTiltDeg = 23.5f;
        [Tooltip("행성 최대 생명력. 0이 되면 게임오버")] [Min(1f)] public float maxLife = 1000f;
        [Tooltip("플레이어 시작점이 자전축의 극에서 최소한 이만큼(도) 떨어지게 한다. (표면은 큐브스피어라 메시 극은 없지만 자전축 극 근처는 자전 속도 감각이 어색하다)")]
        [Range(0f, 80f)] public float spawnPoleClearanceDeg = 25f;
    }

    /// <summary>
    /// 행성 표면 청크(큐브스피어 쿼드트리 + 거리별 LOD) 설정. 면 하나 = 2^깊이 x 2^깊이 청크, 청크 하나 = gridResolution x gridResolution 칸.
    /// </summary>
    [Serializable]
    public class PlanetSurfaceConfig
    {
        [Tooltip("false 면 표면 청크를 만들지 않는다 (지표가 필요 없는 테스트용). 충돌 구체는 그대로 있다")]
        public bool enabled = true;
        [Tooltip("청크 한 변의 칸 수 (정점은 +1개). 청크 하나의 삼각형 수 = 2 x 이 값^2")]
        [Range(2, 64)] public int gridResolution = 16;
        [Tooltip("이 깊이까지는 항상 쪼갠다 (멀리서도 윤곽이 너무 거칠어지지 않게). 큐브 면 한 변 = 2^깊이 청크")]
        [Range(0, 8)] public int minDepth = 2;
        [Tooltip("가장 잘게 쪼갠 깊이. 잎 청크 한 변 = (π/2 x 행성 반지름) / 2^깊이")]
        [Range(1, 14)] public int maxDepth = 8;
        [Tooltip("분할 거리 계수 K: 카메라~청크 중심 거리 < K x 청크 한 변이면 4개로 쪼갠다. 2 이상이면 이웃 청크의 깊이 차이가 1을 넘지 않는다")]
        [Min(1f)] public float splitDistanceFactor = 3f;
        [Tooltip("프레임당 새로 만드는 청크 수. (아직 아무것도 덮지 않은 자리를 메우는 청크는 예산과 무관하게 바로 만든다)")]
        [Min(1)] public int chunksPerFrame = 4;
        [Tooltip("청크 가장자리 아래로 내린 치마(스커트)의 깊이: 청크 한 변 길이에 대한 비율. LOD 가 다른 이웃 사이의 틈을 가린다")]
        [Range(0.001f, 0.5f)] public float skirtDepthRatio = 0.02f;
        [Tooltip("카메라가 이 거리(m) 이상 움직였을 때만 쿼드트리를 다시 계산한다")]
        [Min(0f)] public float selectionRefreshMeters = 2f;
        [Tooltip("지면 디테일 타일 한 칸의 크기 (m). 큐브 면 한 변이 정수 칸이 되도록 반올림")]
        [Min(0.1f)] public float detailTileMeters = 4f;
        [Tooltip("지표 청록 발광 격자선 간격 (m). 큐브 면 한 변이 정수 칸이 되도록 반올림")]
        [Min(10f)] public float gridSpacingMeters = 1000f;
        [Tooltip("지표 격자의 전체 발광 지지 폭(m), 면 중앙 단면 기준. 0이면 선을 숨긴다. 텍스처 샘플링 폭은 별도")]
        [Min(0f)] public float gridLineWidthMeters = 4f;
        [Tooltip("원본 격자 발광 색 배율. 기본0.1은 넓은 청록 띠·블룸을 줄인다. 0이면 발광 없음")]
        [Min(0f)] public float gridEmissionMultiplier = 0.1f;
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
        public const float DefaultEventMinimumSeconds = 600f;
        public const float DefaultEventMaximumSeconds = 1200f;
        [HideInInspector] [Tooltip("게임 시작 후 첫 웨이브까지 (초)")] public float firstWaveDelay = 25f;
        [HideInInspector] [Tooltip("웨이브 간격 (초)")] [Min(1f)] public float waveInterval = 300f;
        [HideInInspector] [Tooltip("1웨이브 운석 수")] public int baseMeteorCount = 3;
        [HideInInspector] [Tooltip("웨이브마다 늘어나는 운석 수")] public int meteorCountGrowth = 1;
        [HideInInspector] public int maxMeteorCount = 24;
        [Tooltip("한 웨이브의 운석이 이 시간(초) 안에 흩어져 생성됨")] public float spawnSpreadSeconds = 12f;
        [Tooltip("운석대 반각 (도). 웨이브마다 정한 중심 방향에서 이 각도 안에서만 생성. 180 = 완전 무작위(운석대 없음)")]
        [Range(0f, 180f)] public float beltHalfAngleDeg = 25f;
        [Tooltip("운석 생성 고도: 지표 위 몇 m에서 시작하는지. 운석은 이 높이에서 행성 중심으로 곧게 떨어지고 그동안 행성이 자전하므로, 생성 방향은 자전만큼 미리 돌려서 정한다(DropZoneMath.SpawnDirection)")]
        public float spawnAltitude = 8000f;
        [Tooltip("0이면 매번 다른 시드, 0이 아니면 같은 웨이브 재현")] public int randomSeed = 0;

        [Min(0f)] public float firstEventDelayMin = DefaultEventMinimumSeconds, firstEventDelayMax = DefaultEventMaximumSeconds;
        [Min(0f)] public float eventIntervalMin = DefaultEventMinimumSeconds, eventIntervalMax = DefaultEventMaximumSeconds;
        [Min(1)] public int eventMeteorMin = 1, eventMeteorMax = 3;
        public int eventMeteorGrowth = 0;
        [Min(1)] public int eventMeteorCap = 3;
        [Tooltip("초기 가중치에서 후기 배율까지 선형으로 바뀌는 게임 시간(초)")] [Min(0f)] public float sizeWeightRampSeconds = 5400f;

        public double PickDelay(System.Random random, bool first)
        {
            double low = first ? firstEventDelayMin : eventIntervalMin;
            double high = first ? firstEventDelayMax : eventIntervalMax;
            if (double.IsNaN(low) || double.IsInfinity(low) || double.IsNaN(high) || double.IsInfinity(high)
                || low < 0 || high < 0 || (!first && (!(low > 0) || !(high > 0))))
            { low = DefaultEventMinimumSeconds; high = DefaultEventMaximumSeconds; }
            if (low > high) { double swap = low; low = high; high = swap; }
            return low + random.NextDouble() * (high - low);
        }

        public int CountForEvent(System.Random random, int eventNumber)
        {
            long growth = (long)eventMeteorGrowth * Math.Max(0L, (long)eventNumber - 1);
            long cap = Math.Max(1, eventMeteorCap);
            long low = Math.Max(1L, Math.Min(cap, eventMeteorMin + growth));
            long high = Math.Max(1L, Math.Min(cap, eventMeteorMax + growth));
            if (low > high) { long swap = low; low = high; high = swap; }
            return (int)(low + (long)(random.NextDouble() * (high - low + 1)));
        }

    }

    /// <summary>
    /// 운석 낙하 허용 구역: 플레이어 최초 스폰 지점을 중심으로 한 원(지표 호 길이 기준 반경). 게임 시간에 따라 커져서 maxReachSeconds 에 행성 전체가 된다.
    /// 설정값은 이 세 개뿐이다.
    /// </summary>
    [Serializable]
    public class DropZoneConfig
    {
        [Tooltip("게임 시작 때의 구역 반경 (m, 지표를 따라 잰 호 길이)")] [Min(0f)] public float startRadius = 300f;
        [Tooltip("구역이 행성 전체(스폰 지점의 대척점까지 = π × 행성 반지름)에 이르는 게임 시간 (초). 5400 = 90분")] [Min(1f)] public float maxReachSeconds = 5400f;
        [Tooltip("반경 확대 지수 p. 1=기존 선형, 2=초반 확대를 늦추는 제곱 곡선")] [Min(0.01f)] public float exponent = 2f;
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
        [HideInInspector] [Tooltip("이전 설정 이행용 등장 웨이브")] public int firstWave = 1;

        [Tooltip("이 게임 시간(초)부터 등장. 기본: 소형 0 / 중형 600(10분) / 대형 1500(25분) - 그 전 이벤트는 소형만 나온다 (7차 5단계)")] [Min(0f)] public double minimumGameSeconds = 0;
        // -1 marks a missing field in an older serialized meteor; migration 34 initializes it.
        [Tooltip("시간 곡선 끝의 생성 가중치 배율. 0은 후반 생성 중단")] [Min(0f)] public float lateWeightMultiplier = -1f;

        /// <summary>얕은 복제본(필드가 문자열 · 숫자뿐이라 충분). 9차 2단계 샌드박스가 운석 하나만의 지름 · 체력 · 피해 반경 · 낙하 속도를 바꿀 때 설정 자체를 건드리지 않으려고 쓴다.</summary>
        public MeteorConfig Clone() => (MeteorConfig)MemberwiseClone();

        public double EventWeight(double gameAge, double rampSeconds)
        {
            if (!(spawnWeight > 0f) || float.IsInfinity(spawnWeight)) return 0;
            double age = double.IsNaN(gameAge) ? 0 : Math.Max(0, gameAge);
            double gate = double.IsNaN(minimumGameSeconds) ? 0 : Math.Max(0, minimumGameSeconds);
            if (age < gate) return 0;
            double late = lateWeightMultiplier == -1f || float.IsNaN(lateWeightMultiplier) || float.IsInfinity(lateWeightMultiplier) ? 1 : Math.Max(0, lateWeightMultiplier);
            double t = rampSeconds > 0 && !double.IsInfinity(rampSeconds) ? Math.Min(1, age / rampSeconds) : 1;
            return spawnWeight * (1 + (late - 1) * t);
        }

        internal static MeteorConfig[] CreateImportDefaults()
        {
            MeteorConfig[] values = CreateDefaults();
            foreach (MeteorConfig value in values) value.lateWeightMultiplier = -1f;
            return values;
        }

        public static MeteorConfig[] CreateDefaults()
        {
            return new[]
            {
                new MeteorConfig { label = "Small",  health = 25f,  damageRadius = 8f,  fallSpeed = 45f, planetDamage = 25f,  visualRadius = 1.2f, debrisAmount = 15,  spawnWeight = 6f, firstWave = 1, lateWeightMultiplier = .5f },
                new MeteorConfig { label = "Medium", health = 120f, damageRadius = 16f, fallSpeed = 30f, planetDamage = 80f,  visualRadius = 2.5f, debrisAmount = 55,  spawnWeight = 3f, firstWave = 2, lateWeightMultiplier = 1f, minimumGameSeconds = 600 },
                new MeteorConfig { label = "Large",  health = 400f, damageRadius = 30f, fallSpeed = 20f, planetDamage = 220f, visualRadius = 5f,   debrisAmount = 200, spawnWeight = 1f, firstWave = 4, lateWeightMultiplier = 3f, minimumGameSeconds = 1500 },
            };
        }
    }

    [Serializable]
    public class EnergyConfig
    {
        [Tooltip("옛 레벨 API 호환용. 5차2단계 추출기는 tierMaxLevel을 쓴다.")] [Min(1)] public int maxLevel = 5;
        [Tooltip("추출기 레벨별 기본 출력 (인덱스 0 = 레벨 1). 실제 출력 = 이 값 × (현재 행성 생명력 / 최대 생명력)")]
        public float[] outputByLevel = { 10f, 22f, 38f, 60f, 90f };
        [Tooltip("옛 API 호환용. 5차2단계 추출기는 설치비 × upgradeCostRatios를 쓴다.")] public float upgradeBaseCost = 40f;
        [Tooltip("옛 API 호환용. 5차2단계 추출기는 이 값을 업그레이드에 쓰지 않는다.")] public float upgradeCostMultiplier = 1.8f;

        public float GetBaseOutput(int level)
        {
            if (outputByLevel == null || outputByLevel.Length == 0) return 0f;
            return outputByLevel[Mathf.Clamp(level, 1, outputByLevel.Length) - 1];
        }

        public float UpgradeCost(int currentLevel) => EnergyMath.UpgradeCost(upgradeBaseCost, upgradeCostMultiplier, currentLevel);
        [Tooltip("5차 추출기 종류 우선 3x3 출력. 옛 outputByLevel은 호환용이다.")]
        public float[] outputByTier = { 30, 45, 60, 90, 120, 150, 220, 290, 360 };
        [Range(1, 3)] public int tierMaxLevel = 3;
        public float[] upgradeCostRatios = { .6f, 1f };
        public float[] levelGlow = { .55f, .8f, 1f };
        public float GetBaseOutput(int tier, int level)
        {
            if (outputByTier == null || outputByTier.Length == 0) return 0;
            return outputByTier[Mathf.Min(outputByTier.Length - 1, (Mathf.Clamp(tier, 1, 3) - 1) * 3 + Mathf.Clamp(level, 1, 3) - 1)];
        }
    }

    [Serializable]
    public class TurretConfig
    {
        [Tooltip("전력 소비량 (전력망 소비 합계에 반영)")] public float energyConsumption = 12f;
        [Tooltip("운석·하강 침공선 사거리 (m)")] public float range = 300f;
        [Tooltip("적 병력·둥지 사거리 (m)")][Min(0)] public float groundRange = 150f;
        [Tooltip("발당 피해")] public float damage = 5f;
        [Tooltip("초당 발사 수 (전력 효율 100% 기준)")] public float fireRate = 12f;
        [Tooltip("포신 회전 속도 (도/초)")] public float turnSpeedDeg = 540f;
        [Tooltip("조준 오차가 이 각도 이내일 때만 발사")] public float aimToleranceDeg = 5f;
        [Tooltip("새로 지은 포탑의 조준 기준 (0 가장 가까운 운석 / 1 가장 먼저 지표에 닿을 운석). 지은 뒤에는 포탑마다 바라보고 T키로 바꾼다")]
        public TurretTargetMode defaultTargetMode = TurretTargetMode.Nearest;
    }

    /// <summary>
    /// 미사일 발사대 (2차 4단계). 사거리 안 운석(표적 선정: 가장 가까운 운석 고정)에 유도 미사일을 쏜다. 재장전 시간이 있고, 전력 효율이 낮으면 재장전이 그만큼 느려진다.
    /// 기본값은 기관총 포탑(소비 12 / 사거리 60 / 비용 80)과 비슷한 수준으로 정했다.
    /// </summary>
    [Serializable]
    public class NukeConfig
    {
        public int buildCost = 6510;
        public float energyConsumption = 30f;
        public float hatchOpenDegrees = 110f;
        public float stowDepth = 3.77f;
        public float safeExitHeight = 10f;
        public float blastRadius = 400f;
        public int warheadCost = 2170;
        public float missileSpeed = 300f;
        public float largeDamage = 300f;
        public float survivorHealthFloor = 1f;
        public float warningSeconds = 3f;
        public float reloadSeconds = 180f;
        public float hatchCloseSeconds = 1f;
        public float missileLifetime = 180f;
        [Min(0)] public float cruiseHeight = 250f;
        public float resourceNoticeInterval = 5f;
        public float exhaustRate = 80f;
        public float exhaustLifetime = .6f;
        public float exhaustSpeed = 20f;
        public float exhaustSize = 2f;
        public float exhaustConeDegrees = 15f;
        public float exhaustRadius = .15f;
        public Color exhaustColor = new Color(1f, .35f, .06f, 1f);
        public float trailSeconds = 1.2f;
        public float trailWidth = 2f;
        public int buildWood = 1085;
    }

    [Serializable]
    public class MissileLauncherConfig
    {
        [Tooltip("전력 소비량 (항상. 전력망 소비 합계에 반영)")] public float energyConsumption = 14f;
        [Tooltip("사거리 (m)")] public float range = 1500f;
        [Tooltip("재장전 시간 (초, 전력 효율 100% 기준). 9차 5단계부터 '빈 발사관 하나가 차는 시간'이다: 발사관이 비면 이 간격으로 한 발씩 찬다(재장전 시계는 하나). 효율이 낮으면 타이머가 dt x 효율 로 줄어든다")] [Min(0.05f)] public float reloadSeconds = 2.5f;
        [Tooltip("명중 피해 (미사일 한 발. 효율과 무관)")] public float damage = 300f;
        [Tooltip("미사일 속도 (m/s). 가장 빠른 소형 운석 낙하 속도(45)보다 충분히 빨라야 따라잡는다")] [Min(0.1f)] public float missileSpeed = 250f;
        [Tooltip("유도 회전 속도 (도/초): 표적 방향으로 비행 방향을 돌릴 수 있는 최대 각속도. 표적 방향으로 곧장 향하는 단순 추격이라 가까운 거리에서 표적이 옆으로 빠르게 지나가면 이 값이 모자라 놓친다")] [Min(0f)] public float turnSpeedDeg = 360f;
        [Tooltip("수명 (초). 표적을 잃어도 직진하다가 이 시간이 지나면 사라진다")] [Min(0.1f)] public float missileLifetime = 8f;
        [Tooltip("명중 판정 여유 (m): 명중 구 = 운석 반지름 + 이 값. 이동 구간(선분)과 이 구의 최소 거리로 판정해서 저프레임에서도 뚫고 지나가지 않는다")] [Min(0f)] public float hitMargin = 0.5f;
        [Min(0)] public float groundLoftMinDistance = 200f, groundCruiseHeight = 250f;
        [Min(.1f)] public float groundFlightSpeed = 600f, groundLifetime = 90f;
        [Tooltip("12차 1단계: 지상 표적 호 비행의 정점 높이 = 출발점에서 표적까지 지표를 따라 잰 거리 x 이 값 (가까우면 낮게, 멀면 높게). 위의 groundCruiseHeight 는 12차부터 발사대 로켓이 쓰지 않는다")] [Min(0f)] public float groundArcPeakRatio = .2f;
        [Tooltip("12차 1단계: 지상 표적 호 비행의 최대 방향 회전 속도 (도/초). 종말 유도에도 같은 상한을 적용한다")] [Min(1f)] public float groundTurnSpeedDeg = 360f;
        public TurretTargetMode defaultTargetMode = TurretTargetMode.Nearest;
        [Tooltip("9차 5단계: 연사 사이 최소 간격 (초, 전력 효율 100% 기준). 발사관이 가득 찬 채 쏘기 시작하면 이 간격으로 발사관 수만큼 연달아 나간 뒤 재장전 시간마다 한 발씩 나간다. 장기 평균 발사 속도(초당 피해 120)는 그대로다")] [Min(0f)] public float salvoIntervalSeconds = .5f;
        [Tooltip("9차 5단계: 레이더 없이 쏠 수 있는 지상 표적까지의 거리 (m, 발사대 바닥에서 지표를 따라 잰 호 길이, 경계 포함). 이 안의 지상 적은 사선이 트이면 레이더 없이 직사하고, 밖은 전력이 들어간 레이더 구역 안일 때만 쏜다")] [Min(0f)] public float groundDirectRange = 300f;
        [Tooltip("9차 5단계: 발사관에 얹은 미사일의 앞뒤 위치 (m, 발사관 소켓에서 앞쪽이 +). 기존 발사관 모델은 앞이 막힌 통이라 소켓 자리에 두면 통 안에 묻혀 보이지 않으므로, 꼬리는 통 안에 묻고 앞부분이 보이게 얹는다. 모양만 바꾸고 발사 위치(소켓)와 규칙에는 영향이 없다")] public float mountForwardOffset = .25f;
        [Tooltip("10차 1단계: 지상 후보(적 + 둥지)가 이 수보다 많을 때만 표적 재탐색을 retargetIntervalSeconds 로 나눈다. 이하에서는 매 틱 처음부터 고른다(예전과 같다).")] [Min(0)] public int retargetMinCandidates = 64;
        [Tooltip("10차 1단계: 후보가 많을 때 표적 재탐색 간격 (게임 초, 0 이면 나누지 않는다). 그 사이에는 잡고 있는 표적을 아직 쏠 수 있으면(사거리 · 사선) 그대로 쓰고, 못 쏘면 그 틱에 바로 다시 고른다. 발사대마다 간격이 조금 달라 한 프레임에 몰리지 않는다.")] [Min(0)] public float retargetIntervalSeconds = 0.2f;
    }

    /// <summary>
    /// 레이저 (2차 4단계). 사거리 안 운석(가장 가까운 운석 고정)에 지속 빔으로 초당 피해를 준다. 소비전력은 표적을 향해 빔을 유지하는 동안에만 낸다.
    /// 기본값은 기관총 포탑과 비슷한 수준(포탑 초당 피해 5 x 12 = 60 / 사거리 60 / 비용 80)으로 정했다.
    /// </summary>
    [Serializable]
    public class LaserConfig
    {
        [Tooltip("빔을 유지하는 동안(사거리 안 표적이 있는 동안)의 전력 소비량. 표적이 없으면 0")] public float energyConsumption = 18f;
        [Tooltip("운석·하강 침공선 사거리 (m)")] public float range = 600f;
        [Tooltip("적 병력·둥지 사거리 (m)")][Min(0)] public float groundRange = 200f;
        [Tooltip("초당 피해 (전력 효율 100% 기준. 실제 초당 피해 = 이 값 x 효율)")] public float damagePerSecond = 90f;
        [Tooltip("빔 굵기 (m, 시각 효과)")] [Min(0.01f)] public float beamWidth = 0.3f;
        [Tooltip("빔이 닿은 지점에 스파크를 내는 간격 (초, 시각 효과)")] [Min(0.02f)] public float sparkIntervalSeconds = 0.1f;
        public TurretTargetMode defaultTargetMode = TurretTargetMode.Nearest;
    }

    /// <summary>
    /// 보호막 발생기 (2차 4단계): 건물 위치 중심 반경 radius 의 돔. 운석이 돔에 닿으면 그 운석의 남은 체력만큼 보호막 체력이 줄고 운석은 사라진다.
    /// 운석 체력이 보호막 체력보다 크면 보호막은 0 으로 꺼지고 운석은 (운석 체력 - 보호막 체력) 으로 계속 낙하한다.
    /// 마지막 충돌 뒤 regenDelaySeconds 동안 충돌이 없으면 초당 regenPerSecond 만큼 회복한다. 체력 0 으로 꺼지면 restartSeconds 뒤에 최대 체력으로 다시 켜진다.
    /// </summary>
    [Serializable]
    public class ShieldConfig
    {
        [Tooltip("전력 소비량 (항상)")] public float energyConsumption = 15f;
        [Tooltip("돔 반지름 (m). 건물 위치가 중심")] [Min(1f)] public float radius = 80f;
        [Tooltip("보호막 최대 체력. 중형 운석(체력 120) 3개를 막고 4번째는 뚫리는 정도 (400)")] [Min(1f)] public float maxHp = 400f;
        [Tooltip("마지막 충돌 뒤 이 시간(초) 동안 충돌이 없으면 회복이 시작된다 (효율과 무관한 실시간)")] [Min(0f)] public float regenDelaySeconds = 3f;
        [Tooltip("회복 속도 (보호막 체력/초, 전력 효율 100% 기준. 실제 = 이 값 x 효율)")] [Min(0f)] public float regenPerSecond = 20f;
        [Tooltip("체력 0 으로 꺼진 뒤 다시 켜지기까지의 시간 (초, 전력 효율 100% 기준. 효율이 낮으면 카운트다운이 dt x 효율 로 줄어든다). 600 = 10분")] [Min(0f)] public float restartSeconds = 600f;
        [Tooltip("돔 표시(시각 효과): 운석을 막은 순간 밝아진 돔이 원래대로 돌아오는 데 걸리는 시간 (초)")] [Min(0.01f)] public float hitFlashSeconds = 0.5f;
        [Tooltip("돔 표시(시각 효과): 운석을 막은 순간 돔 발광이 평소의 (1 + 이 값)배까지 오른다. 재질 발광 피크 0.08 x (1 + 3) = 0.32 이고 톤맵이 없어 발광 피크 1.8 을 넘기면 흰색으로 잘린다")] [Min(0f)] public float hitFlashEmissionBoost = 3f;
        [Tooltip("돔 표시(시각 효과): 운석을 막은 순간 돔 알파에 더해지는 값")] [Min(0f)] public float hitFlashAlphaBoost = 0.1f;
        [Tooltip("돔 표시(시각 효과): 보호막 체력이 0 일 때 돔 알파가 가득 찼을 때의 몇 배까지 옅어지는가 (체력 비율에 따라 이 값 ~ 1 사이를 선형으로 오간다. 1 이면 옅어지지 않음)")] [Range(0f, 1f)] public float lowHealthAlphaScale = 0.5f;
        [Tooltip("돔 표시(시각 효과): 보호막 체력이 0 일 때 돔 발광이 가득 찼을 때의 몇 배까지 옅어지는가 (체력 비율에 따라 이 값 ~ 1 사이를 선형으로 오간다. 1 이면 옅어지지 않음)")] [Range(0f, 1f)] public float lowHealthEmissionScale = 0.6f;
    }

    /// <summary>
    /// 탐지 시스템 (2차 5단계). 운석은 지표 위 고도가 그 낙하 지점의 '탐지 고도' 이하일 때만 탐지되고, 탐지된 운석만 방어시설(포탑 · 미사일 · 레이저)이 조준한다
    /// (권총은 플레이어가 직접 쏘므로 예외). 탐지 고도(낙하 지점) = min(기본 탐지 고도 + (그 지점이 담당 구역 안에 있는 레이더 수) x 레이더당 증가량 x 전력 효율, 최대 탐지 고도).
    /// 레이더 담당 구역 반지름과 레이더당 증가량은 <see cref="RadarConfig"/>. 탐지된 운석은 HUD 마커와 예상 낙하 지점 표시(지표의 링 + 기둥)로 보여 준다.
    /// </summary>
    [Serializable]
    public class DetectionConfig
    {
        [Tooltip("기본 탐지 고도 (m, 지표 위). 대기권 진입 고도: 레이더 구역 밖에서는 이 고도 이하로 내려온 운석만 탐지된다")] [Min(0f)] public float baseAltitude = 500f;
        [Tooltip("최대 탐지 고도 (m, 지표 위). 레이더를 아무리 많이 세워도 이 고도를 넘지 않는다. 기본 탐지 고도 이상, 운석 생성 고도(wave.spawnAltitude)보다 낮게 둘 것")] [Min(0f)] public float maxAltitude = 7500f;
        [Tooltip("HUD 에 마커를 그리는 탐지 운석의 최대 개수. 넘으면 지표에 닿을 시간이 짧은(낙하가 임박한) 순서로 그린다")] [Min(0)] public int hudMarkerMax = 32;
        [Tooltip("예상 낙하 지점을 지표 위에 표시하는 최대 개수. 넘으면 낙하가 임박한 순서로 표시한다")] [Min(0)] public int impactMarkerMax = 24;
        [Tooltip("예상 낙하 지점 표시: 기둥 높이 (m). 멀리서도 낙하 지점이 보이게 하는 얇은 발광 기둥")] [Min(0f)] public float impactMarkerPillarHeight = 60f;
        [Tooltip("예상 낙하 지점 표시: 기둥 굵기 (m)")] [Min(0.01f)] public float impactMarkerPillarWidth = 0.6f;
        [Tooltip("예상 낙하 지점 표시: 링 선 굵기 (m). 링 반지름은 그 운석의 피해 반경(meteors[].damageRadius)이다")] [Min(0.01f)] public float impactMarkerRingWidth = 0.8f;
        [Tooltip("예상 낙하 지점 표시: 지표 위로 띄우는 높이 (m). 지표 청크 메시와 겹쳐 깜박이지 않게 한다")] [Min(0f)] public float impactMarkerLift = 0.3f;
    }

    /// <summary>
    /// 레이더 (2차 5단계). 지표에 세우는 시설로, 담당 구역(레이더 위치 중심 지표 반경 zoneRadius)으로 떨어질 운석의 탐지 고도를 레이더 하나당 altitudeBonus 만큼 올린다.
    /// 같은 구역에 여러 개면 누적되고 최대 탐지 고도(<see cref="DetectionConfig.maxAltitude"/>)에서 멈춘다. 기여는 전력 효율에 비례한다(소비전력이 0 이면 전력 연결 없이도 100%).
    /// </summary>
    [Serializable]
    public class RadarConfig
    {
        [Tooltip("전력 소비량 (항상). 0 이면 전력 연결 없이도 효율 100% 로 동작한다")] [Min(0f)] public float energyConsumption = 10f;
        [Tooltip("담당 구역 반지름 (m, 레이더 위치 중심 지표를 따라 잰 호 길이)")] [Min(0f)] public float zoneRadius = 1500f;
        [Tooltip("레이더 하나가 담당 구역의 탐지 고도를 올리는 양 (m, 전력 효율 100% 기준. 실제 기여 = 이 값 x 효율)")] [Min(0f)] public float altitudeBonus = 1000f;
    }

    /// <summary>
    /// 송전탑 (2차 6단계). 전력망의 순수 중계 노드(발전도 소비도 하지 않는다)로, 같은 천체 위에서 거리 <= radius 인 건물/다른 송전탑에 자동으로 연결된다
    /// ('무선 근접 연결'). 연결은 건물이 지어지거나 사라질 때(와 송전탑이 지어질 때)만 다시 계산한다. 건설 비용은 <see cref="BuildConfig.pylonCost"/>.
    /// 기존 전선은 비용도 길이 제한도 없으므로(전선 최대 길이 = 제한 없음, 비용 0) 송전탑 비용 > 전선 비용은 비용이 양수이면 성립한다.
    /// </summary>
    [Serializable]
    public class PylonConfig
    {
        [Tooltip("연결 반경 (m, 두 건물의 월드 위치 직선거리). 같은 천체 위에서 이 거리 이하(경계 포함)인 건물과 다른 송전탑에 자동으로 연결된다. 60 = 플레이어 건설 가능 거리(build.buildRange 30m)의 2배 = 포탑 사거리와 같다")]
        [Min(0f)] public float radius = 60f;
        [Tooltip("송전탑 연결선(시각 효과)의 굵기 (m). 전선(fx.wireWidth 0.12)보다 가늘다")]
        [Min(0.01f)] public float linkWidth = 0.1f;
    }

    /// <summary>
    /// 소행성 한 궤도 (2차 7단계). 원 궤도이고 위치는 게임 진행 시간의 해석식이다(<see cref="OrbitMath"/>).
    /// 궤도 반지름 = 행성 반지름 + altitude (소행성 중심이 지표 위 altitude 에 온다). 궤도면은 행성 자전축(적도면) 기준으로
    /// 기울기(법선과 자전축 사이 각도)와 승교점 경도(적도면 안의 기준 방향에서 자전축 둘레로 잰 각도)로 정한다.
    /// </summary>
    [Serializable]
    public class AsteroidOrbitConfig
    {
        [Tooltip("이 궤도 소행성 이름의 접두 문자. 이름 = '소행성 ' + 접두 + 이 궤도 안의 순번 (낮은 궤도 L1~L3, 높은 궤도 H1~H2)")]
        public string label = "L";
        [Tooltip("소행성 중심의 지표 위 고도 (m). 궤도 반지름 = 행성 반지름 + 이 값")] [Min(0f)] public float altitude = 2500f;
        [Tooltip("공전 주기 (초, 게임 진행 시간 기준). 1200 = 20분")] [Min(1f)] public float periodSeconds = 1200f;
        [Tooltip("궤도면 기울기 (도): 궤도 법선과 행성 자전축 사이 각도. 궤도마다 다르게 둔다")] [Range(0f, 90f)] public float inclinationDeg = 25f;
        [Tooltip("승교점 경도 (도): 궤도가 적도면을 아래에서 위로 가로지르는 점의 방향. 적도면 안의 기준 방향에서 자전축 둘레로 잰다")] public float ascendingNodeDeg = 0f;
    }

    /// <summary>소행성 한 개의 배치: 어느 궤도(orbits 의 인덱스)에서 어느 위상(도)으로 시작해 도는가. 게임 진행 시간 0 일 때의 궤도 각도가 위상이다.</summary>
    [Serializable]
    public class AsteroidSlotConfig
    {
        [Tooltip("AsteroidConfig.orbits 의 인덱스")] [Min(0)] public int orbit = 0;
        [Tooltip("게임 진행 시간 0 일 때의 궤도 각도 (도). 승교점에서 잰다")] public float phaseDeg = 0f;
    }

    /// <summary>
    /// 소행성 (2차 7단계). 반지름 150m(기존 행성 크기), 각자 자기 중심 방향 중력(행성과 같은 22 m/s²), 생명력 없음.
    /// 궤도 2개(낮은 궤도: 지표 위 2500m · 주기 20분 · 기울기 25도, 높은 궤도: 지표 위 6000m · 주기 40분 · 기울기 65도 · 승교점 90도)에 총 5개
    /// (낮은 궤도 3개 = 위상 0/120/240, 높은 궤도 2개 = 위상 0/180). 게임 시작 때 GameManager 가 이 설정대로 만든다.
    /// </summary>
    [Serializable]
    public class AsteroidConfig
    {
        [Tooltip("소행성 반지름 (m). 기존 행성(1차) 크기와 같다")] [Min(1f)] public float radius = 150f;
        [Tooltip("소행성 표면 중력 가속도 (m/s²). 방향은 항상 그 소행성의 중심. 기존 행성(반지름 150) 설정을 그대로 쓴다")] public float surfaceGravity = 22f;
        [Tooltip("궤도 목록")]
        public AsteroidOrbitConfig[] orbits =
        {
            new AsteroidOrbitConfig { label = "L", altitude = 2500f, periodSeconds = 1200f, inclinationDeg = 25f, ascendingNodeDeg = 0f },
            new AsteroidOrbitConfig { label = "H", altitude = 6000f, periodSeconds = 2400f, inclinationDeg = 65f, ascendingNodeDeg = 90f },
        };
        [Tooltip("소행성 배치 목록 (궤도 인덱스 + 위상). 목록의 개수가 소행성 개수다. 비우면 소행성이 없다")]
        public AsteroidSlotConfig[] asteroids =
        {
            new AsteroidSlotConfig { orbit = 0, phaseDeg = 0f },
            new AsteroidSlotConfig { orbit = 0, phaseDeg = 120f },
            new AsteroidSlotConfig { orbit = 0, phaseDeg = 240f },
            new AsteroidSlotConfig { orbit = 1, phaseDeg = 0f },
            new AsteroidSlotConfig { orbit = 1, phaseDeg = 180f },
        };
        [Tooltip("소행성 구 메시의 경도 분할 수 (프리팹 빌드 때 쓴다). 걷는 높이(해석 구 반지름 R)와 보이는 메시의 차이 ≈ (2π R / 분할 수)² / (4R): 256 분할 = 반지름 150m 에서 약 2.3cm")] [Range(16, 512)] public int meshLongitudeSegments = 256;
        [Tooltip("소행성 구 메시의 위도 분할 수 (프리팹 빌드 때 쓴다). 경도 분할의 절반이 정사각 칸이 된다")] [Range(8, 256)] public int meshLatitudeSegments = 128;
        [Tooltip("소행성 위 추출기 출력 배율 (2차 9단계): 출력 = 같은 레벨 행성 추출기의 기본 출력 x 이 값. 행성 생명력의 영향은 받지 않는다")] [Min(0f)] public float extractorOutputMultiplier = 0.5f;
    }

    /// <summary>
    /// 송신기/수신기 (2차 9단계): 순수 중계 노드(소비전력도 생산도 없다). 둘을 전선 도구로 차례로 클릭해 짝지으면, 두 건물의 안테나 지점(건물 위치 + 위쪽 방향 x antennaHeight) 사이
    /// 직선거리가 maxDistance 이하(경계 포함)이고 두 지점 사이 선분이 행성 구를 지나지 않을 때만 '연결됨'이 되어 두 건물이 속한 전력망이 하나로 합쳐진다. 아니면 자동으로 끊긴다.
    /// 행성만 시야를 가리는 물체로 본다. 순수 계산은 <see cref="TransmissionMath"/>. 건설 비용은 <see cref="BuildConfig.transmitterCost"/> / <see cref="BuildConfig.receiverCost"/>.
    /// </summary>
    /// <summary>
    /// 전선 (3차 3단계, 새티스팩토리식 개편). 건물의 전선 고정점은 모델의 전원 단자(<c>Socket_Power</c>), 송전탑 · 전선 기둥은 <c>Socket_Wire</c> 이다.
    /// 두 고정점 사이 직선거리(곡선 길이가 아니다)가 <see cref="maxLength"/> 이하(경계 포함)여야 이을 수 있고, 비용은 <see cref="metersPerCost"/> 마다 자원 1 (올림: 25m 이하 1, 26m 2, 100m 4).
    /// 양 끝이 모두 송전탑이면 <see cref="pylonMaxLength"/>. 연결 수는 그 건물에 이은 <b>전선</b> 수 (송전탑의 근접 자동 연결과 송수신기 짝은 세지 않는다).
    /// 순수 규칙은 <see cref="WireMath"/>, 연결 판정 · 지불 · 환불은 <see cref="WireService"/>.
    /// </summary>
    [Serializable]
    public class WireConfig
    {
        [Tooltip("전선 최대 길이 (m): 두 전선 고정점 사이 직선거리, 경계 포함 (100m 는 되고 100.1m 는 안 된다). 양 끝이 모두 송전탑이면 pylonMaxLength")] [Min(0f)] public float maxLength = 100f;
        [Tooltip("송전탑 - 송전탑 전선의 최대 길이 (m)")] [Min(0f)] public float pylonMaxLength = 300f;
        [Tooltip("전선 원단위 길이(m). ceil(길이/이 값)에 costScaleTwentieths/20을 곱해 올림한 나무를 차감")] [Min(0.01f)] public float metersPerCost = 25f;
        [Min(0)] public int costScaleTwentieths = 217; // 20 = original price; ceil(original units * scale / 20).
        [Tooltip("일반 건물(송수신기 포함)에 이을 수 있는 전선 수")] [Min(0)] public int buildingCapacity = 1;
        [Tooltip("송전탑에 이을 수 있는 전선 수 (근접 자동 연결은 세지 않는다)")] [Min(0)] public int pylonCapacity = 4;
        [Tooltip("전선 기둥 Mk1 에 이을 수 있는 전선 수")] [Min(0)] public int poleCapacityMk1 = 4;
        [Tooltip("전선 기둥 Mk2 에 이을 수 있는 전선 수")] [Min(0)] public int poleCapacityMk2 = 7;
        [Tooltip("전선 기둥 Mk3 에 이을 수 있는 전선 수")] [Min(0)] public int poleCapacityMk3 = 10;
        [Tooltip("처짐 비율 (제안값): 처짐(m) = 길이 x 이 값. 단 낮은 쪽 고정점 높이 - groundClearance 를 넘지 않는다 (지표를 뚫지 않는다)")] [Min(0f)] public float sagRatio = 0.03f;
        [Tooltip("전선이 지표 위로 남겨 두는 최소 높이 (m, 제안값)")] [Min(0f)] public float groundClearance = 0.3f;
        [Tooltip("우클릭 철거 선택 거리 (m, 제안값): 시선이 전선 곡선과 이 거리 안이면 그 전선을 고른다")] [Min(0f)] public float pickRadius = 0.6f;
        [Tooltip("전선 도구의 건물 조준 · 빈 땅 클릭 가능 거리 (m, 제안값). 건설 거리(build.buildRange 30m)와 같다")] [Min(0f)] public float aimRange = 30f;
        [Min(1)] public int extractorCapacity = 3;
        [Min(1)] public int hqCapacity = 3;
    }

    /// <summary>
    /// 개발 도구 (5차 1단계). 시간 배속 단계와 하위 스텝 크기. 배속은 <c>Time.timeScale</c> 이 아니라 <see cref="SimulationLoop"/> 가 같은 갱신 순서를 잘게 나눈 스텝으로 여러 번 돌려 만든다
    /// (그래야 총알 · 미사일 · 레이저가 표적을 건너뛰지 않고 게임 시간 결과가 1배와 같다). 에디터와 개발 빌드(<c>UNITY_EDITOR || DEVELOPMENT_BUILD</c>)에서만 동작한다.
    /// </summary>
    [Serializable]
    public class DevToolsConfig
    {
        [Tooltip("개발 도구(시간 배속 등) 사용. 에디터·개발 빌드에서만 의미가 있고 출시 빌드에서는 이 값과 무관하게 꺼진다")] public bool enabled = true;
        [Min(0f)] public float flightSpeed = 40f;
        [Min(1f)] public float flightBoostMultiplier = 10f;
        [Tooltip("시간 배속 단계 (] 키가 다음 단계, [ 키가 이전 단계). 첫 값은 1 이어야 한다")] public int[] timeMultipliers = { 1, 2, 4, 8, 16, 32, 64 };
        [Tooltip("하위 스텝 최대 길이 (게임 초). 1/60 = 1배속 60fps 한 프레임과 같은 스텝. 배속 스텝은 이 길이 이하로 잘게 나뉜다")] [Min(0.001f)] public float maxSubstepSeconds = 1f / 60f;
        [Tooltip("렌더 프레임 하나에서 돌리는 하위 스텝 상한. 넘으면 남은 시간은 버리고(밀리지 않는다) 실제 배속이 낮아진다 - HUD 에 실제 배속이 표시된다")] [Min(1)] public int maxStepsPerFrame = 128;
        [Tooltip("개발용 지표 격자 초기 표시. F10 설정에서 이번 판 동안 바꿀 수 있다. 출시 구성에서는 항상 꺼진다.")]
        public bool showPlanetGrid;
    }

    /// <summary>
    /// 건물 철거 (5차 1단계). 건물을 바라보고 X 를 <see cref="holdSeconds"/> 동안 길게 누르면 철거된다. 설치비는 손상 여부와 상관없이 <see cref="refundRatio"/> 만큼 돌려받고(기본 100%),
    /// 업그레이드에 쓴 비용은 <see cref="upgradeRefundRatio"/> 만큼 돌려받는다 (기본 50%, 추출기 업그레이드가 생기는 2단계부터 쓰인다). 연결된 전선은 지불액을 그대로 돌려받는다.
    /// </summary>
    [Serializable]
    public class DemolishConfig
    {
        [Tooltip("X 를 길게 눌러야 하는 시간 (게임 초). 이보다 짧게 누르고 떼면 취소된다")] [Min(0.05f)] public float holdSeconds = 1f;
        [Tooltip("설치비 회수 비율 (1 = 100%). 손상돼 있어도 같다")] [Range(0f, 1f)] public float refundRatio = 1f;
        [Tooltip("업그레이드에 쓴 비용의 회수 비율 (0.5 = 50%)")] [Range(0f, 1f)] public float upgradeRefundRatio = 0.5f;
    }

    [Serializable]
    public class TransmissionConfig
    {
        [Tooltip("연결 최대 거리 (m): 두 안테나 사이 직선거리, 경계 포함. 행성에 가려지는 연결은 거리 안이어도 끊긴다")] [Min(0f)] public float maxDistance = 15000f;
        [Tooltip("안테나 높이 (m): 안테나 지점 = 건물 위치 + 건물의 위쪽 방향 x 이 값. 송신기/수신기 프리팹의 꼭대기 높이와 같게 둔다")] [Min(0f)] public float antennaHeight = 6f;
        [Tooltip("연결선(시각 효과)의 굵기 (m). 명세의 '가는 발광 선'이라 전선(0.12)과 같은 굵기로 둔다 (송전탑 연결선은 0.1)")] [Min(0.01f)] public float linkWidth = 0.12f;
    }

    /// <summary>
    /// 우주선 (3차 2단계): 1인승 소형 우주선. 우주선 건조소(발사대 모델)에서 E 로 건조(<see cref="buildCost"/>)하고 호출하며, 탑승해서 아케이드식으로 직접 조종한다 (관성 있음).
    /// 로켓의 자동 비행 · 목적지 선택은 없어졌다. '천체 근처'(<see cref="nearAltitude"/> 이내)에서만 가장 가까운 천체의 중력이 적용되고, 속도 상한이 낮고, 수평 자동 보정이 동작한다.
    /// 앞쪽 값은 명세로 정해진 값이고 그 아래 '제안값'은 구현이 정한 값이다 (사람이 조종 느낌을 보고 조정한다). 순수 계산은 <see cref="SpaceshipMath"/>.
    /// 길이는 m, 속도는 m/s, 가속도는 m/s², 각도는 도, 각속도는 도/초.
    /// </summary>
    [Serializable]
    public class SpaceshipConfig
    {
        // ── 명세로 정해진 값 ─────────────────────────────────
        [Tooltip("우주선 건조 비용 (자원). 건조소에서 E 로 건조할 때 즉시 차감한다 (건조소 자체의 건설 비용은 build.launchPadCost). 우주선은 1대만 있다")] [Min(0)] public int buildCost = 2713;
        [Tooltip("탑승 거리 (m): 플레이어가 우주선의 Socket_Board 에서 이 거리 안에 있으면 E 로 탑승한다")] [Min(0f)] public float boardRange = 5f;
        [Tooltip("'천체 근처' 범위 (m, 천체 지표로부터의 고도). 이 안에서는 가장 가까운 천체의 중력이 적용되고, 속도 상한이 아래 nearMaxSpeed 이며, 수평 자동 보정이 동작하고, 그 천체의 지표를 기준으로 속도를 잰다")] [Min(0f)] public float nearAltitude = 500f;
        [Tooltip("천체 근처(지표 500m 이내)의 최고 속도 (m/s, 가장 가까운 천체의 지표 기준 상대 속도)")] [Min(1f)] public float nearMaxSpeed = 150f;
        [Tooltip("천체에서 먼 곳의 최고 속도 (m/s)")] [Min(1f)] public float farMaxSpeed = 600f;
        [Tooltip("부스트(Shift) 최고 속도 배율: 위 두 최고 속도에 곱한다")] [Min(1f)] public float boostSpeedMultiplier = 3f;
        [Tooltip("착륙 성공 최대 경사 (도): 접지 순간 우주선 위쪽 방향과 지표 위쪽 방향이 이루는 각도. 이보다 크면 튕긴다")] [Range(0f, 90f)] public float landingMaxTiltDeg = 25f;
        [Tooltip("착륙 성공 최대 속도 (m/s): 접지 순간 지표 기준 상대 속도. 이보다 빠르면 튕긴다")] [Min(0f)] public float landingMaxSpeed = 10f;
        [Tooltip("감속 보조(X 키로 켜고 끔)의 처음 상태. 켜져 있으면 입력이 없는 축의 속도가 지표(천체 근처) 기준으로 0 에 가까워진다")] public bool assistDefaultOn = true;
        [Tooltip("수평 자동 보정(H 키로 켜고 끔)의 처음 상태. 천체 근처에서 롤 입력이 없으면 기체를 지표에 수평으로 돌려 놓는다")] public bool levelDefaultOn = true;

        // ── 제안값: 추력과 감속 (명세에 없음) ───────────────────
        [Tooltip("앞뒤(W / S) 추력 가속도. 부스트 중에는 boostAccelMultiplier 배")] [Min(0f)] public float forwardAccel = 70f;
        [Tooltip("좌우(A / D) 추력 가속도")] [Min(0f)] public float strafeAccel = 45f;
        [Tooltip("상하(R / F) 추력 가속도. 천체 근처의 중력(보통 22, 우주선은 x gravityScale)보다 커야 이륙한다")] [Min(0f)] public float verticalAccel = 55f;
        [Tooltip("부스트(Shift) 중 추력 가속도 배율")] [Min(1f)] public float boostAccelMultiplier = 2f;
        [Tooltip("감속 보조의 감속 가속도 (축마다). 우주선이 받는 중력(천체 중력 22 x gravityScale)보다 커야 입력이 없을 때 제자리에서 뜬 채 멈춘다")] [Min(0f)] public float assistAccel = 60f;
        [Tooltip("최고 속도를 넘었을 때(부스트를 끄거나 천체 근처로 들어올 때) 속도를 줄이는 가속도")] [Min(0f)] public float overspeedDecel = 120f;

        // ── 제안값: 회전 (명세에 없음) ─────────────────────────
        [Tooltip("마우스 감도: 마우스 1픽셀당 기체가 돌려는 각도 (도)")] [Min(0f)] public float lookSensitivity = 0.12f;
        [Tooltip("마우스로 돌리는 피치 · 요의 최대 각속도 (도/초)")] [Min(1f)] public float maxTurnRate = 110f;
        [Tooltip("Q / E 롤 각속도 (도/초)")] [Min(1f)] public float rollRate = 100f;
        [Tooltip("회전 반응 속도 (1/초): 클수록 마우스를 따라 바로 돌고 작을수록 관성이 크다")] [Min(0.1f)] public float turnResponse = 9f;
        [Tooltip("수평 자동 보정이 롤을 되돌리는 각속도 (도/초)")] [Min(0f)] public float levelRate = 70f;

        // ── 제안값: 착륙 다리 · 착륙 · 튕김 (명세에 없음) ─────────────
        [Min(0)] public float autoLandMaxAltitude = 100f;
        [Min(.1f)] public float autoLandDescentSpeed = 4f;
        [Min(.1f)] public float takeoffHeight = 5f;
        [Min(.1f)] public float altitudeHoldAcceleration = 80f;
        [Min(.1f)] public float altitudeHoldResponse = 4f;
        [Min(.01f)] public float hullRadius = 2f;
        [Min(.001f)] public float collisionSkin = .05f;
        [Tooltip("착륙 다리를 펼치기 시작하는 고도 (m, 지표 위 우주선 원점). 이보다 낮아지면 다리가 펼쳐진다")] [Min(0f)] public float gearDeployAltitude = 60f;
        [Tooltip("착륙 다리를 접기 시작하는 고도 (m). 이보다 높아지면 다리가 접힌다 (펼치는 고도보다 높게 두어 경계에서 깜박이지 않게 한다)")] [Min(0f)] public float gearRetractAltitude = 85f;
        [Tooltip("착륙 다리가 완전히 펼쳐지거나 접히는 데 걸리는 시간 (초)")] [Min(0.05f)] public float gearFoldSeconds = 1.4f;
        [Tooltip("착륙 다리를 접는 각도 (도, 다리 노드의 로컬 X 둘레). 아트 manifest 의 gear_fold_degrees(82) 크기이고 방향(부호)은 발이 올라가는 쪽으로 코드가 정한다")] [Range(0f, 120f)] public float gearFoldDegrees = 82f;
        [Tooltip("착륙에 실패(경사나 속도 초과)해 튕길 때 지표 위쪽으로 튀어 오르는 속도 (m/s). 피해는 없다")] [Min(0f)] public float bounceSpeed = 5f;
        [Tooltip("튕긴 뒤 조종 입력이 잠기는 시간 (초). 이 동안 우주선은 감속 보조로 멈춘다")] [Min(0f)] public float bounceLockSeconds = 0.6f;
        [Tooltip("착륙에 성공한 뒤 기체를 지표에 수평으로 앉히는 시간 (초)")] [Min(0.05f)] public float settleSeconds = 0.5f;

        // ── 제안값: 배치 (명세에 없음) ────────────────────────
        [Tooltip("건조소 갑판의 윗면 높이 (m, 건조소 원점 기준). 건조소 위에 앉은 우주선의 원점이 이 높이에 온다. 모델 갑판 윗면(0.93~1.1m)에 맞춘 값이고 건조소 콜라이더도 이 높이까지다 (플레이어가 점프로 올라서 우주선 옆에 설 수 있게)")] [Min(0f)] public float shipyardDeckHeight = 1.1f;
        [Tooltip("착륙한 우주선의 점유 반경 (m). 우주선 위치에서 이 거리 + 새 건물 점유 반경 + 여백 안에는 건물을 지을 수 없다 (모델 10m x 14m 의 모서리까지 약 8.6m). 날고 있는 우주선은 건물과 충돌하지 않는다")] [Min(0f)] public float footprintRadius = 8.7f;

        // ── 제안값: 카메라 (명세에 없음) ───────────────────────
        [Tooltip("3인칭 추적 카메라: 기체 뒤 거리 (m)")] [Min(1f)] public float chaseDistance = 26f;
        [Tooltip("3인칭 추적 카메라: 기체 위 높이 (m)")] [Min(0f)] public float chaseHeight = 7f;
        [Tooltip("3인칭 추적 카메라 시야각 (도)")] [Range(20f, 120f)] public float chaseFov = 70f;
        [Tooltip("조종석 1인칭(V) 시야각 (도)")] [Range(20f, 120f)] public float cockpitFov = 85f;
        [Tooltip("추적 카메라가 기체를 따라가는 반응 속도 (1/초): 클수록 바짝 따라온다")] [Min(0.1f)] public float cameraFollowRate = 7f;

        // ── 제안값: 배기 · 세계 경계 (명세에 없음) ────────────────
        [Tooltip("배기 효과의 초당 입자 수 최댓값 (추력 100% 일 때, 배기구 하나당). 추력에 비례해 줄어든다")] [Min(0f)] public float exhaustMaxRate = 140f;
        [Tooltip("세계 중심에서 이 거리(m)를 넘으면 우주선이 더 나가지 못한다 (부드러운 경계: 넘어서려는 속도 성분을 없앤다). 좌표 정밀도(float 한 칸)를 지키기 위한 임시 경계다 - 보고서의 '먼 거리 이동' 방안 참고")] [Min(1000f)] public float worldLimit = 40000f;
        public int buildWood = 1085;
        [Min(1)] public float maxHitPoints = 500f;
        [Min(0)] public float impactSafeSpeed = 10f, impactDamagePerSpeed = 2f;
        [Range(0, 1)] public float rebuildRatio = .5f;
        [Min(0)] public int repairReferenceTotal = 250, repairReferenceWood = 100;

        // ── 9차 6단계: 비행 조정 (클래스 끝에 붙인다: 에셋 YAML 키 순서를 지킨다) ──
        [Tooltip("우주선에 작용하는 천체 중력의 배율 (0.7 = 70%). 천체 근처(nearAltitude 이내)에서 천체 중력 x 이 값이 낙하 가속도다 (중력 22 이면 15.4). 플레이어 · 파편의 중력은 바뀌지 않는다")] [Min(0f)] public float gravityScale = 0.7f;
        [Tooltip("고도 자동 유지(C 키 · F10 설정)의 처음 상태. 꺼져 있으면 입력이 없을 때 감속 보조가 우주선을 멈춰 세우고 감속 보조를 끄면 중력으로 떨어지는 7차와 같은 비행이다 (Space 이륙은 이 옵션과 무관하게 이륙 높이까지 올라간다). 사용자가 설정에서 고른 값이 저장돼 있으면 그 값이 쓰인다")] public bool altitudeHoldDefaultOn = false;
    }

    [Serializable]
    public class BuildConfig
    {
        [Tooltip("플레이어로부터 건설/선택 가능한 최대 거리 (m)")] public float buildRange = 30f;
        [Tooltip("건물별 점유 반경과 여백 (에셋 연결 3단계). 예전의 전역 최소 간격 8m 를 대신한다")] public FootprintConfig footprint = new FootprintConfig();
        public int extractorCost = 651;
        public int turretCost = 868;
        [Tooltip("미사일 발사대 건설 비용 (2차 4단계)")] public int missileLauncherCost = 1302;
        [Tooltip("레이저 건설 비용 (2차 4단계)")] public int laserCost = 1085;
        [Tooltip("보호막 발생기 건설 비용 (2차 4단계)")] public int shieldGeneratorCost = 1628;
        [Tooltip("레이더 건설 비용 (2차 5단계)")] public int radarCost = 977;
        [Tooltip("송전탑 건설 비용 총점. 나무 성분은 pylonWood, 광석은 차액")] public int pylonCost = 760;
        [Tooltip("우주선 건조소 건설 비용 총점. 별도 우주선 건조 비용은 spaceship.buildCost")] public int launchPadCost = 1085;
        [Tooltip("송신기 건설 비용 총점")] public int transmitterCost = 2170;
        [Tooltip("수신기 건설 비용 총점")] public int receiverCost = 2170;
        [Tooltip("전선 기둥 Mk1 건설 비용 (3차 3단계, 제안값 - 사람이 정한다). 연결 4개. Mk1 < Mk2 < Mk3. 전선 비용은 wire의 길이 단위·배율 설정 사용")] public int wirePoleMk1Cost = 217;
        [Tooltip("전선 기둥 Mk2 건설 비용 (3차 3단계, 제안값). 연결 7개")] public int wirePoleMk2Cost = 434;
        [Tooltip("전선 기둥 Mk3 건설 비용 (3차 3단계, 제안값). 연결 10개")] public int wirePoleMk3Cost = 760;
        public int extractorTier2Cost = 2604;
        public int extractorTier3Cost = 7812;
        public int extractorWood = 217, extractorTier2Wood = 868, extractorTier3Wood = 2604;
        public int turretWood = 217, missileLauncherWood = 217, laserWood = 109, shieldGeneratorWood = 326;
        public int radarWood = 326, pylonWood = 543, launchPadWood = 651, transmitterWood = 434, receiverWood = 434;
        public int wirePoleMk1Wood = 163, wirePoleMk2Wood = 326, wirePoleMk3Wood = 543;
    }

    /// <summary>
    /// 플레이어 모델(Humanoid)의 자세와 권총 위치 (에셋 연결 5단계). 모델은 T 자세로 가져와지므로 시작할 때 팔 뼈만 돌려 양팔을 내린 차렷 자세로 만든다.
    /// 1인칭에서는 몸체 메시를 숨기고(그림자는 유지) 권총을 카메라 앞에 고정한다: 총구가 카메라 기준 (오른쪽, 아래, 앞) 위치에 온다 (사격 궤적도 여기서 시작한다).
    /// 3인칭에서는 권총이 오른손 뼈에 붙는다 (Socket_Grip 이 손바닥).
    /// </summary>
    [Serializable]
    public class AvatarConfig
    {
        [Tooltip("차렷 자세에서 팔이 몸 바깥쪽으로 벌어지는 각도 (도). 0 이면 팔이 곧게 내려가 두꺼운 우주복 몸통에 파고든다")] [Range(0f, 45f)] public float armSpreadDegrees = 10f;
        [Tooltip("1인칭에서 권총 총구가 카메라 기준 오른쪽으로 떨어진 거리 (m)")] public float firstPersonPistolRight = 0.18f;
        [Tooltip("1인칭에서 권총 총구가 카메라 기준 아래쪽으로 떨어진 거리 (m)")] public float firstPersonPistolDown = 0.15f;
        [Tooltip("1인칭에서 권총 총구가 카메라 앞쪽으로 떨어진 거리 (m)")] public float firstPersonPistolForward = 0.6f;
    }

    /// <summary>
    /// 기계 부품의 움직임 속도 (에셋 연결 4단계). 추출기 모델의 드릴 · 기어 · 보조 드릴은 로컬 Z 축으로 돌고, 피스톤 슬라이더는 로컬 Z 축으로 왕복하며,
    /// 레이더 접시는 로컬 Z 축으로 천천히 돈다. 속도는 전력에 비례한다: 추출기는 전력망 충족률, 레이더는 전력 효율 (0 이면 멈춘다).
    /// 피스톤 행정 거리는 아트 쪽 manifest 의 linear_actuators stroke 를 모델별로 프리팹에 담아 둔다 (Lv1~5 0.47 / 0.69 / 0.91 / 1.13 / 1.35m).
    /// </summary>
    [Serializable]
    public class MotionConfig
    {
        [Tooltip("추출기 드릴(Drill) 회전 속도 (도/초, 충족률 100% 일 때)")] [Min(0f)] public float drillDegPerSecond = 120f;
        [Tooltip("추출기 기어(Gear) 회전 속도 (도/초). 드릴과 반대 방향으로 돈다")] [Min(0f)] public float gearDegPerSecond = 60f;
        [Tooltip("Lv5 보조 드릴(AuxDrill) 회전 속도 (도/초). 주 드릴과 반대 방향으로 돈다")] [Min(0f)] public float auxDrillDegPerSecond = 180f;
        [Tooltip("피스톤 슬라이더 왕복 횟수 (회/초, 충족률 100% 일 때). 피스톤마다 반 주기씩 어긋난다")] [Min(0f)] public float pistonCyclesPerSecond = 0.5f;
        [Tooltip("레이더 접시(Radar_Dish) 회전 속도 (도/초, 전력 효율 100% 일 때). 천천히 돈다 (24초에 한 바퀴)")] [Min(0f)] public float radarDishDegPerSecond = 15f;
    }

    /// <summary>
    /// 건물별 점유 반경 (에셋 연결 3단계). 건물 모델이 커져서(발사대 15m x 15m, 추출기 Lv5 24m x 17.8m) 전역 최소 간격 8m 로는 모델끼리 겹치므로, 건물마다 반경을 둔다.
    /// 반경 = 건물 위치(모델 원점)에서 모델 바닥 네 모서리까지의 거리를 0.1m 단위로 올린 값이다 (3차 3단계: 예전에는 건물 옆 자동 전선 기둥의 끝과 비교해 큰 값을 썼는데 자동 기둥이 없어졌다).
    /// 그래서 건물을 어느 방향으로 돌려 놓아도 모델이 이 원 안에 든다.
    /// 새 건물을 지으려면 기존 건물과의 중심 거리가 '두 반경의 합 + <see cref="gap"/>' 이상이어야 하고, 추출기를 올리면 다음 레벨의 반경으로 같은 검사를 한다.
    /// </summary>
    [Serializable]
    public class FootprintConfig
    {
        [Tooltip("두 건물의 점유 원 사이에 두는 여백 (m). 플레이어(지름 0.8m)가 건물 사이를 지나다닐 틈이다")] [Min(0f)] public float gap = 1.0f;
        [Tooltip("추출기 레벨 1~5 의 점유 반경 (m, 3차 3단계에서 자동 전선 기둥이 없어져 모델 바닥 모서리만 본다). 모델 바닥 8x5.92 / 11x8.14 / 14x10.36 / 18x13.32 / 24x17.76: 원점에서 모서리까지 4.98 / 6.84 / 8.71 / 11.20 / 14.93m")] public float[] extractorByLevel = { 5.0f, 6.9f, 8.8f, 11.2f, 15.0f };
        [Tooltip("포탑 (모델 바닥 2.88x3.01 - 전원 단자 지주가 붙어 넓어졌다, 원점에서 모서리까지 2.58m)")] [Min(0f)] public float turret = 2.6f;
        [Tooltip("미사일 발사대 (2.89x2.23, 원점에서 모서리까지 2.08m)")] [Min(0f)] public float missileLauncher = 2.1f;
        [Tooltip("레이저 (3.14x2.56, 원점에서 모서리까지 2.26m)")] [Min(0f)] public float laser = 2.3f;
        [Tooltip("보호막 발생기 (2.9x2.9, 원점에서 모서리까지 2.05m)")] [Min(0f)] public float shieldGenerator = 2.1f;
        [Tooltip("레이더 (8.12x7.36, 원점에서 모서리까지 5.65m - 모델이 앞뒤로 치우쳐 있다)")] [Min(0f)] public float radar = 5.7f;
        [Tooltip("송전탑 (5.5x3.12, 원점에서 모서리까지 3.16m)")] [Min(0f)] public float pylon = 3.2f;
        [Tooltip("우주선 건조소 (15x15, 모서리 10.6m)")] [Min(0f)] public float launchPad = 10.7f;
        [Tooltip("송신기 (3.24x3.24, 원점에서 모서리까지 2.29m)")] [Min(0f)] public float transmitter = 2.3f;
        [Tooltip("수신기 (3.56x3.24, 원점에서 모서리까지 2.41m)")] [Min(0f)] public float receiver = 2.5f;
        [Tooltip("전선 기둥 Mk1~Mk3 (3차 3단계, 같은 모델 0.70x0.68m, 원점에서 모서리까지 0.49m)")] [Min(0f)] public float wirePole = 0.5f;
        [Min(0f)] public float nukeSilo = 7.1f;
        [Min(0f)] public float headquarters = 5.7f;

        /// <summary>건물 종류(와 추출기 레벨)의 점유 반경. 추출기 레벨은 1~5 로 맞춘다.</summary>
        public float RadiusOf(BuildingKind kind, int extractorLevel = 1)
        {
            switch (kind)
            {
                case BuildingKind.Extractor:
                    if (extractorByLevel == null || extractorByLevel.Length == 0) return 0f;
                    return extractorByLevel[0];
                case BuildingKind.ExtractorTier2:
                    return extractorByLevel != null && extractorByLevel.Length > 0 ? extractorByLevel[Mathf.Min(2, extractorByLevel.Length - 1)] : 0;
                case BuildingKind.ExtractorTier3:
                    return extractorByLevel != null && extractorByLevel.Length > 0 ? extractorByLevel[Mathf.Min(4, extractorByLevel.Length - 1)] : 0;
                case BuildingKind.NukeSilo: return nukeSilo;
                case BuildingKind.Headquarters: return headquarters;
                case BuildingKind.Turret: return turret;
                case BuildingKind.MissileLauncher: return missileLauncher;
                case BuildingKind.Laser: return laser;
                case BuildingKind.ShieldGenerator: return shieldGenerator;
                case BuildingKind.Radar: return radar;
                case BuildingKind.Pylon: return pylon;
                case BuildingKind.LaunchPad: return launchPad;
                case BuildingKind.Transmitter: return transmitter;
                case BuildingKind.Receiver: return receiver;
                case BuildingKind.WirePoleMk1:
                case BuildingKind.WirePoleMk2:
                case BuildingKind.WirePoleMk3: return wirePole;
                default: return turret;
            }
        }
    }

    [Serializable]
    public class EconomyConfig
    {
        public int startingResources = 684;
        public int startingWood = 250;
    }

    [Serializable]
    public class FxConfig
    {
        public float tracerSeconds = 0.06f;
        public float tracerWidth = 0.07f;
        [Tooltip("포탑 예광 유지 시간 (초). 권총의 tracerSeconds 와 별도")] [Min(0.01f)] public float defenseTracerSeconds = 0.15f;
        [Tooltip("포탑 예광 굵기 (m). 300m 교전에서도 궤적을 볼 수 있게 한다")] [Min(0.01f)] public float defenseTracerWidth = 0.35f;
        [Tooltip("포탑 총구 섬광 입자 수")] [Min(1)] public int muzzleFlashParticles = 8;
        [Tooltip("포탑 총구 섬광 지속 시간 (초)")] [Min(0.01f)] public float muzzleFlashSeconds = 0.1f;
        [Tooltip("포탑 총구 섬광 입자 크기 (m)")] [Min(0.01f)] public float muzzleFlashSize = 0.8f;
        [Tooltip("포탑 총구 섬광 입자 속도 (m/s)")] [Min(0f)] public float muzzleFlashSpeed = 5f;
        [Tooltip("포탑 총구 섬광 방향의 옆 퍼짐 비율")] [Range(0f, 1f)] public float muzzleFlashSpread = 0.35f;
        [Tooltip("포탑 총구 섬광 색 (기존 우주선 배기 더하기 재질과 곱해짐)")] public Color muzzleFlashColor = new Color(1f, 0.65f, 0.15f, 1f);
        [Tooltip("운석 격추 폭발 입자 수")] [Min(1)] public int meteorBurstParticles = 24;
        [Tooltip("운석 격추 폭발 지속 시간 (초)")] [Min(0.01f)] public float meteorBurstSeconds = 0.8f;
        [Tooltip("운석 격추 폭발 입자 크기 (m)")] [Min(0.01f)] public float meteorBurstSize = 2.5f;
        [Tooltip("운석 격추 폭발 입자 확산 속도 (m/s)")] [Min(0f)] public float meteorBurstSpeed = 18f;
        [Tooltip("운석 반지름 대비 격추 입자의 최초 배치 반경")] [Min(0f)] public float meteorBurstRadiusMultiplier = 1f;
        [Tooltip("운석 격추 폭발 색")] public Color meteorBurstColor = new Color(1f, 0.35f, 0.06f, 1f);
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
        [Tooltip("별 배경 구 반지름 (m). 카메라 far clip(60000)보다 작고 행성(반지름 6000m, 반대편까지 약 2만 m)보다 멀어야 한다")] public float starRadius = 30000f;
    }

    /// <summary>
    /// 전역 HUD (2차 10단계). 화면 우상단(웨이브 패널 아래)의 상태 패널 - 현재 천체 · 낙하 허용 구역 반경 · 탐지 운석 수 · 보호막 상태.
    /// (로켓 목적지 선택 화면의 배치 값 19개는 3차 2단계에서 화면과 함께 없어졌다.)
    /// 이 단계에서 새로 생긴 배치 값(여백 · 간격 · 글자 크기 · 바탕 불투명도 · 최소 가로)은 전부 여기에 있다 (이전 단계에서 정해 <see cref="HudLayout"/> 로 옮긴 기존 패널 위치 · 크기는 제외).
    /// 길이 값은 모두 참조 해상도(1920x1080) 기준 캔버스 픽셀이다 (CanvasScaler 가 실제 해상도에 맞춰 늘리고 줄인다).
    /// </summary>
    [Serializable]
    public class HudConfig
    {
        /// <summary>
        /// <see cref="shieldListMaxLines"/> 의 허용 한계. 상태 패널은 줄이 많을수록 아래로 자라 십자선 오른쪽의 조준 건물 정보 패널과 만나는데,
        /// 1920x1080 캔버스에서 목록 5줄(패널 최대 10줄)까지가 조준 패널(y 460~)과 겹치지 않는 가장 큰 값이다 (y 124~440). 6줄부터는 겹친다 (HudLayoutTests 가 0~5 전부에서 4개 해상도의 겹침 0 을 단정한다).
        /// </summary>
        public const int ShieldListLimit = 5;

        [Tooltip("운석 이벤트 패널 글자 크기")] [Range(10, 40)] public int waveFontSize = 24;

        [Tooltip("보호막 재가동 목록의 최대 줄 수 (0~5). 재가동 중인 보호막이 이보다 많으면 남은 시간이 짧은 순서로 이만큼만 보이고 나머지는 '외 k기' 한 줄로 줄인다. 5 가 넘는 값은 5 로 본다 - 6줄부터 상태 패널이 조준 건물 정보 패널과 겹친다")] [Range(0, ShieldListLimit)] public int shieldListMaxLines = 4;
        [Tooltip("상태 패널 최소 가로 (px). 패널은 가장 긴 줄의 글자를 잰 너비에 맞춰 이 값과 아래 최대 가로 사이에서 늘고 줄어든다 (보호막이 없으면 낙하 구역 줄(약 520px)이 가장 길다)")] [Min(200f)] public float statusPanelWidth = 580f;
        [Tooltip("상태 패널 최대 가로 (px). 보호막 요약이 가동 · 재가동 · 무전력 · 가장 낮은 체력을 다 담는 가장 긴 경우(약 750px + 여백 32)가 들어가는 너비")] [Min(200f)] public float statusPanelMaxWidth = 800f;
        [Tooltip("상태 패널 한 줄 높이 (px)")] [Min(12f)] public float statusRowHeight = 30f;
        [Tooltip("상태 패널 글자 크기")] [Range(10, 40)] public int statusFontSize = 21;

        // ── 배치 값 (2차 10단계 수정 라운드 11: 코드에 박혀 있던 상수를 설정으로 옮겼다. 값은 그대로) ──
        [Tooltip("상태 패널 안쪽 위아래 여백 (px)")] [Min(0f)] public float statusPadding = 8f;
        [Tooltip("상태 패널 좌우 여백의 합 (px). 글자는 왼쪽에서 이 값의 절반 떨어져 시작하고 글자 상자 가로 = 패널 가로 - 이 값")] [Min(0f)] public float statusSidePadding = 32f;
        [Tooltip("상태 패널과 그 위 웨이브 패널 사이 간격 (px)")] [Min(0f)] public float statusGap = 8f;
        [Tooltip("상태 패널 가로를 가장 긴 줄의 글자 너비에 맞출 때 더하는 오차 여유 (px). 폰트마다 잰 너비가 조금씩 달라서 둔다")] [Min(0f)] public float statusWidthSlack = 4f;
        [Tooltip("상태 패널 바탕 불투명도 (0~1). 다른 패널(0.55)보다 진하다 - 이 패널이 탐지 운석 마커가 그려지는 하늘 위쪽을 덮어서 마커 글자가 줄 글자와 겹쳐 보이지 않게 한다")] [Range(0f, 1f)] public float statusBackgroundAlpha = 0.9f;

        [Tooltip("탐지 마커(마름모+라벨)가 HUD 패널과 화면 가장자리에서 띄우는 여백 (캔버스 px). 패널에 가리면 가까운 빈 자리로 옮기고 실제 운석 위치로 연결선을 남긴다")] [Min(0f)] public float markerAvoidancePadding = 8f;
        [Tooltip("패널 밖으로 옮긴 탐지 마커에서 실제 운석 투영점으로 잇는 선의 굵기 (캔버스 px)")] [Min(0f)] public float markerLeaderWidth = 1.5f;

        /// <summary>실제로 쓰는 보호막 목록 줄 수: <see cref="shieldListMaxLines"/> 를 0~<see cref="ShieldListLimit"/> 로 자른 값 (에셋을 손으로 고쳐 범위를 넘겨도 배치 보장이 깨지지 않게)</summary>
        public int ShieldListLines => shieldListMaxLines < 0 ? 0 : (shieldListMaxLines > ShieldListLimit ? ShieldListLimit : shieldListMaxLines);
    }
}
