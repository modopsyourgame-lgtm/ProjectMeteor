using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 소행성 위 건설 규칙 (2차 8단계): 건설 배치(조준 광선 · 최소 간격 · 건설 가능 거리 · 유령)는 천체 일반으로 동작하고, 어떤 건물을 어느 천체에 지을 수 있는가는
    /// <see cref="BuildingRules.AllowedOn"/> 한 곳이 정한다 - 이번 단계에서 소행성 위에는 발사대만. 막히면 유령이 무효 색이고 사유 알림이 뜬다.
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
        public void OnAnAsteroid_OnlyTheLaunchPadCanBeBuilt_AndEveryOtherKindIsRefusedWithoutCost()
        {
            Asteroid a = world.AsteroidNamed("H1");
            world.SetSky(500.0);
            world.Gm.Wallet.Add(5000);
            PlayerController p = world.SpawnPlayer(Vector3.up);
            p.EnterBody(a, StartDirection);
            Ray aim = AimAhead(p, a, 12f, out Vector3 target);
            BuildingService svc = world.Gm.Buildings;
            int wallet = world.Gm.Wallet.Amount;

            var results = new List<string>();
            foreach (BuildingKind kind in System.Enum.GetValues(typeof(BuildingKind)))
            {
                Placement placement = svc.Evaluate(aim, p.transform.position, p.transform.forward, kind);
                Assert.AreSame(a, placement.Body, kind + ": 조준한 천체는 소행성");
                if (kind == BuildingKind.LaunchPad)
                {
                    Assert.AreEqual(PlaceResult.Ok, placement.Result, "발사대는 소행성에 지을 수 있다");
                    Assert.IsTrue(BuildingRules.AllowedOn(kind, a));
                    Assert.AreEqual(string.Empty, BuildingRules.DenyReason(kind, a));
                }
                else
                {
                    Assert.AreEqual(PlaceResult.NotAllowedOnBody, placement.Result, kind + ": 소행성에는 지을 수 없다");
                    Assert.IsFalse(placement.IsValid);
                    Assert.IsFalse(BuildingRules.AllowedOn(kind, a));
                    Assert.AreEqual(BuildingRules.AsteroidOnlyPadMessage, BuildingRules.DenyReason(kind, a));
                    Assert.AreEqual("소행성에는 발사대만 지을 수 있습니다", BuildController.Describe(placement.Result), "사유 알림 문구");
                    Assert.IsNull(svc.Place(kind, placement), kind + ": 판정이 거부면 지을 수 없다");
                    Assert.AreEqual(wallet, world.Gm.Wallet.Amount, kind + ": 거부되면 지출 없음");
                }
                results.Add(kind + "=" + placement.Result);
            }
            Assert.AreEqual(0, Building.All.Count, "거부된 건물은 하나도 생기지 않았다");

            // 거부된 판정을 다른 종류에 써서 우회할 수 없다: 발사대 판정(Ok)으로 포탑을 지으려 하면 Place 가 다시 규칙을 본다
            Placement padPlacement = svc.Evaluate(aim, p.transform.position, p.transform.forward, BuildingKind.LaunchPad);
            Assert.IsNull(svc.Place(BuildingKind.Turret, padPlacement), "Place 도 규칙(AllowedOn)을 다시 확인한다");
            Assert.AreEqual(wallet, world.Gm.Wallet.Amount);

            Building pad = svc.Place(BuildingKind.LaunchPad, padPlacement);
            Assert.IsNotNull(pad);
            Assert.IsInstanceOf<LaunchPad>(pad);
            Assert.AreSame(a.transform, pad.transform.parent, "소행성의 자식으로 세워진다");
            Assert.AreSame(a, pad.Body);
            Assert.AreEqual(wallet - world.Config.build.launchPadCost, world.Gm.Wallet.Amount, "발사대 비용 100");
            Assert.That(Vector3.Distance(pad.transform.position, target), Is.LessThan(0.01f), "조준한 지표 점에 선다");
            Assert.AreSame(pad, LaunchPad.FirstOn(a));
            Metric.Log("소행성 위 건설 규칙(H1): " + string.Join(", ", results) + $", 거부된 건물 0개 · 지출 0, 발사대는 소행성의 자식으로 세워지고 비용 {wallet - world.Gm.Wallet.Amount} 지출");
        }

        [Test]
        public void ThePadOnTheAsteroid_MovesWithIt_AndStaysOnItsSurface()
        {
            Asteroid a = world.AsteroidNamed("L2");
            world.SetSky(200.0);
            world.Gm.Wallet.Add(1000);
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
            world.Gm.Wallet.Add(5000);
            BuildingService svc = world.Gm.Buildings;
            int i = 0;
            var lines = new List<string>();
            foreach (BuildingKind kind in System.Enum.GetValues(typeof(BuildingKind)))
            {
                Vector3 dir = TestWorld.Dir(20f + 40f * i++, 15f);
                Placement placement = svc.EvaluateAt(world.SurfacePoint(dir), Vector3.forward, null, kind);
                Assert.AreEqual(PlaceResult.Ok, placement.Result, kind + ": 행성 위는 전부 허용 (기존 동작 불변)");
                Assert.AreSame(world.Planet, placement.Body);
                Assert.IsTrue(BuildingRules.AllowedOn(kind, world.Planet));
                lines.Add(kind + "=Ok");
            }

            // 행성도 소행성도 아닌 일반 천체(테스트용 바위)도 규칙에 걸리지 않는다: 규칙은 소행성만 본다 (9단계는 이 함수만 고치면 된다)
            var rockGo = new GameObject("rock");
            world.Track(rockGo);
            var rock = rockGo.AddComponent<TestBody>();
            rock.transform.position = new Vector3(0f, 7000f, 0f);
            foreach (BuildingKind kind in System.Enum.GetValues(typeof(BuildingKind)))
            {
                Assert.IsTrue(BuildingRules.AllowedOn(kind, rock), kind + ": 소행성이 아닌 천체는 전부 허용");
            }
            Metric.Log("행성 위 건설 허용(변화 없음): " + string.Join(", ", lines) + " / 소행성이 아닌 일반 천체도 전부 허용 / 소행성은 발사대만");
        }

        [Test]
        public void TheLaunchPadOnAnAsteroid_FollowsTheSameSpacingAndRangeRulesAsOnThePlanet()
        {
            Asteroid a = world.AsteroidNamed("H2");
            world.SetSky(900.0);
            world.Gm.Wallet.Add(5000);
            BuildingService svc = world.Gm.Buildings;
            Vector3 center = a.Center;
            Vector3 d0 = Vector3.up;
            Vector3 point0 = center + d0 * a.Radius;

            Placement first = svc.EvaluateAt(a, point0, Vector3.forward, null, BuildingKind.LaunchPad);
            Assert.AreEqual(PlaceResult.Ok, first.Result);
            Assert.IsNotNull(svc.Place(BuildingKind.LaunchPad, first));

            float min = world.Config.build.minSpacing;
            Vector3 near = Quaternion.AngleAxis((min - 1f) / a.Radius * Mathf.Rad2Deg, Vector3.right) * d0;
            Vector3 far = Quaternion.AngleAxis((min + 1f) / a.Radius * Mathf.Rad2Deg, Vector3.right) * d0;
            Assert.AreEqual(PlaceResult.TooClose, svc.EvaluateAt(a, center + near * a.Radius, Vector3.forward, null, BuildingKind.LaunchPad).Result, "최소 간격 8m 미만");
            Assert.AreEqual(PlaceResult.Ok, svc.EvaluateAt(a, center + far * a.Radius, Vector3.forward, null, BuildingKind.LaunchPad).Result, "8m 이상");

            // 건설 가능 거리(30m): 플레이어가 멀면 TooFar
            Vector3 playerFar = point0 + Vector3.right * 100f;
            Assert.AreEqual(PlaceResult.TooFar, svc.EvaluateAt(a, center + far * a.Radius, Vector3.forward, playerFar, BuildingKind.LaunchPad).Result);

            // 규칙(NotAllowedOnBody)이 거리/간격 판정보다 먼저다: 멀리서도 이유는 '소행성에는 발사대만'
            Assert.AreEqual(PlaceResult.NotAllowedOnBody, svc.EvaluateAt(a, center + far * a.Radius, Vector3.forward, playerFar, BuildingKind.Turret).Result);

            // 자원 부족은 발사대 비용(100) 기준
            world.Gm.Wallet.TrySpend(world.Gm.Wallet.Amount - (world.Config.build.launchPadCost - 1));
            Assert.AreEqual(PlaceResult.NotEnoughResources, svc.EvaluateAt(a, center + far * a.Radius, Vector3.forward, null, BuildingKind.LaunchPad).Result);
            Metric.Log($"소행성 위 발사대 판정: 첫 발사대 Ok, {min - 1f}m 옆 TooClose, {min + 1f}m 옆 Ok, 플레이어 100m 밖 TooFar, 같은 자리 포탑은 NotAllowedOnBody(거리보다 먼저), 자원 {world.Config.build.launchPadCost - 1} 이면 NotEnoughResources");
        }

        [UnityTest]
        public IEnumerator TheBuildGhost_OnAnAsteroid_IsInvalidWithAReason_ForOtherKinds_AndValidForTheLaunchPad_ThroughTheRealMenu()
        {
            var input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();
            world.Gm.Wallet.Add(1000);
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

            // 포탑(키 2): 소행성에서는 거부 -> 유령은 무효(빨강) + 클릭하면 사유 알림, 아무것도 안 생기고 자원도 그대로
            input.NumberPressed = 2;
            yield return null;
            input.NumberPressed = 0;
            Assert.AreEqual(BuildTool.Turret, build.Tool);
            yield return null;
            Assert.AreEqual(PlaceResult.NotAllowedOnBody, build.LastPlacement.Result, "포탑은 소행성 위에서 거부");
            Assert.AreSame(a, build.LastPlacement.Body);
            Assert.IsTrue(build.Preview.IsVisible, "유령은 보이되");
            Assert.AreSame(world.Catalog.previewInvalidMaterial, build.Preview.CurrentMaterial, "무효 색(빨강)");
            Assert.IsFalse(build.Preview.IsShowingValid);
            int wallet = world.Gm.Wallet.Amount;
            input.FirePressed = true;
            yield return null;
            input.FirePressed = false;
            string refusal = world.Gm.ToastText;
            Assert.AreEqual(BuildingRules.AsteroidOnlyPadMessage, refusal, "클릭하면 사유 알림");
            Assert.IsTrue(world.Gm.ToastVisible);
            Assert.AreEqual(0, Building.All.Count);
            Assert.AreEqual(wallet, world.Gm.Wallet.Amount);

            // 같은 도구 상태에서 다른 종류(전부)도 거부
            int[] keys = { 1, 4, 5, 6, 7, 8 };
            foreach (int key in keys)
            {
                input.NumberPressed = key;
                yield return null;
                input.NumberPressed = 0;
                yield return null;
                Assert.AreEqual(PlaceResult.NotAllowedOnBody, build.LastPlacement.Result, "키 " + key);
                Assert.AreSame(world.Catalog.previewInvalidMaterial, build.Preview.CurrentMaterial, "키 " + key + ": 무효 색");
            }

            // 발사대(키 9): 같은 자리에서 유효(초록) -> 설치
            input.NumberPressed = 9;
            yield return null;
            input.NumberPressed = 0;
            yield return null;
            Assert.AreEqual(BuildTool.LaunchPad, build.Tool);
            Assert.AreEqual(PlaceResult.Ok, build.LastPlacement.Result);
            Assert.AreSame(world.Catalog.previewValidMaterial, build.Preview.CurrentMaterial, "발사대는 초록");
            Assert.IsTrue(build.Preview.IsShowingValid);
            input.FirePressed = true;
            yield return null;
            input.FirePressed = false;
            Assert.AreEqual(1, Building.All.Count, "발사대가 생겼다");
            Building pad = Building.All[0];
            Assert.IsInstanceOf<LaunchPad>(pad);
            Assert.AreSame(a, pad.Body);
            Assert.AreEqual(wallet - world.Config.build.launchPadCost, world.Gm.Wallet.Amount);
            Metric.Log($"소행성 위 건설 메뉴(L1): 키 2 포탑 -> {PlaceResult.NotAllowedOnBody} 유령 빨강 + 클릭 알림 '{refusal}' (건물 0개, 지출 0), 키 {string.Join("/", keys)} 도 거부, 키 9 발사대 -> 유령 초록 + 설치 (지출 {wallet - world.Gm.Wallet.Amount})");
        }
    }
}
