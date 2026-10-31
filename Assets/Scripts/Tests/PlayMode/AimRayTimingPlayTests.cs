using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>Read the shared player ray after real body movement and before any camera LateUpdate.</summary>
    public sealed class AimRayTimingPlayTests
    {
        const float Dt = 1f / 60f;
        TestWorld world;
        PlayerController player;
        PlayerCameraRig rig;
        Camera camera;

        [TearDown] public void Cleanup() => world?.Dispose();

        void Create()
        {
            world = TestWorld.Create(withPlayer: true);
            Assert.AreEqual(6000, world.Planet.Radius);
            Assert.AreEqual(.8f, world.Planet.RotationSpeedDeg);
            GameInput.Source = new FakeInput();
            camera = world.CreateCamera();
            player = world.Gm.Player;
            rig = player.GetComponent<PlayerCameraRig>();
            Assert.IsTrue(rig.isActiveAndEnabled);
            // At the rotation equator the unchanged default spin moves the head about 1.4m/frame.
            Vector3 up = Vector3.Cross(world.Planet.Axis, Vector3.forward).normalized;
            Vector3 forward = Vector3.Cross(world.Planet.Axis, up).normalized;
            player.EnterBody(world.Planet, up, 0, forward);
        }

        Vector3 Head => player.transform.position + player.Up * world.Config.player.eyeHeight;

        [TestCase(CameraMode.FirstPerson)]
        [TestCase(CameraMode.ThirdPerson)]
        public void DefaultSpin_BeforeLateUpdate_CurrentRayStillPassesThroughTheSameNearbyBodyFixedPoint(CameraMode mode)
        {
            Create();
            rig.SetMode(mode);
            rig.SetPitch(mode == CameraMode.FirstPerson ? 22 : -15);
            rig.Place(1);
            Ray before = FromCamera(Head);
            Vector3 localPoint = world.Planet.transform.InverseTransformPoint(before.GetPoint(3.5f));
            Vector3 localOrigin = world.Planet.transform.InverseTransformPoint(before.origin);
            Vector3 cameraBefore = camera.transform.position;

            world.Planet.Step(Dt); // Player follows Moved; no Place, Update, or LateUpdate is invoked afterwards.
            Vector3 point = world.Planet.transform.TransformPoint(localPoint);
            Ray stale = FromCamera(Head);
            double staleAngle = Degrees(stale.direction, point - stale.origin);
            Assert.Greater(staleAngle, 1, "positive control: the old camera ray really misses this close point after default spin");
            Assert.AreEqual(cameraBefore, camera.transform.position, "the body movement itself did not refresh the camera");

            Ray actual = rig.AimRay;
            Vector3 expectedOrigin = world.Planet.transform.TransformPoint(localOrigin);
            Assert.Less(Vector3.Distance(actual.origin, expectedOrigin), .001f);
            Assert.Less(Degrees(actual.direction, point - actual.origin), .2,
                "the shared Update-consumer ray must be current before camera LateUpdate");
            if (mode == CameraMode.FirstPerson) Assert.Less(Vector3.Distance(actual.origin, Head), .001f);
            Metric.Log("AimRay pre-Late " + mode + ": old-angle=" + staleAngle.ToString("F4")
                + "deg, current-angle=" + Degrees(actual.direction, point - actual.origin).ToString("F6")
                + "deg, camera displacement=" + Vector3.Distance(cameraBefore, camera.transform.position).ToString("F4") + "m");
        }

        [Test]
        public void DefaultSpin_BeforeLateUpdate_GroundHitRemainsWithinFiveCentimetersOfItsBodyFixedPoint()
        {
            Create();
            rig.SetMode(CameraMode.FirstPerson);
            Vector3 up = world.Planet.transform.InverseTransformPoint(player.transform.position).normalized;
            Vector3 forward = world.Planet.transform.InverseTransformDirection(player.transform.forward).normalized;
            double angle = 8d / world.Planet.Radius;
            Vector3 groundDirection = (up * (float)Math.Cos(angle) + forward * (float)Math.Sin(angle)).normalized;
            Vector3 localGround = groundDirection * world.Planet.Radius;
            Vector3 wanted = world.Planet.transform.TransformPoint(localGround);
            Vector3 delta = wanted - Head;
            rig.SetPitch((float)(Math.Atan2(Vector3.Dot(delta, player.Up), Vector3.ProjectOnPlane(delta, player.Up).magnitude) * 180 / Math.PI));
            rig.Place(1);
            Assert.Less(Vector3.Distance(GroundHit(FromCamera(Head)), wanted), .05f, "initial independent sphere-intersection control");

            world.Planet.Step(Dt);
            wanted = world.Planet.transform.TransformPoint(localGround);
            float staleError = Vector3.Distance(GroundHit(FromCamera(Head)), wanted);
            Assert.Greater(staleError, .5f, "positive control: a stale ray cannot satisfy the unchanged placement precision");

            Ray actual = rig.AimRay;
            Assert.Less(Vector3.Distance(actual.origin, Head), .001f);
            Assert.Less(Degrees(actual.direction, wanted - actual.origin), .2);
            float actualError = Vector3.Distance(GroundHit(actual), wanted);
            Assert.Less(actualError, .05f, "the actual ground hit uses the current frame, without loosening placement precision");
            Metric.Log("AimRay pre-Late ground: stale=" + staleError.ToString("F4") + "m, current=" + actualError.ToString("F6") + "m");
        }

        [Test]
        public void DirtyPoseThenRepeatedQueries_DoNotAdvancePartialBlendOrAccumulateActualNukeShake()
        {
            Create();
            rig.SetMode(CameraMode.ThirdPerson);
            rig.SetPitch(0);
            rig.Place(world.Config.player.cameraBlendSeconds * .5f);
            Assert.That(rig.Blend, Is.GreaterThan(0).And.LessThan(1));
            NukeEffects fx = NukeEffects.Instance;
            Assert.IsNotNull(fx);
            fx.Burst(camera.transform.position + camera.transform.forward * 340);
            fx.Tick(.1f);
            Assert.Greater(fx.ShakeVector.magnitude, 0, "positive control: the real shake is active");
            rig.Place(0);
            float blend = rig.Blend;
            Vector3 shake = fx.ShakeVector;
            Vector3 localCamera = world.Planet.transform.InverseTransformPoint(camera.transform.position);
            Vector3 localForward = world.Planet.transform.InverseTransformDirection(camera.transform.forward);

            world.Planet.Step(Dt);
            Ray first = rig.AimRay;
            Assert.Less(Vector3.Distance(camera.transform.position, world.Planet.transform.TransformPoint(localCamera)), .001f,
                "even the first query must synchronize the changed pose with one copy of the existing shake");
            Assert.Less(Degrees(camera.transform.forward, world.Planet.transform.TransformDirection(localForward)), .01);
            Vector3 position = camera.transform.position;
            Vector3 forward = camera.transform.forward;
            for (int i = 0; i < 32; i++)
            {
                Ray repeated = rig.AimRay;
                Assert.Less(Vector3.Distance(first.origin, repeated.origin), .0001f);
                Assert.Less(Degrees(first.direction, repeated.direction), .001);
                Assert.AreEqual(position, camera.transform.position, "no repeated positional shake");
                Assert.Less(Degrees(forward, camera.transform.forward), .001, "no repeated rotational shake");
            }
            Assert.AreEqual(blend, rig.Blend, "a ray query consumes no camera transition time");
            Assert.AreEqual(shake, fx.ShakeVector, "a ray query does not advance the effect clock");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ManualCameraOverride_IsPreservedWhenTheBodyMoves_EvenIfTheRigIsActive(bool disabled)
        {
            Create();
            rig.Place(1);
            rig.enabled = !disabled;
            camera.transform.SetPositionAndRotation(Head + player.transform.right * 2 + player.Up * 4,
                Quaternion.LookRotation(player.transform.forward + player.Up * .3f, player.Up));
            Vector3 position = camera.transform.position;
            Vector3 forward = camera.transform.forward;
            world.Planet.Step(Dt);
            Ray expected = FromCamera(Head);

            Ray actual = rig.AimRay;
            Assert.AreEqual(position, camera.transform.position, "an explicit camera owner keeps its manual position");
            Assert.Less(Degrees(forward, camera.transform.forward), .001);
            Assert.Less(Vector3.Distance(expected.origin, actual.origin), .001f);
            Assert.Less(Degrees(expected.direction, actual.direction), .001);
            Assert.AreEqual(!disabled, rig.isActiveAndEnabled);
        }

        [Test]
        public void Riding_PreservesTheCameraRayWhenOnlyThePlayerPoseChanges()
        {
            Create();
            rig.Place(1);
            Vector3 position = camera.transform.position;
            Vector3 forward = camera.transform.forward;
            player.BeginRide();
            player.RideTo(player.transform.position + player.Up * 20 + player.transform.right * 5,
                player.transform.rotation * Quaternion.Euler(12, 30, 0));
            Assert.IsTrue(player.IsRiding); Assert.IsTrue(rig.isActiveAndEnabled);
            // No camera override was written: without the riding guard the dirty player snapshot alone would trigger Place(0).
            Ray expected = FromCamera(Head);
            Ray actual = rig.AimRay;
            Assert.AreEqual(position, camera.transform.position);
            Assert.Less(Degrees(forward, camera.transform.forward), .001);
            Assert.Less(Vector3.Distance(expected.origin, actual.origin), .001f);
            Assert.Less(Degrees(expected.direction, actual.direction), .001);
        }

        Ray FromCamera(Vector3 head)
        {
            Vector3 forward = camera.transform.forward;
            return new Ray(camera.transform.position + forward * Mathf.Max(0, Vector3.Dot(head - camera.transform.position, forward)), forward);
        }

        Vector3 GroundHit(Ray ray)
        {
            // Independent double quadratic; do not call SphereMath, Hitscan, BuildController, or the production placement service.
            Vector3 offset = ray.origin - world.Planet.Center;
            double a = Dot(ray.direction, ray.direction), b = Dot(offset, ray.direction);
            double c = Dot(offset, offset) - (double)world.Planet.Radius * world.Planet.Radius;
            double discriminant = b * b - a * c;
            Assert.GreaterOrEqual(discriminant, 0);
            double distance = (-b - Math.Sqrt(discriminant)) / a;
            Assert.Greater(distance, 0);
            return ray.origin + ray.direction * (float)distance;
        }

        static double Dot(Vector3 a, Vector3 b) => (double)a.x * b.x + (double)a.y * b.y + (double)a.z * b.z;
        static double Degrees(Vector3 a, Vector3 b)
        {
            double x = (double)a.y * b.z - (double)a.z * b.y;
            double y = (double)a.z * b.x - (double)a.x * b.z;
            double z = (double)a.x * b.y - (double)a.y * b.x;
            return Math.Atan2(Math.Sqrt(x * x + y * y + z * z), Dot(a, b)) * 180 / Math.PI;
        }
    }
}
