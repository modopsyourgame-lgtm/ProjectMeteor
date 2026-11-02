using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 탐지 시스템의 순수 계산 (2차 5단계, EditMode): 레이더 개수에 따른 탐지 고도 누적 · 최대치 · 구역 경계 · 부분 겹침 · 전력 효율 · 탐지 전환 · 낙하 지점 계산 · 문구 · 설정 기본값.
    /// 행성 반지름은 실제 게임 값(6000m).
    /// </summary>
    public class DetectionMathTests
    {
        const float R = 6000f;
        static readonly DetectionConfig Det = new DetectionConfig();
        static readonly RadarConfig Rad = new RadarConfig();

        /// <summary>center 에서 azimuthDeg 방향으로 호 길이 arcMeters 만큼 떨어진 행성 로컬 방향</summary>
        static Vector3 OnArc(Vector3 center, double arcMeters, float azimuthDeg)
        {
            Vector3 c = center.normalized;
            Vector3 tangent = Vector3.Cross(c, Mathf.Abs(c.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            tangent = Quaternion.AngleAxis(azimuthDeg, c) * tangent;
            double angle = arcMeters / R;
            return (c * (float)Math.Cos(angle) + tangent * (float)Math.Sin(angle)).normalized;
        }

        static List<RadarSample> Radars(Vector3 at, int count, float efficiency = 1f)
        {
            var list = new List<RadarSample>();
            for (int i = 0; i < count; i++) list.Add(new RadarSample(at, efficiency));
            return list;
        }

        static double Altitude(IReadOnlyList<RadarSample> radars, Vector3 location)
        {
            return DetectionMath.DetectionAltitude(Det.baseAltitude, Det.maxAltitude, Rad.altitudeBonus, Rad.zoneRadius, R, location, radars);
        }

        // ── 설정 기본값 (명세 값) ───────────────────────────────

        [Test]
        public void TheDefaults_AreTheSpecValues_AndTheRadarCostsAboutAsMuchAsTheOtherFacilities()
        {
            Assert.AreEqual(500f, Det.baseAltitude, "기본 탐지 고도 = 대기권 진입 고도 500m");
            Assert.AreEqual(7500f, Det.maxAltitude, "최대 탐지 고도 7500m");
            Assert.AreEqual(1500f, Rad.zoneRadius, "레이더 담당 구역 반지름 1500m");
            Assert.AreEqual(1000f, Rad.altitudeBonus, "레이더당 +1000m");
            Assert.Less(Det.maxAltitude, new WaveConfig().spawnAltitude, "최대 탐지 고도는 운석 생성 고도(8000m)보다 낮다: 생성 직후의 운석은 레이더가 아무리 많아도 미탐지");

            var build = new BuildConfig();
            var turret = new TurretConfig();
            Assert.That(build.radarCost / (float)build.turretCost, Is.InRange(0.5f, 2f), "비용은 포탑(80)과 비슷한 수준");
            Assert.That(Rad.energyConsumption / turret.energyConsumption, Is.InRange(0.5f, 2f), "소비전력은 포탑(12)과 비슷한 수준");
            Assert.AreEqual(977, build.radarCost);
            Assert.AreEqual(10f, Rad.energyConsumption);
            Metric.Log($"탐지 설정 기본값: 기본 탐지 고도 {Det.baseAltitude}m / 최대 {Det.maxAltitude}m / 레이더 구역 반지름 {Rad.zoneRadius}m / 레이더당 +{Rad.altitudeBonus}m / 레이더 비용 {build.radarCost} (포탑 {build.turretCost}) / 소비전력 {Rad.energyConsumption} (포탑 {turret.energyConsumption}) / HUD 마커 최대 {Det.hudMarkerMax}개 / 낙하 지점 표시 최대 {Det.impactMarkerMax}개");
        }

        [Test]
        public void TheNewEnumValues_AreAppendedAfterTheOldOnes()
        {
            Assert.AreEqual(5, (int)BuildingKind.Radar, "BuildingKind: Extractor 0, Turret 1, MissileLauncher 2, Laser 3, ShieldGenerator 4, Radar 5");
            Assert.AreEqual(7, (int)BuildTool.Radar, "BuildTool: ... ShieldGenerator 6, Radar 7 (키 7)");
            Assert.IsTrue(BuildController.TryKindOf(BuildTool.Radar, out BuildingKind kind));
            Assert.AreEqual(BuildingKind.Radar, kind);
            Assert.AreEqual(4, (int)BuildingKind.ShieldGenerator, "기존 번호는 그대로");
            Assert.AreEqual(6, (int)BuildTool.ShieldGenerator);
            Assert.AreEqual(6, (int)BuildingKind.Pylon, "6단계: 송전탑은 레이더 뒤에 추가 (BuildingKind 6)");
            Assert.AreEqual(8, (int)BuildTool.Pylon, "6단계: 송전탑 도구는 레이더 뒤에 추가 (BuildTool 8, 키 8)");
        }

        // ── 전력 효율 ───────────────────────────────────────────

        [Test]
        public void TheEfficiency_FollowsThePowerSatisfaction_AndIsFullWhenTheRadarConsumesNothing()
        {
            Assert.AreEqual(0f, DetectionMath.Efficiency(10f, 0f));
            Assert.AreEqual(0.5f, DetectionMath.Efficiency(10f, 0.5f));
            Assert.AreEqual(1f, DetectionMath.Efficiency(10f, 1f));
            Assert.AreEqual(1f, DetectionMath.Efficiency(10f, 3f), "충족률이 1 을 넘어도 1");
            Assert.AreEqual(0f, DetectionMath.Efficiency(10f, -1f), "음수는 0");
            Assert.AreEqual(1f, DetectionMath.Efficiency(0f, 0f), "소비전력 설정이 0 이면 전력 연결 없이도 100%");
            Assert.AreEqual(1f, DetectionMath.Efficiency(0f, 0.3f), "소비전력 설정이 0 이면 전력망이 모자라도 100%");
            Metric.Log($"레이더 전력 효율: 소비 10 충족률 0/0.5/1 -> {DetectionMath.Efficiency(10f, 0f)}/{DetectionMath.Efficiency(10f, 0.5f)}/{DetectionMath.Efficiency(10f, 1f)}, 소비 0 설정 충족률 0 -> {DetectionMath.Efficiency(0f, 0f)}");
        }

        // ── 검증 1: 레이더 0/1/3/10 개의 누적 · 최대치 ──────────

        [Test]
        public void SameZone_0_1_3_10_Radars_Give_500_1500_3500_7500()
        {
            Vector3 zone = new Vector3(0.3f, 0.8f, 0.5f).normalized;
            var lines = new List<string>();
            int[] counts = { 0, 1, 2, 3, 6, 7, 8, 10, 20 };
            double[] expected = { 500, 1500, 2500, 3500, 6500, 7500, 7500, 7500, 7500 };
            for (int i = 0; i < counts.Length; i++)
            {
                double altitude = Altitude(Radars(zone, counts[i]), zone);
                Assert.AreEqual(expected[i], altitude, 1e-9, counts[i] + "개");
                lines.Add($"{counts[i]}개 {altitude}m");
            }
            Assert.AreEqual(500.0 + 1000.0 * 6, Altitude(Radars(zone, 6), zone), "6개 = 6500 (최대 아래)");
            Assert.AreEqual(7500.0, Altitude(Radars(zone, 7), zone), "정확히 최대에 닿는 개수 7개 = 7500");
            Assert.AreEqual(7500.0, Altitude(Radars(zone, 8), zone), "8개부터는 증가 없음");
            Metric.Log("같은 구역 레이더 개수별 탐지 고도: " + string.Join(" / ", lines) + " (기본 500 + 개수 x 1000, 최대 7500; 7개가 정확히 경계)");
        }

        [Test]
        public void TheContribution_IsProportionalToThePowerEfficiency_AndTheCapStillApplies()
        {
            Vector3 zone = Vector3.up;
            Assert.AreEqual(1500.0, Altitude(Radars(zone, 1, 1f), zone), 1e-9);
            Assert.AreEqual(1000.0, Altitude(Radars(zone, 1, 0.5f), zone), 1e-9, "효율 50% = +500");
            Assert.AreEqual(500.0, Altitude(Radars(zone, 1, 0f), zone), 1e-9, "효율 0 = 기여 없음");
            Assert.AreEqual(500.0 + 3 * 1000.0 * 0.25, Altitude(Radars(zone, 3, 0.25f), zone), 1e-9);
            Assert.AreEqual(7500.0, Altitude(Radars(zone, 14, 0.5f), zone), 1e-9, "14개 x 50% = +7000 = 정확히 최대");
            Assert.AreEqual(7500.0, Altitude(Radars(zone, 30, 0.5f), zone), 1e-9, "그 이상은 최대에서 멈춤");
            var mixed = new List<RadarSample> { new RadarSample(zone, 1f), new RadarSample(zone, 0.5f), new RadarSample(zone, 0f) };
            Assert.AreEqual(2000.0, Altitude(mixed, zone), 1e-9, "효율이 다른 레이더 셋: 500 + 1000 + 500 + 0");
            Metric.Log("레이더 전력 효율 비례: 1개 효율 100/50/0% -> 1500/1000/500, 3개 효율 25% -> 1250, 14개 효율 50% -> 7500(최대), 효율 1/0.5/0 셋 -> 2000");
        }

        // ── 검증 2: 구역 밖은 증가 없음 (경계 안팎) ─────────────

        [Test]
        public void OutsideTheZone_GetsNoIncrease_AndTheBoundaryIsInclusive()
        {
            Vector3 center = new Vector3(-0.4f, 0.6f, 0.7f).normalized;
            var radars = Radars(center, 1);
            float[] azimuths = { 0f, 45f, 90f, 135f, 180f, 225f, 270f, 315f };
            var lines = new List<string>();
            foreach (float az in azimuths)
            {
                Assert.AreEqual(1500.0, Altitude(radars, OnArc(center, 1499.0, az)), 1e-9, "경계 안 1499m, 방위 " + az);
                Assert.AreEqual(500.0, Altitude(radars, OnArc(center, 1501.0, az)), 1e-9, "경계 밖 1501m, 방위 " + az);
                Assert.AreEqual(1500.0, Altitude(radars, OnArc(center, 1499.99, az)), 1e-9, "경계 안 1cm");
                Assert.AreEqual(500.0, Altitude(radars, OnArc(center, 1500.01, az)), 1e-9, "경계 밖 1cm");
            }
            Assert.AreEqual(1500.0, Altitude(radars, center), 1e-9, "레이더 바로 위");
            Assert.AreEqual(500.0, Altitude(radars, OnArc(center, 3000.0, 10f)), 1e-9, "반경의 2배");
            Assert.AreEqual(500.0, Altitude(radars, -center), 1e-9, "행성 반대편");
            Assert.IsTrue(DetectionMath.InZone(center, OnArc(center, 1499.0, 33f), Rad.zoneRadius, R));
            Assert.IsFalse(DetectionMath.InZone(center, OnArc(center, 1501.0, 33f), Rad.zoneRadius, R));
            Assert.AreEqual(1500.0, DetectionMath.ArcMeters(center, OnArc(center, 1500.0, 77f), R), 2e-3, "호 길이 계산 자체의 오차 (float 방향 벡터, 6000m 에서 mm 단위)");
            lines.Add("1499m -> 1500, 1501m -> 500 (방위 8개), 1cm 안팎도 같다");
            Metric.Log("레이더 담당 구역 경계(반경 1500m): " + string.Join(", ", lines));
        }

        [Test]
        public void TwoHalfOverlappingZones_GiveOnlyOneBonusWhereTheyDoNotOverlap()
        {
            Vector3 a = new Vector3(0.2f, 0.9f, -0.3f).normalized;
            Vector3 b = OnArc(a, 2000.0, 0f);   // A 에서 2000m 떨어진 B: 두 구역은 500m ~ 1500m 구간(폭 1000m)에서 겹친다
            var radars = new List<RadarSample> { new RadarSample(a, 1f), new RadarSample(b, 1f) };

            // A 에서 B 쪽(방위 0)으로 s 미터인 지점. 음수 s 는 반대쪽 (방위 180 으로 |s|)
            Vector3 At(double s) => s >= 0 ? OnArc(a, s, 0f) : OnArc(a, -s, 180f);
            (double s, double expected, string label)[] cases =
            {
                (-1000, 1500, "A 에만"),
                (250, 1500, "A 에만 (B 까지 1750m)"),
                (499, 1500, "A 에만, 겹침 시작 1m 전 (B 까지 1501m)"),
                (501, 2500, "겹침 시작 1m 뒤 (B 까지 1499m)"),
                (1000, 2500, "겹침 한가운데"),
                (1499, 2500, "겹침 끝 1m 전 (A 까지 1499m)"),
                (1501, 1500, "B 에만, A 까지 1501m"),
                (3000, 1500, "B 에만"),
                (3499, 1500, "B 에만, 끝 1m 전"),
                (3501, 500, "둘 다 밖"),
                (-1501, 500, "A 반대쪽 밖"),
            };
            var lines = new List<string>();
            foreach (var c in cases)
            {
                Assert.AreEqual(c.expected, Altitude(radars, At(c.s)), 1e-9, $"s={c.s}m {c.label}");
                lines.Add($"{c.s}m {c.expected}");
            }
            Assert.AreEqual(2, DetectionMath.CountCovering(radars, At(1000), Rad.zoneRadius, R));
            Assert.AreEqual(1, DetectionMath.CountCovering(radars, At(-1000), Rad.zoneRadius, R));
            Assert.AreEqual(0, DetectionMath.CountCovering(radars, At(5000), Rad.zoneRadius, R));
            Metric.Log("반쪽만 겹친 두 구역(레이더 간격 2000m, 구역 반지름 1500m): A 에서의 위치(m) 탐지 고도 -> " + string.Join(" / ", lines) + " (한쪽에만 속하면 +1000, 겹치면 +2000)");
        }

        // ── 검증 3: 운석 고도 ±1m 에서 탐지 전환 ────────────────

        [Test]
        public void TheDetection_SwitchesAtTheDetectionAltitude_WithinOneMeter()
        {
            Assert.IsTrue(DetectionMath.IsDetected(1499.0, 1500.0));
            Assert.IsTrue(DetectionMath.IsDetected(1500.0, 1500.0), "같으면 탐지 (고도 <= 탐지 고도)");
            Assert.IsFalse(DetectionMath.IsDetected(1501.0, 1500.0));
            Assert.IsTrue(DetectionMath.IsDetected(499.0, 500.0));
            Assert.IsFalse(DetectionMath.IsDetected(501.0, 500.0));
            Assert.IsTrue(DetectionMath.IsDetected(-3.0, 500.0), "지표 아래도 탐지");
            Assert.IsTrue(DetectionMath.IsDetected(7499.0, 7500.0));
            Assert.IsFalse(DetectionMath.IsDetected(8000.0, 7500.0), "생성 고도 8000m 의 운석은 레이더가 최대여도 미탐지");

            // 레이더 개수를 늘리며 '막 탐지되는 고도'가 개수 x 1000 씩 올라간다
            Vector3 zone = Vector3.right;
            var lines = new List<string>();
            for (int n = 0; n <= 8; n++)
            {
                double det = Altitude(Radars(zone, n), zone);
                Assert.IsTrue(DetectionMath.IsDetected(det - 1.0, det), n + "개: 탐지 고도 1m 아래");
                Assert.IsFalse(DetectionMath.IsDetected(det + 1.0, det), n + "개: 탐지 고도 1m 위");
                if (n == 0 || n == 1 || n == 3 || n == 8) lines.Add($"{n}개 {det - 1}m 탐지 / {det + 1}m 미탐지");
            }
            Metric.Log("탐지 전환(운석 고도 ±1m): " + string.Join(", ", lines));
        }

        // ── 구역 판정의 내적 형태 ────────────────────────────────

        [Test]
        public void TheDotProductZoneTest_AgreesWithTheArcLengthTest()
        {
            var rng = new System.Random(5150);
            double cosZone = DetectionMath.CosOfZone(Rad.zoneRadius, R);
            int samples = 40000, nearBoundary = 0, disagreements = 0;
            for (int i = 0; i < samples; i++)
            {
                Vector3 radar = SphereMath.RandomUnitVector(rng);
                // 경계 둘레 +-6m 에 몰아서 뽑는다 (멀리서는 어차피 같다)
                double arc = Rad.zoneRadius + (rng.NextDouble() * 2.0 - 1.0) * 6.0;
                Vector3 location = OnArc(radar, arc, (float)(rng.NextDouble() * 360.0));
                double ra = DetectionMath.ArcMeters(radar, location, R);
                double dot = (double)radar.x * location.x + (double)radar.y * location.y + (double)radar.z * location.z;
                dot /= Math.Sqrt(((double)radar.x * radar.x + (double)radar.y * radar.y + (double)radar.z * radar.z) * ((double)location.x * location.x + (double)location.y * location.y + (double)location.z * location.z));
                bool byArc = ra <= Rad.zoneRadius;
                bool byDot = DetectionMath.InZoneByDot(dot, cosZone);
                if (Math.Abs(ra - Rad.zoneRadius) < 0.002) { nearBoundary++; continue; } // 경계 2mm 이내는 float 방향 벡터 오차 안이라 판정이 갈릴 수 있다
                if (byArc != byDot) disagreements++;
            }
            Assert.AreEqual(0, disagreements, "경계 2mm 밖에서는 호 길이 판정과 내적 판정이 완전히 같다");
            Assert.AreEqual(-1.0, DetectionMath.CosOfZone(R * (float)Math.PI, R), 1e-12, "반경이 구 전체면 cos = -1 (모두 구역 안)");
            Assert.AreEqual(-1.0, DetectionMath.CosOfZone(1e9f, R), 1e-12);
            Assert.AreEqual(1.0, DetectionMath.CosOfZone(0f, R), 1e-12);
            Assert.AreEqual(1.0, DetectionMath.CosOfZone(-5f, R), 1e-12, "음수 반경은 0 으로 본다");
            Metric.Log($"구역 판정 내적 형태 대 호 길이: 경계 +-6m 표본 {samples}개 (경계 2mm 이내 {nearBoundary}개 제외) 중 판정이 다른 것 {disagreements}개");
        }

        // ── 예상 낙하 지점 (자전 보정의 역) ─────────────────────

        [Test]
        public void TheImpactDirection_IsTheInverseOfTheSpawnCorrection()
        {
            var rng = new System.Random(77);
            Vector3 axis = (Quaternion.AngleAxis(23.5f, Vector3.forward) * Vector3.up).normalized;
            double worst = 0.0;
            int n = 2000;
            for (int i = 0; i < n; i++)
            {
                Vector3 local = SphereMath.RandomUnitVector(rng);
                double spinNow = rng.NextDouble() * 5000.0;
                float rate = i % 7 == 0 ? 0f : 0.8f;
                float fall = (float)(10.0 + rng.NextDouble() * 400.0);
                Vector3 spawnWorld = DropZoneMath.SpawnDirection(local, axis, spinNow, rate, fall);
                Vector3 back = DetectionMath.ImpactLocalDirection(spawnWorld, axis, spinNow, rate, fall);
                double meters = DropZoneMath.AngleRad(local, back) * R;
                worst = Math.Max(worst, meters);
            }
            Assert.Less(worst, 0.01, "생성 방향을 자전만큼 미리 돌린 뒤 되돌린 낙하 지점이 원래 목표와 1cm 안에서 같다");

            // 자전 속도 0 이면 보정 없음: 월드 방향 = 현재 회전 x 로컬
            Vector3 w = new Vector3(0.1f, 0.2f, 0.97f).normalized;
            Vector3 noSpin = DetectionMath.ImpactLocalDirection(w, axis, 90.0, 0f, 200f);
            Vector3 expected = Quaternion.Inverse(SphereMath.SpinRotation(axis, 90.0)) * w;
            Assert.AreEqual(0.0, DropZoneMath.AngleRad(noSpin, expected) * R, 1e-3);
            Metric.Log($"예상 낙하 지점 계산(자전 보정의 역): 표본 {n}개(자전 0 포함) 에서 생성 방향 -> 낙하 지점 복원 오차 최대 {worst:E2}m");
        }

        // ── Update 실행 순서 ────────────────────────────────────

        static int OrderOf(System.Type type)
        {
            var attribute = (DefaultExecutionOrder)Attribute.GetCustomAttribute(type, typeof(DefaultExecutionOrder));
            return attribute != null ? attribute.order : 0;
        }

        [Test]
        public void TheUpdateOrder_RunsMeteorsBeforeTheDetection_AndTheDetectionBeforeTheDefenses()
        {
            int planet = OrderOf(typeof(Planet)), meteor = OrderOf(typeof(Meteor)), detection = OrderOf(typeof(DetectionSystem));
            int turret = OrderOf(typeof(Turret)), laser = OrderOf(typeof(Laser)), launcher = OrderOf(typeof(MissileLauncher)), missile = OrderOf(typeof(Missile));
            int markers = OrderOf(typeof(ImpactMarkerView)), hud = OrderOf(typeof(HudView));
            Assert.Less(planet, meteor, "행성이 먼저 돌고 운석이 떨어진다");
            Assert.Less(meteor, detection, "운석이 움직인 뒤에 탐지 갱신");
            Assert.Less(detection, turret, "탐지 갱신 뒤에 포탑");
            Assert.Less(detection, laser, "탐지 갱신 뒤에 레이저");
            Assert.Less(detection, launcher, "탐지 갱신 뒤에 미사일 발사대");
            Assert.Less(launcher, missile, "미사일은 발사대 뒤 (4단계)");
            Assert.Less(missile, markers, "표시는 모두 끝난 뒤");
            Assert.Less(missile, hud, "HUD 는 모두 끝난 뒤");
            // LateUpdate: 카메라 배치(PlayerCameraRig) 다음에 HUD 탐지 마커가 그 카메라 자세로 투영한다 (HudView.LateUpdate)
            int cameraRig = OrderOf(typeof(PlayerCameraRig));
            Assert.Less(cameraRig, hud, "LateUpdate 에서 카메라가 먼저 놓이고, 그 뒤에 HUD 마커가 투영된다");
            Assert.AreEqual(10, turret);
            Assert.AreEqual(10, laser);
            Assert.AreEqual(10, launcher);
            Metric.Log($"Update 실행 순서: GameManager {OrderOf(typeof(GameManager))} < Planet {planet} < Meteor {meteor} < DetectionSystem {detection} < Turret {turret} = Laser {laser} = MissileLauncher {launcher} < Missile {missile} < ImpactMarkerView {markers} = HudView {hud} / LateUpdate: PlayerCameraRig {cameraRig} < HudView {hud}");
        }

        // ── 문구 ────────────────────────────────────────────────

        [Test]
        public void TheDetectionTexts_AreShortAndFormatted()
        {
            Assert.AreEqual("담당 반경  1500m   기여  +1000m", HudView.RadarZoneText(1500f, 1000f));
            Assert.AreEqual("담당 반경  1500m   기여  +500m", HudView.RadarZoneText(1500f, 500f));
            Assert.AreEqual("탐지 고도  1500m  (최대 7500m)", HudView.RadarAltitudeText(1500f, 7500f));
            Assert.AreEqual("3200m · 71초", HudView.DetectedMeteorLabel(3200.4f, 70.6f));
            Assert.AreEqual("0m · 0초", HudView.DetectedMeteorLabel(-2f, -1f), "음수는 0");
            Assert.AreEqual("450m · -", HudView.DetectedMeteorLabel(450f, float.PositiveInfinity), "낙하 속도 0 이라 닿지 않으면 시간 대신 -");
            Metric.Log($"탐지 문구: 레이더 줄 '{HudView.RadarZoneText(1500f, 1000f)}' / '{HudView.RadarAltitudeText(1500f, 7500f)}' / 마커 라벨 '{HudView.DetectedMeteorLabel(3200.4f, 70.6f)}'");
        }
    }
}
