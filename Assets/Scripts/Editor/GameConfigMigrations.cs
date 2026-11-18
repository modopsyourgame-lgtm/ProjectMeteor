using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    /// <summary>
    /// GameConfig 에셋 마이그레이션. PrototypeBuilder 는 이미 있는 GameConfig.asset 을 덮어쓰지 않으므로(밸런스 수정 보존),
    /// 코드의 기존 필드 기본값을 바꿀 때는 여기에 "이 버전으로 올릴 때 바꿀 필드들"을 한 항목으로 추가한다.
    ///  - 에셋의 schemaVersion 보다 큰 항목만 순서대로 적용하고 schemaVersion 을 올린다. 적용한 뒤 사용자가 값을 고쳐도 다시 덮어쓰지 않는다.
    ///  - 새로 만든 에셋(schemaVersion 0)도 같은 경로를 탄다. 항목이 쓰는 값은 코드 기본값과 같아야 하고, 테스트가 이를 확인한다.
    ///  - 새 필드는 값 때문에는 마이그레이션이 필요 없다(필드 초기값이 쓰인다). 이미 있는 필드의 값을 바꿀 때 항목을 만든다.
    ///    다만 새 필드를 에셋 파일에 실제로 직렬화해 두려면(3단계 turret.defaultTargetMode) 에셋이 다시 저장돼야 하므로, 새 필드를 값 그대로 대입하는 항목을 하나 둔다.
    /// 다음 단계들도 이 장치를 재사용한다: 항목을 맨 뒤에 추가(버전 +1)하고 코드 기본값도 같은 값으로 바꾼다.
    /// </summary>
    public static class GameConfigMigrations
    {
        public sealed class Step
        {
            public readonly int Version;
            public readonly string Description;
            public readonly Action<GameConfig> Apply;

            public Step(int version, string description, Action<GameConfig> apply)
            {
                Version = version;
                Description = description;
                Apply = apply;
            }
        }

        static readonly int[] Phase11NestGroupSizes = { 1, 2, 2, 2, 2, 3, 3, 3, 4, 4, 4 };
        static readonly int[] Phase11NativePopulationCaps = { 2, 5, 9, 14, 18, 22, 26, 30, 34, 38, 42 };
        const float Phase11InsectDamage = .36f;

        /// <summary>버전 1부터 연속 번호로, 오름차순</summary>
        public static readonly IReadOnlyList<Step> Steps = new[]
        {
            new Step(1, "2차 1B단계: 행성 반지름 150 -> 6000m, 별 배경 구 반지름 1500 -> 30000m", c =>
            {
                c.planet.radius = 6000f;
                c.fx.starRadius = 30000f;
            }),
            new Step(2, "2차 2단계: 운석 생성 고도 200 -> 8000m (낙하 구역 dropZone 그룹은 새 필드라 코드 기본값 startRadius 300 / maxReachSeconds 5400 / Linear 이 쓰인다)", c =>
            {
                c.wave.spawnAltitude = 8000f;
            }),
            new Step(3, "2차 3단계: 새 필드 turret.defaultTargetMode (새 포탑의 기본 조준 기준) = Nearest. 새 필드라 값 변경은 없지만, 이 항목이 에셋을 다시 저장하게 해서 필드가 에셋 파일에 실제로 직렬화되게 한다", c =>
            {
                c.turret.defaultTargetMode = TurretTargetMode.Nearest;
            }),
            new Step(4, "2차 4단계: 새 그룹 missileLauncher / laser / shield (shield 의 돔 연출 필드 hitFlashSeconds / hitFlashEmissionBoost / hitFlashAlphaBoost / lowHealthAlphaScale / lowHealthEmissionScale 포함) 와 build 의 비용 필드 3개 (missileLauncherCost / laserCost / shieldGeneratorCost). 모두 새 필드라 기존 값 변경은 없고, 코드 기본값을 그대로 대입해 에셋 파일에 실제로 직렬화되게 한다", c =>
            {
                c.missileLauncher = new MissileLauncherConfig();
                c.laser = new LaserConfig();
                c.shield = new ShieldConfig();
                var build = new BuildConfig();
                c.build.missileLauncherCost = build.missileLauncherCost;
                c.build.laserCost = build.laserCost;
                c.build.shieldGeneratorCost = build.shieldGeneratorCost;
            }),
            new Step(5, "2차 5단계: 새 그룹 detection (기본 탐지 고도 500 / 최대 7500 / 마커 설정) · radar (소비전력 10 / 담당 반경 1500 / 레이더당 +1000) 와 build.radarCost (90). 모두 새 필드라 기존 값 변경은 없고, 코드 기본값을 그대로 대입해 에셋 파일에 실제로 직렬화되게 한다", c =>
            {
                c.detection = new DetectionConfig();
                c.radar = new RadarConfig();
                c.build.radarCost = new BuildConfig().radarCost;
            }),
            new Step(6, "2차 6단계: 새 그룹 pylon (송전탑 연결 반경 60 / 연결선 굵기 0.1) 과 build.pylonCost (70). 모두 새 필드라 기존 값 변경은 없고, 코드 기본값을 그대로 대입해 에셋 파일에 실제로 직렬화되게 한다", c =>
            {
                c.pylon = new PylonConfig();
                c.build.pylonCost = new BuildConfig().pylonCost;
            }),
            new Step(7, "2차 7단계: 새 그룹 asteroid (소행성 반지름 150 / 표면 중력 22 / 궤도 2개[낮은 궤도 고도 2500m · 주기 1200초 · 기울기 25도 · 승교점 0도, 높은 궤도 고도 6000m · 주기 2400초 · 기울기 65도 · 승교점 90도] / 소행성 5개[낮은 궤도 위상 0·120·240, 높은 궤도 위상 0·180] / 메시 분할 256x128). 모두 새 필드라 기존 값 변경은 없고, 코드 기본값을 그대로 대입해 에셋 파일에 실제로 직렬화되게 한다", c =>
            {
                c.asteroid = new AsteroidConfig();
            }),
            new Step(8, "2차 8단계 (로켓 그룹은 3차 2단계에서 없어졌다 - 지금은 발사대 건설 비용만 대입): 새 그룹 rocket (발사 비용 150 / 비행 시간 20초 / 이륙 · 착륙 구간 각 15% / 이륙 · 착륙 높이 60m / 착륙 뒤 내려놓는 거리 8m / requireDestinationPad false / 행성 · 소행성 기본 착륙 지점 / 반대편 경로 휨 시작 각도 160도) 와 build.launchPadCost (100). 모두 새 필드라 기존 값 변경은 없고, 코드 기본값을 그대로 대입해 에셋 파일에 실제로 직렬화되게 한다", c =>
            {
                c.build.launchPadCost = new BuildConfig().launchPadCost;
            }),
            new Step(9, "2차 9단계: 새 그룹 transmission (송신기-수신기 연결 최대 거리 9000m / 안테나 높이 6m / 연결선 굵기 0.12m), asteroid.extractorOutputMultiplier (소행성 위 추출기 출력 배율 0.5), build.transmitterCost / receiverCost (각 200). 모두 새 필드라 기존 값 변경은 없고(소행성 그룹의 사용자 값은 보존하고 새 필드만 대입), 코드 기본값을 그대로 대입해 에셋 파일에 실제로 직렬화되게 한다", c =>
            {
                c.transmission = new TransmissionConfig();
                c.asteroid.extractorOutputMultiplier = new AsteroidConfig().extractorOutputMultiplier;
                var build = new BuildConfig();
                c.build.transmitterCost = build.transmitterCost;
                c.build.receiverCost = build.receiverCost;
            }),
            new Step(10, "2차 10단계: 새 그룹 hud (보호막 재가동 목록 최대 줄 수 4 / 상태 패널 가로 580~800 · 줄 높이 30 · 글자 크기 21 / 로켓 목적지 표의 열 간격 36 · 줄 간격 6 / 패널 여백 · 간격 · 글자 크기 · 바탕 불투명도 등 배치 값 22개). 모두 새 필드라 기존 값 변경은 없고, 코드 기본값을 그대로 대입해 에셋 파일에 실제로 직렬화되게 한다", c =>
            {
                c.hud = new HudConfig();
            }),
            new Step(11, "에셋 연결 3단계 (로켓 착륙 거리 부분은 3차 2단계에서 로켓 그룹과 함께 없어졌다): 새 그룹 build.footprint (건물별 점유 반경 = 모델 바닥의 절반 대각선과 전선 기둥 끝 중 큰 값, 여백 1.0m) - 전역 최소 간격 build.minSpacing(8m)은 필드가 없어졌다(에셋 파일에서는 다시 저장될 때 사라진다). (이 단계는 로켓 착륙 거리 rocket.landingOffsetMeters 도 8 -> 13m 로 바꿨지만 로켓 그룹이 3차 2단계에서 없어지며 그 부분을 뺐다)", c =>
            {
                c.build.footprint = new FootprintConfig();
            }),
            new Step(12, "에셋 연결 4단계: 새 그룹 motion (추출기 드릴 120 / 기어 60 / 보조 드릴 180 도/초, 피스톤 왕복 0.5 회/초, 레이더 접시 15 도/초). 모두 새 필드라 기존 값 변경은 없고, 코드 기본값을 그대로 대입해 에셋 파일에 실제로 직렬화되게 한다", c =>
            {
                c.motion = new MotionConfig();
            }),
            new Step(13, "에셋 연결 5단계: 새 그룹 avatar (차렷 자세 팔 벌림 10도, 1인칭 권총 총구 위치 카메라 기준 오른쪽 0.18 / 아래 0.15 / 앞 0.6m). 모두 새 필드라 기존 값 변경은 없고, 코드 기본값을 그대로 대입해 에셋 파일에 실제로 직렬화되게 한다", c =>
            {
                c.avatar = new AvatarConfig();
            }),
            new Step(14, "3차 1단계: 수정된 아트 모델(전원 단자 지주가 붙어 포탑 바닥이 넓어졌다)에 맞춰 포탑 점유 반경 2.5 -> 2.6m (원점에서 모델 바닥 모서리까지 2.58m). 옛 기본값 2.5 그대로인 에셋만 바꾸고 사용자가 고친 값은 보존한다. 나머지 점유 반경은 새 모델 기준으로 다시 계산해도 그대로다", c =>
            {
                if (Mathf.Approximately(c.build.footprint.turret, 2.5f)) c.build.footprint.turret = new FootprintConfig().turret;
            }),
            new Step(15, "3차 2단계: 새 그룹 spaceship (건조 비용 250 / 탑승 거리 5m / 천체 근처 500m / 근처 최고 속도 150 · 먼 곳 600 · 부스트 x3 / 착륙 경사 25도 · 속도 10m/s / 감속 보조 · 수평 보정 기본 켬 / 추력 · 회전 · 착륙 다리 · 카메라 제안값). 로켓 그룹(rocket)과 로켓 목적지 선택 화면의 HUD 설정 19개(hud.rocket*)는 필드가 없어져 에셋을 다시 저장할 때 사라진다 (마이그레이션이 필요 없다). 새 그룹이라 기존 사용자 값은 없고 코드 기본값을 대입해 에셋 파일에 실제로 직렬화되게 한다", c =>
            {
                c.spaceship = new SpaceshipConfig();
            }),
            new Step(16, "3차 3단계 (전선 개편): 새 그룹 wire (최대 길이 100m · 송전탑끼리 300m · 25m 당 자원 1(올림) · 연결 수 건물 1 / 송전탑 4 / 기둥 Mk1~3 = 4 · 7 · 10 · 처짐 3% · 지상 여유 0.3m · 철거 선택 0.6m · 조준 30m), 전선 기둥 Mk1~3 건설 비용 20 / 40 / 70, 기둥 점유 반경 0.5m. " +
                         "자동 전선 기둥이 없어져 점유 반경은 모델 바닥 모서리만 본다: 추출기 Lv1 5.4 -> 5.0, 미사일 발사대 2.5 -> 2.1, 레이저 2.7 -> 2.3, 보호막 발생기 2.8 -> 2.1, 송신기 3.0 -> 2.3, 수신기 3.2 -> 2.5m (옛 기본값 그대로인 필드만 바꾸고 사용자가 고친 값은 보존한다)", c =>
            {
                c.wire = new WireConfig();
                var costs = new BuildConfig();
                c.build.wirePoleMk1Cost = costs.wirePoleMk1Cost;
                c.build.wirePoleMk2Cost = costs.wirePoleMk2Cost;
                c.build.wirePoleMk3Cost = costs.wirePoleMk3Cost;

                FootprintConfig footprint = c.build.footprint;
                var fresh = new FootprintConfig();
                footprint.wirePole = fresh.wirePole;
                if (footprint.extractorByLevel != null && footprint.extractorByLevel.Length > 0 && Mathf.Approximately(footprint.extractorByLevel[0], 5.4f)) footprint.extractorByLevel[0] = fresh.extractorByLevel[0];
                if (Mathf.Approximately(footprint.missileLauncher, 2.5f)) footprint.missileLauncher = fresh.missileLauncher;
                if (Mathf.Approximately(footprint.laser, 2.7f)) footprint.laser = fresh.laser;
                if (Mathf.Approximately(footprint.shieldGenerator, 2.8f)) footprint.shieldGenerator = fresh.shieldGenerator;
                if (Mathf.Approximately(footprint.transmitter, 3.0f)) footprint.transmitter = fresh.transmitter;
                if (Mathf.Approximately(footprint.receiver, 3.2f)) footprint.receiver = fresh.receiver;
            }),
            new Step(17, "3차 4단계: 방어 사거리 300/600/1500m, 송수신 15000m 및 사거리·연출·넓은 화면 설정", c =>
            {
                if (c.turret.range == 60f) c.turret.range = 300f;
                if (c.laser.range == 70f) c.laser.range = 600f;
                if (c.missileLauncher.range == 90f) c.missileLauncher.range = 1500f;
                if (c.transmission.maxDistance == 9000f) c.transmission.maxDistance = 15000f;
                // 새 필드의 초기값을 직렬화한다. 이미 사용자 값이 있다면 대입하지 않는다.
                if (c.defenseRange == null) c.defenseRange = new DefenseRangeConfig();
            }),
            new Step(18, "4차 1단계: 미사일 250m/s·수명8초, 낙하구역 지수2, 시작자원400. 옛 기본값만 교체", c =>
            {
                if (c.missileLauncher.missileSpeed == 80f) c.missileLauncher.missileSpeed = 250f;
                if (c.missileLauncher.missileLifetime == 4f) c.missileLauncher.missileLifetime = 8f;
                if (c.economy.startingResources == 150) c.economy.startingResources = 400;
                // exponent는 새 필드 초기값2를 직렬화한다. 이미 설정한 값은 덮어쓰지 않는다.
            }),
            new Step(19, "4차 2단계: 핵 모델 설정과 점유반경 추가. 기존 사용자 값은 보존", c =>
            {
                if (c.nuke == null) c.nuke = new NukeConfig();
                // 새 footprint.nukeSilo 초기값7.1을 직렬화한다. 이미 설정한 값은 보존한다.
            }),
            new Step(20, "4차 3단계: 핵 자동 발사·탄두·유도·재장전·배기 설정 추가. 사용자 값 보존", c =>
            {
                if (c.nuke == null) c.nuke = new NukeConfig();
            }),
            new Step(21, "4차 4단계: 핵 사이렌·섬광·진동·버섯구름·지연음 설정 직렬화, 사용자 값 보존", c =>
            {
                if (c.nukeFx == null) c.nukeFx = new NukeFxConfig();
            }),
            new Step(22, "4차 5단계: 섬광/진동 기본100% 설정 직렬화. GameConfig와 저장된 개인 설정 모두 보존", c =>
            {
                if (c.accessibility == null) c.accessibility = new AccessibilityConfig();
            }),
            new Step(23, "5차 1단계: 개발 도구(시간 배속)·철거(길게 누르기 1초, 회수 100%/50%) 설정 직렬화. 기존 값은 바꾸지 않는다", c =>
            {
                if (c.devTools == null) c.devTools = new DevToolsConfig();
                if (c.demolish == null) c.demolish = new DemolishConfig();
            }),
            new Step(24, "5차 2단계: 추출기3종·3레벨 출력/비용/전선/발광 직렬화. 옛 값과 사용자 수정값 보존", c =>
            {
                // 새 필드 초기값을 직렬화한다. 옛 표/비용은 바꾸지 않는다.
            }),
            new Step(25, "5차3단계: 나무·광석 분배 직렬화, 웨이브 옛40초만300초로 교체", c =>
            {
                if (c.wave.waveInterval == 40f) c.wave.waveInterval = 300f;
            }),
            new Step(26, "5차4단계: 결정적 자원 배치·스트리밍·채집·재생 설정. 사용자 값 보존", c =>
            {
                if (c.resources == null) c.resources = new ResourceConfig();
            }),
            new Step(27, "5차5단계: 본부·건물/플레이어 체력·수리·부활 설정, 사용자 값 보존", c =>
            {
                if (c.health == null) c.health = new BuildingHealthConfig();
                if (c.headquarters == null) c.headquarters = new HeadquartersConfig();
            }),
            new Step(28, "5차6단계: 구면 이동·국소 경로 탐색·순진행 정체·안전 복구 설정, 사용자 값 보존", c =>
            {
                if (c.nav == null) c.nav = new SurfaceNavConfig();
            }),
            new Step(29, "5차7단계: 적·둥지·침공·방어 우선순위 설정, 사용자 값 보존", c =>
            {
                if (c.enemy == null) c.enemy = new EnemyConfig();
                if (c.nest == null) c.nest = new NestConfig();
                if (c.invasion == null) c.invasion = new InvasionConfig();
            }),
            new Step(30, "6차1단계: 개발 비행/무한자원·플레이어 배속. 새 필드 직렬화, 사용자 값 보존", c =>
            {
                if (c.devTools == null) c.devTools = new DevToolsConfig();
            }),
            new Step(31, "6차2단계: 지표 격자 폭·발광 배율. 원본 재질/텍스처·기존 간격과 사용자 값 보존", c =>
            {
                if (c.planetSurface == null) c.planetSurface = new PlanetSurfaceConfig();
            }),
            new Step(32, "6차3단계: 아이템 정의·인벤토리·핫바. 기존 수치와 사용자 정의 보존", c =>
            {
                if (c.inventory == null) c.inventory = new InventoryConfig();
            }),
            new Step(33, "6차4단계: 지도·나침반 설정. 인벤토리와 사용자 값 보존", c =>
            {
                if (c.map == null) c.map = new MapConfig();
            }),
            new Step(34, "6차5단계: 실측 채집 기반 가격·운석 이벤트·80m 보호막. 옛 기본 쌍만 교체하고 custom 보존", c =>
            {
                var build = new BuildConfig();
                CostPair(ref c.build.extractorCost, ref c.build.extractorWood, 60, 20, build.extractorCost, build.extractorWood);
                CostPair(ref c.build.extractorTier2Cost, ref c.build.extractorTier2Wood, 240, 80, build.extractorTier2Cost, build.extractorTier2Wood);
                CostPair(ref c.build.extractorTier3Cost, ref c.build.extractorTier3Wood, 720, 240, build.extractorTier3Cost, build.extractorTier3Wood);
                CostPair(ref c.build.turretCost, ref c.build.turretWood, 80, 20, build.turretCost, build.turretWood);
                CostPair(ref c.build.missileLauncherCost, ref c.build.missileLauncherWood, 120, 20, build.missileLauncherCost, build.missileLauncherWood);
                CostPair(ref c.build.laserCost, ref c.build.laserWood, 100, 10, build.laserCost, build.laserWood);
                CostPair(ref c.build.shieldGeneratorCost, ref c.build.shieldGeneratorWood, 150, 30, build.shieldGeneratorCost, build.shieldGeneratorWood);
                CostPair(ref c.build.radarCost, ref c.build.radarWood, 90, 30, build.radarCost, build.radarWood);
                CostPair(ref c.build.pylonCost, ref c.build.pylonWood, 70, 50, build.pylonCost, build.pylonWood);
                CostPair(ref c.build.launchPadCost, ref c.build.launchPadWood, 100, 60, build.launchPadCost, build.launchPadWood);
                CostPair(ref c.build.transmitterCost, ref c.build.transmitterWood, 200, 40, build.transmitterCost, build.transmitterWood);
                CostPair(ref c.build.receiverCost, ref c.build.receiverWood, 200, 40, build.receiverCost, build.receiverWood);
                CostPair(ref c.build.wirePoleMk1Cost, ref c.build.wirePoleMk1Wood, 20, 15, build.wirePoleMk1Cost, build.wirePoleMk1Wood);
                CostPair(ref c.build.wirePoleMk2Cost, ref c.build.wirePoleMk2Wood, 40, 30, build.wirePoleMk2Cost, build.wirePoleMk2Wood);
                CostPair(ref c.build.wirePoleMk3Cost, ref c.build.wirePoleMk3Wood, 70, 50, build.wirePoleMk3Cost, build.wirePoleMk3Wood);
                var nuke = new NukeConfig();
                CostPair(ref c.nuke.buildCost, ref c.nuke.buildWood, 600, 100, nuke.buildCost, nuke.buildWood);
                if (c.nuke.warheadCost == 200) c.nuke.warheadCost = nuke.warheadCost;
                var ship = new SpaceshipConfig();
                CostPair(ref c.spaceship.buildCost, ref c.spaceship.buildWood, 250, 100, ship.buildCost, ship.buildWood);
                var hq = new HeadquartersConfig();
                CostPair(ref c.headquarters.repairReferenceCost, ref c.headquarters.repairReferenceWood, 200, 100, hq.repairReferenceCost, hq.repairReferenceWood);
                var economy = new EconomyConfig();
                CostPair(ref c.economy.startingResources, ref c.economy.startingWood, 400, 150, economy.startingResources, economy.startingWood);
                if (c.shield.radius == 30f) c.shield.radius = new ShieldConfig().radius;
                if (c.wire.metersPerCost != 25f && c.wire.costScaleTwentieths == new WireConfig().costScaleTwentieths)
                    c.wire.costScaleTwentieths = 20;
                MigrateEvents(c);
            }),
            new Step(35, "6차6단계: 토착 무리·침공·적 체력/피해 조정. 정확한 옛 기본값만 교체하고 사용자 배열·개별 값 보존", c =>
            {
                if (c.nest == null) c.nest = new NestConfig();
                if (c.enemy == null) c.enemy = new EnemyConfig();
                if (c.invasion == null) c.invasion = new InvasionConfig();
                var nest = new NestConfig();
                if (c.nest.count == 24) c.nest.count = nest.count;
                if (c.nest.firstSpawnDelay == 30f) c.nest.firstSpawnDelay = nest.firstSpawnDelay;
                if (c.nest.stageSeconds == 900f) c.nest.stageSeconds = nest.stageSeconds;
                // A custom stage table is one user-authored curve, not independent default cells.
                if (SameValues(c.nest.spawnIntervals, new[] { 60f, 45f, 30f, 20f })) c.nest.spawnIntervals = nest.spawnIntervals;
                if (SameValues(c.nest.groupSizes, new[] { 1, 2, 3, 4 })) c.nest.groupSizes = new[] { 2, 2, 2, 2 }; // schema 35
                if (SameValues(c.nest.populationCaps, new[] { 24, 40, 60, 80 })) c.nest.populationCaps = nest.populationCaps;
                if (c.invasion.firstInvasionSeconds == 900f) c.invasion.firstInvasionSeconds = new InvasionConfig().firstInvasionSeconds;
                var enemy = new EnemyConfig();
                MigrateEnemyArchetype(c.enemy.archetypes, enemy.archetypes, 0, 40f, 6f);
                MigrateEnemyArchetype(c.enemy.archetypes, enemy.archetypes, 1, 70f, 10f);
                MigrateEnemyArchetype(c.enemy.archetypes, enemy.archetypes, 2, 100f, 8f);
                MigrateEnemyArchetype(c.enemy.archetypes, enemy.archetypes, 3, 60f, 6f);
            }),
            new Step(36, "7차5단계: 중형 10분 · 대형 25분 첫 등장. 정확한 옛 기본값(0)만 교체하고 사용자 값 보존", c =>
            {
                if (c.meteors == null) return;
                MeteorConfig[] defaults = MeteorConfig.CreateDefaults();
                for (int i = 1; i < c.meteors.Length && i < defaults.Length; i++)
                    if (c.meteors[i] != null && c.meteors[i].minimumGameSeconds == 0) c.meteors[i].minimumGameSeconds = defaults[i].minimumGameSeconds;
            }),
            new Step(37, "8차 2단계: 나침반 상단 여백, 개발 격자, 둥지 발견 및 명중 표시", c =>
            {
                if (c.map == null) c.map = new MapConfig();
                else if (c.map.compassTop == 2f) c.map.compassTop = new MapConfig().compassTop;
                if (c.devTools == null) c.devTools = new DevToolsConfig();
                if (c.nest == null) c.nest = new NestConfig();
                if (c.nest.appearance == null) c.nest.appearance = new NestAppearanceConfig();
                if (c.shotFeedback == null) c.shotFeedback = new ShotFeedbackConfig();
            }),
            new Step(38, "8차 3단계: 지상 교전, 좌표 공격 및 방사능", c =>
            {
                if (c.laser == null) c.laser = new LaserConfig();
                else if (c.laser.damagePerSecond == 40f) c.laser.damagePerSecond = 90f;
                if (c.missileLauncher == null) c.missileLauncher = new MissileLauncherConfig();
                else
                {
                    if (c.missileLauncher.damage == 100f) c.missileLauncher.damage = 300f;
                    if (c.missileLauncher.reloadSeconds == 3f) c.missileLauncher.reloadSeconds = 2.5f;
                }
                if (c.nuke == null) c.nuke = new NukeConfig();
                else if (c.nuke.missileLifetime == 30f) c.nuke.missileLifetime = 180f;
                if (c.radiation == null) c.radiation = new RadiationConfig();
            }),
            new Step(39, "8차 4단계: 우주선 고도 유지·자동 착륙·체력과 재건조", c =>
            {
                // Unity applies the field initializers to missing serialized members.
                // An existing group (including explicit zero values) belongs to its owner.
                if (c.spaceship == null) c.spaceship = new SpaceshipConfig();
            }),
            new Step(40, "8차 5단계: 첫 토착 무리를 두 둥지에 분산", c =>
            {
                if (c.nest != null && SameValues(c.nest.groupSizes, new[] { 2, 2, 2, 2 }))
                    c.nest.groupSizes[0] = 1;
            }),
            new Step(41, "9차 3단계: 위성(satellite 그룹: 비용 2713/1085 · 최대 3기 · 궤도 3개 · 반경 1,500m) + 지도 핵 조준 입력 칸 · 목표 마커 크기", c =>
            {
                // 새 그룹은 필드 초기값으로 만든다. 이미 있는 그룹(사용자가 값을 둔 것 포함)은 그대로 둔다.
                if (c.satellite == null) c.satellite = new SatelliteConfig();
                if (c.map == null) c.map = new MapConfig();   // 새 필드(targetMarkerSize · targetGhostAlpha · strikeInputHeight · strikeSmallButtonHeight)는 필드 초기값이 채운다
            }),
            new Step(42, "9차 4단계: 전투 소리(combatAudio 그룹: 보이스 14 + 루프 10 · 종류 11개의 음량 · 거리 · 동시 상한 · 최소 간격 · 스침 판정)", c =>
            {
                // 새 그룹은 필드 초기값으로 만든다. 이미 있는 그룹은 사용자 값을 그대로 두고 비었거나 모자란 종류 칸만 코드 기본값으로 채운다.
                if (c.combatAudio == null) c.combatAudio = new CombatAudioConfig();
                c.combatAudio.FillMissingSounds();
            }),
            new Step(43, "9차 5단계: 미사일 발사대 발사관 탄창(연사 간격 0.5초) · 레이더 없이 쏘는 직사 범위 300m · 얹은 미사일 위치", c =>
            {
                // 새 필드(salvoIntervalSeconds · groundDirectRange · mountForwardOffset)는 필드 초기값이 채운다: 옛 설정에는 이 필드가 없었으므로 사용자가 고친 값이 있을 수 없다.
                if (c.missileLauncher == null) c.missileLauncher = new MissileLauncherConfig();
            }),
            new Step(44, "9차 6단계: 우주선 중력 배율 0.7 · 고도 자동 유지 기본 꺼짐", c =>
            {
                // 새 필드(gravityScale · altitudeHoldDefaultOn)는 필드 초기값이 채운다: 옛 설정에는 이 필드가 없었으므로 사용자가 고친 값이 있을 수 없다.
                // 값을 대입하면 이미 이 필드를 직렬화한 설정(시험이 만든 0.55 같은 값)을 덮어쓰므로 그룹이 없을 때만 만든다.
                if (c.spaceship == null) c.spaceship = new SpaceshipConfig();
            }),
            new Step(45, "10차 1단계: 미사일 발사대 표적 재탐색 간격(후보 64 초과일 때 0.2초)", c =>
            {
                // 새 필드(retargetMinCandidates · retargetIntervalSeconds)는 필드 초기값이 채운다: 옛 설정에는 이 필드가 없었으므로 사용자가 고친 값이 있을 수 없다
                if (c.missileLauncher == null) c.missileLauncher = new MissileLauncherConfig();
            }),
            new Step(46, "11차 2단계: 적 수치 상향(후보 3) - 거미 300/.1 -> 750/.3 · 곤충 450/.12 -> 1125/.36 · 둥지 주기 180 -> 150초 · 개체 상한 {2,6,12,20} -> {2,5,9,14,18,22,26,30,34,38,42} · 무리 크기 {1,2,2,2} -> {1,2,2,2,2,3,3,3,4,4,4} · 침공 확률 .2/.8 -> .9/.9", c =>
            {
                // 정확히 8차 값일 때만 새 값으로 바꾼다: 사용자가 이미 고친 값은 그대로 둔다 (칸마다 따로 본다)
                var enemy = new EnemyConfig(); var nest = new NestConfig(); var invasion = new InvasionConfig();
                if (c.enemy != null)
                {
                    MigrateEnemyArchetype(c.enemy.archetypes, enemy.archetypes, 0, 300f, .1f);
                    MigrateEnemyArchetype(c.enemy.archetypes, enemy.archetypes, 1, 450f, .12f, Phase11InsectDamage);
                }
                if (c.nest != null)
                {
                    if (c.nest.stageSeconds == 180f) c.nest.stageSeconds = nest.stageSeconds;
                    if (SameValues(c.nest.spawnIntervals, new[] { 180f, 180f, 180f, 180f })) c.nest.spawnIntervals = nest.spawnIntervals;
                    if (SameValues(c.nest.populationCaps, new[] { 2, 6, 12, 20 })) c.nest.populationCaps = (int[])Phase11NativePopulationCaps.Clone();
                    if (SameValues(c.nest.groupSizes, new[] { 1, 2, 2, 2 })) c.nest.groupSizes = (int[])Phase11NestGroupSizes.Clone();
                }
                if (c.invasion != null)
                {
                    if (c.invasion.initialChance == .2f) c.invasion.initialChance = invasion.initialChance;
                    if (c.invasion.maxChance == .8f) c.invasion.maxChance = invasion.maxChance;
                }
            }),
            new Step(47, "12차 1단계: 미사일 발사대 지상 호 비행(정점 비율 0.2 · 최대 회전 360도/초)", c =>
            {
                // 새 필드(groundArcPeakRatio · groundTurnSpeedDeg)는 필드 초기값이 채운다: 옛 설정에는 이 필드가 없었으므로 사용자가 고친 값이 있을 수 없다
                if (c.missileLauncher == null) c.missileLauncher = new MissileLauncherConfig();
            }),
            new Step(48, "소리-1단계: 전투 소리 종류 2개 추가(핵 폭심 낮은 울림 층 · 레이저 발사 시작) - 모자란 칸만 코드 기본값으로 채우고 사용자 값은 보존", c =>
            {
                if (c.combatAudio == null) c.combatAudio = new CombatAudioConfig();
                c.combatAudio.FillMissingSounds();
            }),
            new Step(49, "소리-2단계: 새 사건의 소리 8종(플레이어 피격 · 보호막 접촉 · 운석 격추 · 철거 · UI 거부 · 자원 획득 · 운석 경보 · 추출기 가동) - 모자란 칸을 코드 기본값으로 채우고, 루프 보이스 수 10(옛 기본값)은 12로 늘린다(사용자가 바꾼 값은 보존)", c =>
            {
                if (c.combatAudio == null) c.combatAudio = new CombatAudioConfig();
                c.combatAudio.FillMissingSounds();
                if (c.combatAudio.loopVoices == 10) c.combatAudio.loopVoices = new CombatAudioConfig().loopVoices;   // 추출기 가동 루프 둘이 더해진다. 10 이 아니면 사용자가 정한 값이다
            }),
            new Step(50, "12차 2단계: 좌표 지정 화면과 지도 확대", c =>
            {
                if (c.map == null) c.map = new MapConfig();
                else if (c.map.minZoom == .25f) c.map.minZoom = new MapConfig().minZoom;
            }),
            new Step(51, "12차 4단계: 토착 생물 단계 · 곤충 공격력 0.28 · 초반 둥지별 생성 수와 개체 상한", c =>
            {
                if (c.enemy == null) c.enemy = new EnemyConfig();
                if (c.enemy.nativeTiers == null) c.enemy.nativeTiers = new NativeTierConfig();
                const int insectIndex = (int)EnemyKind.Insect;
                var archetypes = c.enemy.archetypes;
                if (archetypes != null && archetypes.Length > insectIndex
                    && archetypes[insectIndex]?.damage == Phase11InsectDamage)
                    archetypes[insectIndex].damage = .28f;
                if (c.nest != null)
                {
                    var defaults = new NestConfig();
                    if (SameValues(c.nest.populationCaps, Phase11NativePopulationCaps)) c.nest.populationCaps = defaults.populationCaps;
                    if (SameValues(c.nest.groupSizes, Phase11NestGroupSizes)) c.nest.groupSizes = defaults.groupSizes;
                }
            }),
        };

        static bool SameValues<T>(T[] actual, T[] expected)
        {
            if (actual == null || actual.Length != expected.Length) return false;
            for (int i = 0; i < actual.Length; i++)
                if (!EqualityComparer<T>.Default.Equals(actual[i], expected[i])) return false;
            return true;
        }

        static void MigrateEnemyArchetype(EnemyArchetypeConfig[] actual, EnemyArchetypeConfig[] fresh, int index,
            float oldHp, float oldDamage, float? replacementDamage = null)
        {
            // Never write through Get(): a missing/custom entry resolves to a shared runtime fallback.
            if (actual == null || index >= actual.Length || actual[index] == null) return;
            if (actual[index].hitPoints == oldHp) actual[index].hitPoints = fresh[index].hitPoints;
            if (actual[index].damage == oldDamage) actual[index].damage = replacementDamage ?? fresh[index].damage;
        }

        static void CostPair(ref int total, ref int wood, int oldTotal, int oldWood, int newTotal, int newWood)
        {
            if (total != oldTotal || wood != oldWood) return;
            total = newTotal; wood = newWood;
        }

        static void EventRange(ref float minimum, ref float maximum, float oldValue, float oldDefault)
        {
            if (oldValue == oldDefault || minimum != 600f || maximum != 1200f) return;
            minimum = maximum = oldValue;
        }

        static void MigrateEvents(GameConfig c)
        {
            WaveConfig wave = c.wave;
            EventRange(ref wave.firstEventDelayMin, ref wave.firstEventDelayMax, wave.firstWaveDelay, 25f);
            EventRange(ref wave.eventIntervalMin, ref wave.eventIntervalMax, wave.waveInterval, 300f);
            bool oldCountCustom = wave.baseMeteorCount != 3 || wave.meteorCountGrowth != 1 || wave.maxMeteorCount != 24;
            if (oldCountCustom && wave.eventMeteorMin == 1 && wave.eventMeteorMax == 3 && wave.eventMeteorGrowth == 0 && wave.eventMeteorCap == 3)
            {
                wave.eventMeteorMin = wave.eventMeteorMax = wave.baseMeteorCount;
                wave.eventMeteorGrowth = wave.meteorCountGrowth; wave.eventMeteorCap = wave.maxMeteorCount;
            }
            if (c.meteors == null) return;
            MeteorConfig[] defaults = MeteorConfig.CreateDefaults();
            bool customWeights = c.meteors.Length != defaults.Length;
            for (int i = 0; i < c.meteors.Length; i++)
                if (c.meteors[i] != null && (i >= defaults.Length || c.meteors[i].spawnWeight != defaults[i].spawnWeight)) customWeights = true;
            for (int i = 0; i < c.meteors.Length; i++)
            {
                MeteorConfig meteor = c.meteors[i];
                if (meteor == null) continue;
                if (meteor.lateWeightMultiplier == -1f)
                    meteor.lateWeightMultiplier = customWeights || i >= defaults.Length ? 1f : defaults[i].lateWeightMultiplier;
                int oldGate = i < defaults.Length ? defaults[i].firstWave : 0;
                if (meteor.firstWave != oldGate && meteor.minimumGameSeconds == 0)
                    meteor.minimumGameSeconds = Math.Max(0, wave.firstWaveDelay + Math.Max(0L, (long)meteor.firstWave - 1) * (double)wave.waveInterval);
            }
        }

        // GameConfigMigrations members; invoked from Apply BEFORE any numbered step.
        static void PrepareDerivedPricesForMigration(GameConfig c)
        {
            if (c.derivedPrices == null) c.derivedPrices = new DerivedPriceConfig();
            DerivedPriceConfig prices = c.derivedPrices;
            if (prices.initialized) return;
            int sourceSchema = c.schemaVersion;
            if (prices.bases != null)
            {
                for (int i = 0; i < prices.bases.Length; i++)
                {
                    DerivedPriceBasis entry = prices.bases[i];
                    if (entry == null) continue;
                    if (sourceSchema < DerivedPriceIntroducedAt(entry.kind))
                    {
                        // There was no old user value for this kind. Historical migrations create
                        // the new default; do not dereference an as-yet absent nested config group.
                        entry.enabled = true;
                        continue;
                    }
                    ResourceCost original = DerivedCurrentBasis(c, entry.kind);
                    entry.enabled = original == ResourceCost.FromTotal(entry.total, entry.wood);
                }
            }
            prices.initialized = true;
        }

        static int DerivedPriceIntroducedAt(BuildingKind kind)
        {
            switch (kind)
            {
                case BuildingKind.MissileLauncher:
                case BuildingKind.Laser:
                case BuildingKind.ShieldGenerator: return 4;
                case BuildingKind.Radar: return 5;
                case BuildingKind.Pylon: return 6;
                case BuildingKind.LaunchPad: return 8;
                case BuildingKind.Transmitter:
                case BuildingKind.Receiver: return 9;
                case BuildingKind.WirePoleMk1:
                case BuildingKind.WirePoleMk2:
                case BuildingKind.WirePoleMk3: return 16;
                case BuildingKind.NukeSilo: return 19;
                case BuildingKind.ExtractorTier2:
                case BuildingKind.ExtractorTier3: return 24;
                case BuildingKind.Headquarters: return 27;
                default: return 0;
            }
        }

        static ResourceCost DerivedCurrentBasis(GameConfig c, BuildingKind kind)
        {
            BuildConfig b = c.build;
            switch (kind)
            {
                case BuildingKind.Extractor: return ResourceCost.FromTotal(b.extractorCost, b.extractorWood);
                case BuildingKind.Turret: return ResourceCost.FromTotal(b.turretCost, b.turretWood);
                case BuildingKind.MissileLauncher: return ResourceCost.FromTotal(b.missileLauncherCost, b.missileLauncherWood);
                case BuildingKind.Laser: return ResourceCost.FromTotal(b.laserCost, b.laserWood);
                case BuildingKind.ShieldGenerator: return ResourceCost.FromTotal(b.shieldGeneratorCost, b.shieldGeneratorWood);
                case BuildingKind.Radar: return ResourceCost.FromTotal(b.radarCost, b.radarWood);
                case BuildingKind.Pylon: return ResourceCost.FromTotal(b.pylonCost, b.pylonWood);
                case BuildingKind.LaunchPad: return ResourceCost.FromTotal(b.launchPadCost, b.launchPadWood);
                case BuildingKind.Transmitter: return ResourceCost.FromTotal(b.transmitterCost, b.transmitterWood);
                case BuildingKind.Receiver: return ResourceCost.FromTotal(b.receiverCost, b.receiverWood);
                case BuildingKind.WirePoleMk1: return ResourceCost.FromTotal(b.wirePoleMk1Cost, b.wirePoleMk1Wood);
                case BuildingKind.WirePoleMk2: return ResourceCost.FromTotal(b.wirePoleMk2Cost, b.wirePoleMk2Wood);
                case BuildingKind.WirePoleMk3: return ResourceCost.FromTotal(b.wirePoleMk3Cost, b.wirePoleMk3Wood);
                case BuildingKind.NukeSilo: return ResourceCost.FromTotal(c.nuke.buildCost, c.nuke.buildWood);
                case BuildingKind.ExtractorTier2: return ResourceCost.FromTotal(b.extractorTier2Cost, b.extractorTier2Wood);
                case BuildingKind.ExtractorTier3: return ResourceCost.FromTotal(b.extractorTier3Cost, b.extractorTier3Wood);
                case BuildingKind.Headquarters: return ResourceCost.FromTotal(c.headquarters.repairReferenceCost, c.headquarters.repairReferenceWood);
                default: return ResourceCost.Zero;
            }
        }

        public static int LatestVersion => Steps[Steps.Count - 1].Version;

        /// <summary>미적용 항목만 순서대로 적용하고 적용한 항목 수를 돌려준다. config 가 바뀌었으면 호출한 쪽이 저장한다.</summary>
        public static int Apply(GameConfig config)
        {
            // This is preparation for the same step 34, before older steps can initialize absent fields.
            if (config.schemaVersion < 34) PrepareDerivedPricesForMigration(config);
            int applied = 0;
            for (int i = 0; i < Steps.Count; i++)
            {
                if (Steps[i].Version != i + 1) throw new InvalidOperationException("마이그레이션 번호는 1부터 연속이어야 합니다: " + Steps[i].Version);
                if (Steps[i].Version <= config.schemaVersion) continue;
                Steps[i].Apply(config);
                config.schemaVersion = Steps[i].Version;
                applied++;
            }
            return applied;
        }

        /// <summary>에셋에 미적용 마이그레이션을 적용하고 저장 표시를 한다. 적용한 항목 수를 돌려준다.</summary>
        public static int MigrateAsset(GameConfig config)
        {
            int before = config.schemaVersion;
            int applied = Apply(config);
            if (applied > 0)
            {
                EditorUtility.SetDirty(config);
                Debug.Log("[GameConfigMigrations] GameConfig 스키마 " + before + " -> " + config.schemaVersion + " (" + applied + "개 항목 적용)");
            }
            return applied;
        }
    }
}
