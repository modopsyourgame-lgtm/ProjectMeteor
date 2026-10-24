using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>테스트용 double 3차원 벡터 (청크 위치 검증은 float 오차가 검증 대상보다 크므로 double 로 한다)</summary>
    public struct V3d
    {
        public double X, Y, Z;
        public V3d(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static V3d operator +(V3d a, V3d b) => new V3d(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static V3d operator -(V3d a, V3d b) => new V3d(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static V3d operator *(V3d a, double s) => new V3d(a.X * s, a.Y * s, a.Z * s);
        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
        public static double Dot(V3d a, V3d b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        public static V3d Cross(V3d a, V3d b) => new V3d(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        public V3d Normalized { get { double l = Length; return new V3d(X / l, Y / l, Z / l); } }
        public static V3d From(Vector3 v) => new V3d(v.x, v.y, v.z);
        public Vector3 ToFloat() => new Vector3((float)X, (float)Y, (float)Z);
    }

    /// <summary>EditMode 청크 테스트가 같이 쓰는 도우미</summary>
    public static class ChunkTestUtil
    {
        public const double R = 6000.0;

        /// <summary>실제 기본 설정(GameConfig 코드 기본값)에서 만든 LOD 설정</summary>
        public static LodSettings DefaultLod(bool cull = true) => LodSettings.From(R, new PlanetSurfaceConfig(), cull);

        public static Vector3 CameraAt(Vector3 direction, double altitude) => direction.normalized * (float)(R + altitude);

        /// <summary>
        /// 행성 중심(원점)에서 단위 방향 dir 로 쏜 광선이 삼각형 (a, b, c)(행성 로컬 절대 위치)와 만나는 거리 t 와 무게중심 좌표
        /// (교점 = a + u (b - a) + v (c - a)). dir 이 단위 벡터이므로 t 는 그 방향의 메시 표면 반지름이다. 안 만나면 false.
        /// (모든 계산은 double. float 방향 벡터의 길이 오차 1e-7 이 6000m 에서 6e-4m 가 되므로 호출하는 쪽이 dir 을 double 로 정규화해서 넘긴다)
        /// </summary>
        public static bool RayTriangle(V3d dir, V3d a, V3d b, V3d c, out double t, out double u, out double v)
        {
            t = u = v = double.NaN;
            V3d e1 = b - a, e2 = c - a;
            V3d p = V3d.Cross(dir, e2);
            double det = V3d.Dot(e1, p);
            if (Math.Abs(det) < 1e-12) return false;
            double inv = 1.0 / det;
            V3d tv = new V3d(0, 0, 0) - a;
            double uu = V3d.Dot(tv, p) * inv;
            if (uu < -1e-9 || uu > 1 + 1e-9) return false;
            V3d q = V3d.Cross(tv, e1);
            double vv = V3d.Dot(dir, q) * inv;
            if (vv < -1e-9 || uu + vv > 1 + 1e-9) return false;
            t = V3d.Dot(e2, q) * inv;
            u = uu;
            v = vv;
            return true;
        }

        /// <summary>
        /// 격자 한 칸(정점 a=(i,j), b=(i+1,j), c=(i,j+1), d=(i+1,j+1))을 이루는 두 삼각형 (a,b,c), (b,d,c) 중 광선이 닿는 것의 교점 거리.
        /// triangle 은 0 또는 1. 어느 쪽에도 안 닿으면 false.
        /// </summary>
        public static bool RayCell(V3d dir, V3d a, V3d b, V3d c, V3d d, out double t, out double u, out double v, out int triangle)
        {
            triangle = 0;
            if (RayTriangle(dir, a, b, c, out t, out u, out v)) return true;
            triangle = 1;
            return RayTriangle(dir, b, d, c, out t, out u, out v);
        }

        /// <summary>청크 메시의 정점 하나의 행성 로컬 절대 위치 (Origin + 상대 좌표를 double 로 합산)</summary>
        public static V3d AbsolutePosition(Vector3 origin, Vector3 relative)
        {
            return new V3d((double)origin.x + relative.x, (double)origin.y + relative.y, (double)origin.z + relative.z);
        }

        /// <summary>카메라에서 지평선 안쪽으로 확실히 보이는 구 위 무작위 방향 (카메라 방향에서 horizon - margin 이내)</summary>
        public static Vector3 RandomVisibleDirection(System.Random rng, Vector3 cameraLocal, double marginRad = 1e-3)
        {
            double horizon = ChunkLod.HorizonAngle(cameraLocal.magnitude, R) - marginRad;
            Vector3 camDir = cameraLocal.normalized;
            // 카메라 방향 중심 구면 캡 안에서 균일하게
            double cosMax = Math.Cos(horizon);
            double cosT = 1.0 - rng.NextDouble() * (1.0 - cosMax);
            double sinT = Math.Sqrt(Math.Max(0, 1 - cosT * cosT));
            double phi = rng.NextDouble() * 2 * Math.PI;
            Vector3 t1 = Vector3.Cross(camDir, Mathf.Abs(camDir.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 t2 = Vector3.Cross(camDir, t1);
            return (camDir * (float)cosT + t1 * (float)(sinT * Math.Cos(phi)) + t2 * (float)(sinT * Math.Sin(phi))).normalized;
        }

        /// <summary>방향을 덮는 잎 청크를 모든 깊이에서 찾는다. 몇 개나 걸리는지 돌려준다 (정상이면 정확히 1)</summary>
        public static int CountCovering(HashSet<ChunkId> leaves, Vector3 direction, int maxDepth, out ChunkId found)
        {
            int count = 0;
            found = default;
            for (int depth = 0; depth <= maxDepth; depth++)
            {
                ChunkId id = CubeSphere.FromDirection(direction, depth);
                if (leaves.Contains(id))
                {
                    count++;
                    found = id;
                }
            }
            return count;
        }

        public static string DepthHistogram(IEnumerable<ChunkId> ids)
        {
            var counts = new SortedDictionary<int, int>();
            foreach (ChunkId id in ids)
            {
                counts.TryGetValue(id.Depth, out int n);
                counts[id.Depth] = n + 1;
            }
            var parts = new List<string>();
            foreach (KeyValuePair<int, int> kv in counts) parts.Add("깊이 " + kv.Key + ": " + kv.Value);
            return string.Join(", ", parts);
        }

        public static readonly Vector3[] InterestingDirections =
        {
            new Vector3(0.329f, 0.819f, -0.470f).normalized,          // 시작점 부근
            new Vector3(1f, 1f, 1f).normalized,                       // 큐브 코너 (세 면이 만난다)
            new Vector3(1f, 0f, 1f).normalized,                       // 면 경계 중간
            new Vector3(1f, 0.01f, 0.003f).normalized,                // 면 중심 근처
            new Vector3(-0.2f, -1f, 0.35f).normalized,
            new Vector3(0.9999f, 0.0141f, -0.0001f).normalized,
        };
    }
}
