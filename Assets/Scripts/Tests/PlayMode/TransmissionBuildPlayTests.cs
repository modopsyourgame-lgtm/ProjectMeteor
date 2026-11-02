using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 송신기/수신기의 건설 연동 (2차 9단계, 검증 (h)): 건설 메뉴 숫자 키 0(10번째) / 마이너스(11번째) (키 매핑 자체는 EditMode <c>RelayRulesAndTextTests</c> 의 <c>GameInput.NumberFromKeys</c> 시험) · 비용 200 · 간격 · 프리팹 분리(8 -> 10종, 3차 3단계에서 전선 기둥 3종이 더해져 13종)와 색 거리 0.5 이상 · 피크 1.8 이하 ·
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
        public IEnumerator Keyboard_B_Then_0_And_Minus_SelectTheTransmitterAndReceiverTools_AClickBuildsThem_AndShiftClickPairsThem()
        {
            var input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();
            world.SetFunds(868, 3472); // Two current relay prices; the test still pays through clicks.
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
                ResourceCost balanceBeforeBuild = world.Gm.Wallet.Balance;
                int count = Building.All.Count;
                input.FirePressed = true;
                yield return null;
                input.FirePressed = false;
                Assert.AreEqual(count + 1, Building.All.Count, "좌클릭: 설치");
                Building placed = Building.All.Last();
                Assert.AreEqual(kinds[i], placed.Kind);
                Assert.AreEqual(i == 0 ? typeof(Transmitter) : typeof(Receiver), placed.GetType());
                Assert.AreEqual(wallet - costs[i], world.Gm.Wallet.Amount, "비용 지불");
                Assert.AreEqual(balanceBeforeBuild - world.Gm.Buildings.CostOf(kinds[i]), world.Gm.Wallet.Balance, "나무·광석 각각 비용 지불");
                Assert.AreEqual(2170, wallet - world.Gm.Wallet.Amount);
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

            // 전선 도구(키 3)의 두 번째 클릭에 Shift 를 함께 눌러야 무선 짝짓기다 (일반 클릭은 유료 전선).
            input.NumberPressed = 3;
            yield return null;
            input.NumberPressed = 0;
            Assert.AreEqual(BuildTool.Wire, build.Tool);
            build.HandleWireClick(placedBuildings[1]);
            input.BoostHeld = true;
            build.HandleWireClick(placedBuildings[0], pairRelays: GameInput.BoostHeld);
            input.BoostHeld = false;
            var t = (Transmitter)placedBuildings[0];
            var r = (Receiver)placedBuildings[1];
            Assert.AreSame(r, t.Partner);
            Assert.AreSame(t, r.Partner);
            Assert.AreEqual(TransmissionState.Blocked, t.State, "서로 60도 떨어진 지표: 행성이 시야를 가린다");
            StringAssert.Contains("행성에 가림", world.Gm.ToastText);
            Metric.Log($"건설 메뉴 0 / -: 송신기 비용 {costs[0]} / 수신기 비용 {costs[1]} (자원 4340 시작 -> {world.Gm.Wallet.Amount}), 번호 키 0(=10) · 마이너스(=11) -> 유령 초록 -> 좌클릭 설치(행성의 자식) -> 우클릭 취소, 전선 도구로 첫 건물 선택 후 Shift+두 번째 클릭하면 짝지어짐 (상태 '{TransmissionMath.Label(t.State)}', 알림 '{world.Gm.ToastText}')");
        }

        [Test]
        public void TheRelayBuildingsAreRefusedBelowTheMinimumSpacing_AndWithoutEnoughResources()
        {
            BuildingService svc = world.Gm.Buildings;
            Vector3 dir = TestWorld.Dir(10f, 10f);
            foreach (BuildingKind kind in new[] { BuildingKind.Transmitter, BuildingKind.Receiver })
            {
                dir = TestWorld.Dir(10f + 40f * (int)kind, 10f);
                TestWorld.Fund(world.Gm.Wallet, 5000, 5000);
                Placement ok = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, kind);
                Assert.AreEqual(PlaceResult.Ok, ok.Result, kind.ToString());
                int cost = svc.CostOf(kind).Total;
                Assert.AreEqual(2170, cost);

                world.LeaveShort(svc.CostOf(kind)); // 광석만 정확히 1 부족하게
                Placement poor = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, kind);
                Assert.AreEqual(PlaceResult.NotEnoughResources, poor.Result);
                Assert.IsNull(svc.Place(kind, poor));
                TestWorld.Fund(world.Gm.Wallet, 0, 1);
                Building placed = svc.Place(kind, svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, kind));
                Assert.IsNotNull(placed);
                Assert.AreEqual(0, world.Gm.Wallet.Amount, "정확히 비용만큼 지불");

                TestWorld.Fund(world.Gm.Wallet, 5000, 5000);
                // 에셋 연결 3단계: 전역 최소 간격 8m -> 같은 종류 둘의 점유 반경 합 + 여백
                float min = svc.FootprintOf(kind) * 2f + world.Config.build.footprint.gap;
                Placement tooClose = svc.EvaluateAt(world.SurfacePoint(world.Offset(dir, min - 1f, Vector3.forward)), Vector3.forward, null, kind);
                Assert.AreEqual(PlaceResult.TooClose, tooClose.Result, kind + ": 점유 반경의 합 + 여백 " + min + "m 미만");
                Placement far = svc.EvaluateAt(world.SurfacePoint(world.Offset(dir, min + 1f, Vector3.forward)), Vector3.forward, null, kind);
                Assert.AreEqual(PlaceResult.Ok, far.Result);
            }
        }

        [Test]
        public void TheRelayBuildings_HaveNoPowerConsumptionOrProduction_AndAreNodesOfTheGridMath()
        {
            Transmitter t = world.SpawnTransmitter(TestWorld.Dir(30f, 30f));
            Receiver r = world.SpawnReceiver(TestWorld.Dir(80f, 10f));
            Extractor extractor = world.SpawnExtractor(TestWorld.Dir(120f, 10f), 1, 1);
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
        public void ThePrefabs_AreSeparate_Aimable_AndMadeOfTheArtModels()
        {
            PrefabCatalog catalog = world.Catalog;
            GameObject transmitter = catalog.transmitterPrefab, receiver = catalog.receiverPrefab;
            Assert.IsNotNull(transmitter, "카탈로그에 송신기 프리팹");
            Assert.IsNotNull(receiver, "카탈로그에 수신기 프리팹");
            Assert.IsNotNull(transmitter.GetComponent<Transmitter>());
            Assert.IsNotNull(receiver.GetComponent<Receiver>());
            Assert.AreSame(transmitter, world.Gm.Buildings.PrefabOf(BuildingKind.Transmitter));
            Assert.AreSame(receiver, catalog.GetBuildingPrefab(BuildingKind.Receiver));
            Assert.AreNotSame(transmitter, receiver, "송신기와 수신기는 프리팹이 따로");

            // 건물 종류 13개 모두 서로 다른 프리팹 (3차 3단계: 전선 기둥 Mk1 · Mk2 · Mk3 가 더해졌다. 기둥 셋은 같은 모델이지만 프리팹 에셋은 따로다)
            var all = System.Enum.GetValues(typeof(BuildingKind)).Cast<BuildingKind>().Select(k => world.Gm.Buildings.PrefabOf(k)).ToList();
            Assert.AreEqual(17, all.Count);
            Assert.AreEqual(17, all.Distinct().Count(), "본부 포함 건물17종은 모두 별도 프리팹 에셋");

            // 에셋 연결 2단계: 임시 도형 → 송신기/수신기 모델. 발광색 구분은 모델 구성(렌더러 · 삼각형 수 · 콜라이더 크기) 구분으로 바뀌었다 (송신기와 수신기도 서로 다르다).
            string shapeT = ModelPrefabChecks.AssertModelBuilding(transmitter, BuildingKind.Transmitter, ModelPrefabChecks.OthersOf(catalog, transmitter));
            string shapeR = ModelPrefabChecks.AssertModelBuilding(receiver, BuildingKind.Receiver, ModelPrefabChecks.OthersOf(catalog, receiver));
            Assert.AreNotEqual(shapeT, shapeR, "송신기와 수신기의 모델 구성이 다르다");

            // 연결선(코드로 그리는 가는 발광 선)은 그대로: 발광 피크 1.8 이하, 흰색으로 날아가지 않는 채도, 전선 · 송전탑 연결선과 다른 색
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

            // 구조: 루트 > Visual(회전 0) > 모델. 건물 옆 자동 전선 기둥은 없고 전선 고정점은 모델의 전원 단자 Socket_Power 다 (3차 3단계, 송수신기도 전선 1개). 안테나 지점(설정 antennaHeight)은 모델 높이 안에 있다.
            // (모델 높이는 8m, 설정 안테나 높이는 6m: 연결선은 마스트 중간의 접시 높이에서 나간다. 접시가 상대를 보게 하는 것은 4단계.)
            float antenna = world.Config.transmission.antennaHeight;
            var lines = new List<string>();
            foreach (GameObject prefab in new[] { transmitter, receiver })
            {
                Transform visual = prefab.transform.Find("Visual");
                Assert.IsNotNull(visual, prefab.name + ": 회전 0 인 부모(Visual) 아래에 모델");
                Assert.AreEqual(Quaternion.identity, visual.localRotation);
                Assert.IsNull(prefab.transform.Find("WirePole"), prefab.name + ": 건물 옆에 자동으로 서 있던 전선 기둥은 없어졌다 (3차 3단계)");
                Vector3 anchor = prefab.GetComponent<Building>().WireAnchorPosition - prefab.transform.position;
                Assert.AreEqual(1.755f, anchor.y, 0.05f, prefab.name + ": 전선 고정점 = 모델의 전원 단자 Socket_Power (높이 1.755m)");
                Assert.Less(new Vector2(anchor.x, anchor.z).magnitude, prefab.GetComponent<Building>().FootprintRadius, prefab.name + ": 전선 고정점이 점유 반경 안");
                var cap = prefab.GetComponent<CapsuleCollider>();
                Assert.IsNotNull(cap, prefab.name + ": 캡슐 콜라이더");
                Assert.Greater(antenna, 0f);
                Assert.LessOrEqual(antenna, cap.height, prefab.name + ": 안테나 높이(" + antenna + "m)가 모델 높이(" + cap.height + "m) 안");
                lines.Add($"{prefab.name} 캡슐 지름 {cap.radius * 2f:F2} x 높이 {cap.height:F2}m");
            }
            Metric.Log($"송신기/수신기 프리팹: 모델 송신기 [{shapeT}] / 수신기 [{shapeR}], {string.Join(", ", lines)}, 안테나 높이 설정 {antenna}m, 연결선 ({link.r:F2}, {link.g:F2}, {link.b:F2}) 은 전선 ({wire.r:F2}, {wire.g:F2}, {wire.b:F2}) 과 거리 {linkToWire:F2} · 송전탑 연결선 ({pylonLink.r:F2}, {pylonLink.g:F2}, {pylonLink.b:F2}) 과 거리 {linkToPylon:F2} (연결선 채도 {linkSaturation:F2}, 두 번째 채널 {linkMid:F2} < 1: 블룸에서 흰색으로 날아가지 않음, 굵기 {world.Config.transmission.linkWidth}m), 모든 발광 피크 1.8 이하, 프리팹 13종 모두 다른 에셋");
        }

        [Test]
        public void TheRelayBuildPreview_ShowsEveryPartOfThePrefab()
        {
            BuildingService svc = world.Gm.Buildings;
            world.SetFunds(434, 1736);   // 자원이 모자라면 유령이 무효 색이 된다
            var lines = new List<string>();
            foreach (BuildingKind kind in new[] { BuildingKind.Transmitter, BuildingKind.Receiver })
            {
                GameObject prefab = svc.PrefabOf(kind);
                Placement ok = svc.EvaluateAt(world.SurfacePoint(TestWorld.Dir(10f, 10f)), Vector3.forward, null, kind);
                var preview = new BuildPreview();
                preview.Show(prefab, ok, world.Catalog);
                world.Track(preview.Root.gameObject);
                int meshes = ModelPrefabChecks.DrawnMeshCount(prefab);   // 에셋 연결 6단계: 켜진(그려지는) 메시만 센다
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
