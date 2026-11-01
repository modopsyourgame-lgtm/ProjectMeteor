using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>설정된 피격 거리만 관찰하는 표적. 자동 전투/이동/탐지에는 참여하지 않는다.</summary>
    public sealed class Phase6PistolRangeProbe : MonoBehaviour, IDamageable
    {
        public bool IsAlive => true;
        public int DamageCalls { get; private set; }
        public float DamageReceived { get; private set; }
        public void TakeDamage(float amount) { DamageCalls++; DamageReceived += amount; }
    }

    /// <summary>권총 수치는 변경하지 않고 실제 콜라이더 전면의 400m 경계를 검증한다.</summary>
    public sealed class Phase6PistolRangePlayTests
    {
        const float Range = 400f;
        TestWorld world;

        [TearDown] public void Cleanup() => world?.Dispose();

        void Create()
        {
            world = TestWorld.Create(withPlayer: true);
            world.Planet.RotationSpeedDeg = 0;
            GameInput.Source = new FakeInput();
            world.Gm.Dev.LockForAutomation();
            Assert.AreEqual(Range, world.Config.pistol.range, "실제 Settings 에셋의 복제본을 바꾸지 않는다");
        }

        [Test]
        public void CurrentPistolRange_IsFourHundredMeters_InCodeAndThePersistedGameConfig()
        {
            Assert.AreEqual(Range, new PistolConfig().range, "코드 기본값");
#if UNITY_EDITOR
            GameConfig asset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameConfig>(TestWorld.ConfigPath);
            Assert.IsNotNull(asset);
            Assert.AreEqual(Range, asset.pistol.range, "저장된 Assets/Settings/GameConfig.asset");
#endif
            Create();
            Assert.AreEqual(Range, world.Config.pistol.range);
            Metric.Log("P6 pistol current range: code=400m, persisted asset=400m; range is measured from the ray origin to the first collider hit, not to its center.");
        }

        [TestCase(false, 399.99f, true)]
        [TestCase(false, 400f, true)]
        [TestCase(false, 400.01f, false)]
        [TestCase(true, 399.99f, true)]
        [TestCase(true, 400f, true)]
        [TestCase(true, 400.01f, false)]
        public void ActualPistolHitscan_UsesTheColliderFrontAtTheInclusive400mBoundary(bool sphere, float frontDistance, bool shouldHit)
        {
            Create();
            // 축 방향/정수 원점을 사용한다. 지표보다 충분히 높은 수평 광선이라 지표/플레이어는 경계 판정을 가리지 않는다.
            Vector3 origin = world.Planet.Center + Vector3.up * (world.Planet.Radius + 1000f);
            Ray ray = new Ray(origin, Vector3.right);
            float halfLength = sphere ? 2f : 1f;
            var target = new GameObject(sphere ? "PistolRangeSphereProbe" : "PistolRangeBoxProbe");
            world.Track(target);
            target.transform.position = ray.GetPoint(frontDistance + halfLength);
            Phase6PistolRangeProbe damage = target.AddComponent<Phase6PistolRangeProbe>();
            Collider collider;
            if (sphere)
            {
                SphereCollider shape = target.AddComponent<SphereCollider>();
                shape.radius = halfLength;
                collider = shape;
            }
            else
            {
                BoxCollider shape = target.AddComponent<BoxCollider>();
                shape.size = Vector3.one * (halfLength * 2);
                collider = shape;
            }
            Physics.SyncTransforms();
            Assert.Greater(Vector3.Distance(ray.origin, collider.bounds.center), Range,
                "양성 표적도 중심은400m밖이다. 중심 거리로 검사하는 변이는 실패해야 한다");
            Assert.IsTrue(collider.Raycast(ray, out RaycastHit raw, Range + 1),
                "음성 경계도 더 긴 실제 광선으로는 같은 표적에 맞는 양성 대조");
            float independentFront = collider.bounds.min.x - ray.origin.x;
            Assert.AreEqual(frontDistance, independentFront, .001f);
            Assert.AreEqual(independentFront, raw.distance, .001f, "축에 정렬된 box/sphere의 전면 교점");
            Assert.Less(Vector3.Distance(raw.point, ray.GetPoint(independentFront)), .001f);
            if (shouldHit) Assert.LessOrEqual(raw.distance, Range);
            else Assert.Greater(raw.distance, Range);

            PlayerController player = world.Gm.Player;
            bool hitscan = Hitscan.Cast(ray, world.Config.pistol.range, player.transform, out RaycastHit hit);
            Assert.AreEqual(shouldHit, hitscan, "공용 히트스캔 사거리 경계");
            if (hitscan)
            {
                Assert.AreSame(collider, hit.collider);
                Assert.AreEqual(raw.distance, hit.distance, .0001f);
                Assert.Less(Vector3.Distance(raw.point, hit.point), .0001f);
            }

            PistolWeapon pistol = player.GetComponent<PistolWeapon>();
            int shots = pistol.ShotsFired;
            Assert.AreEqual(shouldHit, pistol.Fire(ray), "실제 권총 Fire → Hitscan → IDamageable 경로");
            Assert.AreEqual(shots + 1, pistol.ShotsFired);
            Assert.AreEqual(shouldHit ? 1 : 0, damage.DamageCalls);
            Assert.AreEqual(shouldHit ? world.Config.pistol.damage : 0, damage.DamageReceived);
            Assert.AreEqual(Range, world.Config.pistol.range);
            Metric.Log("P6 pistol " + (sphere ? "sphere" : "box") + ": front=" + raw.distance.ToString("F5")
                + "m, center=" + Vector3.Distance(ray.origin, collider.bounds.center).ToString("F5")
                + "m, hit=" + shouldHit + ", damage=" + damage.DamageReceived);
        }
    }
}
