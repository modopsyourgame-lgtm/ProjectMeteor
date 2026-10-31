using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>천체의 자식인 적을 흉내 낸다. 실제 적 시스템·정적 목록·월드 갱신에는 참여하지 않는다.</summary>
    public sealed class ColliderProbeTarget : MonoBehaviour, IDamageable
    {
        public float Health { get; private set; } = 100;
        public bool IsAlive => Health > 0;
        public void TakeDamage(float amount) => Health = Mathf.Max(0, Health - amount);
    }

    public sealed class ColliderIdentityPlayTests
    {
        TestWorld world;
        CelestialBody body;
        PlayerController player;
        PlayerCameraRig rig;
        readonly RaycastHit[] sweepHits = new RaycastHit[32];

        [TearDown] public void Cleanup() => world?.Dispose();

        void Create(bool asteroid)
        {
            world = TestWorld.Create(withPlayer: true, asteroids: asteroid);
            world.Planet.RotationSpeedDeg = 0;
            GameInput.Source = new FakeInput();
            world.CreateCamera();
            body = asteroid ? (CelestialBody)world.AsteroidNamed("L1") : world.Planet;
            player = world.Gm.Player;
            player.EnterBody(body, Vector3.up);
            player.enabled = false;
            rig = player.GetComponent<PlayerCameraRig>();
            rig.enabled = false;
            Assert.IsNotNull(body.SurfaceCollider, "구성: 실제 천체의 지표 충돌체 참조가 있다");
            Assert.AreSame(body, body.SurfaceCollider.GetComponentInParent<CelestialBody>());
        }

        Collider MakeEnemy(bool nestedBox, Vector3 position, out ColliderProbeTarget enemy)
        {
            var root = new GameObject(nestedBox ? "NestedBoxEnemyProbe" : "DirectSphereEnemyProbe");
            root.transform.SetParent(body.transform, false);
            root.transform.position = position;
            enemy = root.AddComponent<ColliderProbeTarget>();
            Collider collider;
            if (nestedBox)
            {
                var child = new GameObject("HitCollider");
                child.transform.SetParent(root.transform, false);
                child.transform.localRotation = Quaternion.Euler(15, 25, 10);
                var box = child.AddComponent<BoxCollider>();
                box.size = Vector3.one;
                collider = box;
                Assert.AreNotSame(body.transform, collider.transform.parent);
            }
            else
            {
                var sphere = root.AddComponent<SphereCollider>();
                sphere.radius = .5f;
                collider = sphere;
                Assert.AreSame(body.transform, collider.transform.parent,
                    "구성: SphereCollider + 천체 직계 자식만 검사하는 약한 판별도 잘못 통과시킬 형태다");
            }
            Assert.AreSame(enemy, collider.GetComponentInParent<IDamageable>());
            Assert.AreSame(body, collider.GetComponentInParent<CelestialBody>());
            Assert.AreNotSame(body.SurfaceCollider, collider);
            Physics.SyncTransforms();
            return collider;
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void AnEnemyColliderUnderTheBody_KeepsItsRawPhysicsPointDistanceAndNormal_AndTakesPistolDamage(bool asteroid, bool nestedBox)
        {
            Create(asteroid);
            Vector3 up = body.transform.up;
            Vector3 direction = (body.transform.rotation * new Vector3(.4f, -1, .2f)).normalized;
            var ray = new Ray(body.Center + up * (body.Radius + 12), direction);
            Collider collider = MakeEnemy(nestedBox, ray.GetPoint(5), out ColliderProbeTarget enemy);
            Assert.IsTrue(Physics.Raycast(ray, out RaycastHit raw, 40, ~0, QueryTriggerInteraction.Ignore));
            Assert.AreSame(collider, raw.collider, "구성: 생략할 수 없는 실제 첫 충돌이 적이다");
            Assert.IsTrue(SphereMath.RaySphere(ray, body.Center, body.Radius, out float terrainDistance));
            Assert.Greater(terrainDistance, raw.distance + 2, "구성: 잘못된 지표 보정값은 실제 적 교점과 떨어져 있다");
            Assert.Greater(Vector3.Distance(raw.normal, (ray.GetPoint(terrainDistance) - body.Center).normalized), .1f,
                "구성: 적의 물리 법선과 천체 법선도 구분할 수 있다");

            Assert.IsTrue(Hitscan.Cast(ray, 40, player.transform, out RaycastHit hit));
            Assert.AreSame(collider, hit.collider);
            Assert.AreEqual(raw.distance, hit.distance, .0001f);
            Assert.Less(Vector3.Distance(raw.point, hit.point), .0001f);
            Assert.Less(Vector3.Distance(raw.normal, hit.normal), .0001f);
            Assert.IsTrue(player.GetComponent<PistolWeapon>().Fire(ray));
            Assert.AreEqual(100 - world.Config.pistol.damage, enemy.Health,
                "교점 보정 제한은 권총의 실제 IDamageable 피해 경로를 유지한다");
        }

        Vector3 Head => player.transform.position + player.Up * world.Config.player.eyeHeight;

        Vector3 WantedCamera()
        {
            PlayerConfig settings = world.Config.player;
            Quaternion look = player.transform.rotation * Quaternion.Euler(-rig.Pitch, 0, 0);
            return Head + look * new Vector3(settings.thirdPersonShoulder, settings.thirdPersonHeight, -settings.thirdPersonDistance);
        }

        void PlaceUnblockedThirdPerson()
        {
            rig.SetMode(CameraMode.ThirdPerson);
            rig.SetPitch(0);
            rig.Place(100);
            Assert.Less(Vector3.Distance(WantedCamera(), world.Camera.transform.position), .005f,
                "구성: 탐침을 넣기 전에는 원래 3인칭 거리 전체를 쓴다");
        }

        RaycastHit AssertSweepActuallyHits(Collider expected, Vector3 wanted)
        {
            Physics.SyncTransforms();
            Vector3 delta = wanted - Head;
            int count = Physics.SphereCastNonAlloc(Head, world.Config.player.cameraCollisionRadius, delta.normalized,
                sweepHits, delta.magnitude, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (sweepHits[i].collider == expected) return sweepHits[i];
            Assert.Fail("구성: 실제 카메라 구 스윕이 시험 충돌체를 통과해야 한다: " + expected.name);
            return default;
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void TheCameraIgnoresEnemyColliders_EvenADirectChildSphere_DespiteARealSweepHit(bool asteroid, bool nestedBox)
        {
            Create(asteroid);
            PlaceUnblockedThirdPerson();
            Vector3 wanted = WantedCamera();
            Collider collider = MakeEnemy(nestedBox, Head + (wanted - Head).normalized * 3, out _);
            RaycastHit raw = AssertSweepActuallyHits(collider, wanted);
            Assert.Less(raw.distance, (wanted - Head).magnitude - 1,
                "구성: 옛 필터라면 카메라가 적 앞까지 실제로 당겨진다");
            rig.Place(100);
            Assert.Less(Vector3.Distance(wanted, world.Camera.transform.position), .005f);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BuildingsStillRetractTheCamera_UsingTheOriginalSphereSweepDistance(bool asteroid)
        {
            Create(asteroid);
            PlaceUnblockedThirdPerson();
            Vector3 wanted = WantedCamera();
            Building building = world.SpawnBuilding(body, BuildingKind.Turret, body.transform.up);
            Physics.SyncTransforms();
            building.transform.position += Head + (wanted - Head).normalized * 3 - building.HitPosition;
            Physics.SyncTransforms();
            Collider collider = building.GetComponent<Collider>();
            RaycastHit raw = AssertSweepActuallyHits(collider, wanted);
            Assert.Less(raw.distance, (wanted - Head).magnitude - 1);
            rig.Place(100);
            Vector3 expected = Head + (wanted - Head).normalized * Mathf.Max(0, raw.distance - .05f);
            Assert.Less(Vector3.Distance(expected, world.Camera.transform.position), .01f);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TheActualSurfaceColliderStillRetractsTheCamera_AndKeepsItsAnalyticHitscanIntersection(bool asteroid)
        {
            Create(asteroid);
            rig.SetMode(CameraMode.ThirdPerson);
            rig.SetPitch(75);
            Vector3 wanted = WantedCamera();
            RaycastHit raw = AssertSweepActuallyHits(body.SurfaceCollider, wanted);
            Assert.Less(raw.distance, (wanted - Head).magnitude - 1);
            rig.Place(100);
            Vector3 expected = Head + (wanted - Head).normalized * Mathf.Max(0, raw.distance - .05f);
            Assert.Less(Vector3.Distance(expected, world.Camera.transform.position), .01f);
            Assert.GreaterOrEqual((world.Camera.transform.position - body.Center).magnitude - body.Radius,
                world.Config.player.cameraCollisionRadius - .025f, "카메라 구가 지표를 관통하지 않는다");

            var ray = new Ray(body.Center + body.transform.up * (body.Radius + 12),
                (body.transform.rotation * new Vector3(.4f, -1, .2f)).normalized);
            Assert.IsTrue(SphereMath.RaySphere(ray, body.Center, body.Radius, out float distance));
            Assert.IsTrue(Hitscan.Cast(ray, 40, player.transform, out RaycastHit hit));
            Assert.AreSame(body.SurfaceCollider, hit.collider);
            Assert.AreEqual(distance, hit.distance, .002f);
            Assert.Less(Vector3.Distance(ray.GetPoint(distance), hit.point), .002f);
            Assert.Less(SphereMath.AngleBetween((hit.point - body.Center).normalized, hit.normal), .01f);
        }

        [Test]
        public void ALineOfMoreThanOneHundredEnemies_GrowsTheSaturatedBuffer_FindsTheNearest_AndReusesTheStorageWithoutAllocating()
        {
            Create(false);
            FieldInfo bufferField = typeof(Hitscan).GetField("Buffer", BindingFlags.Static | BindingFlags.NonPublic);
            int capacity = ((RaycastHit[])bufferField.GetValue(null)).Length;
            int count = Mathf.Max(120, capacity + 17);
            var ray = new Ray(body.Center + body.transform.up * (body.Radius + 20), body.transform.forward);
            float range = count * 1.5f + 4;
            Collider nearest = null;
            // 먼 순서로 만든다. Physics가 반환하는 순서와 무관하게 위치상 가장 가까운 적은 하나다.
            for (int i = count - 1; i >= 0; i--)
            {
                Collider collider = MakeEnemy(false, ray.GetPoint(2 + i * 1.5f), out _);
                if (i == 0) nearest = collider;
            }
            var originalCapacityProbe = new RaycastHit[capacity];
            Assert.AreEqual(capacity, Physics.RaycastNonAlloc(ray, originalCapacityProbe, range, ~0, QueryTriggerInteraction.Ignore),
                "구성: 종전 캐시 용량의 실제 광선 결과가 포화된다");
            Assert.IsTrue(nearest.Raycast(ray, out RaycastHit expected, range));
            Assert.IsTrue(Hitscan.Cast(ray, range, player.transform, out RaycastHit hit));
            Assert.AreSame(nearest, hit.collider, count + "개 중 위치상 가장 가까운 적");
            Assert.AreEqual(expected.distance, hit.distance, .0001f);
            Assert.Less(Vector3.Distance(expected.point, hit.point), .0001f);
            Assert.Greater(((RaycastHit[])bufferField.GetValue(null)).Length, capacity,
                "후보가 잘린 채로 최근접을 추측하지 않고 포화를 해소해야 한다");

            Action cast = () => Hitscan.Cast(ray, range, player.transform, out _);
            for (int i = 0; i < 10; i++) cast();
            AssertAllocationProbeSeesKnownAllocations();
            long bytes = HudAllocationPlayTests.MeasureMinBytes(200, cast);
            Assert.AreEqual(0L, bytes, "확장 뒤 정상 사격은 같은 버퍼로 할당 0");
            Metric.Log("Hitscan 적 콜라이더 " + count + "개: 최근접 선택, 캐시 확장 " + capacity + " -> "
                + ((RaycastHit[])bufferField.GetValue(null)).Length + ", 워밍업 후200회 할당 " + bytes + "바이트");
        }

        static void AssertAllocationProbeSeesKnownAllocations()
        {
            object retained = null;
            long positive = HudAllocationPlayTests.MeasureMinBytes(200, () => retained = new byte[1024]);
            GC.KeepAlive(retained);
            Assert.GreaterOrEqual(positive, 150L * 1024,
                "같은 측정기가 알려진 1KB 배열200개 할당을 검출해야 정상0GC 주장도 유효하다");
        }

        [Test]
        public void DenseIgnoredEnemiesCannotHideABuildingFromTheCameraSweep_AndTheExpandedCacheAllocatesNothing()
        {
            Create(false);
            PlaceUnblockedThirdPerson();
            Vector3 wanted = WantedCamera();
            Vector3 direction = (wanted - Head).normalized;
            Building building = world.SpawnBuilding(body, BuildingKind.Turret, body.transform.up);
            Physics.SyncTransforms();
            building.transform.position += Head + direction * 4.5f - building.HitPosition;
            Physics.SyncTransforms();
            RaycastHit expectedHit = AssertSweepActuallyHits(building.GetComponent<Collider>(), wanted);
            Vector3 expected = Head + direction * Mathf.Max(0, expectedHit.distance - .05f);

            FieldInfo bufferField = typeof(PlayerCameraRig).GetField("hits", BindingFlags.Instance | BindingFlags.NonPublic);
            int capacity = ((RaycastHit[])bufferField.GetValue(rig)).Length;
            int count = Mathf.Max(40, capacity + 17);
            for (int i = 0; i < count; i++)
                MakeEnemy(false, Head + direction * (1.3f + 2f * i / count), out _);
            var originalCapacityProbe = new RaycastHit[capacity];
            Assert.AreEqual(capacity, Physics.SphereCastNonAlloc(Head, world.Config.player.cameraCollisionRadius, direction,
                originalCapacityProbe, (wanted - Head).magnitude, ~0, QueryTriggerInteraction.Ignore),
                "구성: 무시할 적들이 종전 카메라 스윕 용량을 실제로 포화시킨다");
            rig.Place(100);
            Assert.Less(Vector3.Distance(expected, world.Camera.transform.position), .01f,
                "밀집한 적을 전부 무시해도 그 뒤의 실제 건물은 계속 카메라를 막는다");
            Assert.Greater(((RaycastHit[])bufferField.GetValue(rig)).Length, capacity);
            Action place = () => rig.Place(100);
            for (int i = 0; i < 10; i++) place();
            AssertAllocationProbeSeesKnownAllocations();
            Assert.AreEqual(0L, HudAllocationPlayTests.MeasureMinBytes(200, place),
                "카메라 스윕도 확장 후 정상 프레임은 캐시로 할당0");
        }
    }
}
