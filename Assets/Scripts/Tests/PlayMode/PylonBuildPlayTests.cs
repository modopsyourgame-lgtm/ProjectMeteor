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

            // 플레이어 앞쪽 30m 에 추출기(반경 안), 100m 에 포탑(반경 밖)
            Vector3 playerDir = (player.transform.position - world.Planet.Center).normalized;
            Extractor near = world.SpawnExtractor(world.Offset(playerDir, 30f, player.transform.forward), 3);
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
            int count = Building.All.Count;
            input.FirePressed = true;
            yield return null;
            input.FirePressed = false;
            Assert.AreEqual(count + 1, Building.All.Count, "좌클릭: 설치");
            Building placed = Building.All.Last();
            Assert.AreEqual(BuildingKind.Pylon, placed.Kind);
            Assert.IsInstanceOf<Pylon>(placed);
            Assert.AreEqual(wallet - world.Config.build.pylonCost, world.Gm.Wallet.Amount, "비용 지불");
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
            world.Gm.Wallet.Add(10000);
            Placement ok = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.Pylon);
            Assert.AreEqual(PlaceResult.Ok, ok.Result);
            int cost = svc.CostOf(BuildingKind.Pylon);
            Assert.AreEqual(world.Config.build.pylonCost, cost);

            int wallet = world.Gm.Wallet.Amount;
            world.Gm.Wallet.TrySpend(wallet - (cost - 1)); // 비용보다 1 모자라게
            Placement poor = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.Pylon);
            Assert.AreEqual(PlaceResult.NotEnoughResources, poor.Result);
            Assert.IsNull(svc.Place(BuildingKind.Pylon, poor));
            world.Gm.Wallet.Add(1);
            Building placed = svc.Place(BuildingKind.Pylon, svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.Pylon));
            Assert.IsNotNull(placed);
            Assert.AreEqual(0, world.Gm.Wallet.Amount, "정확히 비용만큼 지불");

            world.Gm.Wallet.Add(10000);
            Placement tooClose = svc.EvaluateAt(world.SurfacePoint(world.Offset(dir, world.Config.build.minSpacing - 1f, Vector3.forward)), Vector3.forward, null, BuildingKind.Pylon);
            Assert.AreEqual(PlaceResult.TooClose, tooClose.Result, "최소 간격 8m 미만");
            Placement far = svc.EvaluateAt(world.SurfacePoint(world.Offset(dir, world.Config.build.minSpacing + 1f, Vector3.forward)), Vector3.forward, null, BuildingKind.Pylon);
            Assert.AreEqual(PlaceResult.Ok, far.Result);
        }

        [Test]
        public void ThePylonPrefab_IsSeparate_AimableAndToldApartFromTheOtherBuildingsByColourAndShape()
        {
            PrefabCatalog catalog = world.Catalog;
            GameObject pylon = catalog.pylonPrefab;
            Assert.IsNotNull(pylon, "카탈로그에 송전탑 프리팹");
            Assert.IsNotNull(pylon.GetComponent<Pylon>());
            Assert.AreEqual(BuildingKind.Pylon, pylon.GetComponent<Building>().Kind);
            Assert.IsNotNull(pylon.GetComponent<CapsuleCollider>(), "조준용 콜라이더는 루트에 하나");
            Assert.AreSame(pylon, world.Gm.Buildings.PrefabOf(BuildingKind.Pylon));
            Assert.AreSame(pylon, catalog.GetBuildingPrefab(BuildingKind.Pylon));

            var others = new Dictionary<string, GameObject>
            {
                { "추출기 Lv1", catalog.GetExtractorPrefab(1) }, { "추출기 Lv4", catalog.GetExtractorPrefab(4) }, { "추출기 Lv5", catalog.GetExtractorPrefab(5) }, { "포탑", catalog.turretPrefab },
                { "미사일 발사대", catalog.missileLauncherPrefab }, { "레이저", catalog.laserPrefab }, { "보호막 발생기", catalog.shieldGeneratorPrefab }, { "레이더", catalog.radarPrefab },
            };
            foreach (var kv in others) Assert.AreNotSame(pylon, kv.Value, "건물마다 프리팹이 분리돼 있다: " + kv.Key);

            Color Glow(GameObject prefab)
            {
                Color best = Color.black;
                foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>())
                {
                    if (r.name == BuildPreview.IgnoredPartName) continue; // 돔은 따로 본다
                    Color e = r.sharedMaterial.GetColor("_EmissionColor");
                    if (e.maxColorComponent > best.maxColorComponent) best = e;
                }
                return best;
            }

            Color g = Glow(pylon);
            // 마젠타: 빨강이 가장 크고 파랑이 중간, 초록은 거의 없다
            Assert.Greater(g.r, g.b * 1.3f, "빨강 우세(파랑 우세인 추출기 Lv4 보라와 구분)");
            Assert.Greater(g.b, g.g * 4f, "파랑이 초록보다 훨씬 크다(주황/연두와 구분)");
            Assert.Less(g.g, g.r * 0.15f, "초록은 거의 없다");
            var distances = new List<string>();
            foreach (var kv in others)
            {
                float d = Vector4.Distance(g, Glow(kv.Value));
                Assert.Greater(d, 0.6f, "발광색이 " + kv.Key + " 와 멀다");
                distances.Add($"{kv.Key} {d:F2}");
            }
            Material linkMaterial = catalog.pylonLinkMaterial;
            Assert.IsNotNull(linkMaterial, "카탈로그에 연결선 재질");
            Assert.AreNotSame(catalog.wireMaterial, linkMaterial);
            Color link = linkMaterial.GetColor("_EmissionColor"), wire = catalog.wireMaterial.GetColor("_EmissionColor");
            float linkToWire = Vector4.Distance(link, wire);
            Assert.Greater(linkToWire, 1.0f, "연결선(마젠타)은 전선(청록)과 색이 멀다");
            Assert.Greater(link.r, link.b * 1.3f);
            Assert.Less(link.g, link.r * 0.15f);

            // 발광 피크 1.8 이하 (톤맵이 없어 1 을 크게 넘으면 흰색으로 잘린다) - 송전탑 프리팹과 연결선 재질
            foreach (Renderer r in pylon.GetComponentsInChildren<Renderer>())
            {
                Assert.LessOrEqual(r.sharedMaterial.GetColor("_EmissionColor").maxColorComponent, 1.8f + 1e-3f, "Pylon/" + r.name + " 발광 피크");
            }
            Assert.LessOrEqual(link.maxColorComponent, 1.8f + 1e-3f, "연결선 발광 피크");

            // 형태: 기본 도형(구/큐브/실린더) 조합이고 개수 구성이 다른 모든 건물과 다르다
            string Shape(GameObject prefab)
            {
                var counts = new[] { 0, 0, 0 };
                foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>())
                {
                    if (mf.name == BuildPreview.IgnoredPartName) continue;
                    string meshName = mf.sharedMesh != null ? mf.sharedMesh.name : "";
                    if (meshName == "Sphere") counts[0]++;
                    else if (meshName == "Cube") counts[1]++;
                    else if (meshName == "Cylinder") counts[2]++;
                    else Assert.Fail(prefab.name + "/" + mf.name + ": 기본 도형(구/큐브/실린더)이 아니다: " + meshName);
                }
                return $"구 {counts[0]} / 큐브 {counts[1]} / 실린더 {counts[2]}";
            }
            string shapePylon = Shape(pylon);
            var shapes = others.ToDictionary(kv => kv.Key, kv => Shape(kv.Value));
            foreach (var kv in shapes) Assert.AreNotEqual(shapePylon, kv.Value, "도형 구성이 " + kv.Key + " 와 다르다");

            // 가는 기둥 + 위쪽 링/구: 기둥은 가늘고 높으며, 링과 꼭대기 구가 기둥 위쪽에, 전선 고정점은 가장 위에 있다
            Transform pole = pylon.transform.Find("Pole"), ring = pylon.transform.Find("Ring"), top = pylon.transform.Find("Top"), band = pylon.transform.Find("Band");
            Assert.IsNotNull(pole);
            Assert.IsNotNull(ring);
            Assert.IsNotNull(top);
            Assert.IsNotNull(band);
            float poleDiameter = pole.localScale.x, poleHeight = pole.localScale.y * 2f;
            Assert.LessOrEqual(poleDiameter, 0.5f, "가는 기둥 (지름 " + poleDiameter + "m)");
            Assert.GreaterOrEqual(poleHeight, 5f, "높은 기둥 (" + poleHeight + "m)");
            Assert.Greater(ring.localPosition.y, pole.localPosition.y, "링은 기둥 위쪽");
            Assert.Greater(top.localPosition.y, ring.localPosition.y, "꼭대기 구는 링보다 위");
            Assert.Less(band.localPosition.y, pole.localPosition.y, "발광 띠는 기둥 아래쪽");
            Assert.Greater(ring.localScale.x, poleDiameter, "링은 기둥보다 넓다");
            float anchorY = pylon.GetComponent<Pylon>().WireAnchorPosition.y - pylon.transform.position.y;
            Assert.Greater(anchorY, top.localPosition.y, "전선 고정점은 꼭대기 구보다 위 (" + anchorY + "m)");
            Metric.Log($"송전탑 구분: 발광색 ({g.r:F2}, {g.g:F2}, {g.b:F2}) 마젠타, 다른 건물과의 색 거리 " + string.Join(", ", distances) + $" (모두 0.6 초과), 연결선 ({link.r:F2}, {link.g:F2}, {link.b:F2}) 은 전선 ({wire.r:F2}, {wire.g:F2}, {wire.b:F2}) 과 거리 {linkToWire:F2}, "
                + $"형태 송전탑 [{shapePylon}] (" + string.Join(", ", shapes.Select(kv => kv.Key + " [" + kv.Value + "]")) + $"), 기둥 지름 {poleDiameter}m x 높이 {poleHeight}m, 전선 고정점 높이 {anchorY}m, 모든 발광 피크 1.8 이하 (송전탑 프리팹과 연결선 재질)");
        }

        [Test]
        public void ThePylonBuildPreview_ShowsEveryPartOfThePrefab()
        {
            BuildingService svc = world.Gm.Buildings;
            GameObject prefab = svc.PrefabOf(BuildingKind.Pylon);
            Placement ok = svc.EvaluateAt(world.SurfacePoint(TestWorld.Dir(10f, 10f)), Vector3.forward, null, BuildingKind.Pylon);
            var preview = new BuildPreview();
            preview.Show(prefab, ok, world.Catalog);
            world.Track(preview.Root.gameObject);
            int meshes = prefab.GetComponentsInChildren<MeshFilter>().Length;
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
