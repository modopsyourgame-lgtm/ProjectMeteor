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

            int applied = GameConfigMigrations.Apply(c);
            Assert.AreEqual(GameConfigMigrations.Steps.Count, applied);
            Assert.AreEqual(GameConfigMigrations.LatestVersion, c.schemaVersion);
            Assert.AreEqual(6000f, c.planet.radius);
            Assert.AreEqual(30000f, c.fx.starRadius);
            Assert.AreEqual(8000f, c.wave.spawnAltitude);
            Assert.AreEqual(TurretTargetMode.Nearest, c.turret.defaultTargetMode);

            // 사용자가 적용 뒤에 값을 고쳤다 -> 다시 적용해도 덮어쓰지 않는다
            c.planet.radius = 8000f;
            c.fx.starRadius = 40000f;
            c.wave.spawnAltitude = 5000f;
            c.turret.defaultTargetMode = TurretTargetMode.EarliestImpact;
            Assert.AreEqual(0, GameConfigMigrations.Apply(c), "이미 적용된 마이그레이션은 건너뛴다");
            Assert.AreEqual(8000f, c.planet.radius);
            Assert.AreEqual(40000f, c.fx.starRadius);
            Assert.AreEqual(5000f, c.wave.spawnAltitude);
            Assert.AreEqual(TurretTargetMode.EarliestImpact, c.turret.defaultTargetMode);
            Object.DestroyImmediate(c);

            // 1단계까지만 적용된 에셋(schemaVersion 1)에는 2·3단계 항목만 적용된다 (3단계 항목이 생기기 전에는 2단계 하나였다)
            GameConfig v1 = ScriptableObject.CreateInstance<GameConfig>();
            v1.schemaVersion = 1;
            v1.planet.radius = 7000f;
            v1.wave.spawnAltitude = 200f;
            Assert.AreEqual(GameConfigMigrations.Steps.Count - 1, GameConfigMigrations.Apply(v1), "버전 1 -> 최신: 2·3단계 항목");
            Assert.AreEqual(7000f, v1.planet.radius, "1단계 값은 다시 건드리지 않는다");
            Assert.AreEqual(8000f, v1.wave.spawnAltitude);
            Object.DestroyImmediate(v1);

            // 2단계까지 적용된 에셋(schemaVersion 2 = 이 단계 작업 전의 실제 에셋)에는 3단계 항목만 적용된다
            GameConfig v2 = ScriptableObject.CreateInstance<GameConfig>();
            v2.schemaVersion = 2;
            v2.wave.spawnAltitude = 5000f;
            Assert.AreEqual(1, GameConfigMigrations.Apply(v2), "버전 2 -> 3: 항목 1개");
            Assert.AreEqual(3, v2.schemaVersion);
            Assert.AreEqual(5000f, v2.wave.spawnAltitude, "2단계 값은 다시 건드리지 않는다");
            Assert.AreEqual(TurretTargetMode.Nearest, v2.turret.defaultTargetMode);
            Object.DestroyImmediate(v2);
            Metric.Log($"GameConfig 마이그레이션: 최신 버전 {GameConfigMigrations.LatestVersion}, 구 에셋(반지름 150, 별 1500, 생성 고도 200) -> 반지름 6000 / 별 30000 / 생성 고도 8000 / 포탑 기본 조준 기준 Nearest 적용 1회, 이후 사용자 값(8000/40000/5000/EarliestImpact) 보존, 버전 1 에셋에는 2·3단계 항목, 버전 2 에셋에는 3단계 항목만 적용");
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
            Assert.AreEqual(3, GameConfigMigrations.LatestVersion, "3단계까지 마이그레이션 항목 3개");
            Assert.AreEqual(TurretTargetMode.Nearest, asset.turret.defaultTargetMode, "3단계: 에셋의 새 포탑 기본 조준 기준 = 가장 가까운 운석");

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
