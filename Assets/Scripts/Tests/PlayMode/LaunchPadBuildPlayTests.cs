using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 우주선 건조소(2차 8단계의 로켓 발사대; 클래스 · 건설 종류 · 메뉴 번호는 그대로)의 건설 연동: 건설 메뉴 9번 키 / 비용 100 / 간격 / 프리팹 분리와 모델 구성 구분(발광 피크 1.8 이하) / 미리보기 / 조준 가능 / 소비전력 없음.
    /// 3차 2단계: 콜라이더는 갑판(1.1m)만 감싸고(모서리의 방출 탑은 단단하지 않다) 우주선 프리팹은 따로 있으며 콜라이더가 없다.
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
            world.SetFunds(651, 434); // Exact current shipyard price for the input-placement fixture.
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
            ResourceCost beforeBalance = world.Gm.Wallet.Balance;
            int count = Building.All.Count;
            input.FirePressed = true;
            yield return null;
            input.FirePressed = false;
            Assert.AreEqual(count + 1, Building.All.Count, "좌클릭: 설치");
            Building placed = Building.All.Last();
            Assert.AreEqual(BuildingKind.LaunchPad, placed.Kind);
            Assert.IsInstanceOf<LaunchPad>(placed);
            Assert.AreEqual(wallet - world.Config.build.launchPadCost, world.Gm.Wallet.Amount, "비용 지불");
            Assert.AreEqual(beforeBalance - new ResourceCost(651, 434), world.Gm.Wallet.Balance);
            Assert.AreEqual(1085, wallet - world.Gm.Wallet.Amount);
            Assert.AreSame(world.Planet, placed.Body, "행성의 자식으로 세워진다");
            Assert.AreEqual(0, player.GetComponent<PistolWeapon>().ShotsFired, "설치 클릭으로 총이 나가면 안 된다");
            Assert.AreEqual(1, LaunchPad.Pads.Count);
            Assert.AreSame(placed, LaunchPad.FirstOn(world.Planet));

            input.CancelPressed = true; // 우클릭: 도구 취소
            yield return null;
            input.CancelPressed = false;
            Assert.AreEqual(BuildTool.None, build.Tool);
            Metric.Log($"건설 메뉴 9: 우주선 건조소 비용 {world.Config.build.launchPadCost} (자원 1085 시작 -> {world.Gm.Wallet.Amount}), 번호 키 9 -> 유령 초록 -> 좌클릭 설치(행성의 자식) -> 우클릭 취소");
        }

        [Test]
        public void TheLaunchPadIsRefusedBelowTheMinimumSpacing_AndWithoutEnoughResources()
        {
            BuildingService svc = world.Gm.Buildings;
            Vector3 dir = TestWorld.Dir(10f, 10f);
            world.Fund(5000, 5000);
            Placement ok = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.LaunchPad);
            Assert.AreEqual(PlaceResult.Ok, ok.Result);
            int cost = svc.CostOf(BuildingKind.LaunchPad).Total;
            Assert.AreEqual(world.Config.build.launchPadCost, cost);

            ResourceCost missing = world.LeaveShort(svc.CostOf(BuildingKind.LaunchPad));
            Assert.AreEqual(cost - 1, world.Gm.Wallet.Amount);
            Placement poor = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.LaunchPad);
            Assert.AreEqual(PlaceResult.NotEnoughResources, poor.Result);
            Assert.IsNull(svc.Place(BuildingKind.LaunchPad, poor));
            TestWorld.Fund(world.Gm.Wallet, missing.Wood, missing.Ore);
            Building placed = svc.Place(BuildingKind.LaunchPad, svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.LaunchPad));
            Assert.IsNotNull(placed);
            Assert.AreEqual(0, world.Gm.Wallet.Amount, "정확히 비용만큼 지불");
            Assert.AreEqual(ResourceCost.Zero, world.Gm.Wallet.Balance);

            world.Fund(5000, 5000);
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
            Extractor extractor = world.SpawnExtractor(TestWorld.Dir(80f, 10f), 1, 1);
            Assert.AreEqual(0f, pad.Production);
            Assert.AreEqual(0f, pad.Consumption, "소비전력 없음 (가장 단순: 전력망과 무관)");
            world.Gm.Power.Refresh();
            float production = world.Gm.Power.TotalProduction, consumption = world.Gm.Power.TotalConsumption;
            Assert.AreEqual(extractor.Production, production, 1e-4f, "전체 생산은 추출기뿐");
            Assert.AreEqual(0f, consumption, "전체 소비는 0 - 발사대는 더하지 않는다");
            Metric.Log($"발사대 전력: 생산 {pad.Production} / 소비 {pad.Consumption}, 발사대 + 추출기 Lv3 가 있는 세계의 전체 생산 {production} / 소비 {consumption}");
        }

        [Test]
        public void TheLaunchPadPrefab_IsSeparate_AimableAndMadeOfTheArtModel_WithADeckOnlyCollider_WhileTheSpaceshipPrefabIsAColliderlessModel()
        {
            PrefabCatalog catalog = world.Catalog;
            GameObject pad = catalog.launchPadPrefab;
            Assert.IsNotNull(pad, "카탈로그에 건조소 프리팹");
            Assert.IsNotNull(pad.GetComponent<LaunchPad>());
            Assert.AreSame(pad, world.Gm.Buildings.PrefabOf(BuildingKind.LaunchPad));
            Assert.AreSame(pad, catalog.GetBuildingPrefab(BuildingKind.LaunchPad));

            // 우주선: 건물이 아니라 따로 있는 프리팹이고 콜라이더가 없다 (3차 2단계: 임시 도형 로켓을 대신한다)
            Assert.IsNotNull(catalog.spaceshipPrefab, "카탈로그에 우주선 프리팹 (건물이 아니라 따로)");
            Assert.AreNotSame(pad, catalog.spaceshipPrefab, "건조소와 우주선은 프리팹이 따로");
            ModelPrefabChecks.AssertSpaceshipPrefab(catalog.spaceshipPrefab, ModelPrefabChecks.AllBuildingPrefabs(catalog));

            // 에셋 연결 2단계: 임시 도형 → 건조소 모델
            string shapePad = ModelPrefabChecks.AssertModelBuilding(pad, BuildingKind.LaunchPad, ModelPrefabChecks.OthersOf(catalog, pad));

            // 구조: 루트 > Visual(회전 0) > 건조소 모델. 건물 옆 자동 전선 기둥은 없다 (3차 3단계: 전선 고정점은 모델의 전원 단자 Socket_Power).
            // 콜라이더는 갑판만 감싸는 박스 하나 (3차 2단계: 모델 전체 3m 가 아니라 갑판 높이)
            Transform visual = pad.transform.Find("Visual");
            Assert.IsNotNull(visual, "회전 0 인 부모(Visual) 아래에 모델");
            Assert.AreEqual(Quaternion.identity, visual.localRotation);
            Assert.AreEqual(1, visual.childCount, "Visual 아래에는 가져온 모델 하나");
            Assert.IsNull(pad.transform.Find("WirePole"), "건물 옆에 자동으로 서 있던 전선 기둥은 없어졌다 (3차 3단계)");
            var box = pad.GetComponent<BoxCollider>();
            Assert.IsNotNull(box, "박스 콜라이더");
            float deck = new SpaceshipConfig().shipyardDeckHeight;
            Assert.Greater(box.size.x, 4f, "갑판은 넓다 (" + box.size.x + "m)");
            Assert.Greater(box.size.z, 4f, "갑판은 넓다 (" + box.size.z + "m)");
            Assert.AreEqual(deck, box.size.y, 1e-4f, "콜라이더 높이 = 갑판 높이 (" + box.size.y + "m) - 플레이어가 점프로 올라서 우주선 옆에 설 수 있다");
            Assert.AreEqual(deck * 0.5f, box.center.y, 1e-4f, "박스의 바닥은 지면");
            Vector3 anchor = pad.GetComponent<LaunchPad>().WireAnchorPosition - pad.transform.position;
            float anchorY = anchor.y;
            Assert.AreEqual(2.005f, anchorY, 0.05f, "전선 고정점 = 모델의 전원 단자 Socket_Power (높이 2.005m, 땅 위)");
            Assert.Less(new Vector2(anchor.x, anchor.z).magnitude, world.Config.build.footprint.launchPad, "전선 고정점이 건조소 점유 반경 안 (건물 위에서 시작한다)");
            Metric.Log($"건조소 프리팹: 모델 [{shapePad}], 콜라이더는 갑판만 박스 {box.size.x:F1} x {box.size.y:F1} x {box.size.z:F1} m, 전선 고정점 높이 {anchorY:F2}m, 우주선 프리팹은 콜라이더 없는 모델 (콜라이더 · 리지드바디 · 건물 컴포넌트 0, 기본 도형 0, 발광 피크 1.8 이하)");
        }

        [Test]
        public void TheLaunchPadBuildPreview_ShowsEveryPartOfThePrefab()
        {
            world.SetFunds(651, 434); // Exact current price: preview geometry is not a poverty fixture.
            BuildingService svc = world.Gm.Buildings;
            GameObject prefab = svc.PrefabOf(BuildingKind.LaunchPad);
            Placement ok = svc.EvaluateAt(world.SurfacePoint(TestWorld.Dir(10f, 10f)), Vector3.forward, null, BuildingKind.LaunchPad);
            Assert.AreEqual(PlaceResult.Ok, ok.Result, "the real placement gate is affordable before testing preview parts");
            var preview = new BuildPreview();
            preview.Show(prefab, ok, world.Catalog);
            world.Track(preview.Root.gameObject);
            int meshes = ModelPrefabChecks.DrawnMeshCount(prefab);   // 에셋 연결 6단계: 켜진(그려지는) 메시만 센다
            Assert.AreEqual(meshes, preview.PartCount, "발사대에는 유령에서 빼는 도형이 없다");
            Assert.AreSame(world.Catalog.previewValidMaterial, preview.CurrentMaterial);
            Metric.Log($"발사대 건설 미리보기 도형 수: 프리팹 {meshes} / 유령 {preview.PartCount} (뺀 도형 없음)");
        }

        [Test]
        public void TheLaunchPad_CanBeAimedAt_OnTheDeck_FromTheInteractRange_WhileTheTowersAboveTheDeckAreNotSolid()
        {
            LaunchPad pad = world.SpawnLaunchPad(TestWorld.Dir(30f, 60f));
            Vector3 up = pad.transform.up;
            float range = world.Config.player.interactRange;
            float deck = new SpaceshipConfig().shipyardDeckHeight;
            Vector3 eye = pad.transform.position + up * world.Config.player.eyeHeight + pad.transform.forward * (range - 1f);

            // 3차 2단계: 콜라이더가 갑판(1.1m)만 감싸므로 갑판 윗면(눈높이에서 내려다보는 방향)을 겨눈다
            Vector3 aim = pad.transform.position + up * (deck * 0.5f);
            Assert.IsTrue(Hitscan.Cast(new Ray(eye, (aim - eye).normalized), range, null, out RaycastHit hit));
            Assert.AreSame(pad, hit.collider.GetComponentInParent<Building>(), "조준한 건물");
            Assert.LessOrEqual(Vector3.Distance(eye, hit.point), range, "interactRange 안");
            float hitHeight = Vector3.Dot(hit.point - pad.transform.position, up);
            Assert.AreEqual(deck, hitHeight, 0.05f, "갑판 윗면에 맞는다");

            // 갑판보다 높은 곳(예전 콜라이더 높이 3m 안쪽)을 눈높이로 수평 조준하면 지나간다: 모서리의 방출 탑은 단단하지 않다 (의도한 변경)
            var level = new Ray(eye, -pad.transform.forward);
            Assert.IsFalse(Hitscan.Cast(level, range, null, out RaycastHit through), "눈높이 수평 광선은 갑판 위로 지나간다 (맞은 것: "
                + (through.collider != null ? through.collider.name : "없음") + ")");
            Metric.Log($"조준 가능: {pad.DisplayName} 의 갑판 (상호작용 거리 {range}m 안, 맞은 거리 {hit.distance:F2}m, 맞은 높이 {hitHeight:F2}m), 눈높이 수평 광선은 갑판 위로 지나간다");
        }
    }
}
