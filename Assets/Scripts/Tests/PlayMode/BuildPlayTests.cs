using System.Collections;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>건설: 최소 간격 / 표면 법선 정렬 / 비용 / 빨간 미리보기 / B·1·클릭 흐름 / 전선 도구 / U 업그레이드</summary>
    public class BuildPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create();

        [TearDown]
        public void TearDown() => world.Dispose();

        /// <summary>fromDir 에서 직선(현) 거리 chord 만큼 떨어진 지표 방향</summary>
        Vector3 PointAtChord(Vector3 fromDir, float chord, Vector3 tangentHint)
        {
            float angleDeg = 2f * Mathf.Asin(chord / (2f * world.Planet.Radius)) * Mathf.Rad2Deg;
            Vector3 up = fromDir.normalized;
            Vector3 heading = Vector3.ProjectOnPlane(tangentHint, up).normalized;
            return Quaternion.AngleAxis(angleDeg, Vector3.Cross(up, heading).normalized) * up;
        }

        [TestCase(BuildingKind.Extractor)]
        [TestCase(BuildingKind.Turret)]
        public void Placement_IsRefusedBelowTheFootprintDistance_AndAllowedFromIt(BuildingKind kind)
        {
            world.Fund(5000, 5000);
            // 에셋 연결 3단계: 전역 최소 간격 8m -> 기존 포탑과 새 건물의 점유 반경 합 + 여백 (추출기 Lv1 5.4 + 포탑 2.5 + 1.0 = 8.9m, 포탑 둘 = 6.0m)
            BuildConfig build = world.Config.build;
            float min = build.footprint.RadiusOf(BuildingKind.Turret) + build.footprint.RadiusOf(kind) + build.footprint.gap;
            Vector3 baseDir = TestWorld.Dir(20f, 30f);
            world.SpawnBuilding(BuildingKind.Turret, baseDir);

            var line = new StringBuilder();
            foreach ((float distance, bool valid) in new[] { (min * 0.5f, false), (min - 0.1f, false), (min + 0.1f, true), (min * 2f, true) })
            {
                Vector3 dir = PointAtChord(baseDir, distance, Vector3.up);
                Placement p = world.Gm.Buildings.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, kind);
                Assert.AreEqual(valid ? PlaceResult.Ok : PlaceResult.TooClose, p.Result, $"기존 건물과 {distance:F1}m (점유 반경 합 + 여백 {min:F1}m)");
                line.Append($"  {distance:F1}m:{(valid ? "가능" : "불가")}");
            }
            Metric.Log($"점유 반경 합 + 여백 {min:F1}m (기존 포탑 {build.footprint.RadiusOf(BuildingKind.Turret)} + 새 {kind} {build.footprint.RadiusOf(kind)} + 여백 {build.footprint.gap}){line}");
        }

        [Test]
        public void Placement_IsRefusedWhenTheSpotIsTooFarFromThePlayer()
        {
            float range = world.Config.build.buildRange;
            Vector3 playerPos = world.SurfacePoint(Vector3.up) + Vector3.up * world.Config.player.eyeHeight;

            Placement near = world.Gm.Buildings.EvaluateAt(
                world.SurfacePoint(world.Offset(Vector3.up, range * 0.4f, Vector3.forward)), Vector3.forward, playerPos, BuildingKind.Extractor);
            Placement far = world.Gm.Buildings.EvaluateAt(
                world.SurfacePoint(world.Offset(Vector3.up, range * 1.5f, Vector3.forward)), Vector3.forward, playerPos, BuildingKind.Extractor);

            Assert.AreEqual(PlaceResult.Ok, near.Result);
            Assert.AreEqual(PlaceResult.TooFar, far.Result);
        }

        [Test]
        public void Placement_StandsUpAlongTheSurfaceNormal_OnEverySideOfThePlanet()
        {
            world.Fund(5000, 5000); // 여섯 곳에 포탑을 세우므로 자원 걱정 없이
            Vector3[] directions =
            {
                TestWorld.Dir(100f, -20f), Vector3.up, Vector3.down, Vector3.right, Vector3.back,
                new Vector3(-1f, 0.4f, 0.7f).normalized,
            };
            float worstNormal = 0f, worstUp = 0f;

            foreach (Vector3 normal in directions)
            {
                Vector3 target = world.SurfacePoint(normal);
                Vector3 tangent = Vector3.ProjectOnPlane(Vector3.up, normal);
                if (tangent.sqrMagnitude < 1e-4f) tangent = Vector3.ProjectOnPlane(Vector3.right, normal);
                Vector3 origin = target + normal * 30f + tangent.normalized * 20f; // 비스듬히 위에서 내려다본다
                var ray = new Ray(origin, (target - origin).normalized);

                Placement p = world.Gm.Buildings.Evaluate(ray, null, Vector3.forward, BuildingKind.Turret);
                Assert.AreEqual(PlaceResult.Ok, p.Result);
                Assert.That(Vector3.Distance(p.Point, target), Is.LessThan(0.05f), "조준한 지표 점");
                float normalError = Vector3.Angle(p.Normal, normal);
                float upError = Vector3.Angle(p.Rotation * Vector3.up, normal);
                Assert.That(normalError, Is.LessThan(0.01f));
                Assert.That(upError, Is.LessThan(0.01f), "건물의 위쪽이 표면 법선과 일치");

                Building b = world.Gm.Buildings.Place(BuildingKind.Turret, p);
                Assert.IsNotNull(b);
                Assert.That(Vector3.Angle(b.transform.up, normal), Is.LessThan(0.01f));
                Assert.That(Vector3.Distance(b.transform.position, p.Point), Is.LessThan(1e-3f));
                Assert.AreSame(world.Planet.transform, b.transform.parent, "행성의 자식이라 자전을 따라 돈다");
                worstNormal = Mathf.Max(worstNormal, normalError);
                worstUp = Mathf.Max(worstUp, Vector3.Angle(b.transform.up, normal));
            }
            Metric.Log($"표면 법선 정렬: {directions.Length}개 방향(행성 반대편 포함) 설치 -> 법선 오차 최대 {worstNormal:F4}°, 건물 위쪽 오차 최대 {worstUp:F4}°");
        }

        [Test]
        public void Place_ChargesTheCost_AndRefusesWhenTheWalletIsEmpty()
        {
            BuildConfig cfg = world.Config.build;
            Wallet wallet = world.Gm.Wallet;
            BuildingService svc = world.Gm.Buildings;
            int start = wallet.Amount;
            ResourceCost startBalance = wallet.Balance;
            Assert.AreEqual(world.Config.economy.startingResources, start);
            // The new starter only buys T1 and wires. This transaction fixture explicitly adds one turret.
            world.Fund(217, 651);
            start = wallet.Amount; startBalance = wallet.Balance;

            Placement p1 = svc.EvaluateAt(world.SurfacePoint(TestWorld.Dir(0f, 0f)), Vector3.forward, null, BuildingKind.Extractor);
            Assert.IsNotNull(svc.Place(BuildingKind.Extractor, p1));
            Assert.AreEqual(start - cfg.extractorCost, wallet.Amount);
            Assert.AreEqual(startBalance - new ResourceCost(217, 434), wallet.Balance);

            Placement p2 = svc.EvaluateAt(world.SurfacePoint(TestWorld.Dir(60f, 0f)), Vector3.forward, null, BuildingKind.Turret);
            Assert.AreEqual(PlaceResult.Ok, p2.Result);
            Assert.IsNotNull(svc.Place(BuildingKind.Turret, p2));
            int left = start - cfg.extractorCost - cfg.turretCost;
            Assert.AreEqual(left, wallet.Amount);
            Assert.AreEqual(startBalance - new ResourceCost(434, 1085), wallet.Balance);

            // 시작 키트와 별개로 부족 경로는 비용보다 정확히 1 적은 잔고로 검사한다.
            world.LeaveShort(svc.CostOf(BuildingKind.Extractor));
            left = cfg.extractorCost - 1;

            Placement p3 = svc.EvaluateAt(world.SurfacePoint(TestWorld.Dir(120f, 0f)), Vector3.forward, null, BuildingKind.Extractor);
            Assert.AreEqual(PlaceResult.NotEnoughResources, p3.Result);
            Assert.IsNull(svc.Place(BuildingKind.Extractor, p3));
            Assert.AreEqual(left, wallet.Amount, "실패하면 자원이 줄지 않는다");
            Assert.AreEqual(2, Building.All.Count);
            Metric.Log($"건설 비용: 자원 {start} -> 추출기 -{cfg.extractorCost} -> 포탑 -{cfg.turretCost} -> {left} (남은 자원으로 추출기 {cfg.extractorCost}는 부족해 거부)");
        }

        [Test]
        public void Preview_IsGreenWhenValid_AndRedWhenInvalid()
        {
            BuildingService svc = world.Gm.Buildings;
            world.SetFunds(217, 651); // exact turret budget for the preview validity fixture
            GameObject prefab = svc.PrefabOf(BuildingKind.Turret);
            var preview = new BuildPreview();
            Vector3 dir = TestWorld.Dir(10f, 10f);

            Placement ok = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.Turret);
            Assert.AreEqual(PlaceResult.Ok, ok.Result);
            preview.Show(prefab, ok, world.Catalog);
            world.Track(preview.Root.gameObject);

            Assert.IsTrue(preview.IsVisible);
            Assert.AreSame(world.Catalog.previewValidMaterial, preview.CurrentMaterial);
            Assert.AreEqual(ModelPrefabChecks.DrawnMeshCount(prefab), preview.PartCount, "원본(그려지는 메시)과 같은 도형 구성");
            Assert.That(Vector3.Distance(preview.Root.position, ok.Point), Is.LessThan(1e-3f));

            world.SpawnBuilding(BuildingKind.Turret, dir); // 같은 자리에 이미 건물이 있다
            Placement bad = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, BuildingKind.Turret);
            Assert.AreEqual(PlaceResult.TooClose, bad.Result);
            preview.Show(prefab, bad, world.Catalog);
            Assert.AreSame(world.Catalog.previewInvalidMaterial, preview.CurrentMaterial);

            Color green = world.Catalog.previewValidMaterial.GetColor("_BaseColor");
            Color red = world.Catalog.previewInvalidMaterial.GetColor("_BaseColor");
            Assert.Greater(green.g, green.r + 0.3f, "유효 = 초록 계열");
            Assert.Greater(red.r, red.g + 0.3f, "불가 = 빨강 계열");

            preview.Hide();
            Assert.IsFalse(preview.IsVisible);
        }

        [UnityTest]
        public IEnumerator Keyboard_B_Then_1_Then_Click_PlacesAnExtractor_AndTheSameSpotIsThenRefused()
        {
            var input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var build = player.GetComponent<BuildController>();

            input.Look = new Vector2(0f, -450f); // 마우스를 아래로 -> 시점 45도 아래
            yield return null;
            input.Look = Vector2.zero;
            yield return null;

            input.BuildMenuPressed = true;
            yield return null;
            input.BuildMenuPressed = false;
            Assert.IsTrue(build.MenuOpen, "B: 건설 메뉴 열기");
            Assert.AreEqual(BuildTool.None, build.Tool);

            input.NumberPressed = 1;
            yield return null;
            input.NumberPressed = 0;
            Assert.AreEqual(BuildTool.Extractor, build.Tool);
            Assert.IsTrue(build.BlocksFire, "도구를 든 동안 좌클릭은 사격이 아니다");
            Assert.IsTrue(build.LastPlacement.IsValid, build.LastPlacement.Result.ToString());
            Assert.IsTrue(build.Preview.IsVisible);
            Assert.AreSame(world.Catalog.previewValidMaterial, build.Preview.CurrentMaterial, "미리보기: 초록");

            int walletBefore = world.Gm.Wallet.Amount;
            input.FirePressed = true;
            yield return null;
            input.FirePressed = false;
            Assert.AreEqual(1, Building.All.Count, "좌클릭: 설치");
            Assert.AreEqual(walletBefore - world.Config.build.extractorCost, world.Gm.Wallet.Amount, "자원 소모");
            Assert.AreEqual(0, player.GetComponent<PistolWeapon>().ShotsFired, "설치 클릭으로 총이 나가면 안 된다");

            // 같은 자리에 다시 -> 간격 규칙으로 거부, 미리보기는 빨강
            yield return null;
            Assert.AreEqual(PlaceResult.TooClose, build.LastPlacement.Result);
            Assert.AreSame(world.Catalog.previewInvalidMaterial, build.Preview.CurrentMaterial, "미리보기: 빨강");
            input.FirePressed = true;
            yield return null;
            input.FirePressed = false;
            Assert.AreEqual(1, Building.All.Count, "거부됐으니 건물이 늘지 않는다");
            Assert.AreEqual(walletBefore - world.Config.build.extractorCost, world.Gm.Wallet.Amount);

            // 우클릭: 도구 취소 -> 다시 우클릭: 메뉴 닫기
            input.CancelPressed = true;
            yield return null;
            input.CancelPressed = false;
            Assert.AreEqual(BuildTool.None, build.Tool);
            Assert.IsTrue(build.MenuOpen);
            input.CancelPressed = true;
            yield return null;
            input.CancelPressed = false;
            Assert.IsFalse(build.MenuOpen);
            Assert.IsFalse(build.Preview.IsVisible);
        }

        /// <summary>두 건물을 잇는 전선의 가운데 근처를 똑바로 바라보는 시선 광선 (우클릭 철거용). 선 옆 약 8m 떨어진 눈 높이 위치에서 곡선 위의 점 하나를 향한다.</summary>
        Ray RayAtTheMiddleOf(Building a, Building b)
        {
            var curve = new WireCurve(world.Planet, a.WireAnchorPosition, b.WireAnchorPosition, false, world.Config.wire, world.Config.fx.wireSegmentLength);
            Vector3 mid = curve.Point(curve.Segments / 2);
            Vector3 along = (b.WireAnchorPosition - a.WireAnchorPosition).normalized;
            Vector3 up = world.Planet.UpAt(mid);
            Vector3 side = Vector3.Cross(up, along).normalized;
            Vector3 eye = mid + up * 1.6f - along * 6f + side * 5f;
            return new Ray(eye, (mid - eye).normalized);
        }

        [Test]
        public void WireTool_FirstClickSelects_SecondClickConnects_ThenClickingAgainIsRefused_AndRightClickRemovesWithARefund()
        {
            // 3차 3단계: 전선은 길이 100m 이하 · 비용 25m 당 1 (올림) 이고, 이미 이어진 쌍을 다시 클릭해도 끊기지 않는다 (거부). 끊는 것은 우클릭 철거이고 지불액을 돌려준다.
            // (예전 시험은 2000m 이상 떨어진 쌍을 무료로 잇고 다시 클릭해 끊었다.)
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var build = player.GetComponent<BuildController>();
            Extractor a = world.SpawnExtractor(TestWorld.Dir(40f, 60f), 1, 1);
            Turret b = world.SpawnTurret(world.Offset(TestWorld.Dir(40f, 60f), 60f, Vector3.right));
            PowerNetwork net = world.Gm.Power;
            Wallet wallet = world.Gm.Wallet;
            int start = wallet.Amount;
            ResourceCost startBalance = wallet.Balance;

            WireCheck expected = world.Gm.Wiring.Check(a, b, out double length, out int cost);
            Assert.AreEqual(WireCheck.Ok, expected, "구성: 60m 안팎 거리는 이을 수 있다");
            Assert.That(length, Is.InRange(50.0, 75.0), "구성: 두 전선 고정점 사이 약 60m");
            Assert.AreEqual(33, cost, "50m 초과 75m 이하: ceil(3 x 217/20) = 나무 33");

            build.SelectTool(BuildTool.Wire);
            build.HandleWireClick(a);
            Assert.AreSame(a, build.WireFirst);
            Assert.IsFalse(net.IsLinked(a, b));
            Assert.AreEqual(start, wallet.Amount, "선택만으로는 지출이 없다");

            build.HandleWireClick(b);
            Assert.IsNull(build.WireFirst, "연결하면 선택이 풀린다");
            Assert.IsTrue(net.IsLinked(a, b), "두 건물을 클릭하면 연결");
            Assert.AreSame(a.Grid, b.Grid);
            Assert.AreEqual(start - cost, wallet.Amount, "전선 비용을 낸다");
            Assert.AreEqual(startBalance - new ResourceCost(cost, 0), wallet.Balance);
            Assert.AreEqual(cost, net.LinkBetween(a, b).Cost, "지불액은 전선에 저장된다");
            StringAssert.StartsWith("전선을 연결했습니다", world.Gm.ToastText);
            StringAssert.Contains("-나무 " + cost, world.Gm.ToastText, "알림에 비용이 보인다");

            // 이미 이어진 쌍을 다시 클릭: 끊기지 않고 거부 (선택은 그대로 둔다)
            build.HandleWireClick(a);
            build.HandleWireClick(b);
            Assert.IsTrue(net.IsLinked(a, b), "다시 클릭해도 끊기지 않는다");
            Assert.AreEqual(1, net.Links.Count);
            Assert.AreEqual(start - cost, wallet.Amount, "거부는 지출 0");
            StringAssert.Contains("이미 전선으로 이어져 있습니다", world.Gm.ToastText);
            Assert.AreSame(a, build.WireFirst, "거부되면 선택은 유지된다 (다른 건물을 다시 조준해 시도)");

            // 우클릭 (1): 선택 중이면 선택만 취소한다 - 전선은 그대로
            Ray onTheWire = RayAtTheMiddleOf(a, b);
            Assert.IsTrue(build.HandleWireCancel(onTheWire));
            Assert.IsNull(build.WireFirst);
            Assert.IsTrue(net.IsLinked(a, b), "첫 우클릭은 선택 취소뿐");

            // 우클릭 (2): 선택이 없고 전선을 가리키면 철거 + 환불
            Assert.IsTrue(build.HandleWireCancel(onTheWire));
            Assert.IsFalse(net.IsLinked(a, b), "가리킨 전선이 철거됐다");
            Assert.AreEqual(start, wallet.Amount, "지불액을 전액 돌려받는다");
            Assert.AreNotSame(a.Grid, b.Grid, "전선을 끊으면 망이 갈라진다");
            StringAssert.Contains("전선 환불 나무 +" + cost, world.Gm.ToastText);
            Assert.AreEqual(startBalance, wallet.Balance, "전선은 지불한 나무만 정확히 반환한다");

            // 우클릭 (3): 가리키는 전선이 없으면 아무 일도 없다 (호출한 쪽이 도구를 취소한다)
            Assert.IsFalse(build.HandleWireCancel(onTheWire));

            build.HandleWireClick(a);
            build.HandleWireClick(a);
            Assert.IsNull(build.WireFirst, "같은 건물을 두 번 클릭하면 선택 취소");
            Metric.Log($"전선 도구: 추출기 - 포탑 {length:F1}m 연결 비용 {cost} (자원 {start} -> {start - cost}), 같은 쌍 재클릭은 거부(끊기지 않음), 우클릭 1번 선택 취소 / 2번 철거 + 환불 ({start - cost} -> {wallet.Amount}) / 3번 아무 일 없음");
        }

        [UnityTest]
        public IEnumerator Pressing_U_WhileLookingAtAnExtractor_UpgradesIt()
        {
            var input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            Extractor extractor = world.SpawnExtractor(world.Offset(Vector3.up, 6f, player.transform.forward), 1, 1);
            world.Fund(500, 500);
            ResourceCost upgradeCost = extractor.NextUpgradeCost;
            int cost = upgradeCost.Total;

            yield return null;
            yield return null; // 카메라 배치 -> 조준 대상 갱신

            var interactor = player.GetComponent<PlayerInteractor>();
            Assert.AreSame(extractor, interactor.AimedBuilding, "정면 6m 앞의 추출기를 바라보고 있다");

            int before = world.Gm.Wallet.Amount;
            ResourceCost beforeBalance = world.Gm.Wallet.Balance;
            input.UpgradePressed = true;
            yield return null;
            input.UpgradePressed = false;

            var upgraded = (Extractor)Building.All.Single();
            Assert.AreSame(extractor, upgraded, "U 업그레이드는 제자리에서 진행한다");
            Assert.AreEqual(2, upgraded.Level);
            Assert.AreEqual(before - cost, world.Gm.Wallet.Amount);
            Assert.AreEqual(beforeBalance - upgradeCost, world.Gm.Wallet.Balance);
            Metric.Log($"U 업그레이드: Lv1 -> Lv{upgraded.Level}, 자원 {before} -> {world.Gm.Wallet.Amount} (-{cost})");
        }
    }
}
