using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    public class DefenseRangePlayTests
    {
        TestWorld world;
        [TearDown] public void TearDown() => world?.Dispose();

        [TestCase(BuildingKind.Turret, 300f)]
        [TestCase(BuildingKind.Laser, 600f)]
        [TestCase(BuildingKind.MissileLauncher, 1500f)]
        public void GroundRing_UsesWeaponRangeAndFollowsBody(BuildingKind kind, float expected)
        {
            world = TestWorld.Create();
            var view = world.Gm.DefenseRanges;
            Vector3 origin = world.Planet.Center + Vector3.up * world.Planet.Radius;
            float range = DefenseRangeView.RangeFor(world.Config, kind);
            Assert.AreEqual(expected, range);
            view.Show(world.Planet, origin, range);
            Assert.IsTrue(view.Visible);
            Assert.IsFalse(view.WholeBody);
            LineRenderer line = view.LineAt(0);
            Assert.AreSame(world.Planet.transform, line.transform.parent);
            for (int i = 0; i < line.positionCount; i++)
            {
                Vector3 point = line.GetPosition(i);
                Assert.AreEqual(world.Planet.Radius + world.Config.defenseRange.surfaceOffset, point.magnitude, 0.002f);
                Vector3 ground = point.normalized * world.Planet.Radius;
                Assert.AreEqual(range, Vector3.Distance(Vector3.up * world.Planet.Radius, ground), 0.01f);
            }
            world.Planet.transform.rotation = Quaternion.Euler(31f, 52f, 19f);
            view.Show(world.Planet, world.Planet.transform.TransformPoint(Vector3.up * world.Planet.Radius), range);
            Assert.AreSame(line, view.LineAt(0), "재사용하며 천체와 함께 회전");
            view.Show(world.Planet, origin, 0f);
            Assert.IsFalse(view.Visible);
            Assert.IsFalse(line.gameObject.activeSelf);
        }

        [Test]
        public void RangeCoveringSmallAsteroid_ShowsWholeBodyWithoutCollapsedRing()
        {
            world = TestWorld.Create(asteroids: true);
            Asteroid body = world.AsteroidNamed("L1");
            var view = world.Gm.DefenseRanges;
            view.Show(body, body.Center + Vector3.up * body.Radius, 600f);
            Assert.IsTrue(view.WholeBody);
            for (int i = 0; i < 3; i++)
            {
                LineRenderer line = view.LineAt(i);
                Assert.IsTrue(line.gameObject.activeSelf);
                Assert.Greater(Vector3.Distance(line.GetPosition(0), line.GetPosition(line.positionCount / 2)), body.Radius);
            }
        }

        [UnityTest]
        public IEnumerator LookingAtDefenseAndBuildingPreview_ShowAndHideTheRange()
        {
            world = TestWorld.Create(withPlayer: true);
            world.CreateCamera();
            world.Planet.RotationSpeedDeg = 0f;
            GameInput.Source = new FakeInput();
            world.Gm.CursorControl = new FakeCursor();
            world.Gm.LockCursor();
            PlayerController player = world.Gm.Player;
            Vector3 dir = world.Planet.UpAt(player.transform.position);
            Building turret = world.SpawnBuilding(BuildingKind.Turret, world.Offset(dir, 10f, player.transform.forward));
            PlayerCameraRig rig = player.GetComponent<PlayerCameraRig>();
            player.EnterBody(world.Planet, world.Planet.transform.InverseTransformDirection(dir), 0f, turret.transform.position - player.transform.position);
            rig.SetPitch(0f);
            rig.Place(0f);
            yield return null;
            yield return null;
            Assert.AreSame(turret, player.GetComponent<PlayerInteractor>().AimedBuilding);
            Assert.IsTrue(world.Gm.DefenseRanges.Visible);
            Assert.AreEqual(300f, world.Gm.DefenseRanges.ShownRange);
            Assert.AreEqual(150f, world.Gm.DefenseRanges.ShownGroundRange);
            Assert.IsTrue(world.Gm.DefenseRanges.GroundLineAt(0).gameObject.activeSelf);
            BuildController build = player.GetComponent<BuildController>();
            build.SelectTool(BuildTool.Laser);
            rig.SetPitch(-40f);
            rig.Place(0f);
            yield return null;
            yield return null;
            Assert.IsTrue(build.Preview.IsVisible);
            Assert.IsTrue(world.Gm.DefenseRanges.Visible);
            Assert.AreEqual(600f, world.Gm.DefenseRanges.ShownRange);
            Assert.AreEqual(200f, world.Gm.DefenseRanges.ShownGroundRange);
            build.CloseMenu();
            rig.SetPitch(80f);
            rig.Place(0f);
            yield return null;
            yield return null;
            Assert.IsFalse(world.Gm.DefenseRanges.Visible);
        }
    }
}
