using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 구면 위를 걷는 플레이어. Rigidbody 없이 직접 움직이는 키네마틱 컨트롤러.
    ///  - 위쪽은 항상 지금 서 있는 천체(CurrentBody) 중심의 반대 방향, 중력은 중심 방향.
    ///  - 걸을 때는 위치를 천체 중심 기준으로 회전시켜(대원 호) 고도를 정확히 유지한다.
    ///  - 천체가 자전/공전으로 움직이면 같이 움직인다(CelestialBody.Moved 구독).
    ///  - 건물과는 캡슐 침투 해소(ComputePenetration)로 부딪힌다.
    /// </summary>
    public sealed class PlayerController : MonoBehaviour
    {
        const float GroundEpsilon = 0.02f;
        const float CoyoteSeconds = 0.1f;

        [SerializeField] CapsuleCollider body;

        GameManager gm;
        PlayerConfig s;
        CelestialBody current;
        Vector3 planar;          // 접선 방향 속도 (월드)
        float verticalSpeed;     // 반지름 방향 속도 (위가 +)
        float supportTimer;      // 건물 위에 서 있었던 시간 여유
        bool initialized;
        readonly Collider[] overlaps = new Collider[16];

        public bool IsGrounded { get; private set; }
        public Vector3 Up => transform.up;
        public Vector3 Velocity => planar + transform.up * verticalSpeed;

        /// <summary>지금 서 있는(중력을 받는) 천체. 기본은 행성.</summary>
        public CelestialBody CurrentBody => current;

        /// <summary>발 아래 지표로부터의 높이(m)</summary>
        public float Altitude => current != null ? (transform.position - current.Center).magnitude - current.Radius : 0f;

        void Awake()
        {
            EnsureInit();
        }

        void EnsureInit()
        {
            if (initialized) return;
            gm = GameManager.Instance;
            if (gm == null || gm.Planet == null) return;

            s = gm.Config.player;
            SetBody(gm.Planet);

            if (body != null)
            {
                body.direction = 1; // Y축
                body.height = s.height;
                body.radius = s.radius;
                body.center = new Vector3(0f, s.height * 0.5f, 0f);
            }
            initialized = true;
        }

        void OnDestroy()
        {
            if (current != null) current.Moved -= OnBodyMoved;
        }

        /// <summary>서 있는 천체를 바꾼다. 이동 알림(Moved) 구독도 옮긴다.</summary>
        void SetBody(CelestialBody next)
        {
            if (current == next) return;
            if (current != null) current.Moved -= OnBodyMoved;
            current = next;
            if (current != null) current.Moved += OnBodyMoved;
        }

        /// <summary>천체가 움직인 만큼(delta) 같이 움직인다. (천체 표면에 서 있는 것처럼 보이게) 위치·회전·접선 속도에 적용.</summary>
        void OnBodyMoved(Matrix4x4 delta)
        {
            transform.SetPositionAndRotation(delta.MultiplyPoint3x4(transform.position), delta.rotation * transform.rotation);
            planar = delta.MultiplyVector(planar);
        }

        /// <summary>기본 천체(행성)에서 주어진 방향의 지표 위에 세운다. (시작 위치 / 텔레포트)</summary>
        public void PlaceOnSurface(Vector3 direction)
        {
            EnsureInit();
            if (!initialized) return;
            PlaceOnSurface(gm.Planet, direction);
        }

        /// <summary>지정한 천체의 지표 위에 세운다. direction 은 천체 중심에서 바깥쪽으로 향하는 월드 방향.</summary>
        public void PlaceOnSurface(CelestialBody target, Vector3 direction)
        {
            EnsureInit();
            if (!initialized || target == null) return;
            SetBody(target);
            Vector3 up = direction.normalized;
            transform.SetPositionAndRotation(
                target.Center + up * target.Radius,
                SphereMath.SurfaceRotation(up, Vector3.forward));
            planar = Vector3.zero;
            verticalSpeed = 0f;
            supportTimer = 0f;
            IsGrounded = true;
        }

        void Update()
        {
            EnsureInit();
            if (!initialized) return;

            Vector2 move = Vector2.zero;
            bool jump = false;
            float yaw = 0f;
            if (gm.PlayerControlActive)
            {
                move = GameInput.Move;
                jump = GameInput.JumpPressed;
                yaw = GameInput.Look.x * s.mouseSensitivity;
            }
            Step(Mathf.Min(Time.deltaTime, 0.05f), move, jump, yaw);
        }

        /// <summary>한 프레임 진행. 테스트에서는 입력을 직접 넣어 호출한다.</summary>
        /// <param name="move">x = 오른쪽(D), y = 앞(W)</param>
        /// <param name="yawDeltaDeg">이번 프레임에 오른쪽으로 돌릴 각도</param>
        public void Step(float dt, Vector2 move, bool jump, float yawDeltaDeg)
        {
            EnsureInit();
            if (!initialized || dt <= 0f || current == null) return;

            Vector3 center = current.Center;
            Vector3 pos = transform.position;
            Vector3 radial = pos - center;
            float dist = radial.magnitude;
            Vector3 up = dist > 1e-4f ? radial / dist : Vector3.up;
            float altitude = dist - current.Radius;

            // 자세: 위쪽을 반지름 방향에 맞추고(바라보는 방향은 유지), 마우스 요(yaw)를 더한다.
            Quaternion rot = Quaternion.FromToRotation(transform.up, up) * transform.rotation;
            if (!Mathf.Approximately(yawDeltaDeg, 0f)) rot = Quaternion.AngleAxis(yawDeltaDeg, up) * rot;

            // 수평(접선) 속도
            Vector3 wish = (rot * Vector3.forward) * move.y + (rot * Vector3.right) * move.x;
            if (wish.sqrMagnitude > 1f) wish.Normalize();
            planar = Vector3.ProjectOnPlane(planar, up);
            float accel = IsGrounded ? s.groundAcceleration : s.airAcceleration;
            planar = Vector3.MoveTowards(planar, wish * s.moveSpeed, accel * dt);

            // 수직(반지름) 속도: 점프 / 중력
            float g = current.Gravity;
            bool onSurface = altitude <= GroundEpsilon;
            if (IsGrounded && jump)
            {
                verticalSpeed = Mathf.Sqrt(2f * g * s.jumpHeight);
                supportTimer = 0f;
            }
            else if (onSurface && verticalSpeed <= 0f)
            {
                verticalSpeed = 0f;
            }
            else
            {
                verticalSpeed -= g * dt;
            }

            altitude += verticalSpeed * dt;
            if (altitude < 0f)
            {
                altitude = 0f;
                if (verticalSpeed < 0f) verticalSpeed = 0f;
            }

            // 접선 이동: 대원 호를 따라 회전시켜 고도를 유지한다. 방향/자세도 같은 회전으로 평행 이동.
            float speed = planar.magnitude;
            if (speed > 1e-4f)
            {
                Vector3 dir = planar / speed;
                Vector3 axis = Vector3.Cross(up, dir);
                float angle = speed * dt / (current.Radius + Mathf.Max(altitude, 0f));
                Quaternion q = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, axis);
                up = q * up;
                planar = q * planar;
                rot = q * rot;
            }
            pos = center + up * (current.Radius + altitude);

            bool supported = ResolveObstacles(ref pos, rot, center);

            // 충돌 해소 뒤의 실제 고도로 지면/지지 상태를 갱신한다.
            Vector3 finalRadial = pos - center;
            float finalDist = finalRadial.magnitude;
            if (finalDist < current.Radius)
            {
                pos = center + finalRadial / Mathf.Max(finalDist, 1e-4f) * current.Radius;
                finalDist = current.Radius;
            }
            bool landed = finalDist - current.Radius <= GroundEpsilon;
            if (landed && verticalSpeed < 0f) verticalSpeed = 0f;
            if (supported)
            {
                supportTimer = CoyoteSeconds;
                if (verticalSpeed < 0f) verticalSpeed = 0f;
            }
            else
            {
                supportTimer = Mathf.Max(0f, supportTimer - dt);
            }
            IsGrounded = landed || supportTimer > 0f;

            transform.SetPositionAndRotation(pos, rot);
        }

        /// <summary>건물 콜라이더와 겹치면 밀어낸다. 건물 위에 올라섰으면 true.</summary>
        bool ResolveObstacles(ref Vector3 pos, Quaternion rot, Vector3 center)
        {
            if (body == null) return false;
            bool supported = false;

            for (int iter = 0; iter < 3; iter++)
            {
                Vector3 u = SphereMath.DirectionFromCenter(pos, center);
                Vector3 p0 = pos + u * s.radius;
                Vector3 p1 = pos + u * (s.height - s.radius);
                int n = Physics.OverlapCapsuleNonAlloc(p0, p1, s.radius, overlaps, ~0, QueryTriggerInteraction.Ignore);

                bool pushed = false;
                for (int i = 0; i < n; i++)
                {
                    Collider c = overlaps[i];
                    if (c == body || c.GetComponentInParent<Building>() == null) continue;

                    if (Physics.ComputePenetration(body, pos, rot, c, c.transform.position, c.transform.rotation,
                            out Vector3 pushDir, out float pushDist))
                    {
                        pos += pushDir * pushDist;
                        pushed = true;
                        if (Vector3.Dot(pushDir, u) > 0.5f) supported = true;
                        else if (Vector3.Dot(planar, pushDir) < 0f) planar -= Vector3.Project(planar, pushDir);
                    }
                }
                if (!pushed) break;
            }
            return supported;
        }
    }
}
