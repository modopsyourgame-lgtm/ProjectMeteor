using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 전선 표시 (3차 3단계, <see cref="WireView"/>): 전선마다 선 하나(풀링 - 전선 구조가 바뀌어도 선 오브젝트를 파괴하고 다시 만들지 않는다) · 선 개수 · 끝점 = 건물 전선 고정점 ·
    /// 처진 곡선(고정점보다 낮고 지표 + 여유 위) · 천체의 자식 로컬 좌표(자전 · 공전을 따라간다) · 미리보기 선의 청록(유효) / 빨강(무효) 재질.
    /// 전선은 표시 시험이므로 규칙 없는 <see cref="PowerNetwork.Connect"/> 로 잇는다 (규칙은 WireServicePlayTests / WireToolPlayTests).
    /// </summary>
    public class WireViewPlayTests
    {
        TestWorld world;

        PowerNetwork Power => world.Gm.Power;
        WireView View => world.Gm.Wires;
        WireConfig Cfg => world.Config.wire;

        [SetUp]
        public void SetUp()
        {
            world = TestWorld.Create(asteroids: true);
            world.Planet.RotationSpeedDeg = 0f;
        }

        [TearDown]
        public void TearDown() => world.Dispose();

        static readonly Vector3 Origin = TestWorld.Dir(30f, 20f);

        /// <summary>Origin 에서 지표를 따라 meters 만큼 앞(월드 +Z 쪽)으로 간 곳에 포탑을 세운다 (점유 검사 없이 바로)</summary>
        Building TurretAt(float meters, float sideMeters = 0f)
        {
            Vector3 dir = world.Offset(Origin, meters, Vector3.forward);
            if (sideMeters != 0f) dir = world.Offset(dir, sideMeters, Vector3.right);
            return world.SpawnBuilding(BuildingKind.Turret, dir);
        }

        static Vector3 WorldPoint(LineRenderer lr, int index)
        {
            Vector3 p = lr.GetPosition(index);
            return lr.useWorldSpace ? p : lr.transform.TransformPoint(p);
        }

        // ── 풀링 · 선 개수 ──────────────────────────────────────

        [Test]
        public void OneLineIsDrawnPerLink_AndTheLinesArePooled_NotDestroyedAndRecreated()
        {
            Building a = TurretAt(0f), b = TurretAt(60f), c = TurretAt(0f, 40f), d = TurretAt(60f, 40f);
            Assert.AreEqual(0, View.LineCount);
            Assert.AreEqual(0, View.PoolSize);
            int rebuilds = View.RebuildCount;

            Assert.IsTrue(Power.Connect(a, b));
            Assert.AreEqual(1, View.LineCount, "전선 하나 = 선 하나");
            Assert.AreEqual(1, View.PoolSize);
            Assert.AreEqual(rebuilds + 1, View.RebuildCount, "전선 구조가 바뀐 한 번만 다시 놓는다");
            LineRenderer first = View.LineAt(0);
            Assert.IsTrue(first.gameObject.activeSelf);
            Assert.AreSame(world.Catalog.wireMaterial, first.sharedMaterial, "전선은 청록 재질");
            Assert.AreEqual(world.Config.fx.wireWidth, first.widthMultiplier, 1e-6f);

            Assert.IsTrue(Power.Connect(c, d));
            Assert.AreEqual(2, View.LineCount);
            LineRenderer second = View.LineAt(1);
            Assert.AreNotSame(first, second);
            Assert.AreSame(first, View.LineAt(0), "먼저 만든 선은 그대로다 (모두 다시 만들지 않는다)");

            // 하나를 끊으면 선은 꺼져 풀에 남고, 남은 전선이 앞 선을 다시 쓴다 (파괴하지 않는다)
            Assert.IsTrue(Power.Disconnect(a, b));
            Assert.AreEqual(1, View.LineCount);
            Assert.AreEqual(2, View.PoolSize, "풀은 줄지 않는다");
            Assert.AreSame(first, View.LineAt(0), "남은 전선(c-d)이 첫 선을 재사용한다");
            Assert.IsTrue(second != null, "남는 선은 파괴되지 않았다");
            Assert.IsFalse(second.gameObject.activeSelf, "남는 선은 꺼 둔다");
            Assert.Throws<ArgumentOutOfRangeException>(() => View.LineAt(1), "보이는 선은 한 개뿐이다");

            // 다시 이으면 꺼 둔 선을 쓴다 (새 오브젝트를 만들지 않는다)
            Assert.IsTrue(Power.Connect(a, b));
            Assert.AreEqual(2, View.LineCount);
            Assert.AreEqual(2, View.PoolSize, "풀 재사용");
            Assert.AreSame(second, View.LineAt(1));
            Assert.IsTrue(second.gameObject.activeSelf);

            // 건물이 부서지면 붙은 전선과 선도 사라진다
            int before = View.RebuildCount;
            a.Break();
            Assert.AreEqual(1, View.LineCount, "건물 파괴: 그 전선의 선이 꺼진다");
            Assert.AreEqual(2, View.PoolSize);
            Assert.AreEqual(before + 1, View.RebuildCount);
            Metric.Log($"전선 선 풀링: 전선 0 -> 1 -> 2 -> 끊기 1 -> 다시 잇기 2 -> 건물 파괴 1, 풀 크기 {View.PoolSize} 유지(남는 선은 꺼 두고 다시 쓴다), 다시 놓기 {View.RebuildCount - rebuilds}회 (전선 구조가 바뀔 때마다 1회)");
        }

        [Test]
        public void TheLines_AreChildrenOfTheirBody_InLocalSpace_AndFollowThePlanetRotationWithoutARebuild()
        {
            Building a = TurretAt(0f), b = TurretAt(60f);
            Assert.IsTrue(Power.Connect(a, b));
            LineRenderer lr = View.LineAt(0);
            Assert.AreSame(world.Planet.transform, lr.transform.parent, "행성 건물 사이의 전선은 행성의 자식");
            Assert.IsFalse(lr.useWorldSpace, "천체 로컬 좌표");
            Assert.Greater(lr.positionCount, 3, "지표를 따라 휘는 호");

            var localBefore = new Vector3[lr.positionCount];
            lr.GetPositions(localBefore);
            Vector3 worldBefore = WorldPoint(lr, 0);
            int rebuilds = View.RebuildCount;

            world.Planet.Rotate(30f);

            Assert.AreEqual(rebuilds, View.RebuildCount, "자전은 전선 구조를 바꾸지 않는다: 다시 놓지 않는다");
            var localAfter = new Vector3[lr.positionCount];
            lr.GetPositions(localAfter);
            float worstLocal = 0f;
            for (int i = 0; i < localAfter.Length; i++) worstLocal = Mathf.Max(worstLocal, Vector3.Distance(localBefore[i], localAfter[i]));
            float moved = Vector3.Distance(worldBefore, WorldPoint(lr, 0));
            float endA = Vector3.Distance(WorldPoint(lr, 0), a.WireAnchorPosition);
            float endB = Vector3.Distance(WorldPoint(lr, lr.positionCount - 1), b.WireAnchorPosition);
            Assert.Greater(moved, 100f, "행성이 30도 도는 동안 지표의 점은 수백 m 움직인다");
            Assert.AreEqual(0f, worstLocal, 1e-6f, "로컬 좌표는 그대로");
            Assert.Less(endA, 5e-3f, "행성이 돌아도 끝점은 건물 전선 고정점 그대로");
            Assert.Less(endB, 5e-3f);
            Metric.Log($"전선과 행성 자전: 30° 자전 뒤 선 끝이 월드에서 {moved:F1}m 움직였고 건물 전선 고정점과 {Mathf.Max(endA, endB):F5}m 차이, 로컬 좌표 변화 {worstLocal:F6}m, 다시 놓기 0회");
        }

        [Test]
        public void ALineOnAnAsteroid_IsAChildOfIt_AndFollowsItsOrbitWithoutARebuild()
        {
            Asteroid l1 = world.AsteroidNamed("L1");
            world.SetSky(0.0);
            Building a = world.SpawnBuildingLocal(l1, BuildingKind.Turret, Vector3.up);
            Building b = world.SpawnBuildingLocal(l1, BuildingKind.Turret, Quaternion.AngleAxis(40f / l1.Radius * Mathf.Rad2Deg, Vector3.right) * Vector3.up);
            Assert.IsTrue(Power.Connect(a, b));
            LineRenderer lr = View.LineAt(0);
            Assert.AreSame(l1.transform, lr.transform.parent, "소행성 위 전선은 그 소행성의 자식");
            Assert.IsFalse(lr.useWorldSpace);
            int rebuilds = View.RebuildCount;
            Vector3 anchorStart = a.WireAnchorPosition;

            float worst = 0f;
            for (int f = 0; f < 120; f++)
            {
                world.StepSky(1f / 60f);
                worst = Mathf.Max(worst,
                    Vector3.Distance(WorldPoint(lr, 0), a.WireAnchorPosition),
                    Vector3.Distance(WorldPoint(lr, lr.positionCount - 1), b.WireAnchorPosition));
            }
            float travel = Vector3.Distance(anchorStart, a.WireAnchorPosition);
            Assert.Greater(travel, 10f, "소행성이 2초 동안 월드에서 움직인 거리");
            Assert.Less(worst, 5e-3f, "2초 내내 선 끝이 건물 전선 고정점과 5mm 이내 (월드 float 한 칸 1mm)");
            Assert.AreEqual(rebuilds, View.RebuildCount, "소행성이 움직여도 다시 놓지 않는다");
            Assert.AreSame(lr, View.LineAt(0));
            Metric.Log($"소행성 L1 위 전선: 2초(120프레임) 동안 소행성과 함께 {travel:F1}m 움직이며 선 끝과 건물 전선 고정점 거리 최대 {worst:E2}m, 다시 놓기 0회");
        }

        // ── 처진 곡선 ───────────────────────────────────────────

        void CheckSaggingLine(CelestialBody body, Building a, Building b, string label)
        {
            Assert.IsTrue(Power.Connect(a, b), label);
            LineRenderer lr = View.LineAt(View.LineCount - 1);
            int n = lr.positionCount;
            Assert.Greater(n, 3, label + ": 여러 점으로 이루어진 곡선");

            Vector3 start = WorldPoint(lr, 0), end = WorldPoint(lr, n - 1);
            bool forward = Vector3.Distance(start, a.WireAnchorPosition) < Vector3.Distance(start, b.WireAnchorPosition);
            Assert.Less(Vector3.Distance(start, forward ? a.WireAnchorPosition : b.WireAnchorPosition), 5e-3f, label + ": 시작점 = 건물 전선 고정점");
            Assert.Less(Vector3.Distance(end, forward ? b.WireAnchorPosition : a.WireAnchorPosition), 5e-3f, label + ": 끝점 = 건물 전선 고정점");

            float ra = (a.WireAnchorPosition - body.Center).magnitude, rb = (b.WireAnchorPosition - body.Center).magnitude;
            float lowAnchor = Mathf.Min(ra, rb), highAnchor = Mathf.Max(ra, rb);
            float sag = new WireCurve(body, a.WireAnchorPosition, b.WireAnchorPosition, false, Cfg, world.Config.fx.wireSegmentLength).Sag;
            float lowest = float.MaxValue, highest = 0f;
            for (int i = 0; i < n; i++)
            {
                float r = (WorldPoint(lr, i) - body.Center).magnitude;
                lowest = Mathf.Min(lowest, r);
                highest = Mathf.Max(highest, r);
            }
            Assert.Greater(sag, 0.5f, label + ": 구성 - 처짐이 눈에 보일 만큼 크다");
            Assert.LessOrEqual(highest, highAnchor + 0.01f, label + ": 어느 점도 고정점보다 높지 않다");
            Assert.GreaterOrEqual(lowest, lowAnchor - sag - 0.01f, label + ": 처짐보다 더 내려가지 않는다");
            Assert.Less(lowest, lowAnchor - sag * 0.5f, label + ": 가운데가 고정점보다 낮다 (늘어진 전선)");
            Assert.GreaterOrEqual(lowest - body.Radius, Cfg.groundClearance - 0.02f, label + ": 지표 위 " + Cfg.groundClearance + "m 이상 (최저 " + (lowest - body.Radius).ToString("F2") + "m)");
            Metric.Log($"처진 전선 ({label}): 점 {n}개, 고정점 높이 {lowAnchor - body.Radius:F2}m, 처짐 {sag:F2}m, 곡선 최저 지표 위 {lowest - body.Radius:F2}m (지상 여유 {Cfg.groundClearance}m)");
        }

        [Test]
        public void TheCurve_EndsAtTheAnchors_HangsBelowThem_AndStaysAboveTheGround_OnThePlanet()
        {
            CheckSaggingLine(world.Planet, TurretAt(0f), TurretAt(90f), "행성 90m");
        }

        [Test]
        public void TheCurve_FollowsTheSurface_OnASmallAsteroid_WhereAStraightLineWouldDigIn()
        {
            // 반지름 150m 소행성에서 90m 직선(현)은 표면 아래로 약 5m 파고든다: 곡선은 지표를 따라 휘고 처짐은 고정점 높이 - 지상 여유로 막힌다
            Asteroid l1 = world.AsteroidNamed("L1");
            world.SetSky(0.0);
            Building a = world.SpawnBuildingLocal(l1, BuildingKind.Turret, Vector3.up);
            Building b = world.SpawnBuildingLocal(l1, BuildingKind.Turret, Quaternion.AngleAxis(90f / l1.Radius * Mathf.Rad2Deg, Vector3.right) * Vector3.up);
            float chord = Vector3.Distance(a.WireAnchorPosition, b.WireAnchorPosition);
            float chordMidRadius = ((a.WireAnchorPosition + b.WireAnchorPosition) * 0.5f - l1.Center).magnitude;
            Assert.Less(chordMidRadius, l1.Radius, "구성: 직선의 가운데는 소행성 표면 아래 (직선 " + chord.ToString("F1") + "m)");
            CheckSaggingLine(l1, a, b, "소행성 L1 90m");
        }

        // ── 미리보기 선: 청록 / 빨강 ────────────────────────────

        [Test]
        public void ThePreviewLine_IsTealWhenValid_RedWhenInvalid_AndItSwapsTheSharedMaterial()
        {
            PrefabCatalog catalog = world.Catalog;
            Assert.IsNotNull(catalog.wireInvalidMaterial, "빨강 전선 재질이 카탈로그에 있다 (build 모드로 에셋을 다시 만든다)");
            Assert.AreNotSame(catalog.wireMaterial, catalog.wireInvalidMaterial);
            Color teal = catalog.wireMaterial.GetColor("_EmissionColor"), red = catalog.wireInvalidMaterial.GetColor("_EmissionColor");
            Assert.Greater(teal.b, teal.r + 0.5f, "유효 = 청록 계열 (파랑 · 초록 우세)");
            Assert.Greater(teal.g, teal.r + 0.5f);
            Assert.Greater(red.r, red.g + 0.8f, "무효 = 빨강 계열");
            Assert.Greater(red.r, red.b + 0.8f);
            Assert.LessOrEqual(red.maxColorComponent, 1.8f + 1e-3f, "발광 피크 1.8 이하 (톤맵이 없다)");

            Building a = TurretAt(0f), b = TurretAt(40f);
            Assert.IsNull(View.PreviewLine, "아직 한 번도 보이지 않았다");
            View.ShowPreview(a.WireAnchorPosition, b.WireAnchorPosition, true);
            LineRenderer preview = View.PreviewLine;
            Assert.IsNotNull(preview);
            Assert.IsTrue(preview.gameObject.activeSelf);
            Assert.IsTrue(preview.useWorldSpace, "미리보기 선은 월드 좌표");
            Assert.AreSame(View.transform, preview.transform.parent);
            Assert.AreSame(catalog.wireMaterial, preview.sharedMaterial, "유효: 청록 전선 재질");
            Assert.IsTrue(View.PreviewIsValid);

            View.ShowPreview(a.WireAnchorPosition, b.WireAnchorPosition, false);
            Assert.AreSame(preview, View.PreviewLine, "같은 선 객체를 재사용한다");
            Assert.AreSame(catalog.wireInvalidMaterial, preview.sharedMaterial, "무효: 빨강 재질");
            Assert.IsFalse(View.PreviewIsValid);

            View.ShowPreview(a.WireAnchorPosition, b.WireAnchorPosition);
            Assert.AreSame(catalog.wireMaterial, preview.sharedMaterial, "다시 유효하면 청록으로 돌아온다 (인자를 생략하면 유효)");
            Assert.IsTrue(View.PreviewIsValid);

            // 미리보기도 처진 곡선이고 끝점은 두 점 그대로다 (월드 좌표)
            Assert.Greater(preview.positionCount, 3);
            Assert.Less(Vector3.Distance(preview.GetPosition(0), a.WireAnchorPosition), 1e-3f);
            Assert.Less(Vector3.Distance(preview.GetPosition(preview.positionCount - 1), b.WireAnchorPosition), 1e-3f);
            float lowest = float.MaxValue;
            for (int i = 0; i < preview.positionCount; i++) lowest = Mathf.Min(lowest, (preview.GetPosition(i) - world.Planet.Center).magnitude);
            float lowAnchor = Mathf.Min((a.WireAnchorPosition - world.Planet.Center).magnitude, (b.WireAnchorPosition - world.Planet.Center).magnitude);
            Assert.Less(lowest, lowAnchor - 0.3f, "미리보기도 가운데가 처진다");

            View.HidePreview();
            Assert.IsFalse(preview.gameObject.activeSelf);
            Assert.AreEqual(0, View.LineCount, "미리보기 선은 전선 개수에 들어가지 않는다");
            Metric.Log($"전선 미리보기 재질: 유효 {catalog.wireMaterial.name} (발광 {teal}) / 무효 {catalog.wireInvalidMaterial.name} (발광 {red}), 같은 선 객체의 sharedMaterial 만 바꾼다, 미리보기도 처진 곡선 (가운데 {lowAnchor - lowest:F2}m 낮음)");
        }
    }
}
