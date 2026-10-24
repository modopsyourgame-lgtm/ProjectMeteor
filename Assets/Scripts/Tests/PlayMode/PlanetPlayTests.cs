using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>행성: 반지름 / 최대 생명력 / 자전 속도가 설정값대로인지, 격자 극과 자전축이 맞는지</summary>
    public class PlanetPlayTests
    {
        const float Radius = 120f;
        const float MaxLife = 640f;
        const float SpinDegPerSec = 2.5f;

        TestWorld world;

        [SetUp]
        public void SetUp()
        {
            // 기본값과 일부러 다른 값을 넣어, 코드에 박힌 수치가 아니라 설정값을 따르는지 확인한다.
            world = TestWorld.Create(c =>
            {
                c.planet.radius = Radius;
                c.planet.maxLife = MaxLife;
                c.planet.rotationSpeedDeg = SpinDegPerSec;
            });
        }

        [TearDown]
        public void TearDown() => world.Dispose();

        [Test]
        public void RadiusAndMaxLife_FollowTheConfig()
        {
            Planet planet = world.Planet;
            Assert.AreEqual(Radius, planet.Radius);
            Assert.AreEqual(MaxLife, planet.MaxLife);
            Assert.AreEqual(MaxLife, planet.Life, "시작 생명력은 최대값");

            float colliderRadius = planet.GetComponentInChildren<SphereCollider>().bounds.extents.x;
            // 렌더러의 월드 bounds는 '회전한 상자'의 AABB라 반지름보다 커진다(자전축 기울기 때문). 로컬 바운드 × 스케일로 잰다.
            MeshRenderer surface = planet.GetComponentInChildren<MeshRenderer>();
            float meshRadius = surface.localBounds.extents.x * surface.transform.lossyScale.x;
            Assert.That(colliderRadius, Is.EqualTo(Radius).Within(0.01f), "충돌 구체 반지름");
            Assert.That(meshRadius, Is.EqualTo(Radius).Within(0.05f), "보이는 구체 반지름");
            Metric.Log($"행성 설정 반영: 반지름 {planet.Radius}m (충돌 {colliderRadius:F3}m / 메시 {meshRadius:F3}m), 최대 생명력 {planet.MaxLife}");
        }

        [Test]
        public void RotationSpeed_MatchesTheConfig_AndTheSurfaceMeshPoleIsTheRotationAxis()
        {
            Planet planet = world.Planet;
            Assert.AreEqual(SpinDegPerSec, planet.RotationSpeedDeg);
            Assert.That(Vector3.Angle(planet.transform.up, planet.Axis), Is.LessThan(0.01f), "격자 극 = 자전축");

            Vector3 onEquator = Vector3.Cross(planet.Axis, Vector3.forward).normalized;
            Transform marker = new GameObject("equator marker").transform;
            world.Track(marker.gameObject);
            marker.SetParent(planet.transform, true);
            marker.position = planet.Center + onEquator * planet.Radius;
            Vector3 poleBefore = planet.transform.up;

            const float dt = 1f / 60f;
            for (int i = 0; i < 3600; i++) planet.Rotate(planet.RotationSpeedDeg * dt); // 60초

            float turned = Vector3.Angle(onEquator, (marker.position - planet.Center).normalized);
            Assert.That(turned, Is.EqualTo(SpinDegPerSec * 60f).Within(0.05f), "60초 동안 설정 속도만큼 돈다");
            Assert.That(Vector3.Angle(planet.transform.up, poleBefore), Is.LessThan(0.01f), "축을 중심으로 돌 뿐 극은 움직이지 않는다");
            Metric.Log($"행성 자전: 설정 {SpinDegPerSec}°/초 -> 60초 후 적도 지점 {turned:F3}° 회전 (기대 {SpinDegPerSec * 60f:F1}°)");
        }
    }
}
