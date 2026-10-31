using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    public readonly struct NavObstacle
    {
        public readonly Vector3 LocalDirection;
        public readonly float Radius;
        public NavObstacle(Vector3 localDirection, float radius)
        {
            LocalDirection = SurfaceNav.Unit(localDirection);
            Radius = radius > 0f && !float.IsInfinity(radius) ? radius : 0f;
        }
        internal NavObstacle(NavObstacle source, float radius)
        {
            // 계획용 수치 여유를 더할 때 중심을 다시 float 정규화해 다른 원으로 바꾸지 않는다.
            LocalDirection = source.LocalDirection;
            Radius = radius > 0f && !float.IsInfinity(radius) ? radius : 0f;
        }
    }

    /// <summary>A* 배열과 이진 heap. 같은 작업 공간을 다시 쓰면 경로 탐색 중 할당하지 않는다.</summary>
    public sealed class NavWorkspace
    {
        internal Vector3[] Points = Array.Empty<Vector3>();
        internal double[] G = Array.Empty<double>(), F = Array.Empty<double>();
        internal int[] Parent = Array.Empty<int>(), Heap = Array.Empty<int>(), HeapPosition = Array.Empty<int>(), Trace = Array.Empty<int>();
        internal byte[] State = Array.Empty<byte>();
        internal bool[] Blocked = Array.Empty<bool>();
        internal int HeapCount;

        internal void Prepare(int count)
        {
            if (Points.Length < count)
            {
                Points = new Vector3[count]; G = new double[count]; F = new double[count];
                Parent = new int[count]; Heap = new int[count]; HeapPosition = new int[count]; Trace = new int[count];
                State = new byte[count]; Blocked = new bool[count];
            }
            Array.Clear(State, 0, count);
            HeapCount = 0;
        }

        bool Earlier(int a, int b) => F[a] < F[b] || (F[a] == F[b] && a < b);
        internal void PushOrDecrease(int node)
        {
            int at;
            if (State[node] == 1) at = HeapPosition[node];
            else { at = HeapCount++; Heap[at] = node; State[node] = 1; }
            while (at > 0)
            {
                int parent = (at - 1) / 2;
                if (!Earlier(node, Heap[parent])) break;
                Heap[at] = Heap[parent]; HeapPosition[Heap[at]] = at; at = parent;
            }
            Heap[at] = node; HeapPosition[node] = at;
        }
        internal int Pop()
        {
            int result = Heap[0], node = Heap[--HeapCount], at = 0;
            while (at * 2 + 1 < HeapCount)
            {
                int child = at * 2 + 1;
                if (child + 1 < HeapCount && Earlier(Heap[child + 1], Heap[child])) child++;
                if (!Earlier(Heap[child], node)) break;
                Heap[at] = Heap[child]; HeapPosition[Heap[at]] = at; at = child;
            }
            if (HeapCount > 0) { Heap[at] = node; HeapPosition[node] = at; }
            State[result] = 2;
            return result;
        }
    }

    /// <summary>천체 로컬 단위 방향만 사용하는 순수 구면 이동·회피·국소 탐색.</summary>
    public static class SurfaceNav
    {
        // 미터 단위의 수치 허용량이며 게임 조정값은 SurfaceNavConfig에 있다.
        internal const float PositionEpsilon = .0001f;

        internal static Vector3 Unit(Vector3 value)
        {
            if (!Finite(value.x) || !Finite(value.y) || !Finite(value.z) || value.sqrMagnitude < 1e-20f) return Vector3.up;
            return DVec3.From(value).Normalized.ToVector3();
        }
        internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static double Angle(DVec3 a, DVec3 b) => Math.Atan2(DVec3.Cross(a, b).Length, DVec3.Dot(a, b));
        public static float ArcDistance(Vector3 a, Vector3 b, float radius)
            => radius > 0f && Finite(radius) ? (float)(Angle(DVec3.From(Unit(a)), DVec3.From(Unit(b))) * radius) : 0f;

        public static Vector3 TangentToward(Vector3 up, Vector3 target, Vector3 fallback)
        {
            DVec3 u = DVec3.From(Unit(up)).Normalized, t = DVec3.From(Unit(target)).Normalized;
            DVec3 tangent = t - u * DVec3.Dot(t, u);
            if (tangent.Length < 1e-10)
            {
                DVec3 f = DVec3.From(fallback);
                tangent = f - u * DVec3.Dot(f, u);
                if (tangent.Length < 1e-10)
                {
                    f = Math.Abs(u.Y) < .9 ? new DVec3(0, 1, 0) : new DVec3(1, 0, 0);
                    tangent = f - u * DVec3.Dot(f, u);
                }
            }
            return tangent.Normalized.ToVector3();
        }

        public static void Advance(ref Vector3 up, ref Vector3 heading, float meters, float radius)
        {
            if (!(radius > 0f) || !Finite(radius) || !Finite(meters)) return;
            DVec3 u = DVec3.From(Unit(up)).Normalized;
            DVec3 h = DVec3.From(TangentToward(up, Unit(up) + heading, heading)).Normalized;
            double angle = meters / (double)radius, c = Math.Cos(angle), s = Math.Sin(angle);
            up = (u * c + h * s).Normalized.ToVector3();
            heading = (h * c - u * s).Normalized.ToVector3();
        }

        /// <summary>짧은 대원 호 전체에서 장애물 중심에 가장 가까운 거리. 끝점만 검사하지 않는다.</summary>
        static double SegmentDistance(DVec3 start, DVec3 end, DVec3 center, double radius)
        {
            double angle = Angle(start, end);
            double best = Math.Min(Angle(start, center), Angle(end, center));
            if (angle < 1e-12) return best * radius;
            DVec3 tangent = end - start * DVec3.Dot(start, end);
            if (tangent.Length < 1e-12) tangent = DVec3.From(TangentToward(start.ToVector3(), end.ToVector3(), Vector3.forward));
            tangent = tangent.Normalized;
            double t = Math.Atan2(DVec3.Dot(center, tangent), DVec3.Dot(center, start));
            if (t < 0) t += Math.PI * 2;
            if (t <= angle)
            {
                DVec3 closest = start * Math.Cos(t) + tangent * Math.Sin(t);
                best = Math.Min(best, Angle(closest, center));
            }
            return best * radius;
        }

        public static bool ClearArc(Vector3 start, Vector3 end, float radius, float agentRadius, float clearance, IReadOnlyList<NavObstacle> obstacles)
        {
            if (!(radius > 0f) || !Finite(radius)) return false;
            DVec3 a = DVec3.From(Unit(start)).Normalized, b = DVec3.From(Unit(end)).Normalized;
            double extra = Math.Max(0, agentRadius) + Math.Max(0, clearance);
            for (int i = 0; obstacles != null && i < obstacles.Count; i++)
            {
                NavObstacle obstacle = obstacles[i];
                double required = Math.Min(Math.PI * radius, obstacle.Radius + extra);
                if (SegmentDistance(a, b, DVec3.From(obstacle.LocalDirection).Normalized, radius) + PositionEpsilon < required) return false;
            }
            return true;
        }

        static Vector3 EndAt(Vector3 up, Vector3 heading, float meters, float radius)
        {
            Advance(ref up, ref heading, meters, radius); return up;
        }

        internal static bool IsOverlapping(Vector3 up, float radius, float agentRadius, float clearance, IReadOnlyList<NavObstacle> obstacles)
            => !ClearArc(up, up, radius, agentRadius, clearance, obstacles);

        /// <summary>외부 생성으로 시작점이 겹쳤을 때만 탈출한다. 초기 겹침은 단조 감소시키고 다른 원에는 들어가지 않는다.</summary>
        internal static bool TryEscape(Vector3 up, Vector3 headingHint, float meters, float radius, float agentRadius, float clearance,
            IReadOnlyList<NavObstacle> obstacles, out Vector3 escaped, out Vector3 escapedHeading)
        {
            escaped = up; escapedHeading = headingHint;
            Vector3 away = Vector3.zero;
            double extra = Math.Max(0, agentRadius) + Math.Max(0, clearance);
            for (int i = 0; i < obstacles.Count; i++)
            {
                NavObstacle obstacle = obstacles[i];
                float distance = ArcDistance(up, obstacle.LocalDirection, radius);
                double overlap = obstacle.Radius + extra - distance;
                if (overlap > PositionEpsilon)
                    away -= TangentToward(up, obstacle.LocalDirection, -headingHint) * (float)overlap;
            }
            if (away.sqrMagnitude < 1e-12f) away = TangentToward(up, up, headingHint);
            away.Normalize();
            DVec3 start = DVec3.From(Unit(up)).Normalized;
            double bestGain = -1;
            for (int candidateIndex = 0; candidateIndex < 16 + obstacles.Count * 2; candidateIndex++)
            {
                Vector3 candidate;
                if (candidateIndex < 16) candidate = Quaternion.AngleAxis(candidateIndex * 22.5f, up) * away;
                else
                {
                    int boundary = candidateIndex - 16;
                    NavObstacle obstacle = obstacles[boundary / 2];
                    if (ArcDistance(up, obstacle.LocalDirection, radius) + PositionEpsilon >= obstacle.Radius + extra) continue;
                    Vector3 toward = TangentToward(up, obstacle.LocalDirection, headingHint);
                    candidate = Vector3.Cross(up, toward).normalized;
                    if ((boundary & 1) != 0) candidate = -candidate;
                }
                Vector3 next = up, nextHeading = candidate;
                Advance(ref next, ref nextHeading, meters, radius);
                DVec3 end = DVec3.From(next).Normalized;
                bool safe = true;
                double gain = 0;
                for (int i = 0; i < obstacles.Count; i++)
                {
                    NavObstacle obstacle = obstacles[i];
                    DVec3 center = DVec3.From(obstacle.LocalDirection).Normalized;
                    double required = obstacle.Radius + extra;
                    double before = Angle(start, center) * radius;
                    double minimum = SegmentDistance(start, end, center, radius);
                    if (before + PositionEpsilon < required)
                    {
                        double after = Angle(end, center) * radius;
                        if (minimum + PositionEpsilon < before || after + PositionEpsilon < before) { safe = false; break; }
                        gain += Math.Max(0, Math.Min(required, after) - before);
                    }
                    else if (minimum + PositionEpsilon < required) { safe = false; break; }
                }
                if (safe && gain > bestGain && gain > PositionEpsilon)
                { bestGain = gain; escaped = next; escapedHeading = nextHeading; }
            }
            return bestGain > 0;
        }

        public static Vector3 ChooseHeading(Vector3 up, Vector3 desired, float radius, float agentRadius, float clearance, float lookahead,
            IReadOnlyList<NavObstacle> obstacles, ref int side)
        {
            up = Unit(up);
            desired = TangentToward(up, up + desired, desired);
            float probe = Math.Max(PositionEpsilon, lookahead);
            Vector3 end = EndAt(up, desired, probe, radius);
            if (ClearArc(up, end, radius, agentRadius, clearance, obstacles)) { side = 0; return desired; }
            int blocker = -1;
            float nearest = float.MaxValue;
            for (int i = 0; obstacles != null && i < obstacles.Count; i++)
            {
                NavObstacle obstacle = obstacles[i];
                if (SegmentDistance(DVec3.From(up).Normalized, DVec3.From(end).Normalized, DVec3.From(obstacle.LocalDirection).Normalized, radius)
                    + PositionEpsilon >= obstacle.Radius + agentRadius + clearance) continue;
                float distance = ArcDistance(up, obstacle.LocalDirection, radius);
                if (distance < nearest) { nearest = distance; blocker = i; }
            }
            if (blocker < 0) return Vector3.zero;
            NavObstacle first = obstacles[blocker];
            Vector3 toward = TangentToward(up, first.LocalDirection, desired);
            double circle = (first.Radius + Math.Max(0, agentRadius) + Math.Max(0, clearance) * 2) / radius;
            double distanceAngle = nearest / radius;
            double beta = Math.Asin(Math.Min(1, Math.Sin(Math.Min(Math.PI * .5, circle)) / Math.Max(1e-12, Math.Sin(distanceAngle))));
            if (side == 0)
            {
                Vector3 left = Quaternion.AngleAxis((float)(beta * Mathf.Rad2Deg), up) * toward;
                Vector3 right = Quaternion.AngleAxis((float)(-beta * Mathf.Rad2Deg), up) * toward;
                side = Vector3.Dot(left, desired) >= Vector3.Dot(right, desired) ? 1 : -1;
            }
            Vector3 candidate = Quaternion.AngleAxis((float)(side * beta * Mathf.Rad2Deg), up) * toward;
            if (ClearArc(up, EndAt(up, candidate, probe, radius), radius, agentRadius, clearance, obstacles)) return candidate;
            // 다른 원도 가까우면 같은 쪽으로 더 크게 돌아본다. 이산 후보는 최종 연속 호 검사로만 채택한다.
            for (int i = 1; i <= 8; i++)
            {
                candidate = Quaternion.AngleAxis(side * i * 22.5f, up) * desired;
                if (ClearArc(up, EndAt(up, candidate, probe, radius), radius, agentRadius, clearance, obstacles)) return candidate;
            }
            return Vector3.zero;
        }

        public static bool FindPath(Vector3 start, Vector3 goal, float radius, float agentRadius, float clearance,
            IReadOnlyList<NavObstacle> obstacles, int gridSize, float spacing, NavWorkspace workspace, List<Vector3> path)
        {
            path.Clear();
            if (workspace == null || !(radius > 0f) || !Finite(radius) || !(spacing > 0f) || !Finite(spacing)) return false;
            start = Unit(start); goal = Unit(goal);
            if (ClearArc(start, goal, radius, agentRadius, clearance, obstacles)) { path.Add(goal); return true; }
            int size = Math.Max(3, Math.Min(129, gridSize));
            if ((size & 1) == 0) size--;
            int half = size / 2, count = size * size, source = half * size + half;
            workspace.Prepare(count);
            Vector3 forward = TangentToward(start, goal, Vector3.forward), right = Vector3.Cross(start, forward).normalized;
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                int index = y * size + x;
                Vector3 offset = right * ((x - half) * spacing) + forward * ((y - half) * spacing);
                Vector3 point = offset.sqrMagnitude > 0 ? EndAt(start, offset.normalized, offset.magnitude, radius) : start;
                workspace.Points[index] = point;
                workspace.Blocked[index] = !ClearArc(point, point, radius, agentRadius, clearance, obstacles);
            }
            if (workspace.Blocked[source]) return false;
            workspace.G[source] = 0; workspace.F[source] = ArcDistance(start, goal, radius); workspace.Parent[source] = -1;
            workspace.PushOrDecrease(source);
            bool inside = ArcDistance(start, goal, radius) <= half * spacing;
            int found = -1;
            while (workspace.HeapCount > 0)
            {
                int current = workspace.Pop(), x = current % size, y = current / size;
                Vector3 point = workspace.Points[current];
                if (inside)
                {
                    if (ArcDistance(point, goal, radius) <= spacing * 1.5f && ClearArc(point, goal, radius, agentRadius, clearance, obstacles))
                    { found = current; break; }
                }
                else if (x == 0 || y == 0 || x == size - 1 || y == size - 1) { found = current; break; }
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || nx >= size || ny < 0 || ny >= size) continue;
                    int next = ny * size + nx;
                    if (workspace.Blocked[next] || workspace.State[next] == 2) continue;
                    Vector3 nextPoint = workspace.Points[next];
                    if (!ClearArc(point, nextPoint, radius, agentRadius, clearance, obstacles)) continue;
                    double cost = workspace.G[current] + ArcDistance(point, nextPoint, radius);
                    if (workspace.State[next] == 1 && cost >= workspace.G[next]) continue;
                    workspace.Parent[next] = current; workspace.G[next] = cost;
                    workspace.F[next] = cost + ArcDistance(nextPoint, goal, radius);
                    workspace.PushOrDecrease(next);
                }
            }
            if (found < 0) return false;
            int traceCount = 0;
            for (int at = found; at != source && at >= 0; at = workspace.Parent[at]) workspace.Trace[traceCount++] = at;
            for (int i = traceCount - 1; i >= 0; i--) path.Add(workspace.Points[workspace.Trace[i]]);
            if (inside) path.Add(goal);
            int read = 0, write = 0;
            Vector3 anchor = start;
            while (read < path.Count)
            {
                int far = path.Count - 1;
                while (far > read && !ClearArc(anchor, path[far], radius, agentRadius, clearance, obstacles)) far--;
                anchor = path[far]; path[write++] = anchor; read = far + 1;
            }
            if (write < path.Count) path.RemoveRange(write, path.Count - write);
            return path.Count > 0;
        }
    }
}
