using System;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 12차 1단계: 발사대 로켓의 지상 표적 호 비행(포물선). 천체 로컬 좌표(m)에서 진행 방향을 <b>최대 회전율로 제한해</b> 부드럽게 돌려 가며 난다:
    /// 발사(상승) -> 완만하게 기울며 정점 -> 표적으로 하강. 고도 프로파일은 출발점에서 표적까지 지표를 따라 잰 거리 S 에 대한 포물선 h(u) = 4·H·u(1-u) + (1-u)·h0
    /// (u = 지금까지 난 호 길이 / (난 길이 + 남은 호 길이), 정점 H = <c>peakRatio</c> x S → 가까우면 낮게 멀면 높게)이고, 지금 고도가 프로파일에서 벗어나면 기울기에 비례 보정을 더한다.
    /// 움직이는 표적은 속도(지수 평균)로 도착 시각만큼 앞선 예측 위치를 겨눈다 (남은 거리가 줄수록 예측이 정확해져 마지막 구간이 보정된다).
    /// 마지막 <c>terminalRange</c> 안에서는 예측 위치로 곧장 향한다 (회전율 한도는 그대로 - 막판에도 급꺾임이 없다). 속도는 일정하다.
    /// 순수 수학이라 시험이 직접 돌린다. 표적 반지름 안으로 들어오면(선분 최근접) 명중이다.
    /// </summary>
    public sealed class ArcFlight
    {
        readonly double speed, peakRatio, maxTurn;
        DVec3 pos, dir;
        double flown, startAltitude, launchElevation, pathLength;
        bool started;
        DVec3 lastTarget, targetVelocity;
        bool hasLast, velocityKnown;

        /// <summary>지금까지 난 호 길이 (지표를 따라, m)</summary>
        public double Flown => flown;
        public Vector3 LocalPosition => pos.ToVector3();
        public Vector3 LocalDirection => dir.ToVector3();
        /// <summary>마지막 스텝의 정점 계획(남은 거리 포함 총 호 길이 x 비율) - 관찰용</summary>
        public double PlannedPeak { get; private set; }

        public ArcFlight(Vector3 localStart, Vector3 localLaunchDirection, double metersPerSecond, double peakRatio, double turnDegreesPerSecond)
        {
            pos = DVec3.From(localStart);
            dir = localLaunchDirection.sqrMagnitude > 1e-12f ? DVec3.From(localLaunchDirection).Normalized : pos.Normalized;
            speed = Math.Max(.1, metersPerSecond);
            this.peakRatio = Math.Max(0, peakRatio);
            maxTurn = Math.Max(1, turnDegreesPerSecond) * Math.PI / 180.0;
        }

        static double Angle(DVec3 a, DVec3 b) => Math.Atan2(DVec3.Cross(a, b).Length, DVec3.Dot(a, b));

        static DVec3 RotateToward(DVec3 from, DVec3 to, double maxRadians)
        {
            double angle = Angle(from, to);
            if (angle <= maxRadians) return to;
            DVec3 axis = DVec3.Cross(from, to);
            if (axis.Length < 1e-12) axis = DVec3.Cross(from, Math.Abs(from.Y) < .9 ? new DVec3(0, 1, 0) : new DVec3(1, 0, 0));
            axis = axis.Normalized;
            double c = Math.Cos(maxRadians), s = Math.Sin(maxRadians);
            DVec3 rotated = from * c + DVec3.Cross(axis, from) * s + axis * (DVec3.Dot(axis, from) * (1 - c));
            return rotated.Normalized;
        }

        /// <summary>
        /// dt 초를 난다. target 은 표적의 현재 천체 로컬 위치(중심), hitRadius 는 명중 반지름(m). 명중하면 true, consumed 는 실제로 쓴 시간(명중 시 dt 보다 짧을 수 있다), hit 는 명중 지점.
        /// </summary>
        public bool Step(double dt, Vector3 target, double hitRadius, out double consumed, out Vector3 hit)
        {
            consumed = dt; hit = default;
            if (!(dt > 0)) { consumed = 0; return false; }
            DVec3 t = DVec3.From(target);
            if (hasLast)
            {
                // 표적 속도: 시간 상수 0.05초의 지수 평균 (프레임 길이와 무관), 첫 표본은 그대로
                DVec3 measured = (t - lastTarget) * (1.0 / dt);
                double alpha = velocityKnown ? 1.0 - Math.Exp(-dt / .05) : 1.0;
                targetVelocity = targetVelocity * (1 - alpha) + measured * alpha;
                velocityKnown = true;
            }
            lastTarget = t; hasLast = true;

            DVec3 up = pos.Normalized;
            double r = pos.Length, ra = t.Length;
            if (!started) { startAltitude = r - ra; launchElevation = Math.Asin(Math.Max(-1, Math.Min(1, DVec3.Dot(dir, up)))); started = true; }
            double dist = (t - pos).Length;
            double lead = Math.Min(dist / speed, 60.0);
            DVec3 aim = t + targetVelocity * lead;
            double aimRadius = aim.Length;
            if (aimRadius < 1) aim = t; else aim = aim * (ra / aimRadius);   // 예측 위치도 표적과 같은 껍질 위에 둔다
            DVec3 au = aim.Normalized;

            double arcRemaining = Angle(up, au) * ra;
            double total = Math.Max(flown + arcRemaining, 1e-3);
            double u = Math.Min(1, Math.Max(0, flown / total));
            double peak = peakRatio * total;
            PlannedPeak = peak;
            double altitude = r - ra;
            double desired = 4 * peak * u * (1 - u) + (1 - u) * startAltitude;
            double slope = (4 * peak * (1 - 2 * u) - startAltitude) / total + (desired - altitude) / (.2 * total + 50);
            slope = Math.Max(-4, Math.Min(4, slope));
            // 기울기 = 고도 변화 / 지표를 따라 간 거리. 고도 h 에서는 같은 진행 거리가 지표로는 ra/r 배만 가므로 (구면) 비행 각도의 탄젠트는 slope x ra / r 이다.
            // 이 보정이 없으면 높이 날수록 고도가 설계보다 빨리 변해 먼 사격(정점 수 km)의 하강이 지표에 너무 일찍 닿는다.
            double elevation = Math.Atan(slope * ra / Math.Max(r, 1.0));
            // 발사 방향(수직 등)에서 포물선 기울기로 한꺼번에 꺾지 않고, 앞부분(난 길이가 전체 호 길이의 12% 또는 40m 에 이를 때까지)에 걸쳐 부드럽게 옮겨 간다
            double blend = Math.Min(1.0, pathLength / Math.Max(40.0, .12 * total));
            blend = blend * blend * (3 - 2 * blend);
            elevation = launchElevation + (elevation - launchElevation) * blend;

            DVec3 tangent = au - up * DVec3.Dot(up, au);
            if (tangent.Length < 1e-9)
            {
                tangent = dir - up * DVec3.Dot(up, dir);
                if (tangent.Length < 1e-9) tangent = DVec3.Cross(up, Math.Abs(up.Y) < .9 ? new DVec3(0, 1, 0) : new DVec3(1, 0, 0));
            }
            tangent = tangent.Normalized;
            DVec3 desiredDir = tangent * Math.Cos(elevation) + up * Math.Sin(elevation);
            double terminalRange = Math.Max(60, speed * .2);
            if (dist <= terminalRange)
            {
                // 호 방향에서 표적 직접 조준으로 한 번에 바꾸지 않고 terminalRange 안에서 서서히 옮긴다 (회전율 한도는 그대로 적용된다)
                DVec3 straight = aim - pos;
                if (straight.Length > 1e-9)
                {
                    double mix = 1.0 - dist / terminalRange;
                    mix = mix * mix * (3 - 2 * mix);
                    desiredDir = (desiredDir * (1 - mix) + straight.Normalized * mix).Normalized;
                }
            }
            dir = RotateToward(dir, desiredDir.Normalized, maxTurn * dt);

            DVec3 next = pos + dir * (speed * dt);
            // 명중: 이번 선분(pos -> next)과 표적 중심의 최근접 거리가 명중 반지름 이하
            DVec3 seg = next - pos;
            double segLen2 = seg.X * seg.X + seg.Y * seg.Y + seg.Z * seg.Z;
            DVec3 w = t - pos;
            double param = segLen2 > 1e-18 ? Math.Max(0, Math.Min(1, DVec3.Dot(w, seg) / segLen2)) : 0;
            DVec3 closest = pos + seg * param;
            if ((t - closest).Length <= hitRadius)
            {
                consumed = dt * param; hit = closest.ToVector3();
                pos = closest;
                return true;
            }
            double newArc = Angle(up, next.Normalized) * ra;
            flown += newArc;
            pathLength += speed * dt;
            pos = next;
            return false;
        }
    }
}
