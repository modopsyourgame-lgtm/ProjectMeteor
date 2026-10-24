using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 운석 낙하 허용 구역의 순수 계산: 반경 곡선 / 구역 안 균일 표본 / 운석대 원뿔 ∩ 구역 / 자전 보정 방향 / 낙하 시간.
    /// 게임 수치는 코드 기본값(DropZoneConfig, WaveConfig, MeteorConfig)을 그대로 쓴다 (에셋에 같은 값이 들어 있음은 GameConfigMigrationTests).
    /// </summary>
    public class DropZoneMathTests
    {
        const float PlanetRadius = 6000f;
        static readonly double MaxRadius = Math.PI * PlanetRadius;

        static double Expected(DropZoneConfig c, double seconds)
        {
            double u = Math.Min(1.0, Math.Max(0.0, seconds / c.maxReachSeconds));
            return c.startRadius + (MaxRadius - c.startRadius) * u;
        }

        // ── 반경 ────────────────────────────────────────────────

        [Test]
        public void Config_HasExactlyTheThreeDropZoneSettings_WithTheSpecifiedDefaults()
        {
            FieldInfo[] fields = typeof(DropZoneConfig).GetFields(BindingFlags.Public | BindingFlags.Instance);
            CollectionAssert.AreEquivalent(new[] { "startRadius", "maxReachSeconds", "curve" }, fields.Select(f => f.Name).ToArray(), "설정값은 정확히 3개");
            Assert.AreEqual(0, typeof(DropZoneConfig).GetFields(BindingFlags.NonPublic | BindingFlags.Instance).Length, "숨은 설정 필드 없음");

            var c = new DropZoneConfig();
            Assert.AreEqual(300f, c.startRadius);
            Assert.AreEqual(5400f, c.maxReachSeconds, "90분 = 5400초");
            Assert.AreEqual(DropZoneCurve.Linear, c.curve);
            Assert.AreEqual(new[] { DropZoneCurve.Linear }, Enum.GetValues(typeof(DropZoneCurve)).Cast<DropZoneCurve>().ToArray(), "곡선은 선형 하나뿐 ('선형 고정')");
            Assert.AreEqual(8000f, new WaveConfig().spawnAltitude, "운석 생성 고도 기본값 8000m");
            Metric.Log($"DropZoneConfig 기본값: 설정 필드 {fields.Length}개({string.Join("/", fields.Select(f => f.Name))}), 시작 반경 {c.startRadius}m, 최대 도달 시간 {c.maxReachSeconds}초, 곡선 {c.curve}(열거 값 {Enum.GetValues(typeof(DropZoneCurve)).Length}개), 생성 고도 {new WaveConfig().spawnAltitude}m");
        }

        [Test]
        public void Radius_At0_30_60_90Minutes_FollowsTheLinearFormula_AndStaysAtTheMaximumAfter()
        {
            var c = new DropZoneConfig();
            double[] minutes = { 0, 30, 60, 90, 120, 1000 };
            string line = "";
            foreach (double m in minutes)
            {
                double radius = DropZoneMath.RadiusDouble(c, PlanetRadius, m * 60.0);
                Assert.AreEqual(Expected(c, m * 60.0), radius, 1e-6, m + "분");
                line += $" {m}분 {radius:F4}m /";
            }

            Assert.AreEqual(300.0, DropZoneMath.RadiusDouble(c, PlanetRadius, 0), 1e-9, "0분 = 시작 반경");
            Assert.AreEqual(6483.185, DropZoneMath.RadiusDouble(c, PlanetRadius, 1800), 0.01, "30분 = 약 6483m");
            Assert.AreEqual(12666.371, DropZoneMath.RadiusDouble(c, PlanetRadius, 3600), 0.01, "60분 = 약 12666m");
            Assert.AreEqual(MaxRadius, DropZoneMath.RadiusDouble(c, PlanetRadius, 5400), 1e-6, "90분 = 최대 반경");
            Assert.AreEqual(MaxRadius, DropZoneMath.RadiusDouble(c, PlanetRadius, 7200), 1e-6, "90분 뒤에는 고정");
            Assert.AreEqual(MaxRadius, DropZoneMath.RadiusDouble(c, PlanetRadius, 1e9), 1e-6);
            Assert.AreEqual(300.0, DropZoneMath.RadiusDouble(c, PlanetRadius, -50), 1e-9, "음수 시간은 시작 반경");

            Assert.AreEqual(Mathf.PI * PlanetRadius, DropZoneMath.MaxRadius(PlanetRadius), 0.01f, "최대 반경 = π x 반지름");
            Assert.AreEqual((float)MaxRadius, DropZoneMath.Radius(c, PlanetRadius, 5400), 0f);
            Metric.Log($"낙하 구역 반경(행성 반지름 {PlanetRadius}m, 시작 {c.startRadius}m, {c.maxReachSeconds}초에 최대):{line.TrimEnd('/')} / 최대 반경 π x R = {MaxRadius:F4}m (DropZoneMath.MaxRadius {DropZoneMath.MaxRadius(PlanetRadius):F4}m)");
        }

        [Test]
        public void Radius_GrowsByTheSameAmountEveryMinute_IsLinear()
        {
            var c = new DropZoneConfig();
            double step = (MaxRadius - c.startRadius) / 90.0;   // 분당 증가량
            double previous = DropZoneMath.RadiusDouble(c, PlanetRadius, 0);
            for (int minute = 1; minute <= 90; minute++)
            {
                double now = DropZoneMath.RadiusDouble(c, PlanetRadius, minute * 60.0);
                Assert.AreEqual(step, now - previous, 1e-6, minute + "분째 증가량");
                previous = now;
            }
            Metric.Log($"구역 반경 증가량: 분당 {step:F6}m (선형, 91개 시점 모두 같음), 초당 {step / 60.0:F6}m");
        }

        [Test]
        public void Radius_EdgeCases_AreClamped()
        {
            Assert.AreEqual(MaxRadius, DropZoneMath.RadiusDouble(new DropZoneConfig { startRadius = 1e9f }, PlanetRadius, 0), 1e-6, "시작 반경이 행성보다 크면 구 전체");
            Assert.AreEqual(MaxRadius, DropZoneMath.RadiusDouble(new DropZoneConfig { startRadius = 1e9f }, PlanetRadius, 3000), 1e-6);
            Assert.AreEqual(MaxRadius, DropZoneMath.RadiusDouble(new DropZoneConfig { maxReachSeconds = 0f }, PlanetRadius, 0), 1e-6, "도달 시간 0 = 처음부터 구 전체");
            Assert.AreEqual(0.0, DropZoneMath.RadiusDouble(new DropZoneConfig { startRadius = 0f }, PlanetRadius, 0), 1e-12);
            Assert.AreEqual(0.0, DropZoneMath.RadiusDouble(new DropZoneConfig { startRadius = -5f }, PlanetRadius, 0), 1e-12, "음수 시작 반경은 0");
        }

        [Test]
        public void HalfAngle_IsRadiusOverPlanetRadius_AndExactlyPiForTheWholeSphere()
        {
            var c = new DropZoneConfig();
            Assert.AreEqual(300.0 / PlanetRadius, DropZoneMath.HalfAngleRad(c, PlanetRadius, 0), 1e-12);
            Assert.AreEqual(6483.185 / PlanetRadius, DropZoneMath.HalfAngleRad(c, PlanetRadius, 1800), 1e-6);
            Assert.AreEqual(Math.PI, DropZoneMath.HalfAngleRad(c, PlanetRadius, 5400), "90분에는 정확히 π (구 전체)");
            Assert.AreEqual(Math.PI, DropZoneMath.HalfAngleRad(c, PlanetRadius, 99999));
            Assert.AreEqual(Math.PI, DropZoneMath.HalfAngleRad(c, 0f, 0), "반지름 0 이면 구 전체로 취급");
        }

        // ── 포함 판정 ───────────────────────────────────────────

        [Test]
        public void Contains_UsesTheGreatCircleAngle_IncludingTheBoundary()
        {
            Vector3 center = new Vector3(0.3f, 0.5f, 0.8f).normalized;
            double half = 300.0 / PlanetRadius;
            Vector3 tangent = Vector3.Cross(center, Vector3.up).normalized;

            Assert.IsTrue(DropZoneMath.Contains(center, half, center));
            Assert.IsTrue(DropZoneMath.Contains(center, half, Quaternion.AngleAxis((float)(half * 0.99 * Mathf.Rad2Deg), tangent) * center));
            Assert.IsFalse(DropZoneMath.Contains(center, half, Quaternion.AngleAxis((float)(half * 1.01 * Mathf.Rad2Deg), tangent) * center));
            Assert.IsFalse(DropZoneMath.Contains(center, half, -center), "대척점은 작은 구역 밖");
            Assert.IsTrue(DropZoneMath.Contains(center, Math.PI, -center), "반각 π(구 전체)면 대척점도 안");
            Assert.AreEqual(Math.PI, DropZoneMath.AngleRad(center, -center), 1e-12);
            Assert.AreEqual(0.0, DropZoneMath.AngleRad(center, center * 3f), 1e-6, "단위 벡터가 아니어도 된다");
            // 작은 각도에서도 정확하다 (acos 는 0 근처에서 거칠다: 이 각도에서 acos 의 float 오차는 3.5e-4 rad)
            Vector3 tiny = Quaternion.AngleAxis(1e-3f, tangent) * center;
            Assert.AreEqual(1e-3 * Math.PI / 180.0, DropZoneMath.AngleRad(center, tiny), 3e-7);
        }

        // ── 구역 안 균일 표본 ───────────────────────────────────

        [TestCase(300f)]
        [TestCase(6483.185f)]
        [TestCase(12666.371f)]
        [TestCase(18849.557f)]
        public void SampleInZone_IsUniformInArea_AndNeverLeavesTheZone(float radiusMeters)
        {
            var rng = new System.Random(2024);
            Vector3 center = new Vector3(-0.6f, 0.2f, 0.77f).normalized;
            double half = DropZoneMath.HalfAngleRad(new DropZoneConfig { startRadius = radiusMeters }, PlanetRadius, 0);
            const int n = 20000;

            double maxAngle = 0.0, sumU = 0.0;
            int clampedCount = 0, outside = 0;
            long attempts = 0;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = DropZoneMath.SampleInZone(center, half, rng, out int a, out bool clamped);
                attempts += a;
                if (clamped) clampedCount++;
                double angle = DropZoneMath.AngleRad(center, d);
                if (!DropZoneMath.Contains(center, half, d)) outside++;
                maxAngle = Math.Max(maxAngle, angle);
                // 면적이 균일하면 u = (1 - cosθ) / (1 - cosα) 가 [0,1] 에서 균일하다 -> 평균 0.5
                sumU += half >= Math.PI ? (1.0 - Math.Cos(angle)) / 2.0 : (1.0 - Math.Cos(angle)) / (1.0 - Math.Cos(half));
            }

            Assert.AreEqual(0, outside, "구역 밖 표본");
            Assert.AreEqual(0, clampedCount, "다시 뽑기로 충분하다 (클램프 없음)");
            Assert.AreEqual(0.5, sumU / n, 0.01, "면적 균일: u 평균");
            Assert.GreaterOrEqual(maxAngle, half * 0.995, "구역 가장자리까지 쓰인다");
            Assert.LessOrEqual(maxAngle, half);
            Metric.Log($"SampleInZone 반경 {radiusMeters}m (반각 {half * 180.0 / Math.PI:F4}°): 표본 {n}개, 구역 밖 {outside}개, 최대 각도 {maxAngle * 180.0 / Math.PI:F4}° (한계 {half * 180.0 / Math.PI:F4}°, {maxAngle / half:P3}), 면적 균일 지표 u 평균 {sumU / n:F4} (기대 0.5), 평균 시도 {attempts / (double)n:F3}회, 클램프 {clampedCount}개");
        }

        // ── 운석대 원뿔 ∩ 구역 ──────────────────────────────────

        [Test]
        public void SampleImpactDirection_DefaultBeltInsideTheStartZone_UsesTheWholeZoneUniformly()
        {
            // 기본 반각 25° 는 시작 구역(300m = 2.865°)보다 훨씬 커서, 운석대 중심이 구역 안이면 원뿔이 구역 전체를 덮는다 -> 구역 전체에서 균일.
            var rng = new System.Random(77);
            var config = new DropZoneConfig();
            Vector3 center = new Vector3(0.1f, -0.9f, 0.4f).normalized;
            double half = DropZoneMath.HalfAngleRad(config, PlanetRadius, 0);
            const float belt = 25f;
            const int waves = 100, perWave = 25;

            double maxAngle = 0.0, sumU = 0.0, maxBeltAngle = 0.0;
            long attempts = 0;
            int clampedCount = 0, outside = 0, total = 0, outsideBeltCenter = 0;
            for (int w = 0; w < waves; w++)
            {
                Vector3 beltCenter = DropZoneMath.SampleInZone(center, half, rng, out _, out _);
                if (!DropZoneMath.Contains(center, half, beltCenter)) outsideBeltCenter++;
                for (int i = 0; i < perWave; i++)
                {
                    Vector3 d = DropZoneMath.SampleImpactDirection(center, half, beltCenter, belt, rng, out int a, out bool clamped);
                    attempts += a;
                    if (clamped) clampedCount++;
                    if (!DropZoneMath.Contains(center, half, d)) outside++;
                    double angle = DropZoneMath.AngleRad(center, d);
                    maxAngle = Math.Max(maxAngle, angle);
                    maxBeltAngle = Math.Max(maxBeltAngle, DropZoneMath.AngleRad(beltCenter, d));
                    sumU += (1.0 - Math.Cos(angle)) / (1.0 - Math.Cos(half));
                    total++;
                }
            }

            Assert.AreEqual(0, outsideBeltCenter);
            Assert.AreEqual(0, outside);
            Assert.AreEqual(0, clampedCount);
            Assert.AreEqual(0.5, sumU / total, 0.02, "구역 전체에서 면적 균일 (u 평균)");
            Assert.GreaterOrEqual(maxAngle, half * 0.99);
            Assert.LessOrEqual(maxBeltAngle, belt * Math.PI / 180.0 + 1e-6, "벨트 원뿔 안");
            Assert.AreEqual(1.0, attempts / (double)total, 0.001, "원뿔이 구역을 덮으므로 다시 뽑기 없이 구역에서 직접 뽑는다");
            double areaRatio = (1.0 - Math.Cos(half)) / (1.0 - Math.Cos(belt * Math.PI / 180.0));
            Metric.Log($"기본 운석대(반각 {belt}°) x 시작 구역(반각 {half * 180.0 / Math.PI:F4}°): 표본 {total}개, 구역 밖 {outside}개, 구역 최대 각도 {maxAngle * 180.0 / Math.PI:F4}° ({maxAngle / half:P3}), 면적 균일 u 평균 {sumU / total:F4}, 벨트 중심에서 최대 {maxBeltAngle * 180.0 / Math.PI:F4}°, 구역/원뿔 면적비 {areaRatio:P3} (원뿔 표본 채택률이라 단순 다시 뽑기면 평균 {1.0 / areaRatio:F1}회) -> 직접 뽑기 평균 시도 {attempts / (double)total:F3}회, 클램프 {clampedCount}개");
        }

        [Test]
        public void ConeCoversZone_IsTrueOnlyWhenTheWholeZoneIsInsideTheCone()
        {
            Vector3 zoneCenter = Vector3.up;
            double smallZone = 300.0 / PlanetRadius;                       // 2.865°
            double deg = Math.PI / 180.0;
            Vector3 insideBelt = Quaternion.AngleAxis(2f, Vector3.right) * zoneCenter;   // 구역 안(2°)

            Assert.IsTrue(DropZoneMath.ConeCoversZone(zoneCenter, smallZone, insideBelt, 25f), "기본 25° 원뿔은 시작 구역 전체를 덮는다");
            Assert.IsTrue(DropZoneMath.ConeCoversZone(zoneCenter, smallZone, insideBelt, 180f), "반각 180 = 구 전체");
            Assert.IsTrue(DropZoneMath.ConeCoversZone(zoneCenter, Math.PI, insideBelt, 180f), "구 전체 구역도 구 전체 원뿔 안");
            Assert.IsFalse(DropZoneMath.ConeCoversZone(zoneCenter, Math.PI, insideBelt, 25f), "구 전체 구역은 25° 원뿔에 안 들어간다");
            Assert.IsFalse(DropZoneMath.ConeCoversZone(zoneCenter, 40 * deg, Quaternion.AngleAxis(38f, Vector3.right) * zoneCenter, 25f), "구역 40° 는 25° 원뿔보다 크다");
            Assert.IsFalse(DropZoneMath.ConeCoversZone(zoneCenter, smallZone, insideBelt, 4f), "원뿔 4° 는 2° + 2.865° 를 못 덮는다");
            Assert.IsTrue(DropZoneMath.ConeCoversZone(zoneCenter, smallZone, insideBelt, 5f), "2° + 2.865° = 4.865° <= 5°");
        }

        [Test]
        public void TheDirectZoneSampling_HasTheSameDistributionAsTheBruteForceRejection()
        {
            // 원뿔이 구역을 덮을 때 SampleImpactDirection 은 구역에서 직접 뽑는다. 같은 분포인지, 구역을 덮는 비교적 효율적인 설정(구역 10°, 원뿔 25°)에서
            // 단순 다시 뽑기(MeteorBelt.SampleDirection + 구역 판정)와 u = (1 - cosθ)/(1 - cosα) 분포를 비교한다.
            Vector3 center = new Vector3(0.2f, 0.9f, -0.3f).normalized;
            double half = 10.0 * Math.PI / 180.0;
            Vector3 beltCenter = Quaternion.AngleAxis(6f, Vector3.Cross(center, Vector3.right)) * center;
            Assert.IsTrue(DropZoneMath.ConeCoversZone(center, half, beltCenter, 25f));
            const int n = 20000;

            var direct = new System.Random(11);
            var brute = new System.Random(12);
            double sumDirect = 0.0, sumBrute = 0.0;
            int q1Direct = 0, q1Brute = 0, q3Direct = 0, q3Brute = 0;
            long bruteAttempts = 0;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = DropZoneMath.SampleImpactDirection(center, half, beltCenter, 25f, direct, out _, out _);
                double ua = (1.0 - Math.Cos(DropZoneMath.AngleRad(center, a))) / (1.0 - Math.Cos(half));
                sumDirect += ua;
                if (ua < 0.25) q1Direct++;
                if (ua < 0.75) q3Direct++;

                Vector3 b;
                int tries = 0;
                do { b = MeteorBelt.SampleDirection(beltCenter, 25f, brute); tries++; } while (!DropZoneMath.Contains(center, half, b));
                bruteAttempts += tries;
                double ub = (1.0 - Math.Cos(DropZoneMath.AngleRad(center, b))) / (1.0 - Math.Cos(half));
                sumBrute += ub;
                if (ub < 0.25) q1Brute++;
                if (ub < 0.75) q3Brute++;
            }
            Assert.AreEqual(0.5, sumDirect / n, 0.01);
            Assert.AreEqual(0.5, sumBrute / n, 0.01);
            Assert.AreEqual(q1Brute / (double)n, q1Direct / (double)n, 0.02, "하위 25%");
            Assert.AreEqual(q3Brute / (double)n, q3Direct / (double)n, 0.02, "하위 75%");
            Metric.Log($"구역에서 직접 뽑기 대 단순 다시 뽑기(구역 10°, 원뿔 25°, 표본 {n}개씩): u 평균 {sumDirect / n:F4} 대 {sumBrute / n:F4} (기대 0.5), 하위 25% 비율 {q1Direct / (double)n:P2} 대 {q1Brute / (double)n:P2}, 하위 75% 비율 {q3Direct / (double)n:P2} 대 {q3Brute / (double)n:P2}, 단순 다시 뽑기 평균 시도 {bruteAttempts / (double)n:F2}회");
        }

        [Test]
        public void SampleImpactDirection_BeltPartlyOutsideTheZone_StaysInsideBothTheZoneAndTheCone()
        {
            // 구역 반각 40°, 벨트 반각 25°, 벨트 중심이 구역 가장자리 근처: 원뿔의 일부가 구역 밖 -> 구역 안만 남는다.
            var rng = new System.Random(5);
            Vector3 center = Vector3.up;
            double half = 40.0 * Math.PI / 180.0;
            Vector3 beltCenter = Quaternion.AngleAxis(38f, Vector3.right) * center;   // 구역 가장자리 2° 안쪽
            const float belt = 25f;
            const int n = 20000;

            double maxZone = 0.0, maxBelt = 0.0;
            int clampedCount = 0, outside = 0, cut = 0;
            long attempts = 0;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = DropZoneMath.SampleImpactDirection(center, half, beltCenter, belt, rng, out int a, out bool clamped);
                attempts += a;
                if (clamped) clampedCount++;
                if (!DropZoneMath.Contains(center, half, d)) outside++;
                if (a > 1) cut++;
                maxZone = Math.Max(maxZone, DropZoneMath.AngleRad(center, d));
                maxBelt = Math.Max(maxBelt, DropZoneMath.AngleRad(beltCenter, d));
            }

            Assert.AreEqual(0, outside);
            Assert.AreEqual(0, clampedCount);
            Assert.Greater(cut, n / 10, "원뿔이 구역에 잘려 다시 뽑은 표본이 상당수 있어야 이 시나리오가 의미 있다");
            Assert.LessOrEqual(maxZone, half);
            Assert.LessOrEqual(maxBelt, belt * Math.PI / 180.0 + 1e-6);
            Assert.GreaterOrEqual(maxBelt, belt * Math.PI / 180.0 * 0.95, "구역 안쪽 원뿔 가장자리는 계속 쓰인다");
            Metric.Log($"운석대가 구역에 잘릴 때(구역 반각 40°, 벨트 반각 {belt}°, 벨트 중심은 구역 중심에서 38°): 표본 {n}개, 구역 밖 {outside}개, 다시 뽑은 표본 {cut}개 ({cut / (double)n:P1}), 구역 최대 {maxZone * 180.0 / Math.PI:F4}° (한계 40°), 벨트 중심에서 최대 {maxBelt * 180.0 / Math.PI:F4}° (한계 {belt}°), 평균 시도 {attempts / (double)n:F3}회, 클램프 {clampedCount}개");
        }

        [Test]
        public void SampleImpactDirection_WhenTheRetriesRunOut_ClampsJustInsideTheZoneBoundary()
        {
            // 벨트가 구역에서 멀리 떨어져 있으면 아무리 뽑아도 구역 밖 -> 마지막 표본을 구역 경계 안쪽으로 클램프한다.
            var rng = new System.Random(9);
            Vector3 center = Vector3.up;
            double half = 10.0 * Math.PI / 180.0;
            Vector3 beltCenter = Quaternion.AngleAxis(90f, Vector3.right) * center;
            const int n = 200;

            double minAngle = double.MaxValue, maxAngle = 0.0;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = DropZoneMath.SampleImpactDirection(center, half, beltCenter, 5f, rng, out int a, out bool clamped);
                Assert.IsTrue(clamped);
                Assert.AreEqual(DropZoneMath.MaxResampleAttempts, a);
                Assert.IsTrue(DropZoneMath.Contains(center, half, d), "클램프한 방향은 구역 안");
                double angle = DropZoneMath.AngleRad(center, d);
                minAngle = Math.Min(minAngle, angle);
                maxAngle = Math.Max(maxAngle, angle);
                // 벨트 쪽(구역 중심에서 벨트 중심 방향)으로 클램프된다
                Assert.Less(DropZoneMath.AngleRad(beltCenter, d), DropZoneMath.AngleRad(beltCenter, center), "경계로 옮겨도 벨트 쪽에 있다");
            }
            double inset = half - maxAngle;
            Assert.GreaterOrEqual(minAngle, half - 3.0 * DropZoneMath.ClampInsetRad, "경계 바로 안쪽");
            Assert.Greater(inset, 0.0, "경계 밖으로 나가지 않는다");

            // 정반대(대척점) 입력도 NaN 없이 구역 안으로
            Vector3 anti = DropZoneMath.ClampIntoZone(center, half, -center);
            Assert.IsFalse(float.IsNaN(anti.x) || float.IsNaN(anti.y) || float.IsNaN(anti.z));
            Assert.IsTrue(DropZoneMath.Contains(center, half, anti));
            Assert.AreEqual(half, DropZoneMath.AngleRad(center, anti), 3.0 * DropZoneMath.ClampInsetRad);
            // 이미 안이면 그대로
            Vector3 inside = Quaternion.AngleAxis(3f, Vector3.right) * center;
            Assert.AreEqual(inside, DropZoneMath.ClampIntoZone(center, half, inside));
            Metric.Log($"클램프 대체: 표본 {n}개 모두 {DropZoneMath.MaxResampleAttempts}회 시도 뒤 경계 안쪽으로 이동, 구역 중심에서 {minAngle * 180.0 / Math.PI:F6}°~{maxAngle * 180.0 / Math.PI:F6}° (경계 {half * 180.0 / Math.PI:F6}°), 대척점 입력도 경계 안쪽 {DropZoneMath.AngleRad(center, anti) * 180.0 / Math.PI:F6}°");
        }

        [Test]
        public void SampleImpactDirection_Belt180_IsTheWholeZoneRegardlessOfTheBeltCenter()
        {
            var rng = new System.Random(31);
            Vector3 center = new Vector3(0.7f, 0.1f, -0.7f).normalized;
            double half = 6483.185 / PlanetRadius;
            Vector3 beltCenter = Vector3.right;   // 아무 방향이어도 된다 (반각 180 이면 원뿔이 구 전체)
            const int n = 20000;

            double sumU = 0.0, maxAngle = 0.0;
            int outside = 0, clampedCount = 0;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = DropZoneMath.SampleImpactDirection(center, half, beltCenter, 180f, rng, out _, out bool clamped);
                if (clamped) clampedCount++;
                if (!DropZoneMath.Contains(center, half, d)) outside++;
                double angle = DropZoneMath.AngleRad(center, d);
                maxAngle = Math.Max(maxAngle, angle);
                sumU += (1.0 - Math.Cos(angle)) / (1.0 - Math.Cos(half));
            }
            Assert.AreEqual(0, outside);
            Assert.AreEqual(0, clampedCount);
            Assert.AreEqual(0.5, sumU / n, 0.01);
            Assert.GreaterOrEqual(maxAngle, half * 0.995);
            Metric.Log($"반각 180° 운석대 x 30분 구역(반각 {half * 180.0 / Math.PI:F4}°): 표본 {n}개, 구역 밖 {outside}개, 최대 각도 {maxAngle * 180.0 / Math.PI:F4}° ({maxAngle / half:P3}), 면적 균일 u 평균 {sumU / n:F4} (기대 0.5)");
        }

        // ── 자전 보정 ───────────────────────────────────────────

        [Test]
        public void FallSeconds_IsTheFallDistanceOverTheFallSpeed_ForTheDefaultMeteors()
        {
            MeteorConfig[] ms = MeteorConfig.CreateDefaults();
            float altitude = new WaveConfig().spawnAltitude;
            const float rate = 0.8f;
            double[] expectedSeconds = { (8000.0 - 1.2) / 45.0, (8000.0 - 2.5) / 30.0, (8000.0 - 5.0) / 20.0 };
            string line = "";
            for (int i = 0; i < ms.Length; i++)
            {
                float t = DropZoneMath.FallSeconds(altitude, ms[i].visualRadius, ms[i].fallSpeed);
                Assert.AreEqual(expectedSeconds[i], t, 1e-3, ms[i].label);
                line += $" {ms[i].label} ({altitude}-{ms[i].visualRadius})/{ms[i].fallSpeed} = {t:F4}초 (그동안 행성 {rate * t:F3}° 회전) /";
            }
            Assert.AreEqual(0f, DropZoneMath.FallSeconds(100f, 0f, 0f), "낙하 속도 0 이면 0 (0 나눗셈 없음)");
            Assert.AreEqual(0f, DropZoneMath.FallSeconds(1f, 5f, 20f), "고도가 운석 반경보다 낮으면 0");
            Metric.Log($"운석 낙하 시간 계산값(기본 설정, 자전 {rate}°/초):{line.TrimEnd('/')}");
        }

        [Test]
        public void SpawnDirection_UndoesTheSpinDuringTheFall_AndMatchesTheClosedFormAngle()
        {
            Vector3 axis = (Quaternion.AngleAxis(23.5f, Vector3.forward) * Vector3.up).normalized;
            const double spinNow = 123.456;
            const float rate = 0.8f;
            var rng = new System.Random(3);

            double maxRoundTrip = 0.0, maxFormula = 0.0;
            for (int i = 0; i < 400; i++)
            {
                Vector3 target = SphereMath.RandomUnitVector(rng);
                float fall = 20f + (float)rng.NextDouble() * 400f;
                Vector3 spawn = DropZoneMath.SpawnDirection(target, axis, spinNow, rate, fall);
                Vector3 uncompensated = SphereMath.SpinRotation(axis, spinNow) * target;

                // (1) 낙하가 끝나는 순간의 행성 회전으로 월드 방향을 로컬로 되돌리면 목표다
                Quaternion atImpact = SphereMath.SpinRotation(axis, spinNow + (double)rate * fall);
                Vector3 backInPlanetFrame = Quaternion.Inverse(atImpact) * spawn;
                maxRoundTrip = Math.Max(maxRoundTrip, DropZoneMath.AngleRad(backInPlanetFrame, target));

                // (2) 보정 크기: 목표를 축 둘레로 φ = 자전속도 x 낙하시간 만큼 돌린 것과 안 돌린 것의 각도 = 2 asin(sin(φ/2) sinβ)  (β = 목표와 축의 각)
                double phi = rate * fall * Math.PI / 180.0;
                double beta = DropZoneMath.AngleRad(target, axis);
                double expected = 2.0 * Math.Asin(Math.Sin(phi / 2.0) * Math.Sin(beta));
                maxFormula = Math.Max(maxFormula, Math.Abs(DropZoneMath.AngleRad(spawn, uncompensated) - expected));
            }
            Assert.Less(maxRoundTrip, 2e-6, "왕복 오차(rad)");
            Assert.Less(maxFormula, 2e-6, "닫힌 식과의 차이(rad)");

            // 자전 속도 0 이면 보정 없음
            Vector3 t0 = new Vector3(0.2f, 0.5f, -0.4f).normalized;
            Vector3 same = DropZoneMath.SpawnDirection(t0, axis, spinNow, 0f, 399.75f);
            Assert.AreEqual(0.0, DropZoneMath.AngleRad(same, SphereMath.SpinRotation(axis, spinNow) * t0), 1e-9, "자전 속도 0 -> 보정 없음");
            // 낙하 시간 0 이어도 보정 없음
            Assert.AreEqual(0.0, DropZoneMath.AngleRad(DropZoneMath.SpawnDirection(t0, axis, spinNow, 0.8f, 0f), SphereMath.SpinRotation(axis, spinNow) * t0), 1e-9);
            // 자전축 위의 점은 돌아도 제자리 -> 보정 없음
            Vector3 onAxis = DropZoneMath.SpawnDirection(axis, axis, spinNow, rate, 300f);
            Assert.AreEqual(0.0, DropZoneMath.AngleRad(onAxis, axis), 1e-6);
            Metric.Log($"SpawnDirection(자전 보정): 표본 400개 왕복 오차 최대 {maxRoundTrip:E3} rad, 닫힌 식 2 asin(sin(φ/2) sinβ) 과의 차이 최대 {maxFormula:E3} rad / 자전 속도 0 -> 보정 0, 축 위의 점 -> 보정 0");
        }
    }
}
