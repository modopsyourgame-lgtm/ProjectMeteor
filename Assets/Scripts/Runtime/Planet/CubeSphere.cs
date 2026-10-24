using System;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 큐브스피어 청크 번호. 큐브의 면(0~5) 하나를 2^Depth x 2^Depth 청크로 쪼갠 쿼드트리의 한 칸이다.
    /// (X, Y)는 면 안의 칸 번호이며 면 좌표 (u, v)가 커지는 쪽이 커진다. Depth 0 은 면 전체.
    /// </summary>
    public readonly struct ChunkId : IEquatable<ChunkId>
    {
        public readonly int Face;
        public readonly int Depth;
        public readonly int X;
        public readonly int Y;

        public ChunkId(int face, int depth, int x, int y)
        {
            Face = face;
            Depth = depth;
            X = x;
            Y = y;
        }

        /// <summary>면 한 변을 이 깊이에서 나눈 칸 수</summary>
        public int CellsPerSide => 1 << Depth;

        public ChunkId Parent => Depth > 0 ? new ChunkId(Face, Depth - 1, X >> 1, Y >> 1) : this;

        /// <summary>quadrant: 비트 0 = X 쪽(+u), 비트 1 = Y 쪽(+v)</summary>
        public ChunkId Child(int quadrant) => new ChunkId(Face, Depth + 1, X * 2 + (quadrant & 1), Y * 2 + ((quadrant >> 1) & 1));

        /// <summary>이 청크가 other 를 (같거나) 포함하는가. 같은 면에서 other 가 더 깊거나 같을 때 의미가 있다.</summary>
        public bool ContainsOrEquals(ChunkId other)
        {
            if (other.Face != Face || other.Depth < Depth) return false;
            int shift = other.Depth - Depth;
            return (other.X >> shift) == X && (other.Y >> shift) == Y;
        }

        public bool Equals(ChunkId o) => Face == o.Face && Depth == o.Depth && X == o.X && Y == o.Y;
        public override bool Equals(object obj) => obj is ChunkId o && Equals(o);

        public override int GetHashCode()
        {
            unchecked
            {
                int h = Face * 397 ^ Depth;
                h = h * 397 ^ X;
                h = h * 397 ^ Y;
                return h;
            }
        }

        public override string ToString() => "F" + Face + "/D" + Depth + "(" + X + "," + Y + ")";
    }

    /// <summary>
    /// 청크 하나의 지오메트리(정점/법선/UV/삼각형)를 담는 재사용 버퍼. 배열 크기는 격자 해상도에서 정해진다.
    /// 정점은 [표면 (n+1)^2개][스커트 4n개] 순서이고, 위치는 청크 중심(Origin) 기준 상대 좌표다.
    /// </summary>
    public sealed class ChunkMeshData
    {
        public readonly int Resolution;
        public readonly Vector3[] Vertices;
        public readonly Vector3[] Normals;
        public readonly Vector2[] Uvs;
        public readonly int[] Triangles;

        /// <summary>청크 중심의 행성 로컬 위치 (반지름 위의 점). 정점 위치 = Origin + Vertices[i]</summary>
        public Vector3 Origin;
        /// <summary>Origin 기준 상대 좌표의 경계 상자 (스커트 포함)</summary>
        public Bounds Bounds;

        // 정점 방향 단위 벡터 (스커트 정점과 고도 검증에서 다시 쓰려고 double 로 남긴다)
        internal readonly double[] DirX, DirY, DirZ;
        internal readonly double[] TanU, TanV;

        public int SurfaceVertexCount => (Resolution + 1) * (Resolution + 1);
        public int SkirtVertexCount => 4 * Resolution;
        public int VertexCount => SurfaceVertexCount + SkirtVertexCount;
        public int SurfaceTriangleCount => 2 * Resolution * Resolution;
        public int SkirtTriangleCount => 8 * Resolution;
        public int TriangleCount => SurfaceTriangleCount + SkirtTriangleCount;

        public ChunkMeshData(int resolution)
        {
            if (resolution < 1) throw new ArgumentOutOfRangeException(nameof(resolution));
            Resolution = resolution;
            int n = resolution;
            int surface = (n + 1) * (n + 1);
            int total = surface + 4 * n;
            Vertices = new Vector3[total];
            Normals = new Vector3[total];
            Uvs = new Vector2[total];
            DirX = new double[surface];
            DirY = new double[surface];
            DirZ = new double[surface];
            TanU = new double[n + 1];
            TanV = new double[n + 1];
            Triangles = new int[TriangleCount * 3];
            FillTopology();
        }

        /// <summary>표면 (i, j) 정점의 인덱스. i 는 +u, j 는 +v 방향.</summary>
        public int SurfaceIndex(int i, int j) => j * (Resolution + 1) + i;

        /// <summary>테두리 한 바퀴(반시계, 바깥에서 볼 때) k 번째 표면 정점의 인덱스. k = 0 ~ 4n-1</summary>
        public int RingSurfaceIndex(int k)
        {
            int n = Resolution;
            k %= 4 * n;
            if (k < n) return SurfaceIndex(k, 0);
            if (k < 2 * n) return SurfaceIndex(n, k - n);
            if (k < 3 * n) return SurfaceIndex(n - (k - 2 * n), n);
            return SurfaceIndex(0, n - (k - 3 * n));
        }

        /// <summary>테두리 k 번째에서 내려간 스커트 정점의 인덱스</summary>
        public int SkirtIndex(int k) => SurfaceVertexCount + (k % (4 * Resolution));

        void FillTopology()
        {
            int n = Resolution;
            int cols = n + 1;
            int t = 0;

            // 표면: 바깥에서 볼 때 앞면. 면 좌표계가 u x v = 바깥쪽 이라서 (a, b, c) 순서가 cross(b-a, c-a) = 바깥이다.
            for (int j = 0; j < n; j++)
            {
                for (int i = 0; i < n; i++)
                {
                    int a = j * cols + i;
                    int b = a + 1;
                    int c = a + cols;
                    int d = c + 1;
                    Triangles[t++] = a; Triangles[t++] = b; Triangles[t++] = c;
                    Triangles[t++] = b; Triangles[t++] = d; Triangles[t++] = c;
                }
            }

            // 스커트: 테두리(반시계) 한 칸마다 사각형 하나. 앞면이 청크의 바깥쪽(이웃 쪽)을 향한다.
            for (int k = 0; k < 4 * n; k++)
            {
                int p0 = RingSurfaceIndex(k);
                int p1 = RingSurfaceIndex(k + 1);
                int s0 = SkirtIndex(k);
                int s1 = SkirtIndex(k + 1);
                Triangles[t++] = p0; Triangles[t++] = s0; Triangles[t++] = p1;
                Triangles[t++] = p1; Triangles[t++] = s0; Triangles[t++] = s1;
            }
        }
    }

    /// <summary>
    /// 큐브스피어(등각, equiangular) 지오메트리. 상태가 없는 순수 함수 모음이라 EditMode 에서 그대로 테스트한다.
    ///  - 면 좌표 (u, v) in [0,1]^2 -> 큐브 면 위의 점 (tan((u-0.5) pi/2), tan((v-0.5) pi/2)) -> 정규화한 단위 방향.
    ///    등각 매핑은 면 중심선 위에서 각도 간격이 정확히 균일하고, 면 안의 칸 크기 차이가 작다(중심 대비 코너 약 0.7배).
    ///  - 청크의 경계(u 또는 v 가 상수인 선)는 항상 대원(큰 원) 호이므로 이웃 청크와 정점 위치가 정확히 맞는다.
    /// </summary>
    public static class CubeSphere
    {
        public const int FaceCount = 6;
        const double HalfPi = Math.PI * 0.5;

        // 면마다 [법선 N][u 축 A][v 축 B], A x B = N (바깥쪽)
        static readonly double[] Axes =
        {
            //  N            A             B
             1, 0, 0,   0, 0,-1,   0, 1, 0,   // 0: +X
            -1, 0, 0,   0, 0, 1,   0, 1, 0,   // 1: -X
             0, 1, 0,   1, 0, 0,   0, 0,-1,   // 2: +Y
             0,-1, 0,   1, 0, 0,   0, 0, 1,   // 3: -Y
             0, 0, 1,   1, 0, 0,   0, 1, 0,   // 4: +Z
             0, 0,-1,  -1, 0, 0,   0, 1, 0,   // 5: -Z
        };

        /// <summary>면 좌표 (u, v) in [0,1]^2 가 가리키는 단위 방향</summary>
        public static void Direction(int face, double u, double v, out double x, out double y, out double z)
        {
            DirectionFromTan(face, Math.Tan((u - 0.5) * HalfPi), Math.Tan((v - 0.5) * HalfPi), out x, out y, out z);
        }

        public static Vector3 Direction(int face, double u, double v)
        {
            Direction(face, u, v, out double x, out double y, out double z);
            return new Vector3((float)x, (float)y, (float)z);
        }

        static void DirectionFromTan(int face, double a, double b, out double x, out double y, out double z)
        {
            int o = face * 9;
            double px = Axes[o] + a * Axes[o + 3] + b * Axes[o + 6];
            double py = Axes[o + 1] + a * Axes[o + 4] + b * Axes[o + 7];
            double pz = Axes[o + 2] + a * Axes[o + 5] + b * Axes[o + 8];
            double inv = 1.0 / Math.Sqrt(px * px + py * py + pz * pz);
            x = px * inv;
            y = py * inv;
            z = pz * inv;
        }

        /// <summary>방향 -> (면, u, v). 면 경계에서는 어느 쪽 면이든 같은 점을 가리킨다.</summary>
        public static void FaceCoordinates(double dx, double dy, double dz, out int face, out double u, out double v)
        {
            double ax = Math.Abs(dx), ay = Math.Abs(dy), az = Math.Abs(dz);
            if (ax >= ay && ax >= az) face = dx >= 0 ? 0 : 1;
            else if (ay >= az) face = dy >= 0 ? 2 : 3;
            else face = dz >= 0 ? 4 : 5;

            int o = face * 9;
            double n = dx * Axes[o] + dy * Axes[o + 1] + dz * Axes[o + 2];
            double a = (dx * Axes[o + 3] + dy * Axes[o + 4] + dz * Axes[o + 5]) / n;
            double b = (dx * Axes[o + 6] + dy * Axes[o + 7] + dz * Axes[o + 8]) / n;
            u = Math.Atan(a) / HalfPi + 0.5;
            v = Math.Atan(b) / HalfPi + 0.5;
        }

        /// <summary>방향이 속한 청크 (주어진 깊이에서)</summary>
        public static ChunkId FromDirection(Vector3 direction, int depth)
        {
            FaceCoordinates(direction.x, direction.y, direction.z, out int face, out double u, out double v);
            int cells = 1 << depth;
            int x = Math.Min(cells - 1, Math.Max(0, (int)Math.Floor(u * cells)));
            int y = Math.Min(cells - 1, Math.Max(0, (int)Math.Floor(v * cells)));
            return new ChunkId(face, depth, x, y);
        }

        /// <summary>청크가 덮는 면 좌표 범위</summary>
        public static void UvRange(ChunkId id, out double u0, out double v0, out double u1, out double v1)
        {
            double cells = id.CellsPerSide;
            u0 = id.X / cells;
            u1 = (id.X + 1) / cells;
            v0 = id.Y / cells;
            v1 = (id.Y + 1) / cells;
        }

        /// <summary>청크 중심(면 좌표 범위의 가운데)의 단위 방향</summary>
        public static void CenterDirection(ChunkId id, out double x, out double y, out double z)
        {
            double cells = id.CellsPerSide;
            Direction(id.Face, (id.X + 0.5) / cells, (id.Y + 0.5) / cells, out x, out y, out z);
        }

        /// <summary>
        /// 청크의 지오메트리를 만든다. 정점은 반지름 radius 의 구 위에 놓이고(고도 오차는 칸 사이 평면 근사뿐),
        /// 법선은 해석적(정규화한 방향), UV 는 면 전체 기준 연속 좌표다. 가장자리에는 radius - skirtDepth 까지 내려간 치마가 붙는다.
        /// </summary>
        public static void BuildMesh(ChunkId id, double radius, double skirtDepth, ChunkMeshData data)
        {
            int n = data.Resolution;
            int cols = n + 1;
            double cellsPerSide = (double)id.CellsPerSide * n; // 면 한 변의 전체 칸 수

            CenterDirection(id, out double cx, out double cy, out double cz);
            var origin = new Vector3((float)(cx * radius), (float)(cy * radius), (float)(cz * radius));
            data.Origin = origin;
            double ox = origin.x, oy = origin.y, oz = origin.z; // float 로 반올림된 원점 그대로 기준으로 삼는다 (Origin + 상대 = 정확한 위치)

            for (int i = 0; i <= n; i++)
            {
                data.TanU[i] = Math.Tan(((id.X * n + i) / cellsPerSide - 0.5) * HalfPi);
                data.TanV[i] = Math.Tan(((id.Y * n + i) / cellsPerSide - 0.5) * HalfPi);
            }

            for (int j = 0; j <= n; j++)
            {
                double v = (id.Y * n + j) / cellsPerSide;
                for (int i = 0; i <= n; i++)
                {
                    DirectionFromTan(id.Face, data.TanU[i], data.TanV[j], out double dx, out double dy, out double dz);
                    int idx = j * cols + i;
                    data.DirX[idx] = dx;
                    data.DirY[idx] = dy;
                    data.DirZ[idx] = dz;
                    data.Vertices[idx] = new Vector3((float)(dx * radius - ox), (float)(dy * radius - oy), (float)(dz * radius - oz));
                    data.Normals[idx] = new Vector3((float)dx, (float)dy, (float)dz);
                    data.Uvs[idx] = new Vector2((float)((id.X * n + i) / cellsPerSide), (float)v);
                }
            }

            double skirtRadius = radius - skirtDepth;
            for (int k = 0; k < 4 * n; k++)
            {
                int s = data.RingSurfaceIndex(k);
                int sk = data.SkirtIndex(k);
                data.Vertices[sk] = new Vector3((float)(data.DirX[s] * skirtRadius - ox), (float)(data.DirY[s] * skirtRadius - oy), (float)(data.DirZ[s] * skirtRadius - oz));
                data.Normals[sk] = data.Normals[s];
                data.Uvs[sk] = data.Uvs[s];
            }

            Vector3 min = data.Vertices[0], max = data.Vertices[0];
            for (int i = 1; i < data.Vertices.Length; i++)
            {
                min = Vector3.Min(min, data.Vertices[i]);
                max = Vector3.Max(max, data.Vertices[i]);
            }
            data.Bounds = new Bounds((min + max) * 0.5f, max - min);
        }

        /// <summary>청크의 정점 하나의 행성 로컬 위치 (double 로 합산)</summary>
        public static void VertexPosition(ChunkMeshData data, int index, out double x, out double y, out double z)
        {
            x = (double)data.Origin.x + data.Vertices[index].x;
            y = (double)data.Origin.y + data.Vertices[index].y;
            z = (double)data.Origin.z + data.Vertices[index].z;
        }
    }
}
