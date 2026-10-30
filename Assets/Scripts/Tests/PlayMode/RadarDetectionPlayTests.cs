using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 탐지 시스템 + 레이더 (2차 5단계), 실제 시설 · 운석 · 행성으로: 같은 구역의 레이더 0/1/3/10개 탐지 고도 누적 · 최대치 / 구역 밖 증가 없음 / 경계 안팎 1m / 반쪽만 겹친 두 구역 /
    /// 운석 고도 ±1m 탐지 전환 / 레이더 파괴 · 철거 즉시 반영 / 전력 효율 비례 / 캐시 비용.
    /// 행성 반지름은 실제 게임 값(6000m). 운석을 허공에 놓는 장면은 Update 가 안 도는 [Test] 안이라 제자리에 있고, 예상 낙하 지점은 직접 정해 준다.
    /// </summary>
    public class RadarDetectionPlayTests
    {
        const float R = 6000f;
        static readonly Vector3 Zone = Vector3.up; // 행성 로컬 +Y 에 구역 중심 (행성은 자전 0 에서 시작하므로 월드 방향과 같다)

        TestWorld world;

        [TearDown]
        public void TearDown() => world?.Dispose();

        /// <summary>레이더 소비전력 0 = 전력 연결 없이도 효율 100% (이 시나리오들은 전력이 아니라 구역/고도를 본다)</summary>
        static void FreeRadars(GameConfig c) => c.radar.energyConsumption = 0f;

        static Vector3 Arc(Vector3 center, double meters, float azimuthDeg) => DropZoneTestUtil.AroundCenter(center, meters, R, azimuthDeg);

        /// <summary>행성 로컬 방향 localDir 의 지표 위 altitude(m) 에 운석을 두고, 그 방향을 예상 낙하 지점으로 정한다 (자전 0 이므로 월드 위치 = 로컬 방향 x (R + 고도))</summary>
        Meteor Hover(MeteorSize size, Vector3 localDir, float altitude)
        {
            Vector3 d = localDir.normalized;
            Meteor m = world.SpawnMeteor(size, world.Planet.Center + d * (world.Planet.Radius + altitude));
            m.SetPredictedImpact(d);
            return m;
        }

        /// <summary>구역 중심 둘레 100~460m 안(건물 간격 8m 이상)에 레이더 count 개를 세운다. startIndex 로 이어서 세운다.</summary>
        List<Radar> PlaceRadars(Vector3 center, int count, int startIndex = 0)
        {
            var list = new List<Radar>();
            for (int k = startIndex; k < startIndex + count; k++)
            {
                list.Add(world.SpawnRadar(Arc(center, 100.0 + 40.0 * k, k * 47f)));
            }
            return list;
        }

        // ── 검증 1: 레이더 0/1/3/10개의 누적 · 최대치 ───────────

        [Test]
        public void SameZone_0_1_3_10_Radars_Give_500_1500_3500_7500()
        {
            world = TestWorld.Create(FreeRadars);
            DetectionSystem det = world.Gm.Detection;
            Vector3 outside = Arc(Zone, 3000.0, 20f); // 레이더가 모두 구역 중심 460m 안이므로 모든 레이더 구역(1500m)에서 2540m 이상 밖
            Meteor outsideLow = Hover(MeteorSize.Medium, outside, 499f);
            Meteor outsideHigh = Hover(MeteorSize.Medium, outside, 501f);

            var lines = new List<string>();
            for (int n = 0; n <= 10; n++)
            {
                if (n > 0) PlaceRadars(Zone, 1, n - 1);
                double expected = Math.Min(500.0 + 1000.0 * n, 7500.0);

                Assert.AreEqual(n, Radar.Radars.Count);
                Assert.AreEqual(n, det.RadarCount);
                Assert.AreEqual(n, det.RadarsCovering(Zone));
                Assert.AreEqual(expected, det.DetectionAltitudeAt(Zone), 1e-6, n + "개: 같은 구역의 탐지 고도");

                // 운석으로 확인: 탐지 고도 1m 아래는 탐지, 1m 위는 미탐지 (7500 이면 8000 생성 고도의 운석도 미탐지)
                Meteor below = Hover(MeteorSize.Medium, Zone, (float)expected - 1f);
                Meteor above = Hover(MeteorSize.Medium, Zone, (float)expected + 1f);
                Assert.IsTrue(below.IsTargetable, n + "개: 탐지 고도 1m 아래");
                Assert.IsFalse(above.IsTargetable, n + "개: 탐지 고도 1m 위");
                Assert.AreEqual((float)expected, det.DetectionAltitudeFor(below), 1e-3f);
                Assert.AreEqual((float)expected, det.DetectionAltitudeFor(above), 1e-3f);

                // 구역 밖 운석: 레이더가 몇 개든 증가 없음 (500 아래는 늘 탐지, 위는 늘 미탐지)
                Assert.AreEqual(500.0, det.DetectionAltitudeAt(outside), 1e-6, n + "개: 구역 밖의 탐지 고도는 증가 없음");
                Assert.IsTrue(outsideLow.IsTargetable);
                Assert.IsFalse(outsideHigh.IsTargetable);
                Assert.AreEqual(500f, det.DetectionAltitudeFor(outsideHigh), 1e-3f);

                if (n == 0 || n == 1 || n == 3 || n == 6 || n == 7 || n == 8 || n == 10)
                {
                    lines.Add($"{n}개 {det.DetectionAltitudeAt(Zone)}m (구역 밖 {det.DetectionAltitudeAt(outside)}m)");
                }
            }
            Metric.Log("같은 구역 레이더 개수별 탐지 고도: " + string.Join(" / ", lines) + " (기본 500 + 개수 x 1000, 최대 7500; 7개가 정확히 최대에 닿는 경계, 10개는 상한에 걸림; 각 개수에서 탐지 고도 -1m 운석 탐지 · +1m 운석 미탐지 확인)");
        }

        [Test]
        public void TheMaximumDetectionAltitude_StaysBelowTheWaveSpawnAltitude_SoAFreshWaveMeteorIsNeverDetected()
        {
            world = TestWorld.Create(FreeRadars);
            PlaceRadars(Zone, 14);
            Assert.AreEqual(7500.0, world.Gm.Detection.DetectionAltitudeAt(Zone), 1e-6);
            Meteor spawned = Hover(MeteorSize.Small, Zone, world.Config.wave.spawnAltitude);
            Assert.AreEqual(world.Config.wave.spawnAltitude, spawned.AltitudeMeters, 0.01);
            Assert.IsFalse(spawned.IsTargetable, "생성 고도(8000m)의 운석은 레이더가 14개여도 미탐지");
            Meteor justBelow = Hover(MeteorSize.Small, Zone, 7499f);
            Assert.IsTrue(justBelow.IsTargetable, "최대 탐지 고도 1m 아래는 탐지");
            Metric.Log($"최대 탐지 고도 {world.Config.detection.maxAltitude}m < 생성 고도 {world.Config.wave.spawnAltitude}m: 레이더 14개, 고도 {spawned.AltitudeMeters:F2}m 운석 미탐지 / 7499m 운석 탐지");
        }

        // ── 검증 2: 구역 밖 운석은 증가 없음 (경계 안팎 1m) ──────

        [Test]
        public void AMeteorOutsideTheZone_GetsNoIncrease_ByOneMeterAcrossTheBoundary()
        {
            world = TestWorld.Create(FreeRadars);
            DetectionSystem det = world.Gm.Detection;
            world.SpawnRadar(Zone);
            var lines = new List<string>();
            foreach (float az in new[] { 0f, 90f, 180f, 270f })
            {
                Vector3 inside = Arc(Zone, 1499.0, az), outside = Arc(Zone, 1501.0, az);
                Meteor insideMeteor = Hover(MeteorSize.Medium, inside, 1000f);
                Meteor outsideMeteor = Hover(MeteorSize.Medium, outside, 1000f);
                Assert.AreEqual(1500.0, det.DetectionAltitudeAt(inside), 1e-6, "경계 안 1499m, 방위 " + az);
                Assert.AreEqual(500.0, det.DetectionAltitudeAt(outside), 1e-6, "경계 밖 1501m, 방위 " + az);
                Assert.IsTrue(insideMeteor.IsTargetable, "1499m 지점에 떨어질 고도 1000m 운석은 탐지");
                Assert.IsFalse(outsideMeteor.IsTargetable, "1501m 지점에 떨어질 고도 1000m 운석은 미탐지 (증가 없음)");
                Assert.AreEqual(500f, outsideMeteor.DetectionAltitude, 1e-3f, "구역 밖 운석의 탐지 고도는 기본 500 그대로");
                Assert.AreEqual(1500f, insideMeteor.DetectionAltitude, 1e-3f);
                lines.Add($"방위 {az:F0}: 1499m -> {det.DetectionAltitudeAt(inside)}m, 1501m -> {det.DetectionAltitudeAt(outside)}m");
            }
            // 레이더 바로 위와 구역 반지름의 정확히 반 / 반대편
            Assert.AreEqual(1500.0, det.DetectionAltitudeAt(Zone), 1e-6);
            Assert.AreEqual(1500.0, det.DetectionAltitudeAt(Arc(Zone, 750.0, 33f)), 1e-6);
            Assert.AreEqual(500.0, det.DetectionAltitudeAt(-Zone), 1e-6);
            Metric.Log("레이더 담당 구역 경계(반지름 1500m, 지표 호 길이): " + string.Join(" / ", lines) + " / 반대편 500m");
        }

        [Test]
        public void TwoHalfOverlappingZones_AddOnlyOneBonusWhereTheyDoNotOverlap()
        {
            world = TestWorld.Create(FreeRadars);
            DetectionSystem det = world.Gm.Detection;
            world.SpawnRadar(Zone);                    // A (s = 0)
            world.SpawnRadar(Arc(Zone, 2000.0, 0f));   // B (s = 2000): 두 구역은 500m ~ 1500m 구간에서 겹친다

            Vector3 At(double s) => s >= 0 ? Arc(Zone, s, 0f) : Arc(Zone, -s, 180f);
            (double s, double expected)[] cases =
            {
                (-1000, 1500), (250, 1500), (499, 1500), (501, 2500), (1000, 2500), (1499, 2500), (1501, 1500), (3000, 1500), (3499, 1500), (3501, 500), (-1501, 500),
            };
            var lines = new List<string>();
            foreach (var c in cases)
            {
                Vector3 p = At(c.s);
                Assert.AreEqual(c.expected, det.DetectionAltitudeAt(p), 1e-6, $"A 에서 {c.s}m 지점");
                // 운석으로: 탐지 고도 바로 아래(-1m) 탐지, 바로 위(+1m) 미탐지
                Assert.IsTrue(Hover(MeteorSize.Medium, p, (float)c.expected - 1f).IsTargetable, $"{c.s}m: 탐지 고도 -1m");
                Assert.IsFalse(Hover(MeteorSize.Medium, p, (float)c.expected + 1f).IsTargetable, $"{c.s}m: 탐지 고도 +1m");
                lines.Add($"{c.s}m {c.expected}");
            }
            Assert.AreEqual(2, det.RadarsCovering(At(1000)), "겹침 한가운데는 레이더 2대가 담당");
            Assert.AreEqual(1, det.RadarsCovering(At(-1000)), "A 에만 속한 지점은 1대");
            Assert.AreEqual(0, det.RadarsCovering(At(5000)));
            Metric.Log("반쪽만 겹친 두 구역(레이더 간격 2000m): A 로부터의 거리(m) 탐지 고도 -> " + string.Join(" / ", lines) + " (한쪽에만 속한 지점은 +1000, 겹친 지점은 +2000, 어디에도 안 속하면 500)");
        }

        // ── 검증 3: 운석 고도가 탐지 고도 ±1m 에서 탐지 전환 ────

        [Test]
        public void ADroppingMeteor_BecomesDetectedAtTheDetectionAltitude_AndARadarChangesItAtOnce()
        {
            world = TestWorld.Create(FreeRadars);
            world.Planet.RotationSpeedDeg = 0f; // 예상 낙하 지점을 현재 방향 그대로 두려고 (자전 보정은 따로 검증한다)
            DetectionSystem det = world.Gm.Detection;

            // 떨어지는 운석: 고도 560m 에서 1/60초 프레임으로 45m/s. 고도 500m 를 지나는 프레임에서 탐지로 바뀐다 (프레임마다 고도 <= 500 과 일치)
            Meteor falling = world.SpawnMeteor(MeteorSize.Small, world.Planet.Center + Zone * (R + 560f));
            double flipAltitude = 0.0, previousAltitude = 0.0;
            int flipFrame = -1;
            for (int frame = 1; frame < 200 && falling.IsAlive; frame++)
            {
                double before = falling.AltitudeMeters;
                bool wasDetected = falling.IsTargetable;
                falling.Advance(1f / 60f);
                double altitude = falling.AltitudeMeters;
                Assert.AreEqual(altitude <= 500.0, falling.IsTargetable, $"프레임 {frame}: 고도 {altitude:F3}m");
                if (!wasDetected && falling.IsTargetable)
                {
                    flipFrame = frame;
                    flipAltitude = altitude;
                    previousAltitude = before;
                    break;
                }
            }
            Assert.Greater(flipFrame, 0, "떨어지는 동안 탐지로 바뀌어야 한다");
            Assert.LessOrEqual(flipAltitude, 500.0);
            Assert.Greater(previousAltitude, 500.0);
            Assert.Less(previousAltitude - flipAltitude, 0.76, "한 프레임 이동량(0.75m) 안에서 전환");

            // 레이더가 생기면 같은 프레임에 탐지가 바뀐다 (프레임이 지나지 않았는데도 다시 계산)
            Meteor high = world.SpawnMeteor(MeteorSize.Small, world.Planet.Center + Zone * (R + 1100f));
            Assert.IsFalse(high.IsTargetable, "레이더 없음: 탐지 고도 500m 위의 운석은 미탐지");
            Radar radar = world.SpawnRadar(Zone);
            Assert.IsTrue(high.IsTargetable, "레이더가 생긴 순간 탐지 (탐지 고도 1500m)");
            Assert.AreEqual(1500f, high.DetectionAltitude, 1e-3f);
            radar.Break();
            Assert.IsFalse(high.IsTargetable, "레이더가 부서진 순간 미탐지");
            Assert.AreEqual(500f, high.DetectionAltitude, 1e-3f);
            Metric.Log($"탐지 전환(떨어지는 소형 운석 45m/s, 1/60초 프레임): {flipFrame}프레임에 고도 {previousAltitude:F4}m -> {flipAltitude:F4}m 로 500m 를 지나며 탐지로 전환 (프레임마다 '고도 <= 500' 과 판정이 일치); 고도 1100m 운석은 레이더 건설 즉시 탐지(탐지 고도 {1500}m), 파괴 즉시 미탐지({det.DetectionAltitudeFor(high):F0}m)");
        }

        [Test]
        public void ABrokenOrRemovedRadar_LeavesTheListAndLowersTheDetectionAltitudeAtOnce()
        {
            world = TestWorld.Create(FreeRadars);
            DetectionSystem det = world.Gm.Detection;
            List<Radar> radars = PlaceRadars(Zone, 3);
            Meteor at2400 = Hover(MeteorSize.Medium, Zone, 2400f);
            Meteor at3400 = Hover(MeteorSize.Medium, Zone, 3400f);
            Assert.AreEqual(3500.0, det.DetectionAltitudeAt(Zone), 1e-6);
            Assert.AreEqual(3, Radar.Radars.Count);
            Assert.IsTrue(at2400.IsTargetable);
            Assert.IsTrue(at3400.IsTargetable);

            radars[0].Break(); // 운석 충돌 등으로 파괴: Destroy 는 프레임 끝이라 오브젝트는 아직 있지만 목록에서는 바로 빠진다
            Assert.IsTrue(radars[0].IsDestroyed);
            Assert.AreEqual(2, Radar.Radars.Count);
            Assert.AreEqual(2500.0, det.DetectionAltitudeAt(Zone), 1e-6, "파괴 즉시 3500 -> 2500");
            Assert.IsTrue(at2400.IsTargetable);
            Assert.IsFalse(at3400.IsTargetable, "탐지 고도가 3400m 아래로 내려가 미탐지");

            radars[1].Dismantle(); // 내부 제거(별도 환불 없이 조용히)
            Assert.AreEqual(1, Radar.Radars.Count);
            Assert.AreEqual(1500.0, det.DetectionAltitudeAt(Zone), 1e-6, "철거 즉시 2500 -> 1500");
            Assert.IsFalse(at2400.IsTargetable);

            Object.DestroyImmediate(radars[2].gameObject); // OnDisable 경로
            Assert.AreEqual(0, Radar.Radars.Count);
            Assert.AreEqual(500.0, det.DetectionAltitudeAt(Zone), 1e-6, "마지막 레이더가 사라지면 기본 탐지 고도");
            Assert.AreEqual(0, det.RadarCount);
            Metric.Log("레이더 제거 즉시 반영: 3개 3500m -> 파괴 2500m (고도 3400m 운석 미탐지로) -> 철거 1500m (고도 2400m 운석 미탐지로) -> 오브젝트 제거 500m, 레이더 목록 3 -> 2 -> 1 -> 0 (프레임이 지나지 않은 같은 프레임 안에서)");
        }

        [Test]
        public void ARadarOnAnotherBody_DoesNotRaiseThePlanetsDetectionAltitude()
        {
            world = TestWorld.Create(FreeRadars);
            var go = new GameObject("TestBody");
            go.transform.position = new Vector3(30000f, 0f, 0f);
            var rock = go.AddComponent<TestBody>();
            rock.BodyRadius = 80f;
            world.Track(go);
            Building onRock = world.SpawnBuilding(rock, BuildingKind.Radar, Vector3.up);
            Assert.AreEqual(1, Radar.Radars.Count, "목록에는 있다");
            Assert.AreSame(rock, onRock.Body);
            Assert.AreEqual(0, world.Gm.Detection.RadarCount, "행성의 탐지 계산에는 쓰이지 않는다");
            Assert.AreEqual(500.0, world.Gm.Detection.DetectionAltitudeAt(Vector3.up), 1e-6);
            Metric.Log("다른 천체 위 레이더: 목록 1개, 행성 탐지 계산에 쓰이는 레이더 0개, 행성 탐지 고도 500m 그대로");
        }

        // ── 전력 ────────────────────────────────────────────────

        [Test]
        public void TheRadarContribution_FollowsThePowerSatisfaction_AndTheGridChangesApplyAtOnce()
        {
            world = TestWorld.Create(); // 레이더 소비전력 10 (기본)
            DetectionSystem det = world.Gm.Detection;
            Radar radar = world.SpawnRadar(Zone);
            Assert.AreEqual(10f, radar.Consumption);

            // 전력 없음: 효율 0 -> 기여 0
            Assert.AreEqual(0f, radar.Efficiency);
            Assert.AreEqual(0f, radar.CurrentContribution);
            Assert.AreEqual(500.0, det.DetectionAltitudeAt(Zone), 1e-6, "전력 없음: 기본 탐지 고도 그대로");

            // 추출기 2단 Lv.1 (생산 90) 연결: 효율 100%
            Extractor strong = world.SpawnExtractor(world.Offset(Zone, 40f, Vector3.right), 2, 1);
            Assert.IsTrue(world.Gm.Power.Connect(strong, radar));
            Assert.AreEqual(1f, radar.Efficiency, 1e-6f);
            Assert.AreEqual(1500.0, det.DetectionAltitudeAt(Zone), 1e-6, "충족 100%: +1000");
            Assert.AreEqual(1000f, radar.CurrentContribution, 1e-3f);
            Assert.IsTrue(world.Gm.Power.Disconnect(strong, radar));
            Assert.AreEqual(500.0, det.DetectionAltitudeAt(Zone), 1e-6, "전선을 끊으면 즉시 기여 0");

            // 생산 10 (Lv1) + 소비 radar 10 + 포탑 12 = 충족률 10/22
            world.Config.energy.outputByTier[0] = 10f; // 탐지 고도 경계(950/960m)를 부분 충족률로 검증한다.
            Extractor weak = world.SpawnExtractor(world.Offset(Zone, -40f, Vector3.right), 1, 1);
            Turret turret = world.SpawnTurret(world.Offset(Zone, 80f, Vector3.right));
            world.Gm.Power.Connect(weak, radar);
            Assert.AreEqual(1f, radar.Efficiency, 1e-6f, "생산 10 대 소비 10");
            world.Gm.Power.Connect(weak, turret);
            float satisfaction = 10f / 22f;
            Assert.AreEqual(satisfaction, radar.Efficiency, 1e-5f);
            Assert.AreEqual(500.0 + 1000.0 * satisfaction, det.DetectionAltitudeAt(Zone), 1e-3, "충족률 10/22 = 45.5% -> +454.5");
            Assert.AreEqual(1000f * satisfaction, radar.CurrentContribution, 1e-3f);
            Meteor probeIn = Hover(MeteorSize.Medium, Zone, 950f), probeOut = Hover(MeteorSize.Medium, Zone, 960f);
            Assert.IsTrue(probeIn.IsTargetable, "고도 950m < 탐지 고도 954.5m");
            Assert.IsFalse(probeOut.IsTargetable, "고도 960m > 탐지 고도 954.5m");

            // 두 번째 레이더가 같은 망에 붙으면 소비가 늘어 충족률이 내려가고, 둘 다 같은 효율로 기여
            Radar second = world.SpawnRadar(world.Offset(Zone, -90f, Vector3.right));
            world.Gm.Power.Connect(weak, second);
            float satisfaction2 = 10f / 32f;
            Assert.AreEqual(satisfaction2, radar.Efficiency, 1e-5f);
            Assert.AreEqual(satisfaction2, second.Efficiency, 1e-5f);
            Assert.AreEqual(500.0 + 2.0 * 1000.0 * satisfaction2, det.DetectionAltitudeAt(Zone), 1e-3, "레이더 둘이 각자 충족률 31.25% 만큼");
            Metric.Log($"레이더 전력 비례: 전력 없음 효율 0 -> 탐지 고도 500 / 추출기 2단 Lv.1 연결 효율 100% -> 1500 / 끊으면 즉시 500 / 생산 10·소비 22 (레이더 10 + 포탑 12) 효율 {satisfaction * 100f:F2}% -> {500.0 + 1000.0 * satisfaction:F3} (고도 950m 운석 탐지, 960m 미탐지) / 레이더 둘이 소비 32 에 효율 {satisfaction2 * 100f:F2}% -> {500.0 + 2000.0 * satisfaction2:F3}");
        }

        [Test]
        public void ARadarThatConsumesNothing_WorksAtFullStrengthWithoutAnyPowerConnection()
        {
            world = TestWorld.Create(FreeRadars);
            DetectionSystem det = world.Gm.Detection;
            Radar radar = world.SpawnRadar(Zone);
            Assert.AreEqual(0f, radar.Consumption);
            Assert.AreEqual(1f, radar.Efficiency, "소비전력 설정 0: 전력 연결 없이 효율 100%");
            Assert.AreEqual(1500.0, det.DetectionAltitudeAt(Zone), 1e-6);

            // 생산이 없는 전력망에 포탑과 함께 묶여도 레이더 기여는 그대로
            Turret turret = world.SpawnTurret(world.Offset(Zone, 60f, Vector3.right));
            world.Gm.Power.Connect(turret, radar);
            Assert.AreEqual(0f, turret.Efficiency, "포탑은 전력이 없다");
            Assert.AreEqual(1f, radar.Efficiency);
            Assert.AreEqual(1500.0, det.DetectionAltitudeAt(Zone), 1e-6);
            Metric.Log("레이더 소비전력 설정 0: 전력 연결 없이 효율 100% -> 탐지 고도 1500m, 생산 없는 망에 포탑(효율 0)과 묶여도 레이더 효율 1, 1500m");
        }

        // ── 캐시와 비용 ─────────────────────────────────────────

        [Test]
        public void TheDetection_IsCachedPerMeteor_SoManyTurretsAndMeteorsAndRadarsStayCheap()
        {
            world = TestWorld.Create(c =>
            {
                FreeRadars(c);
                c.turret.range = 3000f;
            });
            DetectionSystem det = world.Gm.Detection;
            const int turretCount = 10, meteorCount = 240, radarCount = 10, frames = 200;

            PlaceRadars(Zone, radarCount);
            var turrets = new Turret[turretCount];
            for (int i = 0; i < turretCount; i++) turrets[i] = world.SpawnTurret(Arc(Zone, 600.0 + i * 10.0, 90f));
            // 운석 240개: 구역 안팎 지점(예상 낙하 지점 절반은 지정, 절반은 현재 방향에서 계산), 고도는 5m ~ 7900m
            for (int i = 0; i < meteorCount; i++)
            {
                Vector3 dir = Arc(Zone, (i % 24) * 150.0, (i * 37) % 360);
                float altitude = 5f + (i * 33f) % 7900f;
                Meteor m = world.SpawnMeteor((MeteorSize)(i % 3), world.Planet.Center + dir * (world.Planet.Radius + altitude));
                if (i % 2 == 0) m.SetPredictedImpact(dir);
            }
            Assert.AreEqual(meteorCount, Meteor.Active.Count);
            world.Planet.RotationSpeedDeg = 0f;

            det.Refresh();
            int detected = det.DetectedCount;
            Assert.Greater(detected, 20, "구성: 탐지된 운석이 꽤 있어야 한다");
            Assert.Less(detected, meteorCount - 20, "구성: 미탐지 운석도 꽤 있어야 한다");

            // 캐시: 한 번 Refresh 한 뒤에는 포탑 10개가 운석 240개에 수백 번 물어도 다시 계산하는 일이 없다
            int evaluationsBefore = det.EvaluationCount;
            int snapshotsBefore = det.SnapshotCount;
            for (int f = 0; f < 20; f++)
            {
                foreach (Turret t in turrets) t.Tick(1f / 60f);
            }
            Assert.AreEqual(evaluationsBefore, det.EvaluationCount, "Refresh 뒤 포탑 틱 20번 x 10개 x 운석 240개 = 48000번 질의에 재계산 0번");
            Assert.AreEqual(snapshotsBefore, det.SnapshotCount, "레이더 스냅샷도 다시 만들지 않는다");

            // 시간: Refresh(프레임당 한 번) / 포탑 10개 틱 / 질의만
            var watch = Stopwatch.StartNew();
            for (int f = 0; f < frames; f++) det.Refresh();
            watch.Stop();
            double refreshMs = watch.Elapsed.TotalMilliseconds / frames;

            watch.Restart();
            for (int f = 0; f < frames; f++)
            {
                foreach (Turret t in turrets) t.Tick(1f / 60f);
            }
            watch.Stop();
            double ticksMs = watch.Elapsed.TotalMilliseconds / frames;

            int sink = 0;
            List<Meteor> all = Meteor.Active;
            watch.Restart();
            for (int f = 0; f < frames; f++)
            {
                for (int t = 0; t < turretCount; t++)
                {
                    for (int i = 0; i < all.Count; i++) if (all[i].IsTargetable) sink++;
                }
            }
            watch.Stop();
            double queryMs = watch.Elapsed.TotalMilliseconds / frames;
            Assert.Greater(sink, 0);

            // 캐시가 없다면(질의마다 다시 계산) 어땠을까: 포탑마다 캐시를 비우고 운석 전부에 묻는다
            watch.Restart();
            int uncachedFrames = 20;
            for (int f = 0; f < uncachedFrames; f++)
            {
                for (int t = 0; t < turretCount; t++)
                {
                    det.Invalidate();
                    for (int i = 0; i < all.Count; i++) if (all[i].IsTargetable) sink++;
                }
            }
            watch.Stop();
            double uncachedMs = watch.Elapsed.TotalMilliseconds / uncachedFrames;

            // 탐지 갱신 + 낙하 지점 표시 갱신(탐지 운석 114개 중 가까운 24개): 게임의 한 프레임에서 탐지 시스템과 표시가 쓰는 시간
            ImpactMarkerView view = world.Gm.ImpactMarkers;
            view.Refresh(); // 표시 객체를 미리 만들어 둔다 (풀 채우기는 한 번뿐)
            watch.Restart();
            for (int f = 0; f < frames; f++)
            {
                det.Refresh();
                view.Refresh();
            }
            watch.Stop();
            double refreshAndMarkersMs = watch.Elapsed.TotalMilliseconds / frames;
            Assert.AreEqual(world.Config.detection.impactMarkerMax, view.ActiveCount, "탐지 운석이 최대 개수보다 많으니 24개만 표시");

            Assert.Less(refreshMs, 2.0, "Refresh: 운석 240개 x 레이더 10개를 프레임당 한 번");
            Assert.Less(ticksMs, 5.0, "포탑 10개 틱 한 프레임 (3단계 기준 5ms 와 같은 한계)");
            Assert.Less(refreshAndMarkersMs, 3.0, "탐지 갱신 + 낙하 지점 표시 갱신 프레임당");
            Metric.Log($"탐지 비용(운석 {meteorCount}개 x 레이더 {radarCount}개 x 포탑 {turretCount}개, 에디터 PlayMode 테스트): 탐지 {detected}개 / 미탐지 {meteorCount - detected}개, 프레임당 Refresh {refreshMs:F4}ms (운석당 {refreshMs / meteorCount * 1000.0:F2}µs), 포탑 10개 틱 {ticksMs:F4}ms, 질의만 {turretCount}x{meteorCount}={turretCount * meteorCount}번 {queryMs:F4}ms, Refresh + 낙하 지점 표시 {view.ActiveCount}개 갱신 프레임당 {refreshAndMarkersMs:F4}ms, 캐시 없이(포탑마다 전부 재계산 가정) 프레임당 {uncachedMs:F4}ms / 재계산 횟수: Refresh 뒤 질의 {turretCount * meteorCount * 20}번 중 0번");
        }
    }
}
