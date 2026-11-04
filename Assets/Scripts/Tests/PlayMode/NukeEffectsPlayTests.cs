using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectMeteor.Tests
{
    public class NukeEffectsPlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();
        NukeEffects Setup(Vector3 center, float distance, bool front = true)
        {
            world = TestWorld.Create(c => { foreach (var m in c.meteors) m.fallSpeed = 0; });
            world.Planet.RotationSpeedDeg = 0;
            var camera = world.CreateCamera();
            camera.transform.SetPositionAndRotation(center - Vector3.forward * distance, front ? Quaternion.identity : Quaternion.Euler(0, 180, 0));
            var fx = NukeEffects.Instance; fx.enabled = false;
            return fx;
        }
        [TestCase(340, true)]
        [TestCase(340, false)]
        [TestCase(2720, true)]
        [TestCase(3400, true)]
        public void ActualFlashAndDelayedSound_MatchViewAndDistance(float distance, bool front)
        {
            Vector3 center = Vector3.up * 6300;
            var fx = Setup(center, distance, front);
            Fx.NukeBurst(center);
            Assert.AreEqual(NukeEffectMath.Flash(distance, front, world.Config.nukeFx), fx.FlashAlpha, .0001);
            float delay = NukeEffectMath.SoundDelay(distance, world.Config.nukeFx);
            fx.Tick(delay - .001f); Assert.AreEqual(0, fx.ExplosionSounds);
            fx.Tick(.002f); Assert.AreEqual(1, fx.ExplosionSounds);
            Assert.AreEqual(delay + .001f, fx.LastSoundAge, .0001f);
            fx.Tick(10); Assert.AreEqual(1, fx.ExplosionSounds);
        }
        [UnityTest]
        public IEnumerator SirenStartsWithThreeSecondWarning_IsGlobal_AndStopsOnCancel()
        {
            var fx = Setup(Vector3.up * 6300, 340);
            Assert.IsNotNull(world.Catalog.nukeSiren); Assert.IsNotNull(world.Catalog.nukeExplosion);
            var silo = (NukeSilo)world.SpawnBuilding(BuildingKind.NukeSilo, Vector3.up);
            var source = world.SpawnExtractor(world.Offset(Vector3.up, 25, Vector3.right), 2, 1);
            Assert.IsTrue(world.Gm.Wiring.TryConnect(source, silo, out _));
            TestWorld.Fund(world.Gm.Wallet, 0, 2170);
            var hudGo = new GameObject("Nuke alarm HUD"); world.Track(hudGo); var hud = hudGo.AddComponent<HudView>();
            yield return null;
            for (int i = 0; i < 3; i++) world.SpawnMeteor(MeteorSize.Small, Vector3.up * 6300 + Vector3.right * (i * 20));
            Assert.IsTrue(silo.TryOrderStrike(world.Planet, Vector3.forward, out string reason), reason);
            Assert.AreEqual(3, silo.WarningRemaining);
            fx.Tick(0);
            Assert.AreEqual(1, fx.SirenStarts); Assert.IsTrue(fx.Siren.isPlaying);
            Assert.AreEqual(0, fx.Siren.spatialBlend);
            Assert.AreEqual(Time.time, fx.FirstSirenTime);
            hud.RefreshNow();
            StringAssert.Contains("핵 발사 경보", hud.Canvas.transform.Find("Toast/ToastText").GetComponent<Text>().text);
            world.Camera.transform.position = -Vector3.up * 6002;
            fx.Tick(.5f); Assert.IsTrue(fx.Siren.isPlaying, "반대편에서도 2D 사이렌 유지");
            source.Break(); silo.Tick(0); fx.Tick(0);
            Assert.IsFalse(fx.WarningActive); Assert.IsFalse(fx.Siren.isPlaying);
        }
        [Test]
        public void CloudFollowsBodyUp_GrowsFades_AndUpdatesWithoutManagedAllocation()
        {
            Vector3 center = Vector3.right * 6300;
            var fx = Setup(center, 1000);
            fx.Burst(center);
            var cloud = fx.LastCloud;
            Assert.Less(Vector3.Angle(Vector3.right, cloud.transform.up), .001f);
            Assert.AreEqual(164, cloud.ParticleCount);
            Assert.AreEqual(0, cloud.GetComponentsInChildren<MeshFilter>().Length, "새 모델/메시 없음");
            cloud.SetAge(1); float early = cloud.Height;
            cloud.SetAge(9); Assert.Greater(cloud.Height, early); Assert.AreEqual(420, cloud.Height); Assert.AreEqual(240, cloud.Radius);
            cloud.SetAge(16); Assert.AreEqual(.5f, cloud.Opacity);
            for (int i = 0; i < 10; i++) cloud.SetAge(6);
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) cloud.SetAge(6 + i * .01f);
            Assert.AreEqual(0, System.GC.GetAllocatedBytesForCurrentThread() - before, "파티클/링 배열 재사용");
            cloud.SetAge(20); Assert.IsTrue(cloud.Finished); Assert.AreEqual(0, cloud.Opacity);
            fx.Tick(0); Assert.AreEqual(0, fx.ActiveCloudCount);
        }
        [Test]
        public void ShakeIsAppliedAfterCameraBasePose_WithoutAccumulatingDrift()
        {
            world = TestWorld.Create(withPlayer: true); world.Planet.RotationSpeedDeg = 0; world.CreateCamera();
            var rig = world.Gm.Player.GetComponent<PlayerCameraRig>();
            rig.Place(1);
            var fx = NukeEffects.Instance;
            fx.Burst(world.Camera.transform.position + world.Camera.transform.forward * 340); fx.Tick(.1f);
            Assert.Greater(fx.ShakeVector.magnitude, 0);
            rig.Place(0); Vector3 position = world.Camera.transform.position; Quaternion rotation = world.Camera.transform.rotation;
            for (int i = 0; i < 100; i++) rig.Place(0);
            Assert.Less(Vector3.Distance(position, world.Camera.transform.position), .0001);
            Assert.Less(Quaternion.Angle(rotation, world.Camera.transform.rotation), .001);
        }
    }
}
