using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 전선의 순수 계산 (3차 3단계): 길이 경계(99.9 / 100 / 100.1m, 송전탑끼리 299.9 / 300 / 300.1m), 비용 올림(25 / 26 / 100m), 처짐, 시선-선분 거리, 설정 기본값.
    /// 건물의 전선 고정점은 float transform 이라 6000m 에서 0.5mm 단위로 양자화되므로 정확한 경계는 double 로 여기서 보고, PlayMode 시험은 +-0.1m 여유를 둔다.
    /// </summary>
    public class WireMathTests
    {
        [Test]
        public void Length_IsTheStraightDistanceBetweenTheTwoAnchors()
        {
            Assert.AreEqual(5.0, WireMath.Length(new DVec3(0.0, 0.0, 0.0), new DVec3(3.0, 4.0, 0.0)), 1e-12);
            Assert.AreEqual(0.0, WireMath.Length(new DVec3(7.0, 8.0, 9.0), new DVec3(7.0, 8.0, 9.0)), 1e-12);
            Assert.AreEqual(100.0, WireMath.Length(new DVec3(6000.0, 0.0, 0.0), new DVec3(6000.0, 100.0, 0.0)), 1e-9, "6000m 의 원점에서 멀어도 double 이라 정확하다");
        }

        [Test]
        public void Cost_RoundsUpEachStartedTwentyFiveMeters_AndNeverRoundsAnExactMultiple()
        {
            const double per = 25.0;
            Assert.AreEqual(0, WireMath.Cost(0.0, per), "길이 0 = 0");
            Assert.AreEqual(1, WireMath.Cost(0.001, per), "조금이라도 있으면 1");
            Assert.AreEqual(1, WireMath.Cost(24.9, per));
            Assert.AreEqual(1, WireMath.Cost(25.0, per), "25m 는 정확히 1 (올림하지 않는다)");
            Assert.AreEqual(2, WireMath.Cost(25.0001, per), "25.0001m 는 2");
            Assert.AreEqual(2, WireMath.Cost(26.0, per), "26m 는 2");
            Assert.AreEqual(2, WireMath.Cost(50.0, per));
            Assert.AreEqual(3, WireMath.Cost(50.01, per));
            Assert.AreEqual(4, WireMath.Cost(99.9, per), "99.9m 는 4");
            Assert.AreEqual(4, WireMath.Cost(100.0, per), "100m 는 4");
            Assert.AreEqual(5, WireMath.Cost(100.1, per), "100.1m 는 5 (최대 길이를 넘어 어차피 거부된다)");
            Assert.AreEqual(12, WireMath.Cost(299.9, per));
            Assert.AreEqual(12, WireMath.Cost(300.0, per), "송전탑끼리 300m 는 12");
            Assert.AreEqual(1, WireMath.Cost(10.0, 10.0), "길이당 비용을 바꾸면 따라간다: 10m 마다 1");
            Assert.AreEqual(2, WireMath.Cost(10.5, 10.0));
            Assert.AreEqual(0, WireMath.Cost(-5.0, per), "음수 = 0");
            Assert.AreEqual(0, WireMath.Cost(double.NaN, per), "NaN = 0");
            Assert.AreEqual(0, WireMath.Cost(50.0, 0.0), "길이당 비용이 0 이하면 0 (0 으로 나누지 않는다)");
            Assert.AreEqual(int.MaxValue, WireMath.Cost(1e300, per), "넘치면 int.MaxValue");
            Metric.Log("전선 비용 올림: 24.9 / 25 -> 1, 25.0001 / 26 / 50 -> 2, 99.9 / 100 -> 4, 299.9 / 300 -> 12 (25m 마다 1)");
        }

        [Test]
        public void MaxLength_IsThreeHundredOnlyWhenBothEndsArePylons()
        {
            Assert.AreEqual(300.0, WireMath.MaxLength(true, 100.0, 300.0));
            Assert.AreEqual(100.0, WireMath.MaxLength(false, 100.0, 300.0), "송전탑 - 건물 · 기둥은 100m");
        }

        [Test]
        public void Within_IncludesTheBoundary()
        {
            Assert.IsTrue(WireMath.Within(99.9, 100.0));
            Assert.IsTrue(WireMath.Within(100.0, 100.0), "100m 는 된다 (경계 포함)");
            Assert.IsFalse(WireMath.Within(100.1, 100.0), "100.1m 는 안 된다");
            Assert.IsFalse(WireMath.Within(100.0000001, 100.0));
            Assert.IsTrue(WireMath.Within(299.9, 300.0));
            Assert.IsTrue(WireMath.Within(300.0, 300.0), "송전탑끼리 300m 는 된다");
            Assert.IsFalse(WireMath.Within(300.1, 300.0));
            Metric.Log("전선 길이 경계 (<= 포함): 99.9 / 100 통과 / 100.1 거부, 송전탑끼리 299.9 / 300 통과 / 300.1 거부");
        }

        [Test]
        public void Sag_IsLengthTimesRatio_ClampedByTheLowAnchorHeightMinusClearance_AndNeverNegative()
        {
            Assert.AreEqual(3.0, WireMath.Sag(100.0, 12.0, 0.03, 0.3), 1e-12, "높은 고정점(송전탑 12m): 길이 x 3%");
            Assert.AreEqual(1.46, WireMath.Sag(100.0, 1.76, 0.03, 0.3), 1e-12, "낮은 고정점 1.76m 는 지표 위 0.3m 를 남기고 1.46m 까지");
            Assert.AreEqual(0.3, WireMath.Sag(10.0, 2.0, 0.03, 0.3), 1e-12, "짧은 전선은 3% 만큼만");
            Assert.AreEqual(0.0, WireMath.Sag(100.0, 0.2, 0.03, 0.3), "고정점이 지상 여유보다 낮으면 처지지 않는다 (음수 아님)");
            Assert.AreEqual(0.0, WireMath.Sag(0.0, 2.0, 0.03, 0.3));
        }

        [Test]
        public void SagAt_IsZeroAtTheEnds_AndTheFullSagInTheMiddle_AndSymmetric()
        {
            Assert.AreEqual(0.0, WireMath.SagAt(2.0, 0.0), 1e-12, "끝점은 고정점 그대로");
            Assert.AreEqual(0.0, WireMath.SagAt(2.0, 1.0), 1e-12);
            Assert.AreEqual(2.0, WireMath.SagAt(2.0, 0.5), 1e-12, "가운데는 처짐 전부");
            Assert.AreEqual(WireMath.SagAt(2.0, 0.2), WireMath.SagAt(2.0, 0.8), 1e-12, "좌우 대칭");
            Assert.AreEqual(1.5, WireMath.SagAt(2.0, 0.25), 1e-12, "4t(1-t) = 0.75");
        }

        [Test]
        public void TheDefaults_AreTheSpecValues()
        {
            var wire = new WireConfig();
            Assert.AreEqual(100f, wire.maxLength);
            Assert.AreEqual(300f, wire.pylonMaxLength);
            Assert.AreEqual(25f, wire.metersPerCost);
            Assert.AreEqual(1, wire.buildingCapacity, "일반 건물(송수신기 포함) 전선 1개");
            Assert.AreEqual(4, wire.pylonCapacity);
            Assert.AreEqual(4, wire.poleCapacityMk1);
            Assert.AreEqual(7, wire.poleCapacityMk2);
            Assert.AreEqual(10, wire.poleCapacityMk3);
            Assert.AreEqual(4, WirePole.CapacityOf(1, wire));
            Assert.AreEqual(7, WirePole.CapacityOf(2, wire));
            Assert.AreEqual(10, WirePole.CapacityOf(3, wire));

            var build = new BuildConfig();
            Assert.Less(build.wirePoleMk1Cost, build.wirePoleMk2Cost, "Mk1 < Mk2");
            Assert.Less(build.wirePoleMk2Cost, build.wirePoleMk3Cost, "Mk2 < Mk3");
            Assert.Greater(build.wirePoleMk1Cost, 0);
            Assert.AreEqual(0.5f, build.footprint.wirePole);
            Assert.AreEqual(0.5f, build.footprint.RadiusOf(BuildingKind.WirePoleMk1));
            Assert.AreEqual(0.5f, build.footprint.RadiusOf(BuildingKind.WirePoleMk2));
            Assert.AreEqual(0.5f, build.footprint.RadiusOf(BuildingKind.WirePoleMk3));
            Assert.Less(wire.groundClearance, 1.75f, "처짐이 남기는 지상 여유는 고정점 높이(약 1.76m)보다 작아야 처진다");
            Assert.Greater(wire.pickRadius, 0f);
            Assert.GreaterOrEqual(wire.aimRange, build.buildRange, "전선 도구 조준 거리는 건설 거리 이상");
        }

        [Test]
        public void ThePoleKinds_FollowTheirTier()
        {
            Assert.AreEqual(BuildingKind.WirePoleMk1, WirePole.KindOfTier(1));
            Assert.AreEqual(BuildingKind.WirePoleMk2, WirePole.KindOfTier(2));
            Assert.AreEqual(BuildingKind.WirePoleMk3, WirePole.KindOfTier(3));
            Assert.AreEqual(BuildingKind.WirePoleMk1, WirePole.KindOfTier(0), "범위 밖은 Mk1");
            Assert.IsTrue(WirePole.IsPoleKind(BuildingKind.WirePoleMk3));
            Assert.IsFalse(WirePole.IsPoleKind(BuildingKind.Pylon));
            Assert.AreEqual(10, (int)BuildingKind.WirePoleMk1, "번호는 뒤에 추가한다: 기존 10종 다음");
            Assert.AreEqual(12, (int)BuildingKind.WirePoleMk3);
            Assert.AreEqual(12, (int)BuildTool.WirePoleMk1, "BuildTool 은 Receiver(11) 다음");
            Assert.AreEqual(14, (int)BuildTool.WirePoleMk3);
        }

        // ── 시선 - 선분 거리 (우클릭 철거 선택) ──────────────────

        [Test]
        public void AParallelWire_UsesTheNearestForwardPoint_RegardlessOfEndpointOrder()
        {
            var ray = new Ray(Vector3.zero, Vector3.forward);
            var near = new Vector3(0.5f, 0f, 25f);
            var far = new Vector3(0.5f, 0f, 35f);
            float forward = WireCurve.RaySegmentDistance(ray, near, far, out float forwardAlong);
            float reverse = WireCurve.RaySegmentDistance(ray, far, near, out float reverseAlong);
            Assert.AreEqual(0.5f, forward, 1e-4f);
            Assert.AreEqual(forward, reverse, 1e-4f);
            Assert.AreEqual(25f, forwardAlong, 1e-4f);
            Assert.AreEqual(forwardAlong, reverseAlong, 1e-4f, "30m 사거리 안 전선은 끝점 저장 순서와 무관하게 선택된다");

            var behind = new Vector3(0.5f, 0f, -5f);
            float crossing = WireCurve.RaySegmentDistance(ray, far, behind, out float crossingAlong);
            Assert.AreEqual(0.5f, crossing, 1e-4f);
            Assert.AreEqual(0f, crossingAlong, 1e-4f, "광선 원점을 가로지르는 평행 선분은 원점에서 선택된다");
        }

        [Test]
        public void RaySegmentDistance_FindsTheClosestApproachBetweenTheLookRayAndAWireSegment()
        {
            var ray = new Ray(Vector3.zero, Vector3.forward);

            // 광선 옆을 지나는 세로 선분 (x = 1, z = 5): 거리 1, 광선을 따라 5m
            float d = WireCurve.RaySegmentDistance(ray, new Vector3(1f, -2f, 5f), new Vector3(1f, 2f, 5f), out float along);
            Assert.AreEqual(1f, d, 1e-4f);
            Assert.AreEqual(5f, along, 1e-4f);

            // 광선과 교차하는 선분: 거리 0
            d = WireCurve.RaySegmentDistance(ray, new Vector3(-1f, 0f, 3f), new Vector3(1f, 0f, 3f), out along);
            Assert.AreEqual(0f, d, 1e-4f);
            Assert.AreEqual(3f, along, 1e-4f);

            // 광선과 나란한 선분 (분모 0): 어디서든 0.5
            d = WireCurve.RaySegmentDistance(ray, new Vector3(0.5f, 0f, 2f), new Vector3(0.5f, 0f, 8f), out along);
            Assert.AreEqual(0.5f, d, 1e-4f);

            // 광선 뒤에 있는 선분: 광선의 시작점에서 선분까지 (광선은 앞쪽만 본다)
            d = WireCurve.RaySegmentDistance(ray, new Vector3(0f, 1f, -5f), new Vector3(0f, -1f, -5f), out along);
            Assert.AreEqual(5f, d, 1e-4f, "뒤쪽 선분은 시작점에서 5m");
            Assert.AreEqual(0f, along, 1e-4f, "광선을 따라 간 거리는 0 (뒤쪽이라 시작점)");

            // 선분 끝 너머: 선분 끝점이 가장 가깝다 (s 를 0~1 로 자른다)
            d = WireCurve.RaySegmentDistance(ray, new Vector3(1f, 0f, 5f), new Vector3(1f, 0f, 9f), out along);
            Assert.AreEqual(1f, d, 1e-4f, "선분이 광선과 나란히 놓인 구간");
            d = WireCurve.RaySegmentDistance(ray, new Vector3(3f, 0f, 5f), new Vector3(6f, 0f, 5f), out along);
            Assert.AreEqual(3f, d, 1e-4f, "광선에서 먼 쪽으로 뻗은 선분: 가까운 끝점(3, 0, 5)까지");
            Assert.AreEqual(5f, along, 1e-4f);
        }
    }
}
