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

            input.NumberPressed = 7;
            yield return null;
            input.NumberPressed = 0;
            Assert.AreEqual(BuildTool.Radar, build.Tool, "숫자 키 7");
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
            Building placed = Building.All[Building.All.Count - 1];
            Assert.AreEqual(BuildingKind.Radar, placed.Kind);
            Assert.IsInstanceOf<Radar>(placed);
            Assert.AreEqual(wallet - world.Config.build.radarCost, world.Gm.Wallet.Amount, "비용 지불");
            Assert.AreSame(world.Planet, placed.Body, "행성의 자식으로 세워진다");
            Assert.AreEqual(0, player.GetComponent<PistolWeapon>().ShotsFired, "설치 클릭으로 총이 나가면 안 된다");
            Assert.AreEqual(1, Radar.Radars.Count);

            // 새 레이더는 전력이 없으면 기여 0, 추출기를 이으면 +1000
            var radar = (Radar)placed;
            Assert.IsTrue(radar.TryGetPlanetDirection(world.Planet, out Vector3 here));
            Assert.AreEqual(0f, radar.Efficiency);
            Assert.AreEqual(500.0, world.Gm.Detection.DetectionAltitudeAt(here), 1e-6, "전력 없는 레이더: 기여 없음");
            Extractor power = world.SpawnExtractor(world.Offset(here, 30f, Vector3.right), 5);
            world.Gm.Power.Connect(power, radar);
            Assert.AreEqual(1500.0, world.Gm.Detection.DetectionAltitudeAt(here), 1e-6, "전력을 이으면 +1000");

            input.CancelPressed = true; // 우클릭: 도구 취소
            yield return null;
            input.CancelPressed = false;
            Assert.AreEqual(BuildTool.None, build.Tool);
            Metric.Log($"건설 메뉴 7: 레이더 비용 {world.Config.build.radarCost} (자원 1150 시작 -> {world.Gm.Wallet.Amount}), 번호 키 7 -> 유령 초록 -> 좌클릭 설치 -> 우클릭 취소, 설치 직후(전력 없음) 탐지 고도 500m -> 추출기 Lv5 연결 1500m");
        }

        [Test]
        public void TheRadarIsRefusedBelowTheMinimumSpacing_AndWithoutEnoughResources()
        {
            BuildingService svc = world.Gm.Buildings;
            Vector3 dir = TestWorld.Dir(10f, 10f);
            world.Gm.Wallet.Add(10000);
            Placement ok = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.Radar);
            Assert.AreEqual(PlaceResult.Ok, ok.Result);
            int cost = svc.CostOf(BuildingKind.Radar);
            Assert.AreEqual(world.Config.build.radarCost, cost);

            int wallet = world.Gm.Wallet.Amount;
            world.Gm.Wallet.TrySpend(wallet - (cost - 1)); // 비용보다 1 모자라게
            Placement poor = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.Radar);
            Assert.AreEqual(PlaceResult.NotEnoughResources, poor.Result);
            Assert.IsNull(svc.Place(BuildingKind.Radar, poor));
            world.Gm.Wallet.Add(1);
            Building placed = svc.Place(BuildingKind.Radar, svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.Radar));
            Assert.IsNotNull(placed);
            Assert.AreEqual(0, world.Gm.Wallet.Amount, "정확히 비용만큼 지불");

            world.Gm.Wallet.Add(10000);
            Placement tooClose = svc.EvaluateAt(world.SurfacePoint(world.Offset(dir, world.Config.build.minSpacing - 1f, Vector3.forward)), Vector3.forward, null, BuildingKind.Radar);
            Assert.AreEqual(PlaceResult.TooClose, tooClose.Result, "최소 간격 8m 미만");
            Placement far = svc.EvaluateAt(world.SurfacePoint(world.Offset(dir, world.Config.build.minSpacing + 1f, Vector3.forward)), Vector3.forward, null, BuildingKind.Radar);
            Assert.AreEqual(PlaceResult.Ok, far.Result);
        }

        [Test]
        public void TheRadarPrefab_IsSeparate_AimableAndToldApartFromTheOtherBuildingsByColourAndShape()
        {
            PrefabCatalog catalog = world.Catalog;
            GameObject radar = catalog.radarPrefab;
            Assert.IsNotNull(radar, "카탈로그에 레이더 프리팹");
            Assert.IsNotNull(radar.GetComponent<Radar>());
            Assert.AreEqual(BuildingKind.Radar, radar.GetComponent<Building>().Kind);
            Assert.IsNotNull(radar.GetComponent<CapsuleCollider>(), "조준용 콜라이더는 루트에 하나");
            Assert.AreSame(radar, world.Gm.Buildings.PrefabOf(BuildingKind.Radar));

            var others = new Dictionary<string, GameObject>
            {
                { "추출기 Lv1", catalog.GetExtractorPrefab(1) }, { "추출기 Lv5", catalog.GetExtractorPrefab(5) }, { "포탑", catalog.turretPrefab },
                { "미사일 발사대", catalog.missileLauncherPrefab }, { "레이저", catalog.laserPrefab }, { "보호막 발생기", catalog.shieldGeneratorPrefab },
            };
            foreach (var kv in others) Assert.AreNotSame(radar, kv.Value, "건물마다 프리팹이 분리돼 있다: " + kv.Key);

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

            Color g = Glow(radar);
            // 연두/황록: 초록이 최대, 빨강은 그 절반쯤~거의 같음, 파랑은 거의 없음
            Assert.Greater(g.g, g.r * 1.1f, "초록 우세");
            Assert.Greater(g.r, g.g * 0.35f, "빨강도 있다(청록과 구분)");
            Assert.Less(g.b, g.g * 0.12f, "파랑은 거의 없다(청록/파랑과 구분)");
            Color missile = Glow(catalog.missileLauncherPrefab), laser = Glow(catalog.laserPrefab), shield = Glow(catalog.shieldGeneratorPrefab);
            Assert.Greater(Vector4.Distance(g, missile), 0.8f, "미사일 주황과 멀다");
            Assert.Greater(Vector4.Distance(g, laser), 0.8f, "레이저 청록과 멀다");
            Assert.Greater(Vector4.Distance(g, shield), 0.8f, "보호막 파랑과 멀다");
            float toLv1 = Vector4.Distance(g, Glow(catalog.GetExtractorPrefab(1))), toLv5 = Vector4.Distance(g, Glow(catalog.GetExtractorPrefab(5)));
            Assert.Greater(toLv1, 0.4f, "추출기 Lv1(초록)과도 색이 다르다");
            Assert.Greater(toLv5, 0.4f, "추출기 Lv5(금색)와도 색이 다르다");

            // 발광 피크 1.8 이하 (톤맵이 없어 1 을 크게 넘으면 흰색으로 잘린다) - 레이더 프리팹과 낙하 지점 표시 프리팹
            foreach (GameObject prefab in new[] { radar, catalog.impactMarkerPrefab })
            {
                foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>())
                {
                    Assert.LessOrEqual(r.sharedMaterial.GetColor("_EmissionColor").maxColorComponent, 1.8f + 1e-3f, prefab.name + "/" + r.name + " 발광 피크");
                }
            }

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
            string shapeRadar = Shape(radar);
            var shapes = others.ToDictionary(kv => kv.Key, kv => Shape(kv.Value));
            foreach (var kv in shapes) Assert.AreNotEqual(shapeRadar, kv.Value, "도형 구성이 " + kv.Key + " 와 다르다");
            Metric.Log($"레이더 구분: 발광색 ({g.r:F2}, {g.g:F2}, {g.b:F2}) 연두/황록, 미사일 ({missile.r:F2}, {missile.g:F2}, {missile.b:F2}) 과 거리 {Vector4.Distance(g, missile):F2} / 레이저 ({laser.r:F2}, {laser.g:F2}, {laser.b:F2}) {Vector4.Distance(g, laser):F2} / 보호막 ({shield.r:F2}, {shield.g:F2}, {shield.b:F2}) {Vector4.Distance(g, shield):F2} / 추출기 Lv1 {toLv1:F2} · Lv5 {toLv5:F2}, 형태 레이더 [{shapeRadar}] (" + string.Join(", ", shapes.Select(kv => kv.Key + " [" + kv.Value + "]")) + "), 모든 발광 피크 1.8 이하 (레이더 프리팹과 낙하 지점 표시 프리팹)");
        }

        [Test]
        public void TheRadarBuildPreview_ShowsEveryPartOfThePrefab()
        {
            BuildingService svc = world.Gm.Buildings;
            GameObject prefab = svc.PrefabOf(BuildingKind.Radar);
            Placement ok = svc.EvaluateAt(world.SurfacePoint(TestWorld.Dir(10f, 10f)), Vector3.forward, null, BuildingKind.Radar);
            var preview = new BuildPreview();
            preview.Show(prefab, ok, world.Catalog);
            world.Track(preview.Root.gameObject);
            int meshes = prefab.GetComponentsInChildren<MeshFilter>().Length;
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
