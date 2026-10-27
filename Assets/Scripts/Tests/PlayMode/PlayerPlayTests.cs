using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>구면 위 걷기 / 점프 / 중력 / 자전 / 충돌 / 카메라</summary>
    public class PlayerPlayTests
    {
        const float Dt = 1f / 60f;
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create();

        [TearDown]
        public void TearDown() => world.Dispose();

        [Test]
        public void WalkingAroundTheWholePlanet_KeepsTheFeetOnTheSurface_AndComesBackToTheStart()
        {
            // 반지름 6000m 한 바퀴(둘레 37699m)는 8m/s 로 약 78분(1/60초 프레임 28만 개)이라 이 테스트만 고정 dt 를 게임이 허용하는 최대값(0.05초,
            // PlayerController.Update 가 dt 를 이 값으로 자른다)으로 키워 9만 4천 걸음으로 돈다. 1/60초 프레임으로 반 바퀴를 걷는
            // 시뮬레이션(시작점 -> 정반대 지점)은 PlanetScalePlayTests 가 맡는다.
            const float stepDt = 0.05f;
            PlayerController p = world.SpawnPlayer(TestWorld.Dir(30f, 20f));
            Planet planet = world.Planet;
            float speed = world.Config.player.moveSpeed;
            Vector3 start = p.transform.position;
            float circumference = 2f * Mathf.PI * planet.Radius;
            int steps = Mathf.RoundToInt(circumference / speed / stepDt);

            float maxAltitude = 0f, maxTilt = 0f;
            for (int i = 0; i < steps; i++)
            {
                p.Step(stepDt, new Vector2(0f, 1f), false, 0f);
                maxAltitude = Mathf.Max(maxAltitude, Mathf.Abs(p.Altitude));
                Vector3 radial = (p.transform.position - planet.Center).normalized;
                maxTilt = Mathf.Max(maxTilt, SphereMath.AngleBetween(p.transform.up, radial));
            }

            float closure = Vector3.Distance(start, p.transform.position);
            Assert.Less(maxAltitude, 0.02f, "걷는 동안 고도가 유지돼야 한다");
            Assert.Less(maxTilt, 0.05f, "머리 방향이 항상 행성 중심 반대쪽");
            Assert.Less(closure, 3f, "한 바퀴를 걸으면 출발점 근처로 돌아온다");
            Metric.Log($"행성 한 바퀴 걷기(dt {stepDt}초): 둘레 {circumference:F1}m / 속도 {speed}m/s -> {steps}걸음, 최대 고도 오차 {maxAltitude:F4}m, 최대 기울기 오차 {maxTilt:F4}°, 출발점까지 {closure:F2}m");
        }

        [Test]
        public void WalkingSpeed_MatchesTheConfig()
        {
            PlayerController p = world.SpawnPlayer(Vector3.up);
            Vector3 start = p.transform.position;
            float speed = world.Config.player.moveSpeed;
            float accel = world.Config.player.groundAcceleration;

            for (int i = 0; i < 600; i++) p.Step(Dt, new Vector2(0f, 1f), false, 0f);

            float walked = world.Planet.SurfaceDistance(start, p.transform.position);
            float expected = speed * 10f - speed * speed / (2f * accel); // 가속 구간 손실 보정
            Assert.That(walked, Is.EqualTo(expected).Within(0.6f));
            Metric.Log($"걷기 속도: 10초 이동 {walked:F2}m (설정 {speed}m/s -> 기대 {expected:F2}m)");
        }

        [Test]
        public void Jump_ReachesTheConfiguredHeight_ThenLandsAgain()
        {
            PlayerController p = world.SpawnPlayer(Vector3.up);
            float height = world.Config.player.jumpHeight;
            float g = world.Planet.Gravity;

            p.Step(Dt, Vector2.zero, false, 0f);
            Assert.IsTrue(p.IsGrounded);

            p.Step(Dt, Vector2.zero, true, 0f);
            Assert.IsFalse(p.IsGrounded);
            float apex = p.Altitude;
            int airSteps = 1;
            while (!p.IsGrounded && airSteps < 600)
            {
                p.Step(Dt, Vector2.zero, false, 0f);
                apex = Mathf.Max(apex, p.Altitude);
                airSteps++;
            }

            float expectedAir = 2f * Mathf.Sqrt(2f * height / g);
            Assert.That(apex, Is.EqualTo(height).Within(0.15f));
            Assert.That(airSteps * Dt, Is.EqualTo(expectedAir).Within(0.08f));
            Assert.That(p.Altitude, Is.LessThan(0.02f));
            Metric.Log($"점프: 최고 높이 {apex:F2}m (설정 {height}m), 체공 {airSteps * Dt:F2}초 (기대 {expectedAir:F2}초), 중력 {g}m/s²");
        }

        [Test]
        public void CannotJumpWhileInTheAir()
        {
            PlayerController p = world.SpawnPlayer(Vector3.up);
            p.Step(Dt, Vector2.zero, false, 0f);
            p.Step(Dt, Vector2.zero, true, 0f);
            for (int i = 0; i < 5; i++) p.Step(Dt, Vector2.zero, false, 0f);
            float before = p.Altitude;
            float speedBefore = p.Velocity.magnitude;

            p.Step(Dt, Vector2.zero, true, 0f); // 공중에서 점프 입력

            Assert.Less(p.Velocity.magnitude, speedBefore + 0.01f, "공중 점프로 가속되면 안 된다");
            Assert.IsFalse(p.IsGrounded);
            Assert.Less(p.Altitude - before, 9f * Dt);
        }

        [Test]
        public void Gravity_PullsTowardThePlanetCenter_FromEverySideOfThePlanet()
        {
            Planet planet = world.Planet;
            PlayerController p = world.SpawnPlayer(Vector3.up);
            Vector3[] directions =
            {
                Vector3.up, Vector3.down, Vector3.right, Vector3.left, Vector3.forward, Vector3.back,
                new Vector3(1f, 1f, 1f).normalized, new Vector3(-1f, -1f, 0.5f).normalized,
            };
            float expectedFall = Mathf.Sqrt(2f * 10f / planet.Gravity);
            float worstTime = 0f, worstDrift = 0f;

            foreach (Vector3 dir in directions)
            {
                p.PlaceOnSurface(dir);
                Vector3 landing = p.transform.position;
                p.transform.position = landing + dir * 10f; // 지표 위 10m 상공
                int steps = 0;
                do
                {
                    p.Step(Dt, Vector2.zero, false, 0f); // PlaceOnSurface 직후엔 IsGrounded=true 이므로 한 번은 먼저 진행해야 한다
                    steps++;
                } while (!p.IsGrounded && steps < 600);

                Assert.That(p.Altitude, Is.LessThan(0.02f), $"방향 {dir}: 지표에 착지");
                float drift = Vector3.Distance(landing, p.transform.position);
                Assert.Less(drift, 0.05f, $"방향 {dir}: 중심 방향으로 곧게 떨어진다");
                Assert.That(steps * Dt, Is.EqualTo(expectedFall).Within(0.08f), $"방향 {dir}: 낙하 시간");
                worstTime = Mathf.Max(worstTime, Mathf.Abs(steps * Dt - expectedFall));
                worstDrift = Mathf.Max(worstDrift, drift);
            }
            Metric.Log($"중력: {directions.Length}개 방향(위·아래·옆 포함)에서 10m 낙하 -> 낙하 시간 오차 최대 {worstTime:F3}초 (기대 {expectedFall:F2}초), 옆으로 밀린 거리 최대 {worstDrift:F4}m");
        }

        [Test]
        public void ThePlayerRidesThePlanetRotation()
        {
            Planet planet = world.Planet;
            PlayerController p = world.SpawnPlayer(TestWorld.Dir(30f, 40f));
            p.Step(Dt, Vector2.zero, false, 0f);
            Vector3 worldStart = p.transform.position;
            Vector3 localStart = planet.transform.InverseTransformPoint(worldStart);

            for (int i = 0; i < 1200; i++)
            {
                planet.Rotate(world.Config.planet.rotationSpeedDeg * Dt); // 20초
                p.Step(Dt, Vector2.zero, false, 0f);
            }

            Vector3 localEnd = planet.transform.InverseTransformPoint(p.transform.position);
            float drift = Vector3.Distance(localStart, localEnd);
            float moved = Vector3.Distance(worldStart, p.transform.position);
            Assert.Less(drift, 0.02f, "행성 좌표계에서 제자리");
            Assert.Greater(moved, 3f, "월드 좌표로는 자전 때문에 움직였다");
            Metric.Log($"자전: 20초 동안 행성 각도 {world.Config.planet.rotationSpeedDeg * 20f:F1}° 회전 -> 플레이어 월드 이동 {moved:F2}m, 행성 기준 흔들림 {drift:F4}m");
        }

        [Test]
        public void TheBuildingBlocksThePlayer()
        {
            PlayerController p = world.SpawnPlayer(Vector3.up);
            Vector3 forward = p.transform.forward;
            Building turret = world.SpawnBuilding(BuildingKind.Turret, world.Offset(Vector3.up, 6f, forward));
            CapsuleCollider col = turret.GetComponent<CapsuleCollider>();
            float contact = col.radius + world.Config.player.radius;

            // 기둥을 정면으로 밀고 들어가면 옆으로 미끄러져 돌아갈 수 있다(정상). 그래서 "반대편으로 못 넘어간다"가 아니라
            // "어느 프레임에서도 건물 안으로 파고들지 않는다"를 본다.
            float closest = float.MaxValue;
            for (int i = 0; i < 240; i++)
            {
                p.Step(Dt, new Vector2(0f, 1f), false, 0f);
                closest = Mathf.Min(closest, Vector3.Distance(p.transform.position, turret.transform.position));
            }

            float finalDistance = Vector3.Distance(p.transform.position, turret.transform.position);
            Assert.GreaterOrEqual(closest, contact - 0.15f, "건물 안으로 파고들면 안 된다");
            Assert.LessOrEqual(closest, contact + 0.15f, "건물까지 실제로 다가가 부딪혔다");
            Assert.Less(finalDistance, contact + 1.5f, "벽에 붙어 서 있다(옆으로 미끄러져 돌 수는 있다)");
            Metric.Log($"건물 충돌: 4초간 전진 -> 가장 가까웠을 때 건물 중심까지 {closest:F2}m, 마지막 {finalDistance:F2}m (접촉 거리 {contact:F2}m)");
        }

        [UnityTest]
        public IEnumerator PressingV_SwitchesBetweenFirstAndThirdPerson()
        {
            // 반지름 6000m 에서는 자전(0.8°/초)이 프레임당 수십 cm~1m 다. 코루틴은 Update 뒤 LateUpdate(카메라 배치) 앞에서 재개되므로
            // 카메라가 한 프레임 전 위치로 보인다. 카메라 모드 검사는 자전과 무관해서 이 테스트에서는 자전을 멈춘다. (1차 150m 에서는 프레임당 약 3cm 라 가려져 있었다)
            world.Planet.RotationSpeedDeg = 0f;
            var input = new FakeInput();
            GameInput.Source = input;
            Camera cam = world.CreateCamera();
            PlayerController p = world.SpawnPlayer(Vector3.up);
            var rig = p.GetComponent<PlayerCameraRig>();
            PlayerConfig s = world.Config.player;
            Transform model = p.transform.Find("Model");
            PlayerAvatar avatar = model.GetComponent<PlayerAvatar>();

            yield return null;
            Vector3 head = p.transform.position + p.transform.up * s.eyeHeight;
            Assert.AreEqual(CameraMode.FirstPerson, rig.Mode);
            Assert.That(Vector3.Distance(cam.transform.position, head), Is.LessThan(0.01f), "1인칭: 카메라가 눈 위치");
            Assert.That(cam.fieldOfView, Is.EqualTo(s.firstPersonFov).Within(0.01f));
            // 에셋 연결 5단계: 몸체 오브젝트를 끄지 않고 메시만 숨긴다 (그림자는 유지) - 렌더러는 켜진 채 ShadowsOnly
            Assert.IsFalse(avatar.BodyVisible, "1인칭에서는 몸체 메시를 숨긴다");
            Assert.IsTrue(model.gameObject.activeSelf, "1인칭에서도 몸체 오브젝트는 켜져 있다 (그림자 · 뼈)");

            input.CameraTogglePressed = true;
            yield return null;
            input.CameraTogglePressed = false;
            Assert.AreEqual(CameraMode.ThirdPerson, rig.Mode);

            yield return new WaitForSeconds(s.cameraBlendSeconds + 0.3f);
            head = p.transform.position + p.transform.up * s.eyeHeight;
            float expected = new Vector3(s.thirdPersonShoulder, s.thirdPersonHeight, s.thirdPersonDistance).magnitude;
            Assert.That(Vector3.Distance(cam.transform.position, head), Is.EqualTo(expected).Within(0.05f), "3인칭 카메라 거리");
            Assert.Less(Vector3.Dot(cam.transform.position - head, p.transform.forward), -s.thirdPersonDistance + 0.5f, "플레이어 뒤쪽");
            Assert.That(cam.fieldOfView, Is.EqualTo(s.thirdPersonFov).Within(0.1f));
            Assert.IsTrue(avatar.BodyVisible, "3인칭에서는 몸체가 보인다");
            Metric.Log($"카메라 전환: 1인칭(눈 위치, FOV {s.firstPersonFov}) <-> 3인칭(거리 {expected:F2}m, FOV {s.thirdPersonFov})");

            input.CameraTogglePressed = true;
            yield return null;
            input.CameraTogglePressed = false;
            Assert.AreEqual(CameraMode.FirstPerson, rig.Mode);
            yield return new WaitForSeconds(s.cameraBlendSeconds + 0.3f);
            head = p.transform.position + p.transform.up * s.eyeHeight;
            Assert.That(Vector3.Distance(cam.transform.position, head), Is.LessThan(0.01f));
        }

        [UnityTest]
        public IEnumerator MouseLook_TurnsThePlayerAndTiltsTheCamera()
        {
            // 반지름 6000m 에서는 자전(0.8°/초)이 프레임당 수십 cm~1m 다. 코루틴은 Update 뒤 LateUpdate(카메라 배치) 앞에서 재개되므로
            // 카메라가 한 프레임 전 위치로 보인다. 카메라 모드 검사는 자전과 무관해서 이 테스트에서는 자전을 멈춘다. (1차 150m 에서는 프레임당 약 3cm 라 가려져 있었다)
            world.Planet.RotationSpeedDeg = 0f;
            var input = new FakeInput();
            GameInput.Source = input;
            Camera cam = world.CreateCamera();
            PlayerController p = world.SpawnPlayer(Vector3.up);
            var rig = p.GetComponent<PlayerCameraRig>();
            float sens = world.Config.player.mouseSensitivity;

            yield return null;
            Vector3 forwardBefore = p.transform.forward;

            input.Look = new Vector2(450f, 300f); // 오른쪽 + 위
            yield return null;
            input.Look = Vector2.zero;
            yield return null;

            float yaw = Vector3.SignedAngle(forwardBefore, p.transform.forward, p.transform.up);
            Assert.That(yaw, Is.EqualTo(450f * sens).Within(0.5f), "오른쪽으로 마우스 -> 오른쪽으로 회전");
            Assert.That(rig.Pitch, Is.EqualTo(300f * sens).Within(0.01f), "위로 마우스 -> 위를 본다");
            Assert.Greater(Vector3.Dot(cam.transform.forward, p.transform.up), 0.3f, "카메라가 위를 향한다");

            input.Look = new Vector2(0f, 100000f);
            yield return null;
            input.Look = Vector2.zero;
            Assert.That(rig.Pitch, Is.EqualTo(world.Config.player.pitchLimit).Within(0.01f), "시점 상하 한계");
        }
    }
}
