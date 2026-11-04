using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    public sealed class Phase8ShipRepairSightPlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() { HudShipTestUtil.DestroyShip(world); world?.Dispose(); }

        [UnityTest]
        public IEnumerator OnFootRRepairsTheVisibleSurfaceInFrontOfTheWallOrShip()
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0, withPlayer: true);
            GameManager gm = world.Gm;
            gm.CursorLockEnabled = false;
            var input = new FakeInput(); GameInput.Source = input;
            Camera camera = world.CreateCamera();
            var go = new GameObject("Ship repair HUD"); world.Track(go);
            var hud = go.AddComponent<HudView>();
            PlayerController player = gm.Player;
            var rig = player.GetComponent<PlayerCameraRig>();
            var interactor = player.GetComponent<PlayerInteractor>();
            yield return null; yield return null;
            var pad = (LaunchPad)world.SpawnBuilding(BuildingKind.LaunchPad,Vector3.up);
            Spaceship ship = HudShipTestUtil.BuildShip(world,pad);
            Vector3 high = world.SurfacePoint(Vector3.up) + Vector3.up * 60f;
            ship.PlaceLanded(world.Planet, high, Quaternion.identity);
            ship.ApplyImpact(60);
            Assert.AreEqual(400, ship.HitPoints); Assert.IsEmpty(ship.GetComponentsInChildren<Collider>(true));
            // Aim down at an actual triangle, not the ship origin or an enlarged collision sphere.
            Vector3 surface = Vector3.negativeInfinity;
            foreach (MeshFilter mesh in ship.GetComponentsInChildren<MeshFilter>())
            {
                var vertices = mesh.sharedMesh.vertices;
                var indices = mesh.sharedMesh.triangles;
                for (int i=0;i<indices.Length;i+=3)
                {
                    Vector3 a = mesh.transform.TransformPoint(vertices[indices[i]]);
                    Vector3 b = mesh.transform.TransformPoint(vertices[indices[i+1]]);
                    Vector3 c = mesh.transform.TransformPoint(vertices[indices[i+2]]);
                    Vector3 center = (a+b+c)/3;
                    if (center.y > surface.y && Mathf.Abs(Vector3.Cross(b-a,c-a).y) > .001f) surface = center;
                }
            }
            Assert.IsFalse(float.IsInfinity(surface.y));
            Vector3 origin = surface + Vector3.up * 5;
            player.enabled = false; rig.enabled = false;
            player.transform.SetPositionAndRotation(origin - Vector3.up * world.Config.player.eyeHeight, Quaternion.identity);
            camera.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(Vector3.down, Vector3.forward));
            var building = world.SpawnBuilding(BuildingKind.Turret,Vector3.right);
            foreach (Collider collider in building.GetComponentsInChildren<Collider>()) collider.enabled = false;
            var box = building.gameObject.AddComponent<BoxCollider>(); box.size = Vector3.one;
            building.TakeHit(5);
            world.SetFunds(4000,4000);
            building.transform.position = origin + Vector3.down * 2;
            yield return null;
            Assert.IsNull(interactor.AimedShipForRepair);
            Assert.AreSame(building, interactor.AimedBuilding);
            ResourceCost buildingPrice = gm.Buildings.RepairCostOf(building), before = gm.Wallet.Balance;
            input.RepairPressed = true; yield return null; input.RepairPressed = false;
            Assert.AreEqual(before - buildingPrice, gm.Wallet.Balance); Assert.IsFalse(building.IsDamaged);
            Assert.AreEqual(400, ship.HitPoints);
            building.TakeHit(5); building.transform.position = origin + Vector3.down * 9;
            yield return null;
            Assert.AreSame(ship, interactor.AimedShipForRepair);
            hud.RefreshNow();
            StringAssert.Contains("우주선", hud.PromptContent);
            StringAssert.Contains(gm.Ships.RepairCost.ToString(), hud.PromptContent);
            ResourceCost shipPrice = gm.Ships.RepairCost; before = gm.Wallet.Balance;
            input.RepairPressed = true; yield return null; input.RepairPressed = false;
            Assert.AreEqual(before - shipPrice, gm.Wallet.Balance);
            Assert.AreEqual(ship.MaxHitPoints, ship.HitPoints);
            Assert.IsTrue(building.IsDamaged, "the hidden building did not also consume R");
            Assert.IsEmpty(ship.GetComponentsInChildren<Collider>(true));
        }

        [TestCase(ResourceKind.Wood)]
        [TestCase(ResourceKind.Ore)]
        public void StreamedResourceInFrontBlocksRepairAndHullInFrontCanBeRepaired(ResourceKind kind)
        {
            var scene = new GatherTestRig(kind); world = scene.World;
            GameManager gm = scene.Gm; gm.CursorLockEnabled = false;
            var yard = (LaunchPad)world.SpawnBuildingLocal(world.Planet, BuildingKind.LaunchPad, Vector3.down);
            Spaceship ship = HudShipTestUtil.BuildShip(world, yard);
            ship.ApplyImpact(60); Assert.AreEqual(400, ship.HitPoints);
            world.SetFunds(4000,4000);
            Ray ray = scene.Rig.AimRay;
            Assert.IsTrue(gm.Resources.TryPick(ray, world.Config.player.interactRange, out ResourceHit hit));
            Assert.AreEqual(scene.Node.Id, hit.Node.Id);

            // Take a real surface triangle at the front of the parked craft, then translate that
            // landmark along the fixed camera ray to either side of this live resource.
            Vector3 first = default; float nearest = float.PositiveInfinity;
            foreach (MeshFilter part in ship.GetComponentsInChildren<MeshFilter>())
            {
                var vertices = part.sharedMesh.vertices; var indices = part.sharedMesh.triangles;
                for (int i=0; i<indices.Length; i+=3)
                {
                    Vector3 a=part.transform.TransformPoint(vertices[indices[i]]);
                    Vector3 b=part.transform.TransformPoint(vertices[indices[i+1]]);
                    Vector3 c=part.transform.TransformPoint(vertices[indices[i+2]]);
                    if (Mathf.Abs(Vector3.Dot(ray.direction, Vector3.Cross(b-a,c-a))) < .01f) continue;
                    Vector3 center=(a+b+c)/3;
                    float depth=Vector3.Dot(center-ship.transform.position,ray.direction);
                    if (depth < nearest) { nearest=depth; first=center; }
                }
            }
            Assert.IsFalse(float.IsInfinity(nearest));
            Vector3 relative = first - ship.transform.position;
            Quaternion rotation = ship.transform.rotation;
            Vector3 behind = ray.GetPoint(hit.Distance + 2f) - relative;
            ship.PlaceLanded(world.Planet, behind, rotation);
            Assert.IsTrue(ShipVisibleWithoutResource(scene, ship));
            scene.Interactor.RefreshAim(); Assert.IsNull(scene.Interactor.AimedShipForRepair);
            ResourceCost balance = gm.Wallet.Balance;
            Assert.IsFalse(scene.Interactor.TryRepairAimed());
            Assert.AreEqual(balance, gm.Wallet.Balance); Assert.AreEqual(400, ship.HitPoints);
            ship.PlaceLanded(world.Planet, ray.GetPoint(hit.Distance * .5f) - relative, rotation);
            scene.Interactor.RefreshAim(); Assert.AreSame(ship, scene.Interactor.AimedShipForRepair);
            for (int i = 0; i < 20; i++) scene.Interactor.RefreshAim();
            Assert.AreEqual(0L, HudAllocationPlayTests.MeasureMinBytes(200, scene.Interactor.RefreshAim),
                "warm hull mesh and instanced-resource aim checks allocate nothing");
            ResourceCost price = gm.Ships.RepairCost;
            Assert.IsTrue(scene.Interactor.TryRepairAimed());
            Assert.AreEqual(balance-price, gm.Wallet.Balance); Assert.AreEqual(500, ship.HitPoints);
            Assert.IsTrue(gm.Resources.IsAvailable(hit.Handle));
        }

        static bool ShipVisibleWithoutResource(GatherTestRig scene, Spaceship ship)
        {
            // The same camera and colliders must admit the hull when just the resource field
            // is disabled, proving that the negative result came from the resource itself.
            var field=scene.Gm.Resources;
            bool prior=field.enabled;
            try
            {
                field.enabled=false; scene.Interactor.RefreshAim();
                return scene.Interactor.AimedShipForRepair==ship;
            }
            finally { field.enabled=prior; }
        }
    }
}
