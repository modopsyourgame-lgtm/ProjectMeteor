using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 구면 위를 걷는 플레이어. Rigidbody 없이 직접 움직이는 키네마틱 컨트롤러.
    ///  - 위쪽은 항상 행성 중심의 반대 방향, 중력은 중심 방향.
    ///  - 걸을 때는 위치를 행성 중심 기준으로 회전시켜(대원 호) 고도를 정확히 유지한다.
    ///  - 행성이 자전하면 같이 돈다(Planet.Rotated 구독).
    ///  - 건물과는 캡슐 침투 해소(ComputePenetration)로 부딪힌다.
    /// </summary>
    public sealed class PlayerController : MonoBehaviour
    {
        const float GroundEpsilon = 0.02f;
        const float CoyoteSeconds = 0.1f;

        [SerializeField] CapsuleCollider body;

        GameManager gm;
        PlayerConfig s;
        Planet planet;
        Vector3 planar;          // 접선 방향 속도 (월드)
        float verticalSpeed;     // 반지름 방향 속도 (위가 +)
        float supportTimer;      // 건물 위에 서 있었던 시간 여유
        bool initialized;
        readonly Collider[] overlaps = new Collider[16];

        public bool IsGrounded { get; private set; }
        public Vector3 Up => transform.up;
        public Vector3 Velocity => planar + transform.up * verticalSpeed;

        /// <summary>발 아래 지표로부터의 높이(m)</summary>
        public float Altitude => planet != null ? (transform.position - planet.Center).magnitude - planet.Radius : 0f;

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
            planet = gm.Planet;
            planet.Rotated += OnPlanetRotated;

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
            if (planet != null) planet.Rotated -= OnPlanetRotated;
        }

        /// <summary>행성이 돈 만큼 같이 돈다. (행성 표면에 서 있는 것처럼 보이게)</summary>
        void OnPlanetRotated(Quaternion q)
        {
            Vector3 c = planet.Center;
            transform.SetPositionAndRotation(c + q * (transform.position - c), q * transform.rotation);
            planar = q * planar;
        }

        /// <summary>주어진 방향의 지표 위에 세운다. (시작 위치 / 텔레포트)</summary>
        public void PlaceOnSurface(Vector3 direction)
        {
            EnsureInit();
            if (!initialized) return;
            Vector3 up = direction.normalized;
            transform.SetPositionAndRotation(
                planet.Center + up * planet.Radius,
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
            if (!initialized || dt <= 0f) return;

            Vector3 center = planet.Center;
            Vector3 pos = transform.position;
            Vector3 radial = pos - center;
            float dist = radial.magnitude;
            Vector3 up = dist > 1e-4f ? radial / dist : Vector3.up;
            float altitude = dist - planet.Radius;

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
            float g = planet.Gravity;
            bool onPlanet = altitude <= GroundEpsilon;
            if (IsGrounded && jump)
            {
                verticalSpeed = Mathf.Sqrt(2f * g * s.jumpHeight);
                supportTimer = 0f;
            }
            else if (onPlanet && verticalSpeed <= 0f)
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
                float angle = speed * dt / (planet.Radius + Mathf.Max(altitude, 0f));
                Quaternion q = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, axis);
                up = q * up;
                planar = q * planar;
                rot = q * rot;
            }
            pos = center + up * (planet.Radius + altitude);

            bool supported = ResolveObstacles(ref pos, rot, center);

            // 충돌 해소 뒤의 실제 고도로 지면/지지 상태를 갱신한다.
            Vector3 finalRadial = pos - center;
            float finalDist = finalRadial.magnitude;
            if (finalDist < planet.Radius)
            {
                pos = center + finalRadial / Mathf.Max(finalDist, 1e-4f) * planet.Radius;
                finalDist = planet.Radius;
            }
            bool landed = finalDist - planet.Radius <= GroundEpsilon;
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
