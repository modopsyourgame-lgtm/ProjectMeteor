using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 탐지와 방어시설 (2차 5단계): 미탐지 운석은 포탑 · 미사일 발사대 · 레이저가 조준 · 발사 · 피해하지 않고, 탐지되는 순간(레이더 건설) 바로 시작하며, 탐지가 풀리면(레이더 파괴) 표적에서 빠진다.
    /// 세 시설 모두 <c>TargetSelector</c> -> <c>Meteor.IsTargetable</c> 한 곳을 거치므로 시설 코드에 따로 분기가 없다. 권총(플레이어 사격)은 <c>IsTargetable</c> 을 쓰지 않아 미탐지 운석도 맞힌다.
    /// 기본 사거리(포탑300/레이저600/미사일1500m)에서 레이더 영향을 확인하고, 전력 되먹임 경계 시험만 사거리를 3000m로 늘린다.
    /// </summary>
    public class DetectionTargetingPlayTests
    {
        const float R = 6000f;
        static readonly Vector3 Zone = Vector3.up;

        TestWorld world;

        [TearDown]
        public void TearDown() => world?.Dispose();

        /// <summary>사거리 3000m 시설 + 전력 없이 동작하는 레이더 + 허공에 떠 있는(낙하 속도 0) 체력 1e5 의 대형 운석</summary>
        static void LongRangeScene(GameConfig c)
        {
            c.radar.energyConsumption = 0f;
            c.turret.range = 3000f;
            c.missileLauncher.range = 3000f;
            c.laser.range = 3000f;
            MeteorConfig large = c.GetMeteor(MeteorSize.Large);
            large.fallSpeed = 0f;
            large.health = 1e5f;
        }

        Meteor Hover(MeteorSize size, Vector3 localDir, float altitude)
        {
            Vector3 d = localDir.normalized;
            Meteor m = world.SpawnMeteor(size, world.Planet.Center + d * (world.Planet.Radius + altitude));
            m.SetPredictedImpact(d);
            return m;
        }

        static Vector3 Arc(Vector3 center, double meters, float azimuthDeg) => DropZoneTestUtil.AroundCenter(center, meters, R, azimuthDeg);

        [TestCase(true, 550f)]
        [TestCase(false, 900f)]
        public void AtDefaultDefenseRanges_LaserAndMissileRequireRadarAboveBaseDetection(bool useLaser, float altitude)
        {
            world = TestWorld.Create(c => c.GetMeteor(MeteorSize.Large).fallSpeed = 0f);
            world.Planet.RotationSpeedDeg = 0f;
            Building defense = useLaser ? (Building)world.SpawnLaser(Zone) : world.SpawnMissileLauncher(Zone);
            Extractor supply = world.SpawnExtractor(world.Offset(Zone, 40f, Vector3.right), 2, 1);
            world.Gm.Power.Connect(supply, defense);
            Meteor meteor = Hover(MeteorSize.Large, Zone, altitude);
            void Tick() { if (defense is Laser l) l.Tick(1f / 60f); else ((MissileLauncher)defense).Tick(1f / 60f); }
            Meteor Target() => defense is Laser l ? l.Target : ((MissileLauncher)defense).Target;
            Tick();
            Assert.IsFalse(meteor.IsDetected);
            Assert.IsNull(Target(), "기본 탐지 고도 밖: 사거리 안이어도 조준 불가");
            Radar radar = world.SpawnRadar(world.Offset(Zone, 40f, Vector3.forward));
            world.Gm.Power.Connect(supply, radar);
            Tick();
            Assert.AreSame(meteor, Target(), "기본 사거리 그대로: 전원이 있는 레이더가 탐지하면 조준");
            if (defense is Laser laser) Assert.IsTrue(laser.BeamActive);
            else Assert.AreEqual(1, ((MissileLauncher)defense).MissilesLaunched);
            radar.Break();
            Tick();
            Assert.IsFalse(meteor.IsDetected);
            Assert.IsNull(Target(), "레이더 파괴 즉시 새 조준 중단");
            if (defense is Laser stoppedLaser) Assert.IsFalse(stoppedLaser.BeamActive);
            Metric.Log($"기본 사거리 레이더 영향: {defense.DisplayName}, 고도 {altitude}m, 레이더 없음=조준0 -> 전원 레이더=조준/발사 -> 레이더 파괴=조준중단 (레이저600/미사일1500m)");
        }

        // ── 같은 장면에서: 미탐지 -> 레이더 건설 -> 레이더 파괴 ─

        [Test]
        public void AnUndetectedMeteor_IsNotAimedAtByTurretMissileLauncherOrLaser_UntilARadarDetectsIt()
        {
            world = TestWorld.Create(LongRangeScene);
            world.Planet.RotationSpeedDeg = 0f;
            Turret turret = world.SpawnTurret(Zone);
            MissileLauncher launcher = world.SpawnMissileLauncher(world.Offset(Zone, 12f, Vector3.right));
            Laser laser = world.SpawnLaser(world.Offset(Zone, -12f, Vector3.right));
            Meteor meteor = Hover(MeteorSize.Large, Zone, 800f);

            Assert.IsFalse(meteor.IsDetected, "고도 800m > 기본 탐지 고도 500m");
            Assert.IsFalse(meteor.IsTargetable);
            for (int i = 0; i < 120; i++)
            {
                turret.Tick(1f / 60f);
                launcher.Tick(1f / 60f);
                laser.Tick(1f / 60f);
            }
            Assert.IsNull(turret.Target, "포탑: 사거리 안(800m < 3000m)이지만 미탐지라 조준하지 않는다");
            Assert.IsNull(launcher.Target, "미사일 발사대");
            Assert.IsNull(laser.Target, "레이저");
            Assert.IsFalse(laser.IsEngaging, "레이저는 교전하지 않는다 -> 전력도 요구하지 않는다");
            Assert.AreEqual(0f, laser.Consumption);
            Assert.AreEqual(1e5f, meteor.Health, "피해 없음");

            // 레이더 건설: 같은 프레임의 다음 틱에 세 시설이 모두 표적을 잡는다 (전환 시점)
            Radar radar = world.SpawnRadar(world.Offset(Zone, 40f, Vector3.forward));
            Assert.IsTrue(meteor.IsDetected, "탐지 고도 1500m >= 800m");
            turret.Tick(1f / 60f);
            launcher.Tick(1f / 60f);
            laser.Tick(1f / 60f);
            Assert.AreSame(meteor, turret.Target, "레이더를 세운 직후 첫 틱에 포탑이 조준");
            Assert.AreSame(meteor, launcher.Target, "미사일 발사대");
            Assert.AreSame(meteor, laser.Target, "레이저");
            Assert.IsTrue(laser.IsEngaging, "레이저가 교전을 시작해 전력을 요구");
            Assert.AreEqual(world.Config.laser.energyConsumption, laser.Consumption);

            // 레이더 파괴: 탐지가 풀리면 다음 틱에 표적에서 빠진다 (포탑/레이저는 매 틱 다시 고른다)
            radar.Break();
            Assert.IsFalse(meteor.IsDetected);
            turret.Tick(1f / 60f);
            launcher.Tick(1f / 60f);
            laser.Tick(1f / 60f);
            Assert.IsNull(turret.Target, "레이더가 부서진 직후 첫 틱에 포탑이 표적을 놓는다");
            Assert.IsNull(launcher.Target);
            Assert.IsNull(laser.Target);
            Assert.IsTrue(laser.IsEngaging, "3차 4단계: 이미 확보한 운석이 살아 있고 사거리 안이면 전력 예약은 유지한다");
            Assert.IsFalse(laser.BeamActive, "레이더를 잃어 미탐지이면 예약 중이어도 빔은 나가지 않는다");
            Metric.Log($"미탐지 운석과 방어시설(사거리 3000m, 고도 800m 대형 운석): 미탐지 120틱 동안 포탑·미사일 발사대·레이저 표적 모두 없음(레이저 교전 {laser.IsEngaging}, 피해 {1e5f - meteor.Health}) -> 레이더 건설 직후 첫 틱에 세 시설 모두 조준 시작(레이저 소비 {world.Config.laser.energyConsumption}) -> 레이더 파괴 직후 첫 틱에 모두 표적을 놓음");
        }

        [Test]
        public void AnUndetectedMeteor_IsNeitherFiredAtNorDamaged_AndADetectedOneIs()
        {
            world = TestWorld.Create(LongRangeScene);
            world.Planet.RotationSpeedDeg = 0f;
            Turret turret = world.SpawnTurret(Zone);
            MissileLauncher launcher = world.SpawnMissileLauncher(world.Offset(Zone, 12f, Vector3.right));
            Laser laser = world.SpawnLaser(world.Offset(Zone, -12f, Vector3.right));
            Extractor power = world.SpawnExtractor(world.Offset(Zone, 40f, Vector3.right), 2, 1);
            world.Gm.Power.Connect(power, turret);
            world.Gm.Power.Connect(power, launcher);
            world.Gm.Power.Connect(power, laser);
            Meteor meteor = Hover(MeteorSize.Large, Zone, 800f);

            for (int i = 0; i < 240; i++)
            {
                turret.Tick(1f / 60f);
                launcher.Tick(1f / 60f);
                laser.Tick(1f / 60f);
            }
            Assert.AreEqual(0, turret.ShotsFired, "미탐지: 포탑 발사 0");
            Assert.AreEqual(0, launcher.MissilesLaunched, "미탐지: 미사일 발사 0");
            Assert.AreEqual(0.0, laser.TotalDamageDealt, "미탐지: 레이저 피해 0");
            Assert.AreEqual(0, Missile.Active.Count);
            Assert.AreEqual(1e5f, meteor.Health, "어느 시설도 피해를 주지 않았다");
            int undetectedShots = turret.ShotsFired, undetectedMissiles = launcher.MissilesLaunched;

            world.SpawnRadar(world.Offset(Zone, 40f, Vector3.forward)); // 탐지
            for (int i = 0; i < 240; i++)
            {
                turret.Tick(1f / 60f);
                launcher.Tick(1f / 60f);
                laser.Tick(1f / 60f);
            }
            Assert.Greater(turret.ShotsFired, 0, "탐지 뒤: 포탑이 쏜다");
            Assert.Greater(launcher.MissilesLaunched, 0, "탐지 뒤: 미사일을 쏜다");
            Assert.Greater(laser.TotalDamageDealt, 0.0, "탐지 뒤: 레이저가 피해를 준다");
            Assert.Less(meteor.Health, 1e5f, "탐지 뒤: 피해를 받았다");
            Metric.Log($"미탐지 운석 발사/피해: 미탐지 240틱(4초) 포탑 발사 {undetectedShots} / 미사일 {undetectedMissiles} / 레이저 피해 0 / 운석 체력 100000 그대로 -> 탐지 뒤 240틱 포탑 발사 {turret.ShotsFired} / 미사일 {launcher.MissilesLaunched} / 레이저 피해 {laser.TotalDamageDealt:F2} / 운석 체력 {meteor.Health:F2}");
        }

        [Test]
        public void ANearerUndetectedMeteor_IsSkipped_AndTheFartherDetectedOneIsChosen_InBothTurretModes()
        {
            world = TestWorld.Create(c =>
            {
                c.radar.energyConsumption = 0f;
                c.turret.range = 3000f;
            });
            world.Planet.RotationSpeedDeg = 0f;
            DetectionSystem det = world.Gm.Detection;

            // 일직선(지표를 따라 s 미터): 레이더 s=0, 포탑 s=1700 (레이더 구역 1500m 밖), 탐지 대상 D 는 s=300 위 고도 1000m, 미탐지 U 는 포탑 바로 위 고도 600m
            world.SpawnRadar(Zone);
            Turret turret = world.SpawnTurret(Arc(Zone, 1700.0, 0f));
            Meteor detectedFar = Hover(MeteorSize.Medium, Arc(Zone, 300.0, 0f), 1000f);
            Meteor undetectedNear = Hover(MeteorSize.Medium, Arc(Zone, 1700.0, 0f), 600f);
            Assert.IsTrue(detectedFar.IsTargetable);
            Assert.IsFalse(undetectedNear.IsTargetable, "포탑 위치는 레이더 구역 밖이라 기본 탐지 고도 500m 만 적용: 600m 는 미탐지");
            float nearDistance = Vector3.Distance(turret.MuzzleWorldPosition, undetectedNear.transform.position);
            float farDistance = Vector3.Distance(turret.MuzzleWorldPosition, detectedFar.transform.position);
            Assert.Less(nearDistance, farDistance, "구성: 미탐지 운석이 더 가깝다");
            Assert.Less(undetectedNear.SecondsToImpact, detectedFar.SecondsToImpact, "구성: 미탐지 운석이 더 먼저 지표에 닿는다");

            turret.TargetMode = TurretTargetMode.Nearest;
            turret.Tick(1f / 60f);
            Assert.AreSame(detectedFar, turret.Target, "Nearest: 더 가까운 미탐지 운석을 건너뛰고 탐지된 운석");
            turret.TargetMode = TurretTargetMode.EarliestImpact;
            turret.Tick(1f / 60f);
            Assert.AreSame(detectedFar, turret.Target, "EarliestImpact: 먼저 닿을 미탐지 운석을 건너뛰고 탐지된 운석");
            Metric.Log($"미탐지 운석 건너뛰기: 미탐지 운석 {nearDistance:F1}m 거리 · {undetectedNear.SecondsToImpact:F2}초 후 지표 / 탐지된 운석 {farDistance:F1}m · {detectedFar.SecondsToImpact:F2}초 -> Nearest 와 EarliestImpact 모두 탐지된 운석 선택 (탐지 고도: 탐지된 운석 {det.DetectionAltitudeFor(detectedFar):F0}m, 미탐지 {det.DetectionAltitudeFor(undetectedNear):F0}m)");
        }

        // ── 레이저의 교전 전력 예약: 같은 전력망의 레이더와 되먹임을 만들지 않는다 ──

        struct LaserRadarRun
        {
            public int Ticks, Flips, BeamTicks;
            public float MinRadarEfficiency, MaxRadarEfficiency;
        }

        /// <summary>
        /// 사거리 3000m 레이저와 전력이 연결된 레이더(소비 10, 기본)가 허공에 선 대형 운석(고도 altitude, 레이더 구역 위)을 120틱 상대한다.
        /// oneGrid 이면 추출기 하나(Lv radarPowerLevel)에 레이더와 레이저를 같이 잇고, 아니면 레이더는 추출기(Lv radarPowerLevel), 레이저는 따로 둔 추출기 Lv1 에 잇는다.
        /// 틱마다 교전 상태(IsEngaging)가 바뀐 횟수 Flips, 빔이 나간 틱 수 BeamTicks, 레이더 효율의 최소/최대를 센다 (효율은 전력망만 읽어서 탐지 상태에 영향을 주지 않는다).
        /// </summary>
        LaserRadarRun RunLaserNextToARadar(System.Action<GameConfig> tweak, bool oneGrid, int radarPowerLevel, float altitude)
        {
            world = TestWorld.Create(c =>
            {
                c.laser.range = 3000f;
                MeteorConfig large = c.GetMeteor(MeteorSize.Large);
                large.fallSpeed = 0f;
                large.health = 1e5f;
                c.energy.outputByTier[0] = 10f; // 탐지/예약 전력 되먹임의 부분 충족률 시험 공급량.
                tweak?.Invoke(c);
            });
            world.Planet.RotationSpeedDeg = 0f;
            Laser laser = world.SpawnLaser(world.Offset(Zone, -12f, Vector3.right));
            Radar radar = world.SpawnRadar(world.Offset(Zone, 40f, Vector3.forward));
            Extractor power = world.SpawnExtractor(world.Offset(Zone, 40f, Vector3.right), radarPowerLevel == 5 ? 2 : 1, 1);
            world.Gm.Power.Connect(power, radar);
            if (oneGrid)
            {
                world.Gm.Power.Connect(power, laser);
            }
            else
            {
                Extractor laserPower = world.SpawnExtractor(world.Offset(Zone, -40f, Vector3.right), 1, 1);
                world.Gm.Power.Connect(laserPower, laser);
            }
            Meteor meteor = Hover(MeteorSize.Large, Zone, altitude);

            var run = new LaserRadarRun { MinRadarEfficiency = float.MaxValue, MaxRadarEfficiency = float.MinValue };
            bool previous = false;
            for (int i = 0; i < 120; i++)
            {
                laser.Tick(1f / 60f);
                run.Ticks++;
                if (laser.IsEngaging != previous) run.Flips++;
                previous = laser.IsEngaging;
                if (laser.BeamActive) run.BeamTicks++;
                run.MinRadarEfficiency = Mathf.Min(run.MinRadarEfficiency, radar.Efficiency);
                run.MaxRadarEfficiency = Mathf.Max(run.MaxRadarEfficiency, radar.Efficiency);
            }
            Assert.IsTrue(meteor.IsAlive);
            world.Dispose();
            world = null;
            return run;
        }

        [Test]
        public void ALaserAndAPoweredRadarOnOneGrid_ReservePowerWithoutToggling_AndDoNotFireAtAnUndetectedMeteor()
        {
            // 한 전력망(추출기 Lv1, 생산 10)에 레이더(소비 10)와 레이저(교전 중 18)가 있고 고도 1200m 운석이 레이더 구역 위에 있다.
            // 유휴: 충족률 10/10 = 1 -> 탐지 고도 500 + 1000 = 1500m >= 1200m -> 탐지 -> 레이저가 교전을 시작
            // 교전: 충족률 10/28 = 0.357 -> 탐지 고도 500 + 357 = 857m < 1200m -> 미탐지 -> 다음 틱에 레이저가 표적을 놓음 -> 유휴로 돌아가 다시 탐지 ...
            // 3차 4단계: 최초 탐지 표적에 전력을 예약하므로 탐지 상실로 소비를 풀지 않는다. 소비 직후 새 탐지를 확인해 미탐지 운석에는 한 틱도 빔을 쏘지 않는다.
            LaserRadarRun shared = RunLaserNextToARadar(null, oneGrid: true, radarPowerLevel: 1, altitude: 1200f);
            Assert.AreEqual(1, shared.Flips, "교전 시작 한 번 뒤 전력 예약을 유지한다 (매 틱 깜박임 없음)");
            Assert.AreEqual(0, shared.BeamTicks, "예약 전력을 반영하면 미탐지인 운석에는 빔을 쏘지 않는다");
            Assert.AreEqual(10f / 28f, shared.MinRadarEfficiency, 1e-5f, "교전 중 레이더 효율 = 생산 10 / 소비 (10 + 18)");
            Assert.AreEqual(10f / 28f, shared.MaxRadarEfficiency, 1e-5f, "전력 예약은 매 틱 같은 충족률을 유지한다");

            // 대조군 1: 레이더 소비전력 0 설정 (전력과 무관하게 효율 100%) -> 교전을 한 번 시작하고 계속 유지
            LaserRadarRun free = RunLaserNextToARadar(c => c.radar.energyConsumption = 0f, oneGrid: true, radarPowerLevel: 1, altitude: 1200f);
            Assert.AreEqual(1, free.Flips, "레이더 소비 0: 교전 한 번 시작 뒤 유지");
            Assert.AreEqual(120, free.BeamTicks, "빔이 매 틱 나간다");
            Assert.AreEqual(1f, free.MinRadarEfficiency, 1e-6f);

            // 대조군 2: 레이더와 레이저가 서로 다른 전력망 -> 레이저의 소비가 레이더 효율에 닿지 않는다
            LaserRadarRun separate = RunLaserNextToARadar(null, oneGrid: false, radarPowerLevel: 1, altitude: 1200f);
            Assert.AreEqual(1, separate.Flips, "따로 둔 전력망: 안정");
            Assert.AreEqual(120, separate.BeamTicks);
            Assert.AreEqual(1f, separate.MinRadarEfficiency, 1e-6f);

            // 대조군 3: 한 전력망이어도 교전 중 소비(10 + 18 = 28)를 감당하는 생산(추출기 2단 Lv.1, 90)이면 효율이 내려가지 않아 안정
            LaserRadarRun strong = RunLaserNextToARadar(null, oneGrid: true, radarPowerLevel: 5, altitude: 1200f);
            Assert.AreEqual(1, strong.Flips, "생산이 충분한 한 전력망: 안정");
            Assert.AreEqual(120, strong.BeamTicks);
            Assert.AreEqual(1f, strong.MinRadarEfficiency, 1e-6f);

            // 대조군 4: 한 전력망(Lv1)이어도 운석이 교전 중 탐지 고도(857m) 아래(800m)면 효율이 내려가도 탐지가 유지되어 안정
            LaserRadarRun low = RunLaserNextToARadar(null, oneGrid: true, radarPowerLevel: 1, altitude: 800f);
            Assert.AreEqual(1, low.Flips, "운석이 교전 중 탐지 고도보다 낮다: 안정");
            Assert.AreEqual(120, low.BeamTicks);
            Assert.AreEqual(10f / 28f, low.MinRadarEfficiency, 1e-5f, "효율은 내려가지만 탐지 고도 857m >= 800m");

            Metric.Log($"레이저 + 레이더 한 전력망 되먹임 제거(생산 10 / 레이더 10 / 레이저 18, 120틱): 고도 1200m, 예약 후 탐지 고도 {500f + 1000f * shared.MinRadarEfficiency:F3}m, 교전 전환 {shared.Flips}회 · 빔 {shared.BeamTicks}틱 / 레이더 소비 0: 전환 {free.Flips} · 빔 {free.BeamTicks} / 전력망 분리: 전환 {separate.Flips} · 빔 {separate.BeamTicks} / 생산 90: 전환 {strong.Flips} · 빔 {strong.BeamTicks} / 고도 800m: 전환 {low.Flips} · 빔 {low.BeamTicks}");
        }

        [Test]
        public void AReservedLaser_ResumesWhenTheMeteorBecomesDetected_ThenReleasesPowerWhenItLeavesRange()
        {
            world = TestWorld.Create(c =>
            {
                c.laser.range = 3000f;
                c.GetMeteor(MeteorSize.Large).health = 1e5f;
                c.GetMeteor(MeteorSize.Large).fallSpeed = 0f;
                c.energy.outputByTier[0] = 10f; // 예약 중 10/28 공급에서 탐지 상실/재개를 검증한다.
            });
            world.Planet.RotationSpeedDeg = 0f;
            Laser laser = world.SpawnLaser(Zone);
            Radar radar = world.SpawnRadar(world.Offset(Zone, 40f, Vector3.forward));
            Extractor power = world.SpawnExtractor(world.Offset(Zone, 40f, Vector3.right), 1, 1);
            world.Gm.Power.Connect(power, radar);
            world.Gm.Power.Connect(power, laser);
            Meteor meteor = Hover(MeteorSize.Large, Zone, 1200f);
            laser.Tick(1f / 60f);
            Assert.IsTrue(laser.IsEngaging);
            Assert.IsFalse(laser.BeamActive);
            Assert.AreEqual(0d, laser.TotalDamageDealt, "처음 예약할 때도 미탐지이면 피해를 주지 않는다");

            meteor.transform.position = world.Planet.Center + Zone * (R + 800f);
            world.Gm.Detection.Refresh();
            laser.Tick(1f / 60f);
            Assert.IsTrue(laser.BeamActive, "예약된 전력을 유지한 채 고도가 낮아져 탐지되면 즉시 빔 재개");
            Assert.AreSame(meteor, laser.Target);
            Assert.Greater(laser.TotalDamageDealt, 0d);
            Assert.AreEqual(10f / 28f, radar.Efficiency, 1e-5f);

            meteor.transform.position = world.Planet.Center + Zone * (R + 4000f);
            world.Gm.Detection.Refresh();
            laser.Tick(1f / 60f);
            Assert.IsFalse(laser.IsEngaging, "예약 표적이 사거리 밖이면 전력 해제");
            Assert.IsFalse(laser.BeamActive);
            Assert.AreEqual(0f, laser.Consumption);
            Assert.AreEqual(1f, radar.Efficiency, 1e-5f);
            Metric.Log("레이저 전력 예약: 고도1200m 미탐지 대기(피해0) -> 800m 탐지 즉시 사격(효율35.714%) -> 4000m 사거리 이탈 시 예약 해제·레이더 효율100%");
        }

        // ── 이미 날고 있는 미사일 ───────────────────────────────

        [Test]
        public void AMissileAlreadyInFlight_KeepsTrackingAfterTheTargetStopsBeingDetected_ButNoNewMissileIsFired()
        {
            world = TestWorld.Create(c =>
            {
                LongRangeScene(c);
                c.detection.baseAltitude = 100f; // 표적(고도 300m)이 레이더 없이는 미탐지, 레이더가 있으면(+1000) 탐지
            });
            world.Planet.RotationSpeedDeg = 0f;
            MissileLauncher launcher = world.SpawnMissileLauncher(Zone);
            Extractor power = world.SpawnExtractor(world.Offset(Zone, 40f, Vector3.right), 2, 1);
            world.Gm.Power.Connect(power, launcher);
            Radar radar = world.SpawnRadar(world.Offset(Zone, 40f, Vector3.forward));
            Meteor meteor = Hover(MeteorSize.Large, Zone, 300f);
            Assert.IsTrue(meteor.IsTargetable);

            launcher.Tick(1f / 60f);
            Assert.AreEqual(1, launcher.MissilesLaunched, "탐지된 표적에 첫 틱에 발사");
            Missile missile = Missile.Active[0];
            Assert.AreSame(meteor, missile.Target);

            radar.Break(); // 탐지 해제
            Assert.IsFalse(meteor.IsTargetable);
            for (int i = 0; i < 300; i++) launcher.Tick(1f / 60f); // 5초: 재장전(3초)이 끝나도 새로 쏘지 않는다
            Assert.IsNull(launcher.Target, "발사대는 미탐지 표적을 놓는다");
            Assert.AreEqual(1, launcher.MissilesLaunched, "새 미사일 없음");

            // 이미 난 미사일은 IsAlive 만 보고 추적을 이어 간다 (발사 시점에 탐지된 표적이므로)
            int steps = 0;
            while (missile != null && missile.Outcome == MissileOutcome.Flying && steps < 600)
            {
                Assert.IsTrue(missile.IsTracking, "탐지가 풀린 뒤에도 계속 추적 (스텝 " + steps + ")");
                missile.Step(1f / 60f);
                steps++;
            }
            Assert.AreEqual(MissileOutcome.Hit, missile.Outcome, "표적이 미탐지여도 날고 있던 미사일은 명중");
            Assert.AreEqual(1e5f - world.Config.missileLauncher.damage, meteor.Health, "명중 피해 " + world.Config.missileLauncher.damage);
            Metric.Log($"이미 날고 있는 미사일: 탐지된 표적(고도 300m, 기본 탐지 고도 100m + 레이더)에 발사 -> 레이더 파괴로 미탐지 -> 발사대는 5초 동안 새 미사일 0발, 날던 미사일은 추적을 이어 {steps}프레임(탐지 해제 뒤) 만에 명중, 피해 {world.Config.missileLauncher.damage}");
        }

        // ── 권총은 탐지와 무관 ──────────────────────────────────

        [Test]
        public void ThePistol_HitsAnUndetectedMeteor_BecauseItDoesNotUseIsTargetable()
        {
            world = TestWorld.Create();
            world.Planet.RotationSpeedDeg = 0f;
            PlayerController player = world.SpawnPlayer(TestWorld.Dir(90f, 10f));
            var pistol = player.GetComponent<PistolWeapon>();
            Meteor meteor = Hover(MeteorSize.Small, Zone, 900f);
            Assert.IsFalse(meteor.IsTargetable, "고도 900m 의 소형 운석은 미탐지 (기본 탐지 고도 500m, 레이더 없음)");
            Assert.IsFalse(meteor.IsDetected);

            // 플레이어의 사격 경로(PistolWeapon.Fire -> Hitscan)는 콜라이더에 맞으면 피해: 운석 50m 아래에서 위로 쏜다
            Vector3 origin = world.Planet.Center + Zone * (R + 850f);
            float before = meteor.Health;
            Assert.IsTrue(pistol.Fire(new Ray(origin, Vector3.up)), "미탐지 운석을 맞힌다");
            float damage = world.Config.pistol.damage;
            Assert.AreEqual(before - damage, meteor.Health, 1e-4f, "발당 피해 " + damage);
            Assert.IsTrue(pistol.Fire(new Ray(origin, Vector3.up)));
            Assert.IsTrue(pistol.Fire(new Ray(origin, Vector3.up)));
            Assert.IsFalse(meteor.IsAlive, "소형 운석 체력 25 는 세 발에 격추 (미탐지 상태로)");
            Assert.AreEqual(1, world.Gm.Stats.MeteorsShotDown);

            // 대조: 같은 고도의 미탐지 운석을 포탑은 사거리 안에서도 조준하지 않는다
            Meteor other = Hover(MeteorSize.Small, Zone, 900f);
            world.Config.turret.range = 3000f;
            Turret turret = world.SpawnTurret(world.Offset(Zone, 100f, Vector3.right));
            turret.Tick(1f / 60f);
            Assert.IsNull(turret.Target, "대조: 포탑은 미탐지 운석을 조준하지 않는다");
            Assert.AreEqual(before, other.Health);
            Metric.Log($"권총 대 미탐지 운석: 고도 900m 소형 운석(미탐지) 에 3발 -> 체력 {before} -> {before - damage} -> {before - 2 * damage} -> 격추 (발당 피해 {damage}), 대조 포탑(사거리 3000m)은 같은 고도의 미탐지 운석을 조준하지 않음");
        }

        // ── 실제 Update 루프 (실행 순서) ────────────────────────

        [UnityTest]
        public IEnumerator RealUpdateLoop_TheTurretStartsAimingInTheVeryFrameTheMeteorIsDetected()
        {
            world = TestWorld.Create(c =>
            {
                c.turret.range = 3000f;
                c.radar.energyConsumption = 0f;
            });
            world.LimitFrameRate(60);
            world.Planet.RotationSpeedDeg = 0f;
            DetectionSystem det = world.Gm.Detection;
            Turret turret = world.SpawnTurret(Zone); // 전력 없음: 조준만 하고 쏘지 않아 운석은 끝까지 떨어진다
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, world.Planet.Center + Zone * (R + 560f)); // 45m/s: 500m 까지 약 1.33초

            int evaluationsBefore = det.EvaluationCount;
            int refreshesBefore = det.RefreshCount;
            int frames = 0, outsideFrames = 0, insideFrames = 0, mismatches = 0, firstInsideFrame = -1;
            double altitudeBefore = 0.0, altitudeAtFlip = 0.0;
            double lastOutsideAltitude = 0.0;
            while (frames < 400 && meteor != null && meteor.IsAlive)
            {
                yield return null; // 코루틴은 Update 뒤에 재개된다: 이 프레임의 운석 이동 · 탐지 갱신 · 포탑 틱이 모두 끝난 상태
                frames++;
                if (!meteor.IsAlive) break;
                bool inside = meteor.AltitudeMeters <= 500.0;
                bool aiming = turret.Target == meteor;
                if (inside != aiming) mismatches++;
                if (inside)
                {
                    insideFrames++;
                    if (firstInsideFrame < 0)
                    {
                        firstInsideFrame = frames;
                        altitudeAtFlip = meteor.AltitudeMeters;
                        altitudeBefore = lastOutsideAltitude;
                    }
                    if (insideFrames >= 15) break;
                }
                else
                {
                    outsideFrames++;
                    lastOutsideAltitude = meteor.AltitudeMeters;
                }
            }
            Assert.Greater(outsideFrames, 20, "탐지 전 프레임이 충분히 있어야 점검이 의미 있다");
            Assert.GreaterOrEqual(insideFrames, 15);
            Assert.AreEqual(0, mismatches, "매 프레임 '운석 고도 <= 500m' 와 '포탑이 조준 중' 이 일치한다 (탐지 계산이 운석 이동 뒤, 포탑 앞에서 이뤄진다: 한 프레임 늦지 않는다)");
            int refreshes = det.RefreshCount - refreshesBefore;
            int evaluations = det.EvaluationCount - evaluationsBefore;
            Assert.GreaterOrEqual(refreshes, frames - 1, "탐지 갱신은 프레임마다 한 번");
            Assert.LessOrEqual(evaluations, frames + 3, "운석 1마리: 프레임당 계산 약 1번 (포탑이 매 프레임 물어도 다시 계산하지 않는다)");
            Metric.Log($"실제 Update 루프(60fps 제한, 소형 운석 45m/s): {frames}프레임 중 탐지 전 {outsideFrames}프레임 / 탐지 {insideFrames}프레임, 프레임 {firstInsideFrame} 에 고도 {altitudeBefore:F4}m -> {altitudeAtFlip:F4}m 로 500m 를 지나며 같은 프레임에 포탑이 조준 시작, 프레임마다 고도 <= 500m 와 조준 상태 불일치 {mismatches}회, 탐지 갱신 {refreshes}회 · 운석 계산 {evaluations}회");
        }
    }
}
