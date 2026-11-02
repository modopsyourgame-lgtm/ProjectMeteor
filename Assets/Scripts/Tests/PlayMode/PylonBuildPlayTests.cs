using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 송전탑 건설 연동 (2차 6단계): 건설 메뉴 8번 키 / 비용 / 간격 / 프리팹 분리와 색 · 형태 구분 / 미리보기 / 조준 가능.
    /// 휠 순환(도구 9칸)은 <see cref="DefenseBuildPlayTests"/> 가 본다.
    /// </summary>
    public class PylonBuildPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create();

        [TearDown]
        public void TearDown() => world.Dispose();

        [UnityTest]
        public IEnumerator Keyboard_B_Then_8_SelectsThePylonTool_AClickBuildsIt_AndItLinksTheBuildingsInsideTheRadius()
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

            // 플레이어 앞쪽 30m 에 추출기(반경 안), 100m 에 포탑(반경 밖)
            Vector3 playerDir = (player.transform.position - world.Planet.Center).normalized;
            Extractor near = world.SpawnExtractor(world.Offset(playerDir, 30f, player.transform.forward), 1, 1);
            Turret far = world.SpawnTurret(world.Offset(playerDir, 100f, player.transform.forward));

            input.NumberPressed = 8;
            yield return null;
            input.NumberPressed = 0;
            Assert.AreEqual(BuildTool.Pylon, build.Tool, "숫자 키 8");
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
            Building placed = Building.All.Last();
            Assert.AreEqual(BuildingKind.Pylon, placed.Kind);
            Assert.IsInstanceOf<Pylon>(placed);
            Assert.AreEqual(wallet - world.Config.build.pylonCost, world.Gm.Wallet.Amount, "비용 지불");
            Assert.AreEqual(balanceBeforeBuild - world.Gm.Buildings.CostOf(BuildingKind.Pylon), world.Gm.Wallet.Balance, "나무·광석 각각 비용 지불");
            Assert.AreSame(world.Planet, placed.Body, "행성의 자식으로 세워진다");
            Assert.AreEqual(0, player.GetComponent<PistolWeapon>().ShotsFired, "설치 클릭으로 총이 나가면 안 된다");

            // 자동 연결: 반경 안 건물은 이어지고 반경 밖 건물은 아니다
            var pylon = (Pylon)placed;
            float dNear = Vector3.Distance(pylon.transform.position, near.transform.position);
            float dFar = Vector3.Distance(pylon.transform.position, far.transform.position);
            Assert.LessOrEqual(dNear, world.Config.pylon.radius, "추출기까지 " + dNear);
            Assert.Greater(dFar, world.Config.pylon.radius, "포탑까지 " + dFar);
            Assert.IsTrue(world.Gm.Power.IsPylonLinked(pylon, near), "설치하는 순간 반경 안 추출기에 연결");
            Assert.IsFalse(world.Gm.Power.IsPylonLinked(pylon, far));
            Assert.AreSame(near.Grid, pylon.Grid);
            Assert.AreEqual(1, pylon.LinkedBuildingCount);

            input.CancelPressed = true; // 우클릭: 도구 취소
            yield return null;
            input.CancelPressed = false;
            Assert.AreEqual(BuildTool.None, build.Tool);
            Metric.Log($"건설 메뉴 8: 송전탑 비용 {world.Config.build.pylonCost} (자원 1150 시작 -> {world.Gm.Wallet.Amount}), 번호 키 8 -> 유령 초록 -> 좌클릭 설치 -> 우클릭 취소, 설치 직후 반경 {world.Config.pylon.radius}m 안 추출기({dNear:F2}m)에 연결 / 밖 포탑({dFar:F2}m)에는 비연결");
        }

        [Test]
        public void ThePylonIsRefusedBelowTheMinimumSpacing_AndWithoutEnoughResources()
        {
            BuildingService svc = world.Gm.Buildings;
            Vector3 dir = TestWorld.Dir(10f, 10f);
            TestWorld.Fund(world.Gm.Wallet, 5000, 5000);
            Placement ok = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.Pylon);
            Assert.AreEqual(PlaceResult.Ok, ok.Result);
            int cost = svc.CostOf(BuildingKind.Pylon).Total;
            Assert.AreEqual(world.Config.build.pylonCost, cost);

            world.LeaveShort(svc.CostOf(BuildingKind.Pylon)); // 광석만 정확히 1 부족하게
            Placement poor = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.Pylon);
            Assert.AreEqual(PlaceResult.NotEnoughResources, poor.Result);
            Assert.IsNull(svc.Place(BuildingKind.Pylon, poor));
            TestWorld.Fund(world.Gm.Wallet, 0, 1);
            Building placed = svc.Place(BuildingKind.Pylon, svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.Pylon));
            Assert.IsNotNull(placed);
            Assert.AreEqual(0, world.Gm.Wallet.Amount, "정확히 비용만큼 지불");

            TestWorld.Fund(world.Gm.Wallet, 5000, 5000);
            // 에셋 연결 3단계: 전역 최소 간격 8m -> 같은 종류 둘의 점유 반경 합 + 여백
            float min = svc.FootprintOf(BuildingKind.Pylon) * 2f + world.Config.build.footprint.gap;
            Placement tooClose = svc.EvaluateAt(world.SurfacePoint(world.Offset(dir, min - 1f, Vector3.forward)), Vector3.forward, null, BuildingKind.Pylon);
            Assert.AreEqual(PlaceResult.TooClose, tooClose.Result, "점유 반경의 합 + 여백 " + min + "m 미만");
            Placement far = svc.EvaluateAt(world.SurfacePoint(world.Offset(dir, min + 1f, Vector3.forward)), Vector3.forward, null, BuildingKind.Pylon);
            Assert.AreEqual(PlaceResult.Ok, far.Result);
        }

        [Test]
        public void ThePylonPrefab_IsSeparate_AimableAndMadeOfTheArtModel()
        {
            PrefabCatalog catalog = world.Catalog;
            GameObject pylon = catalog.pylonPrefab;
            Assert.IsNotNull(pylon, "카탈로그에 송전탑 프리팹");
            Assert.IsNotNull(pylon.GetComponent<Pylon>());
            Assert.AreSame(pylon, world.Gm.Buildings.PrefabOf(BuildingKind.Pylon));
            Assert.AreSame(pylon, catalog.GetBuildingPrefab(BuildingKind.Pylon));

            // 에셋 연결 2단계: 임시 도형(기둥 + 링 + 구) → PowerTower 모델. 발광색 구분은 모델 구성(렌더러 · 삼각형 수 · 콜라이더 크기) 구분으로 바뀌었다.
            string shapePylon = ModelPrefabChecks.AssertModelBuilding(pylon, BuildingKind.Pylon, ModelPrefabChecks.OthersOf(catalog, pylon));

            // 송전탑끼리 잇는 연결선은 여전히 코드로 그리는 선이다: 재질은 전선과 구분되는 마젠타
            Material linkMaterial = catalog.pylonLinkMaterial;
            Assert.IsNotNull(linkMaterial, "카탈로그에 연결선 재질");
            Assert.AreNotSame(catalog.wireMaterial, linkMaterial);
            Color link = linkMaterial.GetColor("_EmissionColor"), wire = catalog.wireMaterial.GetColor("_EmissionColor");
            float linkToWire = Vector4.Distance(link, wire);
            Assert.Greater(linkToWire, 1.0f, "연결선(마젠타)은 전선(청록)과 색이 멀다");
            Assert.Greater(link.r, link.b * 1.3f);
            Assert.Less(link.g, link.r * 0.15f);
            Assert.LessOrEqual(link.maxColorComponent, 1.8f + 1e-3f, "연결선 발광 피크");

            // 구조: 루트 > Visual(회전 0) > 송전탑 모델. 송전탑은 자기 꼭대기 소켓(Socket_Wire)이 전선 고정점이라 전선 기둥을 따로 세우지 않는다.
            Transform visual = pylon.transform.Find("Visual");
            Assert.IsNotNull(visual, "회전 0 인 부모(Visual) 아래에 모델");
            Assert.AreEqual(Quaternion.identity, visual.localRotation);
            Assert.IsNull(pylon.transform.Find("WirePole"), "송전탑에는 전선 기둥이 따로 없다");
            var box = pylon.GetComponent<BoxCollider>();
            Assert.IsNotNull(box, "박스 콜라이더");
            Assert.GreaterOrEqual(box.size.y, 8f, "높은 탑 (" + box.size.y + "m)");
            float anchorY = pylon.GetComponent<Pylon>().WireAnchorPosition.y - pylon.transform.position.y;
            Assert.Greater(anchorY, box.size.y * 0.8f, "전선 고정점(Socket_Wire)은 탑 꼭대기 쪽 (" + anchorY + "m / 탑 높이 " + box.size.y + "m)");
            Assert.LessOrEqual(anchorY, box.size.y + 0.5f);
            Metric.Log($"송전탑 프리팹: 모델 [{shapePylon}], 콜라이더 박스 {box.size.x:F1} x {box.size.y:F1} x {box.size.z:F1} m, 전선 고정점 높이 {anchorY:F2}m, 연결선 ({link.r:F2}, {link.g:F2}, {link.b:F2}) 은 전선 ({wire.r:F2}, {wire.g:F2}, {wire.b:F2}) 과 거리 {linkToWire:F2}, 모든 발광 피크 1.8 이하 (송전탑 프리팹과 연결선 재질)");
        }

        [Test]
        public void ThePylonBuildPreview_ShowsEveryPartOfThePrefab()
        {
            world.SetFunds(543, 217); // Exact current price: preview geometry is not a poverty fixture.
            BuildingService svc = world.Gm.Buildings;
            GameObject prefab = svc.PrefabOf(BuildingKind.Pylon);
            Placement ok = svc.EvaluateAt(world.SurfacePoint(TestWorld.Dir(10f, 10f)), Vector3.forward, null, BuildingKind.Pylon);
            Assert.AreEqual(PlaceResult.Ok, ok.Result, "the real placement gate is affordable before testing preview parts");
            var preview = new BuildPreview();
            preview.Show(prefab, ok, world.Catalog);
            world.Track(preview.Root.gameObject);
            int meshes = ModelPrefabChecks.DrawnMeshCount(prefab);   // 에셋 연결 6단계: 켜진(그려지는) 메시만 센다
            Assert.AreEqual(meshes, preview.PartCount, "송전탑에는 유령에서 빼는 도형(돔)이 없다");
            Assert.AreSame(world.Catalog.previewValidMaterial, preview.CurrentMaterial);
            Metric.Log($"송전탑 건설 미리보기 도형 수: 프리팹 {meshes} / 유령 {preview.PartCount} (뺀 도형 없음). 연결 반경 링은 그리지 않는다 (기존에 재사용할 사거리 링이 없다)");
        }

        [Test]
        public void ThePylon_CanBeAimedAt()
        {
            Building b = world.SpawnBuilding(BuildingKind.Pylon, TestWorld.Dir(30f, 60f));
            Vector3 up = b.transform.up;
            Vector3 eye = b.transform.position + up * 1.7f + b.transform.forward * 12f;
            Vector3 aim = b.transform.position + up * 3.0f; // 가는 기둥의 한가운데
            Assert.IsTrue(Hitscan.Cast(new Ray(eye, (aim - eye).normalized), 30f, null, out RaycastHit hit));
            Assert.AreSame(b, hit.collider.GetComponentInParent<Building>(), "조준한 건물");
            Metric.Log("조준 가능: " + b.DisplayName);
        }
    }
}
