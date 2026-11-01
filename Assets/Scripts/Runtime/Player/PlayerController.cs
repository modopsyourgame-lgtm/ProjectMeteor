using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 구면 위를 걷는 플레이어. Rigidbody 없이 직접 움직이는 키네마틱 컨트롤러.
    ///  - 위쪽은 항상 지금 서 있는 천체(CurrentBody) 중심의 반대 방향, 중력은 중심 방향.
    ///  - 걸을 때는 위치를 천체 중심 기준으로 회전시켜(대원 호) 고도를 정확히 유지한다.
    ///  - 천체가 자전/공전으로 움직이면 같이 움직인다(CelestialBody.Moved 구독).
    ///    위치/자세/접선 속도는 천체 로컬 좌표로 들고 있다가 천체의 현재 포즈에서 월드 포즈를 매번 다시 계산한다.
    ///    (월드 좌표에 델타를 곱해 가면 반지름 6000m 에서는 프레임마다 반올림 오차가 쌓여 자전 한 시간에 수 m 씩 밀린다)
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
        // 천체 중심에서 플레이어 쪽 단위 방향 (천체 로컬). double 로 들고 있어야 프레임당 0.0005m(=8e-8 라디안, float 한 칸 이하) 같은
        // 작은 걸음이 float 반올림에 먹혀 멈추지 않는다. (월드 transform 은 float 라 위치 양자화 0.5mm 는 남는다)
        double upX, upY = 1.0, upZ;
        float localAlt;          // 지표(반지름 R)로부터 높이. 방향과 높이를 따로 들고 있어야 6000m 에서 float 반올림이 높이를 흔들지 않는다.
        Quaternion localRot;     // 천체 자세 기준 자세
        Vector3 planar;          // 접선 방향 속도 (천체 로컬)
        Vector3 lastWorldPos;    // 마지막으로 우리가 transform 에 쓴 값. 다르면 누군가 직접 옮긴 것이다.
        Quaternion lastWorldRot;
        bool localValid;
        float verticalSpeed;     // 반지름 방향 속도 (위가 +)
        float supportTimer;      // 건물 위에 서 있었던 시간 여유
        bool initialized;
        bool riding;             // 우주선에 타고 있다 (3차 2단계: 2차 8단계에는 로켓이었다)
        bool dead;
        bool flightActive;
        bool flightColliderWasEnabled;
        PlayerCameraRig cameraRig;
        readonly Collider[] overlaps = new Collider[16];

        public bool IsGrounded { get; private set; }

        /// <summary>
        /// 우주선에 타고 있는가 (2차 8단계에는 로켓이었고 3차 2단계에서 우주선이 되었다). 타는 동안 걷기 · 점프 · 중력이 없고(<see cref="Step"/> 은 아무것도 안 한다) 위치와 자세는 우주선이 정한다(<see cref="RideTo"/>),
        /// 시점 회전도 하지 않는다 (마우스는 기체 회전이다). 어느 천체에도 서 있지 않으므로 <see cref="CurrentBody"/> 는 null 이고 충돌체도 꺼진다. 내릴 때 <see cref="EndRide"/>.
        /// </summary>
        public bool IsRiding => riding;

        /// <summary>사망 중에는 관성·중력·충돌을 포함한 이동을 멈춘다. 천체의 자전/공전 추적과 카메라는 유지한다.</summary>
        public void SetDead(bool value)
        {
            dead = value;
            if (value && gm != null && gm.Dev != null) gm.Dev.TrySetFlight(false);
            SyncFlightMode();
            planar = Vector3.zero;
            verticalSpeed = 0;
            supportTimer = 0;
            if (body != null) body.enabled = !dead && !riding && !flightActive;
        }
        public Vector3 Up => transform.up;
        public Vector3 Velocity => (current != null ? current.transform.rotation * planar : planar) + transform.up * verticalSpeed;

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
            cameraRig = GetComponent<PlayerCameraRig>();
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
            localValid = false;
            if (current != null) current.Moved += OnBodyMoved;
        }

        Vector3 LocalUp => new Vector3((float)upX, (float)upY, (float)upZ);

        void SetLocalUp(Vector3 v)
        {
            double x = v.x, y = v.y, z = v.z;
            double len = System.Math.Sqrt(x * x + y * y + z * z);
            if (len < 1e-9) { upX = 0.0; upY = 1.0; upZ = 0.0; return; }
            upX = x / len; upY = y / len; upZ = z / len;
        }

        /// <summary>방향을 단위 축 axis 둘레로 angle(라디안) 만큼 double 로 돌린다. (축은 방향에 수직이라 로드리게스 공식의 마지막 항이 0)</summary>
        void RotateLocalUp(Vector3 axis, float angle)
        {
            double kx = axis.x, ky = axis.y, kz = axis.z;
            double kl = System.Math.Sqrt(kx * kx + ky * ky + kz * kz);
            if (kl < 1e-12) return;
            kx /= kl; ky /= kl; kz /= kl;
            double c = System.Math.Cos(angle), s = System.Math.Sin(angle);
            double cx = ky * upZ - kz * upY, cy = kz * upX - kx * upZ, cz = kx * upY - ky * upX; // k x up
            double dot = kx * upX + ky * upY + kz * upZ;
            double nx = upX * c + cx * s + kx * dot * (1.0 - c);
            double ny = upY * c + cy * s + ky * dot * (1.0 - c);
            double nz = upZ * c + cz * s + kz * dot * (1.0 - c);
            double len = System.Math.Sqrt(nx * nx + ny * ny + nz * nz);
            upX = nx / len; upY = ny / len; upZ = nz / len;
        }

        static bool Same(Vector3 a, Vector3 b) => a.x == b.x && a.y == b.y && a.z == b.z;
        static bool Same(Quaternion a, Quaternion b) => a.x == b.x && a.y == b.y && a.z == b.z && a.w == b.w;

        /// <summary>마지막으로 우리가 쓴 뒤에 transform 이 바뀌었는가 (텔레포트/외부 이동). 연산자 ==(근사 비교)를 쓰지 않는다.</summary>
        bool ExternallyMoved => !localValid || !Same(transform.position, lastWorldPos) || !Same(transform.rotation, lastWorldRot);

        /// <summary>현재 transform 을 천체 로컬 상태로 읽어 둔다.</summary>
        void CaptureLocal()
        {
            Transform bt = current.transform;
            Quaternion inv = Quaternion.Inverse(bt.rotation);
            Vector3 pos = inv * (transform.position - bt.position);
            float dist = pos.magnitude;
            SetLocalUp(dist > 1e-4f ? pos / dist : Vector3.up);
            localAlt = dist - current.Radius;
            localRot = inv * transform.rotation;
            lastWorldPos = transform.position;
            lastWorldRot = transform.rotation;
            localValid = true;
        }

        /// <summary>천체 로컬 상태 + 천체의 현재 포즈 -> 월드 포즈. 누적 없이 매번 새로 계산한다.</summary>
        void ApplyLocal()
        {
            Transform bt = current.transform;
            Quaternion br = bt.rotation;
            transform.SetPositionAndRotation(bt.position + br * (LocalUp * (current.Radius + localAlt)), br * localRot);
            lastWorldPos = transform.position;
            lastWorldRot = transform.rotation;
        }

        /// <summary>천체가 움직였다: 로컬 좌표는 그대로 두고 천체의 새 포즈에서 월드 포즈를 다시 계산한다.</summary>
        void OnBodyMoved(Matrix4x4 delta)
        {
            if (current == null) return;
            if (ExternallyMoved)
            {
                // 누군가 transform 을 직접 옮겨 두었다: 이전 포즈 기준이므로 이번만 델타로 따라간 뒤 로컬 상태를 다시 잡는다.
                transform.SetPositionAndRotation(delta.MultiplyPoint3x4(transform.position), delta.rotation * transform.rotation);
                CaptureLocal();
                return;
            }
            ApplyLocal();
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
            CaptureLocal();
            planar = Vector3.zero;
            verticalSpeed = 0f;
            supportTimer = 0f;
            IsGrounded = true;
        }

        /// <summary>
        /// 플레이어를 다른 천체의 지표 위로 옮긴다 (2차 7단계). 서 있는 천체(CurrentBody)가 바뀌고 이전 천체의 이동 알림 구독은 해제된다.
        /// 8단계 로켓 도착이 이 함수를 쓴다. 지금 게임에는 소행성에 가는 수단이 없어서 테스트가 부른다.
        /// localDirection 은 <b>그 천체 로컬</b> 좌표에서 천체 중심 -> 도착 지점 방향이다 (공전하는 천체는 월드 방향이 시간에 따라 달라지므로 로컬로 받는다).
        /// 속도는 0 이고 발 아래 지표 위(고도 0)에 선다. 도착 직후 상태를 천체 로컬 좌표로 바로 정한다 - 월드 transform 에서 다시 읽으면
        /// 원점에서 12000m 떨어진 소행성에서는 float 한 칸(1mm) 만큼 고도가 흔들려 시작하므로 쓰지 않았다.
        /// </summary>
        public void EnterBody(CelestialBody target, Vector3 localDirection)
        {
            EnterBody(target, localDirection, 0f, Vector3.forward);
        }

        /// <summary>
        /// <see cref="EnterBody(CelestialBody, Vector3)"/> 에 시작 고도와 바라보는 방향을 더한 것 (3차 2단계: 우주선에서 내릴 때 건조소 갑판 위에도 내려야 한다).
        /// altitude 는 지표로부터의 높이(m, 0 이면 지표)이고 0 보다 크면 공중에서 시작해 중력으로 내려선다 (갑판 위에서는 건물 콜라이더가 받친다). worldFacing 은 바라볼 월드 방향(지표 접평면에 투영한다).
        /// </summary>
        public void EnterBody(CelestialBody target, Vector3 localDirection, float altitude, Vector3 worldFacing)
        {
            EnsureInit();
            if (!initialized || target == null) return;
            SetBody(target);
            Transform bt = target.transform;
            Vector3 up = localDirection.sqrMagnitude > 1e-12f ? localDirection.normalized : Vector3.up;
            SetLocalUp(up);
            localAlt = Mathf.Max(0f, altitude);
            localRot = Quaternion.Inverse(bt.rotation) * SphereMath.SurfaceRotation(bt.rotation * up, worldFacing);
            localValid = true;
            planar = Vector3.zero;
            verticalSpeed = 0f;
            supportTimer = 0f;
            IsGrounded = localAlt <= GroundEpsilon;
            ApplyLocal();
        }

        // ── 우주선 탑승 (3차 2단계, 2차 8단계의 로켓 탑승을 이어받았다) ───────────────

        /// <summary>
        /// 우주선에 탄다. 서 있던 천체와의 연결(이동 알림 구독 · 중력)을 끊고 속도를 0 으로 하고 충돌체를 끈다 (우주선이 날아가는 동안 지표에 캡슐이 남지 않게).
        /// 이후 위치와 자세는 <see cref="RideTo"/> 로 매 프레임 정해진다.
        /// </summary>
        public void BeginRide()
        {
            EnsureInit();
            if (!initialized) return;
            riding = true;
            if (gm.Dev != null) gm.Dev.TrySetFlight(false);
            SyncFlightMode();
            SetBody(null);
            planar = Vector3.zero;
            verticalSpeed = 0f;
            supportTimer = 0f;
            IsGrounded = false;
            if (body != null) body.enabled = false;
        }

        /// <summary>탑승 중 월드 위치와 자세를 정한다 (우주선이 매 프레임 조종석 소켓 위치와 기체 자세로 부른다)</summary>
        public void RideTo(Vector3 worldPosition, Quaternion worldRotation)
        {
            if (!riding) return;
            transform.SetPositionAndRotation(worldPosition, worldRotation);
        }

        /// <summary>
        /// 우주선에서 내려 target 천체 위에 선다. localDirection 은 그 천체 로컬의 중심 -> 내리는 지점 방향이고 altitude 는 지표로부터의 시작 높이(건조소 갑판 위면 갑판 높이),
        /// worldFacing 은 바라볼 월드 방향이다 (<see cref="EnterBody(CelestialBody, Vector3, float, Vector3)"/>). 충돌체를 다시 켠다.
        /// </summary>
        public void EndRide(CelestialBody target, Vector3 localDirection, float altitude = 0f, Vector3? worldFacing = null)
        {
            riding = false;
            if (body != null) body.enabled = !dead && !flightActive;
            EnterBody(target, localDirection, altitude, worldFacing ?? Vector3.forward);
        }

        void Update()
        {
            if (SimulationLoop.IsDriving) return;
            SimulateInput(Mathf.Min(Time.deltaTime, 0.05f), true);
        }

        /// <summary>입력 프레임의 첫 스텝만 점프와 마우스 요를 쓰고, 이동은 매 게임 스텝 진행한다.</summary>
        public void SimulateInput(float h, bool firstStep)
        {
            EnsureInit();
            if (!initialized) return;
            SyncFlightMode();
            if (riding || dead) return;   // 우주선이 위치 · 자세를 정하거나 사망 중이면 이동하지 않는다.

            Vector2 move = Vector2.zero;
            bool jump = false;
            float yaw = 0f;
            if (gm.PlayerControlActive)
            {
                move = GameInput.Move;
                jump = firstStep && GameInput.JumpPressed;
                yaw = firstStep ? GameInput.Look.x * s.mouseSensitivity : 0f;
            }
            if (flightActive)
            {
                float ascend = gm.PlayerControlActive ? (GameInput.AscendHeld ? 1f : 0f) - (GameInput.DescendHeld ? 1f : 0f) : 0f;
                StepFlight(h, move, ascend, gm.PlayerControlActive && GameInput.BoostHeld, yaw);
            }
            else Step(h, move, jump, yaw);
        }

        /// <summary>개발 비행의 실제 충돌체 상태를 맞춘다. 사망/탑승 또는 도구 비활성화 때도 즉시 정상 상태로 복구한다.</summary>
        public void SyncFlightMode()
        {
            EnsureInit();
            if (!initialized) return;
            bool desired = !dead && !riding && gm.Dev != null && gm.Dev.FlightEnabled;
            if (desired == flightActive) return;
            if (current != null && ExternallyMoved) CaptureLocal();
            flightActive = desired;
            planar = Vector3.zero;
            verticalSpeed = 0f;
            supportTimer = 0f;
            if (desired)
            {
                if (body != null) { flightColliderWasEnabled = body.enabled; body.enabled = false; }
                IsGrounded = false;
            }
            else
            {
                localAlt = Mathf.Max(0f, localAlt);
                IsGrounded = current != null && localAlt <= GroundEpsilon;
                if (current != null) ApplyLocal();
                if (body != null) body.enabled = flightColliderWasEnabled && !dead && !riding;
            }
        }

        void StepFlight(float dt, Vector2 move, float ascend, bool boost, float yawDeltaDeg)
        {
            if (!(dt > 0f) || float.IsInfinity(dt) || current == null || riding || dead) return;
            if (ExternallyMoved) CaptureLocal();
            Vector3 oldUp = LocalUp;
            Quaternion rot = Quaternion.Normalize(SphereMath.AlignRotation(localRot * Vector3.up, oldUp) * localRot);
            if (!Mathf.Approximately(yawDeltaDeg, 0f)) rot = Quaternion.AngleAxis(yawDeltaDeg, oldUp) * rot;
            float pitch = cameraRig != null ? cameraRig.Pitch : 0f;
            Quaternion view = rot * Quaternion.Euler(-pitch, 0f, 0f);
            Vector3 wish = view * Vector3.forward * move.y + view * Vector3.right * move.x + oldUp * ascend;
            if (wish.sqrMagnitude > 1f) wish.Normalize();
            DevToolsConfig cfg = gm.Config.devTools;
            float speed = cfg.flightSpeed;
            if (!(speed > 0f) || float.IsInfinity(speed)) speed = 0f;
            float boostMultiplier = cfg.flightBoostMultiplier;
            if (!(boostMultiplier > 0f) || float.IsInfinity(boostMultiplier)) boostMultiplier = 1f;
            if (boost) speed *= boostMultiplier;
            Vector3 velocity = wish * speed;
            double radius = current.Radius + (double)localAlt;
            double x = upX * radius + velocity.x * (double)dt;
            double y = upY * radius + velocity.y * (double)dt;
            double z = upZ * radius + velocity.z * (double)dt;
            double distance = System.Math.Sqrt(x * x + y * y + z * z);
            if (distance > 1e-8) { upX = x / distance; upY = y / distance; upZ = z / distance; }
            localAlt = (float)(distance - current.Radius); // 비행은 지표 안쪽도 통과한다. 끌 때만 지표 위로 복구한다.
            Vector3 nextUp = LocalUp;
            localRot = Quaternion.Normalize(SphereMath.AlignRotation(oldUp, nextUp) * rot);
            verticalSpeed = Vector3.Dot(velocity, nextUp);
            planar = Vector3.ProjectOnPlane(velocity, nextUp);
            IsGrounded = false;
            ApplyLocal();
        }

        /// <summary>한 프레임 진행. 테스트에서는 입력을 직접 넣어 호출한다.</summary>
        /// <param name="move">x = 오른쪽(D), y = 앞(W)</param>
        /// <param name="yawDeltaDeg">이번 프레임에 오른쪽으로 돌릴 각도</param>
        public void Step(float dt, Vector2 move, bool jump, float yawDeltaDeg)
        {
            EnsureInit();
            if (!initialized) return;
            SyncFlightMode();
            if (!(dt > 0f) || float.IsInfinity(dt) || current == null || riding || dead) return;
            if (flightActive) { StepFlight(dt, move, 0f, false, yawDeltaDeg); return; }
            if (ExternallyMoved) CaptureLocal(); // 텔레포트 등 외부에서 옮긴 경우 새 위치를 로컬 상태로 받아들인다.

            // 계산은 전부 천체 로컬 좌표(천체 중심이 원점)에서 한다. 월드 좌표는 마지막에 천체 포즈로 다시 만든다.
            Vector3 up = LocalUp;
            float altitude = localAlt;

            // 자세: 위쪽을 반지름 방향에 맞추고(바라보는 방향은 유지), 마우스 요(yaw)를 더한다.
            Quaternion rot = Quaternion.Normalize(SphereMath.AlignRotation(localRot * Vector3.up, up) * localRot);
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
                RotateLocalUp(axis, angle);
                up = LocalUp;
                planar = q * planar;
                rot = Quaternion.Normalize(q * rot); // 쿼터니언 곱이 수십만 번 쌓여도 길이가 벗어나지 않게
            }
            Vector3 pos = up * (current.Radius + altitude);
            Vector3 beforeResolve = pos;

            bool supported = ResolveObstacles(ref pos, rot);

            // 건물에 밀려 위치가 바뀐 경우에만 위치에서 방향/높이를 다시 읽는다. (밀리지 않았다면 상태 그대로: 높이가 매 프레임 반올림에 흔들려 쌓이지 않게)
            bool pushedAway = !Same(pos, beforeResolve);
            if (pushedAway)
            {
                float d = pos.magnitude;
                if (d > 1e-4f) up = pos / d;
                altitude = d - current.Radius;
            }
            if (altitude < 0f) altitude = 0f; // 지면 아래로는 내려가지 않는다

            // 충돌 해소 뒤의 실제 고도로 지면/지지 상태를 갱신한다.
            bool landed = altitude <= GroundEpsilon;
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

            if (pushedAway) SetLocalUp(up); // 건물에 밀렸을 때만 위치에서 방향을 다시 잡는다 (아니면 double 상태 그대로)
            localAlt = altitude;
            localRot = rot;
            ApplyLocal();
        }

        /// <summary>건물 콜라이더와 겹치면 밀어낸다. 건물 위에 올라섰으면 true. pos/rot 는 천체 로컬이고 충돌 질의만 월드에서 한다.</summary>
        bool ResolveObstacles(ref Vector3 pos, Quaternion rot)
        {
            if (body == null) return false;
            bool supported = false;

            Transform bt = current.transform;
            Quaternion br = bt.rotation;
            Quaternion brInverse = Quaternion.Inverse(br);
            Vector3 bp = bt.position;

            for (int iter = 0; iter < 3; iter++)
            {
                Vector3 u = pos.sqrMagnitude > 1e-8f ? pos.normalized : Vector3.up;
                Vector3 worldUp = br * u;
                Vector3 worldPos = bp + br * pos;
                Quaternion worldRot = br * rot;
                Vector3 p0 = worldPos + worldUp * s.radius;
                Vector3 p1 = worldPos + worldUp * (s.height - s.radius);
                int n = Physics.OverlapCapsuleNonAlloc(p0, p1, s.radius, overlaps, ~0, QueryTriggerInteraction.Ignore);

                bool pushed = false;
                for (int i = 0; i < n; i++)
                {
                    Collider c = overlaps[i];
                    if (c == body || c.GetComponentInParent<Building>() == null) continue;

                    if (Physics.ComputePenetration(body, worldPos, worldRot, c, c.transform.position, c.transform.rotation,
                            out Vector3 pushDir, out float pushDist))
                    {
                        worldPos += pushDir * pushDist;
                        pos = brInverse * (worldPos - bp);
                        pushed = true;
                        if (Vector3.Dot(pushDir, worldUp) > 0.5f)
                        {
                            supported = true;
                        }
                        else
                        {
                            Vector3 localPush = brInverse * pushDir;
                            if (Vector3.Dot(planar, localPush) < 0f) planar -= Vector3.Project(planar, localPush);
                        }
                    }
                }
                if (!pushed) break;
            }
            return supported;
        }
    }
}
