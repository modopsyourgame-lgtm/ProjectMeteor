using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 신규 방어시설 3종(2차 4단계)의 건설 연동: 건설 메뉴 4·5·6 / 휠 순환 / 비용 / 간격 / 프리팹 분리와 색·형태 구분 / 미리보기 / 조준 가능.
    /// </summary>
    public class DefenseBuildPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create();

        [TearDown]
        public void TearDown() => world.Dispose();

        static readonly BuildingKind[] NewKinds = { BuildingKind.MissileLauncher, BuildingKind.Laser, BuildingKind.ShieldGenerator };

        static System.Type ComponentOf(BuildingKind kind)
        {
            switch (kind)
            {
                case BuildingKind.MissileLauncher: return typeof(MissileLauncher);
                case BuildingKind.NukeSilo: return typeof(NukeSilo);
                case BuildingKind.Laser: return typeof(Laser);
                case BuildingKind.ShieldGenerator: return typeof(ShieldGenerator);
                case BuildingKind.Turret: return typeof(Turret);
                case BuildingKind.Radar: return typeof(Radar);
                case BuildingKind.Pylon: return typeof(Pylon);
                case BuildingKind.LaunchPad: return typeof(LaunchPad);
                case BuildingKind.Transmitter: return typeof(Transmitter);
                case BuildingKind.Receiver: return typeof(Receiver);
                case BuildingKind.Headquarters: return typeof(Headquarters);
                case BuildingKind.WirePoleMk1:
                case BuildingKind.WirePoleMk2:
                case BuildingKind.WirePoleMk3: return typeof(WirePole);   // 3차 3단계: 전선 기둥 Mk1~Mk3 는 같은 컴포넌트 (등급만 다르다)
                default: return typeof(Extractor);
            }
        }

        // ── 건설 메뉴 ───────────────────────────────────────────

        [UnityTest]
        public IEnumerator Keyboard_B_Then_4_5_6_SelectsTheNewTools_AndAClickBuildsThem()
        {
            var input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();
            world.SetFunds(652, 3363); // exact combined missile + laser + shield budget for three paid input clicks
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

            int[] keys = { 4, 5, 6 };
            BuildTool[] tools = { BuildTool.MissileLauncher, BuildTool.Laser, BuildTool.ShieldGenerator };
            var lines = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                // 건물마다 멀리 떨어진 지표로 옮겨 서서 아래를 본다 (건물 간격 8m)
                player.PlaceOnSurface(TestWorld.Dir(60f * (i + 1), 70f));
                yield return null;

                input.NumberPressed = keys[i];
                yield return null;
                input.NumberPressed = 0;
                Assert.AreEqual(tools[i], build.Tool, "숫자 키 " + keys[i]);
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
                Building placed = Building.All[Building.All.Count - 1];
                Assert.AreEqual(NewKinds[i], placed.Kind);
                Assert.IsInstanceOf(ComponentOf(NewKinds[i]), placed);
                Assert.AreEqual(wallet - world.Gm.Buildings.CostOf(NewKinds[i]).Total, world.Gm.Wallet.Amount, "비용 지불");
                Assert.AreEqual(beforeBalance - world.Gm.Buildings.CostOf(NewKinds[i]), world.Gm.Wallet.Balance);
                Assert.AreSame(world.Planet, placed.Body, "행성의 자식으로 세워진다");
                Assert.AreEqual(0, player.GetComponent<PistolWeapon>().ShotsFired, "설치 클릭으로 총이 나가면 안 된다");
                lines.Add($"{placed.DisplayName} 비용 {wallet - world.Gm.Wallet.Amount}");

                input.CancelPressed = true; // 우클릭: 도구 취소
                yield return null;
                input.CancelPressed = false;
                Assert.AreEqual(BuildTool.None, build.Tool);
            }
            Metric.Log("건설 메뉴 4·5·6: " + string.Join(" / ", lines) + " (나무 652 / 광석 3363 시작, 번호 키로 도구 선택 -> 유령 초록 -> 좌클릭 설치 -> 우클릭 취소)");
        }

        [UnityTest]
        public IEnumerator TheMouseWheel_CyclesThroughAllTools_InMenuOrder()
        {
            var input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var build = player.GetComponent<BuildController>();
            yield return null;
            build.OpenMenu();

            var seen = new List<BuildTool> { build.Tool };
            for (int i = 0; i < 18; i++)
            {
                input.Scroll = -1f; // 아래로 한 칸 = 다음 도구
                yield return null;
                input.Scroll = 0f;
                seen.Add(build.Tool);
            }
            BuildTool[] expected =
            {
                BuildTool.None, BuildTool.Extractor, BuildTool.Turret, BuildTool.Wire,
                BuildTool.MissileLauncher, BuildTool.Laser, BuildTool.ShieldGenerator, BuildTool.Radar, BuildTool.Pylon, BuildTool.LaunchPad,
                BuildTool.Transmitter, BuildTool.Receiver, BuildTool.WirePoleMk1, BuildTool.WirePoleMk2, BuildTool.WirePoleMk3, BuildTool.NukeSilo, BuildTool.ExtractorTier2, BuildTool.ExtractorTier3, BuildTool.None,
            };
            CollectionAssert.AreEqual(expected, seen, "휠을 아래로 15번: 없음 -> 추출기 -> 포탑 -> 전선 -> 미사일 -> 레이저 -> 보호막 -> 레이더 -> 송전탑 -> 로켓 발사대 -> 송신기 -> 수신기 -> 기둥 Mk1 -> Mk2 -> Mk3 -> (한 바퀴) 없음 (3차 3단계: 도구 14개 + 없음 = 15칸)");

            input.Scroll = 1f; // 위로 한 칸 = 이전 도구
            yield return null;
            input.Scroll = 0f;
            Assert.AreEqual(BuildTool.ExtractorTier3, build.Tool, "없음에서 위로 한 칸은 마지막 도구 (5단계에서 보호막 -> 레이더, 6단계에서 레이더 -> 송전탑, 8단계에서 송전탑 -> 로켓 발사대, 9단계에서 로켓 발사대 -> 수신기, 3차 3단계에서 수신기 -> 전선 기둥 Mk3)");
            Metric.Log("건설 도구 휠 순환: " + string.Join(" -> ", seen) + " / 위로 한 칸: " + build.Tool);
        }

        // ── 비용 / 간격 / 프리팹 ────────────────────────────────

        [Test]
        public void CostsAndPrefabs_AreWiredForAllKinds()
        {
            BuildingService svc = world.Gm.Buildings;
            BuildConfig cfg = world.Config.build;
            Assert.AreEqual(cfg.extractorCost, svc.CostOf(BuildingKind.Extractor).Total);
            Assert.AreEqual(cfg.turretCost, svc.CostOf(BuildingKind.Turret).Total);
            Assert.AreEqual(cfg.missileLauncherCost, svc.CostOf(BuildingKind.MissileLauncher).Total);
            Assert.AreEqual(cfg.laserCost, svc.CostOf(BuildingKind.Laser).Total);
            Assert.AreEqual(cfg.shieldGeneratorCost, svc.CostOf(BuildingKind.ShieldGenerator).Total);
            Assert.AreEqual(cfg.radarCost, svc.CostOf(BuildingKind.Radar).Total, "5단계: 레이더");
            Assert.AreEqual(cfg.pylonCost, svc.CostOf(BuildingKind.Pylon).Total, "6단계: 송전탑");
            Assert.AreEqual(cfg.launchPadCost, svc.CostOf(BuildingKind.LaunchPad).Total, "8단계: 로켓 발사대");
            Assert.AreEqual(cfg.transmitterCost, svc.CostOf(BuildingKind.Transmitter).Total, "9단계: 송신기");
            Assert.AreEqual(cfg.receiverCost, svc.CostOf(BuildingKind.Receiver).Total, "9단계: 수신기");
            Assert.AreEqual(cfg.wirePoleMk1Cost, svc.CostOf(BuildingKind.WirePoleMk1).Total, "3차 3단계: 전선 기둥 Mk1");
            Assert.AreEqual(cfg.wirePoleMk2Cost, svc.CostOf(BuildingKind.WirePoleMk2).Total, "전선 기둥 Mk2");
            Assert.AreEqual(cfg.wirePoleMk3Cost, svc.CostOf(BuildingKind.WirePoleMk3).Total, "전선 기둥 Mk3");
            Assert.AreEqual(new[] { 651, 868, 1302, 1085, 1628, 977, 760, 1085, 2170, 2170, 217, 434, 760 },
                new[] { cfg.extractorCost, cfg.turretCost, cfg.missileLauncherCost, cfg.laserCost, cfg.shieldGeneratorCost, cfg.radarCost, cfg.pylonCost, cfg.launchPadCost, cfg.transmitterCost, cfg.receiverCost, cfg.wirePoleMk1Cost, cfg.wirePoleMk2Cost, cfg.wirePoleMk3Cost });
            Assert.Less(cfg.wirePoleMk1Cost, cfg.wirePoleMk2Cost, "건설 비용 Mk1 < Mk2");
            Assert.Less(cfg.wirePoleMk2Cost, cfg.wirePoleMk3Cost, "Mk2 < Mk3");

            var expectedPairs = new[] { new ResourceCost(217,434), new ResourceCost(217,651), new ResourceCost(217,1085), new ResourceCost(109,976), new ResourceCost(326,1302), new ResourceCost(326,651), new ResourceCost(543,217), new ResourceCost(651,434), new ResourceCost(434,1736), new ResourceCost(434,1736), new ResourceCost(163,54), new ResourceCost(326,108), new ResourceCost(543,217), new ResourceCost(1085,5425), new ResourceCost(868,1736), new ResourceCost(2604,5208), ResourceCost.Zero };
            var prefabs = new List<GameObject>();
            foreach (BuildingKind kind in System.Enum.GetValues(typeof(BuildingKind)))
            {
                Assert.AreEqual(expectedPairs[(int)kind], svc.CostOf(kind), kind + ": 나무/광석 재분배표");
                GameObject prefab = svc.PrefabOf(kind);
                Assert.IsNotNull(prefab, kind + " 프리팹");
                Assert.IsNotNull(prefab.GetComponent(ComponentOf(kind)), kind + " 프리팹의 컴포넌트");
                Assert.AreEqual(kind, prefab.GetComponent<Building>().Kind);
                Assert.AreEqual(1, prefab.GetComponents<Collider>().Length, kind + ": 조준용 콜라이더는 루트에 하나 (모델 크기에 맞춘 박스/캡슐)");
                Assert.IsNull(prefab.GetComponentInChildren<MeshCollider>(true), kind + ": 메시 콜라이더 없음");
                prefabs.Add(prefab);
            }
            Assert.AreEqual(prefabs.Count, prefabs.Distinct().Count(), "본부 포함 건물17종마다 프리팹이 분리돼 있다 - 전선 기둥 Mk1~Mk3 도 등급마다 따로");
            Assert.IsNotNull(world.Catalog.missilePrefab.GetComponent<Missile>(), "미사일 프리팹");
            Assert.AreNotSame(prefabs[1], world.Catalog.missilePrefab);

            // 신규 방어시설의 설치 비용은 현재 포탑(868)과 비슷한 수준 (0.5배 ~ 2배)
            foreach (BuildingKind kind in NewKinds)
            {
                float ratio = svc.CostOf(kind).Total / (float)cfg.turretCost;
                Assert.That(ratio, Is.InRange(0.5f, 2f), kind + " 비용 / 포탑 비용");
            }
            Metric.Log($"건설 비용: 추출기 {cfg.extractorCost} / 포탑 {cfg.turretCost} / 미사일 발사대 {cfg.missileLauncherCost} / 레이저 {cfg.laserCost} / 보호막 발생기 {cfg.shieldGeneratorCost}, 프리팹 {prefabs.Count}개 모두 다른 에셋 ({string.Join(", ", prefabs.Select(p => p.name))}) + 미사일 {world.Catalog.missilePrefab.name}");
        }

        [Test]
        public void NewFacilities_AreRefusedBelowTheMinimumSpacing_AndRefusedWithoutEnoughResources()
        {
            BuildingService svc = world.Gm.Buildings;
            Vector3 dir = TestWorld.Dir(10f, 10f);
            foreach (BuildingKind kind in NewKinds)
            {
                world.Fund(5000, 5000);
                Placement ok = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, kind);
                Assert.AreEqual(PlaceResult.Ok, ok.Result, kind.ToString());

                int cost = svc.CostOf(kind).Total;
                ResourceCost missing = world.LeaveShort(svc.CostOf(kind)); // 광석만 1 부족하게
                Assert.AreEqual(cost - 1, world.Gm.Wallet.Amount);
                Placement poor = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, kind);
                Assert.AreEqual(PlaceResult.NotEnoughResources, poor.Result, kind + ": 비용 " + cost + " 보다 1 모자람");
                Assert.IsNull(svc.Place(kind, poor));
                TestWorld.Fund(world.Gm.Wallet, missing.Wood, missing.Ore);
                Placement exact = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, kind);
                Assert.AreEqual(PlaceResult.Ok, exact.Result, kind + ": 비용과 같으면 가능");
                ResourceCost exactBalance = world.Gm.Wallet.Balance;
                Building placed = svc.Place(kind, exact);
                Assert.AreEqual(svc.CostOf(kind), exactBalance);
                Assert.IsNotNull(placed);
                Assert.AreEqual(0, world.Gm.Wallet.Amount, "정확히 비용만큼 지불");
                Assert.AreEqual(ResourceCost.Zero, world.Gm.Wallet.Balance);

                world.Fund(5000, 5000);
                // 에셋 연결 3단계: 전역 최소 간격 8m -> 같은 종류 둘의 점유 반경 합 + 여백
                float min = svc.FootprintOf(kind) * 2f + world.Config.build.footprint.gap;
                Placement tooClose = svc.EvaluateAt(world.SurfacePoint(world.Offset(dir, min - 1f, Vector3.forward)), Vector3.forward, null, kind);
                Assert.AreEqual(PlaceResult.TooClose, tooClose.Result, kind + ": 점유 반경의 합 + 여백 " + min + "m 미만");
                Placement far = svc.EvaluateAt(world.SurfacePoint(world.Offset(dir, min + 1f, Vector3.forward)), Vector3.forward, null, kind);
                Assert.AreEqual(PlaceResult.Ok, far.Result, kind + ": 점유 반경의 합 + 여백 이상");
                placed.Break();
            }
        }

        [Test]
        public void TheThreePrefabs_AreToldApartByTheirModels_AndKeepTheEmissionPeakRule()
        {
            // 에셋 연결 2단계: 임시 도형 시절에는 발광색(주황/청록/파랑)과 도형 구성으로 구분했지만, 아트 모델은 모두 같은 공유 재질 4종(청록 발광 포함)을 쓴다.
            // 구분은 모델의 모양으로 한다: 서로 다른 메시 집합(렌더러 수 · 삼각형 수)과 서로 다른 바닥 크기.
            PrefabCatalog catalog = world.Catalog;
            GameObject missile = catalog.missileLauncherPrefab, laser = catalog.laserPrefab, shield = catalog.shieldGeneratorPrefab;

            string Shape(GameObject prefab)
            {
                int parts = 0, tris = 0;
                foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>())
                {
                    if (mf.name == BuildPreview.IgnoredPartName) continue; // 돔은 따로 본다
                    parts++;
                    for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) tris += (int)(mf.sharedMesh.GetSubMesh(s).indexCount / 3);
                }
                Vector3 size = prefab.GetComponent<CapsuleCollider>() != null
                    ? new Vector3(prefab.GetComponent<CapsuleCollider>().radius * 2f, prefab.GetComponent<CapsuleCollider>().height, 0f)
                    : prefab.GetComponent<BoxCollider>().size;
                return $"렌더러 {parts} / 삼각형 {tris} / 콜라이더 {size.x:F2}x{size.y:F2}";
            }
            string shapeM = Shape(missile), shapeL = Shape(laser), shapeS = Shape(shield), shapeT = Shape(catalog.turretPrefab);
            Assert.AreEqual(4, new[] { shapeM, shapeL, shapeS, shapeT }.Distinct().Count(), "메시 구성과 크기가 서로 다르다 (포탑 포함)");

            // 모든 슬롯의 발광 피크 1.8 이하 (톤맵이 없어 1 을 크게 넘으면 흰색으로 잘린다)
            foreach (GameObject prefab in new[] { missile, laser, shield, catalog.missilePrefab })
            {
                foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>())
                {
                    if (r is LineRenderer || r is TrailRenderer) continue;
                    foreach (Material m in r.sharedMaterials)
                    {
                        Assert.LessOrEqual(m.GetColor("_EmissionColor").maxColorComponent, 1.8f + 1e-3f, prefab.name + "/" + r.name + " 발광 피크");
                    }
                }
            }

            Metric.Log($"신규 시설 구분(모델): 미사일 발사대 [{shapeM}] / 레이저 [{shapeL}] / 보호막 발생기 [{shapeS}] / 포탑 [{shapeT}], 모든 발광 피크 1.8 이하 (구분은 공유 재질의 발광색이 아니라 모델 모양으로 한다)");
        }

        [Test]
        public void TheShieldDome_IsInThePrefab_ButNotInTheBuildPreview()
        {
            BuildingService svc = world.Gm.Buildings;
            Vector3 dir = TestWorld.Dir(10f, 10f);
            var preview = new BuildPreview();
            var parts = new Dictionary<BuildingKind, string>();
            foreach (BuildingKind kind in NewKinds)
            {
                GameObject prefab = svc.PrefabOf(kind);
                Placement ok = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, kind);
                preview.Show(prefab, ok, world.Catalog);
                world.Track(preview.Root.gameObject);
                int meshes = ModelPrefabChecks.DrawnMeshCount(prefab, includeDome: true);   // 에셋 연결 6단계: 켜진(그려지는) 메시만 센다 - 합친 건물은 원래 부품 렌더러를 꺼 둔다
                bool hasDome = prefab.GetComponentsInChildren<MeshFilter>().Any(mf => mf.name == BuildPreview.IgnoredPartName);
                Assert.AreEqual(kind == BuildingKind.ShieldGenerator, hasDome, kind + ": 돔은 보호막 발생기 프리팹에만 있다");
                Assert.AreEqual(hasDome ? meshes - 1 : meshes, preview.PartCount, kind + ": 유령 도형 수 (돔 제외)");
                parts[kind] = $"프리팹 {meshes} / 유령 {preview.PartCount}";
            }
            Metric.Log("건설 미리보기 도형 수: " + string.Join(", ", parts.Select(kv => kv.Key + " " + kv.Value)) + " (보호막 발생기만 돔 1개 제외)");
        }

        [Test]
        public void MissileLauncherAndLaser_DefaultToNearestIndependently_WhenTheTurretDefaultIsEarliestImpact()
        {
            world.Dispose();
            world = TestWorld.Create(c => c.turret.defaultTargetMode = TurretTargetMode.EarliestImpact);
            Assert.IsNotNull(typeof(MissileLauncher).GetProperty("TargetMode"), "세 방어시설이 각각 T키 우선순위를 소유한다");
            Assert.IsNotNull(typeof(Laser).GetProperty("TargetMode"));

            MissileLauncher launcher = world.SpawnMissileLauncher(TestWorld.Dir(0f, 90f));
            Laser laser = world.SpawnLaser(world.Offset(TestWorld.Dir(0f, 90f), 12f, Vector3.right));
            Turret turret = world.SpawnTurret(world.Offset(TestWorld.Dir(0f, 90f), 6f, Vector3.left));
            Assert.AreEqual(TurretTargetMode.Nearest, launcher.TargetMode);
            Assert.AreEqual(TurretTargetMode.Nearest, laser.TargetMode);
            Assert.AreEqual(TurretTargetMode.EarliestImpact, turret.TargetMode, "포탑은 설정의 기본 조준 기준으로 시작");

            // 포탑 조준 테스트(3단계)와 같은 구성: 가깝고 느린 큰 운석 vs 멀고 빠르고 낮은 작은 운석
            Vector3 up = launcher.transform.up;
            Meteor slowHigh = world.SpawnMeteor(MeteorSize.Large, launcher.transform.position + up * 30f);
            Meteor fastLow = world.SpawnMeteor(MeteorSize.Small, launcher.transform.position + up * 12f + launcher.transform.forward * 50f);
            Assert.Greater(slowHigh.SecondsToImpact, fastLow.SecondsToImpact, "구성: 낮고 빠른 운석이 먼저 닿는다");

            launcher.Tick(0.01f);
            laser.Tick(0.01f);
            turret.Tick(0.01f);
            Assert.AreSame(slowHigh, launcher.Target, "미사일 발사대: 가장 가까운 운석");
            Assert.AreSame(slowHigh, laser.Target, "레이저: 가장 가까운 운석");
            Assert.AreSame(fastLow, turret.Target, "포탑(EarliestImpact)은 다른 운석을 고른다");
            Metric.Log($"표적 선정 기준: 설정 포탑 기본 기준 EarliestImpact 에서도 미사일 발사대(총구 {Vector3.Distance(launcher.MuzzleWorldPosition, slowHigh.transform.position):F1}m)·레이저({Vector3.Distance(laser.EmitterWorldPosition, slowHigh.transform.position):F1}m)는 가장 가까운 운석, 포탑은 먼저 닿을 운석(지표까지 {fastLow.SecondsToImpact:F3}초 vs {slowHigh.SecondsToImpact:F3}초)");
        }

        [Test]
        public void EachNewFacility_CanBeAimedAt()
        {
            // 조준 건물 정보 패널과 전선 도구가 쓰는 Hitscan: 건물 루트의 캡슐 콜라이더에 맞아 그 건물을 찾는다 (돔은 가로막지 않는다)
            var found = new List<string>();
            int i = 0;
            foreach (BuildingKind kind in NewKinds)
            {
                Building b = world.SpawnBuilding(kind, TestWorld.Dir(30f * (i++), 60f));
                Vector3 up = b.transform.up;
                Vector3 eye = b.transform.position + up * 1.7f + b.transform.forward * 12f;
                Vector3 aim = b.transform.position + up * 1.5f;
                Assert.IsTrue(Hitscan.Cast(new Ray(eye, (aim - eye).normalized), 30f, null, out RaycastHit hit), kind.ToString());
                Assert.AreSame(b, hit.collider.GetComponentInParent<Building>(), kind + ": 조준한 건물");
                found.Add(b.DisplayName);
            }
            Metric.Log("조준 가능: " + string.Join(", ", found));
        }
    }
}
