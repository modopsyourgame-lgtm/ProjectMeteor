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
            Placement tooClose = svc.EvaluateAt(world.SurfacePoint(world.Offset(dir, world.Config.build.minSpacing - 1f, Vector3.forward)), Vector3.forward, null, BuildingKind.LaunchPad);
            Assert.AreEqual(PlaceResult.TooClose, tooClose.Result, "최소 간격 8m 미만");
            Placement far = svc.EvaluateAt(world.SurfacePoint(world.Offset(dir, world.Config.build.minSpacing + 1f, Vector3.forward)), Vector3.forward, null, BuildingKind.LaunchPad);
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
        public void TheLaunchPadPrefab_IsSeparate_AimableAndToldApartFromTheOtherBuildingsByColourAndShape()
        {
            PrefabCatalog catalog = world.Catalog;
            GameObject pad = catalog.launchPadPrefab;
            Assert.IsNotNull(pad, "카탈로그에 발사대 프리팹");
            Assert.IsNotNull(pad.GetComponent<LaunchPad>());
            Assert.AreEqual(BuildingKind.LaunchPad, pad.GetComponent<Building>().Kind);
            Assert.IsNotNull(pad.GetComponent<CapsuleCollider>(), "조준용 콜라이더는 루트에 하나");
            Assert.AreSame(pad, world.Gm.Buildings.PrefabOf(BuildingKind.LaunchPad));
            Assert.AreSame(pad, catalog.GetBuildingPrefab(BuildingKind.LaunchPad));
            Assert.IsNotNull(catalog.rocketPrefab, "카탈로그에 비행 중 로켓 프리팹 (건물이 아니라 따로)");
            Assert.IsNotNull(catalog.rocketPrefab.GetComponent<Rocket>());
            Assert.IsNull(catalog.rocketPrefab.GetComponent<Building>(), "로켓은 건물이 아니다");
            Assert.AreNotSame(pad, catalog.rocketPrefab, "발사대와 로켓은 프리팹이 따로");
            Assert.IsEmpty(catalog.rocketPrefab.GetComponentsInChildren<Collider>(), "로켓에는 콜라이더가 없다 (조준 · 사격 · 카메라에 걸리지 않는다)");

            var others = new Dictionary<string, GameObject>
            {
                { "추출기 Lv1", catalog.GetExtractorPrefab(1) }, { "추출기 Lv2", catalog.GetExtractorPrefab(2) }, { "추출기 Lv3", catalog.GetExtractorPrefab(3) }, { "추출기 Lv4", catalog.GetExtractorPrefab(4) },
                { "추출기 Lv5", catalog.GetExtractorPrefab(5) }, { "포탑", catalog.turretPrefab }, { "미사일 발사대", catalog.missileLauncherPrefab }, { "레이저", catalog.laserPrefab },
                { "보호막 발생기", catalog.shieldGeneratorPrefab }, { "레이더", catalog.radarPrefab }, { "송전탑", catalog.pylonPrefab },
            };
            foreach (var kv in others) Assert.AreNotSame(pad, kv.Value, "건물마다 프리팹이 분리돼 있다: " + kv.Key);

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

            Color g = Glow(pad);
            // 하늘색(흰색 계열): 파랑이 가장 크고 초록이 그다음, 빨강이 중간 이상 (청록은 빨강이 거의 0, 파랑은 초록도 낮다)
            Assert.Greater(g.b, g.g, "파랑 > 초록");
            Assert.Greater(g.g, g.r, "초록 > 빨강");
            Assert.Greater(g.r, g.b * 0.4f, "빨강이 중간 이상: 청록(빨강 거의 0)이나 파랑(빨강 낮음)이 아니라 흰빛이 도는 하늘색");
            Assert.Greater(g.g, g.b * 0.7f, "초록도 높다: 파랑 발광(보호막)이 아니다");
            var distances = new List<string>();
            float nearest = float.MaxValue;
            string nearestName = "";
            foreach (var kv in others)
            {
                float d = Vector4.Distance(g, Glow(kv.Value));
                if (d < nearest) { nearest = d; nearestName = kv.Key; }
                Assert.Greater(d, 0.6f, "발광색이 " + kv.Key + " 와 멀다");
                distances.Add($"{kv.Key} {d:F2}");
            }

            // 발광 피크 1.8 이하 (톤맵이 없어 1 을 크게 넘으면 흰색으로 잘린다) - 발사대와 로켓 프리팹 모두
            foreach (GameObject prefab in new[] { pad, catalog.rocketPrefab })
            {
                foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>())
                {
                    Assert.LessOrEqual(r.sharedMaterial.GetColor("_EmissionColor").maxColorComponent, 1.8f + 1e-3f, prefab.name + "/" + r.name + " 발광 피크");
                }
            }
            Color rg = Glow(catalog.rocketPrefab);
            Assert.AreEqual(g.r, rg.r, 1e-3f, "로켓도 같은 하늘색 발광");
            Assert.AreEqual(g.b, rg.b, 1e-3f);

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
            string shapePad = Shape(pad);
            var shapes = others.ToDictionary(kv => kv.Key, kv => Shape(kv.Value));
            foreach (var kv in shapes) Assert.AreNotEqual(shapePad, kv.Value, "도형 구성이 " + kv.Key + " 와 다르다");
            string shapeRocket = Shape(catalog.rocketPrefab);

            // 구조: 납작한 실린더 받침 + 작은 기둥 4개 + 위에 얹은 로켓 모양 장식(실린더 몸통 + 구 코)
            Transform baseT = pad.transform.Find("Base"), body = pad.transform.Find("RocketBody"), nose = pad.transform.Find("RocketNose");
            Assert.IsNotNull(baseT);
            Assert.IsNotNull(body);
            Assert.IsNotNull(nose);
            Assert.Less(baseT.localScale.y * 2f, 0.5f, "받침은 납작하다 (높이 " + baseT.localScale.y * 2f + "m)");
            Assert.Greater(baseT.localScale.x, 4f, "받침은 넓다 (지름 " + baseT.localScale.x + "m)");
            int posts = 0;
            foreach (Transform t in pad.transform)
            {
                if (!t.name.StartsWith("Post")) continue;
                posts++;
                Assert.Less(t.localScale.x, 0.5f, "기둥은 가늘다");
                Assert.Greater(t.localScale.y * 2f, 1.5f, "기둥은 받침보다 높다");
            }
            Assert.AreEqual(4, posts, "작은 기둥 4개");
            Assert.Greater(nose.localPosition.y, body.localPosition.y, "로켓 장식의 코는 몸통 위");
            float top = nose.localPosition.y + nose.localScale.y * 0.5f;
            Assert.Less(top, 6f, "높이가 낮다 (꼭대기 " + top + "m)");
            float anchorY = pad.GetComponent<LaunchPad>().WireAnchorPosition.y - pad.transform.position.y;
            Assert.Greater(anchorY, top - 1e-3f, "전선 고정점은 꼭대기 위");
            Metric.Log($"발사대 구분: 발광색 ({g.r:F2}, {g.g:F2}, {g.b:F2}) 하늘색, 다른 건물과의 색 거리 " + string.Join(", ", distances) + $" (가장 가까운 것 {nearestName} {nearest:F2}, 모두 0.6 초과), 형태 발사대 [{shapePad}] (" + string.Join(", ", shapes.Select(kv => kv.Key + " [" + kv.Value + "]")) + $"), 로켓 [{shapeRocket}], 받침 지름 {baseT.localScale.x}m x 높이 {baseT.localScale.y * 2f}m, 기둥 {posts}개, 꼭대기 {top:F2}m, 모든 발광 피크 1.8 이하 (발사대 · 로켓 프리팹)");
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
            int meshes = prefab.GetComponentsInChildren<MeshFilter>().Length;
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
