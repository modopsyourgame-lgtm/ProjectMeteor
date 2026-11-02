using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 레이더 건설 연동 (2차 5단계): 건설 메뉴 7번 키 / 비용 / 간격 / 프리팹 분리와 색 · 형태 구분 / 미리보기 / 조준 가능 / 낙하 지점 표시 프리팹.
    /// 휠 순환(8칸)은 <see cref="DefenseBuildPlayTests"/> 가 본다.
    /// </summary>
    public class RadarBuildPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create();

        [TearDown]
        public void TearDown() => world.Dispose();

        [UnityTest]
        public IEnumerator Keyboard_B_Then_7_SelectsTheRadarTool_AndAClickBuildsIt()
        {
            var input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();
            TestWorld.Fund(world.Gm.Wallet, 500, 500);
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var build = player.GetComponent<BuildController>();

            input.Look = new Vector2(0f, -450f); // 시점 45도 아래
            yield return null;
            input.Look = Vector2.zero;
            yield return null;

            input.BuildMenuPressed = true;
            yield return null;
            input.BuildMenuPressed = false;
            Assert.IsTrue(build.MenuOpen);

            player.PlaceOnSurface(TestWorld.Dir(60f, 70f));
            yield return null;

            input.NumberPressed = 7;
            yield return null;
            input.NumberPressed = 0;
            Assert.AreEqual(BuildTool.Radar, build.Tool, "숫자 키 7");
            Assert.IsTrue(build.BlocksFire, "도구를 든 동안 좌클릭은 사격이 아니다");
            Assert.IsTrue(build.LastPlacement.IsValid, build.LastPlacement.Result.ToString());
            Assert.IsTrue(build.Preview.IsVisible, "유령이 보인다");
            Assert.AreSame(world.Catalog.previewValidMaterial, build.Preview.CurrentMaterial, "미리보기: 초록");

            int wallet = world.Gm.Wallet.Amount;
            ResourceCost balanceBeforeBuild = world.Gm.Wallet.Balance;
            int count = Building.All.Count;
            input.FirePressed = true;
            yield return null;
            input.FirePressed = false;
            Assert.AreEqual(count + 1, Building.All.Count, "좌클릭: 설치");
            Building placed = Building.All[Building.All.Count - 1];
            Assert.AreEqual(BuildingKind.Radar, placed.Kind);
            Assert.IsInstanceOf<Radar>(placed);
            Assert.AreEqual(wallet - world.Config.build.radarCost, world.Gm.Wallet.Amount, "비용 지불");
            Assert.AreEqual(balanceBeforeBuild - world.Gm.Buildings.CostOf(BuildingKind.Radar), world.Gm.Wallet.Balance, "나무·광석 각각 비용 지불");
            Assert.AreSame(world.Planet, placed.Body, "행성의 자식으로 세워진다");
            Assert.AreEqual(0, player.GetComponent<PistolWeapon>().ShotsFired, "설치 클릭으로 총이 나가면 안 된다");
            Assert.AreEqual(1, Radar.Radars.Count);

            // 새 레이더는 전력이 없으면 기여 0, 추출기를 이으면 +1000
            var radar = (Radar)placed;
            Assert.IsTrue(radar.TryGetPlanetDirection(world.Planet, out Vector3 here));
            Assert.AreEqual(0f, radar.Efficiency);
            Assert.AreEqual(500.0, world.Gm.Detection.DetectionAltitudeAt(here), 1e-6, "전력 없는 레이더: 기여 없음");
            Extractor power = world.SpawnExtractor(world.Offset(here, 30f, Vector3.right), 2, 1);
            world.Gm.Power.Connect(power, radar);
            Assert.AreEqual(1500.0, world.Gm.Detection.DetectionAltitudeAt(here), 1e-6, "전력을 이으면 +1000");

            input.CancelPressed = true; // 우클릭: 도구 취소
            yield return null;
            input.CancelPressed = false;
            Assert.AreEqual(BuildTool.None, build.Tool);
            Metric.Log($"건설 메뉴 7: 레이더 비용 {world.Config.build.radarCost} (자원 1150 시작 -> {world.Gm.Wallet.Amount}), 번호 키 7 -> 유령 초록 -> 좌클릭 설치 -> 우클릭 취소, 설치 직후(전력 없음) 탐지 고도 500m -> 추출기 2단 Lv.1 연결 1500m");
        }

        [Test]
        public void TheRadarIsRefusedBelowTheMinimumSpacing_AndWithoutEnoughResources()
        {
            BuildingService svc = world.Gm.Buildings;
            Vector3 dir = TestWorld.Dir(10f, 10f);
            TestWorld.Fund(world.Gm.Wallet, 5000, 5000);
            Placement ok = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.Radar);
            Assert.AreEqual(PlaceResult.Ok, ok.Result);
            int cost = svc.CostOf(BuildingKind.Radar).Total;
            Assert.AreEqual(world.Config.build.radarCost, cost);

            world.LeaveShort(svc.CostOf(BuildingKind.Radar)); // 광석만 정확히 1 부족하게
            Placement poor = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.Radar);
            Assert.AreEqual(PlaceResult.NotEnoughResources, poor.Result);
            Assert.IsNull(svc.Place(BuildingKind.Radar, poor));
            TestWorld.Fund(world.Gm.Wallet, 0, 1);
            Building placed = svc.Place(BuildingKind.Radar, svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.Radar));
            Assert.IsNotNull(placed);
            Assert.AreEqual(0, world.Gm.Wallet.Amount, "정확히 비용만큼 지불");

            TestWorld.Fund(world.Gm.Wallet, 5000, 5000);
            // 에셋 연결 3단계: 전역 최소 간격 8m -> 같은 종류 둘의 점유 반경 합 + 여백
            float min = svc.FootprintOf(BuildingKind.Radar) * 2f + world.Config.build.footprint.gap;
            Placement tooClose = svc.EvaluateAt(world.SurfacePoint(world.Offset(dir, min - 1f, Vector3.forward)), Vector3.forward, null, BuildingKind.Radar);
            Assert.AreEqual(PlaceResult.TooClose, tooClose.Result, "점유 반경의 합 + 여백 " + min + "m 미만");
            Placement far = svc.EvaluateAt(world.SurfacePoint(world.Offset(dir, min + 1f, Vector3.forward)), Vector3.forward, null, BuildingKind.Radar);
            Assert.AreEqual(PlaceResult.Ok, far.Result);
        }

        [Test]
        public void TheRadarPrefab_IsSeparate_AimableAndMadeOfTheArtModel()
        {
            PrefabCatalog catalog = world.Catalog;
            GameObject radar = catalog.radarPrefab;
            Assert.IsNotNull(radar, "카탈로그에 레이더 프리팹");
            Assert.IsNotNull(radar.GetComponent<Radar>());
            Assert.AreSame(radar, world.Gm.Buildings.PrefabOf(BuildingKind.Radar));

            // 에셋 연결 2단계: 임시 도형 → 레이더 모델. 발광색 구분은 모델 구성(렌더러 · 삼각형 수 · 콜라이더 크기) 구분으로 바뀌었다.
            string shapeRadar = ModelPrefabChecks.AssertModelBuilding(radar, BuildingKind.Radar, ModelPrefabChecks.OthersOf(catalog, radar));

            // 낙하 지점 표시 프리팹은 임시 도형 그대로: 발광 피크 1.8 이하
            ModelPrefabChecks.AssertEmissionPeakAtMost(catalog.impactMarkerPrefab, 1.8f);

            // 구조: 루트 > Visual(회전 0) > 레이더 모델. 건물 옆 자동 전선 기둥은 없다 (3차 3단계: 전선 고정점은 모델의 전원 단자 Socket_Power). 접시(Radar_Dish)는 모델 안의 노드로 4단계가 돌린다.
            Transform visual = radar.transform.Find("Visual");
            Assert.IsNotNull(visual, "회전 0 인 부모(Visual) 아래에 모델");
            Assert.AreEqual(Quaternion.identity, visual.localRotation);
            Assert.IsNull(radar.transform.Find("WirePole"), "건물 옆에 자동으로 서 있던 전선 기둥은 없어졌다 (3차 3단계)");
            var box = radar.GetComponent<BoxCollider>();
            Assert.IsNotNull(box, "박스 콜라이더");
            Vector3 anchor = radar.GetComponent<Radar>().WireAnchorPosition - radar.transform.position;
            float anchorY = anchor.y;
            Assert.AreEqual(1.755f, anchorY, 0.05f, "전선 고정점 = 모델의 전원 단자 Socket_Power (높이 1.755m, 땅 위)");
            Assert.Less(new Vector2(anchor.x, anchor.z).magnitude, world.Config.build.footprint.radar, "전선 고정점이 레이더 점유 반경 안 (건물 위에서 시작한다)");
            Metric.Log($"레이더 프리팹: 모델 [{shapeRadar}], 콜라이더 박스 {box.size.x:F1} x {box.size.y:F1} x {box.size.z:F1} m, 전선 고정점 높이 {anchorY:F2}m, 모든 발광 피크 1.8 이하 (레이더 프리팹과 낙하 지점 표시 프리팹)");
        }

        [Test]
        public void TheRadarBuildPreview_ShowsEveryPartOfThePrefab()
        {
            world.SetFunds(326, 651); // Exact current price: preview geometry is not a poverty fixture.
            BuildingService svc = world.Gm.Buildings;
            GameObject prefab = svc.PrefabOf(BuildingKind.Radar);
            Placement ok = svc.EvaluateAt(world.SurfacePoint(TestWorld.Dir(10f, 10f)), Vector3.forward, null, BuildingKind.Radar);
            Assert.AreEqual(PlaceResult.Ok, ok.Result, "the real placement gate is affordable before testing preview parts");
            var preview = new BuildPreview();
            preview.Show(prefab, ok, world.Catalog);
            world.Track(preview.Root.gameObject);
            int meshes = ModelPrefabChecks.DrawnMeshCount(prefab);   // 에셋 연결 6단계: 켜진(그려지는) 메시만 센다
            Assert.AreEqual(meshes, preview.PartCount, "레이더에는 유령에서 빼는 도형(돔)이 없다");
            Assert.AreSame(world.Catalog.previewValidMaterial, preview.CurrentMaterial);
            Metric.Log($"레이더 건설 미리보기 도형 수: 프리팹 {meshes} / 유령 {preview.PartCount} (뺀 도형 없음)");
        }

        [Test]
        public void TheRadar_CanBeAimedAt()
        {
            Building b = world.SpawnBuilding(BuildingKind.Radar, TestWorld.Dir(30f, 60f));
            Vector3 up = b.transform.up;
            Vector3 eye = b.transform.position + up * 1.7f + b.transform.forward * 12f;
            Vector3 aim = b.transform.position + up * 2.0f;
            Assert.IsTrue(Hitscan.Cast(new Ray(eye, (aim - eye).normalized), 30f, null, out RaycastHit hit));
            Assert.AreSame(b, hit.collider.GetComponentInParent<Building>(), "조준한 건물");
            Metric.Log("조준 가능: " + b.DisplayName);
        }

        [Test]
        public void TheImpactMarkerPrefab_IsALoopedRingAndAPillar_WithoutColliders()
        {
            GameObject prefab = world.Catalog.impactMarkerPrefab;
            Assert.IsNotNull(prefab, "카탈로그에 낙하 지점 표시 프리팹");
            var marker = prefab.GetComponent<ImpactMarker>();
            Assert.IsNotNull(marker);
            Assert.IsNotNull(marker.Ring, "링(LineRenderer)");
            Assert.IsTrue(marker.Ring.loop, "닫힌 링");
            Assert.IsFalse(marker.Ring.useWorldSpace, "링은 표시의 로컬 좌표 (행성 자전과 함께 움직인다)");
            Assert.AreEqual(ImpactMarker.RingSegments, marker.Ring.positionCount);
            Assert.IsNotNull(marker.Pillar, "기둥");
            Assert.AreEqual(0, prefab.GetComponentsInChildren<Collider>().Length, "콜라이더 없음: 사격/조준을 가로막지 않는다");
            Assert.AreEqual("Cylinder", marker.Pillar.GetComponent<MeshFilter>().sharedMesh.name, "기둥은 기본 도형 실린더");
            Metric.Log($"낙하 지점 표시 프리팹: 링 {marker.Ring.positionCount}개 점(닫힘, 로컬 좌표) + 실린더 기둥, 콜라이더 0개, 발광 피크 {marker.Ring.sharedMaterial.GetColor("_EmissionColor").maxColorComponent:F2}");
        }
    }
}
