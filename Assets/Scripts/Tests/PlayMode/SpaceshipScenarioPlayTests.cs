using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 우주선 자동 시나리오 (3차 2단계 검증): <b>행성 지표 -> 낮은 궤도 소행성에 착륙 -> 하차해서 걷기 -> 다시 탑승 -> 행성으로 돌아와 건조소 갑판에 착륙</b>.
    /// 사람 대신 간단한 자동 조종사가 실제 조종 입력(<see cref="ShipInput"/>: 추력 3축 · 마우스 피치/요 · 롤)만으로 우주선을 몰아서, 추력 · 중력 · 속도 상한 · 착륙 판정 · 천체의 자전/공전 추종을 한꺼번에 검증한다.
    /// 행성은 실제 게임처럼 자전하고 소행성은 공전한다 (<c>world.StepFrame</c> 이 하늘을 움직인다).
    ///
    /// 자동 조종사: 목표 지점(움직이는 천체 위의 점)을 향해 '원하는 속도 = 목표 속도 + 목표를 향한 속도(선형 / 일정 감속 프로파일 / 상한 중 작은 값)'를 정하고,
    /// 속도 오차를 시간 상수 0.35초로 메우는 가속을 기체 로컬 축으로 바꿔 추력 입력(-1~1)으로 넣는다 (천체 근처에서는 중력을 미리 더한다). 자세는 목표 지점의 위쪽에 맞추는 회전 오차를 마우스 피치 · 요와 롤 입력으로 바꿔 돌린다.
    /// </summary>
    public class SpaceshipScenarioPlayTests
    {
        const float Dt = 1f / 60f;
        TestWorld world;

        [SetUp]
        public void SetUp()
        {
            world = TestWorld.Create(asteroids: true);   // 행성은 실제 게임처럼 자전한다 (RotationSpeedDeg 를 건드리지 않는다)
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        SpaceshipSystem Ships => world.Gm.Ships;
        SpaceshipConfig Cfg => world.Config.spaceship;

        /// <summary>목표 한 점: 월드 위치(double) · 그 점의 속도(천체 위의 점이면 천체가 그 점을 끄는 속도) · 그 점의 위쪽(착륙 자세 기준)</summary>
        struct Goal
        {
            public DVec3 Position;
            public Vector3 Velocity;
            public Vector3 Up;
        }

        sealed class Autopilot
        {
            const float Kp = 0.8f;             // 위치 오차 -> 접근 속도 (1/초)
            const float ProfileDecel = 20f;    // 접근 속도를 줄여 가는 일정 감속 프로파일 (m/s^2): 브레이크 가속(45~70)보다 작다
            const float Tau = 0.35f;           // 속도 오차를 메우는 시간 상수 (초)
            const float MaxAccel = 30f;        // 요구 가속 상한 (m/s^2, 중력 보상 제외)
            const float AttitudeGain = 4f;     // 자세 오차(도) -> 원하는 각속도(도/초)

            readonly SpaceshipConfig cfg;
            Vector3 lastGoalVelocity;
            bool hasLast;

            public float Distance { get; private set; }
            public float RelativeSpeed { get; private set; }

            public Autopilot(SpaceshipConfig config)
            {
                cfg = config;
            }

            public void Reset()
            {
                hasLast = false;
            }

            public ShipInput Step(Spaceship ship, in Goal goal, float maxSpeed, float dt)
            {
                Vector3 error = (goal.Position - ship.Position).ToVector3();
                float dist = error.magnitude;
                Distance = dist;
                RelativeSpeed = (ship.Velocity - goal.Velocity).magnitude;

                float approach = Mathf.Min(maxSpeed, Mathf.Min(Kp * dist, Mathf.Sqrt(2f * ProfileDecel * dist)));
                Vector3 desired = goal.Velocity + (dist > 1e-4f ? error / dist * approach : Vector3.zero);
                Vector3 goalAccel = hasLast ? (goal.Velocity - lastGoalVelocity) / dt : Vector3.zero;   // 움직이는 목표(자전하는 지표)의 가속을 미리 더한다
                lastGoalVelocity = goal.Velocity;
                hasLast = true;

                Vector3 accel = Vector3.ClampMagnitude(goalAccel + (desired - ship.Velocity) / Tau, MaxAccel);
                CelestialBody body = ship.NearestBody;
                if (body != null && ship.Altitude < cfg.nearAltitude)
                {
                    accel += (ship.Position - body.CenterExact).ToVector3().normalized * SpaceshipMath.ShipGravity(body.Gravity, cfg);   // 시뮬레이션이 더하는 중력(9차 6단계: 우주선은 천체 중력의 70%)을 추력으로 상쇄
                }

                Vector3 local = Quaternion.Inverse(ship.transform.rotation) * accel;
                var thrust = new Vector3(
                    Mathf.Clamp(local.x / cfg.strafeAccel, -1f, 1f),
                    Mathf.Clamp(local.y / cfg.verticalAccel, -1f, 1f),
                    Mathf.Clamp(local.z / cfg.forwardAccel, -1f, 1f));

                // 자세: 가장 가까운 천체의 지표 위쪽에 맞춘다 (조종사가 가까운 지표를 기준으로 수평을 잡는 것과 같다. 접지 직전에는 착륙 지점의 위쪽과 같고, 천체가 없으면 목표 지점의 위쪽).
                // 바라보는 방향은 월드 +Z 를 지표에 투영한 쪽으로 고정한다 (위쪽과 거의 나란하면 +X).
                Vector3 up = goal.Up.normalized;
                if (body != null) up = (ship.Position - body.CenterExact).ToVector3().normalized;
                Vector3 hint = Mathf.Abs(Vector3.Dot(up, Vector3.forward)) > 0.95f ? Vector3.right : Vector3.forward;
                Quaternion wanted = SphereMath.SurfaceRotation(up, hint);
                Quaternion difference = Quaternion.Inverse(ship.transform.rotation) * wanted;
                difference.ToAngleAxis(out float angle, out Vector3 axis);
                if (angle > 180f) angle -= 360f;
                Vector3 omega = axis * (angle * AttitudeGain);   // 도/초, 기체 로컬 축 (x 피치 · y 요 · z 롤). 회전 적분이 rotation *= Euler(각속도 x dt) 이므로 오차 회전 벡터에 비례하면 수렴한다

                return new ShipInput
                {
                    Thrust = thrust,
                    LookDegrees = new Vector2(omega.y, -omega.x) * dt,   // 요 = 마우스 오른쪽(+), 피치 = 마우스 위(+) = 로컬 -X 회전
                    Roll = Mathf.Clamp(-omega.z / cfg.rollRate, -1f, 1f),   // 오른쪽 롤(+) = 로컬 -Z 회전
                    ToggleAssist = ship.AssistOn,                           // 자동 조종사는 감속 보조 · 수평 보정을 끄고 직접 속도를 다룬다
                    ToggleLevel = ship.LevelOn,
                };
            }
        }

        /// <summary>소행성의 한 지점 위 altitude(m)에 떠 있는 목표 (지점은 소행성 로컬 방향으로 고정: 소행성과 함께 움직인다)</summary>
        static Goal OnAsteroid(Asteroid asteroid, Vector3 localUp, float altitude)
        {
            Vector3 up = asteroid.transform.TransformDirection(localUp).normalized;
            DVec3 position = asteroid.CenterExact + DVec3.From(up) * (double)(asteroid.Radius + altitude);
            return new Goal { Position = position, Velocity = asteroid.VelocityAt(position), Up = up };
        }

        /// <summary>건조소 위 height(m, 건조소 원점 기준)에 떠 있는 목표 (건조소는 자전하는 행성의 자식)</summary>
        Goal OverPad(LaunchPad pad, float height)
        {
            Vector3 up = pad.transform.up;
            DVec3 position = DVec3.From(pad.transform.position + up * height);
            return new Goal { Position = position, Velocity = world.Planet.VelocityAt(position), Up = up };
        }

        /// <summary>목표가 움직이는 동안 자동 조종사로 몰고, done 이 참이 되면 끝낸다. timeoutSeconds 안에 끝나지 않으면 현재 상태와 함께 시험을 실패시킨다.</summary>
        void Fly(Autopilot pilot, string phase, System.Func<Goal> goal, float maxSpeed, System.Func<bool> done, float timeoutSeconds, bool landing = false)
        {
            int limit = Mathf.RoundToInt(timeoutSeconds / Dt);
            Spaceship ship = Ships.Ship;
            pilot.Reset();
            for (int i = 0; i < limit; i++)
            {
                world.StepFrame(Dt);
                Goal g = goal();
                ShipInput input = pilot.Step(ship, g, maxSpeed, Dt);
                if (i == 0 && ship.IsLanded) input.LandingPressed = true;
                if (landing && !ship.IsAutoLanding && ship.CanStartAutoLanding && pilot.Distance < 8f
                    && Vector3.ProjectOnPlane((g.Position - ship.Position).ToVector3(), g.Up).magnitude < 1f)
                    input.LandingPressed = true;
                Ships.Tick(Dt, input);
                if (done())
                {
                    Metric.Log($"[시나리오] {phase}: {i * Dt:F1}초, 목표까지 {pilot.Distance:F1}m, 상대 속도 {pilot.RelativeSpeed:F1} m/s, 고도 {ship.Altitude:F0}m ({(ship.NearestBody != null ? ship.NearestBody.DisplayName : "-")})");
                    return;
                }
            }
            Assert.Fail($"{phase}: {timeoutSeconds}초 안에 끝나지 않았다 - 목표까지 {pilot.Distance:F1}m, 상대 속도 {pilot.RelativeSpeed:F1} m/s, 고도 {ship.Altitude:F0}m, 속도 {ship.RelativeSpeed:F1} m/s, 경사 {ship.TiltDeg:F1}도, 착륙 {ship.LandingCount}회 / 튕김 {ship.BounceCount}회 ({ship.LastMessage})");
        }

        [Test]
        public void FromThePlanetToTheLowOrbitAsteroidAndBack_FlownByInputsOnly_LandsBothTimes_AndTheParkedShipFollowsTheAsteroid()
        {
            Asteroid asteroid = world.AsteroidNamed("L1");
            Planet planet = world.Planet;

            // 건조소: 소행성 바로 아래 지표 (그러면 약 2.3km 만 가면 된다. 소행성은 44.5 m/s 로 공전하므로 가는 동안 위치가 바뀐다)
            Vector3 padDirection = (asteroid.Center - planet.Center).normalized;
            LaunchPad pad = world.SpawnLaunchPad(padDirection);
            PlayerController player = world.SpawnPlayer(padDirection);
            TestWorld.Fund(world.Gm.Wallet, 1085, 1628);
            Assert.IsTrue(Ships.UseShipyard(pad, player), "건조");
            Spaceship ship = Ships.Ship;
            player.transform.position = ship.BoardSocket.position + ship.transform.right * 1.5f;
            Assert.IsTrue(Ships.Board(player), "탑승");
            // 착륙 지점: 소행성에서 행성을 마주 보는 면 (소행성 로컬 고정). 행성에서 곧장 날아가도 소행성 몸체를 통과하지 않는다 (반대쪽 면에 두면 직선 비행이 소행성을 뚫고 뒤집힌 채 부딪힌다)
            Vector3 siteLocalUp = asteroid.transform.InverseTransformDirection(-padDirection);
            float distanceToAsteroid = (float)(asteroid.CenterExact - ship.Position).Length - asteroid.Radius;
            Metric.Log($"[시나리오] 출발: 소행성 L1 까지 {distanceToAsteroid:F0}m (지표 기준), 행성 자전 {planet.RotationSpeedDeg:F2}도/초");

            var pilot = new Autopilot(Cfg);
            float cruise = 250f;

            // ① 이륙해서 소행성 위 120m 까지 날아간다
            Fly(pilot, "① 행성 -> 소행성 위 120m", () => OnAsteroid(asteroid, siteLocalUp, 120f), cruise,
                () => pilot.Distance < 12f && pilot.RelativeSpeed < 6f, 90f);
            Assert.AreSame(asteroid, ship.NearestBody, "도착했을 때 가장 가까운 천체는 소행성");
            Assert.IsFalse(ship.IsLanded);
            Assert.AreEqual(0f, ship.GearDeploy, 1e-3f, "높이 120m(> 85m): 착륙 다리는 접혀 있다");

            // ② 내려와 착륙한다 (목표를 지표 0.4m 아래에 두어 접지가 일어나게 한다. 접근 속도 상한 6 m/s)
            Fly(pilot, "② 소행성 착륙", () => OnAsteroid(asteroid, siteLocalUp, -0.4f), 6f, () => ship.IsLanded, 60f, landing: true);
            Assert.AreEqual(1, ship.LandingCount, "착륙 성공 1회");
            Assert.AreEqual(0, ship.BounceCount, "튕기지 않았다");
            Assert.AreSame(asteroid, ship.LandedBody);
            Assert.AreSame(asteroid.transform, ship.transform.parent, "소행성의 자식 (주차)");
            Assert.LessOrEqual(ship.LastTouchSpeed, Cfg.landingMaxSpeed);
            Assert.LessOrEqual(ship.LastTouchTilt, Cfg.landingMaxTiltDeg);
            Metric.Log($"[시나리오] 소행성 착륙: 접지 속도 {ship.LastTouchSpeed:F2} m/s (최대 {Cfg.landingMaxSpeed}), 접지 경사 {ship.LastTouchTilt:F1}도 (최대 {Cfg.landingMaxTiltDeg})");

            // ③ 하차해서 걷는다
            Assert.IsTrue(Ships.Disembark(), "하차");
            Assert.AreSame(asteroid, player.CurrentBody, "소행성 위에 선다");
            Vector3 shipLocalBefore = ship.transform.localPosition;
            Vector3 shipWorldBefore = ship.transform.position;
            Vector3 playerLocalBefore = asteroid.transform.InverseTransformPoint(player.transform.position);
            for (int i = 0; i < 180; i++)
            {
                world.StepFrame(Dt);
                player.Step(Dt, Vector2.up, false, 0f);
            }
            Vector3 playerLocalAfter = asteroid.transform.InverseTransformPoint(player.transform.position);
            float walked = Vector3.Distance(playerLocalBefore, playerLocalAfter);
            float asteroidMoved = Vector3.Distance(shipWorldBefore, ship.transform.position);
            Assert.Greater(walked, 5f, "3초 동안 걸었다");
            Assert.AreSame(asteroid, player.CurrentBody, "걷는 동안 소행성에 서 있다");
            Assert.Less(Vector3.Distance(shipLocalBefore, ship.transform.localPosition), 1e-3f, "주차한 우주선은 소행성 로컬 위치를 지킨다");
            Assert.Greater(asteroidMoved, 80f, "그 3초 동안 소행성(과 우주선)은 월드에서 130m 쯤 공전했다");
            Assert.Less(Vector3.Distance(player.transform.position, ship.transform.position), 40f, "플레이어도 소행성과 함께 움직여 우주선 근처에 있다");
            Metric.Log($"[시나리오] 소행성 위 걷기: 3초에 {walked:F1}m 걷는 동안 소행성(주차한 우주선)은 월드에서 {asteroidMoved:F0}m 공전, 우주선 로컬 위치 변화 {Vector3.Distance(shipLocalBefore, ship.transform.localPosition):F5}m");

            // ④ 우주선 옆으로 돌아와 다시 탑승한다
            Vector3 socketLocal = asteroid.transform.InverseTransformPoint(ship.BoardSocket.position);
            Vector3 besideLocal = socketLocal + asteroid.transform.InverseTransformDirection(ship.transform.right) * 2f;
            player.EnterBody(asteroid, besideLocal.normalized, 0f, Vector3.forward);
            Assert.IsTrue(Ships.CanBoard(player, out float boardDistance), "탑승 거리 안 (" + boardDistance.ToString("F1") + "m)");
            Assert.IsTrue(Ships.Board(player), "다시 탑승");

            // ⑤ 이륙(소행성 위 120m)한 뒤 행성 건조소 위 120m 까지 돌아온다 (행성은 소행성 '아래'에 있으므로 곧바로 건조소를 목표로 하면 위로 추력하지 않아 이륙하지 못한다)
            Fly(pilot, "⑤ 소행성 이륙 (위 120m)", () => OnAsteroid(asteroid, siteLocalUp, 120f), cruise, () => pilot.Distance < 12f && pilot.RelativeSpeed < 6f, 60f);
            Assert.IsFalse(ship.IsLanded, "이륙했다");
            Fly(pilot, "⑤ 소행성 -> 건조소 위 120m", () => OverPad(pad, 120f), cruise, () => pilot.Distance < 12f && pilot.RelativeSpeed < 6f, 90f);
            Assert.AreSame(planet, ship.NearestBody, "도착했을 때 가장 가까운 천체는 행성");

            // ⑥ 건조소 갑판에 착륙한다 (갑판 높이 1.1m 보다 0.4m 낮은 곳을 목표로)
            Fly(pilot, "⑥ 건조소 착륙", () => OverPad(pad, Cfg.shipyardDeckHeight - 0.4f), 6f, () => ship.IsLanded, 60f, landing: true);
            Assert.AreEqual(2, ship.LandingCount, "착륙 성공 2회 (소행성 + 건조소)");
            Assert.AreEqual(0, ship.BounceCount, "한 번도 튕기지 않았다");
            Assert.AreSame(planet, ship.LandedBody);
            Vector3 local = pad.transform.InverseTransformPoint(ship.transform.position);
            float offset = new Vector2(local.x, local.z).magnitude;
            Assert.LessOrEqual(offset, 3f, "건조소 가운데에서 3m 안에 내렸다");
            Assert.AreEqual(Cfg.shipyardDeckHeight, local.y, 0.05f, "갑판 높이에 앉았다");
            Metric.Log($"[시나리오] 건조소 착륙: 접지 속도 {ship.LastTouchSpeed:F2} m/s, 접지 경사 {ship.LastTouchTilt:F1}도, 건조소 가운데에서 {offset:F2}m 벗어남, 갑판 높이 {local.y:F2}m");

            // ⑦ 하차: 행성 위에 선다
            Assert.IsTrue(Ships.Disembark());
            Assert.AreSame(planet, player.CurrentBody);
            Assert.IsFalse(Ships.IsPiloting);
        }
    }
}
