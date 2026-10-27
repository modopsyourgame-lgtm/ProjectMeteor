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
            c.rocket.launchCost = 1;          // 8단계 이전 에셋에는 신규 그룹(로켓)이 없었다: 항목이 코드 기본값으로 맞추는지 보려고 일부러 다른 값에서 시작
            c.rocket.flightSeconds = 2f;
            c.rocket.requireDestinationPad = true;
            c.rocket.planetLandingLocalDirection = Vector3.right;
            c.build.launchPadCost = 3;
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
            c.hud.rocketColumnGap = 4f;
            c.hud.rocketRowSpacing = 5f;
            c.hud.statusPadding = 1f;         // 10단계 수정 라운드 11: 배치 값(여백 · 간격 · 글자 크기 · 바탕 불투명도 · 최소 가로)도 설정으로 올라왔다 - 같은 방식으로 다른 값에서 시작
            c.hud.statusSidePadding = 2f;
            c.hud.statusGap = 3f;
            c.hud.statusWidthSlack = 5f;
            c.hud.statusBackgroundAlpha = 0.1f;
            c.hud.rocketLift = 6f;
            c.hud.rocketPanelPadding = 7f;
            c.hud.rocketPanelMinWidth = 150f;
            c.hud.rocketTitleFontSize = 11;
            c.hud.rocketHeaderFontSize = 12;
            c.hud.rocketSelectableFontSize = 13;
            c.hud.rocketColumnHeaderFontSize = 14;
            c.hud.rocketRowFontSize = 15;
            c.hud.rocketFooterFontSize = 16;
            c.hud.rocketMarginTop = 17f;
            c.hud.rocketTitleGap = 18f;
            c.hud.rocketHeaderGap = 19f;
            c.hud.rocketSelectableGap = 20f;
            c.hud.rocketColumnHeaderGap = 21f;
            c.hud.rocketTableGap = 22f;
            c.hud.rocketMarginBottom = 23f;
            c.hud.rocketCellSlack = 24f;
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
            Assert.AreEqual(JsonUtility.ToJson(new RocketConfig()), JsonUtility.ToJson(c.rocket), "8단계 항목: 로켓 그룹(발사 비용 150 · 비행 20초 · 이륙/착륙 15% · 높이 60m · 내려놓는 거리 8m · 발사대 필수 false · 기본 착륙 지점 · 휨 시작 160도)을 코드 기본값으로");
            Assert.AreEqual(new BuildConfig().launchPadCost, c.build.launchPadCost, "8단계 항목: 발사대 건설 비용");
            Assert.AreEqual(JsonUtility.ToJson(new TransmissionConfig()), JsonUtility.ToJson(c.transmission), "9단계 항목: 송신기-수신기 그룹(최대 거리 9000m · 안테나 높이 6m · 연결선 굵기 0.12m)을 코드 기본값으로");
            Assert.AreEqual(new AsteroidConfig().extractorOutputMultiplier, c.asteroid.extractorOutputMultiplier, "9단계 항목: 소행성 추출기 출력 배율 0.5");
            Assert.AreEqual(new BuildConfig().transmitterCost, c.build.transmitterCost, "9단계 항목: 송신기 건설 비용");
            Assert.AreEqual(new BuildConfig().receiverCost, c.build.receiverCost, "9단계 항목: 수신기 건설 비용");
            Assert.AreEqual(JsonUtility.ToJson(new HudConfig()), JsonUtility.ToJson(c.hud), "10단계 항목: HUD 그룹(보호막 목록 4줄 · 상태 패널 580x30 글자 21 · 목적지 표 열 간격 36 / 줄 간격 6 · 배치 값 22개)을 코드 기본값으로");
            Assert.AreEqual(JsonUtility.ToJson(new FootprintConfig()), JsonUtility.ToJson(c.build.footprint), "11단계 항목: 건물별 점유 반경 그룹(추출기 Lv1~5 5.4/6.9/8.8/11.2/15.0 · 포탑 2.5 · ... · 여백 1.0)을 코드 기본값으로");
            Assert.AreEqual(13f, c.rocket.landingOffsetMeters, "11단계 항목: 로켓 8단계 항목이 코드 기본값(13m)으로 만든 에셋은 그대로 13m");
            Assert.AreEqual(JsonUtility.ToJson(new MotionConfig()), JsonUtility.ToJson(c.motion), "12단계 항목: 기계 움직임 그룹(드릴 120 / 기어 60 / 보조 드릴 180 도/초 · 피스톤 0.5 회/초 · 레이더 접시 15 도/초)을 코드 기본값으로");
            Assert.AreEqual(JsonUtility.ToJson(new AvatarConfig()), JsonUtility.ToJson(c.avatar), "13단계 항목: 아바타 그룹(차렷 팔 벌림 10도 · 1인칭 권총 총구 오른쪽 0.18 / 아래 0.15 / 앞 0.6m)을 코드 기본값으로");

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
            c.rocket.launchCost = 222;
            c.build.launchPadCost = 44;
            c.transmission.maxDistance = 5000f;
            c.asteroid.extractorOutputMultiplier = 0.25f;
            c.build.transmitterCost = 333;
            c.hud.shieldListMaxLines = 7;
            c.build.footprint.turret = 3.3f;
            c.rocket.landingOffsetMeters = 21f;
            c.motion.radarDishDegPerSecond = 33f;
            c.avatar.armSpreadDegrees = 25f;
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
            Assert.AreEqual(222, c.rocket.launchCost, "8단계 값도 다시 덮어쓰지 않는다 (사용자가 고친 발사 비용 보존)");
            Assert.AreEqual(44, c.build.launchPadCost);
            Assert.AreEqual(5000f, c.transmission.maxDistance, "9단계 값도 다시 덮어쓰지 않는다 (사용자가 고친 송신기-수신기 최대 거리 보존)");
            Assert.AreEqual(0.25f, c.asteroid.extractorOutputMultiplier, "소행성 추출기 배율도 보존");
            Assert.AreEqual(333, c.build.transmitterCost);
            Assert.AreEqual(7, c.hud.shieldListMaxLines, "10단계 값도 다시 덮어쓰지 않는다 (사용자가 고친 보호막 목록 줄 수 보존)");
            Assert.AreEqual(3.3f, c.build.footprint.turret, "11단계 값도 다시 덮어쓰지 않는다 (사용자가 고친 포탑 점유 반경 보존)");
            Assert.AreEqual(21f, c.rocket.landingOffsetMeters, "사용자가 고친 착륙 거리도 보존");
            Assert.AreEqual(33f, c.motion.radarDishDegPerSecond, "12단계 값도 다시 덮어쓰지 않는다 (사용자가 고친 레이더 접시 속도 보존)");
            Assert.AreEqual(25f, c.avatar.armSpreadDegrees, "13단계 값도 다시 덮어쓰지 않는다 (사용자가 고친 팔 벌림 각도 보존)");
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
            Assert.AreEqual(Latest - 3, GameConfigMigrations.Apply(v3), "버전 3 -> 최신: 4단계부터 마지막 단계까지의 항목 수");
            Assert.AreEqual(Latest, v3.schemaVersion);
            Assert.AreEqual(77f, v3.turret.range, "기존 값은 건드리지 않는다");
            Assert.AreEqual(TurretTargetMode.EarliestImpact, v3.turret.defaultTargetMode, "3단계 값은 다시 건드리지 않는다");
            Assert.AreEqual(new ShieldConfig().restartSeconds, v3.shield.restartSeconds);
            Assert.AreEqual(new RadarConfig().altitudeBonus, v3.radar.altitudeBonus);
            Assert.AreEqual(new PylonConfig().radius, v3.pylon.radius);
            Assert.AreEqual(new AsteroidConfig().radius, v3.asteroid.radius);
            Assert.AreEqual(new RocketConfig().launchCost, v3.rocket.launchCost);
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

            // 5단계까지 적용된 에셋(schemaVersion 5 = 6단계 작업 전의 실제 에셋)에는 6~최신 단계 항목만 적용된다: 송전탑 그룹과 비용, 소행성 그룹, 로켓 그룹과 발사대 비용, 송수신기, HUD 그룹만 코드 기본값으로 들어가고 기존 사용자 값은 그대로다
            GameConfig v5 = ScriptableObject.CreateInstance<GameConfig>();
            v5.schemaVersion = 5;
            v5.radar.zoneRadius = 2222f;   // 사용자가 5단계 이후에 고른 값: 6단계 항목이 건드리지 않는다
            v5.build.radarCost = 77;
            v5.build.turretCost = 55;
            v5.pylon.radius = 1f;          // 5단계 에셋에는 이 그룹이 없었다
            v5.pylon.linkWidth = 5f;
            v5.build.pylonCost = 3;
            Assert.AreEqual(Latest - 5, GameConfigMigrations.Apply(v5), "버전 5 -> 최신: 6단계부터 마지막 단계까지의 항목 수");
            Assert.AreEqual(Latest, v5.schemaVersion);
            Assert.AreEqual(2222f, v5.radar.zoneRadius, "5단계 값은 다시 건드리지 않는다");
            Assert.AreEqual(77, v5.build.radarCost);
            Assert.AreEqual(55, v5.build.turretCost, "기존 비용도 그대로");
            Assert.AreEqual(60f, v5.pylon.radius, "송전탑 반경 60m");
            Assert.AreEqual(0.1f, v5.pylon.linkWidth);
            Assert.AreEqual(70, v5.build.pylonCost, "송전탑 비용 70");
            Assert.AreEqual(150f, v5.asteroid.radius, "소행성 반지름 150m");
            Assert.AreEqual(150, v5.rocket.launchCost, "로켓 발사 비용 150");
            Object.DestroyImmediate(v5);

            // 6단계까지 적용된 에셋(schemaVersion 6 = 7단계 작업 전의 실제 에셋)에는 7~최신 단계 항목만 적용된다: 소행성 그룹과 로켓 그룹, 송수신기, HUD 그룹만 코드 기본값으로 들어가고 기존 사용자 값은 그대로다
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

            // 7단계까지 적용된 에셋(schemaVersion 7 = 8단계 작업 전의 실제 에셋)에는 8~최신 단계 항목만 적용된다: 로켓 그룹과 발사대 건설 비용, 송수신기, HUD 그룹만 코드 기본값으로 들어가고 기존 사용자 값은 그대로다
            GameConfig v7 = ScriptableObject.CreateInstance<GameConfig>();
            v7.schemaVersion = 7;
            v7.asteroid.radius = 321f;      // 사용자가 7단계 이후에 고른 값: 8단계 항목이 건드리지 않는다
            v7.build.pylonCost = 33;
            v7.rocket.launchCost = 5;       // 7단계 에셋에는 이 그룹이 없었다
            v7.rocket.flightSeconds = 3f;
            v7.build.launchPadCost = 4;
            Assert.AreEqual(Latest - 7, GameConfigMigrations.Apply(v7), "버전 7 -> 최신: 8단계부터 마지막 단계까지의 항목 수");
            Assert.AreEqual(Latest, v7.schemaVersion);
            Assert.AreEqual(321f, v7.asteroid.radius, "7단계 값은 다시 건드리지 않는다");
            Assert.AreEqual(33, v7.build.pylonCost);
            Assert.AreEqual(150, v7.rocket.launchCost, "로켓 발사 비용 150");
            Assert.AreEqual(20f, v7.rocket.flightSeconds, "비행 시간 20초");
            Assert.AreEqual(100, v7.build.launchPadCost, "발사대 건설 비용 100");
            Object.DestroyImmediate(v7);

            // 8단계까지 적용된 에셋(schemaVersion 8 = 9단계 작업 전의 실제 에셋)에는 9~최신 단계 항목만 적용된다: 송신기-수신기 그룹 · 소행성 추출기 배율 · 송수신기 건설 비용 · HUD 그룹만 코드 기본값으로 들어가고 기존 사용자 값(소행성 그룹의 다른 필드 포함)은 그대로다
            GameConfig v8 = ScriptableObject.CreateInstance<GameConfig>();
            v8.schemaVersion = 8;
            v8.asteroid.radius = 222f;                 // 사용자가 8단계 이후에 고른 값: 9단계 항목이 소행성 그룹을 통째로 덮어쓰지 않는다
            v8.asteroid.orbits[1].periodSeconds = 3000f;
            v8.asteroid.extractorOutputMultiplier = 9f; // 8단계 에셋에는 이 필드가 없었다
            v8.rocket.launchCost = 7;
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
            Assert.AreEqual(7, v8.rocket.launchCost, "로켓 그룹 사용자 값 보존");
            Assert.AreEqual(6, v8.build.launchPadCost);
            Assert.AreEqual(9000f, v8.transmission.maxDistance, "송신기-수신기 최대 거리 9000m");
            Assert.AreEqual(6f, v8.transmission.antennaHeight, "안테나 높이 6m");
            Assert.AreEqual(200, v8.build.transmitterCost, "송신기 건설 비용 200");
            Assert.AreEqual(200, v8.build.receiverCost, "수신기 건설 비용 200");
            Object.DestroyImmediate(v8);

            // 9단계까지 적용된 에셋(schemaVersion 9 = 10단계 작업 전의 실제 에셋)에는 10~최신 단계 항목만 적용된다: HUD 그룹 · 건물별 점유 반경 그룹 · 기계 움직임 그룹 · 아바타 그룹만 코드 기본값으로 들어가고 기존 사용자 값(송신기-수신기 · 소행성 · 로켓 그룹 포함)은 그대로다
            GameConfig v9 = ScriptableObject.CreateInstance<GameConfig>();
            v9.schemaVersion = 9;
            v9.transmission.maxDistance = 4321f;     // 사용자가 9단계 이후에 고른 값: 10단계 항목이 건드리지 않는다
            v9.asteroid.extractorOutputMultiplier = 0.75f;
            v9.build.transmitterCost = 123;
            v9.rocket.launchCost = 8;
            v9.hud.shieldListMaxLines = 9;           // 9단계 에셋에는 이 그룹이 없었다
            v9.hud.statusPanelWidth = 1f;
            v9.hud.rocketColumnGap = 2f;
            v9.hud.statusPadding = 1f;
            v9.hud.statusBackgroundAlpha = 0.1f;
            v9.hud.rocketTitleFontSize = 11;
            v9.hud.rocketMarginBottom = 23f;
            Assert.AreEqual(Latest - 9, GameConfigMigrations.Apply(v9), "버전 9 -> 최신: 10단계부터 마지막 단계까지의 항목 수");
            Assert.AreEqual(Latest, v9.schemaVersion);
            Assert.AreEqual(4321f, v9.transmission.maxDistance, "9단계 값은 다시 건드리지 않는다");
            Assert.AreEqual(0.75f, v9.asteroid.extractorOutputMultiplier);
            Assert.AreEqual(123, v9.build.transmitterCost);
            Assert.AreEqual(8, v9.rocket.launchCost);
            Assert.AreEqual(4, v9.hud.shieldListMaxLines, "HUD 보호막 목록 줄 수 4");
            Assert.AreEqual(580f, v9.hud.statusPanelWidth, "상태 패널 최소 가로 580");
            Assert.AreEqual(800f, v9.hud.statusPanelMaxWidth, "상태 패널 최대 가로 800");
            Assert.AreEqual(36f, v9.hud.rocketColumnGap, "목적지 표 열 간격 36");
            Assert.AreEqual(8f, v9.hud.statusPadding, "상태 패널 위아래 여백 8");
            Assert.AreEqual(0.9f, v9.hud.statusBackgroundAlpha, "상태 패널 바탕 불투명도 0.9");
            Assert.AreEqual(36, v9.hud.rocketTitleFontSize, "목적지 화면 제목 글자 36");
            Assert.AreEqual(28f, v9.hud.rocketMarginBottom, "목적지 화면 아래 여백 28");
            Object.DestroyImmediate(v9);

            // 10단계까지 적용된 에셋(schemaVersion 10 = 에셋 연결 3단계 작업 전의 실제 에셋)에는 11~최신 단계 항목만 적용된다: 건물별 점유 반경 그룹과 기계 움직임 그룹, 아바타 그룹이 코드 기본값으로 들어가고,
            // 착륙 거리는 옛 기본값 8m 그대로인 에셋만 13m 로 바뀌며 사용자가 고친 값(9.5m)은 보존된다. 그 밖의 사용자 값(건물 비용 · 로켓 · 송신기-수신기 그룹)도 그대로다.
            GameConfig v10 = ScriptableObject.CreateInstance<GameConfig>();
            v10.schemaVersion = 10;
            v10.rocket.landingOffsetMeters = 8f;
            v10.rocket.launchCost = 9;
            v10.build.turretCost = 81;
            v10.transmission.maxDistance = 1234f;
            v10.build.footprint.turret = 99f;   // 10단계 에셋에는 이 그룹이 없었다
            v10.build.footprint.gap = 77f;
            Assert.AreEqual(Latest - 10, GameConfigMigrations.Apply(v10), "버전 10 -> 최신: 11단계부터 마지막 단계까지의 항목 수");
            Assert.AreEqual(Latest, v10.schemaVersion);
            Assert.AreEqual(JsonUtility.ToJson(new FootprintConfig()), JsonUtility.ToJson(v10.build.footprint), "점유 반경 그룹을 코드 기본값으로");
            Assert.AreEqual(13f, v10.rocket.landingOffsetMeters, "옛 기본값 8m 였던 착륙 거리는 13m 로 (발사대 모델 15m)");
            Assert.AreEqual(9, v10.rocket.launchCost, "로켓 그룹의 다른 사용자 값 보존");
            Assert.AreEqual(81, v10.build.turretCost, "건물 비용 보존");
            Assert.AreEqual(1234f, v10.transmission.maxDistance, "송신기-수신기 사용자 값 보존");
            Object.DestroyImmediate(v10);
            GameConfig v10b = ScriptableObject.CreateInstance<GameConfig>();
            v10b.schemaVersion = 10;
            v10b.rocket.landingOffsetMeters = 9.5f;   // 사용자가 고친 값
            Assert.AreEqual(Latest - 10, GameConfigMigrations.Apply(v10b), "버전 10 -> 최신: 11단계부터 마지막 단계까지의 항목 수");
            Assert.AreEqual(9.5f, v10b.rocket.landingOffsetMeters, "사용자가 8m 가 아닌 값으로 고쳤다면 보존");
            Object.DestroyImmediate(v10b);

            // 11단계까지 적용된 에셋(schemaVersion 11 = 에셋 연결 4단계 작업 전의 실제 에셋)에는 12단계 이후 항목만 적용된다: 기계 움직임 그룹과 아바타 그룹이 코드 기본값으로 들어가고 기존 사용자 값은 그대로다.
            GameConfig v11 = ScriptableObject.CreateInstance<GameConfig>();
            v11.schemaVersion = 11;
            v11.build.footprint.turret = 3.3f;       // 사용자가 11단계 이후에 고른 값: 12단계 항목이 건드리지 않는다
            v11.rocket.landingOffsetMeters = 17f;
            v11.motion.drillDegPerSecond = 1f;       // 11단계 에셋에는 이 그룹이 없었다
            v11.motion.pistonCyclesPerSecond = 9f;
            v11.motion.radarDishDegPerSecond = 3f;
            Assert.AreEqual(Latest - 11, GameConfigMigrations.Apply(v11), "버전 11 -> 최신: 12단계부터 마지막 단계까지의 항목 수");
            Assert.AreEqual(Latest, v11.schemaVersion);
            Assert.AreEqual(JsonUtility.ToJson(new MotionConfig()), JsonUtility.ToJson(v11.motion), "기계 움직임 그룹을 코드 기본값으로 (드릴 120 / 기어 60 / 보조 드릴 180 도/초 / 피스톤 0.5 회/초 / 레이더 접시 15 도/초)");
            Assert.AreEqual(3.3f, v11.build.footprint.turret, "점유 반경 사용자 값 보존");
            Assert.AreEqual(17f, v11.rocket.landingOffsetMeters, "착륙 거리 사용자 값 보존");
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
            Metric.Log($"GameConfig 마이그레이션: 최신 버전 {GameConfigMigrations.LatestVersion}, 구 에셋(반지름 150, 별 1500, 생성 고도 200) -> 반지름 6000 / 별 30000 / 생성 고도 8000 / 포탑 기본 조준 기준 Nearest / 신규 방어시설 3종 설정과 건설 비용 · 탐지 · 레이더 · 송전탑 · 소행성 설정 기본값 적용 1회, 이후 사용자 값(8000/40000/5000/EarliestImpact/보호막 777/비용 5/기본 탐지 고도 123/레이더 반경 456/송전탑 반경 99/송전탑 비용 11/소행성 반지름 200/발사 비용 222/발사대 비용 44/송신기-수신기 최대 거리 5000/소행성 추출기 배율 0.25/송신기 비용 333/보호막 목록 줄 수 7) 보존, 버전 N 에셋에는 N+1단계부터 최신 단계까지의 항목만 적용되고 각 버전의 사용자 값은 보존된다 (버전 13 에셋의 포탑 점유 반경은 옛 기본값 2.5 만 새 모델의 2.6 으로)");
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
            Assert.AreEqual(DropZoneCurve.Linear, fresh.dropZone.curve);
            Assert.AreEqual(TurretTargetMode.Nearest, fresh.turret.defaultTargetMode, "3단계: 새 포탑의 기본 조준 기준은 가장 가까운 운석");
            Assert.AreEqual(60f, fresh.turret.range, "포탑 사거리(신규 시설 기본값의 비교 기준)");
            Assert.AreEqual(100f, fresh.missileLauncher.damage, "4단계: 미사일 한 발 피해");
            Assert.AreEqual(3f, fresh.missileLauncher.reloadSeconds, "4단계: 재장전 3초");
            Assert.AreEqual(40f, fresh.laser.damagePerSecond, "4단계: 레이저 초당 피해");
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
            Assert.AreEqual(90, fresh.build.radarCost, "5단계: 레이더 건설 비용");
            Assert.AreEqual(60f, fresh.pylon.radius, "6단계: 송전탑 연결 반경 60m");
            Assert.AreEqual(0.1f, fresh.pylon.linkWidth, "6단계: 송전탑 연결선 굵기");
            Assert.AreEqual(70, fresh.build.pylonCost, "6단계: 송전탑 건설 비용");
            Assert.AreEqual(150f, fresh.asteroid.radius, "7단계: 소행성 반지름 150m (기존 행성 크기)");
            Assert.AreEqual(22f, fresh.asteroid.surfaceGravity, "7단계: 소행성 표면 중력 22 (기존 행성(반지름 150) 설정)");
            Assert.AreEqual(2500f, fresh.asteroid.orbits[0].altitude, "7단계: 낮은 궤도 지표 위 2500m");
            Assert.AreEqual(1200f, fresh.asteroid.orbits[0].periodSeconds, "7단계: 낮은 궤도 주기 20분");
            Assert.AreEqual(6000f, fresh.asteroid.orbits[1].altitude, "7단계: 높은 궤도 지표 위 6000m");
            Assert.AreEqual(2400f, fresh.asteroid.orbits[1].periodSeconds, "7단계: 높은 궤도 주기 40분");
            Assert.AreEqual(5, fresh.asteroid.asteroids.Length, "7단계: 소행성 5개");
            Assert.AreEqual(150, fresh.rocket.launchCost, "8단계: 발사 비용 150");
            Assert.AreEqual(20f, fresh.rocket.flightSeconds, "8단계: 비행 시간 20초 (목적지와 무관한 고정값)");
            Assert.AreEqual(0.15f, fresh.rocket.takeoffFraction, "8단계: 이륙 구간 15%");
            Assert.AreEqual(0.15f, fresh.rocket.landingFraction, "8단계: 착륙 구간 15%");
            Assert.IsFalse(fresh.rocket.requireDestinationPad, "8단계: 기본은 현재 천체를 뺀 모든 천체가 목적지");
            Assert.AreEqual(new Vector3(0f, 1f, 0f), fresh.rocket.asteroidLandingLocalDirection, "8단계: 소행성 기본 착륙 지점은 +Y");
            Assert.AreEqual(100, fresh.build.launchPadCost, "8단계: 발사대 건설 비용 100");
            Assert.AreEqual(9000f, fresh.transmission.maxDistance, "9단계: 송신기-수신기 연결 최대 거리 9000m");
            Assert.AreEqual(6f, fresh.transmission.antennaHeight, "9단계: 안테나 높이 6m");
            Assert.AreEqual(0.12f, fresh.transmission.linkWidth, "9단계: 연결선 굵기 0.12m (명세의 '가는 발광 선', 전선과 같은 굵기)");
            Assert.AreEqual(0.5f, fresh.asteroid.extractorOutputMultiplier, "9단계: 소행성 추출기 출력 배율 0.5");
            Assert.AreEqual(200, fresh.build.transmitterCost, "9단계: 송신기 건설 비용 200");
            Assert.AreEqual(200, fresh.build.receiverCost, "9단계: 수신기 건설 비용 200");
            Assert.AreEqual(4, fresh.hud.shieldListMaxLines, "10단계: 보호막 재가동 목록 최대 4줄");
            Assert.AreEqual(580f, fresh.hud.statusPanelWidth, "10단계: 상태 패널 최소 가로 580");
            Assert.AreEqual(800f, fresh.hud.statusPanelMaxWidth, "10단계: 상태 패널 최대 가로 800");
            Assert.AreEqual(30f, fresh.hud.statusRowHeight, "10단계: 상태 패널 한 줄 30");
            Assert.AreEqual(21, fresh.hud.statusFontSize, "10단계: 상태 패널 글자 크기 21");
            Assert.AreEqual(36f, fresh.hud.rocketColumnGap, "10단계: 목적지 표 열 간격 36");
            Assert.AreEqual(6f, fresh.hud.rocketRowSpacing, "10단계: 목적지 표 줄 간격 6");
            Assert.AreEqual(8f, fresh.hud.statusPadding, "10단계(수정 라운드 11): 상태 패널 위아래 여백 8");
            Assert.AreEqual(32f, fresh.hud.statusSidePadding, "상태 패널 좌우 여백 합 32");
            Assert.AreEqual(8f, fresh.hud.statusGap, "상태 패널과 웨이브 패널 사이 8");
            Assert.AreEqual(4f, fresh.hud.statusWidthSlack, "상태 패널 가로 오차 여유 4");
            Assert.AreEqual(0.9f, fresh.hud.statusBackgroundAlpha, "상태 패널 바탕 불투명도 0.9");
            Assert.AreEqual(40f, fresh.hud.rocketLift, "목적지 화면을 가운데에서 40 올림");
            Assert.AreEqual(44f, fresh.hud.rocketPanelPadding, "목적지 화면 좌우 여백 44");
            Assert.AreEqual(640f, fresh.hud.rocketPanelMinWidth, "목적지 화면 최소 가로 640");
            Assert.AreEqual(36, fresh.hud.rocketTitleFontSize, "목적지 화면 제목 36");
            Assert.AreEqual(26, fresh.hud.rocketHeaderFontSize, "목적지 화면 머리 26");
            Assert.AreEqual(22, fresh.hud.rocketSelectableFontSize, "선택 가능 번호 줄 22");
            Assert.AreEqual(20, fresh.hud.rocketColumnHeaderFontSize, "표 머리글 20");
            Assert.AreEqual(26, fresh.hud.rocketRowFontSize, "목적지 줄 26");
            Assert.AreEqual(22, fresh.hud.rocketFooterFontSize, "귀환 주의 · 안내 줄 22");
            Assert.AreEqual(22f, fresh.hud.rocketMarginTop, "목적지 화면 위 여백 22");
            Assert.AreEqual(8f, fresh.hud.rocketTitleGap);
            Assert.AreEqual(4f, fresh.hud.rocketHeaderGap);
            Assert.AreEqual(12f, fresh.hud.rocketSelectableGap);
            Assert.AreEqual(6f, fresh.hud.rocketColumnHeaderGap);
            Assert.AreEqual(8f, fresh.hud.rocketTableGap);
            Assert.AreEqual(28f, fresh.hud.rocketMarginBottom, "목적지 화면 아래 여백 28");
            Assert.AreEqual(2f, fresh.hud.rocketCellSlack, "표 칸 글자 상자 여유 2");
            Assert.AreEqual(1.0f, fresh.build.footprint.gap, "11단계: 건물 점유 사이 여백 1.0m");
            CollectionAssert.AreEqual(new[] { 5.4f, 6.9f, 8.8f, 11.2f, 15.0f }, fresh.build.footprint.extractorByLevel, "11단계: 추출기 Lv1~5 점유 반경");
            Assert.AreEqual(2.6f, fresh.build.footprint.turret, "11단계 · 14단계: 포탑 점유 반경 (새 모델 바닥 2.88x3.01, 원점에서 모서리까지 2.58m)");
            Assert.AreEqual(10.7f, fresh.build.footprint.launchPad, "11단계: 발사대 점유 반경 (모델 15m x 15m 의 모서리 10.6m)");
            Assert.AreEqual(13f, fresh.rocket.landingOffsetMeters, "11단계: 로켓이 플레이어를 내려놓는 거리 13m (발사대 점유 반경 10.7m 보다 크다)");
            Assert.Greater(fresh.rocket.landingOffsetMeters, fresh.build.footprint.launchPad, "내려놓는 곳은 발사대 점유 밖");
            Assert.AreEqual(120f, fresh.motion.drillDegPerSecond, "12단계: 추출기 드릴 120도/초");
            Assert.AreEqual(60f, fresh.motion.gearDegPerSecond, "12단계: 기어 60도/초 (드릴과 반대 방향)");
            Assert.AreEqual(180f, fresh.motion.auxDrillDegPerSecond, "12단계: Lv5 보조 드릴 180도/초");
            Assert.AreEqual(0.5f, fresh.motion.pistonCyclesPerSecond, "12단계: 피스톤 왕복 0.5회/초");
            Assert.AreEqual(15f, fresh.motion.radarDishDegPerSecond, "12단계: 레이더 접시 15도/초 (24초에 한 바퀴)");
            Assert.AreEqual(10f, fresh.avatar.armSpreadDegrees, "13단계: 차렷 자세 팔 벌림 10도");
            Assert.AreEqual(0.18f, fresh.avatar.firstPersonPistolRight, "13단계: 1인칭 권총 총구 오른쪽 0.18m");
            Assert.AreEqual(0.15f, fresh.avatar.firstPersonPistolDown, "13단계: 아래 0.15m");
            Assert.AreEqual(0.6f, fresh.avatar.firstPersonPistolForward, "13단계: 앞 0.6m (예전 1인칭 궤적 시작 위치)");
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
            Assert.GreaterOrEqual(GameConfigMigrations.LatestVersion, 14, "마이그레이션 항목: 2차 10단계까지 10개 + 에셋 연결 3개(점유 반경 · 기계 움직임 · 아바타) + 3차 1단계(포탑 점유 반경) 이후");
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

            // 8단계 신규 그룹: 에셋 값 = 코드 기본값 (로켓 그룹 전체와 발사대 건설 비용)
            Assert.AreEqual(JsonUtility.ToJson(new RocketConfig()), JsonUtility.ToJson(asset.rocket), "로켓 설정");
            Assert.AreEqual(buildDefaults.launchPadCost, asset.build.launchPadCost);

            // 9단계: 송신기-수신기 그룹, 소행성 추출기 배율(위 소행성 그룹 전체 비교에 포함), 송수신기 건설 비용
            Assert.AreEqual(JsonUtility.ToJson(new TransmissionConfig()), JsonUtility.ToJson(asset.transmission), "송신기-수신기 설정");
            Assert.AreEqual(buildDefaults.transmitterCost, asset.build.transmitterCost);
            Assert.AreEqual(buildDefaults.receiverCost, asset.build.receiverCost);
            Assert.AreEqual(0.5f, asset.asteroid.extractorOutputMultiplier);

            // 10단계: HUD 그룹
            Assert.AreEqual(JsonUtility.ToJson(new HudConfig()), JsonUtility.ToJson(asset.hud), "HUD 설정");

            // 로드된 객체가 필드 초기값으로 채워진 것이 아니라 파일에 실제로 직렬화돼 있는지 YAML 텍스트로 확인한다.
            string yaml = ReadYaml(AssetPath);
            StringAssert.IsMatch(@"schemaVersion: " + GameConfigMigrations.LatestVersion + @"\b", yaml);
            StringAssert.IsMatch(@"planet:\s*\n\s+radius: 6000\n\s+gravity: 22\n", yaml);
            StringAssert.IsMatch(@"starRadius: 30000\b", yaml);
            StringAssert.IsMatch(@"planetSurface:\s*\n\s+enabled: 1\n\s+gridResolution: 16\n", yaml);
            StringAssert.IsMatch(@"maxDepth: 8\b", yaml);
            StringAssert.IsMatch(@"spawnAltitude: 8000\b", yaml);
            StringAssert.IsMatch(@"dropZone:\s*\n\s+startRadius: 300\n\s+maxReachSeconds: 5400\n\s+curve: 0\n", yaml);
            StringAssert.IsMatch(@"turret:\s*\n\s+energyConsumption: 12\n\s+range: 60\n\s+damage: 5\n\s+fireRate: 12\n\s+turnSpeedDeg: 540\n\s+aimToleranceDeg: 5\n\s+defaultTargetMode: 0\n", yaml);
            // 4단계: 신규 그룹 3개가 파일에 실제로 직렬화돼 있다 (값은 명세에 정한 기본값)
            StringAssert.IsMatch(@"missileLauncher:\s*\n\s+energyConsumption: 14\n\s+range: 90\n\s+reloadSeconds: 3\n\s+damage: 100\n\s+missileSpeed: 80\n\s+turnSpeedDeg: 360\n\s+missileLifetime: 4\n\s+hitMargin: 0.5\n", yaml);
            StringAssert.IsMatch(@"laser:\s*\n\s+energyConsumption: 18\n\s+range: 70\n\s+damagePerSecond: 40\n\s+beamWidth: 0.3\n\s+sparkIntervalSeconds: 0.1\n", yaml);
            StringAssert.IsMatch(@"shield:\s*\n\s+energyConsumption: 15\n\s+radius: 30\n\s+maxHp: 400\n\s+regenDelaySeconds: 3\n\s+regenPerSecond: 20\n\s+restartSeconds: 600\n\s+hitFlashSeconds: 0.5\n\s+hitFlashEmissionBoost: 3\n\s+hitFlashAlphaBoost: 0.1\n\s+lowHealthAlphaScale: 0.5\n\s+lowHealthEmissionScale: 0.6\n", yaml);
            // 5단계: 신규 그룹 2개와 레이더 비용이 파일에 실제로 직렬화돼 있다 (값은 명세에 정한 기본값)
            StringAssert.IsMatch(@"detection:\s*\n\s+baseAltitude: 500\n\s+maxAltitude: 7500\n\s+hudMarkerMax: 32\n\s+impactMarkerMax: 24\n\s+impactMarkerPillarHeight: 60\n\s+impactMarkerPillarWidth: 0.6\n\s+impactMarkerRingWidth: 0.8\n\s+impactMarkerLift: 0.3\n", yaml);
            StringAssert.IsMatch(@"radar:\s*\n\s+energyConsumption: 10\n\s+zoneRadius: 1500\n\s+altitudeBonus: 1000\n", yaml);
            // 6단계: 송전탑 그룹과 송전탑 비용이 파일에 실제로 직렬화돼 있다
            StringAssert.IsMatch(@"pylon:\s*\n\s+radius: 60\n\s+linkWidth: 0.1\n", yaml);
            // 7단계: 소행성 그룹이 파일에 실제로 직렬화돼 있다 (반지름 150 / 중력 22 / 궤도 2개 / 소행성 5개 / 메시 분할 256x128)
            StringAssert.IsMatch(@"asteroid:\s*\n\s+radius: 150\n\s+surfaceGravity: 22\n\s+orbits:\s*\n\s+- label: L\n\s+altitude: 2500\n\s+periodSeconds: 1200\n\s+inclinationDeg: 25\n\s+ascendingNodeDeg: 0\n\s+- label: H\n\s+altitude: 6000\n\s+periodSeconds: 2400\n\s+inclinationDeg: 65\n\s+ascendingNodeDeg: 90\n\s+asteroids:\s*\n(\s+- orbit: [01]\n\s+phaseDeg: [0-9]+\n){5}\s+meshLongitudeSegments: 256\n\s+meshLatitudeSegments: 128\n\s+extractorOutputMultiplier: 0.5\n", yaml);
            // 8단계: 로켓 그룹이 파일에 실제로 직렬화돼 있다
            StringAssert.IsMatch(@"rocket:\s*\n\s+launchCost: 150\n\s+flightSeconds: 20\n\s+takeoffFraction: 0.15\n\s+landingFraction: 0.15\n\s+takeoffAltitude: 60\n\s+landingAltitude: 60\n\s+landingOffsetMeters: 13\n\s+requireDestinationPad: 0\n\s+planetLandingLocalDirection: \{x: 0.329, y: 0.8192, z: -0.4699\}\n\s+asteroidLandingLocalDirection: \{x: 0, y: 1, z: 0\}\n\s+antipodalDetourStartDeg: 160\n", yaml);
            // 9단계: 송신기-수신기 그룹이 파일에 실제로 직렬화돼 있다 (소행성 추출기 배율은 위 소행성 정규식에 포함)
            StringAssert.IsMatch(@"transmission:\s*\n\s+maxDistance: 9000\n\s+antennaHeight: 6\n\s+linkWidth: 0.12\n", yaml);
            // 10단계: HUD 그룹이 파일에 실제로 직렬화돼 있다
            StringAssert.IsMatch(@"hud:\s*\n\s+shieldListMaxLines: 4\n\s+statusPanelWidth: 580\n\s+statusPanelMaxWidth: 800\n\s+statusRowHeight: 30\n\s+statusFontSize: 21\n\s+rocketColumnGap: 36\n\s+rocketRowSpacing: 6\n\s+statusPadding: 8\n\s+statusSidePadding: 32\n\s+statusGap: 8\n\s+statusWidthSlack: 4\n\s+statusBackgroundAlpha: 0.9\n\s+rocketLift: 40\n\s+rocketPanelPadding: 44\n\s+rocketPanelMinWidth: 640\n\s+rocketTitleFontSize: 36\n\s+rocketHeaderFontSize: 26\n\s+rocketSelectableFontSize: 22\n\s+rocketColumnHeaderFontSize: 20\n\s+rocketRowFontSize: 26\n\s+rocketFooterFontSize: 22\n\s+rocketMarginTop: 22\n\s+rocketTitleGap: 8\n\s+rocketHeaderGap: 4\n\s+rocketSelectableGap: 12\n\s+rocketColumnHeaderGap: 6\n\s+rocketTableGap: 8\n\s+rocketMarginBottom: 28\n\s+rocketCellSlack: 2\n", yaml);
            StringAssert.IsMatch(@"build:\s*\n\s+buildRange: 30\n\s+footprint:\s*\n\s+gap: 1\n\s+extractorByLevel:\s*\n(\s+- [0-9.]+\n){5}\s+turret: 2.6\n\s+missileLauncher: 2.5\n\s+laser: 2.7\n\s+shieldGenerator: 2.8\n\s+radar: 5.7\n\s+pylon: 3.2\n\s+launchPad: 10.7\n\s+transmitter: 3\n\s+receiver: 3.2\n\s+extractorCost: 60\n\s+turretCost: 80\n\s+missileLauncherCost: 120\n\s+laserCost: 100\n\s+shieldGeneratorCost: 150\n\s+radarCost: 90\n\s+pylonCost: 70\n\s+launchPadCost: 100\n\s+transmitterCost: 200\n\s+receiverCost: 200\n", yaml);
            // 에셋 연결 4단계: 기계 움직임 그룹이 파일에 실제로 직렬화돼 있다
            StringAssert.IsMatch(@"motion:\s*\n\s+drillDegPerSecond: 120\n\s+gearDegPerSecond: 60\n\s+auxDrillDegPerSecond: 180\n\s+pistonCyclesPerSecond: 0.5\n\s+radarDishDegPerSecond: 15\n", yaml);
            // 에셋 연결 5단계: 아바타 그룹이 파일에 실제로 직렬화돼 있다
            StringAssert.IsMatch(@"avatar:\s*\n\s+armSpreadDegrees: 10\n\s+firstPersonPistolRight: 0.18\n\s+firstPersonPistolDown: 0.15\n\s+firstPersonPistolForward: 0.6\n", yaml);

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
            Assert.AreEqual(zoneDefaults.curve, asset.dropZone.curve);
            Assert.AreEqual(300f, asset.dropZone.startRadius);
            Assert.AreEqual(5400f, asset.dropZone.maxReachSeconds);
            Assert.AreEqual(DropZoneCurve.Linear, asset.dropZone.curve);
            Metric.Log($"GameConfig 에셋 파일: schemaVersion {asset.schemaVersion}, 행성 반지름 {asset.planet.radius}m, 중력 {asset.planet.gravity}, 별 구 반지름 {asset.fx.starRadius}m, 청크 격자 {s.gridResolution}칸/깊이 {s.minDepth}~{s.maxDepth}/분할 계수 {s.splitDistanceFactor}/프레임당 {s.chunksPerFrame}개/스커트 {s.skirtDepthRatio:P1}, 운석 생성 고도 {asset.wave.spawnAltitude}m, 낙하 구역 시작 반경 {asset.dropZone.startRadius}m / 최대 도달 {asset.dropZone.maxReachSeconds}초 / 곡선 {asset.dropZone.curve}, 새 포탑 기본 조준 기준 {asset.turret.defaultTargetMode} (에셋 파일 값 defaultTargetMode: {(int)asset.turret.defaultTargetMode})");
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
