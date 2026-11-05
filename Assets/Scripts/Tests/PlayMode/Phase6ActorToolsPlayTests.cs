using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>실제 Update 루프에서 개발 배속과 actor 입력/비행의 경계를 검증한다.</summary>
    public sealed class Phase6ActorToolsPlayTests
    {
        const float Dt = 1f / 60f;
        static readonly int[] Multipliers = { 1, 8, 64 };
        TestWorld world;
        FakeInput input;
        float savedCapture, savedTimeScale;
        PlayerController Player => world.Gm.Player;

        [SetUp]
        public void Setup()
        {
            savedCapture = Time.captureDeltaTime;
            savedTimeScale = Time.timeScale;
            Time.captureDeltaTime = Dt;
            Time.timeScale = 1;
        }

        [TearDown]
        public void Cleanup()
        {
            world?.Dispose();
            world = null;
            Time.captureDeltaTime = savedCapture;
            Time.timeScale = savedTimeScale;
        }

        void Create(int multiplier, bool headquarters = false)
        {
            world?.Dispose();
            world = TestWorld.Create(c =>
            {
                c.spaceship.levelDefaultOn = false;
                c.spaceship.assistDefaultOn = false;
                c.spaceship.altitudeHoldDefaultOn = true;   // 9차 6단계: 이 시험의 비행 수치(구면 껍질을 따르는 호 길이 · 반지름 유지)는 고도 자동 유지가 켜진 비행의 것이다. 새 기본은 꺼짐이라 켜고 시작한다
            }, withPlayer: true, withHeadquarters: headquarters);
            world.Planet.RotationSpeedDeg = 0;
            input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();
            Player.PlaceOnSurface(Vector3.up);
            world.UseMultiplier(multiplier, forceDriver: false);
            Assert.IsTrue(world.Gm.PlayerControlActive);
            Assert.IsFalse(world.Gm.Dev.FlightEnabled);
            Assert.IsFalse(world.Gm.Dev.InfiniteResourcesEnabled);
        }

        static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        double Arc(Vector3 a, Vector3 b)
        {
            Vector3 center = world.Planet.Center;
            double ax = a.x - center.x, ay = a.y - center.y, az = a.z - center.z;
            double bx = b.x - center.x, by = b.y - center.y, bz = b.z - center.z;
            double cx = ay * bz - az * by, cy = az * bx - ax * bz, cz = ax * by - ay * bx;
            return Math.Atan2(Math.Sqrt(cx * cx + cy * cy + cz * cz), ax * bx + ay * by + az * bz) * world.Planet.Radius;
        }

        static double RotationAngle(Quaternion a, Quaternion b)
        {
            double dot = a.x * (double)b.x + a.y * (double)b.y + a.z * (double)b.z + a.w * (double)b.w;
            double aa = a.x * (double)a.x + a.y * (double)a.y + a.z * (double)a.z + a.w * (double)a.w;
            double bb = b.x * (double)b.x + b.y * (double)b.y + b.z * (double)b.z + b.w * (double)b.w;
            return 2 * Math.Acos(Math.Min(1, Math.Abs(dot) / Math.Sqrt(aa * bb))) * 180 / Math.PI;
        }

        [UnityTest]
        public IEnumerator RealFrames_WalkingConsumesTheSameSmallGameSteps_AtX1X8X64()
        {
            yield return null;
            foreach (int multiplier in Multipliers)
            {
                Create(multiplier);
                yield return null;
                Player.PlaceOnSurface(Vector3.up);
                Vector3 start = Player.transform.position;
                double time = world.Gm.PlayTime;
                input.Move = Vector2.up;
                yield return Frames(60);
                input.Move = Vector2.zero;
                double expected = 0, speed = 0;
                for (int i = 0; i < 60 * multiplier; i++)
                {
                    speed = Math.Min(world.Config.player.moveSpeed, speed + world.Config.player.groundAcceleration * Dt);
                    expected += speed * Dt;
                }
                Assert.AreEqual(multiplier, world.Gm.PlayTime - time, .002);
                Assert.AreEqual(expected, Arc(start, Player.transform.position), .03, "이중 Update나 단일 큰 dt로 가속하지 않는다: x" + multiplier);
                Assert.Less(Mathf.Abs(Player.Altitude), .02);
                Assert.AreEqual(multiplier > 1, world.Gm.Sim.DrivesThisFrame);
                Metric.Log("P6 actor walk x" + multiplier + ": distance=" + Arc(start, Player.transform.position).ToString("F4") + ", expected=" + expected.ToString("F4"));
            }
        }

        [UnityTest]
        public IEnumerator RealFrames_AJumpPressIsConsumedOnce_EvenWhenOneFrameOutlastsTheWholeJump()
        {
            yield return null;
            foreach (int multiplier in Multipliers)
            {
                Create(multiplier);
                yield return null;
                Player.PlaceOnSurface(Vector3.up);
                input.JumpPressed = true;
                yield return null;
                input.JumpPressed = false;
                double altitude = 0, velocity = Math.Sqrt(2 * world.Planet.Gravity * world.Config.player.jumpHeight);
                for (int i = 0; i < multiplier; i++)
                {
                    if (i > 0)
                    {
                        if (altitude <= .02 && velocity <= 0) velocity = 0;
                        else velocity -= world.Planet.Gravity * Dt;
                    }
                    altitude += velocity * Dt;
                    if (altitude < 0) { altitude = 0; velocity = 0; }
                }
                Assert.AreEqual(altitude, Player.Altitude, .015, "동일 Pressed가 다음 점프를 만들지 않는다: x" + multiplier);
                Assert.AreEqual(altitude <= .02, Player.IsGrounded);
                if (multiplier == 64) Assert.IsTrue(Player.IsGrounded, "64개 스텝 안에서 한 번 점프하고 착지했다");
            }
        }

        [UnityTest]
        public IEnumerator RealFrames_PlayerYawAndPitchUseMousePixelsOnce_AtEveryMultiplier()
        {
            yield return null;
            foreach (int multiplier in Multipliers)
            {
                Create(multiplier);
                yield return null;
                Player.PlaceOnSurface(Vector3.up);
                PlayerCameraRig rig = Player.GetComponent<PlayerCameraRig>();
                rig.SetPitch(0);
                Quaternion start = Player.transform.rotation;
                input.Look = new Vector2(5, 3);
                yield return Frames(30);
                input.Look = Vector2.zero;
                Quaternion expected = Quaternion.AngleAxis(5 * world.Config.player.mouseSensitivity * 30, Vector3.up) * start;
                Assert.Less(RotationAngle(expected, Player.transform.rotation), .025, "요는 프레임당 한 번: x" + multiplier);
                Assert.AreEqual(3 * world.Config.player.mouseSensitivity * 30, rig.Pitch, .001f, "피치는 실제 프레임 입력 그대로");
            }
        }

        BoxCollider WallAhead(float distance)
        {
            Building building = world.SpawnTurret(world.Offset(Vector3.up, distance, Player.transform.forward));
            foreach (Collider collider in building.GetComponentsInChildren<Collider>()) collider.enabled = false;
            BoxCollider wall = building.gameObject.AddComponent<BoxCollider>();
            wall.center = Vector3.up * 5;
            wall.size = new Vector3(40, 10, .2f); // 작은 최종 위치 검사만으로 건너뛸 수 있는 얇고 넓은 건물 벽.
            Physics.SyncTransforms();
            return wall;
        }

        [UnityTest]
        public IEnumerator RealFrames_NormalWalkingCannotTunnelThroughAThinBuilding_AtX1X8X64()
        {
            yield return null;
            foreach (int multiplier in Multipliers)
            {
                Create(multiplier);
                yield return null;
                Player.PlaceOnSurface(Vector3.up);
                BoxCollider wall = WallAhead(6);
                input.Move = Vector2.up;
                for (int frame = 0; frame < 60; frame++)
                {
                    yield return null;
                    Vector3 local = wall.transform.InverseTransformPoint(Player.transform.position);
                    Assert.LessOrEqual(local.z, -wall.size.z * .5f - world.Config.player.radius + .02f, "벽의 반대편으로 건너뛰지 않는다: x" + multiplier);
                }
                input.Move = Vector2.zero;
                float finalZ = wall.transform.InverseTransformPoint(Player.transform.position).z;
                Assert.Greater(finalZ, -wall.size.z * .5f - world.Config.player.radius - .1f, "실제로 벽에 도달했다");
                Assert.IsTrue(Player.GetComponent<CapsuleCollider>().enabled);
            }
        }

        [UnityTest]
        public IEnumerator RealFrames_FlightAscendsDescendsBoostsTenfoldAndRestoresTheGroundAndCollider()
        {
            yield return null;
            foreach (int multiplier in Multipliers)
            {
                Create(multiplier);
                yield return null;
                Player.PlaceOnSurface(Vector3.up);
                Assert.IsTrue(world.Gm.Dev.TrySetFlight(true));
                Player.SyncFlightMode();
                CapsuleCollider collider = Player.GetComponent<CapsuleCollider>();
                Assert.IsFalse(collider.enabled);
                float seconds = Dt * multiplier;
                input.AscendHeld = true;
                yield return null;
                float baseGain = Player.Altitude;
                Assert.AreEqual(world.Config.devTools.flightSpeed * seconds, baseGain, .015f);
                input.AscendHeld = false; input.DescendHeld = true;
                yield return null;
                Assert.AreEqual(0, Player.Altitude, .015f, "하강은 상승을 되짚는다");
                input.DescendHeld = false; input.AscendHeld = true; input.BoostHeld = true;
                yield return null;
                float boosted = Player.Altitude;
                Assert.AreEqual(baseGain * world.Config.devTools.flightBoostMultiplier, boosted, .03f);
                Assert.AreEqual(10, world.Config.devTools.flightBoostMultiplier);
                input.AscendHeld = false; input.BoostHeld = false;
                yield return null;
                Assert.AreEqual(boosted, Player.Altitude, .01f, "입력 없이는 중력으로 떨어지지 않는다");
                input.DescendHeld = true; input.BoostHeld = true;
                yield return null;
                input.BoostHeld = false;
                yield return null;
                input.DescendHeld = false;
                Assert.Less(Player.Altitude, -.5f, "비행 중 지표 충돌 보정도 꺼져 있다");
                Assert.IsTrue(world.Gm.Dev.TrySetFlight(false));
                Player.SyncFlightMode();
                Assert.IsTrue(collider.enabled);
                Assert.AreEqual(0, Player.Altitude, .01f);
                Assert.IsTrue(Player.IsGrounded);
            }
        }

        [UnityTest]
        public IEnumerator RealFrames_FlightPassesThroughAnActualBuilding_ThenWalkingCollidesAgain()
        {
            yield return null;
            Create(8);
            yield return null;
            Player.PlaceOnSurface(Vector3.up);
            BoxCollider wall = WallAhead(6);
            Assert.IsTrue(world.Gm.Dev.TrySetFlight(true));
            input.Move = Vector2.up;
            yield return Frames(3);
            input.Move = Vector2.zero;
            Assert.Greater(wall.transform.InverseTransformPoint(Player.transform.position).z, world.Config.player.radius, "콜라이더를 실제로 통과했다");
            Assert.IsFalse(Player.GetComponent<CapsuleCollider>().enabled);
            world.Gm.Dev.TrySetFlight(false);
            Player.SyncFlightMode();
            Player.PlaceOnSurface(Vector3.up);
            input.Move = Vector2.up;
            yield return Frames(30);
            input.Move = Vector2.zero;
            Assert.LessOrEqual(wall.transform.InverseTransformPoint(Player.transform.position).z, -.48f);
            Assert.IsTrue(Player.GetComponent<CapsuleCollider>().enabled);
        }

        [Test]
        public void FlightRestoresAPreviouslyDisabledColliderWithoutEnablingIt()
        {
            Create(1);
            CapsuleCollider collider = Player.GetComponent<CapsuleCollider>();
            collider.enabled = false;
            Assert.IsTrue(world.Gm.Dev.TrySetFlight(true));
            Player.SyncFlightMode();
            Assert.IsFalse(collider.enabled);
            world.Gm.Dev.TrySetFlight(false);
            Player.SyncFlightMode();
            Assert.IsFalse(collider.enabled, "비행 도구가 원래 꺼져 있던 충돌체를 켜지 않는다");
        }

        [Test]
        public void FlightIsClearedByDeathAndBoarding_AndCannotReturnAfterRespawnOrDisembark()
        {
            Create(1, headquarters: true);
            PlayerHealth health = world.Gm.PlayerHealth;
            Assert.IsTrue(world.Gm.Dev.TrySetFlight(true));
            Player.SyncFlightMode();
            health.TakeHit(health.MaxHitPoints);
            Assert.IsTrue(health.IsDead);
            Assert.IsFalse(world.Gm.Dev.FlightEnabled);
            Assert.IsFalse(Player.GetComponent<CapsuleCollider>().enabled);
            Assert.IsFalse(world.Gm.Dev.TrySetFlight(true));
            world.StepWorld(world.Config.health.respawnSeconds);
            Assert.IsFalse(health.IsDead);
            Assert.IsFalse(world.Gm.Dev.FlightEnabled, "부활 후 raw 비행 플래그가 되살아나지 않는다");
            Assert.IsTrue(Player.GetComponent<CapsuleCollider>().enabled);
            Spaceship ship = HudShipTestUtil.BuildShip(world, world.SpawnLaunchPad(Vector3.down));
            HudShipTestUtil.WalkToBoardSocket(world, ship);
            Assert.IsTrue(world.Gm.Dev.TrySetFlight(true));
            Player.SyncFlightMode();
            Assert.IsTrue(world.Gm.Ships.Board(Player));
            Assert.IsFalse(world.Gm.Dev.FlightEnabled);
            Assert.IsFalse(Player.GetComponent<CapsuleCollider>().enabled);
            Assert.IsFalse(world.Gm.Dev.TrySetFlight(true));
            Assert.IsTrue(world.Gm.Ships.Disembark());
            Assert.IsFalse(world.Gm.Dev.FlightEnabled);
            Assert.IsTrue(Player.GetComponent<CapsuleCollider>().enabled);
        }

        Spaceship FlyingShip()
        {
            Spaceship ship = HudShipTestUtil.BuildAndBoard(world, out _);
            Vector3 up = Vector3.up;
            DVec3 position = world.Planet.CenterExact + DVec3.From(up) * (world.Planet.Radius + world.Config.spaceship.nearAltitude + 1000);
            ship.BeginFlight(position, Vector3.zero, SphereMath.SurfaceRotation(up, Vector3.forward));
            return ship;
        }

        [UnityTest]
        public IEnumerator RealFrames_ShipMousePitchYawAndInertiaStayInRealTime_AtX1X8X64()
        {
            yield return null;
            Quaternion baseline = Quaternion.identity;
            foreach (int multiplier in Multipliers)
            {
                Create(multiplier);
                yield return null;
                Spaceship ship = FlyingShip();
                input.Look = new Vector2(5, 3);
                yield return Frames(30);
                input.Look = Vector2.zero;
                yield return Frames(10); // 입력이 멈춘 뒤의 관성 감쇠도 실제 시간이어야 한다.
                Quaternion actual = ship.transform.rotation;
                if (multiplier == 1) baseline = actual;
                else Assert.Less(RotationAngle(baseline, actual), .025, "마우스 응답과 관성은 배속에 무관: x" + multiplier);
                Assert.Greater(RotationAngle(SphereMath.SurfaceRotation(Vector3.up, Vector3.forward), actual), 5, "실제 마우스 회전 양성 대조");
                Assert.IsTrue(ship.State == ShipState.Flying && world.Gm.Ships.IsPiloting);
            }
        }

        [UnityTest]
        public IEnumerator RealFrames_ShipThrustAndKeyboardRollUseGameTime_AndInputTogglesRunOnce()
        {
            yield return null;
            foreach (int multiplier in Multipliers)
            {
                Create(multiplier);
                yield return null;
                Spaceship ship = FlyingShip();
                Quaternion start = ship.transform.rotation;
                input.RollRightHeld = true;
                yield return Frames(30);
                input.RollRightHeld = false;
                double rate = 0, degrees = 0;
                double response = 1 - Math.Exp(-world.Config.spaceship.turnResponse * Dt);
                for (int i = 0; i < 30 * multiplier; i++)
                {
                    rate += (-world.Config.spaceship.rollRate - rate) * response;
                    degrees += rate * Dt;
                }
                Quaternion expected = start * Quaternion.AngleAxis((float)degrees, Vector3.forward);
                Assert.Less(RotationAngle(expected, ship.transform.rotation), .12, "키보드 롤은 실제 게임 스텝을 모두 쓴다: x" + multiplier);

                // With altitude hold on, fixed world-forward thrust projects onto the local
                // tangent as a*cos(angle). Compare the measured chord with an independent
                // scalar integration on the sphere for exactly 30 * multiplier game ticks.
                ship.BeginFlight(ship.Position, Vector3.zero, start);
                DVec3 position = ship.Position;
                input.Move = Vector2.up;
                yield return Frames(30);
                input.Move = Vector2.zero;
                double radius = (position - world.Planet.CenterExact).Length;
                double speed = 0, angle = 0;
                for (int i = 0; i < 30 * multiplier; i++)
                {
                    speed = Math.Min(world.Config.spaceship.farMaxSpeed, speed + world.Config.spaceship.forwardAccel * Math.Cos(angle) * Dt);
                    angle += Math.Atan(speed * Dt / radius);
                }
                double distance = 2 * radius * Math.Sin(angle / 2);
                Metric.Log($"[P8SHIP] x{multiplier} fixed-heading expectedChord={distance:F6} measuredChord={(ship.Position-position).Length:F6} expectedSpeed={speed:F6} measuredSpeed={ship.Velocity.magnitude:F6}");
                Assert.AreEqual(distance, (ship.Position - position).Length, .1, "추력도 배속을 정확히 한 번 적용한다");
                Assert.AreEqual(radius, (ship.Position - world.Planet.CenterExact).Length, .01);
                Assert.AreEqual(speed, ship.Velocity.magnitude, .05);
                bool assist = ship.AssistOn, level = ship.LevelOn, cockpit = world.Gm.Ships.CockpitView, hold = ship.AltitudeHoldOn;
                input.AssistTogglePressed = input.LevelTogglePressed = input.CameraTogglePressed = input.AltitudeHoldTogglePressed = true;
                yield return null;
                input.AssistTogglePressed = input.LevelTogglePressed = input.CameraTogglePressed = input.AltitudeHoldTogglePressed = false;
                Assert.AreEqual(!assist, ship.AssistOn);
                Assert.AreEqual(!level, ship.LevelOn);
                Assert.AreEqual(!cockpit, world.Gm.Ships.CockpitView);
                Assert.AreEqual(!hold, ship.AltitudeHoldOn, "고도 유지 토글(C)도 배속과 무관하게 한 번 누르면 한 번만 바뀐다: x" + multiplier);
            }
        }

        [Test]
        public void LegacyTwoArgumentShipStep_PreservesMouseDistributionAcrossLongFrames()
        {
            Create(1);
            GameObject first = Object.Instantiate(world.Catalog.spaceshipPrefab);
            GameObject second = Object.Instantiate(world.Catalog.spaceshipPrefab);
            world.Track(first); world.Track(second);
            Spaceship whole = first.GetComponent<Spaceship>(), split = second.GetComponent<Spaceship>();
            DVec3 position = world.Planet.CenterExact + DVec3.From(Vector3.up) * (world.Planet.Radius + 1500);
            Quaternion rotation = SphereMath.SurfaceRotation(Vector3.up, Vector3.forward);
            whole.BeginFlight(position, Vector3.zero, rotation);
            split.BeginFlight(position, Vector3.zero, rotation);
            const float seconds = .05f;
            int pieces = Mathf.CeilToInt(seconds / Dt);
            ShipInput input = new ShipInput { LookDegrees = new Vector2(2, -1), Roll = .3f, Thrust = new Vector3(.2f, .1f, .4f) };
            whole.Step(seconds, input);
            ShipInput part = input; part.LookDegrees /= pieces;
            for (int i = 0; i < pieces; i++) split.Step(seconds / pieces, part);
            Assert.Less(RotationAngle(whole.transform.rotation, split.transform.rotation), .005);
            Assert.Less((whole.Position - split.Position).Length, .001);
            Assert.Less(Vector3.Distance(whole.Velocity, split.Velocity), .001f);
            Assert.Greater(RotationAngle(rotation, whole.transform.rotation), .1);
        }
    }
}
