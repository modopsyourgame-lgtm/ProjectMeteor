using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 소행성 위 건설 규칙 (2차 8단계에서 도입, 9단계에서 갱신): 건설 배치(조준 광선 · 최소 간격 · 건설 가능 거리 · 유령)는 천체 일반으로 동작하고,
    /// 어떤 건물을 어느 천체에 지을 수 있는가는 <see cref="BuildingRules.AllowedOn"/> 한 곳이 정한다.
    /// 8단계에는 소행성 위에 발사대만 허용했고(그 단정은 아래에서 새 기준으로 갱신했다), 9단계부터는 모든 천체에 모든 건물을 허용한다.
    /// 행성 위 기존 건설 동작은 그대로다 (기존 BuildPlayTests / DefenseBuildPlayTests / Pylon* 이 수정 없이 통과한다).
    /// </summary>
    public class AsteroidBuildRulesPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create(asteroids: true);

        [TearDown]
        public void TearDown() => world.Dispose();

        static readonly Vector3 StartDirection = new Vector3(0.3f, 0.8f, 0.5f).normalized;

        /// <summary>소행성 위 플레이어 앞 distance m 의 지표를 겨냥한 조준 광선과 그 지표 점(월드)</summary>
        Ray AimAhead(PlayerController p, Asteroid a, float distance, out Vector3 target)
        {
            Vector3 up = p.transform.up, forward = p.transform.forward;
            Vector3 eye = p.transform.position + up * world.Config.player.eyeHeight;
            Vector3 targetDir = Quaternion.AngleAxis(distance / a.Radius * Mathf.Rad2Deg, Vector3.Cross(up, forward).normalized) * up;
            target = a.Center + targetDir * a.Radius;
            return new Ray(eye, (target - eye).normalized);
        }

        [Test]
        public void OnAnAsteroid_EveryKindCanBeBuilt_AtTheSameCostAsOnThePlanet()
        {
            // 9단계 갱신: 8단계에는 발사대 외 모든 건물이 NotAllowedOnBody 로 거부됐다. 이제 건물 종류 전부(3차 3단계의 전선 기둥 Mk1~Mk3 를 더해 13개) Ok 이고 소행성의 자식으로 지어지며 비용은 행성 위와 같다.
            Asteroid a = world.AsteroidNamed("H1");
            world.SetSky(500.0);
            world.Drain(); // Geometry fixture: prepare exactly one kind at a time, within default slots.
            PlayerController p = world.SpawnPlayer(Vector3.up);
            p.EnterBody(a, StartDirection);
            Ray aim = AimAhead(p, a, 12f, out Vector3 target);
            BuildingService svc = world.Gm.Buildings;
            int wallet = 0; // Sum of exact per-kind preparations for the actual payment ledger.

            var results = new List<string>();
            foreach (BuildingKind kind in System.Enum.GetValues(typeof(BuildingKind)))
            {
                ResourceCost evaluationCost = svc.CostOf(kind);
                world.SetFunds(evaluationCost.Wood, evaluationCost.Ore);
                ResourceCost beforeEvaluation = world.Gm.Wallet.Balance;
                Placement placement = svc.Evaluate(aim, p.transform.position, p.transform.forward, kind);
                Assert.AreSame(a, placement.Body, kind + ": 조준한 천체는 소행성");
                Assert.AreEqual(PlaceResult.Ok, placement.Result, kind + ": 소행성 위에도 지을 수 있다 (9단계)");
                Assert.IsTrue(placement.IsValid);
                Assert.IsTrue(BuildingRules.AllowedOn(kind, a), kind.ToString());
                Assert.AreEqual(string.Empty, BuildingRules.DenyReason(kind, a), kind.ToString());
                Assert.AreEqual(beforeEvaluation,world.Gm.Wallet.Balance,kind + ": 판정은 지출이 없다");
                results.Add(kind + "=" + placement.Result);
            }
            Assert.AreEqual(0, Building.All.Count, "판정만 했으므로 건물은 아직 없다");
            world.Drain();

            // 종류마다 다른 자리(앞쪽으로 24m 간격: 에셋 연결 3단계에서 12m -> 24m, 가장 큰 발사대 점유 반경 10.7 둘 + 여백 1.0 = 22.4m 이상)에 실제로 짓는다: 소행성의 자식, 비용 = 행성 위와 같은 설정 값
            int spent = 0;
            int i = 0;
            foreach (BuildingKind kind in System.Enum.GetValues(typeof(BuildingKind)))
            {
                ResourceCost preparation = svc.CostOf(kind);
                world.SetFunds(preparation.Wood,preparation.Ore); wallet += preparation.Total;
                PlayerController walker = p;
                walker.EnterBody(a, Quaternion.AngleAxis(i * 34f / a.Radius * Mathf.Rad2Deg, Vector3.right) * StartDirection);
                Ray ray = AimAhead(walker, a, 6f, out Vector3 spot);
                Placement placement = svc.Evaluate(ray, walker.transform.position, walker.transform.forward, kind);
                Assert.AreEqual(PlaceResult.Ok, placement.Result, kind + " 자리 " + i);
                int before = world.Gm.Wallet.Amount;
                ResourceCost beforeBalance = world.Gm.Wallet.Balance;
                Building built = svc.Place(kind, placement);
                Assert.IsNotNull(built, kind.ToString());
                Assert.AreEqual(kind, built.Kind);
                Assert.AreSame(a.transform, built.transform.parent, kind + ": 소행성의 자식");
                Assert.AreSame(a, built.Body);
                Assert.AreEqual(svc.CostOf(kind).Total, before - world.Gm.Wallet.Amount, kind + ": 비용은 행성 위와 같은 설정 값");
                Assert.AreEqual(beforeBalance - svc.CostOf(kind), world.Gm.Wallet.Balance);
                Assert.That(Vector3.Distance(built.transform.position, placement.Point), Is.LessThan(0.01f));
                Assert.AreEqual(ResourceCost.Zero,world.Gm.Wallet.Balance,kind + ": exact prepared pair paid once");
                spent += before - world.Gm.Wallet.Amount;
                i++;
            }
            Assert.AreEqual(System.Enum.GetValues(typeof(BuildingKind)).Length, Building.All.Count);
            Assert.AreEqual(wallet - spent, world.Gm.Wallet.Amount);
            Assert.AreEqual(30,world.Gm.Inventory.StorageCount); Assert.AreEqual(9,world.Gm.Inventory.HotbarCount);
            Metric.Log("소행성 위 건설 규칙(H1, 9단계): " + string.Join(", ", results) + $", 건물 종류 {Building.All.Count}개 전부 소행성의 자식으로 지어졌고 지출 합계 {spent} (비용은 행성 위와 같은 설정 값), 8단계에는 발사대만 허용이었다");
        }

        [Test]
        public void ThePadOnTheAsteroid_MovesWithIt_AndStaysOnItsSurface()
        {
            Asteroid a = world.AsteroidNamed("L2");
            world.SetSky(200.0);
            world.Fund(500, 500);
            PlayerController p = world.SpawnPlayer(Vector3.up);
            p.EnterBody(a, StartDirection);
            Ray aim = AimAhead(p, a, 10f, out _);
            Building pad = world.Gm.Buildings.Place(BuildingKind.LaunchPad, world.Gm.Buildings.Evaluate(aim, p.transform.position, p.transform.forward, BuildingKind.LaunchPad));
            Assert.IsNotNull(pad);

            Vector3 local0 = a.transform.InverseTransformPoint(pad.transform.position);
            Vector3 world0 = pad.transform.position;
            double worstRadius = 0.0, worstLocal = 0.0;
            for (int i = 1; i <= 6; i++)
            {
                world.SetSky(200.0 + i * 100.0);
                worstLocal = System.Math.Max(worstLocal, Vector3.Distance(a.transform.InverseTransformPoint(pad.transform.position), local0));
                V3d fromCenter = V3d.From(pad.transform.position) - OrbitTestUtil.D(a.CenterD);
                worstRadius = System.Math.Max(worstRadius, System.Math.Abs(fromCenter.Length - a.Radius));
            }
            float moved = Vector3.Distance(pad.transform.position, world0);
            Assert.Greater(moved, 1000f, "소행성이 600초 동안 움직인 만큼 발사대도 움직였다");
            Assert.Less(worstLocal, 5e-3, "소행성 로컬 위치는 그대로 (월드 float 한 칸이 8500m 근처에서 1mm 라 월드 -> 로컬 변환 오차 몇 mm 이내)");
            Assert.Less(worstRadius, 0.003, "소행성 지표 위에 그대로 있다");
            Assert.AreSame(a, pad.Body);
            Metric.Log($"소행성 위 발사대가 소행성과 함께 움직임: 600초 동안 월드에서 {moved:F1}m 이동, 소행성 로컬 위치 변화 최대 {worstLocal:E2}m, 중심에서의 거리 오차 최대 {worstRadius:E2}m");
        }

        [Test]
        public void OnThePlanet_EveryBuildingIsStillAllowed_AndTheRuleOnlyLooksAtTheBodyKind()
        {
            world.Drain();
            BuildingService svc = world.Gm.Buildings;
            int i = 0;
            var lines = new List<string>();
            foreach (BuildingKind kind in System.Enum.GetValues(typeof(BuildingKind)))
            {
                ResourceCost price = svc.CostOf(kind); world.SetFunds(price.Wood,price.Ore);
                ResourceCost before = world.Gm.Wallet.Balance;
                Vector3 dir = TestWorld.Dir(20f + 30f * i++, 15f);
                Placement placement = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, kind);
                Assert.AreEqual(PlaceResult.Ok, placement.Result, kind + ": 행성 위는 전부 허용 (기존 동작 불변)");
                Assert.AreSame(world.Planet, placement.Body);
                Assert.IsTrue(BuildingRules.AllowedOn(kind, world.Planet));
                Assert.AreEqual(before,world.Gm.Wallet.Balance,kind + ": evaluating a kind does not pay it");
                lines.Add(kind + "=Ok");
            }

            Assert.AreEqual(30,world.Gm.Inventory.StorageCount); Assert.AreEqual(9,world.Gm.Inventory.HotbarCount);

            // 행성도 소행성도 아닌 일반 천체(테스트용 바위)와 천체 없음(null)도 전부 허용 (9단계: 규칙은 모든 천체에 모든 건물)
            var rockGo = new GameObject("rock");
            world.Track(rockGo);
            var rock = rockGo.AddComponent<TestBody>();
            rock.transform.position = new Vector3(0f, 7000f, 0f);
            foreach (BuildingKind kind in System.Enum.GetValues(typeof(BuildingKind)))
            {
                Assert.IsTrue(BuildingRules.AllowedOn(kind, rock), kind + ": 일반 천체도 전부 허용");
                Assert.IsTrue(BuildingRules.AllowedOn(kind, world.AsteroidNamed("L3")), kind + ": 소행성도 전부 허용");
                Assert.IsTrue(BuildingRules.AllowedOn(kind, null), kind + ": 천체 없음도 허용");
            }
            Metric.Log("행성 위 건설 허용(변화 없음): " + string.Join(", ", lines) + " / 소행성 · 일반 천체 · 천체 없음도 전부 허용 (9단계: 모든 천체에 모든 건물)");
        }

        [Test]
        public void TheBuildingsOnAnAsteroid_FollowTheSameSpacingAndRangeRulesAsOnThePlanet()
        {
            Asteroid a = world.AsteroidNamed("H2");
            world.SetSky(900.0);
            world.Fund(2500, 2500);
            BuildingService svc = world.Gm.Buildings;
            Vector3 center = a.Center;
            Vector3 d0 = Vector3.up;
            Vector3 point0 = center + d0 * a.Radius;

            Placement first = svc.EvaluateAt(a, point0, Vector3.forward, null, BuildingKind.LaunchPad);
            Assert.AreEqual(PlaceResult.Ok, first.Result);
            Assert.IsNotNull(svc.Place(BuildingKind.LaunchPad, first));

            // 에셋 연결 3단계: 전역 최소 간격 8m -> 점유 반경 합 + 여백 (발사대 둘 10.7 + 10.7 + 1.0 = 22.4m, 발사대 옆 포탑 10.7 + 2.6 + 1.0 = 14.3m)
            BuildConfig build = world.Config.build;
            float min = build.footprint.RadiusOf(BuildingKind.LaunchPad) * 2f + build.footprint.gap;
            float minTurret = build.footprint.RadiusOf(BuildingKind.LaunchPad) + build.footprint.RadiusOf(BuildingKind.Turret) + build.footprint.gap;
            Vector3 near = Quaternion.AngleAxis((min - 1f) / a.Radius * Mathf.Rad2Deg, Vector3.right) * d0;
            Vector3 far = Quaternion.AngleAxis((min + 1f) / a.Radius * Mathf.Rad2Deg, Vector3.right) * d0;
            Vector3 nearTurret = Quaternion.AngleAxis((minTurret - 1f) / a.Radius * Mathf.Rad2Deg, Vector3.right) * d0;
            Vector3 farTurret = Quaternion.AngleAxis((minTurret + 1f) / a.Radius * Mathf.Rad2Deg, Vector3.right) * d0;
            Assert.AreEqual(PlaceResult.TooClose, svc.EvaluateAt(a, center + near * a.Radius, Vector3.forward, null, BuildingKind.LaunchPad).Result, "점유 반경 합 + 여백 " + min + "m 미만");
            Assert.AreEqual(PlaceResult.Ok, svc.EvaluateAt(a, center + far * a.Radius, Vector3.forward, null, BuildingKind.LaunchPad).Result, min + "m 이상");

            // 건설 가능 거리(30m): 플레이어가 멀면 TooFar
            Vector3 playerFar = point0 + Vector3.right * 100f;
            Assert.AreEqual(PlaceResult.TooFar, svc.EvaluateAt(a, center + far * a.Radius, Vector3.forward, playerFar, BuildingKind.LaunchPad).Result);

            // 9단계 갱신: 8단계에는 같은 자리의 포탑이 규칙(NotAllowedOnBody)에 먼저 걸렸다. 이제 포탑도 다른 건물과 같은 거리/간격 규칙을 받는다.
            Assert.AreEqual(PlaceResult.TooFar, svc.EvaluateAt(a, center + far * a.Radius, Vector3.forward, playerFar, BuildingKind.Turret).Result, "포탑도 건설 가능 거리 규칙");
            Assert.AreEqual(PlaceResult.TooClose, svc.EvaluateAt(a, center + nearTurret * a.Radius, Vector3.forward, null, BuildingKind.Turret).Result, "포탑도 점유 반경 규칙 (발사대 옆 " + minTurret + "m 미만)");
            Assert.AreEqual(PlaceResult.Ok, svc.EvaluateAt(a, center + farTurret * a.Radius, Vector3.forward, null, BuildingKind.Turret).Result);

            // 자원 부족은 그 종류의 비용 기준
            world.LeaveShort(svc.CostOf(BuildingKind.LaunchPad));
            Assert.AreEqual(world.Config.build.launchPadCost - 1, world.Gm.Wallet.Amount);
            Assert.AreEqual(PlaceResult.NotEnoughResources, svc.EvaluateAt(a, center + far * a.Radius, Vector3.forward, null, BuildingKind.LaunchPad).Result);
            Metric.Log($"소행성 위 건물 판정(9단계, 3단계에서 점유 반경으로): 첫 발사대 Ok, {min - 1f}m 옆 TooClose, {min + 1f}m 옆 Ok, 플레이어 100m 밖 TooFar, 같은 자리 포탑도 같은 규칙(TooFar / TooClose / Ok; 8단계에는 NotAllowedOnBody), 자원 {world.Config.build.launchPadCost - 1} 이면 NotEnoughResources");
        }

        [UnityTest]
        public IEnumerator TheBuildGhost_OnAnAsteroid_IsValidForEveryKind_AndAClickBuildsIt_ThroughTheRealMenu()
        {
            var input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();
            world.Drain();
            world.Planet.RotationSpeedDeg = 0f;
            Asteroid a = world.AsteroidNamed("L1");
            world.SetSky(300.0);
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var build = player.GetComponent<BuildController>();
            var rig = player.GetComponent<PlayerCameraRig>();
            player.EnterBody(a, StartDirection);
            rig.SetPitch(-40f); // 발밑 앞쪽 지표를 본다
            yield return null;
            yield return null;
            build.OpenMenu();
            yield return null;

            // 숫자 키 1 2 4 5 6 7 8 9 0(10) -(11) =(12) [(13) ](14): 건물 13종 (3차 3단계: 전선 기둥 Mk1~Mk3 도구는 = [ ] 키). 9단계 갱신 - 8단계에는 발사대(9)만 초록이고 나머지는 빨강 + 사유 알림이었다.
            int[] keys = { 1, 2, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 16, 17 };
            BuildingKind[] kinds =
            {
                BuildingKind.Extractor, BuildingKind.Turret, BuildingKind.MissileLauncher, BuildingKind.Laser, BuildingKind.ShieldGenerator,
                BuildingKind.Radar, BuildingKind.Pylon, BuildingKind.LaunchPad, BuildingKind.Transmitter, BuildingKind.Receiver,
                BuildingKind.WirePoleMk1, BuildingKind.WirePoleMk2, BuildingKind.WirePoleMk3, BuildingKind.ExtractorTier2, BuildingKind.ExtractorTier3,
            };
            var log = new List<string>();
            int wallet = 0;
            for (int i = 0; i < keys.Length; i++)
            {
                ResourceCost price = world.Gm.Buildings.CostOf(kinds[i]); world.SetFunds(price.Wood,price.Ore); wallet += price.Total;
                player.EnterBody(a, Quaternion.AngleAxis(i * 34f / a.Radius * Mathf.Rad2Deg, Vector3.right) * StartDirection); // 종류마다 다른 자리 (24m 간격 > 가장 큰 쌍의 필요 거리 22.4m, 에셋 연결 3단계에서 14m -> 24m)
                yield return null;
                input.NumberPressed = keys[i];
                yield return null;
                input.NumberPressed = 0;
                yield return null;
                Assert.AreEqual(kinds[i], KindOfTool(build.Tool), "키 " + keys[i]);
                Assert.AreEqual(PlaceResult.Ok, build.LastPlacement.Result, "키 " + keys[i] + " " + kinds[i]);
                Assert.AreSame(a, build.LastPlacement.Body);
                Assert.IsTrue(build.Preview.IsVisible, "유령이 보인다");
                Assert.AreSame(world.Catalog.previewValidMaterial, build.Preview.CurrentMaterial, "키 " + keys[i] + ": 소행성 위에서도 초록");
                Assert.IsTrue(build.Preview.IsShowingValid);

                int count = Building.All.Count;
                int before = world.Gm.Wallet.Amount;
                ResourceCost beforeBalance = world.Gm.Wallet.Balance;
                input.FirePressed = true;
                yield return null;
                input.FirePressed = false;
                Assert.AreEqual(count + 1, Building.All.Count, "키 " + keys[i] + ": 설치");
                Building built = Building.All[Building.All.Count - 1];
                Assert.AreEqual(kinds[i], built.Kind);
                Assert.AreSame(a, built.Body, "소행성의 자식");
                Assert.AreEqual(world.Gm.Buildings.CostOf(kinds[i]).Total, before - world.Gm.Wallet.Amount, "비용");
                Assert.AreEqual(beforeBalance - world.Gm.Buildings.CostOf(kinds[i]), world.Gm.Wallet.Balance);
                Assert.AreEqual(ResourceCost.Zero,world.Gm.Wallet.Balance,"each actual menu click pays the exact prepared kind once");
                log.Add(keys[i] + "=" + kinds[i]);
            }
            Assert.AreEqual(keys.Length, Building.All.Count);
            Assert.AreEqual(30,world.Gm.Inventory.StorageCount); Assert.AreEqual(9,world.Gm.Inventory.HotbarCount);
            Assert.IsFalse(world.Gm.ToastVisible && world.Gm.ToastText == BuildingRules.NotAllowedMessage, "거부 알림은 없다");
            Metric.Log($"소행성 위 건설 메뉴(L1, 9단계): 키 {string.Join(" ", keys)} 건물 {keys.Length}종 모두 유령 초록 + 좌클릭 설치 ({string.Join(", ", log)}), 총 지출 {wallet - world.Gm.Wallet.Amount}");
        }

        [Test]
        public void TheBuildTargetBody_IsWhateverTheAimRayHitsFirst_NotTheBodyThePlayerStandsOn_AndTheAsteroidHorizonIsCloserThanTheBuildRange()
        {
            // 8단계 EnterBody 로 플레이어가 행성 <-> 소행성을 오가도 건설 대상 천체는 현재 천체가 아니라 조준 광선이 처음 닿는 천체다 (BuildingService.Evaluate 가 CelestialBody.RaycastNearest 로 정한다)
            Asteroid a = world.AsteroidNamed("L1");
            world.SetSky(250.0);
            world.Fund(2500, 2500);
            BuildingService svc = world.Gm.Buildings;
            PlayerController p = world.SpawnPlayer(Vector3.up);
            Assert.AreSame(world.Planet, p.CurrentBody, "처음에는 행성 위");

            // 1) 행성 위에서 발밑 앞 지표를 겨냥하면 행성
            Ray planetRay = AimOnPlanet(p, 10f);
            Placement onPlanet = svc.Evaluate(planetRay, p.transform.position, p.transform.forward, BuildingKind.Turret);
            Assert.AreEqual(PlaceResult.Ok, onPlanet.Result);
            Assert.AreSame(world.Planet, onPlanet.Body, "행성 위 플레이어가 행성 지표를 겨냥: 행성");

            // 2) 소행성으로 건너가(EnterBody) 같은 식으로 겨냥하면 소행성
            p.EnterBody(a, StartDirection);
            Assert.AreSame(a, p.CurrentBody);
            Ray asteroidRay = AimAhead(p, a, 10f, out _);
            Placement onAsteroid = svc.Evaluate(asteroidRay, p.transform.position, p.transform.forward, BuildingKind.Turret);
            Assert.AreEqual(PlaceResult.Ok, onAsteroid.Result);
            Assert.AreSame(a, onAsteroid.Body, "소행성 위 플레이어가 소행성 지표를 겨냥: 소행성");

            // 3) 소행성 위에서 행성을 겨냥하면(행성 방향 수평) 대상 천체는 행성이고, 너무 멀어 지을 수 없다
            Vector3 toPlanet = (world.Planet.Center - a.Center).normalized;
            p.EnterBody(a, Vector3.Cross(toPlanet, world.Planet.Axis).normalized);    // 행성 방향에 수직인 가장자리 점: 행성이 지평선 위에 보인다
            Vector3 eye = p.transform.position + p.transform.up * world.Config.player.eyeHeight;
            Vector3 toPlanetFromEye = (world.Planet.Center - eye).normalized;
            Placement planetFromAsteroid = svc.Evaluate(new Ray(eye, toPlanetFromEye), p.transform.position, p.transform.forward, BuildingKind.Turret);
            Assert.AreSame(world.Planet, planetFromAsteroid.Body, "소행성 위에서 행성을 겨냥: 대상 천체는 행성");
            Assert.AreEqual(PlaceResult.TooFar, planetFromAsteroid.Result, "너무 멀다 (건설 가능 거리 " + world.Config.build.buildRange + "m)");
            float planetDistance = Vector3.Distance(p.transform.position, planetFromAsteroid.Point);

            // 4) 다시 행성으로 돌아와(EnterBody) 하늘의 소행성을 겨냥하면 대상 천체는 소행성(너무 멀다), 발밑은 행성
            p.EnterBody(world.Planet, (a.Center - world.Planet.Center).normalized);   // 소행성 바로 아래 지표 (행성이 시야를 가리지 않는다)
            Assert.AreSame(world.Planet, p.CurrentBody);
            Vector3 eyeP = p.transform.position + p.transform.up * world.Config.player.eyeHeight;
            Placement asteroidFromPlanet = svc.Evaluate(new Ray(eyeP, (a.Center - eyeP).normalized), p.transform.position, p.transform.forward, BuildingKind.Turret);
            Assert.AreSame(a, asteroidFromPlanet.Body, "행성 위에서 소행성을 겨냥: 대상 천체는 소행성");
            Assert.AreEqual(PlaceResult.TooFar, asteroidFromPlanet.Result);
            Placement backOnPlanet = svc.Evaluate(AimOnPlanet(p, 10f), p.transform.position, p.transform.forward, BuildingKind.Turret);
            Assert.AreSame(world.Planet, backOnPlanet.Body);
            Assert.AreEqual(PlaceResult.Ok, backOnPlanet.Result);

            // 5) 소행성의 지평선: 눈높이 1.65m 에서 지평선까지 약 22m < 건설 가능 거리 30m. 지평선 바로 아래를 겨냥해 닿는 가장 먼 지표 점도 30m 안이라 소행성 지표에서는 거리 규칙이 걸리지 않는다
            p.EnterBody(a, StartDirection);
            Vector3 eyeA = p.transform.position + p.transform.up * world.Config.player.eyeHeight;
            float horizon = Mathf.Sqrt(2f * a.Radius * world.Config.player.eyeHeight + world.Config.player.eyeHeight * world.Config.player.eyeHeight);
            float dip = Mathf.Acos(a.Radius / (a.Radius + world.Config.player.eyeHeight)) * Mathf.Rad2Deg;   // 지평선 접선이 수평선 아래로 내려가는 각도
            Vector3 right = Vector3.Cross(p.transform.up, p.transform.forward);
            Vector3 nearHorizon = Quaternion.AngleAxis(dip + 0.05f, right) * p.transform.forward;   // 접선보다 0.05도 아래 = 지평선 근처 지표
            Placement far = svc.Evaluate(new Ray(eyeA, nearHorizon), p.transform.position, p.transform.forward, BuildingKind.Turret);
            Assert.AreSame(a, far.Body);
            float farDistance = Vector3.Distance(p.transform.position, far.Point);
            Assert.Less(farDistance, world.Config.build.buildRange, "지평선 근처 지표도 건설 가능 거리 안");
            Assert.AreEqual(PlaceResult.Ok, far.Result);
            Assert.Greater(farDistance, horizon * 0.5f, "지평선에 가까운 먼 지표 점");
            Vector3 aboveTangent = Quaternion.AngleAxis(dip - 0.05f, right) * p.transform.forward;   // 접선보다 0.05도 위 = 소행성 지표를 못 본다
            Assert.IsFalse(CelestialBody.RaycastNearest(new Ray(eyeA, aboveTangent), out CelestialBody missBody, out _) && missBody == a, "지평선 위를 겨냥하면 이 소행성 지표를 못 본다");
            Metric.Log($"건설 대상 천체(9단계 확인): 조준 광선이 처음 닿는 천체로 정해진다 - 행성 위에서 지표 조준 = 행성 / EnterBody 로 소행성에 서서 지표 조준 = 소행성 / 소행성 위에서 행성 조준 = 행성({planetDistance:F0}m 밖 TooFar) / 행성 위에서 소행성 조준 = 소행성(TooFar) / 다시 행성 위 지표 = 행성. 소행성 지평선 {horizon:F1}m 대 건설 가능 거리 {world.Config.build.buildRange}m: 지평선 0.05도 아래를 겨냥해 닿은 가장 먼 지표 점 {farDistance:F1}m 도 건설 가능({far.Result}), 접선 위 0.05도는 이 소행성 지표를 못 봄");
        }

        /// <summary>행성 위 플레이어 앞 distance m 의 지표를 겨냥한 조준 광선</summary>
        Ray AimOnPlanet(PlayerController p, float distance)
        {
            Vector3 up = p.transform.up, forward = p.transform.forward;
            Vector3 eye = p.transform.position + up * world.Config.player.eyeHeight;
            Vector3 targetDir = Quaternion.AngleAxis(distance / world.Planet.Radius * Mathf.Rad2Deg, Vector3.Cross(up, forward).normalized) * up;
            Vector3 target = world.Planet.Center + targetDir * world.Planet.Radius;
            return new Ray(eye, (target - eye).normalized);
        }

        static BuildingKind KindOfTool(BuildTool tool)
        {
            Assert.IsTrue(BuildController.TryKindOf(tool, out BuildingKind kind), tool + " 은 설치 도구");
            return kind;
        }
    }
}
