using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 송신기/수신기의 건설 연동 (2차 9단계, 검증 (h)): 건설 메뉴 숫자 키 0(10번째) / 마이너스(11번째) (키 매핑 자체는 EditMode <c>RelayRulesAndTextTests</c> 의 <c>GameInput.NumberFromKeys</c> 시험) · 비용 200 · 간격 · 프리팹 분리(8 -> 10종)와 색 거리 0.5 이상 · 피크 1.8 이하 ·
    /// 형태 구분 · 연결선 재질 · 미리보기 · 조준 가능 · 소비전력 없음. 도구 휠 순환(12칸)은 <see cref="DefenseBuildPlayTests"/>, 소행성 위 건설은 <see cref="AsteroidBuildRulesPlayTests"/> 가 본다.
    /// </summary>
    public class TransmissionBuildPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create();

        [TearDown]
        public void TearDown() => world.Dispose();

        [UnityTest]
        public IEnumerator Keyboard_B_Then_0_And_Minus_SelectTheTransmitterAndReceiverTools_AClickBuildsThem_AndTheWireToolPairsThem()
        {
            var input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();
            world.Gm.Wallet.Add(2000);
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

            int[] keys = { 10, 11 };
            BuildTool[] tools = { BuildTool.Transmitter, BuildTool.Receiver };
            BuildingKind[] kinds = { BuildingKind.Transmitter, BuildingKind.Receiver };
            int[] costs = { world.Config.build.transmitterCost, world.Config.build.receiverCost };
            var placedBuildings = new List<Building>();
            for (int i = 0; i < 2; i++)
            {
                player.PlaceOnSurface(TestWorld.Dir(60f * (i + 1), 70f));
                yield return null;

                input.NumberPressed = keys[i];   // 0 키 -> 10, 마이너스 키 -> 11
                yield return null;
                input.NumberPressed = 0;
                Assert.AreEqual(tools[i], build.Tool, "숫자 키 " + (i == 0 ? "0" : "-"));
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
                Assert.AreEqual(kinds[i], placed.Kind);
                Assert.AreEqual(i == 0 ? typeof(Transmitter) : typeof(Receiver), placed.GetType());
                Assert.AreEqual(wallet - costs[i], world.Gm.Wallet.Amount, "비용 지불");
                Assert.AreEqual(200, wallet - world.Gm.Wallet.Amount);
                Assert.AreSame(world.Planet, placed.Body, "행성의 자식으로 세워진다");
                Assert.AreEqual(0, player.GetComponent<PistolWeapon>().ShotsFired, "설치 클릭으로 총이 나가면 안 된다");
                placedBuildings.Add(placed);

                input.CancelPressed = true; // 우클릭: 도구 취소
                yield return null;
                input.CancelPressed = false;
                Assert.AreEqual(BuildTool.None, build.Tool);
            }
            Assert.AreEqual(1, Transmitter.Transmitters.Count);
            Assert.AreEqual(1, Receiver.Receivers.Count);

            // 전선 도구(키 3)로 둘을 차례로 클릭하면 짝지어진다
            input.NumberPressed = 3;
            yield return null;
            input.NumberPressed = 0;
            Assert.AreEqual(BuildTool.Wire, build.Tool);
            build.HandleWireClick(placedBuildings[1]);
            build.HandleWireClick(placedBuildings[0]);
            var t = (Transmitter)placedBuildings[0];
            var r = (Receiver)placedBuildings[1];
            Assert.AreSame(r, t.Partner);
            Assert.AreSame(t, r.Partner);
            Assert.AreEqual(TransmissionState.Blocked, t.State, "서로 60도 떨어진 지표: 행성이 시야를 가린다");
            StringAssert.Contains("행성에 가림", world.Gm.ToastText);
            Metric.Log($"건설 메뉴 0 / -: 송신기 비용 {costs[0]} / 수신기 비용 {costs[1]} (자원 2150 시작 -> {world.Gm.Wallet.Amount}), 번호 키 0(=10) · 마이너스(=11) -> 유령 초록 -> 좌클릭 설치(행성의 자식) -> 우클릭 취소, 전선 도구로 두 건물을 차례로 클릭하면 짝지어짐 (상태 '{TransmissionMath.Label(t.State)}', 알림 '{world.Gm.ToastText}')");
        }

        [Test]
        public void TheRelayBuildingsAreRefusedBelowTheMinimumSpacing_AndWithoutEnoughResources()
        {
            BuildingService svc = world.Gm.Buildings;
            Vector3 dir = TestWorld.Dir(10f, 10f);
            foreach (BuildingKind kind in new[] { BuildingKind.Transmitter, BuildingKind.Receiver })
            {
                dir = TestWorld.Dir(10f + 40f * (int)kind, 10f);
                world.Gm.Wallet.Add(10000);
                Placement ok = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, kind);
                Assert.AreEqual(PlaceResult.Ok, ok.Result, kind.ToString());
                int cost = svc.CostOf(kind);
                Assert.AreEqual(200, cost);

                int wallet = world.Gm.Wallet.Amount;
                world.Gm.Wallet.TrySpend(wallet - (cost - 1)); // 비용보다 1 모자라게
                Placement poor = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, kind);
                Assert.AreEqual(PlaceResult.NotEnoughResources, poor.Result);
                Assert.IsNull(svc.Place(kind, poor));
                world.Gm.Wallet.Add(1);
                Building placed = svc.Place(kind, svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, kind));
                Assert.IsNotNull(placed);
                Assert.AreEqual(0, world.Gm.Wallet.Amount, "정확히 비용만큼 지불");

                world.Gm.Wallet.Add(10000);
                Placement tooClose = svc.EvaluateAt(world.SurfacePoint(world.Offset(dir, world.Config.build.minSpacing - 1f, Vector3.forward)), Vector3.forward, null, kind);
                Assert.AreEqual(PlaceResult.TooClose, tooClose.Result, "최소 간격 8m 미만");
                Placement far = svc.EvaluateAt(world.SurfacePoint(world.Offset(dir, world.Config.build.minSpacing + 1f, Vector3.forward)), Vector3.forward, null, kind);
                Assert.AreEqual(PlaceResult.Ok, far.Result);
            }
        }

        [Test]
        public void TheRelayBuildings_HaveNoPowerConsumptionOrProduction_AndAreNodesOfTheGridMath()
        {
            Transmitter t = world.SpawnTransmitter(TestWorld.Dir(30f, 30f));
            Receiver r = world.SpawnReceiver(TestWorld.Dir(80f, 10f));
            Extractor extractor = world.SpawnExtractor(TestWorld.Dir(120f, 10f), 3);
            Assert.AreEqual(0f, t.Production);
            Assert.AreEqual(0f, t.Consumption, "순수 중계 노드(송신기)");
            Assert.AreEqual(0f, r.Production);
            Assert.AreEqual(0f, r.Consumption, "순수 중계 노드(수신기)");
            world.Gm.Power.Refresh();
            Assert.AreEqual(extractor.Production, world.Gm.Power.TotalProduction, 1e-4f, "전체 생산은 추출기뿐");
            Assert.AreEqual(0f, world.Gm.Power.TotalConsumption, "전체 소비는 0 - 송수신기는 더하지 않는다");
            // 송수신기만 있는 망은 생산 0 / 소비 0 / 충족률 1
            PowerGrid g = world.Gm.Power.GetGrid(t);
            Assert.IsNotNull(g);
            Assert.AreEqual(0f, g.Production);
            Assert.AreEqual(0f, g.Consumption);
            Assert.AreEqual(1f, g.Satisfaction);
            Metric.Log($"송수신기 전력: 생산 {t.Production} / 소비 {t.Consumption} (순수 중계 노드), 송수신기 + 추출기 Lv3 가 있는 세계의 전체 생산 {world.Gm.Power.TotalProduction} / 소비 {world.Gm.Power.TotalConsumption}, 송신기만 있는 망 [생산 {g.Production} / 소비 {g.Consumption} / 충족률 {g.Satisfaction}]");
        }

        // ── 프리팹 / 색 / 형태 ──────────────────────────────────

        [Test]
        public void ThePrefabs_AreSeparate_Aimable_AndToldApartFromEveryOtherBuildingByColourAndShape()
        {
            PrefabCatalog catalog = world.Catalog;
            GameObject transmitter = catalog.transmitterPrefab, receiver = catalog.receiverPrefab;
            Assert.IsNotNull(transmitter, "카탈로그에 송신기 프리팹");
            Assert.IsNotNull(receiver, "카탈로그에 수신기 프리팹");
            Assert.IsNotNull(transmitter.GetComponent<Transmitter>());
            Assert.IsNotNull(receiver.GetComponent<Receiver>());
            Assert.AreEqual(BuildingKind.Transmitter, transmitter.GetComponent<Building>().Kind);
            Assert.AreEqual(BuildingKind.Receiver, receiver.GetComponent<Building>().Kind);
            Assert.IsNotNull(transmitter.GetComponent<CapsuleCollider>(), "조준용 콜라이더는 루트에 하나");
            Assert.IsNotNull(receiver.GetComponent<CapsuleCollider>());
            Assert.AreSame(transmitter, world.Gm.Buildings.PrefabOf(BuildingKind.Transmitter));
            Assert.AreSame(receiver, catalog.GetBuildingPrefab(BuildingKind.Receiver));
            Assert.AreNotSame(transmitter, receiver, "송신기와 수신기는 프리팹이 따로");

            var others = new Dictionary<string, GameObject>
            {
                { "추출기 Lv1", catalog.GetExtractorPrefab(1) }, { "추출기 Lv2", catalog.GetExtractorPrefab(2) }, { "추출기 Lv3", catalog.GetExtractorPrefab(3) }, { "추출기 Lv4", catalog.GetExtractorPrefab(4) },
                { "추출기 Lv5", catalog.GetExtractorPrefab(5) }, { "포탑", catalog.turretPrefab }, { "미사일 발사대", catalog.missileLauncherPrefab }, { "레이저", catalog.laserPrefab },
                { "보호막 발생기", catalog.shieldGeneratorPrefab }, { "레이더", catalog.radarPrefab }, { "송전탑", catalog.pylonPrefab }, { "로켓 발사대", catalog.launchPadPrefab },
            };
            foreach (var kv in others)
            {
                Assert.AreNotSame(transmitter, kv.Value, "건물마다 프리팹이 분리돼 있다: " + kv.Key);
                Assert.AreNotSame(receiver, kv.Value, "건물마다 프리팹이 분리돼 있다: " + kv.Key);
            }
            // 건물 종류 10개 모두 서로 다른 프리팹
            var all = System.Enum.GetValues(typeof(BuildingKind)).Cast<BuildingKind>().Select(k => world.Gm.Buildings.PrefabOf(k)).ToList();
            Assert.AreEqual(10, all.Count);
            Assert.AreEqual(10, all.Distinct().Count(), "건물 종류 10개가 서로 다른 프리팹 에셋 (8단계의 8종 -> 10종)");

            Color Glow(GameObject prefab)
            {
                Color best = Color.black;
                foreach (Renderer rend in prefab.GetComponentsInChildren<Renderer>())
                {
                    if (rend.name == BuildPreview.IgnoredPartName) continue;
                    Color e = rend.sharedMaterial.GetColor("_EmissionColor");
                    if (e.maxColorComponent > best.maxColorComponent) best = e;
                }
                return best;
            }

            Color gt = Glow(transmitter), gr = Glow(receiver);
            var distances = new List<string>();
            float nearestT = float.MaxValue, nearestR = float.MaxValue;
            string nearestTName = "", nearestRName = "";
            foreach (var kv in others)
            {
                float dt = Vector4.Distance(gt, Glow(kv.Value)), dr = Vector4.Distance(gr, Glow(kv.Value));
                if (dt < nearestT) { nearestT = dt; nearestTName = kv.Key; }
                if (dr < nearestR) { nearestR = dr; nearestRName = kv.Key; }
                Assert.GreaterOrEqual(dt, 0.5f, "송신기 발광색이 " + kv.Key + " 와 멀다");
                Assert.GreaterOrEqual(dr, 0.5f, "수신기 발광색이 " + kv.Key + " 와 멀다");
                distances.Add($"{kv.Key} {dt:F2}/{dr:F2}");
            }
            float between = Vector4.Distance(gt, gr);
            Assert.GreaterOrEqual(between, 0.5f, "송신기와 수신기도 서로 다른 색");

            // 발광 피크 1.8 이하 (톤맵이 없어 1 을 크게 넘으면 흰색으로 잘린다) - 두 프리팹의 모든 렌더러와 연결선 재질
            foreach (GameObject prefab in new[] { transmitter, receiver })
            {
                foreach (Renderer rend in prefab.GetComponentsInChildren<Renderer>())
                {
                    Assert.LessOrEqual(rend.sharedMaterial.GetColor("_EmissionColor").maxColorComponent, 1.8f + 1e-3f, prefab.name + "/" + rend.name + " 발광 피크");
                }
            }
            Color link = catalog.transmissionLinkMaterial.GetColor("_EmissionColor");
            Color wire = catalog.wireMaterial.GetColor("_EmissionColor");
            Color pylonLink = catalog.pylonLinkMaterial.GetColor("_EmissionColor");
            Assert.IsNotNull(catalog.transmissionLinkMaterial, "카탈로그에 연결선 재질");
            Assert.LessOrEqual(link.maxColorComponent, 1.8f + 1e-3f, "연결선 발광 피크");
            // 흰색으로 날아가지 않는다 (수정 라운드 11: 처음 상아색 (1.5, 1.43, 1.28) 은 세 채널이 모두 1 을 넘어 블룸에서 하얀 막대로 보였다):
            // 두 번째로 큰 채널이 1 미만이라 색조가 남고, 채도 (최대-최소)/최대 가 0.5 이상이다.
            float linkMax = link.maxColorComponent, linkMin = Mathf.Min(link.r, Mathf.Min(link.g, link.b));
            float linkMid = link.r + link.g + link.b - linkMax - linkMin;
            float linkSaturation = (linkMax - linkMin) / linkMax;
            Assert.Less(linkMid, 1f, "연결선 발광의 두 번째 채널이 1 미만 (아니면 블룸에서 하얗게 포화)");
            Assert.GreaterOrEqual(linkSaturation, 0.5f, "연결선 발광 채도 0.5 이상 (흰 선이 아니다)");
            Assert.LessOrEqual(world.Config.transmission.linkWidth, 0.15f, "연결선은 가늘다 (명세의 '가는 발광 선')");
            Assert.AreNotSame(catalog.transmissionLinkMaterial, catalog.wireMaterial);
            Assert.AreNotSame(catalog.transmissionLinkMaterial, catalog.pylonLinkMaterial);
            float linkToWire = Vector4.Distance(link, wire), linkToPylon = Vector4.Distance(link, pylonLink);
            Assert.GreaterOrEqual(linkToWire, 0.5f, "연결선은 전선(청록)과 다른 색");
            Assert.GreaterOrEqual(linkToPylon, 0.5f, "연결선은 송전탑 연결선(마젠타)과 다른 색");

            // 형태: 기본 도형(구/큐브/실린더) 조합이고 개수 구성이 서로, 그리고 다른 모든 건물과 다르다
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
            string shapeT = Shape(transmitter), shapeR = Shape(receiver);
            Assert.AreNotEqual(shapeT, shapeR, "송신기와 수신기의 도형 구성이 다르다");
            var shapes = others.ToDictionary(kv => kv.Key, kv => Shape(kv.Value));
            foreach (var kv in shapes)
            {
                Assert.AreNotEqual(shapeT, kv.Value, "송신기 도형 구성이 " + kv.Key + " 와 다르다");
                Assert.AreNotEqual(shapeR, kv.Value, "수신기 도형 구성이 " + kv.Key + " 와 다르다");
            }

            // 구조: 꼭대기가 안테나 높이(설정 6m)에 온다 (안테나 지점이 눈에 보이는 꼭대기)
            float antenna = world.Config.transmission.antennaHeight;
            float TopOf(GameObject prefab)
            {
                float top = 0f;
                foreach (MeshRenderer mr in prefab.GetComponentsInChildren<MeshRenderer>())
                {
                    Vector3 half = mr.GetComponent<MeshFilter>().sharedMesh.bounds.extents;
                    Transform tr = mr.transform;
                    float h = Mathf.Abs(tr.localScale.y) * half.y; // 회전 없는 도형이라 높이 반 = 스케일 x 메시 반
                    top = Mathf.Max(top, tr.localPosition.y + h);
                }
                return top;
            }
            float topT = TopOf(transmitter), topR = TopOf(receiver);
            Assert.That(topT, Is.EqualTo(antenna + 0.35f).Within(0.05f), "송신기 꼭대기 구의 중심이 안테나 높이, 꼭대기는 반지름 0.35m 위");
            Assert.That(topR, Is.EqualTo(antenna).Within(0.05f), "수신기 꼭대기 = 안테나 높이");
            Metric.Log($"송신기/수신기 구분: 발광색 송신기 ({gt.r:F2}, {gt.g:F2}, {gt.b:F2}) 레몬 / 수신기 ({gr.r:F2}, {gr.g:F2}, {gr.b:F2}) 장밋빛, 다른 건물과의 색 거리(송신기/수신기) " + string.Join(", ", distances) + $" (가장 가까운 것: 송신기 {nearestTName} {nearestT:F2} / 수신기 {nearestRName} {nearestR:F2}, 모두 0.5 이상), 송신기-수신기 색 거리 {between:F2}, 형태 송신기 [{shapeT}] / 수신기 [{shapeR}] ({string.Join(", ", shapes.Select(kv => kv.Key + " [" + kv.Value + "]"))}), 연결선 ({link.r:F2}, {link.g:F2}, {link.b:F2}) 은 전선 ({wire.r:F2}, {wire.g:F2}, {wire.b:F2}) 과 거리 {linkToWire:F2} · 송전탑 연결선 ({pylonLink.r:F2}, {pylonLink.g:F2}, {pylonLink.b:F2}) 과 거리 {linkToPylon:F2} (연결선 채도 {linkSaturation:F2}, 두 번째 채널 {linkMid:F2} < 1: 블룸에서 흰색으로 날아가지 않음, 굵기 {world.Config.transmission.linkWidth}m), 꼭대기 송신기 {topT:F2}m / 수신기 {topR:F2}m (안테나 높이 {antenna}m), 모든 발광 피크 1.8 이하, 프리팹 10종 모두 다른 에셋");
        }

        [Test]
        public void TheRelayBuildPreview_ShowsEveryPartOfThePrefab()
        {
            BuildingService svc = world.Gm.Buildings;
            world.Gm.Wallet.Add(1000);   // 자원이 모자라면 유령이 무효 색이 된다
            var lines = new List<string>();
            foreach (BuildingKind kind in new[] { BuildingKind.Transmitter, BuildingKind.Receiver })
            {
                GameObject prefab = svc.PrefabOf(kind);
                Placement ok = svc.EvaluateAt(world.SurfacePoint(TestWorld.Dir(10f, 10f)), Vector3.forward, null, kind);
                var preview = new BuildPreview();
                preview.Show(prefab, ok, world.Catalog);
                world.Track(preview.Root.gameObject);
                int meshes = prefab.GetComponentsInChildren<MeshFilter>().Length;
                Assert.AreEqual(meshes, preview.PartCount, kind + ": 유령에서 빼는 도형이 없다");
                Assert.AreSame(world.Catalog.previewValidMaterial, preview.CurrentMaterial);
                lines.Add($"{kind} 프리팹 {meshes} / 유령 {preview.PartCount}");
            }
            Metric.Log("송수신기 건설 미리보기 도형 수: " + string.Join(", ", lines) + " (뺀 도형 없음)");
        }

        [Test]
        public void TheRelayBuildings_CanBeAimedAt_FromTheInteractRange()
        {
            var lines = new List<string>();
            foreach (BuildingKind kind in new[] { BuildingKind.Transmitter, BuildingKind.Receiver })
            {
                Building b = world.SpawnBuilding(kind, TestWorld.Dir(30f + 90f * (int)kind, 60f));
                Vector3 up = b.transform.up;
                float range = world.Config.player.interactRange;
                Vector3 eye = b.transform.position + up * world.Config.player.eyeHeight + b.transform.forward * (range - 1f);
                Vector3 aim = b.transform.position + up * 2.5f;
                Assert.IsTrue(Hitscan.Cast(new Ray(eye, (aim - eye).normalized), range, null, out RaycastHit hit), kind.ToString());
                Assert.AreSame(b, hit.collider.GetComponentInParent<Building>(), "조준한 건물");
                Assert.LessOrEqual(Vector3.Distance(eye, hit.point), range, "interactRange 안");
                lines.Add($"{b.DisplayName} (맞은 거리 {hit.distance:F2}m)");
            }
            Metric.Log($"조준 가능: {string.Join(", ", lines)} (상호작용 거리 {world.Config.player.interactRange}m 안)");
        }
    }
}
