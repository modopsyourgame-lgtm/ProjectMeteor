using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>행성 표면 메시가 분석적 구체(걷는 높이/충돌 기준)에서 얼마나 벗어나는지</summary>
    public class SphereMeshTests
    {
        const float PlanetRadius = 150f;

        [Test]
        public void DenseMesh_StaysWithinAFewCentimetersOfTheAnalyticSphere_UnlikeTheBuiltInSphere()
        {
            Mesh dense = SphereMeshBuilder.Create(SphereMeshBuilder.DefaultLongitudeSegments, SphereMeshBuilder.DefaultLatitudeSegments);
            float denseDeviation = SphereMeshBuilder.MaxInwardDeviation(dense, PlanetRadius);
            float builtInDeviation = SphereMeshBuilder.MaxInwardDeviation(Prims.Sphere, PlanetRadius);

            Assert.Less(denseDeviation, 0.06f, "플레이어가 지면 위에 떠 보이는 높이가 수 cm 이내여야 한다");
            Assert.Greater(builtInDeviation, 0.5f, "기본 구체는 반지름 150m에서 눈에 띄게 어긋난다 (그래서 교체)");
            Metric.Log($"행성 메시 편차(반지름 {PlanetRadius}m 기준): 기본 구체 {builtInDeviation:F3}m -> 촘촘한 구체 {denseDeviation:F3}m " +
                       $"(정점 {dense.vertexCount}개, 삼각형 {dense.triangles.Length / 3}개)");
            Object.DestroyImmediate(dense);
        }

        [Test]
        public void Mesh_HasOutwardFacesUnitRadialNormalsAndFullUvRange()
        {
            Mesh mesh = SphereMeshBuilder.Create(48, 24);
            Vector3[] v = mesh.vertices;
            Vector3[] n = mesh.normals;
            int[] tri = mesh.triangles;

            for (int i = 0; i < v.Length; i++)
            {
                Assert.That(v[i].magnitude, Is.EqualTo(0.5f).Within(1e-5f), "정점은 반지름 0.5 구 위");
                Assert.That(Vector3.Angle(v[i], n[i]), Is.LessThan(0.01f), "법선은 방사 방향");
            }

            int checkedTriangles = 0;
            for (int i = 0; i < tri.Length; i += 3)
            {
                Vector3 a = v[tri[i]], b = v[tri[i + 1]], c = v[tri[i + 2]];
                Vector3 faceNormal = Vector3.Cross(b - a, c - a);
                if (faceNormal.sqrMagnitude < 1e-12f) continue;
                // Unity의 앞면 법선은 cross(b-a, c-a) 방향이다. 바깥을 향하면 삼각형 중심 방향과 같은 쪽이다.
                Assert.Greater(Vector3.Dot(faceNormal, a + b + c), 0f, "앞면이 바깥을 향해야 한다 (삼각형 " + i / 3 + ")");
                checkedTriangles++;
            }
            Assert.Greater(checkedTriangles, 1000);

            Vector2[] uv = mesh.uv;
            float minU = 1f, maxU = 0f, minV = 1f, maxV = 0f;
            foreach (Vector2 p in uv)
            {
                minU = Mathf.Min(minU, p.x); maxU = Mathf.Max(maxU, p.x);
                minV = Mathf.Min(minV, p.y); maxV = Mathf.Max(maxV, p.y);
            }
            Assert.That(minU, Is.EqualTo(0f));
            Assert.That(maxU, Is.EqualTo(1f));
            Assert.That(minV, Is.EqualTo(0f));
            Assert.That(maxV, Is.EqualTo(1f));
            Object.DestroyImmediate(mesh);
        }
    }
}
