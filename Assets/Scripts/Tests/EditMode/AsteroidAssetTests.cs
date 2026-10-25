using System;
using System.Linq;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 소행성 에셋 (2차 7단계): 구 메시 해상도(걷는 높이 = 해석 구 반지름 R 과 보이는 메시 면의 차이를 수 cm 이내로) / 프리팹 구조(루트 스케일 1, 시각 구 + 반지름 R 콜라이더) /
    /// 재질(무광 회갈색, 발광 없음) / 카탈로그 연결. 에셋은 'build' 모드가 만든 것을 그대로 읽는다.
    /// </summary>
    public class AsteroidAssetTests
    {
        const string MeshPath = "Assets/Meshes/AsteroidSphere.asset";
        const string PrefabPath = "Assets/Prefabs/Asteroid.prefab";
        const string MaterialPath = "Assets/Materials/Asteroid.mat";
        const string CatalogPath = "Assets/Settings/PrefabCatalog.asset";
        const string ConfigPath = "Assets/Settings/GameConfig.asset";

        // ── 메시 해상도 ──────────────────────────────────────────

        [Test]
        public void TheMeshResolutionTable_ShowsWhy256x128IsEnough()
        {
            // UV 구 한 칸(경도 분할 N, 위도 분할 N/2)의 평면 근사 오차 ≈ c²/(4R), c = 2πR/N (적도 칸). 반지름 150m 에서 후보별 실측 (SphereMeshBuilder.MaxInwardDeviation)
            var lines = new System.Text.StringBuilder();
            double chosen = 0.0;
            foreach (int lon in new[] { 128, 192, 256, 384, 512 })
            {
                int lat = lon / 2;
                Mesh mesh = SphereMeshBuilder.Create(lon, lat);
                double deviation = SphereMeshBuilder.MaxInwardDeviation(mesh, 150f);
                double c = 2.0 * Math.PI * 150.0 / lon;
                double theory = c * c / (4.0 * 150.0);
                int triangles = mesh.triangles.Length / 3;
                lines.Append($"{lon}x{lat}: 정점 {mesh.vertexCount}개 / 삼각형 {triangles}개 / 칸 {c:F2}m / 최대 차이 {deviation:F4}m (이론 c²/(4R) {theory:F4}m) | ");
                if (lon == 256) chosen = deviation;
                Assert.That(deviation, Is.EqualTo(theory).Within(theory * 0.1), lon + "x" + lat + ": 이론 c²/(4R)과 10% 이내");
                UnityEngine.Object.DestroyImmediate(mesh);
            }
            Assert.Less(chosen, 0.03, "선택한 256x128: 걷는 높이와 보이는 면의 차이가 수 cm(3cm) 이내");
            Metric.Log($"소행성 구 메시 해상도 후보(반지름 150m, 해석 구보다 안쪽으로 들어간 최대 깊이): {lines}선택 256x128 = {chosen:F4}m");
        }

        [Test]
        public void TheAssetMesh_UsesTheConfiguredSegments_AndStaysWithinCentimetersOfTheAnalyticSphere()
        {
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>(ConfigPath);
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            Assert.IsNotNull(config);
            Assert.IsNotNull(mesh, MeshPath + " 가 없다: 'build' 모드를 먼저 실행하세요");
            int lon = config.asteroid.meshLongitudeSegments, lat = config.asteroid.meshLatitudeSegments;
            Assert.AreEqual((lon + 1) * (lat + 1), mesh.vertexCount, "메시 정점 수 = 설정 분할 수");
            Assert.AreEqual(lon * lat * 2, mesh.triangles.Length / 3, "삼각형 수");
            Assert.AreEqual(0.5f, mesh.vertices[0].magnitude, 1e-6f, "지름 1짜리 구 메시 (반지름 0.5)");
            Assert.AreEqual(0f, mesh.bounds.center.magnitude, 1e-5f);

            double radius = config.asteroid.radius;
            double deviation = SphereMeshBuilder.MaxInwardDeviation(mesh, (float)radius);
            Assert.Less(deviation, 0.03, "해석 구(반지름 R)보다 안쪽으로 들어간 최대 깊이 3cm 이내");

            // 실제 메시 삼각형과 해석 구의 차이: 중심에서 무작위 방향으로 쏜 광선이 메시 삼각형과 만나는 거리 - R (모든 계산 double, 방향도 double 정규화)
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.triangles;
            int cols = lon + 1;
            double scale = radius * 2.0;
            var rng = new System.Random(150);
            double worst = 0.0, sum = 0.0, outward = 0.0;
            int valid = 0;
            const int samples = 20000;
            for (int s = 0; s < samples; s++)
            {
                double z = rng.NextDouble() * 2.0 - 1.0;
                double phi = rng.NextDouble() * 2.0 * Math.PI;
                double r = Math.Sqrt(Math.Max(0.0, 1.0 - z * z));
                var dir = new V3d(r * Math.Cos(phi), z, r * Math.Sin(phi));
                // 방향에서 UV 칸을 찾는다 (SphereMeshBuilder: 경도 = atan2(z, x), 위도 = asin(y))
                double lonRad = Math.Atan2(dir.Z, dir.X);
                if (lonRad < 0.0) lonRad += 2.0 * Math.PI;
                double latRad = Math.Asin(Math.Max(-1.0, Math.Min(1.0, dir.Y)));
                int x = Math.Min(lon - 1, (int)(lonRad / (2.0 * Math.PI) * lon));
                int y = Math.Min(lat - 1, (int)((latRad / Math.PI + 0.5) * lat));
                int a = y * cols + x, b = a + 1, c = a + cols, d = c + 1;
                bool found = false;
                double hit = 0.0;
                foreach (int[] tri in new[] { new[] { a, c, b }, new[] { b, c, d } })
                {
                    V3d pa = V3d.From(vertices[tri[0]]) * scale, pb = V3d.From(vertices[tri[1]]) * scale, pc = V3d.From(vertices[tri[2]]) * scale;
                    if (ChunkTestUtil.RayTriangle(dir, pa, pb, pc, out double t, out _, out _) && t > 0.0)
                    {
                        found = true;
                        hit = t;
                        break;
                    }
                }
                if (!found) continue; // 극 근처의 퇴화 삼각형 / 칸 경계 반올림: 표본에서 뺀다
                double gap = radius - hit; // 양수 = 메시가 해석 구보다 안쪽
                worst = Math.Max(worst, gap);
                outward = Math.Max(outward, -gap);
                sum += gap;
                valid++;
            }
            double mean = sum / valid;
            Assert.Greater(valid, samples * 99 / 100, "극 근처 퇴화 삼각형 때문에 빠진 표본은 1% 미만");
            Assert.Less(worst, 0.03, "메시 면이 해석 구보다 안쪽으로 들어간 최대 깊이 (걷는 높이 기준 R 과 보이는 면의 차이)");
            Assert.Less(outward, 1e-4, "메시는 해석 구 바깥으로 나오지 않는다 (정점이 구 위에 있고 면은 안쪽)");
            Metric.Log($"소행성 시각 메시 대 해석 구(반지름 {radius}m, {lon}x{lat} 분할, 정점 {mesh.vertexCount}개 · 삼각형 {triangles.Length / 3}개): 무작위 방향 {valid}개(요청 {samples}개)에서 메시가 구보다 안쪽으로 들어간 깊이 최대 {worst:F5}m, 평균 {mean:F5}m, 바깥으로 나온 최대 {outward:E2}m / 삼각형 검사 MaxInwardDeviation {deviation:F5}m (플레이어는 해석 구 위에 서므로 발이 메시 위로 최대 이만큼 떠 보인다)");
        }

        // ── 프리팹 / 재질 / 카탈로그 ──────────────────────────────

        [Test]
        public void ThePrefab_IsOneAsteroidWithAUnitScaleRoot_AVisualSphereAndASphereCollider()
        {
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>(ConfigPath);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>(CatalogPath);
            Assert.IsNotNull(prefab, PrefabPath + " 가 없다: 'build' 모드를 먼저 실행하세요");
            Assert.AreSame(prefab, catalog.asteroidPrefab, "PrefabCatalog.asteroidPrefab 에 연결");

            Assert.IsNotNull(prefab.GetComponent<Asteroid>());
            Assert.IsInstanceOf<CelestialBody>(prefab.GetComponent<Asteroid>(), "소행성은 CelestialBody");
            Assert.AreEqual(Vector3.one, prefab.transform.localScale, "루트 스케일 1: 건물이 소행성의 자식으로 세워지므로 스케일이 곱해지면 안 된다");
            Assert.AreEqual(2, prefab.transform.childCount);

            Transform surface = prefab.transform.Find("Surface");
            Transform collision = prefab.transform.Find("Collision");
            Assert.IsNotNull(surface);
            Assert.IsNotNull(collision);
            float diameter = config.asteroid.radius * 2f;
            Assert.AreEqual(Vector3.one * diameter, surface.localScale, "시각 구 스케일 = 지름 (메시 지름 1)");
            Assert.AreEqual(Vector3.one, collision.localScale);
            var sphere = collision.GetComponent<SphereCollider>();
            Assert.IsNotNull(sphere);
            Assert.AreEqual(config.asteroid.radius, sphere.radius, "구 콜라이더 반지름 R");
            Assert.IsFalse(sphere.isTrigger);
            Assert.IsNull(surface.GetComponent<Collider>(), "시각 메시에는 콜라이더가 없다 (행성의 청크처럼)");
            Assert.AreSame(AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath), surface.GetComponent<MeshFilter>().sharedMesh, "프리팹이 에셋 메시를 쓴다");

            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            Assert.AreSame(material, surface.GetComponent<MeshRenderer>().sharedMaterial);
            Color baseColor = material.GetColor("_BaseColor");
            Assert.Greater(baseColor.r, baseColor.g, "회갈색: 빨강 > 초록 > 파랑");
            Assert.Greater(baseColor.g, baseColor.b);
            Assert.Less(baseColor.r - baseColor.b, 0.15f, "갈색이 아주 진하지 않은 회갈색");
            Assert.AreEqual(0f, material.GetFloat("_Smoothness"), "무광");
            Assert.AreEqual(0f, material.GetFloat("_Metallic"));
            Assert.IsFalse(material.IsKeywordEnabled("_EMISSION"), "소행성은 발광하지 않는다 (건물의 발광 색과 구분)");
            Assert.AreEqual(0f, material.GetColor("_EmissionColor").maxColorComponent, "발광 색 없음");

            var planetMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Planet.mat");
            Color planet = planetMaterial.GetColor("_BaseColor");
            Assert.Greater(baseColor.r - baseColor.b, planet.r - planet.b + 0.05f, "푸른 회색 행성(파랑 우세)과 색조가 다르다");
            Metric.Log($"소행성 프리팹: 루트 스케일 {prefab.transform.localScale}, 시각 구 지름 {surface.localScale.x}m (메시 {surface.GetComponent<MeshFilter>().sharedMesh.vertexCount}개 정점), 구 콜라이더 반지름 {sphere.radius}m, 재질 기본색 ({baseColor.r:F3}, {baseColor.g:F3}, {baseColor.b:F3}) 무광(광택 0 · 금속 0 · 발광 없음), 행성 기본색 ({planet.r:F3}, {planet.g:F3}, {planet.b:F3}), 프리팹 1종 PrefabCatalog.asteroidPrefab");
        }

        // ── 카메라 clip 거리 ─────────────────────────────────────

        [Test]
        public void TheCameraFarClip_CoversEverythingTheAsteroidSystemCanPutOnScreen_AndTheDepthResolutionIsReported()
        {
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>(ConfigPath);
            double planetRadius = config.planet.radius;
            double highestOrbit = planetRadius + config.asteroid.orbits.Max(o => o.altitude);   // 원점(행성 중심)에서 가장 먼 소행성 중심까지: 12000m
            double asteroidRadius = config.asteroid.radius;
            double farthestFromThePlanetSurface = planetRadius + highestOrbit + asteroidRadius;  // 행성 반대편 지표의 카메라 -> 높은 궤도 소행성의 먼 쪽 면
            double farthestBetweenAsteroids = 2.0 * highestOrbit + 2.0 * asteroidRadius;         // 높은 궤도의 한 소행성 위 카메라 -> 반대편(위상 180도)의 소행성의 먼 쪽 면
            double star = config.fx.starRadius;                                                  // 별 구는 카메라를 따라다니므로 언제나 이 거리
            double far = PrototypeBuilder.CameraFarClip;
            double farthestObject = Math.Max(farthestFromThePlanetSurface, farthestBetweenAsteroids);
            Assert.Greater(far, farthestObject * 2.0, "far clip(60000m)이 화면에 올 수 있는 가장 먼 천체(약 24300m)의 2배 이상");
            Assert.Greater(far, star * 1.5, "별 구(카메라를 따라다니는 반지름 30000m)도 여유 있게 들어온다 (기존 1B 단계 값)");
            Assert.AreEqual(180f, config.asteroid.asteroids[4].phaseDeg - config.asteroid.asteroids[3].phaseDeg, "전제: 높은 궤도 두 소행성은 반대편");

            // 깊이 정밀도 이론: 비반전 정수 깊이 24비트는 d 에서 한 칸이 d²(f - n)/(f n) x 2^-24 이고, 반전 Z + 32비트 float 깊이는 d 의 상대 정밀도 약 2^-23 이다.
            double n = 0.1;
            string table = "";
            foreach (double d in new[] { 20.0, 150.0, 2500.0, 8000.0, 24300.0 })
            {
                double integer24 = d * d * (far - n) / (far * n) / 16777216.0;
                double reversedFloat = d / 8388608.0;
                table += $"{d:F0}m: 비반전 24비트 {integer24:E2}m / 반전 float32 {reversedFloat:E2}m | ";
            }
            Metric.Log($"카메라 clip 거리(near {n}m, far {far}m): 가장 먼 물체 = 행성 반대편 지표 -> 높은 궤도 소행성 {farthestFromThePlanetSurface:F0}m, 높은 궤도 소행성 <-> 반대편 소행성 {farthestBetweenAsteroids:F0}m, 별 구 {star:F0}m -> far / 가장 먼 천체 {far / farthestObject:F2}배, far / 별 구 {far / star:F2}배. 깊이 한 칸의 이론 크기(거리별): {table}실제 깊이 버퍼 형식은 그래픽 모드 PlayMode 로그 '깊이 버퍼' 줄 참고");
        }

        [Test]
        public void TheAsteroidIsTheOnlyNewPrefab_AndEveryOldSlotIsStillThere()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>(CatalogPath);
            Assert.IsNotNull(catalog.asteroidPrefab);
            Assert.IsNotNull(catalog.playerPrefab);
            Assert.IsNotNull(catalog.turretPrefab);
            Assert.IsNotNull(catalog.pylonPrefab);
            Assert.IsNotNull(catalog.debrisPrefab);
            foreach (GameObject meteor in catalog.meteorPrefabs) Assert.IsNotNull(meteor);
            Assert.AreNotSame(catalog.asteroidPrefab, catalog.debrisPrefab);
            Assert.IsNotNull(catalog.planetMesh, "행성 구 메시 슬롯은 그대로 둔다 (소행성은 별도 메시)");
        }
    }
}
