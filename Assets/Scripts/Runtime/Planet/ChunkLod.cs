using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>쿼드트리 분할 판정에 쓰는 값. (GameConfig.PlanetSurfaceConfig 에서 만든다)</summary>
    public struct LodSettings
    {
        /// <summary>float 좌표 반올림/삼각함수 오차를 덮는 아주 작은 여유 각도(라디안). 6000m 에서 float 한 칸(0.49mm)이 8e-8 라디안이다.</summary>
        public const double FloatSafetyRad = 1e-5;

        public double Radius;
        public int MinDepth;
        public int MaxDepth;
        /// <summary>카메라~청크 중심 거리 &lt; SplitFactor x 청크 한 변이면 쪼갠다</summary>
        public double SplitFactor;
        /// <summary>true 면 카메라에서 지평선 너머라 아무것도 보이지 않는 청크는 고르지 않는다</summary>
        public bool HorizonCull;
        /// <summary>
        /// 다시 선택하기 전까지 카메라가 움직일 수 있는 최대 거리(m) = selectionRefreshMeters. 지평선 컬링은 카메라가 이만큼
        /// (옆으로든 위로든) 움직인 최악의 위치에서 보이는 영역까지 고른다. 낮은 고도에서는 지평선이 높이에 가파르게 늘어
        /// (눈높이 1.65m 에서 2m 올라가면 141m -> 209m) 위로 움직이는 몫이 옆으로 움직이는 몫보다 훨씬 크다.
        /// </summary>
        public double RefreshMeters;
        /// <summary>지평선 판정에 더하는 추가 여유 각도(라디안)</summary>
        public double HorizonMarginRad;

        public static LodSettings From(double radius, PlanetSurfaceConfig c, bool horizonCull = true)
        {
            return new LodSettings
            {
                Radius = radius,
                MinDepth = Math.Max(0, c.minDepth),
                MaxDepth = Math.Max(c.minDepth, c.maxDepth),
                SplitFactor = c.splitDistanceFactor,
                HorizonCull = horizonCull,
                RefreshMeters = Math.Max(0.0, c.selectionRefreshMeters),
                HorizonMarginRad = FloatSafetyRad,
            };
        }
    }

    /// <summary>
    /// 큐브스피어 쿼드트리의 분할 판정. 상태가 없는 순수 함수라 EditMode 에서 그대로 테스트한다.
    /// 카메라 위치(행성 로컬)만으로 "지금 그려야 할 잎 청크 집합"을 정한다. 카메라 방향은 쓰지 않아 고개를 돌려도 청크가 바뀌지 않는다.
    /// </summary>
    public static class ChunkLod
    {
        /// <summary>깊이 d 청크의 한 변 길이(m, 큐브 면 중심선 기준 호 길이). 깊이가 하나 늘 때마다 정확히 절반이다.</summary>
        public static double NominalSize(int depth, double radius) => radius * (Math.PI * 0.5) / (1 << depth);

        /// <summary>카메라가 반지름 radius 의 구 바깥 cameraDistance 에 있을 때, 카메라에서 보이는 구면 영역의 반각(라디안). 구 안이면 π.</summary>
        public static double HorizonAngle(double cameraDistance, double radius)
        {
            if (cameraDistance <= radius) return Math.PI;
            return Math.Acos(radius / cameraDistance);
        }

        /// <summary>
        /// 선택(컬링)에 쓰는 지평선 반각(라디안): 선택한 카메라 위치에서 RefreshMeters 이내로 어디로 움직여도(재선택 전까지)
        /// 그 위치에서 보이는 구면 영역이 전부 들어오도록, 가장 높이 올라간 위치의 지평선 반각 acos(R/(|cam|+refresh))에
        /// 옆으로 움직여 카메라 방향이 바뀌는 최대 각도 asin(refresh/|cam|)와 작은 여유를 더한다.
        /// (위로 움직이는 몫과 옆으로 움직이는 몫을 둘 다 최대로 겹쳐 쓰는 보수적 상한이다)
        /// </summary>
        public static double CullHorizon(double cameraDistance, in LodSettings s)
        {
            double refresh = s.RefreshMeters;
            double lateral = refresh > 0.0 ? Math.Asin(Math.Min(1.0, refresh / Math.Max(cameraDistance, s.Radius))) : 0.0;
            return HorizonAngle(cameraDistance + refresh, s.Radius) + lateral + s.HorizonMarginRad;
        }

        /// <summary>청크 중심의 구 위 위치와, 중심 방향에서 네 모서리까지 가장 먼 각도(원뿔 반각, 라디안)</summary>
        public static void NodeBounds(ChunkId id, out double cx, out double cy, out double cz, out double coneAngle)
        {
            CubeSphere.CenterDirection(id, out cx, out cy, out cz);
            CubeSphere.UvRange(id, out double u0, out double v0, out double u1, out double v1);
            double minDot = 1.0;
            for (int k = 0; k < 4; k++)
            {
                CubeSphere.Direction(id.Face, (k & 1) == 0 ? u0 : u1, (k & 2) == 0 ? v0 : v1, out double x, out double y, out double z);
                double dot = x * cx + y * cy + z * cz;
                if (dot < minDot) minDot = dot;
            }
            coneAngle = Math.Acos(Math.Max(-1.0, Math.Min(1.0, minDot)));
        }

        /// <summary>카메라(행성 로컬 위치)에 대해 지금 그려야 할 잎 청크들을 leaves 에 채운다. (이전 내용은 지운다)</summary>
        public static void Select(Vector3 cameraLocal, in LodSettings s, List<ChunkId> leaves)
        {
            leaves.Clear();
            double camX = cameraLocal.x, camY = cameraLocal.y, camZ = cameraLocal.z;
            double camDist = Math.Sqrt(camX * camX + camY * camY + camZ * camZ);
            double horizon = s.HorizonCull ? CullHorizon(camDist, s) : double.MaxValue;
            double invDist = camDist > 1e-9 ? 1.0 / camDist : 0.0;
            for (int face = 0; face < CubeSphere.FaceCount; face++)
            {
                Visit(new ChunkId(face, 0, 0, 0), camX, camY, camZ, camX * invDist, camY * invDist, camZ * invDist, horizon, s, leaves);
            }
        }

        static void Visit(ChunkId id, double camX, double camY, double camZ, double dirX, double dirY, double dirZ,
            double horizon, in LodSettings s, List<ChunkId> leaves)
        {
            NodeBounds(id, out double cx, out double cy, out double cz, out double cone);

            if (s.HorizonCull)
            {
                double dot = cx * dirX + cy * dirY + cz * dirZ;
                double angle = Math.Acos(Math.Max(-1.0, Math.Min(1.0, dot)));
                if (angle - cone > horizon) return; // 청크 전체가 지평선 너머
            }

            bool split;
            if (id.Depth < s.MinDepth)
            {
                split = true;
            }
            else if (id.Depth >= s.MaxDepth)
            {
                split = false;
            }
            else
            {
                double dx = cx * s.Radius - camX, dy = cy * s.Radius - camY, dz = cz * s.Radius - camZ;
                double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                split = d < s.SplitFactor * NominalSize(id.Depth, s.Radius);
            }

            if (!split)
            {
                leaves.Add(id);
                return;
            }
            for (int q = 0; q < 4; q++)
            {
                Visit(id.Child(q), camX, camY, camZ, dirX, dirY, dirZ, horizon, s, leaves);
            }
        }
    }

    /// <summary>
    /// 화면에 올라간 청크(활성)와 그려야 할 청크(목표)를 맞춰 가는 계획. GameObject 를 모르는 순수 로직이라 EditMode 에서 시뮬레이션한다.
    /// 규칙:
    ///  - 목표인데 아직 없는 청크를 가까운 순으로 만든다. 단, 그 자리를 덮는 활성 청크(조상/자손)가 하나도 없어 구멍이 나는 청크는
    ///    예산과 무관하게 즉시 만든다(시작/순간이동). 나머지(더 잘게/더 거칠게 바꾸는 청크)는 프레임당 예산만큼만 만든다.
    ///  - 목표가 아닌 활성 청크는 그 자리를 목표 청크들이 전부 만들어진 뒤에야 내린다. (지평선 밖이라 아무 목표와도 겹치지 않으면 즉시)
    /// 그래서 활성 청크가 보이는 영역을 빈틈없이 덮는 상태가 항상 유지된다. (겹치는 동안은 같은 구 위의 같은 재질이라 눈에 띄지 않는다)
    /// </summary>
    public sealed class ChunkStreamer
    {
        struct Candidate
        {
            public ChunkId Id;
            public bool Urgent;
            public double Distance;
        }

        static readonly Comparison<Candidate> ByPriority = (a, b) =>
        {
            if (a.Urgent != b.Urgent) return a.Urgent ? -1 : 1;
            return a.Distance.CompareTo(b.Distance);
        };

        readonly HashSet<ChunkId> active = new HashSet<ChunkId>();
        readonly Dictionary<ChunkId, int> activeBelow = new Dictionary<ChunkId, int>();
        readonly List<ChunkId> desired = new List<ChunkId>();
        readonly HashSet<ChunkId> desiredSet = new HashSet<ChunkId>();
        readonly Dictionary<ChunkId, int> desiredBelow = new Dictionary<ChunkId, int>();
        readonly Dictionary<ChunkId, int> builtBelow = new Dictionary<ChunkId, int>();
        readonly List<Candidate> candidates = new List<Candidate>();

        public int ActiveCount => active.Count;
        public int DesiredCount => desired.Count;
        public IReadOnlyCollection<ChunkId> Active => active;
        public IReadOnlyList<ChunkId> Desired => desired;

        /// <summary>목표인데 아직 만들어지지 않은 청크 수 (마지막 PlanBuilds 이후)</summary>
        public int MissingCount { get; private set; }

        public bool IsActive(ChunkId id) => active.Contains(id);

        public void SetDesired(List<ChunkId> leaves)
        {
            desired.Clear();
            desired.AddRange(leaves);
            desiredSet.Clear();
            for (int i = 0; i < desired.Count; i++) desiredSet.Add(desired[i]);
        }

        /// <summary>자기 자신이나 조상이 활성이거나, 자손이 하나라도 활성이면 그 자리는 이미 덮여 있다.</summary>
        public bool IsCovered(ChunkId id)
        {
            if (active.Contains(id)) return true;
            ChunkId p = id;
            while (p.Depth > 0)
            {
                p = p.Parent;
                if (active.Contains(p)) return true;
            }
            return activeBelow.TryGetValue(id, out int n) && n > 0;
        }

        /// <summary>
        /// 이번 프레임에 만들 청크를 output 에 채운다. budget 은 "구멍이 아닌" 청크의 상한이다.
        /// 구멍 = 지금 카메라에서 실제로 보이는(지평선 안쪽) 영역인데 아직 어떤 활성 청크도 덮지 않은 청크.
        /// (선택은 지평선에 여유를 두고 하므로, 아직 안 보이는 가장자리 청크는 구멍이 아니라 예산 안에서 미리 만든다)
        /// radius 는 정렬(카메라와의 거리)과 지평선 판정에 쓴다.
        /// </summary>
        public void PlanBuilds(Vector3 cameraLocal, double radius, int budget, List<ChunkId> output, out int urgentCount)
        {
            output.Clear();
            candidates.Clear();
            double camDist = Math.Sqrt((double)cameraLocal.x * cameraLocal.x + (double)cameraLocal.y * cameraLocal.y + (double)cameraLocal.z * cameraLocal.z);
            double horizon = ChunkLod.HorizonAngle(camDist, radius);
            double invDist = camDist > 1e-9 ? 1.0 / camDist : 0.0;
            double dirX = cameraLocal.x * invDist, dirY = cameraLocal.y * invDist, dirZ = cameraLocal.z * invDist;

            for (int i = 0; i < desired.Count; i++)
            {
                ChunkId id = desired[i];
                if (active.Contains(id)) continue;
                ChunkLod.NodeBounds(id, out double x, out double y, out double z, out double cone);
                double dx = x * radius - cameraLocal.x, dy = y * radius - cameraLocal.y, dz = z * radius - cameraLocal.z;
                double angle = Math.Acos(Math.Max(-1.0, Math.Min(1.0, x * dirX + y * dirY + z * dirZ)));
                bool visibleNow = angle - cone <= horizon;
                candidates.Add(new Candidate { Id = id, Urgent = visibleNow && !IsCovered(id), Distance = dx * dx + dy * dy + dz * dz });
            }
            MissingCount = candidates.Count;
            candidates.Sort(ByPriority);

            urgentCount = 0;
            int normal = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (candidates[i].Urgent)
                {
                    output.Add(candidates[i].Id);
                    urgentCount++;
                }
                else if (normal < budget)
                {
                    output.Add(candidates[i].Id);
                    normal++;
                }
            }
        }

        public void MarkBuilt(ChunkId id)
        {
            if (!active.Add(id)) return;
            ChunkId p = id;
            while (p.Depth > 0)
            {
                p = p.Parent;
                activeBelow.TryGetValue(p, out int n);
                activeBelow[p] = n + 1;
            }
        }

        public void MarkRetired(ChunkId id)
        {
            if (!active.Remove(id)) return;
            ChunkId p = id;
            while (p.Depth > 0)
            {
                p = p.Parent;
                if (activeBelow.TryGetValue(p, out int n))
                {
                    if (n <= 1) activeBelow.Remove(p);
                    else activeBelow[p] = n - 1;
                }
            }
        }

        /// <summary>지금 내려도 되는 활성 청크를 output 에 채운다. (그 자리를 목표 청크들이 이미 전부 덮고 있거나, 아무 목표와도 겹치지 않는 것)</summary>
        public void CollectRetirable(List<ChunkId> output)
        {
            output.Clear();
            desiredBelow.Clear();
            builtBelow.Clear();
            for (int i = 0; i < desired.Count; i++)
            {
                ChunkId leaf = desired[i];
                bool built = active.Contains(leaf);
                ChunkId p = leaf;
                while (p.Depth > 0)
                {
                    p = p.Parent;
                    desiredBelow.TryGetValue(p, out int n);
                    desiredBelow[p] = n + 1;
                    if (built)
                    {
                        builtBelow.TryGetValue(p, out int b);
                        builtBelow[p] = b + 1;
                    }
                }
            }

            foreach (ChunkId c in active)
            {
                if (desiredSet.Contains(c)) continue;

                // 합치는 경우: 목표 청크가 c 의 조상 -> 그 조상이 만들어졌을 때만
                bool underDesired = false;
                ChunkId p = c;
                while (p.Depth > 0)
                {
                    p = p.Parent;
                    if (!desiredSet.Contains(p)) continue;
                    underDesired = true;
                    if (active.Contains(p)) output.Add(c);
                    break;
                }
                if (underDesired) continue;

                // 쪼개는 경우: 목표 청크들이 c 의 자손 -> 전부 만들어졌을 때만. 겹치는 목표가 없으면 바로 내린다.
                if (!desiredBelow.TryGetValue(c, out int total) || total == 0)
                {
                    output.Add(c);
                }
                else
                {
                    builtBelow.TryGetValue(c, out int built);
                    if (built == total) output.Add(c);
                }
            }
        }
    }
}
