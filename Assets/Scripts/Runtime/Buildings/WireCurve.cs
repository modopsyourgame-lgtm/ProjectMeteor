using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 처진 전선의 모양 (3차 3단계). 두 전선 고정점 사이를 <b>천체 표면을 따라 휘는 호</b>(방향 구면 보간 + 고정점 반지름 선형 보간, 예전 WireView.Fill 과 같다)로 잇고,
    /// 거기서 반지름을 <c>sag x 4t(1-t)</c> 만큼 줄여 아래로 처지게 한다 (<see cref="WireMath.SagAt"/>). 처짐은 <c>min(길이 x wire.sagRatio, 낮은 고정점의 지표 위 높이 - wire.groundClearance)</c> 라
    /// 지표를 뚫지 않는다 (지표 위 높이가 낮고 짧은 전선은 거의 처지지 않는다). 끝점은 고정점 그대로다.
    /// 표시(WireView)와 우클릭 철거 선택(<see cref="WireService.PickWire"/>)이 같은 모양을 쓴다. 천체 반지름 150m 의 소행성에서 100m 직선 현은 표면 아래 약 8.6m 를 지나므로
    /// 직선이 아니라 항상 이 호로 그린다.
    /// </summary>
    public readonly struct WireCurve
    {
        public const int MaxSegments = 200;

        readonly Vector3 center;
        readonly Vector3 start;
        readonly Vector3 end;
        readonly Vector3 da;
        readonly Vector3 db;
        readonly float ra;
        readonly float rb;
        readonly float sag;

        /// <summary>분할 수 (점은 Segments + 1 개)</summary>
        public readonly int Segments;

        /// <summary>처짐 (m): 가운데에서 지표 쪽으로 내려가는 높이</summary>
        public float Sag => sag;

        /// <summary>
        /// 곡선을 만든다. <paramref name="a"/> · <paramref name="b"/> 는 두 고정점의 월드 위치. bodyLocal 이면 곡선 점을 천체 로컬 좌표로(천체의 자식인 LineRenderer 용), 아니면 월드 좌표로 돌려준다.
        /// segmentLength 는 분할 간격(m, 설정 fx.wireSegmentLength).
        /// </summary>
        public WireCurve(CelestialBody body, Vector3 a, Vector3 b, bool bodyLocal, WireConfig wire, float segmentLength)
        {
            Transform bt = body.transform;
            center = bodyLocal ? Vector3.zero : body.Center;
            start = bodyLocal ? bt.InverseTransformPoint(a) : a;
            end = bodyLocal ? bt.InverseTransformPoint(b) : b;
            da = (start - center).normalized;
            db = (end - center).normalized;
            ra = (start - center).magnitude;
            rb = (end - center).magnitude;

            float arc = body.Radius * Mathf.Deg2Rad * SphereMath.AngleBetween(da, db);
            Segments = Mathf.Clamp(Mathf.CeilToInt(arc / Mathf.Max(0.5f, segmentLength)), 1, MaxSegments);

            float lowestHeight = Mathf.Min(ra, rb) - body.Radius;   // 낮은 쪽 고정점의 지표 위 높이
            sag = (float)WireMath.Sag(Vector3.Distance(a, b), lowestHeight, wire.sagRatio, wire.groundClearance);
        }

        /// <summary>i(0..Segments) 번째 점. 끝점(0, Segments)은 고정점 그대로 (처짐 0)</summary>
        public Vector3 Point(int i)
        {
            // 끝점은 단자 좌표 자체를 쓴다. 방향 구면 보간을 거쳐 다시 만들면 작은 각도의
            // Slerp 근사가 반지름 6000m에서 수 cm의 접선 오차로 커져 전선이 단자에서 떨어진다.
            if (i <= 0) return start;
            if (i >= Segments) return end;
            float t = Segments > 0 ? i / (float)Segments : 0f;
            Vector3 dir = Vector3.Slerp(da, db, t).normalized;
            float radius = Mathf.Lerp(ra, rb, t) - (float)WireMath.SagAt(sag, t);
            return center + dir * radius;
        }

        /// <summary>
        /// 시선 광선과 선분 p-q 사이의 가장 짧은 거리 (m). 광선은 앞쪽(t >= 0)만 본다. 선분 위에서 광선에 가장 가까운 점까지 광선을 따라간 거리를 rayDistance 로 돌려준다.
        /// </summary>
        public static float RaySegmentDistance(Ray ray, Vector3 p, Vector3 q, out float rayDistance)
        {
            Vector3 d = ray.direction;
            Vector3 e = q - p;
            Vector3 w = p - ray.origin;
            float dd = Vector3.Dot(d, d);
            float de = Vector3.Dot(d, e);
            float ee = Vector3.Dot(e, e);
            float dw = Vector3.Dot(d, w);
            float ew = Vector3.Dot(e, w);

            // 광선 위의 점 R(t) = o + t d, 선분 위의 점 S(s) = p + s e (0 <= s <= 1): |R - S|^2 를 최소로 하는 (t, s)
            float denom = dd * ee - de * de;
            // 평행하면 선분의 모든 점이 같은 수직 거리를 갖는다. 광선에 가장 가까운 앞쪽 끝을 골라야
            // 선분을 반대로 저장해도 철거 사거리 판정이 같고, 사거리 밖 끝점 때문에 가까운 구간을 놓치지 않는다.
            float s = denom > 1e-9f ? Mathf.Clamp01((de * dw - dd * ew) / denom) : (de < 0f ? 1f : 0f);
            float t = (dw + s * de) / Mathf.Max(dd, 1e-9f);
            if (t < 0f)
            {
                t = 0f;
                s = ee > 1e-9f ? Mathf.Clamp01(-ew / ee) : 0f;
            }
            Vector3 onRay = ray.origin + d * t;
            Vector3 onSegment = p + e * s;
            rayDistance = t;
            return Vector3.Distance(onRay, onSegment);
        }
    }
}
