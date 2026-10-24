using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// UV 구체 메시 (반지름 0.5 → 스케일 = 지름, 기본 구체와 같은 규약).
    /// 2차 1B단계부터 행성은 큐브스피어 청크(PlanetSurface)를 쓰므로 행성은 이 메시를 쓰지 않는다. 카탈로그 슬롯(planetMesh)과
    /// Assets/Meshes/PlanetSphere.asset 은 7단계 소행성이 다시 쓰도록 남겨 둔다.
    /// 원래 목적: 행성 표면용 촘촘한 구체.
    /// Unity 기본 구체(24x16 분할)는 반지름 150m에서 면 중심이 최대 약 1.3m 안쪽으로 들어가
    /// 분석적 구체(걷는 높이/충돌)와 눈에 보이는 지면이 어긋난다. 분할을 늘려 오차를 수 cm로 줄인다.
    /// </summary>
    public static class SphereMeshBuilder
    {
        public const int DefaultLongitudeSegments = 192;
        public const int DefaultLatitudeSegments = 96;

        static Mesh shared;

        /// <summary>카탈로그에 메시가 없을 때 쓰는 공용 인스턴스</summary>
        public static Mesh Shared => shared != null ? shared : (shared = Create(DefaultLongitudeSegments, DefaultLatitudeSegments));

        public static Mesh Create(int lonSegments, int latSegments, float radius = 0.5f)
        {
            int cols = lonSegments + 1;
            int rows = latSegments + 1;
            var vertices = new Vector3[cols * rows];
            var normals = new Vector3[cols * rows];
            var uvs = new Vector2[cols * rows];

            for (int y = 0; y < rows; y++)
            {
                float v = y / (float)latSegments;                 // 0 = 남극, 1 = 북극
                float lat = (v - 0.5f) * Mathf.PI;
                float cosLat = Mathf.Cos(lat);
                float sinLat = Mathf.Sin(lat);
                for (int x = 0; x < cols; x++)
                {
                    float u = x / (float)lonSegments;
                    float lon = u * Mathf.PI * 2f;
                    var n = new Vector3(cosLat * Mathf.Cos(lon), sinLat, cosLat * Mathf.Sin(lon));
                    int i = y * cols + x;
                    vertices[i] = n * radius;
                    normals[i] = n;
                    uvs[i] = new Vector2(u, v);
                }
            }

            // 바깥에서 볼 때 시계 방향이 앞면(Unity 규약). 경도 증가 = 오른쪽, 위도 증가 = 위쪽.
            var triangles = new int[lonSegments * latSegments * 6];
            int t = 0;
            for (int y = 0; y < latSegments; y++)
            {
                for (int x = 0; x < lonSegments; x++)
                {
                    int a = y * cols + x;
                    int b = a + 1;
                    int c = a + cols;
                    int d = c + 1;
                    triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;
                    triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
                }
            }

            var mesh = new Mesh { name = "PlanetSphere_" + lonSegments + "x" + latSegments };
            if (vertices.Length > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// 메시 면이 이상적인 구보다 안쪽으로 들어간 최대 깊이(m)를 반지름 radiusInWorld 기준으로 환산해 돌려준다.
        /// (정점은 구 위에 있으므로 삼각형 평면과 구 중심 사이 거리가 곧 면의 가장 깊은 지점이다)
        /// </summary>
        public static float MaxInwardDeviation(Mesh mesh, float radiusInWorld)
        {
            Vector3[] v = mesh.vertices;
            int[] tri = mesh.triangles;
            float meshRadius = v[0].magnitude;
            float worst = 0f;
            for (int i = 0; i < tri.Length; i += 3)
            {
                Vector3 a = v[tri[i]], b = v[tri[i + 1]], c = v[tri[i + 2]];
                if (Vector3.Cross(b - a, c - a).sqrMagnitude < 1e-12f) continue; // 극점의 퇴화 삼각형
                // 면이 구에서 가장 안쪽으로 들어가는 곳: 무게중심과 세 변의 중점 (직각삼각형의 외심 = 빗변 중점)
                worst = Mathf.Max(worst, meshRadius - ((a + b + c) / 3f).magnitude);
                worst = Mathf.Max(worst, meshRadius - ((a + b) * 0.5f).magnitude);
                worst = Mathf.Max(worst, meshRadius - ((b + c) * 0.5f).magnitude);
                worst = Mathf.Max(worst, meshRadius - ((c + a) * 0.5f).magnitude);
            }
            return worst / meshRadius * radiusInWorld;
        }
    }
}
