using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 로켓 발사대의 건설 연동 (2차 8단계): 건설 메뉴 9번 키 / 비용 100 / 간격 / 프리팹 분리와 색 · 형태 구분(하늘색, 피크 1.8 이하) / 미리보기 / 조준 가능 / 소비전력 없음.
    /// 소행성 위 건설 규칙은 <see cref="AsteroidBuildRulesPlayTests"/>, 휠 순환(도구 10칸)은 <see cref="DefenseBuildPlayTests"/> 가 본다.
    /// </summary>
    public class LaunchPadBuildPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create();

        [TearDown]
        public void TearDown() => world.Dispose();

        [UnityTest]
        public IEnumerator Keyboard_B_Then_9_SelectsTheLaunchPadTool_AClickBuildsIt_OnThePlanet()
        {
            var input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();
            world.Gm.Wallet.Add(1000);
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

            input.NumberPressed = 9;
            yield return null;
            input.NumberPressed = 0;
            Assert.AreEqual(BuildTool.LaunchPad, build.Tool, "숫자 키 9");
            Assert.IsTrue(build.BlocksFire, "도구를 든 동안 좌클릭은 사격이 아니다");
            Assert.IsTrue(build.LastPlacement.IsValid, build.LastPlacement.Result.ToString());
            Assert.IsTrue(build.Preview.IsVisible, "유령이 보인다");
            Assert.AreSame(world.Catalog.previewValidMaterial, build.Preview.CurrentMaterial, "미리보기: 초록");

            int wallet = world.Gm.Wallet.Amount;
            int count = Building.All.Count;
            input.FirePressed = true;
            yield return null;
            input.FirePressed = false;
            Assert.AreEqual(count + 1, Building.All.Count, "좌클릭: 설치");
            Building placed = Building.All.Last();
            Assert.AreEqual(BuildingKind.LaunchPad, placed.Kind);
            Assert.IsInstanceOf<LaunchPad>(placed);
            Assert.AreEqual(wallet - world.Config.build.launchPadCost, world.Gm.Wallet.Amount, "비용 지불");
            Assert.AreEqual(100, wallet - world.Gm.Wallet.Amount);
            Assert.AreSame(world.Planet, placed.Body, "행성의 자식으로 세워진다");
            Assert.AreEqual(0, player.GetComponent<PistolWeapon>().ShotsFired, "설치 클릭으로 총이 나가면 안 된다");
            Assert.AreEqual(1, LaunchPad.Pads.Count);
            Assert.AreSame(placed, LaunchPad.FirstOn(world.Planet));

            input.CancelPressed = true; // 우클릭: 도구 취소
            yield return null;
            input.CancelPressed = false;
            Assert.AreEqual(BuildTool.None, build.Tool);
            Metric.Log($"건설 메뉴 9: 로켓 발사대 비용 {world.Config.build.launchPadCost} (자원 1150 시작 -> {world.Gm.Wallet.Amount}), 번호 키 9 -> 유령 초록 -> 좌클릭 설치(행성의 자식) -> 우클릭 취소");
        }

        [Test]
        public void TheLaunchPadIsRefusedBelowTheMinimumSpacing_AndWithoutEnoughResources()
        {
            BuildingService svc = world.Gm.Buildings;
            Vector3 dir = TestWorld.Dir(10f, 10f);
            world.Gm.Wallet.Add(10000);
            Placement ok = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.LaunchPad);
            Assert.AreEqual(PlaceResult.Ok, ok.Result);
            int cost = svc.CostOf(BuildingKind.LaunchPad);
            Assert.AreEqual(world.Config.build.launchPadCost, cost);

            int wallet = world.Gm.Wallet.Amount;
            world.Gm.Wallet.TrySpend(wallet - (cost - 1)); // 비용보다 1 모자라게
            Placement poor = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.LaunchPad);
            Assert.AreEqual(PlaceResult.NotEnoughResources, poor.Result);
            Assert.IsNull(svc.Place(BuildingKind.LaunchPad, poor));
            world.Gm.Wallet.Add(1);
            Building placed = svc.Place(BuildingKind.LaunchPad, svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.LaunchPad));
            Assert.IsNotNull(placed);
            Assert.AreEqual(0, world.Gm.Wallet.Amount, "정확히 비용만큼 지불");

            world.Gm.Wallet.Add(10000);
            // 에셋 연결 3단계: 전역 최소 간격 8m -> 같은 종류 둘의 점유 반경 합 + 여백
            float min = svc.FootprintOf(BuildingKind.LaunchPad) * 2f + world.Config.build.footprint.gap;
            Placement tooClose = svc.EvaluateAt(world.SurfacePoint(world.Offset(dir, min - 1f, Vector3.forward)), Vector3.forward, null, BuildingKind.LaunchPad);
            Assert.AreEqual(PlaceResult.TooClose, tooClose.Result, "점유 반경의 합 + 여백 " + min + "m 미만");
            Placement far = svc.EvaluateAt(world.SurfacePoint(world.Offset(dir, min + 1f, Vector3.forward)), Vector3.forward, null, BuildingKind.LaunchPad);
            Assert.AreEqual(PlaceResult.Ok, far.Result);
        }

        [Test]
        public void TheLaunchPad_HasNoPowerConsumptionOrProduction_AndDoesNotJoinTheGridMath()
        {
            LaunchPad pad = world.SpawnLaunchPad(TestWorld.Dir(30f, 30f));
            Extractor extractor = world.SpawnExtractor(TestWorld.Dir(80f, 10f), 3);
            Assert.AreEqual(0f, pad.Production);
            Assert.AreEqual(0f, pad.Consumption, "소비전력 없음 (가장 단순: 전력망과 무관)");
            world.Gm.Power.Refresh();
            float production = world.Gm.Power.TotalProduction, consumption = world.Gm.Power.TotalConsumption;
            Assert.AreEqual(extractor.Production, production, 1e-4f, "전체 생산은 추출기뿐");
            Assert.AreEqual(0f, consumption, "전체 소비는 0 - 발사대는 더하지 않는다");
            Metric.Log($"발사대 전력: 생산 {pad.Production} / 소비 {pad.Consumption}, 발사대 + 추출기 Lv3 가 있는 세계의 전체 생산 {production} / 소비 {consumption}");
        }

        [Test]
        public void TheLaunchPadPrefab_IsSeparate_AimableAndMadeOfTheArtModel_WhileTheRocketKeepsItsTemporaryShape()
        {
            PrefabCatalog catalog = world.Catalog;
            GameObject pad = catalog.launchPadPrefab;
            Assert.IsNotNull(pad, "카탈로그에 발사대 프리팹");
            Assert.IsNotNull(pad.GetComponent<LaunchPad>());
            Assert.AreSame(pad, world.Gm.Buildings.PrefabOf(BuildingKind.LaunchPad));
            Assert.AreSame(pad, catalog.GetBuildingPrefab(BuildingKind.LaunchPad));
            Assert.IsNotNull(catalog.rocketPrefab, "카탈로그에 비행 중 로켓 프리팹 (건물이 아니라 따로)");
            Assert.IsNotNull(catalog.rocketPrefab.GetComponent<Rocket>());
            Assert.IsNull(catalog.rocketPrefab.GetComponent<Building>(), "로켓은 건물이 아니다");
            Assert.AreNotSame(pad, catalog.rocketPrefab, "발사대와 로켓은 프리팹이 따로");
            Assert.IsEmpty(catalog.rocketPrefab.GetComponentsInChildren<Collider>(), "로켓에는 콜라이더가 없다 (조준 · 사격 · 카메라에 걸리지 않는다)");

            // 에셋 연결 2단계: 임시 도형 → 발사대 모델. 로켓(우주선으로 교체될 예정)은 기존 임시 도형 그대로다.
            string shapePad = ModelPrefabChecks.AssertModelBuilding(pad, BuildingKind.LaunchPad, ModelPrefabChecks.OthersOf(catalog, pad));
            ModelPrefabChecks.AssertEmissionPeakAtMost(catalog.rocketPrefab, 1.8f);
            Assert.IsNotNull(catalog.rocketPrefab.GetComponentInChildren<MeshFilter>(), "로켓 몸통은 기존 임시 도형을 유지한다");

            // 구조: 루트 > Visual(회전 0) > 발사대 모델, 그리고 전선 기둥. 콜라이더는 모델의 바닥 크기에 맞춘 박스 (지상 부분)
            Transform visual = pad.transform.Find("Visual");
            Assert.IsNotNull(visual, "회전 0 인 부모(Visual) 아래에 모델");
            Assert.AreEqual(Quaternion.identity, visual.localRotation);
            Assert.AreEqual(1, visual.childCount, "Visual 아래에는 가져온 모델 하나");
            Assert.IsNotNull(pad.transform.Find("WirePole"), "건물 옆 전선 기둥");
            var box = pad.GetComponent<BoxCollider>();
            Assert.IsNotNull(box, "박스 콜라이더");
            Assert.Greater(box.size.x, 4f, "받침은 넓다 (" + box.size.x + "m)");
            Assert.Greater(box.size.y, 1f);
            Assert.Less(box.size.y, 6f, "높이가 낮다 (" + box.size.y + "m)");
            float anchorY = pad.GetComponent<LaunchPad>().WireAnchorPosition.y - pad.transform.position.y;
            Assert.Greater(anchorY, 1f, "전선 고정점(전선 기둥의 Socket_Wire)은 땅 위");
            Metric.Log($"발사대 프리팹: 모델 [{shapePad}], 콜라이더 박스 {box.size.x:F1} x {box.size.y:F1} x {box.size.z:F1} m, 전선 고정점 높이 {anchorY:F2}m, 로켓은 임시 도형 유지, 모든 발광 피크 1.8 이하 (발사대 · 로켓 프리팹)");
        }

        [Test]
        public void TheLaunchPadBuildPreview_ShowsEveryPartOfThePrefab()
        {
            BuildingService svc = world.Gm.Buildings;
            GameObject prefab = svc.PrefabOf(BuildingKind.LaunchPad);
            Placement ok = svc.EvaluateAt(world.SurfacePoint(TestWorld.Dir(10f, 10f)), Vector3.forward, null, BuildingKind.LaunchPad);
            var preview = new BuildPreview();
            preview.Show(prefab, ok, world.Catalog);
            world.Track(preview.Root.gameObject);
            int meshes = ModelPrefabChecks.DrawnMeshCount(prefab);   // 에셋 연결 6단계: 켜진(그려지는) 메시만 센다
            Assert.AreEqual(meshes, preview.PartCount, "발사대에는 유령에서 빼는 도형이 없다");
            Assert.AreSame(world.Catalog.previewValidMaterial, preview.CurrentMaterial);
            Metric.Log($"발사대 건설 미리보기 도형 수: 프리팹 {meshes} / 유령 {preview.PartCount} (뺀 도형 없음)");
        }

        [Test]
        public void TheLaunchPad_CanBeAimedAt_FromTheInteractRange()
        {
            LaunchPad pad = world.SpawnLaunchPad(TestWorld.Dir(30f, 60f));
            Vector3 up = pad.transform.up;
            float range = world.Config.player.interactRange;
            Vector3 eye = pad.transform.position + up * world.Config.player.eyeHeight + pad.transform.forward * (range - 1f);
            Vector3 aim = pad.transform.position + up * 2.0f; // 받침 위 장식 로켓 높이
            Assert.IsTrue(Hitscan.Cast(new Ray(eye, (aim - eye).normalized), range, null, out RaycastHit hit));
            Assert.AreSame(pad, hit.collider.GetComponentInParent<Building>(), "조준한 건물");
            Assert.LessOrEqual(Vector3.Distance(eye, hit.point), range, "interactRange 안");
            Metric.Log($"조준 가능: {pad.DisplayName} (상호작용 거리 {range}m 안, 맞은 거리 {hit.distance:F2}m)");
        }
    }
}
