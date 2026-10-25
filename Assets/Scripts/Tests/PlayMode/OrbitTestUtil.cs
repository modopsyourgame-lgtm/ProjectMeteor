using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 소행성 테스트 공용 도구 (2차 7단계): 위치 표본에서 궤도 주기 · 궤도면 법선을 '실측'하는 계산과 float 한 칸 크기.
    /// 측정은 소행성의 실제 transform 위치(float)에서 한다 (해석식을 그대로 되묻지 않는다).
    /// </summary>
    public static class OrbitTestUtil
    {
        public static V3d D(DVec3 v) => new V3d(v.X, v.Y, v.Z);

        public static double AngleDeg(V3d a, V3d b) => Math.Atan2(V3d.Cross(a, b).Length, V3d.Dot(a, b)) * 180.0 / Math.PI;

        /// <summary>float 한 칸(ULP)의 크기</summary>
        public static double FloatUlp(float x)
        {
            int bits = BitConverter.SingleToInt32Bits(Mathf.Abs(x));
            return BitConverter.Int32BitsToSingle(bits + 1) - (double)Mathf.Abs(x);
        }

        /// <summary>쿼터니언 q 의 역회전을 double 로 적용 (카메라 월드 -> 카메라 공간)</summary>
        public static V3d RotateInverse(Quaternion q, V3d v)
        {
            var u = new V3d(-q.x, -q.y, -q.z); // 켤레 쿼터니언의 벡터부
            V3d t = V3d.Cross(u, v) * 2.0;
            return v + t * q.w + V3d.Cross(u, t);
        }

        /// <summary>
        /// 소행성 로컬 좌표(= 소행성 루트 아래 자식 체인의 로컬 TRS 를 곱한 값, float 로 작은 수라 정확하다)에서 본 transform 의 점. 소행성은 회전하지 않으므로 월드 정확한 위치는 소행성 중심(double) + 이 값이다.
        /// </summary>
        public static Vector3 ToAsteroidLocal(Transform asteroidRoot, Transform part, Vector3 partLocalPoint)
        {
            Matrix4x4 acc = Matrix4x4.identity;
            Transform t = part;
            while (t != null && t != asteroidRoot)
            {
                acc = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale) * acc;
                t = t.parent;
            }
            return acc.MultiplyPoint3x4(partLocalPoint);
        }

        /// <summary>위치 벡터 세 성분의 float 한 칸을 합한 값: 이 값이 클수록 float 양자화가 큰 자리다 (좌표 성분이 클수록 칸이 크다)</summary>
        public static double UlpSum(V3d p) => FloatUlp((float)p.X) + FloatUlp((float)p.Y) + FloatUlp((float)p.Z);

        /// <summary>
        /// 위치 표본(시각 초, 행성 중심에 대한 상대 위치)에서 궤도 주기를 잰다: 첫 표본과 궤도 평면 안에서 각도를 펼쳐(unwrap) 360도가 되는 시각을 선형 보간으로 구한다.
        /// 표본이 한 바퀴를 덮지 못하면 NaN. planeNormal 은 표본으로 구한 궤도 법선(진행 방향 오른손 법칙)이다.
        /// </summary>
        public static double MeasurePeriod(IList<double> times, IList<V3d> relative, out V3d planeNormal)
        {
            planeNormal = new V3d(0, 0, 0);
            if (times.Count < 4) return double.NaN;
            V3d p0 = relative[0];
            // 첫 표본에서 60도 이상 벌어진 표본으로 궤도 평면의 법선을 정한다
            int k = -1;
            for (int i = 1; i < relative.Count; i++)
            {
                if (AngleDeg(p0, relative[i]) >= 60.0) { k = i; break; }
            }
            if (k < 0) return double.NaN;
            planeNormal = V3d.Cross(p0, relative[k]).Normalized;
            V3d e1 = p0.Normalized;
            V3d e2 = V3d.Cross(planeNormal, e1);

            double previous = 0.0;
            double twoPi = 2.0 * Math.PI;
            for (int i = 1; i < relative.Count; i++)
            {
                double theta = Math.Atan2(V3d.Dot(relative[i], e2), V3d.Dot(relative[i], e1));
                theta += twoPi * Math.Round((previous - theta) / twoPi);
                if (theta >= twoPi)
                {
                    double f = (twoPi - previous) / (theta - previous);
                    double t = times[i - 1] + f * (times[i] - times[i - 1]);
                    return t - times[0];
                }
                previous = theta;
            }
            return double.NaN;
        }

        /// <summary>주기를 재는 데 쓰는 위치 표본 묶음</summary>
        public sealed class Samples
        {
            public readonly List<double> Times = new List<double>();
            public readonly List<V3d> Relative = new List<V3d>();

            public void Add(double playTime, Vector3 worldPosition, Vector3 planetCenter)
            {
                Times.Add(playTime);
                Relative.Add(V3d.From(worldPosition) - V3d.From(planetCenter));
            }

            public double Period(out V3d normal) => MeasurePeriod(Times, Relative, out normal);
        }
    }

    /// <summary>운석이 소행성에 닿는지 독립 구현(촘촘한 시간 표본)으로 구한 정답</summary>
    public sealed class CourseTruth
    {
        public double MinDistance;       // 창 안에서 두 중심의 최소 거리
        public bool Hit;                 // 거리가 반지름 합 이하가 된 적이 있다
        public double HitTime;           // 처음 닿은 PlayTime
        public V3d ContactDirection;     // 접촉 순간 소행성 중심에서 운석 중심으로 향하는 단위 방향 (월드 = 소행성 로컬: 소행성은 회전하지 않는다)
    }

    /// <summary>운석 낙하 코스를 만들고 정답을 구하는 도구 (게임 코드와 독립: 운석은 행성 중심으로 곧게 등속, 소행성은 해석 궤도)</summary>
    public static class AsteroidCourse
    {
        /// <summary>운석이 spawnTime 에 spawn 위치에서 행성 중심으로 fallSpeed 로 곧게 떨어질 때, [spawnTime, spawnTime + window] 에서 소행성(해석 궤도)과의 거리를 2ms 간격으로 훑는다.</summary>
        public static CourseTruth Scan(Asteroid asteroid, Vector3 planetCenter, V3d spawn, double fallSpeed, double meteorRadius, double spawnTime, double window)
        {
            V3d c = V3d.From(planetCenter);
            V3d offset = spawn - c;
            double distance0 = offset.Length;
            V3d direction = offset * (1.0 / distance0);
            double contact = asteroid.Radius + meteorRadius;
            var truth = new CourseTruth { MinDistance = double.MaxValue };
            const double h = 0.002;
            int n = (int)Math.Ceiling(window / h);
            for (int i = 0; i <= n; i++)
            {
                double t = spawnTime + i * h;
                V3d meteor = c + direction * (distance0 - fallSpeed * (t - spawnTime));
                V3d a = OrbitTestUtil.D(asteroid.ExactCenterAt(t));
                V3d diff = meteor - a;
                double d = diff.Length;
                if (d < truth.MinDistance) truth.MinDistance = d;
                if (!truth.Hit && d <= contact)
                {
                    truth.Hit = true;
                    // 2ms 표본 사이에서 거리가 접촉 거리와 같아지는 시각을 이분법으로 정밀하게 구한다 (표본 간격 x 상대 속도 약 0.13m 만큼 안쪽에서 잡히는 것을 보정)
                    double lo = Math.Max(spawnTime, t - h), hi = t;
                    for (int k = 0; k < 50; k++)
                    {
                        double mid = 0.5 * (lo + hi);
                        V3d mm = c + direction * (distance0 - fallSpeed * (mid - spawnTime));
                        if ((mm - OrbitTestUtil.D(asteroid.ExactCenterAt(mid))).Length <= contact) hi = mid; else lo = mid;
                    }
                    truth.HitTime = hi;
                    truth.ContactDirection = ((c + direction * (distance0 - fallSpeed * (hi - spawnTime))) - OrbitTestUtil.D(asteroid.ExactCenterAt(hi))).Normalized;
                }
            }
            return truth;
        }

        /// <summary>
        /// 소행성이 tNominal 에 있을 위치에서 옆으로 lateral 만큼 비껴 지나가는 직선 낙하의 생성 위치: 운석은 tNominal 에 그 지점(소행성 중심에서 lateral 떨어진 곳)을 지나도록 tNominal - lead 에 위쪽에서 생성된다.
        /// lateral 방향은 소행성 진행 방향을 반지름 방향에 수직으로 투영한 축에서 azimuthDeg 만큼 돌린 방향.
        /// </summary>
        public static Vector3 PassingSpawn(Vector3 planetCenter, Asteroid a, double fallSpeed, double tNominal, double lead, double lateral, double azimuthDeg)
        {
            V3d c = V3d.From(planetCenter);
            V3d p = OrbitTestUtil.D(a.ExactCenterAt(tNominal)) - c;
            V3d radial = p.Normalized;
            V3d velocity = (OrbitTestUtil.D(a.ExactCenterAt(tNominal + 0.5)) - OrbitTestUtil.D(a.ExactCenterAt(tNominal - 0.5))).Normalized;
            V3d e1 = (velocity - radial * V3d.Dot(velocity, radial)).Normalized;
            V3d e2 = V3d.Cross(radial, e1);
            double az = azimuthDeg * Math.PI / 180.0;
            V3d target = p + (e1 * Math.Cos(az) + e2 * Math.Sin(az)) * lateral;
            double startDistance = target.Length + fallSpeed * lead;
            return (c + target.Normalized * startDistance).ToFloat();
        }

        /// <summary>
        /// 소행성 로컬 방향 contactLocal 의 지표 점에 PlayTime tc 에 운석 구가 닿도록 하는 생성 위치 (tc - lead 에 생성): 운석은 행성 중심으로 곧게 떨어지므로
        /// 접촉 순간의 운석 중심(소행성 중심 + 방향 x (소행성 반지름 + 운석 반지름))을 지나는 반지름 방향 직선 위에서 lead 초 전 위치.
        /// 소행성이 회전하지 않아 로컬 방향 = 월드 방향이다. 닿는 점이 상대 운동으로 '진입하는' 쪽인지는 호출하는 쪽이 Scan 으로 확인한다.
        /// </summary>
        public static Vector3 ContactSpawn(Vector3 planetCenter, Asteroid a, double fallSpeed, double meteorRadius, Vector3 contactLocal, double tc, double lead)
        {
            V3d c = V3d.From(planetCenter);
            V3d contactPoint = OrbitTestUtil.D(a.ExactCenterAt(tc)) + V3d.From(contactLocal).Normalized * (a.Radius + meteorRadius);
            V3d offset = contactPoint - c;
            double distance = offset.Length + fallSpeed * lead;
            return (c + offset.Normalized * distance).ToFloat();
        }
    }

    /// <summary>
    /// 실제 Update 루프 검증용 관찰자: LateUpdate(순서 1000)에서 그 프레임이 끝났을 때의 게임 진행 시간과 소행성 위치를 기록한다
    /// (Update 순서 GameManager -200 < Asteroid -50 이 맞으면 같은 프레임의 PlayTime 으로 구한 해석 위치와 transform 이 일치한다).
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class AsteroidFrameProbe : MonoBehaviour
    {
        public sealed class Frame
        {
            public int FrameNumber;
            public double PlayTime;
            public float DeltaTime;
            public Vector3[] Positions;
            public DVec3[] Centers;
        }

        public GameManager Gm;
        public readonly List<Frame> Frames = new List<Frame>();

        void LateUpdate()
        {
            if (Gm == null) return;
            int n = Gm.Asteroids.Count;
            var frame = new Frame
            {
                FrameNumber = Time.frameCount,
                PlayTime = Gm.PlayTime,
                DeltaTime = Time.deltaTime,
                Positions = new Vector3[n],
                Centers = new DVec3[n],
            };
            for (int i = 0; i < n; i++)
            {
                frame.Positions[i] = Gm.Asteroids[i].transform.position;
                frame.Centers[i] = Gm.Asteroids[i].CenterD;
            }
            Frames.Add(frame);
        }
    }
}
