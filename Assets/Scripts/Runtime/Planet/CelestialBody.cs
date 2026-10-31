using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 구형 천체(행성, 이후 소행성)의 공통 기반. "세계에 행성이 하나뿐"이라는 가정을 걷어 내기 위한 추상 클래스다.
    ///  - 반지름/표면 중력/중심 위치와 구면 기하 도우미(UpAt, GravityAt, SurfacePointBelow, SurfaceDistance)를 제공한다.
    ///  - 활성화된 모든 천체는 static All 에 등록된다. Nearest 는 점에서 가장 가까운 천체를 찾는다.
    ///  - 천체가 자전/공전으로 움직이면 Moved(delta)로 알린다. 건물·전선·착지한 파편은 천체의 자식이라 자동으로 따라가고,
    ///    자식이 아닌 것(플레이어, 낙하 중인 파편)은 이 이벤트로 따라 움직인다.
    /// </summary>
    public abstract class CelestialBody : MonoBehaviour
    {
        static readonly List<CelestialBody> Bodies = new List<CelestialBody>();

        /// <summary>활성화된 모든 천체 (OnEnable 에 등록, OnDisable 에 제거)</summary>
        public static IReadOnlyList<CelestialBody> All => Bodies;

        /// <summary>표시 이름 (HUD/로켓 목적지 선택 등). 행성은 '행성', 소행성은 '소행성 L1' ~ 'L3' · 'H1' ~ 'H2'</summary>
        public abstract string BodyName { get; }

        /// <summary>UI 에 보이는 이름 (2차 7단계, 10단계 UI 용). <see cref="BodyName"/> 과 같은 값이다 - UI 코드는 이쪽을 쓴다.</summary>
        public string DisplayName => BodyName;

        /// <summary>반지름 (m)</summary>
        public abstract float Radius { get; }

        /// <summary>실제 지표 충돌체의 동일성. 천체 자식인 건물/적의 콜라이더와 구분한다.</summary>
        public virtual Collider SurfaceCollider => null;

        /// <summary>표면 중력 가속도 (m/s²). 중력은 항상 천체 중심 방향.</summary>
        public abstract float Gravity { get; }

        public Vector3 Center => transform.position;

        /// <summary>
        /// 천체 중심 (월드, double). 기본은 transform 위치이고, 공전하는 소행성은 float transform(원점에서 12000m 떨어지면 한 칸 1mm)이 아니라 해석식 double 값을 돌려준다.
        /// 우주선처럼 먼 거리를 움직이는 것이 천체까지의 거리를 잴 때 쓴다 (3차 2단계).
        /// </summary>
        public virtual DVec3 CenterExact => DVec3.From(transform.position);

        /// <summary>
        /// 천체에 고정된 월드 점 worldPoint 의 지금 월드 속도 (m/s): 행성은 자전(각속도 x 중심에서의 위치), 소행성은 공전(해석식 중심의 시간 변화). 정지한 천체는 0.
        /// 우주선이 천체 근처에서 속도를 '지표 기준'으로 재고 그 값으로 감속 · 착륙 판정을 하는 데 쓴다 (3차 2단계).
        /// </summary>
        public virtual Vector3 VelocityAt(DVec3 worldPoint) => Vector3.zero;

        /// <summary>
        /// 이 프레임에 천체가 움직인 강체 변환: 이전 포즈의 월드 점을 새 포즈의 월드 점으로 옮기는 행렬(회전 + 이동, 스케일 없음).
        /// 구독자는 <c>delta.MultiplyPoint3x4(위치)</c>, <c>delta.MultiplyVector(방향/속도)</c>, <c>delta.rotation * 회전</c> 으로 따라 움직인다.
        /// </summary>
        public event Action<Matrix4x4> Moved;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Bodies.Clear();

        protected virtual void OnEnable()
        {
            if (!Bodies.Contains(this)) Bodies.Add(this);
        }

        protected virtual void OnDisable()
        {
            Bodies.Remove(this);
        }

        /// <summary>천체가 움직였음을 알린다. delta = (새 포즈의 localToWorld) × (이전 포즈의 worldToLocal).</summary>
        protected void NotifyMoved(Matrix4x4 delta)
        {
            Moved?.Invoke(delta);
        }

        /// <summary>
        /// 천체를 새 포즈로 옮기고 delta 를 계산해 Moved 로 알린다. (자전 = 같은 위치에서 회전만, 공전 = 위치도 변경)
        /// 스케일은 건드리지 않으며 delta 에도 넣지 않는다.
        /// </summary>
        protected void MoveTo(Vector3 position, Quaternion rotation)
        {
            Vector3 oldPosition = transform.position;
            Quaternion oldRotation = transform.rotation;
            transform.SetPositionAndRotation(position, rotation);

            // 새 localToWorld × 이전 worldToLocal 을 강체 항으로 푼 것: 회전 = 새 회전 × 이전 회전⁻¹, 이동 = 새 위치 − 회전 × 이전 위치
            Quaternion dq = transform.rotation * Quaternion.Inverse(oldRotation);
            Vector3 dp = transform.position - dq * oldPosition;
            NotifyMoved(Matrix4x4.TRS(dp, dq, Vector3.one));
            Physics.SyncTransforms(); // 자식 콜라이더가 한 프레임 늦게 따라오지 않도록
        }

        /// <summary>해당 위치에서의 '위'(중심에서 바깥쪽)</summary>
        public Vector3 UpAt(Vector3 position) => SphereMath.DirectionFromCenter(position, Center);

        /// <summary>해당 위치에서의 중력 가속도 벡터(중심 방향)</summary>
        public Vector3 GravityAt(Vector3 position) => -UpAt(position) * Gravity;

        /// <summary>해당 위치 바로 아래(중심 방향)의 지표 점</summary>
        public Vector3 SurfacePointBelow(Vector3 position) => SphereMath.SurfacePoint(position, Center, Radius);

        /// <summary>지표 점으로부터 거리(지표를 따라)</summary>
        public float SurfaceDistance(Vector3 a, Vector3 b) => SphereMath.SurfaceDistance(a, b, Center, Radius);

        /// <summary>
        /// 점에서 표면까지의 부호 있는 거리(m): 중심까지 거리 − 반지름. 표면 위는 +, 천체 안쪽은 −.
        /// 안쪽 점이 그 천체에 속하도록 부호를 유지한다.
        /// </summary>
        public float SignedDistanceToSurface(Vector3 point) => (point - Center).magnitude - Radius;

        /// <summary>점에서 표면까지 거리가 가장 짧은 천체. 천체가 하나도 없으면 null. 같으면 먼저 등록된 쪽.</summary>
        public static CelestialBody Nearest(Vector3 point)
        {
            CelestialBody best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < Bodies.Count; i++)
            {
                CelestialBody b = Bodies[i];
                if (b == null) continue;
                float d = b.SignedDistanceToSurface(point);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = b;
                }
            }
            return best;
        }

        /// <summary>광선과 모든 천체의 교점 중 가장 가까운 것. 건설 조준/전선 미리보기가 쓴다.</summary>
        public static bool RaycastNearest(Ray ray, out CelestialBody body, out float distance)
        {
            body = null;
            distance = 0f;
            float best = float.MaxValue;
            for (int i = 0; i < Bodies.Count; i++)
            {
                CelestialBody b = Bodies[i];
                if (b == null) continue;
                if (SphereMath.RaySphere(ray, b.Center, b.Radius, out float t) && t < best)
                {
                    best = t;
                    body = b;
                    distance = t;
                }
            }
            return body != null;
        }
    }
}
