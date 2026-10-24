using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>행성: 반지름 / 최대 생명력 / 자전 속도가 설정값대로인지, 자전축과 자전 회전의 정확도, 콜라이더 구성</summary>
    public class PlanetPlayTests
    {
        const float Radius = 120f;
        const float MaxLife = 640f;
        const float SpinDegPerSec = 2.5f;

        TestWorld world;

        [TearDown]
        public void TearDown() => world?.Dispose();

        TestWorld CreateWithOverrides(bool terrain = false)
        {
            // 기본값과 일부러 다른 값을 넣어, 코드에 박힌 수치가 아니라 설정값을 따르는지 확인한다.
            return TestWorld.Create(c =>
            {
                c.planet.radius = Radius;
                c.planet.maxLife = MaxLife;
                c.planet.rotationSpeedDeg = SpinDegPerSec;
            }, terrain: terrain);
        }

        [Test]
        public void RadiusAndMaxLife_FollowTheConfig()
        {
            // 터레인(청크)을 켜서 보이는 지표 반지름도 설정값을 따르는지 본다. (이 작은 반지름은 설정 추종 확인용이고 6000m 검증은 PlanetSurfacePlayTests)
            world = CreateWithOverrides(terrain: true);
            Planet planet = world.Planet;
            Assert.AreEqual(Radius, planet.Radius);
            Assert.AreEqual(MaxLife, planet.MaxLife);
            Assert.AreEqual(MaxLife, planet.Life, "시작 생명력은 최대값");

            SphereCollider[] colliders = planet.GetComponentsInChildren<SphereCollider>();
            Assert.AreEqual(1, colliders.Length, "행성 충돌은 구 콜라이더 하나 (청크에는 콜라이더가 없다)");
            float colliderRadius = colliders[0].bounds.extents.x;
            Assert.That(colliderRadius, Is.EqualTo(Radius).Within(0.01f), "충돌 구체 반지름");

            // 보이는 청크 표면의 반지름: 카메라를 지표 위에 두고 청크를 만든 뒤 표면 정점의 거리를 잰다.
            planet.Surface.Rebuild(planet.Center + Vector3.up * (Radius + 1.65f));
            Assert.Greater(planet.Surface.ActiveCount, 0);
            float worst = 0f;
            int vertices = 0;
            foreach (ChunkId id in planet.Surface.ActiveIds)
            {
                Assert.IsTrue(planet.Surface.TryGetChunk(id, out Mesh mesh, out Transform tr));
                Vector3[] v = mesh.vertices;
                int surfaceCount = (planet.Surface.Config.gridResolution + 1) * (planet.Surface.Config.gridResolution + 1);
                for (int i = 0; i < surfaceCount; i++)
                {
                    worst = Mathf.Max(worst, Mathf.Abs((tr.localPosition + v[i]).magnitude - Radius));
                    vertices++;
                }
            }
            Assert.That(worst, Is.LessThan(0.01f), "보이는 구체 반지름");
            Metric.Log($"행성 설정 반영: 반지름 {planet.Radius}m (충돌 {colliderRadius:F3}m / 청크 표면 정점 {vertices}개의 반지름 편차 최대 {worst:E2}m), 최대 생명력 {planet.MaxLife}");
        }

        [Test]
        public void TheDefaultPlanet_IsTheSixThousandMeterPlanetWithGravityTwentyTwo()
        {
            world = TestWorld.Create();
            Planet planet = world.Planet;
            Assert.AreEqual(6000f, planet.Radius, "GameConfig.asset 의 행성 반지름");
            Assert.AreEqual(22f, planet.Gravity);
            Assert.AreEqual(6000f, world.Config.planet.radius);
            SphereCollider c = planet.GetComponentInChildren<SphereCollider>();
            Assert.That(c.bounds.extents.x, Is.EqualTo(6000f).Within(0.01f));
            Assert.AreEqual(Vector3.one, c.transform.lossyScale, "충돌 구체는 스케일 1 짜리 전용 자식에 반지름 R 로 붙는다");
            Assert.That(Vector3.Distance(c.transform.position, planet.Center), Is.LessThan(1e-4f));
            Assert.AreEqual(0, planet.Surface.ActiveCount, "테스트 월드는 기본으로 청크를 만들지 않는다");
            Metric.Log($"기본 행성: 반지름 {planet.Radius}m, 중력 {planet.Gravity}m/s², 충돌 구체 반지름 {c.bounds.extents.x:F3}m (콜라이더 {planet.GetComponentsInChildren<Collider>().Length}개)");
        }

        [Test]
        public void RotationSpeed_MatchesTheConfig_AndTheAxisIsFixed_WithoutAnyMeshPoleAlignment()
        {
            world = CreateWithOverrides();
            Planet planet = world.Planet;
            Assert.AreEqual(SpinDegPerSec, planet.RotationSpeedDeg);
            // 큐브스피어 표면에는 UV 극이 없어 루트를 자전축에 정렬하지 않는다: 회전은 항등에서 시작한다. (1차에는 '극 = 자전축' 정렬 검사가 있었다)
            Assert.That(Quaternion.Angle(planet.transform.rotation, Quaternion.identity), Is.LessThan(1e-4f));

            Vector3 onEquator = Vector3.Cross(planet.Axis, Vector3.forward).normalized;
            Transform marker = new GameObject("equator marker").transform;
            Transform polar = new GameObject("polar marker").transform;
            world.Track(marker.gameObject);
            world.Track(polar.gameObject);
            marker.SetParent(planet.transform, true);
            polar.SetParent(planet.transform, true);
            marker.position = planet.Center + onEquator * planet.Radius;
            polar.position = planet.Center + planet.Axis * planet.Radius;
            Vector3 polarBefore = polar.position;

            const float dt = 1f / 60f;
            for (int i = 0; i < 3600; i++) planet.Rotate(planet.RotationSpeedDeg * dt); // 60초

            float turned = Vector3.Angle(onEquator, (marker.position - planet.Center).normalized);
            Assert.That(turned, Is.EqualTo(SpinDegPerSec * 60f).Within(0.05f), "60초 동안 설정 속도만큼 돈다");
            Assert.That(Vector3.Distance(polar.position, polarBefore), Is.LessThan(0.01f), "축 위의 점(극)은 움직이지 않는다");
            Assert.That(SphereMath.AngleBetween(planet.Axis, (polar.position - planet.Center).normalized), Is.LessThan(0.01f));
            Metric.Log($"행성 자전: 설정 {SpinDegPerSec}°/초 -> 60초 후 적도 지점 {turned:F3}° 회전 (기대 {SpinDegPerSec * 60f:F1}°), 자전축 위 점 이동 {Vector3.Distance(polar.position, polarBefore):F5}m");
        }

        [Test]
        public void TheSpinIsRebuiltFromTheAccumulatedAngle_SoItDoesNotDriftOverManyFrames()
        {
            world = TestWorld.Create();
            Planet planet = world.Planet;
            const float step = 0.8f / 60f;
            const int frames = 30000; // 500초
            for (int i = 0; i < frames; i++) planet.Rotate(step);

            double expectedDeg = (double)step * frames;
            Assert.That(planet.SpinDegrees, Is.EqualTo(expectedDeg).Within(1e-3), "누적 각도는 double 로 쌓는다");
            Quaternion exact = Quaternion.AngleAxis((float)(expectedDeg % 360.0), planet.Axis);
            float error = Quaternion.Angle(planet.transform.rotation, exact);
            // Quaternion.Angle 은 acos 라 0 근처에서 0.02° 단위로 거칠다. 작은 각도에 정확한 방식으로 다시 잰다.
            Quaternion diff = planet.transform.rotation * Quaternion.Inverse(exact);
            float diffDeg = 2f * Mathf.Atan2(new Vector3(diff.x, diff.y, diff.z).magnitude, Mathf.Abs(diff.w)) * Mathf.Rad2Deg;
            Assert.That(diffDeg, Is.LessThan(1e-4f), "쿼터니언을 매 프레임 곱해 가지 않으므로 오차가 쌓이지 않는다");
            Metric.Log($"자전 쿼터니언 재구성: {frames}프레임 뒤 누적 각도 {planet.SpinDegrees:F4}° (double), 이상적인 회전과의 차이 {diffDeg:E2}° (Quaternion.Angle {error:F4}°)");
        }
    }
}
