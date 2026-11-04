using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// GameConfig 마이그레이션 장치: 미적용 항목만 한 번 적용되는가 / 새로 만든 에셋과 코드 기본값이 일치하는가 /
    /// 저장소의 에셋 파일에 새 값이 실제로 들어 있는가 / 씬 카메라 설정
    /// </summary>
    public class GameConfigMigrationTests
    {
        const string AssetPath = "Assets/Settings/GameConfig.asset";

        /// <summary>마이그레이션 최신 버전 (3차 1단계: 단계가 늘어날 때마다 이 테스트의 숫자를 고치지 않도록 항목 수 단정은 이 값에서 계산한다)</summary>
        static int Latest => GameConfigMigrations.LatestVersion;

        /// <summary>
        /// 프로젝트 파일 텍스트. core.autocrlf=true 인 저장소에서 clone/checkout/stash 로 git 이 파일을 다시 쓰면 CRLF 가 되므로
        /// 줄 끝을 LF 로 통일한 뒤 정규식을 건다 (값 바로 뒤의 줄바꿈을 요구하는 패턴이 환경에 따라 거짓 실패하지 않게).
        /// </summary>
        static string ReadYaml(string projectRelativePath)
        {
            return File.ReadAllText(Path.Combine(Application.dataPath, "..", projectRelativePath)).Replace("\r\n", "\n");
        }

        const string PlanetPattern = @"planet:\s*\n\s+radius: 6000\n\s+gravity: 22\n";

        [Test]
        public void ReadYaml_NormalizesCrlf_SoTheValuePatternsDoNotDependOnTheCheckoutLineEndings()
        {
            // 점검: 같은 에셋 텍스트를 CRLF 로 바꾸면 줄바꿈을 요구하는 패턴이 매치되지 않는다(= 정규화가 필요한 이유).
            // ReadYaml 은 줄 끝을 통일하므로 어떤 체크아웃에서도 같은 결과다.
            string lf = ReadYaml(AssetPath);
            string crlf = lf.Replace("\n", "\r\n");
            Assert.IsFalse(lf.Contains("\r"), "ReadYaml 결과에는 CR 이 없다");
            Assert.IsTrue(Regex.IsMatch(lf, PlanetPattern));
            Assert.IsFalse(Regex.IsMatch(crlf, PlanetPattern), "CRLF 텍스트에서는 값 뒤에 CR 이 끼어 LF 패턴이 매치되지 않는다");
            Assert.IsTrue(Regex.IsMatch(crlf.Replace("\r\n", "\n"), PlanetPattern), "정규화하면 다시 매치된다");
        }

        [Test]
        public void Migration_AppliesOnlyPendingSteps_AndNeverOverwritesLaterUserEdits()
        {
            GameConfig c = ScriptableObject.CreateInstance<GameConfig>();
            c.schemaVersion = 0;
            c.planet.radius = 150f;      // 1단계 이전 에셋 값
            c.fx.starRadius = 1500f;
            c.wave.spawnAltitude = 200f; // 2단계 이전 에셋 값
            c.turret.defaultTargetMode = TurretTargetMode.EarliestImpact; // 3단계 이전 에셋에는 이 필드가 없었다: 항목이 Nearest 로 맞추는지 보려고 일부러 다른 값에서 시작
            c.missileLauncher.damage = 1f;   // 4단계 이전 에셋에는 신규 그룹이 없었다: 항목이 코드 기본값으로 맞추는지 보려고 일부러 다른 값에서 시작
            c.laser.damagePerSecond = 1f;
            c.shield.maxHp = 1f;
            c.shield.hitFlashSeconds = 9f;    // 돔 연출 필드(수정 라운드 11)도 같은 항목이 코드 기본값으로 맞춘다
            c.shield.lowHealthEmissionScale = 0.9f;
            c.build.laserCost = 1;
            c.detection.baseAltitude = 1f;    // 5단계 이전 에셋에는 신규 그룹(탐지 · 레이더)이 없었다: 항목이 코드 기본값으로 맞추는지 보려고 일부러 다른 값에서 시작
            c.detection.maxAltitude = 2f;
            c.radar.zoneRadius = 3f;
            c.radar.altitudeBonus = 4f;
            c.build.radarCost = 5;
            c.pylon.radius = 6f;              // 6단계 이전 에셋에는 신규 그룹(송전탑)이 없었다: 항목이 코드 기본값으로 맞추는지 보려고 일부러 다른 값에서 시작
            c.pylon.linkWidth = 7f;
            c.build.pylonCost = 8;
            c.asteroid.radius = 9f;           // 7단계 이전 에셋에는 신규 그룹(소행성)이 없었다: 항목이 코드 기본값으로 맞추는지 보려고 일부러 다른 값에서 시작
            c.asteroid.surfaceGravity = 1f;
            c.asteroid.orbits = new[] { new AsteroidOrbitConfig { label = "X", altitude = 1f, periodSeconds = 2f, inclinationDeg = 3f, ascendingNodeDeg = 4f } };
            c.asteroid.asteroids = new AsteroidSlotConfig[0];
            c.asteroid.meshLongitudeSegments = 16;
            c.asteroid.meshLatitudeSegments = 8;
            c.build.launchPadCost = 3;        // 8단계 이전 에셋에는 이 값이 없었다: 항목이 코드 기본값으로 맞추는지 보려고 일부러 다른 값에서 시작 (8단계의 로켓 그룹은 3차 2단계에서 없어졌다)
            c.transmission.maxDistance = 1f;  // 9단계 이전 에셋에는 신규 그룹(송신기-수신기)이 없었다: 항목이 코드 기본값으로 맞추는지 보려고 일부러 다른 값에서 시작
            c.transmission.antennaHeight = 2f;
            c.transmission.linkWidth = 3f;
            c.build.transmitterCost = 4;
            c.build.receiverCost = 5;
            c.hud.shieldListMaxLines = 1;     // 10단계 이전 에셋에는 신규 그룹(HUD)이 없었다: 항목이 코드 기본값으로 맞추는지 보려고 일부러 다른 값에서 시작
            c.hud.statusPanelWidth = 2f;
            c.hud.statusPanelMaxWidth = 9f;
            c.hud.statusRowHeight = 3f;
            c.hud.statusFontSize = 12;
            c.hud.statusPadding = 1f;         // 10단계 수정 라운드 11: 배치 값(여백 · 간격 · 글자 크기 · 바탕 불투명도 · 최소 가로)도 설정으로 올라왔다 - 같은 방식으로 다른 값에서 시작
            c.hud.statusSidePadding = 2f;
            c.hud.statusGap = 3f;
            c.hud.statusWidthSlack = 5f;
            c.hud.statusBackgroundAlpha = 0.1f;
            c.build.footprint.turret = 99f;   // 11단계 이전 에셋에는 신규 그룹(건물별 점유 반경)이 없었다: 항목이 코드 기본값으로 맞추는지 보려고 일부러 다른 값에서 시작
            c.build.footprint.gap = 77f;
            c.build.footprint.extractorByLevel = new[] { 1f };
            c.motion.drillDegPerSecond = 1f;   // 12단계 이전 에셋에는 신규 그룹(기계 움직임)이 없었다: 항목이 코드 기본값으로 맞추는지 보려고 일부러 다른 값에서 시작
            c.motion.gearDegPerSecond = 2f;
            c.motion.auxDrillDegPerSecond = 3f;
            c.motion.pistonCyclesPerSecond = 4f;
            c.motion.radarDishDegPerSecond = 5f;
            c.avatar.armSpreadDegrees = 1f;    // 13단계 이전 에셋에는 신규 그룹(아바타)이 없었다: 항목이 코드 기본값으로 맞추는지 보려고 일부러 다른 값에서 시작
            c.avatar.firstPersonPistolRight = 2f;
            c.avatar.firstPersonPistolDown = 3f;
            c.avatar.firstPersonPistolForward = 4f;
            c.spaceship.buildCost = 1;         // 15단계 이전 에셋에는 신규 그룹(우주선)이 없었다: 항목이 코드 기본값으로 맞추는지 보려고 일부러 다른 값에서 시작
            c.spaceship.boardRange = 2f;
            c.spaceship.nearAltitude = 3f;
            c.spaceship.nearMaxSpeed = 4f;
            c.spaceship.farMaxSpeed = 5f;
            c.spaceship.boostSpeedMultiplier = 6f;
            c.spaceship.landingMaxTiltDeg = 7f;
            c.spaceship.landingMaxSpeed = 8f;
            c.spaceship.assistDefaultOn = false;
            c.spaceship.levelDefaultOn = false;
            c.spaceship.forwardAccel = 9f;
            c.spaceship.gearDeployAltitude = 10f;
            c.spaceship.worldLimit = 1000f;

            int applied = GameConfigMigrations.Apply(c);
            Assert.AreEqual(GameConfigMigrations.Steps.Count, applied);
            Assert.AreEqual(GameConfigMigrations.LatestVersion, c.schemaVersion);
            Assert.AreEqual(6000f, c.planet.radius);
            Assert.AreEqual(30000f, c.fx.starRadius);
            Assert.AreEqual(8000f, c.wave.spawnAltitude);
            Assert.AreEqual(TurretTargetMode.Nearest, c.turret.defaultTargetMode);
            Assert.AreEqual(new MissileLauncherConfig().damage, c.missileLauncher.damage, "4단계 항목: 신규 그룹을 코드 기본값으로");
            Assert.AreEqual(new LaserConfig().damagePerSecond, c.laser.damagePerSecond);
            Assert.AreEqual(new ShieldConfig().maxHp, c.shield.maxHp);
            Assert.AreEqual(new ShieldConfig().hitFlashSeconds, c.shield.hitFlashSeconds);
            Assert.AreEqual(new ShieldConfig().lowHealthEmissionScale, c.shield.lowHealthEmissionScale);
            Assert.AreEqual(new BuildConfig().laserCost, c.build.laserCost);
            Assert.AreEqual(new DetectionConfig().baseAltitude, c.detection.baseAltitude, "5단계 항목: 신규 그룹을 코드 기본값으로");
            Assert.AreEqual(new DetectionConfig().maxAltitude, c.detection.maxAltitude);
            Assert.AreEqual(new RadarConfig().zoneRadius, c.radar.zoneRadius);
            Assert.AreEqual(new RadarConfig().altitudeBonus, c.radar.altitudeBonus);
            Assert.AreEqual(new BuildConfig().radarCost, c.build.radarCost);
            Assert.AreEqual(new PylonConfig().radius, c.pylon.radius, "6단계 항목: 신규 그룹을 코드 기본값으로");
            Assert.AreEqual(new PylonConfig().linkWidth, c.pylon.linkWidth);
            Assert.AreEqual(new BuildConfig().pylonCost, c.build.pylonCost);
            Assert.AreEqual(JsonUtility.ToJson(new AsteroidConfig()), JsonUtility.ToJson(c.asteroid), "7단계 항목: 소행성 그룹(반지름 150 · 중력 22 · 궤도 2개 · 소행성 5개 · 메시 256x128)을 코드 기본값으로");
            Assert.AreEqual(5, c.asteroid.asteroids.Length);
            Assert.AreEqual(2, c.asteroid.orbits.Length);
            Assert.AreEqual(new BuildConfig().launchPadCost, c.build.launchPadCost, "8단계 항목: 발사대 건설 비용");
            Assert.AreEqual(JsonUtility.ToJson(new TransmissionConfig()), JsonUtility.ToJson(c.transmission), "9단계 항목: 송신기-수신기 그룹(최대 거리 9000m · 안테나 높이 6m · 연결선 굵기 0.12m)을 코드 기본값으로");
            Assert.AreEqual(new AsteroidConfig().extractorOutputMultiplier, c.asteroid.extractorOutputMultiplier, "9단계 항목: 소행성 추출기 출력 배율 0.5");
            Assert.AreEqual(new BuildConfig().transmitterCost, c.build.transmitterCost, "9단계 항목: 송신기 건설 비용");
            Assert.AreEqual(new BuildConfig().receiverCost, c.build.receiverCost, "9단계 항목: 수신기 건설 비용");
            Assert.AreEqual(JsonUtility.ToJson(new HudConfig()), JsonUtility.ToJson(c.hud), "10단계 항목: HUD 그룹(보호막 목록 4줄 · 상태 패널 580x30 글자 21 · 배치 값 5개)을 코드 기본값으로 (로켓 목적지 선택 화면의 배치 값 19개는 3차 2단계에서 필드와 함께 없어졌다)");
            Assert.AreEqual(JsonUtility.ToJson(new FootprintConfig()), JsonUtility.ToJson(c.build.footprint), "11단계 항목: 건물별 점유 반경 그룹(추출기 Lv1~5 5.4/6.9/8.8/11.2/15.0 · 포탑 2.5 · ... · 여백 1.0)을 코드 기본값으로");
            Assert.AreEqual(JsonUtility.ToJson(new MotionConfig()), JsonUtility.ToJson(c.motion), "12단계 항목: 기계 움직임 그룹(드릴 120 / 기어 60 / 보조 드릴 180 도/초 · 피스톤 0.5 회/초 · 레이더 접시 15 도/초)을 코드 기본값으로");
            Assert.AreEqual(JsonUtility.ToJson(new AvatarConfig()), JsonUtility.ToJson(c.avatar), "13단계 항목: 아바타 그룹(차렷 팔 벌림 10도 · 1인칭 권총 총구 오른쪽 0.18 / 아래 0.15 / 앞 0.6m)을 코드 기본값으로");
            Assert.AreEqual(JsonUtility.ToJson(new SpaceshipConfig()), JsonUtility.ToJson(c.spaceship), "15단계 항목: 우주선 그룹(건조 비용 250 · 탑승 거리 5m · 천체 근처 500m · 최고 속도 150 / 600 · 부스트 x3 · 착륙 경사 25도 / 속도 10m/s · 감속 보조 · 수평 보정 기본 켬 · 제안값)을 코드 기본값으로");
            Assert.AreEqual(2713, c.spaceship.buildCost, "우주선 건조 비용 2713");
            Assert.IsTrue(c.spaceship.assistDefaultOn && c.spaceship.levelDefaultOn, "감속 보조 · 수평 보정 기본 켬");

            // 사용자가 적용 뒤에 값을 고쳤다 -> 다시 적용해도 덮어쓰지 않는다
            c.planet.radius = 8000f;
            c.fx.starRadius = 40000f;
            c.wave.spawnAltitude = 5000f;
            c.turret.defaultTargetMode = TurretTargetMode.EarliestImpact;
            c.shield.maxHp = 777f;
            c.build.shieldGeneratorCost = 5;
            c.detection.baseAltitude = 123f;
            c.radar.zoneRadius = 456f;
            c.pylon.radius = 99f;
            c.build.pylonCost = 11;
            c.asteroid.radius = 200f;
            c.asteroid.orbits[1].periodSeconds = 3000f;
            c.build.launchPadCost = 44;
            c.transmission.maxDistance = 5000f;
            c.asteroid.extractorOutputMultiplier = 0.25f;
            c.build.transmitterCost = 333;
            c.hud.shieldListMaxLines = 7;
            c.build.footprint.turret = 3.3f;
            c.motion.radarDishDegPerSecond = 33f;
            c.avatar.armSpreadDegrees = 25f;
            c.spaceship.buildCost = 321;
            c.spaceship.nearMaxSpeed = 200f;
            c.spaceship.assistDefaultOn = false;
            Assert.AreEqual(0, GameConfigMigrations.Apply(c), "이미 적용된 마이그레이션은 건너뛴다");
            Assert.AreEqual(8000f, c.planet.radius);
            Assert.AreEqual(40000f, c.fx.starRadius);
            Assert.AreEqual(5000f, c.wave.spawnAltitude);
            Assert.AreEqual(TurretTargetMode.EarliestImpact, c.turret.defaultTargetMode);
            Assert.AreEqual(777f, c.shield.maxHp);
            Assert.AreEqual(5, c.build.shieldGeneratorCost);
            Assert.AreEqual(123f, c.detection.baseAltitude, "5단계 값도 다시 덮어쓰지 않는다");
            Assert.AreEqual(456f, c.radar.zoneRadius);
            Assert.AreEqual(99f, c.pylon.radius, "6단계 값도 다시 덮어쓰지 않는다 (사용자가 고친 송전탑 반경 보존)");
            Assert.AreEqual(11, c.build.pylonCost);
            Assert.AreEqual(200f, c.asteroid.radius, "7단계 값도 다시 덮어쓰지 않는다 (사용자가 고친 소행성 반지름 보존)");
            Assert.AreEqual(3000f, c.asteroid.orbits[1].periodSeconds);
            Assert.AreEqual(44, c.build.launchPadCost, "8단계 값도 다시 덮어쓰지 않는다 (사용자가 고친 발사대 건설 비용 보존)");
            Assert.AreEqual(5000f, c.transmission.maxDistance, "9단계 값도 다시 덮어쓰지 않는다 (사용자가 고친 송신기-수신기 최대 거리 보존)");
            Assert.AreEqual(0.25f, c.asteroid.extractorOutputMultiplier, "소행성 추출기 배율도 보존");
            Assert.AreEqual(333, c.build.transmitterCost);
            Assert.AreEqual(7, c.hud.shieldListMaxLines, "10단계 값도 다시 덮어쓰지 않는다 (사용자가 고친 보호막 목록 줄 수 보존)");
            Assert.AreEqual(3.3f, c.build.footprint.turret, "11단계 값도 다시 덮어쓰지 않는다 (사용자가 고친 포탑 점유 반경 보존)");
            Assert.AreEqual(33f, c.motion.radarDishDegPerSecond, "12단계 값도 다시 덮어쓰지 않는다 (사용자가 고친 레이더 접시 속도 보존)");
            Assert.AreEqual(25f, c.avatar.armSpreadDegrees, "13단계 값도 다시 덮어쓰지 않는다 (사용자가 고친 팔 벌림 각도 보존)");
            Assert.AreEqual(321, c.spaceship.buildCost, "15단계 값도 다시 덮어쓰지 않는다 (사용자가 고친 우주선 건조 비용 보존)");
            Assert.AreEqual(200f, c.spaceship.nearMaxSpeed, "사용자가 고친 근처 최고 속도 보존");
            Assert.IsFalse(c.spaceship.assistDefaultOn, "사용자가 끈 감속 보조 기본값 보존");
            Assert.AreEqual(new SpaceshipConfig().farMaxSpeed, c.spaceship.farMaxSpeed, "고치지 않은 값은 코드 기본값 그대로");
            Object.DestroyImmediate(c);

            // 1단계까지만 적용된 에셋(schemaVersion 1)에는 2~최신 단계 항목만 적용된다 (3·4·5·6·7·8·9·10·11·12·13단계 항목이 생기기 전에는 각각 2단계, 2·3단계, 2·3·4단계, 2~5단계, 2~6단계, 2~7단계, 2~8단계, 2~9단계, 2~10단계, 2~11단계, 2~12단계였다)
            GameConfig v1 = ScriptableObject.CreateInstance<GameConfig>();
            v1.schemaVersion = 1;
            v1.planet.radius = 7000f;
            v1.wave.spawnAltitude = 200f;
            Assert.AreEqual(GameConfigMigrations.Steps.Count - 1, GameConfigMigrations.Apply(v1), "버전 1 -> 최신: 2~최신 단계 항목");
            Assert.AreEqual(7000f, v1.planet.radius, "1단계 값은 다시 건드리지 않는다");
            Assert.AreEqual(8000f, v1.wave.spawnAltitude);
            Object.DestroyImmediate(v1);

            // 2단계까지 적용된 에셋(schemaVersion 2)에는 3~최신 단계 항목만 적용된다 (4단계 작업 전에는 3단계 항목 하나, 5단계 작업 전에는 3·4단계, 6단계 작업 전에는 3·4·5단계, 7단계 작업 전에는 3~6단계, 8단계 작업 전에는 3~7단계, 9단계 작업 전에는 3~8단계, 10단계 작업 전에는 3~9단계, 11단계 작업 전에는 3~10단계, 12단계 작업 전에는 3~11단계, 13단계 작업 전에는 3~12단계 항목이었다)
            GameConfig v2 = ScriptableObject.CreateInstance<GameConfig>();
            v2.schemaVersion = 2;
            v2.wave.spawnAltitude = 5000f;
            Assert.AreEqual(GameConfigMigrations.Steps.Count - 2, GameConfigMigrations.Apply(v2), "버전 2 -> 최신: 3~최신 단계 항목");
            Assert.AreEqual(GameConfigMigrations.LatestVersion, v2.schemaVersion);
            Assert.AreEqual(5000f, v2.wave.spawnAltitude, "2단계 값은 다시 건드리지 않는다");
            Assert.AreEqual(TurretTargetMode.Nearest, v2.turret.defaultTargetMode);
            Object.DestroyImmediate(v2);

            // 3단계까지 적용된 에셋(schemaVersion 3)에는 4~최신 단계 항목만 적용된다 (5단계 작업 전의 실제 에셋은 버전 4 였고 3 은 4단계 작업 전 에셋이다: 4단계 항목 하나였다)
            GameConfig v3 = ScriptableObject.CreateInstance<GameConfig>();
            v3.schemaVersion = 3;
            v3.turret.range = 77f;
            v3.turret.defaultTargetMode = TurretTargetMode.EarliestImpact; // 사용자가 3단계 이후에 고른 값: 4단계 항목이 건드리지 않는다
            v3.spaceship.buildCost = 1;                                     // 3단계 에셋에는 이 그룹이 없었다
            Assert.AreEqual(Latest - 3, GameConfigMigrations.Apply(v3), "버전 3 -> 최신: 4단계부터 마지막 단계까지의 항목 수");
            Assert.AreEqual(Latest, v3.schemaVersion);
            Assert.AreEqual(77f, v3.turret.range, "기존 값은 건드리지 않는다");
            Assert.AreEqual(TurretTargetMode.EarliestImpact, v3.turret.defaultTargetMode, "3단계 값은 다시 건드리지 않는다");
            Assert.AreEqual(new ShieldConfig().restartSeconds, v3.shield.restartSeconds);
            Assert.AreEqual(new RadarConfig().altitudeBonus, v3.radar.altitudeBonus);
            Assert.AreEqual(new PylonConfig().radius, v3.pylon.radius);
            Assert.AreEqual(new AsteroidConfig().radius, v3.asteroid.radius);
            Assert.AreEqual(new SpaceshipConfig().buildCost, v3.spaceship.buildCost, "15단계 항목이 우주선 그룹을 코드 기본값으로");
            Object.DestroyImmediate(v3);

            // 4단계까지 적용된 에셋(schemaVersion 4 = 5단계 작업 전의 실제 에셋)에는 5~최신 단계 항목만 적용된다
            GameConfig v4 = ScriptableObject.CreateInstance<GameConfig>();
            v4.schemaVersion = 4;
            v4.shield.maxHp = 555f;       // 사용자가 4단계 이후에 고른 값: 5단계 항목이 건드리지 않는다
            v4.build.laserCost = 7;
            v4.detection.baseAltitude = 1f;
            v4.radar.energyConsumption = 2f;
            Assert.AreEqual(Latest - 4, GameConfigMigrations.Apply(v4), "버전 4 -> 최신: 5단계부터 마지막 단계까지의 항목 수");
            Assert.AreEqual(Latest, v4.schemaVersion);
            Assert.AreEqual(555f, v4.shield.maxHp, "4단계 값은 다시 건드리지 않는다");
            Assert.AreEqual(7, v4.build.laserCost);
            Assert.AreEqual(new DetectionConfig().baseAltitude, v4.detection.baseAltitude, "5단계 항목이 신규 그룹을 코드 기본값으로 맞춘다");
            Assert.AreEqual(new RadarConfig().energyConsumption, v4.radar.energyConsumption);
            Assert.AreEqual(new BuildConfig().radarCost, v4.build.radarCost);
            Assert.AreEqual(new PylonConfig().radius, v4.pylon.radius, "6단계 항목이 신규 그룹을 코드 기본값으로 맞춘다");
            Object.DestroyImmediate(v4);

            // 5단계까지 적용된 에셋(schemaVersion 5 = 6단계 작업 전의 실제 에셋)에는 6~최신 단계 항목만 적용된다: 송전탑 그룹과 비용, 소행성 그룹, 발사대 건설 비용, 송수신기, HUD 그룹, 우주선 그룹 등만 코드 기본값으로 들어가고 기존 사용자 값은 그대로다
            GameConfig v5 = ScriptableObject.CreateInstance<GameConfig>();
            v5.schemaVersion = 5;
            v5.radar.zoneRadius = 2222f;   // 사용자가 5단계 이후에 고른 값: 6단계 항목이 건드리지 않는다
            v5.build.radarCost = 77;
            v5.build.turretCost = 55;
            v5.pylon.radius = 1f;          // 5단계 에셋에는 이 그룹이 없었다
            v5.pylon.linkWidth = 5f;
            v5.build.pylonCost = 3;
            v5.build.launchPadCost = 4;    // 5단계 에셋에는 이 값이 없었다
            v5.spaceship.buildCost = 1;    // 5단계 에셋에는 이 그룹이 없었다
            Assert.AreEqual(Latest - 5, GameConfigMigrations.Apply(v5), "버전 5 -> 최신: 6단계부터 마지막 단계까지의 항목 수");
            Assert.AreEqual(Latest, v5.schemaVersion);
            Assert.AreEqual(2222f, v5.radar.zoneRadius, "5단계 값은 다시 건드리지 않는다");
            Assert.AreEqual(77, v5.build.radarCost);
            Assert.AreEqual(55, v5.build.turretCost, "기존 비용도 그대로");
            Assert.AreEqual(60f, v5.pylon.radius, "송전탑 반경 60m");
            Assert.AreEqual(0.1f, v5.pylon.linkWidth);
            Assert.AreEqual(760, v5.build.pylonCost, "송전탑 비용 760");
            Assert.AreEqual(150f, v5.asteroid.radius, "소행성 반지름 150m");
            Assert.AreEqual(1085, v5.build.launchPadCost, "발사대 건설 비용 1085");
            Assert.AreEqual(2713, v5.spaceship.buildCost, "우주선 건조 비용 2713");
            Object.DestroyImmediate(v5);

            // 6단계까지 적용된 에셋(schemaVersion 6 = 7단계 작업 전의 실제 에셋)에는 7~최신 단계 항목만 적용된다: 소행성 그룹과 발사대 건설 비용, 송수신기, HUD 그룹 등만 코드 기본값으로 들어가고 기존 사용자 값은 그대로다
            GameConfig v6 = ScriptableObject.CreateInstance<GameConfig>();
            v6.schemaVersion = 6;
            v6.pylon.radius = 77f;          // 사용자가 6단계 이후에 고른 값: 7단계 항목이 건드리지 않는다
            v6.build.pylonCost = 33;
            v6.planet.radius = 6500f;
            v6.asteroid.radius = 1f;        // 6단계 에셋에는 이 그룹이 없었다
            v6.asteroid.asteroids = new AsteroidSlotConfig[0];
            Assert.AreEqual(Latest - 6, GameConfigMigrations.Apply(v6), "버전 6 -> 최신: 7단계부터 마지막 단계까지의 항목 수");
            Assert.AreEqual(Latest, v6.schemaVersion);
            Assert.AreEqual(77f, v6.pylon.radius, "6단계 값은 다시 건드리지 않는다");
            Assert.AreEqual(33, v6.build.pylonCost);
            Assert.AreEqual(6500f, v6.planet.radius, "기존 값은 그대로");
            Assert.AreEqual(150f, v6.asteroid.radius);
            Assert.AreEqual(22f, v6.asteroid.surfaceGravity);
            Assert.AreEqual(5, v6.asteroid.asteroids.Length, "소행성 5개");
            Assert.AreEqual(2, v6.asteroid.orbits.Length, "궤도 2개");
            Object.DestroyImmediate(v6);

            // 7단계까지 적용된 에셋(schemaVersion 7 = 8단계 작업 전의 실제 에셋)에는 8~최신 단계 항목만 적용된다: 발사대 건설 비용, 송수신기, HUD 그룹 등만 코드 기본값으로 들어가고 기존 사용자 값은 그대로다
            GameConfig v7 = ScriptableObject.CreateInstance<GameConfig>();
            v7.schemaVersion = 7;
            v7.asteroid.radius = 321f;      // 사용자가 7단계 이후에 고른 값: 8단계 항목이 건드리지 않는다
            v7.build.pylonCost = 33;
            v7.build.launchPadCost = 4;     // 7단계 에셋에는 이 값이 없었다
            Assert.AreEqual(Latest - 7, GameConfigMigrations.Apply(v7), "버전 7 -> 최신: 8단계부터 마지막 단계까지의 항목 수");
            Assert.AreEqual(Latest, v7.schemaVersion);
            Assert.AreEqual(321f, v7.asteroid.radius, "7단계 값은 다시 건드리지 않는다");
            Assert.AreEqual(33, v7.build.pylonCost);
            Assert.AreEqual(1085, v7.build.launchPadCost, "발사대 건설 비용 1085");
            Object.DestroyImmediate(v7);

            // 8단계까지 적용된 에셋(schemaVersion 8 = 9단계 작업 전의 실제 에셋)에는 9~최신 단계 항목만 적용된다: 송신기-수신기 그룹 · 소행성 추출기 배율 · 송수신기 건설 비용 · HUD 그룹만 코드 기본값으로 들어가고 기존 사용자 값(소행성 그룹의 다른 필드 포함)은 그대로다
            GameConfig v8 = ScriptableObject.CreateInstance<GameConfig>();
            v8.schemaVersion = 8;
            v8.asteroid.radius = 222f;                 // 사용자가 8단계 이후에 고른 값: 9단계 항목이 소행성 그룹을 통째로 덮어쓰지 않는다
            v8.asteroid.orbits[1].periodSeconds = 3000f;
            v8.asteroid.extractorOutputMultiplier = 9f; // 8단계 에셋에는 이 필드가 없었다
            v8.build.launchPadCost = 6;
            v8.transmission.maxDistance = 1f;          // 8단계 에셋에는 이 그룹이 없었다
            v8.transmission.antennaHeight = 2f;
            v8.build.transmitterCost = 3;
            v8.build.receiverCost = 4;
            Assert.AreEqual(Latest - 8, GameConfigMigrations.Apply(v8), "버전 8 -> 최신: 9단계부터 마지막 단계까지의 항목 수");
            Assert.AreEqual(Latest, v8.schemaVersion);
            Assert.AreEqual(222f, v8.asteroid.radius, "소행성 그룹의 기존 사용자 값 보존");
            Assert.AreEqual(3000f, v8.asteroid.orbits[1].periodSeconds);
            Assert.AreEqual(0.5f, v8.asteroid.extractorOutputMultiplier, "소행성 추출기 출력 배율 0.5");
            Assert.AreEqual(6, v8.build.launchPadCost);
            Assert.AreEqual(15000f, v8.transmission.maxDistance, "송신기-수신기 최대 거리 15000m");
            Assert.AreEqual(6f, v8.transmission.antennaHeight, "안테나 높이 6m");
            Assert.AreEqual(2170, v8.build.transmitterCost, "송신기 건설 비용 2170");
            Assert.AreEqual(2170, v8.build.receiverCost, "수신기 건설 비용 2170");
            Object.DestroyImmediate(v8);

            // 9단계까지 적용된 에셋(schemaVersion 9 = 10단계 작업 전의 실제 에셋)에는 10~최신 단계 항목만 적용된다: HUD 그룹 · 건물별 점유 반경 그룹 · 기계 움직임 그룹 · 아바타 그룹 · 우주선 그룹이 코드 기본값으로 들어가고 기존 사용자 값(송신기-수신기 · 소행성 · 발사대 건설 비용 포함)은 그대로다
            GameConfig v9 = ScriptableObject.CreateInstance<GameConfig>();
            v9.schemaVersion = 9;
            v9.transmission.maxDistance = 4321f;     // 사용자가 9단계 이후에 고른 값: 10단계 항목이 건드리지 않는다
            v9.asteroid.extractorOutputMultiplier = 0.75f;
            v9.build.transmitterCost = 123;
            v9.build.launchPadCost = 8;
            v9.hud.shieldListMaxLines = 9;           // 9단계 에셋에는 이 그룹이 없었다
            v9.hud.statusPanelWidth = 1f;
            v9.hud.statusPadding = 1f;
            v9.hud.statusBackgroundAlpha = 0.1f;
            Assert.AreEqual(Latest - 9, GameConfigMigrations.Apply(v9), "버전 9 -> 최신: 10단계부터 마지막 단계까지의 항목 수");
            Assert.AreEqual(Latest, v9.schemaVersion);
            Assert.AreEqual(4321f, v9.transmission.maxDistance, "9단계 값은 다시 건드리지 않는다");
            Assert.AreEqual(0.75f, v9.asteroid.extractorOutputMultiplier);
            Assert.AreEqual(123, v9.build.transmitterCost);
            Assert.AreEqual(8, v9.build.launchPadCost, "발사대 건설 비용 사용자 값 보존");
            Assert.AreEqual(4, v9.hud.shieldListMaxLines, "HUD 보호막 목록 줄 수 4");
            Assert.AreEqual(580f, v9.hud.statusPanelWidth, "상태 패널 최소 가로 580");
            Assert.AreEqual(800f, v9.hud.statusPanelMaxWidth, "상태 패널 최대 가로 800");
            Assert.AreEqual(8f, v9.hud.statusPadding, "상태 패널 위아래 여백 8");
            Assert.AreEqual(0.9f, v9.hud.statusBackgroundAlpha, "상태 패널 바탕 불투명도 0.9");
            Object.DestroyImmediate(v9);

            // 10단계까지 적용된 에셋(schemaVersion 10 = 에셋 연결 3단계 작업 전의 실제 에셋)에는 11~최신 단계 항목만 적용된다: 건물별 점유 반경 그룹과 기계 움직임 그룹, 아바타 그룹이 코드 기본값으로 들어가고,
            // 그 밖의 사용자 값(건물 비용 · 송신기-수신기 그룹)은 그대로다. (11단계 항목은 예전에 로켓의 착륙 거리 8m -> 13m 도 바꿨지만 로켓 그룹이 3차 2단계에서 없어지면서 그 부분은 빠졌다)
            GameConfig v10 = ScriptableObject.CreateInstance<GameConfig>();
            v10.schemaVersion = 10;
            v10.build.launchPadCost = 9;
            v10.build.turretCost = 81;
            v10.transmission.maxDistance = 1234f;
            v10.build.footprint.turret = 99f;   // 10단계 에셋에는 이 그룹이 없었다
            v10.build.footprint.gap = 77f;
            Assert.AreEqual(Latest - 10, GameConfigMigrations.Apply(v10), "버전 10 -> 최신: 11단계부터 마지막 단계까지의 항목 수");
            Assert.AreEqual(Latest, v10.schemaVersion);
            Assert.AreEqual(JsonUtility.ToJson(new FootprintConfig()), JsonUtility.ToJson(v10.build.footprint), "점유 반경 그룹을 코드 기본값으로");
            Assert.AreEqual(9, v10.build.launchPadCost, "발사대 건설 비용 사용자 값 보존");
            Assert.AreEqual(81, v10.build.turretCost, "건물 비용 보존");
            Assert.AreEqual(1234f, v10.transmission.maxDistance, "송신기-수신기 사용자 값 보존");
            Object.DestroyImmediate(v10);

            // 11단계까지 적용된 에셋(schemaVersion 11 = 에셋 연결 4단계 작업 전의 실제 에셋)에는 12단계 이후 항목만 적용된다: 기계 움직임 그룹과 아바타 그룹이 코드 기본값으로 들어가고 기존 사용자 값은 그대로다.
            GameConfig v11 = ScriptableObject.CreateInstance<GameConfig>();
            v11.schemaVersion = 11;
            v11.build.footprint.turret = 3.3f;       // 사용자가 11단계 이후에 고른 값: 12단계 항목이 건드리지 않는다
            v11.motion.drillDegPerSecond = 1f;       // 11단계 에셋에는 이 그룹이 없었다
            v11.motion.pistonCyclesPerSecond = 9f;
            v11.motion.radarDishDegPerSecond = 3f;
            Assert.AreEqual(Latest - 11, GameConfigMigrations.Apply(v11), "버전 11 -> 최신: 12단계부터 마지막 단계까지의 항목 수");
            Assert.AreEqual(Latest, v11.schemaVersion);
            Assert.AreEqual(JsonUtility.ToJson(new MotionConfig()), JsonUtility.ToJson(v11.motion), "기계 움직임 그룹을 코드 기본값으로 (드릴 120 / 기어 60 / 보조 드릴 180 도/초 / 피스톤 0.5 회/초 / 레이더 접시 15 도/초)");
            Assert.AreEqual(3.3f, v11.build.footprint.turret, "점유 반경 사용자 값 보존");
            Object.DestroyImmediate(v11);

            // 12단계까지 적용된 에셋(schemaVersion 12 = 에셋 연결 5단계 작업 전의 실제 에셋)에는 13단계 이후 항목만 적용된다: 아바타 그룹이 코드 기본값으로 들어가고 기존 사용자 값(기계 움직임 포함)은 그대로다.
            GameConfig v12 = ScriptableObject.CreateInstance<GameConfig>();
            v12.schemaVersion = 12;
            v12.motion.radarDishDegPerSecond = 7f;       // 사용자가 12단계 이후에 고른 값: 13단계 항목이 건드리지 않는다
            v12.build.footprint.laser = 4.4f;
            v12.avatar.armSpreadDegrees = 1f;            // 12단계 에셋에는 이 그룹이 없었다
            v12.avatar.firstPersonPistolForward = 9f;
            Assert.AreEqual(Latest - 12, GameConfigMigrations.Apply(v12), "버전 12 -> 최신: 13단계부터 마지막 단계까지의 항목 수");
            Assert.AreEqual(Latest, v12.schemaVersion);
            Assert.AreEqual(JsonUtility.ToJson(new AvatarConfig()), JsonUtility.ToJson(v12.avatar), "아바타 그룹을 코드 기본값으로 (팔 벌림 10도 / 총구 오른쪽 0.18 · 아래 0.15 · 앞 0.6m)");
            Assert.AreEqual(7f, v12.motion.radarDishDegPerSecond, "기계 움직임 사용자 값 보존");
            Assert.AreEqual(4.4f, v12.build.footprint.laser, "점유 반경 사용자 값 보존");
            Object.DestroyImmediate(v12);
            // 13단계까지 적용된 에셋(schemaVersion 13 = 3차 1단계 작업 전의 실제 에셋)에는 14단계 이후 항목만 적용된다: 포탑 점유 반경이 옛 기본값 2.5m 그대로인 에셋만
            // 새 모델(전원 단자 지주로 바닥이 넓어졌다)의 2.6m 로 바뀌고 사용자가 고친 값은 보존된다. 다른 점유 반경 사용자 값도 그대로다.
            GameConfig v13 = ScriptableObject.CreateInstance<GameConfig>();
            v13.schemaVersion = 13;
            v13.build.footprint.turret = 2.5f;          // 옛 기본값 그대로
            v13.build.footprint.laser = 4.4f;           // 사용자가 고친 값
            Assert.AreEqual(Latest - 13, GameConfigMigrations.Apply(v13), "버전 13 -> 최신: 14단계부터 마지막 단계까지의 항목 수");
            Assert.AreEqual(Latest, v13.schemaVersion);
            Assert.AreEqual(2.6f, v13.build.footprint.turret, "옛 기본값 2.5m 였던 포탑 점유 반경은 새 모델의 2.6m 로");
            Assert.AreEqual(4.4f, v13.build.footprint.laser, "다른 점유 반경 사용자 값 보존");
            Object.DestroyImmediate(v13);
            GameConfig v13b = ScriptableObject.CreateInstance<GameConfig>();
            v13b.schemaVersion = 13;
            v13b.build.footprint.turret = 3.3f;         // 사용자가 고친 값
            GameConfigMigrations.Apply(v13b);
            Assert.AreEqual(3.3f, v13b.build.footprint.turret, "사용자가 2.5m 가 아닌 값으로 고쳤다면 보존");
            Object.DestroyImmediate(v13b);
            // 14단계까지 적용된 에셋(schemaVersion 14 = 3차 2단계 작업 전의 실제 에셋)에는 15단계 항목만 적용된다: 우주선 그룹이 코드 기본값으로 들어가고 기존 사용자 값(점유 반경 · 발사대 건설 비용 · HUD)은 그대로다.
            // 적용한 뒤 사용자가 우주선 값을 고쳐도 다시 덮어쓰지 않는다. (로켓 그룹과 로켓 목적지 선택 화면의 HUD 설정은 필드가 없어져 에셋을 다시 저장할 때 사라질 뿐이라 마이그레이션이 필요 없다)
            GameConfig v14 = ScriptableObject.CreateInstance<GameConfig>();
            v14.schemaVersion = 14;
            v14.spaceship.buildCost = 1;               // 14단계 에셋에는 이 그룹이 없었다: 항목이 코드 기본값으로 맞추는지 보려고 일부러 다른 값에서 시작
            v14.spaceship.nearMaxSpeed = 2f;
            v14.spaceship.assistDefaultOn = false;
            v14.spaceship.levelDefaultOn = false;
            v14.build.footprint.turret = 3.3f;         // 사용자가 14단계 이후에 고른 값: 15단계 항목이 건드리지 않는다
            v14.build.launchPadCost = 77;
            v14.hud.statusPanelWidth = 650f;
            Assert.AreEqual(Latest - 14, GameConfigMigrations.Apply(v14), "버전 14 -> 최신: 15단계부터 마지막 단계까지의 항목 수");
            Assert.AreEqual(Latest, v14.schemaVersion);
            Assert.AreEqual(JsonUtility.ToJson(new SpaceshipConfig()), JsonUtility.ToJson(v14.spaceship), "우주선 그룹을 코드 기본값으로 (건조 비용 250 · 탑승 거리 5m · 천체 근처 500m · 최고 속도 150 / 600 · 부스트 x3 · 착륙 경사 25도 / 속도 10m/s · 감속 보조 · 수평 보정 켬)");
            Assert.AreEqual(2713, v14.spaceship.buildCost, "우주선 건조 비용 2713");
            Assert.IsTrue(v14.spaceship.assistDefaultOn && v14.spaceship.levelDefaultOn, "감속 보조 · 수평 보정 기본 켬");
            Assert.AreEqual(3.3f, v14.build.footprint.turret, "점유 반경 사용자 값 보존");
            Assert.AreEqual(77, v14.build.launchPadCost, "발사대 건설 비용 사용자 값 보존");
            Assert.AreEqual(650f, v14.hud.statusPanelWidth, "HUD 사용자 값 보존");
            // 적용 뒤 사용자가 우주선 값을 고친다 -> 다시 적용해도 덮어쓰지 않는다
            v14.spaceship.buildCost = 321;
            v14.spaceship.nearMaxSpeed = 200f;
            v14.spaceship.assistDefaultOn = false;
            Assert.AreEqual(0, GameConfigMigrations.Apply(v14), "이미 적용된 마이그레이션은 건너뛴다");
            Assert.AreEqual(321, v14.spaceship.buildCost, "사용자가 고친 우주선 건조 비용 보존");
            Assert.AreEqual(200f, v14.spaceship.nearMaxSpeed, "사용자가 고친 근처 최고 속도 보존");
            Assert.IsFalse(v14.spaceship.assistDefaultOn, "사용자가 끈 감속 보조 기본값 보존");
            Object.DestroyImmediate(v14);
            // 15단계(우주선 그룹)가 이미 적용된 에셋(schemaVersion 15)은 사용자가 고친 우주선 값을 건드리지 않는다 (이후 단계가 생겨도 우주선 그룹은 그대로)
            GameConfig v15 = ScriptableObject.CreateInstance<GameConfig>();
            v15.schemaVersion = 15;
            v15.spaceship.buildCost = 400;
            v15.spaceship.worldLimit = 25000f;
            Assert.AreEqual(Latest - 15, GameConfigMigrations.Apply(v15), "버전 15 -> 최신: 16단계부터 마지막 단계까지의 항목 수 (15단계가 마지막이면 0)");
            Assert.AreEqual(Latest, v15.schemaVersion);
            Assert.AreEqual(400, v15.spaceship.buildCost, "15단계 이후 에셋의 우주선 값 보존");
            Assert.AreEqual(25000f, v15.spaceship.worldLimit, "15단계 이후 에셋의 우주선 값 보존");
            Object.DestroyImmediate(v15);

            // 16단계 (3차 3단계, 전선 개편): 새 wire 그룹 · 기둥 비용 · 기둥 점유 반경은 코드 기본값, 자동 기둥이 없어져 바뀐 점유 반경은 '옛 기본값 그대로인 필드만' 새 값으로, 사용자가 고친 값은 보존
            GameConfig v15w = ScriptableObject.CreateInstance<GameConfig>();
            v15w.schemaVersion = 15;
            v15w.build.footprint.extractorByLevel = new[] { 5.4f, 6.9f, 8.8f, 11.2f, 15.0f };   // 옛 기본값 그대로
            v15w.build.footprint.missileLauncher = 2.5f;   // 옛 기본값
            v15w.build.footprint.laser = 4.4f;             // 사용자가 고친 값
            v15w.build.footprint.shieldGenerator = 2.8f;   // 옛 기본값
            v15w.build.footprint.transmitter = 3.0f;       // 옛 기본값
            v15w.build.footprint.receiver = 3.3f;          // 사용자가 고친 값 (옛 기본값 3.2 가 아니다)
            v15w.build.footprint.turret = 3.3f;            // 사용자가 고친 값 (16단계는 포탑을 건드리지 않는다)
            Assert.AreEqual(Latest - 15, GameConfigMigrations.Apply(v15w));
            Assert.AreEqual(Latest, v15w.schemaVersion);
            Assert.AreEqual(JsonUtility.ToJson(new WireConfig()), JsonUtility.ToJson(v15w.wire), "16단계: wire 그룹은 코드 기본값");
            Assert.AreEqual(217, v15w.build.wirePoleMk1Cost, "기둥 Mk1 건설 비용");
            Assert.AreEqual(434, v15w.build.wirePoleMk2Cost, "기둥 Mk2 건설 비용");
            Assert.AreEqual(760, v15w.build.wirePoleMk3Cost, "기둥 Mk3 건설 비용");
            Assert.AreEqual(0.5f, v15w.build.footprint.wirePole, "기둥 점유 반경");
            Assert.AreEqual(5.0f, v15w.build.footprint.extractorByLevel[0], "추출기 Lv1: 옛 기본값 5.4 -> 5.0");
            Assert.AreEqual(6.9f, v15w.build.footprint.extractorByLevel[1], "Lv2~5 는 그대로");
            Assert.AreEqual(2.1f, v15w.build.footprint.missileLauncher, "미사일 발사대: 옛 기본값 2.5 -> 2.1");
            Assert.AreEqual(4.4f, v15w.build.footprint.laser, "레이저: 사용자 값 보존");
            Assert.AreEqual(2.1f, v15w.build.footprint.shieldGenerator, "보호막: 옛 기본값 2.8 -> 2.1");
            Assert.AreEqual(2.3f, v15w.build.footprint.transmitter, "송신기: 옛 기본값 3.0 -> 2.3");
            Assert.AreEqual(3.3f, v15w.build.footprint.receiver, "수신기: 사용자 값 보존");
            Assert.AreEqual(3.3f, v15w.build.footprint.turret, "포탑 사용자 값 보존");
            // 적용 뒤 사용자가 고친 값은 다시 적용해도 덮어쓰지 않는다
            v15w.wire.maxLength = 150f;
            v15w.build.wirePoleMk2Cost = 55;
            v15w.build.footprint.missileLauncher = 3.0f;
            Assert.AreEqual(0, GameConfigMigrations.Apply(v15w), "이미 적용된 마이그레이션은 건너뛴다");
            Assert.AreEqual(150f, v15w.wire.maxLength, "사용자가 고친 전선 최대 길이 보존");
            Assert.AreEqual(55, v15w.build.wirePoleMk2Cost, "사용자가 고친 기둥 비용 보존");
            Assert.AreEqual(3.0f, v15w.build.footprint.missileLauncher, "사용자가 고친 점유 반경 보존");
            Object.DestroyImmediate(v15w);
            Metric.Log($"GameConfig 마이그레이션: 최신 버전 {GameConfigMigrations.LatestVersion}, 구 에셋(반지름 150, 별 1500, 생성 고도 200) -> 반지름 6000 / 별 30000 / 생성 고도 8000 / 포탑 기본 조준 기준 Nearest / 신규 방어시설 3종 설정과 건설 비용 · 탐지 · 레이더 · 송전탑 · 소행성 설정 기본값 적용 1회, 이후 사용자 값(8000/40000/5000/EarliestImpact/보호막 777/비용 5/기본 탐지 고도 123/레이더 반경 456/송전탑 반경 99/송전탑 비용 11/소행성 반지름 200/발사대 비용 44/송신기-수신기 최대 거리 5000/소행성 추출기 배율 0.25/송신기 비용 333/보호막 목록 줄 수 7/우주선 건조 비용 321) 보존, 버전 N 에셋에는 N+1단계부터 최신 단계까지의 항목만 적용되고 각 버전의 사용자 값은 보존된다 (버전 13 에셋의 포탑 점유 반경은 옛 기본값 2.5 만 새 모델의 2.6 으로, 버전 14 에셋은 15단계로 우주선 그룹만 코드 기본값을 받고 사용자가 고친 우주선 값은 보존)");
        }

        [Test]
        public void StepNumbersAreConsecutiveFromOne()
        {
            for (int i = 0; i < GameConfigMigrations.Steps.Count; i++) Assert.AreEqual(i + 1, GameConfigMigrations.Steps[i].Version);
        }

        [Test]
        public void NewAssetAndCodeDefaults_Agree_SoMigrationsAreNoOpsOnFreshAssets()
        {
            GameConfig fresh = ScriptableObject.CreateInstance<GameConfig>();
            GameConfig migrated = ScriptableObject.CreateInstance<GameConfig>();
            Assert.AreEqual(0, fresh.schemaVersion, "코드 기본 schemaVersion 은 0(미적용) - 새 에셋도 같은 경로로 마이그레이션을 거친다");
            GameConfigMigrations.Apply(migrated);
            migrated.schemaVersion = 0;
            Assert.AreEqual(JsonUtility.ToJson(fresh), JsonUtility.ToJson(migrated), "마이그레이션이 쓰는 값과 코드 기본값이 같아야 한다");
            Assert.AreEqual(6000f, fresh.planet.radius);
            Assert.AreEqual(22f, fresh.planet.gravity);
            Assert.AreEqual(30000f, fresh.fx.starRadius);
            Assert.AreEqual(8000f, fresh.wave.spawnAltitude, "2단계: 운석 생성 고도 8000m");
            Assert.AreEqual(300f, fresh.dropZone.startRadius);
            Assert.AreEqual(5400f, fresh.dropZone.maxReachSeconds);
            Assert.AreEqual(2f, fresh.dropZone.exponent);
            Assert.AreEqual(TurretTargetMode.Nearest, fresh.turret.defaultTargetMode, "3단계: 새 포탑의 기본 조준 기준은 가장 가까운 운석");
            Assert.AreEqual(300f, fresh.turret.range, "포탑 사거리(신규 시설 기본값의 비교 기준)");
            Assert.AreEqual(300f, fresh.missileLauncher.damage, "4단계: 미사일 한 발 피해");
            Assert.AreEqual(2.5f, fresh.missileLauncher.reloadSeconds, "8차: 재장전 2.5초");
            Assert.AreEqual(90f, fresh.laser.damagePerSecond, "4단계: 레이저 초당 피해");
            Assert.AreEqual(400f, fresh.shield.maxHp, "4단계: 보호막 최대 체력 (중형 운석 3개를 막는 정도)");
            Assert.AreEqual(3f, fresh.shield.regenDelaySeconds, "4단계: 마지막 충돌 뒤 3초");
            Assert.AreEqual(600f, fresh.shield.restartSeconds, "4단계: 재가동 600초 = 10분");
            Assert.AreEqual(0.5f, fresh.shield.hitFlashSeconds, "4단계(수정 라운드 11): 돔 연출 값도 GameConfig 에 있다 - 충돌 순간 밝아짐 0.5초");
            Assert.AreEqual(3f, fresh.shield.hitFlashEmissionBoost, "발광 최대 (1 + 3) = 4배");
            Assert.AreEqual(0.1f, fresh.shield.hitFlashAlphaBoost);
            Assert.AreEqual(0.5f, fresh.shield.lowHealthAlphaScale);
            Assert.AreEqual(0.6f, fresh.shield.lowHealthEmissionScale);
            Assert.AreEqual(500f, fresh.detection.baseAltitude, "5단계: 기본 탐지 고도 = 대기권 진입 고도 500m");
            Assert.AreEqual(7500f, fresh.detection.maxAltitude, "5단계: 최대 탐지 고도 7500m");
            Assert.AreEqual(1500f, fresh.radar.zoneRadius, "5단계: 레이더 담당 구역 반지름 1500m");
            Assert.AreEqual(1000f, fresh.radar.altitudeBonus, "5단계: 레이더당 +1000m");
            Assert.AreEqual(977, fresh.build.radarCost, "5단계: 레이더 건설 비용");
            Assert.AreEqual(60f, fresh.pylon.radius, "6단계: 송전탑 연결 반경 60m");
            Assert.AreEqual(0.1f, fresh.pylon.linkWidth, "6단계: 송전탑 연결선 굵기");
            Assert.AreEqual(760, fresh.build.pylonCost, "6단계: 송전탑 건설 비용");
            Assert.AreEqual(150f, fresh.asteroid.radius, "7단계: 소행성 반지름 150m (기존 행성 크기)");
            Assert.AreEqual(22f, fresh.asteroid.surfaceGravity, "7단계: 소행성 표면 중력 22 (기존 행성(반지름 150) 설정)");
            Assert.AreEqual(2500f, fresh.asteroid.orbits[0].altitude, "7단계: 낮은 궤도 지표 위 2500m");
            Assert.AreEqual(1200f, fresh.asteroid.orbits[0].periodSeconds, "7단계: 낮은 궤도 주기 20분");
            Assert.AreEqual(6000f, fresh.asteroid.orbits[1].altitude, "7단계: 높은 궤도 지표 위 6000m");
            Assert.AreEqual(2400f, fresh.asteroid.orbits[1].periodSeconds, "7단계: 높은 궤도 주기 40분");
            Assert.AreEqual(5, fresh.asteroid.asteroids.Length, "7단계: 소행성 5개");
            Assert.AreEqual(1085, fresh.build.launchPadCost, "8단계: 우주선 건조소(예전의 로켓 발사대) 건설 비용 1085");
            Assert.AreEqual(15000f, fresh.transmission.maxDistance, "송신기-수신기 연결 최대 거리 15000m");
            Assert.AreEqual(6f, fresh.transmission.antennaHeight, "9단계: 안테나 높이 6m");
            Assert.AreEqual(0.12f, fresh.transmission.linkWidth, "9단계: 연결선 굵기 0.12m (명세의 '가는 발광 선', 전선과 같은 굵기)");
            Assert.AreEqual(0.5f, fresh.asteroid.extractorOutputMultiplier, "9단계: 소행성 추출기 출력 배율 0.5");
            Assert.AreEqual(2170, fresh.build.transmitterCost, "9단계: 송신기 건설 비용 2170");
            Assert.AreEqual(2170, fresh.build.receiverCost, "9단계: 수신기 건설 비용 2170");
            Assert.AreEqual(4, fresh.hud.shieldListMaxLines, "10단계: 보호막 재가동 목록 최대 4줄");
            Assert.AreEqual(580f, fresh.hud.statusPanelWidth, "10단계: 상태 패널 최소 가로 580");
            Assert.AreEqual(800f, fresh.hud.statusPanelMaxWidth, "10단계: 상태 패널 최대 가로 800");
            Assert.AreEqual(30f, fresh.hud.statusRowHeight, "10단계: 상태 패널 한 줄 30");
            Assert.AreEqual(21, fresh.hud.statusFontSize, "10단계: 상태 패널 글자 크기 21");
            Assert.AreEqual(8f, fresh.hud.statusPadding, "10단계(수정 라운드 11): 상태 패널 위아래 여백 8");
            Assert.AreEqual(32f, fresh.hud.statusSidePadding, "상태 패널 좌우 여백 합 32");
            Assert.AreEqual(8f, fresh.hud.statusGap, "상태 패널과 웨이브 패널 사이 8");
            Assert.AreEqual(4f, fresh.hud.statusWidthSlack, "상태 패널 가로 오차 여유 4");
            Assert.AreEqual(0.9f, fresh.hud.statusBackgroundAlpha, "상태 패널 바탕 불투명도 0.9");
            Assert.AreEqual(1.0f, fresh.build.footprint.gap, "11단계: 건물 점유 사이 여백 1.0m");
            CollectionAssert.AreEqual(new[] { 5.0f, 6.9f, 8.8f, 11.2f, 15.0f }, fresh.build.footprint.extractorByLevel, "11단계 · 16단계: 추출기 Lv1~5 점유 반경 (자동 전선 기둥이 없어져 Lv1 은 모델 모서리 4.98m 를 올린 5.0)");
            Assert.AreEqual(2.1f, fresh.build.footprint.missileLauncher, "16단계: 미사일 발사대 점유 반경 (모서리 2.08m)");
            Assert.AreEqual(2.3f, fresh.build.footprint.laser, "16단계: 레이저 (모서리 2.26m)");
            Assert.AreEqual(2.1f, fresh.build.footprint.shieldGenerator, "16단계: 보호막 발생기 (모서리 2.05m)");
            Assert.AreEqual(2.3f, fresh.build.footprint.transmitter, "16단계: 송신기 (모서리 2.29m)");
            Assert.AreEqual(2.5f, fresh.build.footprint.receiver, "16단계: 수신기 (모서리 2.41m)");
            Assert.AreEqual(0.5f, fresh.build.footprint.wirePole, "16단계: 전선 기둥 (모서리 0.49m)");
            Assert.AreEqual(2.6f, fresh.build.footprint.turret, "11단계 · 14단계: 포탑 점유 반경 (새 모델 바닥 2.88x3.01, 원점에서 모서리까지 2.58m)");
            Assert.AreEqual(10.7f, fresh.build.footprint.launchPad, "11단계: 발사대 점유 반경 (모델 15m x 15m 의 모서리 10.6m)");
            Assert.AreEqual(120f, fresh.motion.drillDegPerSecond, "12단계: 추출기 드릴 120도/초");
            Assert.AreEqual(60f, fresh.motion.gearDegPerSecond, "12단계: 기어 60도/초 (드릴과 반대 방향)");
            Assert.AreEqual(180f, fresh.motion.auxDrillDegPerSecond, "12단계: Lv5 보조 드릴 180도/초");
            Assert.AreEqual(0.5f, fresh.motion.pistonCyclesPerSecond, "12단계: 피스톤 왕복 0.5회/초");
            Assert.AreEqual(15f, fresh.motion.radarDishDegPerSecond, "12단계: 레이더 접시 15도/초 (24초에 한 바퀴)");
            Assert.AreEqual(10f, fresh.avatar.armSpreadDegrees, "13단계: 차렷 자세 팔 벌림 10도");
            Assert.AreEqual(0.18f, fresh.avatar.firstPersonPistolRight, "13단계: 1인칭 권총 총구 오른쪽 0.18m");
            Assert.AreEqual(0.15f, fresh.avatar.firstPersonPistolDown, "13단계: 아래 0.15m");
            Assert.AreEqual(0.6f, fresh.avatar.firstPersonPistolForward, "13단계: 앞 0.6m (예전 1인칭 궤적 시작 위치)");
            Assert.AreEqual(2713, fresh.spaceship.buildCost, "15단계: 우주선 건조 비용 2713");
            Assert.Greater(fresh.spaceship.buildCost, fresh.build.launchPadCost, "우주선(250)은 건조소 건설(100)보다 비싸다");
            Assert.AreEqual(5f, fresh.spaceship.boardRange, "15단계: 탑승 거리 5m");
            Assert.AreEqual(500f, fresh.spaceship.nearAltitude, "15단계: 천체 근처 = 지표에서 500m 이내");
            Assert.AreEqual(150f, fresh.spaceship.nearMaxSpeed, "15단계: 천체 근처 최고 속도 150m/s");
            Assert.AreEqual(600f, fresh.spaceship.farMaxSpeed, "15단계: 먼 곳 최고 속도 600m/s");
            Assert.AreEqual(3f, fresh.spaceship.boostSpeedMultiplier, "15단계: 부스트 x3");
            Assert.AreEqual(25f, fresh.spaceship.landingMaxTiltDeg, "15단계: 착륙 경사 25도 이하");
            Assert.AreEqual(10f, fresh.spaceship.landingMaxSpeed, "15단계: 착륙 속도 10m/s 이하");
            Assert.IsTrue(fresh.spaceship.assistDefaultOn, "15단계: 감속 보조 기본 켬");
            Assert.IsTrue(fresh.spaceship.levelDefaultOn, "15단계: 수평 보정 기본 켬");
            // 제안값 (명세에 없고 구현이 정한 값 - 사람이 조종해 보며 조정한다): 마이그레이션이 대입하는 값 = 코드 기본값. 값을 조정하면 이 단정과 SpaceshipConfig 기본값을 같이 고친다.
            Assert.AreEqual(70f, fresh.spaceship.forwardAccel, "제안값: 앞뒤 추력 가속도");
            Assert.AreEqual(45f, fresh.spaceship.strafeAccel, "제안값: 좌우 추력 가속도");
            Assert.AreEqual(55f, fresh.spaceship.verticalAccel, "제안값: 상하 추력 가속도 (천체 근처 중력 22 보다 크다)");
            Assert.AreEqual(2f, fresh.spaceship.boostAccelMultiplier, "제안값: 부스트 추력 배율");
            Assert.AreEqual(60f, fresh.spaceship.assistAccel, "제안값: 감속 보조 가속도 (중력 22 보다 크다)");
            Assert.AreEqual(120f, fresh.spaceship.overspeedDecel, "제안값: 최고 속도 초과 감속");
            Assert.AreEqual(0.12f, fresh.spaceship.lookSensitivity, "제안값: 마우스 감도");
            Assert.AreEqual(110f, fresh.spaceship.maxTurnRate, "제안값: 최대 회전 각속도");
            Assert.AreEqual(100f, fresh.spaceship.rollRate, "제안값: Q / E 롤 각속도");
            Assert.AreEqual(9f, fresh.spaceship.turnResponse, "제안값: 회전 반응 속도");
            Assert.AreEqual(70f, fresh.spaceship.levelRate, "제안값: 수평 보정 각속도");
            Assert.AreEqual(60f, fresh.spaceship.gearDeployAltitude, "제안값: 착륙 다리를 펼치는 고도");
            Assert.AreEqual(85f, fresh.spaceship.gearRetractAltitude, "제안값: 착륙 다리를 접는 고도 (펼치는 고도보다 높다)");
            Assert.AreEqual(1.4f, fresh.spaceship.gearFoldSeconds, "제안값: 착륙 다리 접고 펴는 시간");
            Assert.AreEqual(82f, fresh.spaceship.gearFoldDegrees, "제안값: 착륙 다리 접는 각도 (아트 manifest gear_fold_degrees)");
            Assert.AreEqual(5f, fresh.spaceship.bounceSpeed, "제안값: 튕김 속도");
            Assert.AreEqual(0.6f, fresh.spaceship.bounceLockSeconds, "제안값: 튕긴 뒤 조종 잠금 시간");
            Assert.AreEqual(0.5f, fresh.spaceship.settleSeconds, "제안값: 착륙 뒤 앉히는 시간");
            Assert.AreEqual(1.1f, fresh.spaceship.shipyardDeckHeight, "제안값: 건조소 갑판 윗면 높이");
            Assert.AreEqual(8.7f, fresh.spaceship.footprintRadius, "제안값: 착륙한 우주선의 점유 반경");
            Assert.AreEqual(26f, fresh.spaceship.chaseDistance, "제안값: 추적 카메라 뒤 거리");
            Assert.AreEqual(7f, fresh.spaceship.chaseHeight, "제안값: 추적 카메라 위 높이");
            Assert.AreEqual(70f, fresh.spaceship.chaseFov, "제안값: 추적 카메라 시야각");
            Assert.AreEqual(85f, fresh.spaceship.cockpitFov, "제안값: 조종석 시야각");
            Assert.AreEqual(7f, fresh.spaceship.cameraFollowRate, "제안값: 추적 카메라 반응 속도");
            Assert.AreEqual(140f, fresh.spaceship.exhaustMaxRate, "제안값: 배기 입자 수");
            Assert.AreEqual(40000f, fresh.spaceship.worldLimit, "제안값: 세계 경계 (별 구 반지름 30000 보다 멀다)");
            Assert.AreEqual(5, HudConfig.ShieldListLimit, "보호막 목록 줄 수 허용 한계 5 (HudLayoutTests 가 0~5 의 겹침 0 을 본다)");
            Assert.Greater(fresh.build.transmitterCost, fresh.build.pylonCost, "송신기는 송전탑(70)보다 비싸다");
            Assert.Greater(fresh.build.receiverCost, fresh.build.pylonCost, "수신기는 송전탑(70)보다 비싸다");
            Object.DestroyImmediate(fresh);
            Object.DestroyImmediate(migrated);
        }

        [Test]
        public void ConfigDataWithoutTheNewTurretField_UsesTheCodeDefault()
        {
            // 3단계 이전에 저장된 데이터에는 turret.defaultTargetMode 가 없다: 없는 필드는 코드 기본값(Nearest)이 쓰여야 한다.
            // (Unity 가 에셋을 불러올 때와 같이 생성자의 필드 초기값에서 시작해 있는 필드만 덮어쓴다 - 구 포탑 설정에는 이 필드가 없다)
            TurretConfig old = JsonUtility.FromJson<TurretConfig>("{\"energyConsumption\":12,\"range\":77,\"damage\":5,\"fireRate\":12,\"turnSpeedDeg\":540,\"aimToleranceDeg\":5}");
            Assert.AreEqual(77f, old.range, "있는 필드는 읽는다");
            Assert.AreEqual(TurretTargetMode.Nearest, old.defaultTargetMode, "없는 필드는 코드 기본값");
            Assert.AreEqual(0, (int)TurretTargetMode.Nearest, "에셋에는 숫자로 저장된다: Nearest = 0");
            Assert.AreEqual(1, (int)TurretTargetMode.EarliestImpact, "EarliestImpact = 1");
            Metric.Log($"포탑 기본 조준 기준: 새 필드가 없는 구 데이터 -> {old.defaultTargetMode} (코드 기본값), 열거 번호 Nearest={(int)TurretTargetMode.Nearest} / EarliestImpact={(int)TurretTargetMode.EarliestImpact}");
        }

        [Test]
        public void TheAssetFile_ActuallyContainsTheNewValues()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameConfig>(AssetPath);
            Assert.IsNotNull(asset);
            Assert.AreEqual(GameConfigMigrations.LatestVersion, asset.schemaVersion);
            Assert.AreEqual(6000f, asset.planet.radius);
            Assert.AreEqual(22f, asset.planet.gravity, "중력은 22 유지");
            Assert.AreEqual(30000f, asset.fx.starRadius);
            Assert.AreEqual(8000f, asset.wave.spawnAltitude, "2단계: 운석 생성 고도 8000m");
            Assert.GreaterOrEqual(GameConfigMigrations.LatestVersion, 16, "마이그레이션 항목: 2차 10단계까지 10개 + 에셋 연결 3개(점유 반경 · 기계 움직임 · 아바타) + 3차 1단계(포탑 점유 반경) + 3차 2단계(우주선 그룹) + 3차 3단계(전선 그룹) 이후");
            Assert.AreEqual(TurretTargetMode.Nearest, asset.turret.defaultTargetMode, "3단계: 에셋의 새 포탑 기본 조준 기준 = 가장 가까운 운석");

            // 4단계 신규 그룹: 에셋 값 = 코드 기본값 (그룹 전체와 비용 필드 3개)
            Assert.AreEqual(JsonUtility.ToJson(new MissileLauncherConfig()), JsonUtility.ToJson(asset.missileLauncher), "미사일 발사대 설정");
            Assert.AreEqual(JsonUtility.ToJson(new LaserConfig()), JsonUtility.ToJson(asset.laser), "레이저 설정");
            Assert.AreEqual(JsonUtility.ToJson(new ShieldConfig()), JsonUtility.ToJson(asset.shield), "보호막 설정");
            var buildDefaults = new BuildConfig();
            Assert.AreEqual(buildDefaults.missileLauncherCost, asset.build.missileLauncherCost);
            Assert.AreEqual(buildDefaults.laserCost, asset.build.laserCost);
            Assert.AreEqual(buildDefaults.shieldGeneratorCost, asset.build.shieldGeneratorCost);

            // 5단계 신규 그룹: 에셋 값 = 코드 기본값 (탐지 · 레이더 그룹 전체와 레이더 비용)
            Assert.AreEqual(JsonUtility.ToJson(new DetectionConfig()), JsonUtility.ToJson(asset.detection), "탐지 설정");
            Assert.AreEqual(JsonUtility.ToJson(new RadarConfig()), JsonUtility.ToJson(asset.radar), "레이더 설정");
            Assert.AreEqual(buildDefaults.radarCost, asset.build.radarCost);

            // 6단계 신규 그룹: 에셋 값 = 코드 기본값 (송전탑 그룹 전체와 송전탑 비용)
            Assert.AreEqual(JsonUtility.ToJson(new PylonConfig()), JsonUtility.ToJson(asset.pylon), "송전탑 설정");
            Assert.AreEqual(buildDefaults.pylonCost, asset.build.pylonCost);

            // 7단계 신규 그룹: 에셋 값 = 코드 기본값 (소행성 그룹 전체: 반지름 · 중력 · 궤도 2개 · 소행성 5개 · 메시 분할)
            Assert.AreEqual(JsonUtility.ToJson(new AsteroidConfig()), JsonUtility.ToJson(asset.asteroid), "소행성 설정");

            // 8단계: 우주선 건조소(발사대) 건설 비용 (8단계에 생긴 로켓 그룹은 3차 2단계에서 없어졌다)
            Assert.AreEqual(buildDefaults.launchPadCost, asset.build.launchPadCost);

            // 9단계: 송신기-수신기 그룹, 소행성 추출기 배율(위 소행성 그룹 전체 비교에 포함), 송수신기 건설 비용
            Assert.AreEqual(JsonUtility.ToJson(new TransmissionConfig()), JsonUtility.ToJson(asset.transmission), "송신기-수신기 설정");
            Assert.AreEqual(buildDefaults.transmitterCost, asset.build.transmitterCost);
            Assert.AreEqual(buildDefaults.receiverCost, asset.build.receiverCost);
            Assert.AreEqual(0.5f, asset.asteroid.extractorOutputMultiplier);

            // 10단계: HUD 그룹
            Assert.AreEqual(JsonUtility.ToJson(new HudConfig()), JsonUtility.ToJson(asset.hud), "HUD 설정");

            // 3차 2단계(15단계): 우주선 그룹 (에셋 값 = 코드 기본값)
            Assert.AreEqual(JsonUtility.ToJson(new SpaceshipConfig()), JsonUtility.ToJson(asset.spaceship), "우주선 설정");

            // 3차 3단계(16단계): 전선 그룹 · 전선 기둥 건설 비용 · 기둥 점유 반경 (에셋 값 = 코드 기본값)
            Assert.AreEqual(JsonUtility.ToJson(new WireConfig()), JsonUtility.ToJson(asset.wire), "전선 설정");
            Assert.AreEqual(buildDefaults.wirePoleMk1Cost, asset.build.wirePoleMk1Cost);
            Assert.AreEqual(buildDefaults.wirePoleMk2Cost, asset.build.wirePoleMk2Cost);
            Assert.AreEqual(buildDefaults.wirePoleMk3Cost, asset.build.wirePoleMk3Cost);
            Assert.AreEqual(buildDefaults.extractorTier2Cost, asset.build.extractorTier2Cost);
            Assert.AreEqual(buildDefaults.extractorTier3Cost, asset.build.extractorTier3Cost);
            CollectionAssert.AreEqual(new EnergyConfig().outputByTier, asset.energy.outputByTier);
            CollectionAssert.AreEqual(new EnergyConfig().levelGlow, asset.energy.levelGlow);
            CollectionAssert.AreEqual(new EnergyConfig().upgradeCostRatios, asset.energy.upgradeCostRatios);
            Assert.AreEqual(3, asset.energy.tierMaxLevel);
            Assert.AreEqual(JsonUtility.ToJson(new FootprintConfig()), JsonUtility.ToJson(asset.build.footprint), "점유 반경 (16단계 새 값 포함)");

            // 로드된 객체가 필드 초기값으로 채워진 것이 아니라 파일에 실제로 직렬화돼 있는지 YAML 텍스트로 확인한다.
            string yaml = ReadYaml(AssetPath);
            StringAssert.IsMatch(@"schemaVersion: " + GameConfigMigrations.LatestVersion + @"\b", yaml);
            StringAssert.IsMatch(@"planet:\s*\n\s+radius: 6000\n\s+gravity: 22\n", yaml);
            StringAssert.IsMatch(@"starRadius: 30000\b", yaml);
            StringAssert.IsMatch(@"planetSurface:\s*\n\s+enabled: 1\n\s+gridResolution: 16\n", yaml);
            StringAssert.IsMatch(@"maxDepth: 8\b", yaml);
            StringAssert.IsMatch(@"spawnAltitude: 8000\b", yaml);
            StringAssert.IsMatch(@"dropZone:\s*\n\s+startRadius: 300\n\s+maxReachSeconds: 5400\n\s+exponent: 2\n", yaml);
            StringAssert.IsMatch(@"turret:\s*\n\s+energyConsumption: 12\n\s+range: 300\n\s+groundRange: 150\n\s+damage: 5\n\s+fireRate: 12\n\s+turnSpeedDeg: 540\n\s+aimToleranceDeg: 5\n\s+defaultTargetMode: 0\n", yaml);
            // 4단계: 신규 그룹 3개가 파일에 실제로 직렬화돼 있다 (값은 명세에 정한 기본값)
            StringAssert.IsMatch(@"missileLauncher:\s*\n\s+energyConsumption: 14\n\s+range: 1500\n\s+reloadSeconds: 2\.5\n\s+damage: 300\n\s+missileSpeed: 250\n\s+turnSpeedDeg: 360\n\s+missileLifetime: 8\n\s+hitMargin: 0.5\n", yaml);
            StringAssert.IsMatch(@"laser:\s*\n\s+energyConsumption: 18\n\s+range: 600\n\s+groundRange: 200\n\s+damagePerSecond: 90\n\s+beamWidth: 0.3\n\s+sparkIntervalSeconds: 0.1\n", yaml);
            StringAssert.IsMatch(@"shield:\s*\n\s+energyConsumption: 15\n\s+radius: 80\n\s+maxHp: 400\n\s+regenDelaySeconds: 3\n\s+regenPerSecond: 20\n\s+restartSeconds: 600\n\s+hitFlashSeconds: 0.5\n\s+hitFlashEmissionBoost: 3\n\s+hitFlashAlphaBoost: 0.1\n\s+lowHealthAlphaScale: 0.5\n\s+lowHealthEmissionScale: 0.6\n", yaml);
            // 5단계: 신규 그룹 2개와 레이더 비용이 파일에 실제로 직렬화돼 있다 (값은 명세에 정한 기본값)
            StringAssert.IsMatch(@"detection:\s*\n\s+baseAltitude: 500\n\s+maxAltitude: 7500\n\s+hudMarkerMax: 32\n\s+impactMarkerMax: 24\n\s+impactMarkerPillarHeight: 60\n\s+impactMarkerPillarWidth: 0.6\n\s+impactMarkerRingWidth: 0.8\n\s+impactMarkerLift: 0.3\n", yaml);
            StringAssert.IsMatch(@"radar:\s*\n\s+energyConsumption: 10\n\s+zoneRadius: 1500\n\s+altitudeBonus: 1000\n", yaml);
            // 6단계: 송전탑 그룹과 송전탑 비용이 파일에 실제로 직렬화돼 있다
            StringAssert.IsMatch(@"pylon:\s*\n\s+radius: 60\n\s+linkWidth: 0.1\n", yaml);
            // 7단계: 소행성 그룹이 파일에 실제로 직렬화돼 있다 (반지름 150 / 중력 22 / 궤도 2개 / 소행성 5개 / 메시 분할 256x128)
            StringAssert.IsMatch(@"asteroid:\s*\n\s+radius: 150\n\s+surfaceGravity: 22\n\s+orbits:\s*\n\s+- label: L\n\s+altitude: 2500\n\s+periodSeconds: 1200\n\s+inclinationDeg: 25\n\s+ascendingNodeDeg: 0\n\s+- label: H\n\s+altitude: 6000\n\s+periodSeconds: 2400\n\s+inclinationDeg: 65\n\s+ascendingNodeDeg: 90\n\s+asteroids:\s*\n(\s+- orbit: [01]\n\s+phaseDeg: [0-9]+\n){5}\s+meshLongitudeSegments: 256\n\s+meshLatitudeSegments: 128\n\s+extractorOutputMultiplier: 0.5\n", yaml);
            // 9단계: 송신기-수신기 그룹이 파일에 실제로 직렬화돼 있다 (소행성 추출기 배율은 위 소행성 정규식에 포함)
            StringAssert.IsMatch(@"transmission:\s*\n\s+maxDistance: 15000\n\s+antennaHeight: 6\n\s+linkWidth: 0.12\n", yaml);
            // 10단계: HUD 그룹이 파일에 실제로 직렬화돼 있다
            StringAssert.IsMatch(@"hud:\s*\n\s+waveFontSize: 24\n\s+shieldListMaxLines: 4\n\s+statusPanelWidth: 580\n\s+statusPanelMaxWidth: 800\n\s+statusRowHeight: 30\n\s+statusFontSize: 21\n\s+statusPadding: 8\n\s+statusSidePadding: 32\n\s+statusGap: 8\n\s+statusWidthSlack: 4\n\s+statusBackgroundAlpha: 0.9\n", yaml);
            StringAssert.IsMatch(@"build:\s*\n\s+buildRange: 30\n\s+footprint:\s*\n\s+gap: 1\n\s+extractorByLevel:\s*\n(\s+- [0-9.]+\n){5}\s+turret: 2.6\n\s+missileLauncher: 2.1\n\s+laser: 2.3\n\s+shieldGenerator: 2.1\n\s+radar: 5.7\n\s+pylon: 3.2\n\s+launchPad: 10.7\n\s+transmitter: 2.3\n\s+receiver: 2.5\n\s+wirePole: 0.5\n\s+nukeSilo: 7.1\n\s+headquarters: 5.7\n\s+extractorCost: 651\n\s+turretCost: 868\n\s+missileLauncherCost: 1302\n\s+laserCost: 1085\n\s+shieldGeneratorCost: 1628\n\s+radarCost: 977\n\s+pylonCost: 760\n\s+launchPadCost: 1085\n\s+transmitterCost: 2170\n\s+receiverCost: 2170\n\s+wirePoleMk1Cost: 217\n\s+wirePoleMk2Cost: 434\n\s+wirePoleMk3Cost: 760\n\s+extractorTier2Cost: 2604\n\s+extractorTier3Cost: 7812\n\s+extractorWood: 217\n\s+extractorTier2Wood: 868\n\s+extractorTier3Wood: 2604\n\s+turretWood: 217\n\s+missileLauncherWood: 217\n\s+laserWood: 109\n\s+shieldGeneratorWood: 326\n\s+radarWood: 326\n\s+pylonWood: 543\n\s+launchPadWood: 651\n\s+transmitterWood: 434\n\s+receiverWood: 434\n\s+wirePoleMk1Wood: 163\n\s+wirePoleMk2Wood: 326\n\s+wirePoleMk3Wood: 543\n", yaml);
            // 3차 3단계(16단계): 전선 그룹이 파일에 실제로 직렬화돼 있다 (키 순서 = WireConfig 의 필드 순서)
            StringAssert.IsMatch(@"wire:\s*\n\s+maxLength: 100\n\s+pylonMaxLength: 300\n\s+metersPerCost: 25\n\s+costScaleTwentieths: 217\n\s+buildingCapacity: 1\n\s+pylonCapacity: 4\n\s+poleCapacityMk1: 4\n\s+poleCapacityMk2: 7\n\s+poleCapacityMk3: 10\n\s+sagRatio: 0.03\n\s+groundClearance: 0.3\n\s+pickRadius: 0.6\n\s+aimRange: 30\n\s+extractorCapacity: 3\n\s+hqCapacity: 3\n", yaml);
            // 에셋 연결 4단계: 기계 움직임 그룹이 파일에 실제로 직렬화돼 있다
            StringAssert.IsMatch(@"motion:\s*\n\s+drillDegPerSecond: 120\n\s+gearDegPerSecond: 60\n\s+auxDrillDegPerSecond: 180\n\s+pistonCyclesPerSecond: 0.5\n\s+radarDishDegPerSecond: 15\n", yaml);
            // 에셋 연결 5단계: 아바타 그룹이 파일에 실제로 직렬화돼 있다
            StringAssert.IsMatch(@"avatar:\s*\n\s+armSpreadDegrees: 10\n\s+firstPersonPistolRight: 0.18\n\s+firstPersonPistolDown: 0.15\n\s+firstPersonPistolForward: 0.6\n", yaml);
            // 3차 2단계(15단계): 우주선 그룹이 파일에 실제로 직렬화돼 있다. 키 순서 = SpaceshipConfig 의 필드 순서다.
            // 명세로 정해진 값 10개는 값까지 보고 나머지 제안값은 키 이름과 숫자 형태만 본다 (제안값은 조종해 보며 조정하는 값이라 값 자체는 위의 '에셋 값 = 코드 기본값' 비교가 본다).
            var shipYaml = new System.Text.StringBuilder(@"spaceship:\s*\n\s+buildCost: 2713\n\s+boardRange: 5\n\s+nearAltitude: 500\n\s+nearMaxSpeed: 150\n\s+farMaxSpeed: 600\n\s+boostSpeedMultiplier: 3\n\s+landingMaxTiltDeg: 25\n\s+landingMaxSpeed: 10\n\s+assistDefaultOn: 1\n\s+levelDefaultOn: 1\n");
            string[] shipKeys =
            {
                "forwardAccel", "strafeAccel", "verticalAccel", "boostAccelMultiplier", "assistAccel", "overspeedDecel",
                "lookSensitivity", "maxTurnRate", "rollRate", "turnResponse", "levelRate",
                "autoLandMaxAltitude", "autoLandDescentSpeed", "takeoffHeight", "altitudeHoldAcceleration",
                "altitudeHoldResponse", "hullRadius", "collisionSkin",
                "gearDeployAltitude", "gearRetractAltitude", "gearFoldSeconds", "gearFoldDegrees", "bounceSpeed", "bounceLockSeconds", "settleSeconds",
                "shipyardDeckHeight", "footprintRadius",
                "chaseDistance", "chaseHeight", "chaseFov", "cockpitFov", "cameraFollowRate",
                "exhaustMaxRate", "worldLimit",
            };
            foreach (string key in shipKeys) shipYaml.Append(@"\s+").Append(key).Append(@": -?[0-9.eE+-]+\n");
            StringAssert.IsMatch(shipYaml.ToString(), yaml);

            // 새 그룹의 값이 코드 기본값과 같다
            var defaults = new PlanetSurfaceConfig();
            PlanetSurfaceConfig s = asset.planetSurface;
            Assert.AreEqual(defaults.gridResolution, s.gridResolution);
            Assert.AreEqual(defaults.minDepth, s.minDepth);
            Assert.AreEqual(defaults.maxDepth, s.maxDepth);
            Assert.AreEqual(defaults.splitDistanceFactor, s.splitDistanceFactor);
            Assert.AreEqual(defaults.chunksPerFrame, s.chunksPerFrame);
            Assert.AreEqual(defaults.skirtDepthRatio, s.skirtDepthRatio);

            // 2단계 새 그룹 dropZone: 에셋 값 = 코드 기본값 = 명세 값 (시작 반경 300m, 90분 = 5400초, 선형)
            var zoneDefaults = new DropZoneConfig();
            Assert.AreEqual(zoneDefaults.startRadius, asset.dropZone.startRadius);
            Assert.AreEqual(zoneDefaults.maxReachSeconds, asset.dropZone.maxReachSeconds);
            Assert.AreEqual(zoneDefaults.exponent, asset.dropZone.exponent);
            Assert.AreEqual(300f, asset.dropZone.startRadius);
            Assert.AreEqual(5400f, asset.dropZone.maxReachSeconds);
            Assert.AreEqual(2f, asset.dropZone.exponent);
            Metric.Log($"GameConfig 에셋 파일: schemaVersion {asset.schemaVersion}, 행성 반지름 {asset.planet.radius}m, 중력 {asset.planet.gravity}, 별 구 반지름 {asset.fx.starRadius}m, 청크 격자 {s.gridResolution}칸/깊이 {s.minDepth}~{s.maxDepth}/분할 계수 {s.splitDistanceFactor}/프레임당 {s.chunksPerFrame}개/스커트 {s.skirtDepthRatio:P1}, 운석 생성 고도 {asset.wave.spawnAltitude}m, 낙하 구역 시작 반경 {asset.dropZone.startRadius}m / 최대 도달 {asset.dropZone.maxReachSeconds}초 / 곡선 {asset.dropZone.exponent}, 새 포탑 기본 조준 기준 {asset.turret.defaultTargetMode} (에셋 파일 값 defaultTargetMode: {(int)asset.turret.defaultTargetMode})");
        }

        [Test]
        public void TheGameScene_HasTheNewCameraClipPlanes()
        {
            string yaml = ReadYaml(PrototypeBuilder.ScenePath);
            Match far = Regex.Match(yaml, @"far clip plane: ([0-9.eE+-]+)");
            Match near = Regex.Match(yaml, @"near clip plane: ([0-9.eE+-]+)");
            Assert.IsTrue(far.Success && near.Success, "씬에 카메라가 있어야 한다");
            Assert.AreEqual(PrototypeBuilder.CameraFarClip, float.Parse(far.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
            Assert.AreEqual(0.1f, float.Parse(near.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), 1e-6f);
            Metric.Log($"Game 씬 카메라: near {near.Groups[1].Value}, far {far.Groups[1].Value}");
        }
    }
}
