using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>우주선의 상태 (3차 2단계)</summary>
    public enum ShipState
    {
        /// <summary>착륙해 있다: 천체의 자식이라 천체가 자전 · 공전해도 같은 자리에 머문다 (주차)</summary>
        Landed = 0,
        /// <summary>날고 있다</summary>
        Flying = 1,
    }

    /// <summary>
    /// 우주선 본체 (3차 2단계): 아케이드식 6자유도 비행 + 착륙. Rigidbody 를 쓰지 않고 직접 적분한다 (이 프로젝트의 천체는 transform 으로 움직이는 키네마틱이고,
    /// 천체별 중력 · 25도 / 10m/s 착륙 경계의 결정성 · [Test] 에서 Step 직접 호출이 모두 수동 적분이 쉽다). 기체의 선체를 스윕해 건물, 천체 지표와 갑판에 충돌한다.
    ///
    /// 날고 있을 때: 위치는 double(<see cref="Position"/>), 속도 · 자세는 월드 값. 천체 근처(고도 <c>spaceship.nearAltitude</c> 이내)에서는 가장 가까운 천체의 지표를 기준으로 속도를 재고(그 천체의 자전 · 공전 속도를 빼서)
    /// 그 천체의 중력(<c>CelestialBody.Gravity</c>, 천체 중심 방향, 크기 일정)을 받는다 - 감속 보조가 지표 기준으로 멈추므로 자전하는 행성 위에서도 제자리에 뜬다.
    /// 착륙해 있을 때는 천체의 자식이라 자전 · 공전을 정확히 따라간다. Space로 이륙하면 그 지점의 천체 속도를 이어받는다. R/F 입력이 없으면 가장 가까운 천체의 고도를 유지한다.
    ///
    /// 한 스텝은 1/60초 이하의 하위 스텝으로 나눠 푼다 (지표 근처 150m/s 에서도 접지 판정이 지표를 뚫고 지나가지 않게).
    /// 먼 거리 이동의 좌표 정밀도: 위치를 double 로 들고 월드 transform 쓰기를 <see cref="WriteTransform"/> 한 곳에 모았다 (나중에 floating origin 을 끼울 자리). 지금은 세계 경계(<c>spaceship.worldLimit</c>)로 float 한 칸(2mm @ 20km)이 커지는 것을 막는다.
    /// 무장: <see cref="WeaponSockets"/>(빈 소켓)의 자식으로 무기를 붙이는 구조다 (이번 단계 범위 아님).
    /// </summary>
    public sealed partial class Spaceship : MonoBehaviour
    {
        const float MaxSubstep = 1f / 60f;
        const int MaxSubsteps = 20;   // 한 프레임 0.3초(SpaceshipSystem.MaxFrameSeconds)까지 1/60초 이하로 나눈다

        [SerializeField, Tooltip("착륙 다리 노드 (Spaceship_Gear_01~03): 노드의 로컬 X 둘레로 접고 편다")] Transform[] gearNodes;
        [SerializeField, Tooltip("탑승 소켓 (Socket_Board): 기체 옆 지면 위 0.2m, 이 소켓 5m 안에서 E 로 탑승한다")] Transform boardSocket;
        [SerializeField, Tooltip("조종석 소켓 (Socket_Cockpit): 1인칭 카메라 위치")] Transform cockpitSocket;
        [SerializeField, Tooltip("배기 소켓 (Socket_Exhaust_01, 02): 소켓의 forward 가 배기 방향(뒤)")] Transform[] exhaustSockets;
        [SerializeField, Tooltip("무장 소켓 (Socket_Weapon_01, 02): 비어 있다. 나중에 무기를 소켓의 자식으로 붙인다 (이번 단계 범위 아님)")] Transform[] weaponSockets;
        [SerializeField, Tooltip("배기 파티클 (소켓마다 하나)")] ParticleSystem[] exhaustParticles;

        GameManager gm;
        SpaceshipConfig cfg;
        bool initialized;

        // 날고 있을 때의 상태 (월드)
        DVec3 position;
        Vector3 velocity;
        Quaternion rotation = Quaternion.identity;
        Vector3 angularVelocity;      // 도/초, 기체 로컬 축 (x 피치, y 요, z 롤)
        float lockTimer;              // 튕긴 뒤 입력 잠금
        Vector3 lastRelative;         // 마지막 스텝의 지표 기준 상대 속도
        CelestialBody holdBody;
        double heldAltitude;
        DVec3 previousCenter;
        RaycastHit[] buildingHits = new RaycastHit[16];
        Collider[] buildingOverlaps = new Collider[16];
        /// <summary>고도 유지 제어기가 지금 반경 속도를 잡고 있는가. 옵션(<see cref="AltitudeHoldOn"/>)이 꺼져 있으면 Space 이륙 직후 이륙 높이까지 오르는 동안에만 참이다.</summary>
        public bool IsAltitudeHolding { get; private set; }
        bool takeoffClimb;            // Space 이륙 직후 takeoffHeight 까지 오르는 동안: 옵션과 무관하게 고도 유지 제어기가 오른다 (9차 6단계)
        bool altitudeHoldFallback;    // 설정 창이 없는 환경(GameManager 없이 만든 우주선)에서 옵션을 담는다
        FlightPreferences Flight => gm != null && gm.Settings != null ? gm.Settings.Flight : null;

        /// <summary>
        /// 고도 자동 유지 옵션 (9차 6단계): 플레이어가 우주선을 몰 때 C 키로, 또는 설정(F10)에서 켜고 끈다. 처음 상태는 <see cref="SpaceshipConfig.altitudeHoldDefaultOn"/>(꺼짐)이고
        /// 사용자가 고른 값은 PlayerPrefs 에 저장돼 우선한다. 착륙 · 튕김 · 자동 착륙은 이 값을 바꾸지 않는다. 꺼져 있으면 입력이 없을 때 감속 보조가 멈춰 세우고(감속 보조를 끄면 중력으로 떨어진다) 7차와 같은 비행이다.
        /// </summary>
        public bool AltitudeHoldOn => Flight != null ? Flight.AltitudeHold : altitudeHoldFallback;

        /// <summary>고도 자동 유지 옵션을 켜고 끈다 (키 · 설정과 같은 값이다)</summary>
        public void SetAltitudeHold(bool on)
        {
            EnsureInit();
            if (Flight != null) { Flight.SetAltitudeHold(on); Flight.Save(); }   // C 키는 설정 창 없이 값을 바꾸는 첫 경로라 바로 저장한다 (재시작 · 강제 종료에도 남는다, 바뀐 값만 쓴다)
            else altitudeHoldFallback = on;
        }

        public bool IsAutoLanding { get; private set; }
        public bool CanStartAutoLanding => !IsLanded && !IsAutoLanding && AutoLandingBlockReason.Length == 0;
        public string AutoLandingBlockReason { get; private set; } = string.Empty;
        public float LastImpactSpeed { get; private set; }
        public Building LastImpactBuilding { get; private set; }

        // 착륙 직후 자세 정렬
        bool settling;
        Quaternion settleLocalTarget; // 천체 로컬 자세

        // 착륙 다리
        Quaternion[] gearRest;
        float[] gearSign;

        public Transform BoardSocket => boardSocket;
        public Transform CockpitSocket => cockpitSocket;
        public Transform[] ExhaustSockets => exhaustSockets;
        public Transform[] WeaponSockets => weaponSockets;
        public Transform[] GearNodes => gearNodes;

        /// <summary>착륙해 있는가 / 날고 있는가</summary>
        public ShipState State { get; private set; } = ShipState.Landed;
        public bool IsLanded => State == ShipState.Landed;

        /// <summary>착륙해 있는 천체 (날고 있으면 null)</summary>
        public CelestialBody LandedBody { get; private set; }

        /// <summary>가장 가까운 천체 (마지막 스텝 기준)와 그 지표로부터 우주선 원점의 고도 (m)</summary>
        public CelestialBody NearestBody { get; private set; }
        public float Altitude { get; private set; }

        /// <summary>가장 가까운 천체의 지표 기준 상대 속도 크기 (m/s)와 월드 속도 (천체 근처가 아니면 월드 속도 그대로)</summary>
        public float RelativeSpeed { get; private set; }
        public Vector3 Velocity => velocity;

        /// <summary>우주선 위쪽과 지표 위쪽 사이의 각도 (도)</summary>
        public float TiltDeg { get; private set; }

        /// <summary>지금 접지하면 어떻게 되는가 (고도가 gearDeployAltitude 이상이면 Away)</summary>
        public LandingReadiness Readiness { get; private set; }

        public bool AssistOn { get; private set; }
        public bool LevelOn { get; private set; }

        /// <summary>착륙 다리 펼침 정도 (0 접힘 ~ 1 펼침)</summary>
        public float GearDeploy { get; private set; } = 1f;

        /// <summary>추력 수준 0~1 (배기 효과 · HUD)</summary>
        public float ThrustLevel { get; private set; }

        /// <summary>마지막 착륙 시도의 결과 문구 (성공 / 실패 이유). 없으면 빈 문자열. 새 결과가 나올 때마다 <see cref="MessageSerial"/> 이 올라간다.</summary>
        public string LastMessage { get; private set; } = string.Empty;
        public int MessageSerial { get; private set; }

        /// <summary>착륙에 성공한 횟수 / 실패해 튕긴 횟수 (시험 · 보고용)</summary>
        public int LandingCount { get; private set; }
        public int BounceCount { get; private set; }

        /// <summary>마지막 접지 판정에 쓴 경사(도) · 속도(m/s) (시험 · 보고용)</summary>
        public float LastTouchTilt { get; private set; }
        public float LastTouchSpeed { get; private set; }

        /// <summary>우주선 원점의 월드 위치 (double)</summary>
        public DVec3 Position => State == ShipState.Flying ? position : DVec3.From(transform.position);

        /// <summary>튕긴 뒤 입력이 잠겨 있는 남은 시간 (초)</summary>
        public float LockRemaining => lockTimer;

        void Awake()
        {
            EnsureInit();
        }

        void EnsureInit()
        {
            if (initialized) return;
            gm = GameManager.Instance;
            cfg = gm != null ? gm.Config.spaceship : new SpaceshipConfig();
            AssistOn = cfg.assistDefaultOn;
            LevelOn = cfg.levelDefaultOn;
            altitudeHoldFallback = cfg.altitudeHoldDefaultOn;
            CalibrateGear();
            SetExhaustRate(0f);
            initialized = true;
        }

        // ── 착륙 다리 ───────────────────────────────────────────

        /// <summary>
        /// 다리 노드마다 접는 방향(부호)을 정한다: 가져온 노드의 로컬 X 둘레로 +-접었을 때 다리 메시의 가장 낮은 점(기체 로컬 높이)이 더 높이 올라가는 쪽이 '접는' 방향이다.
        /// (아트 manifest 의 gear_fold_degrees +82 / -82 는 Blender 로컬 X 기준이고 Unity 가 FBX 를 왼손 좌표로 바꾸며 부호가 뒤집힐 수 있다 - 부호를 코드에 박지 않는다.)
        /// </summary>
        void CalibrateGear()
        {
            int count = gearNodes != null ? gearNodes.Length : 0;
            gearRest = new Quaternion[count];
            gearSign = new float[count];
            float fold = cfg.gearFoldDegrees;
            for (int i = 0; i < count; i++)
            {
                Transform node = gearNodes[i];
                gearSign[i] = 1f;
                if (node == null) continue;
                gearRest[i] = node.localRotation;
                node.localRotation = gearRest[i] * Quaternion.AngleAxis(fold, Vector3.right);
                float plus = LowestLocalHeight(node);
                node.localRotation = gearRest[i] * Quaternion.AngleAxis(-fold, Vector3.right);
                float minus = LowestLocalHeight(node);
                node.localRotation = gearRest[i];
                gearSign[i] = plus >= minus ? 1f : -1f;
            }
        }

        /// <summary>노드 아래 모든 메시(꺼진 원래 부품 포함)의 경계 상자 모서리 중 기체 로컬 높이(y)가 가장 낮은 값</summary>
        float LowestLocalHeight(Transform node)
        {
            float lowest = float.MaxValue;
            foreach (MeshFilter mf in node.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = mf.sharedMesh;
                if (mesh == null) continue;
                Bounds b = mesh.bounds;
                for (int c = 0; c < 8; c++)
                {
                    var corner = new Vector3(
                        (c & 1) == 0 ? b.min.x : b.max.x,
                        (c & 2) == 0 ? b.min.y : b.max.y,
                        (c & 4) == 0 ? b.min.z : b.max.z);
                    float y = transform.InverseTransformPoint(mf.transform.TransformPoint(corner)).y;
                    if (y < lowest) lowest = y;
                }
            }
            return lowest;
        }

        /// <summary>착륙 다리 접힘 정도에 맞춰 다리 노드를 돌린다 (펼침 = 가져온 초기 회전, 접힘 = 로컬 X 둘레로 gearFoldDegrees 만큼)</summary>
        void ApplyGear()
        {
            if (gearNodes == null) return;
            float fold = cfg.gearFoldDegrees * (1f - GearDeploy);
            for (int i = 0; i < gearNodes.Length; i++)
            {
                if (gearNodes[i] == null) continue;
                gearNodes[i].localRotation = gearRest[i] * Quaternion.AngleAxis(gearSign[i] * fold, Vector3.right);
            }
        }

        // ── 배치 ────────────────────────────────────────────────

        /// <summary>
        /// 천체 body 위에 착륙한 상태로 놓는다 (건조 · 호출 · 시험). 월드 위치 · 자세로 놓고 천체의 자식으로 붙인다 (그러면 천체가 자전 · 공전해도 같은 자리에 머문다).
        /// 착륙 다리는 펼친 채이고 속도는 0(그 지점의 천체 속도)이다.
        /// </summary>
        public void PlaceLanded(CelestialBody body, Vector3 worldPosition, Quaternion worldRotation)
        {
            EnsureInit();
            transform.SetPositionAndRotation(worldPosition, worldRotation);
            transform.SetParent(body != null ? body.transform : null, true);
            State = ShipState.Landed;
            LandedBody = body;
            IsAutoLanding = IsAltitudeHolding = takeoffClimb = false;
            holdBody = null;
            position = DVec3.From(worldPosition);
            rotation = worldRotation;
            velocity = body != null ? body.VelocityAt(position) : Vector3.zero;
            angularVelocity = Vector3.zero;
            lockTimer = 0f;
            settling = false;
            GearDeploy = 1f;
            ApplyGear();
            StopEngines();
            RefreshReadouts(Vector3.zero);
        }

        /// <summary>
        /// 날고 있는 상태로 놓는다 (시험 · 자동 시나리오). 위치는 월드 double, 속도 · 자세는 월드 값이다. 부모는 푼다.
        /// </summary>
        public void BeginFlight(DVec3 worldPosition, Vector3 worldVelocity, Quaternion worldRotation)
        {
            EnsureInit();
            transform.SetParent(null, true);
            State = ShipState.Flying;
            LandedBody = null;
            position = worldPosition;
            velocity = worldVelocity;
            rotation = Quaternion.Normalize(worldRotation);
            angularVelocity = Vector3.zero;
            lockTimer = 0f;
            settling = false;
            WriteTransform();
            IsAutoLanding = IsAltitudeHolding = takeoffClimb = false;
            FindDominant(position, out holdBody, out heldAltitude, out _);
            previousCenter = holdBody != null ? holdBody.CenterExact : default;
            RefreshReadouts(Vector3.zero);
        }

        /// <summary>
        /// 착륙해 있는데 발밑 갑판이 사라졌으면(건조소가 부서지거나 철거됨) 지표로 내려앉는다 - 천체 중심에서 같은 방향으로 지표 높이(0)에 다시 놓는다. 자세는 그대로.
        /// 갑판이 그대로이거나 날고 있으면 아무것도 하지 않는다.
        /// </summary>
        public void Resettle()
        {
            if (State != ShipState.Landed || LandedBody == null) return;
            Vector3 point = transform.position;
            Vector3 radial = point - LandedBody.Center;
            if (radial.sqrMagnitude < 1e-6f) return;
            float height = GroundHeight(LandedBody, point);
            transform.position = LandedBody.Center + radial.normalized * (LandedBody.Radius + height);
        }

        /// <summary>
        /// 착륙하며 앉는 중인 동작(기체를 지표에 수평으로 세우기, 착륙 다리 펼치기)을 바로 끝낸다. 조종이 끝나면(하차) 우주선을 더는 스텝하지 않으므로, 접지 직후에 내려도
        /// 비스듬히 선 채로(경사 25도까지) 다리가 반쯤 접힌 채로 남지 않게 마무리한다. 착륙해 있지 않으면 아무것도 하지 않는다.
        /// </summary>
        public void FinishLanding()
        {
            if (State != ShipState.Landed) return;
            if (settling && LandedBody != null)
            {
                transform.localRotation = settleLocalTarget;
                settling = false;
            }
            GearDeploy = 1f;
            ApplyGear();
        }

        /// <summary>엔진을 끈다 (배기 없음). 조종을 마칠 때 부른다.</summary>
        public void StopEngines()
        {
            ThrustLevel = 0f;
            SetExhaustRate(0f);
        }

        /// <summary>월드 transform 쓰기를 한 곳에 모았다 (먼 거리 이동 좌표 정밀도: 나중에 원점 이동(floating origin)을 끼울 자리)</summary>
        void WriteTransform()
        {
            transform.SetPositionAndRotation(position.ToVector3(), rotation);
        }

        void SetExhaustRate(float level)
        {
            if (exhaustParticles == null) return;
            float rate = cfg.exhaustMaxRate * Mathf.Clamp01(level);
            for (int i = 0; i < exhaustParticles.Length; i++)
            {
                ParticleSystem ps = exhaustParticles[i];
                if (ps == null) continue;
                ParticleSystem.EmissionModule emission = ps.emission;
                emission.rateOverTime = rate;
            }
        }

        // ── 한 스텝 ─────────────────────────────────────────────

        /// <summary>한 스텝 진행. 날고 있으면 추력 · 중력 · 회전 · 접지를 풀고, 착륙해 있으면 이륙 입력(위로 추력)만 본다.</summary>
        public void Step(float dt, in ShipInput input)
            => StepInternal(dt, input, dt, true);

        /// <summary>비행은 게임 dt, 마우스 XY의 관성과 회전은 실제 입력 프레임 mouseDt로 각각 진행한다. mouseDt=0은 마우스 시간을 진행하지 않는다.</summary>
        public void Step(float dt, in ShipInput input, float mouseDt)
            => StepInternal(dt, input, mouseDt, false);

        void StepInternal(float dt, in ShipInput input, float mouseDt, bool distributeMouse)
        {
            EnsureInit();
            if (IsDestroyed || !(dt > 0f) || float.IsInfinity(dt)) return;
            if (!(mouseDt > 0f) || float.IsInfinity(mouseDt)) mouseDt = 0f;
            if (input.ToggleAssist) AssistOn = !AssistOn;
            if (input.ToggleLevel) LevelOn = !LevelOn;
            if (input.ToggleAltitudeHold) SetAltitudeHold(!AltitudeHoldOn);

            int n = Mathf.Clamp(Mathf.CeilToInt(dt / MaxSubstep), 1, MaxSubsteps);
            float h = dt / n;
            ShipInput sub = input;
            if (distributeMouse) sub.LookDegrees = input.LookDegrees / n;
            for (int i = 0; i < n; i++)
            {
                if (State == ShipState.Landed) StepLanded(h, sub);
                else StepFlying(h, sub, distributeMouse ? h : i == 0 ? mouseDt : 0f);
                if (IsDestroyed) return;
                sub.LandingPressed = false;
            }

            // 착륙 다리: 지면 위 고도에 따라 펼치고 접는다
            FindDominant(State == ShipState.Flying ? position : DVec3.From(transform.position), out CelestialBody body, out double altitude, out _);
            float above = (float)altitude - GroundHeight(body, State == ShipState.Flying ? position.ToVector3() : transform.position);
            float target = State == ShipState.Landed ? 1f : SpaceshipMath.GearTarget(above, GearDeploy, cfg);
            GearDeploy = SpaceshipMath.StepToward(GearDeploy, target, dt / cfg.gearFoldSeconds);
            ApplyGear();

            RefreshReadouts(lastRelative);
            SetExhaustRate(ThrustLevel);
        }

        void StepLanded(float dt, in ShipInput input)
        {
            ThrustLevel = 0f;
            lastRelative = Vector3.zero;
            lockTimer = Mathf.Max(0f, lockTimer - dt);

            if (settling && LandedBody != null)
            {
                float rate = 3f / Mathf.Max(0.05f, cfg.settleSeconds);   // 시간 상수 = settleSeconds / 3: settleSeconds 안에 거의 다 선다
                transform.localRotation = Quaternion.Slerp(transform.localRotation, settleLocalTarget, 1f - Mathf.Exp(-rate * dt));
                if (Quaternion.Angle(transform.localRotation, settleLocalTarget) < 0.05f)
                {
                    transform.localRotation = settleLocalTarget;
                    settling = false;
                }
            }

            if (input.LandingPressed && lockTimer <= 0f) TakeOff();
        }

        /// <summary>이륙: 부모를 풀고 그 지점의 천체 속도를 이어받아 지표 기준 정지 상태에서 뜬다</summary>
        void TakeOff()
        {
            CelestialBody body = LandedBody;
            position = DVec3.From(transform.position);
            rotation = transform.rotation;
            velocity = body != null ? body.VelocityAt(position) : Vector3.zero;
            transform.SetParent(null, true);
            holdBody = body;
            if (body != null)
            {
                previousCenter = body.CenterExact;
                heldAltitude = (position - previousCenter).Length - body.Radius + cfg.takeoffHeight;
                takeoffClimb = true;   // 옵션이 꺼져 있어도 이륙 높이까지는 고도 유지 제어기가 올린다 (Space 이륙은 그대로)
            }
            State = ShipState.Flying;
            LandedBody = null;
            angularVelocity = Vector3.zero;
            settling = false;
        }

        void StepFlying(float dt, in ShipInput input, float mouseDt)
        {
            FindDominant(position, out CelestialBody body, out double altitudeD, out Vector3 up);
            float altitude = (float)altitudeD;
            bool near = body != null && SpaceshipMath.IsNear(altitude, cfg);
            Vector3 frameVelocity = near ? body.VelocityAt(position) : Vector3.zero;
            Vector3 relative = velocity - frameVelocity;
            float speedBefore = relative.magnitude;   // 속도 상한은 이 스텝을 시작할 때의 속도를 기준으로 건다 (추력이 상한을 넘기지 못하게)

            bool locked = lockTimer > 0f;
            lockTimer = Mathf.Max(0f, lockTimer - dt);
            ShipInput inp = locked ? default(ShipInput) : input;
            if (body != holdBody)
            {
                holdBody = body;
                heldAltitude = altitudeD;
                previousCenter = body != null ? body.CenterExact : default;
                IsAutoLanding = false;
            }
            // The sky has already moved this frame. Integrate tangential flight in the body's
            // translated frame, so a substep cannot integrate the same orbital displacement twice.
            DVec3 carried = body != null ? position + (body.CenterExact - previousCenter) : position;
            if (body != null) previousCenter = body.CenterExact;
            if (inp.LandingPressed && !IsAutoLanding)
            {
                string reason = LandingBlockReason(body, carried);
                if (reason.Length == 0) IsAutoLanding = true;
                else SetMessage("자동 착륙 불가: " + reason);
            }
            if (IsAutoLanding)
            {
                string reason = LandingBlockReason(body, carried);
                if (reason.Length > 0)
                {
                    IsAutoLanding = false;
                    heldAltitude = altitudeD;
                    SetMessage("자동 착륙 중단: " + reason);
                }
            }
            bool noVertical = Mathf.Abs(inp.Thrust.y) < .00001f;
            // 이륙 직후의 상승(takeoffClimb)은 옵션과 무관하게 고도 유지 제어기가 맡는다. 천체가 없거나 자동 착륙 · 튕김 잠금 · R/F 입력이거나 목표 고도에 닿으면 끝난다.
            // 도착 판정은 제어기와 같은 고도(이번 프레임에 움직인 천체에 맞춘 carried 기준)로 본다: 공전하는 소행성에서 낡은 altitudeD 로 보면 천체가 위쪽으로 움직이는 쪽에서는 끝나지 않고(옵션이 꺼져 있는데 계속 붙든다) 반대쪽에서는 일찍 끝난다.
            double controlAltitude = body != null ? (carried - body.CenterExact).Length - body.Radius : 0.0;
            if (takeoffClimb && (body == null || IsAutoLanding || locked || !noVertical || heldAltitude - controlAltitude < cfg.collisionSkin)) takeoffClimb = false;
            IsAltitudeHolding = body != null && !IsAutoLanding && !locked && noVertical && (AltitudeHoldOn || takeoffClimb);
            if (IsAutoLanding) inp = default;

            // 회전: 마우스(피치 · 요)와 Q / E(롤)로 원하는 각속도를 정하고 반응 속도만큼 따라간다 (관성)
            Vector3 rotationDegrees = Vector3.zero;
            if (mouseDt > 0f)
            {
                Vector2 lookRate = inp.LookDegrees / Mathf.Max(mouseDt, 1e-4f);
                lookRate.x = Mathf.Clamp(lookRate.x, -cfg.maxTurnRate, cfg.maxTurnRate);
                lookRate.y = Mathf.Clamp(lookRate.y, -cfg.maxTurnRate, cfg.maxTurnRate);
                // Unity 로컬 X의 +회전은 기수를 내린다. 마우스 축만 실제 시간으로 보간/적분한다.
                float mouseResponse = 1f - Mathf.Exp(-cfg.turnResponse * mouseDt);
                angularVelocity.x = Mathf.Lerp(angularVelocity.x, -lookRate.y, mouseResponse);
                angularVelocity.y = Mathf.Lerp(angularVelocity.y, lookRate.x, mouseResponse);
                rotationDegrees.x = angularVelocity.x * mouseDt;
                rotationDegrees.y = angularVelocity.y * mouseDt;
            }
            // Q/E 롤은 누르는 동안 계속되는 조종이므로 추력과 같이 게임 시간을 쓴다.
            angularVelocity.z = Mathf.Lerp(angularVelocity.z, -inp.Roll * cfg.rollRate, 1f - Mathf.Exp(-cfg.turnResponse * dt));
            rotationDegrees.z = angularVelocity.z * dt;
            rotation = Quaternion.Normalize(rotation * Quaternion.Euler(rotationDegrees));

            // 수평 자동 보정: 천체 근처에서 롤 입력이 없으면 롤을 지표에 수평으로 되돌린다
            if (LevelOn && near && Mathf.Abs(inp.Roll) < 0.01f)
            {
                float delta = SpaceshipMath.LevelRollDelta(rotation * Vector3.forward, rotation * Vector3.up, up, cfg.levelRate * dt);
                if (delta != 0f) rotation = Quaternion.Normalize(Quaternion.AngleAxis(delta, rotation * Vector3.forward) * rotation);
            }

            // 추력 · 중력 · 감속 보조 · 속도 상한 (지표 기준 상대 속도로)
            float boostAccel = inp.Boost ? cfg.boostAccelMultiplier : 1f;
            Vector3 localAccel = new Vector3(inp.Thrust.x * cfg.strafeAccel, inp.Thrust.y * cfg.verticalAccel, inp.Thrust.z * cfg.forwardAccel) * boostAccel;
            relative += rotation * (localAccel * dt);
            if (near && !IsAltitudeHolding && !IsAutoLanding && !locked) relative += -up * (SpaceshipMath.ShipGravity(body.Gravity, cfg) * dt);   // 9차 6단계: 우주선은 천체 중력의 gravityScale(70%)만 받는다
            if (AssistOn || locked)   // 튕긴 직후 입력이 잠긴 동안에는 감속 보조를 꺼 두었어도 적용한다: 튕기고 멈춘다 (추력이 없으므로 모든 축이 지표 기준 0 으로 줄어 제자리에 뜬다)
            {
                Quaternion inverse = Quaternion.Inverse(rotation);
                relative = rotation * SpaceshipMath.ApplyAssist(inverse * relative, inp.Thrust, cfg.assistAccel, dt);
            }
            Vector3 centerSpeed = body != null ? body.VelocityAt(body.CenterExact) : Vector3.zero;
            bool controlled = IsAltitudeHolding || IsAutoLanding;
            DVec3 start = controlled ? carried : position;
            double startRadius = body != null ? (start - body.CenterExact).Length : 0;
            if (controlled)
            {
                up = ((start - body.CenterExact) * (1.0 / System.Math.Max(1e-9, startRadius))).ToVector3();
                float radial = Vector3.Dot(velocity - centerSpeed, up);
                Vector3 tangent = Vector3.ProjectOnPlane(relative + frameVelocity - centerSpeed, up);
                float wanted;
                if (IsAutoLanding)
                {
                    Vector3 drift = Vector3.ProjectOnPlane(frameVelocity - centerSpeed, up);
                    tangent = Vector3.MoveTowards(tangent, drift, cfg.assistAccel * dt);
                    rotation = Quaternion.RotateTowards(rotation, SphereMath.SurfaceRotation(up, rotation * Vector3.forward), cfg.levelRate * dt);
                    bool aligned = SpaceshipMath.Tilt(rotation * Vector3.up, up) <= Mathf.Max(.001f, cfg.levelRate * dt);
                    wanted = aligned && (tangent - drift).magnitude <= cfg.collisionSkin ? -Mathf.Min(cfg.autoLandDescentSpeed, cfg.landingMaxSpeed) : 0f;
                }
                else wanted = (float)(heldAltitude - (startRadius - body.Radius)) * cfg.altitudeHoldResponse;
                radial = Mathf.MoveTowards(radial, wanted, cfg.altitudeHoldAcceleration * dt);
                relative = tangent + up * radial + centerSpeed - frameVelocity;
            }
            relative = SpaceshipMath.LimitSpeed(relative, speedBefore, SpaceshipMath.MaxSpeed(altitude, cfg, inp.Boost), cfg.overspeedDecel, dt);
            ThrustLevel = locked ? 0f : Mathf.Clamp01(inp.Thrust.magnitude);

            velocity = relative + frameVelocity;
            position = start + DVec3.From(controlled ? velocity - centerSpeed : velocity) * dt;
            if (controlled)
            {
                // Keep the radial component, but integrate tangent motion along the spherical shell.
                DVec3 offset = position - body.CenterExact;
                double newRadius = startRadius + Vector3.Dot(velocity - centerSpeed, up) * (double)dt;
                position = body.CenterExact + offset * (newRadius / System.Math.Max(1e-9, offset.Length));
                // Adjacent normals can differ by less than a tenth of a degree for thousands
                // of ticks. Transport the tangent directly, retaining those small turns.
                DVec3 previousUp = (start - body.CenterExact).Normalized;
                DVec3 nextUp = offset.Normalized;
                DVec3 untransported = DVec3.From(velocity - centerSpeed);
                double radialSpeed = DVec3.Dot(untransported, previousUp);
                DVec3 tangent = untransported - previousUp * radialSpeed;
                double denominator = 1.0 + DVec3.Dot(previousUp, nextUp);
                if (denominator > 1e-12)
                    tangent -= (previousUp + nextUp) * (DVec3.Dot(tangent, nextUp) / denominator);
                velocity = centerSpeed + (tangent + nextUp * radialSpeed).ToVector3();
                Vector3 nextFrame = near ? body.VelocityAt(position) : Vector3.zero;
                velocity = nextFrame + Vector3.ClampMagnitude(velocity - nextFrame, relative.magnitude);
            }
            else if (body != null) heldAltitude = (position - body.CenterExact).Length - body.Radius;
            ClampToWorld();

            // Clip at the first ground/deck hit before sweeping for buildings along the remaining
            // segment. A wall past the ground must not replace an earlier, slower ground impact.
            CelestialBody ground = ClipAtGround(start, out LaunchPad deck);
            if (HitBuilding(start, position, up)) return;
            if (ground != null)
            {
                Vector3 groundFrame = ground.VelocityAt(position);
                Vector3 radial = (position - ground.CenterExact).Normalized.ToVector3();
                float height = deck != null ? (float)((position - ground.CenterExact).Length - ground.Radius) : 0f;
                TouchDown(ground, radial, height, groundFrame, velocity - groundFrame, deck);
                return;
            }
            FindDominant(position, out CelestialBody nextBody, out double nextAltitude, out _);
            lastRelative = nextBody && SpaceshipMath.IsNear((float)nextAltitude, cfg) ? velocity - nextBody.VelocityAt(position) : velocity;
            WriteTransform();
        }

        /// <summary>
        /// 자동 착륙으로 접지하면 경사와 상대 속도를 검사한다. 수동 접지나 기준 초과는 충돌면의 접근 속도로 충격 피해를 계산하고 튕긴다.
        /// 지면 높이(해석 구 0 / 건조소 갑판)에 정확히 맞춰 놓는다.
        /// </summary>
        void TouchDown(CelestialBody body, Vector3 up, float groundHeight, Vector3 frameVelocity, Vector3 relative, LaunchPad deck)
        {
            float tilt = SpaceshipMath.Tilt(rotation * Vector3.up, up);
            float speed = relative.magnitude;
            LastTouchTilt = tilt;
            LastTouchSpeed = speed;
            LandingReadiness result = SpaceshipMath.Evaluate(tilt, speed, cfg);

            // 지면 높이에 맞춘다 (구 중심에서 같은 방향으로 R + groundHeight)
            DVec3 center = body.CenterExact;
            DVec3 d = position - center;
            double length = d.Length;
            DVec3 dir = length > 1e-9 ? d * (1.0 / length) : DVec3.From(up);
            position = center + dir * ((double)body.Radius + groundHeight);

            if (IsAutoLanding && result == LandingReadiness.Ready)
            {
                Land(body, up, frameVelocity);
                return;
            }

            // 튕김. 이미 잠겨 있으면 남은 시간을 되감지 않는다: 낮게 튀어 오른 체공(2 x 5 / 22 = 0.45초)이 잠금(0.6초)보다 짧아서, 잠금이 풀리기 전에 다시 접지할 때마다 0.6초로 되감겨
            // 기운 자세를 고치지 못한 채 영영 튕기던 결함 (독립 검토에서 발견)
            Bounce(body, deck, deck ? deck.transform.up : up, frameVelocity, relative, result == LandingReadiness.Ready ? "지표 충돌: 자동 착륙에는 Space" : BounceText(result, tilt, speed));
        }

        void Land(CelestialBody body, Vector3 up, Vector3 frameVelocity)
        {
            transform.SetPositionAndRotation(position.ToVector3(), rotation);
            transform.SetParent(body.transform, true);
            State = ShipState.Landed;
            LandedBody = body;
            IsAutoLanding = IsAltitudeHolding = takeoffClimb = false;
            velocity = frameVelocity;
            angularVelocity = Vector3.zero;
            ThrustLevel = 0f;
            lockTimer = 0f;
            LandingCount++;

            // 기체를 지표에 수평으로 앉힌다 (바라보는 방향은 그대로, 위쪽만 지표 위쪽으로): 착륙이 허용한 경사(25도)만큼 기울어 있던 기체가 서서히 선다
            Quaternion worldTarget = SphereMath.SurfaceRotation(up, rotation * Vector3.forward);
            settleLocalTarget = Quaternion.Inverse(body.transform.rotation) * worldTarget;
            settling = true;

            SetMessage(LandingText(body, LastTouchTilt, LastTouchSpeed));
        }

        void Bounce(CelestialBody body, Building building, Vector3 normal, Vector3 frame, Vector3 relative, string message)
        {
            LastImpactSpeed = Mathf.Max(0f, -Vector3.Dot(relative, normal));
            LastImpactBuilding = building;
            IsAutoLanding = IsAltitudeHolding = takeoffClimb = false;
            position += DVec3.From(normal) * cfg.collisionSkin;
            velocity = frame + normal * cfg.bounceSpeed;
            angularVelocity = Vector3.zero;
            lastRelative = velocity - frame;
            if (body != null) heldAltitude = (position - body.CenterExact).Length - body.Radius;
            BounceCount++;
            SetMessage(message);
            WriteTransform();
            if (lockTimer <= 0f)
            {
                lockTimer = cfg.bounceLockSeconds;
                ApplyImpact(LastImpactSpeed);
            }
        }

        // Sweep the hull without registering it as a collider in pistol/build-tool raycasts.
        bool HitBuilding(DVec3 start, DVec3 end, Vector3 up)
        {
            if (Building.All.Count == 0) return false;
            Vector3 from = start.ToVector3(), offset = up * cfg.hullRadius;
            Vector3 origin = from + offset, travel = (end - start).ToVector3();
            float length = travel.magnitude;
            if (length < 1e-7f) return false;
            Vector3 direction = travel / length;
            Physics.SyncTransforms();
            int n;
            while ((n = Physics.OverlapSphereNonAlloc(origin, cfg.hullRadius, buildingOverlaps, ~0, QueryTriggerInteraction.Ignore)) == buildingOverlaps.Length)
                System.Array.Resize(ref buildingOverlaps, n * 2);
            for (int i = 0; i < n; i++)
            {
                Collider c = buildingOverlaps[i];
                Building b = FlightObstacle(c, from);
                if (b == null) continue;
                Vector3 away = origin - c.ClosestPoint(origin);
                if (away.sqrMagnitude <= 1e-8f)
                {
                    // ClosestPoint is the query point inside a solid. Recover the entry face.
                    float back = c.bounds.size.magnitude + cfg.hullRadius;
                    if (!c.Raycast(new Ray(origin - direction * back, direction), out RaycastHit face, back * 2f)) continue;
                    away = face.normal;
                    position = DVec3.From(face.point + away * cfg.hullRadius - offset);
                }
                else
                {
                    float distance = away.magnitude;
                    away /= distance;
                    if (Vector3.Dot(direction, away) >= 0f) continue;
                    position = start + DVec3.From(away) * Mathf.Max(0f, cfg.hullRadius - distance);
                }
                BuildingImpact(b, away);
                return true;
            }
            while ((n = Physics.SphereCastNonAlloc(origin, cfg.hullRadius, direction, buildingHits, length, ~0, QueryTriggerInteraction.Ignore)) == buildingHits.Length)
                System.Array.Resize(ref buildingHits, n * 2);
            float first = float.PositiveInfinity;
            Vector3 normal = default;
            Building obstacle = null;
            for (int i = 0; i < n; i++)
            {
                RaycastHit hit = buildingHits[i];
                if (hit.distance >= first || Vector3.Dot(direction, hit.normal) >= 0f) continue;
                Building b = FlightObstacle(hit.collider, from + direction * hit.distance);
                if (!b) continue;
                first = hit.distance;
                normal = hit.normal;
                obstacle = b;
            }
            if (!obstacle) return false;
            position = start + DVec3.From(direction) * first;
            BuildingImpact(obstacle, normal);
            return true;
        }

        Building FlightObstacle(Collider collider, Vector3 pivot)
        {
            Building b = collider.GetComponentInParent<Building>();
            if (!b || b.IsDestroyed) return null;
            // The deck's exact landing plane handles the top face from above. Keep its side solid.
            if (b is LaunchPad pad && pad.Covers(pivot) && pad.transform.InverseTransformPoint(pivot).y >= cfg.shipyardDeckHeight - cfg.collisionSkin) return null;
            return b;
        }

        void BuildingImpact(Building b, Vector3 normal)
        {
            Vector3 frame = b.Body != null ? b.Body.VelocityAt(position) : Vector3.zero;
            Bounce(b.Body, b, normal, frame, velocity - frame, "건물 충돌");
        }

        CelestialBody ClipAtGround(DVec3 start, out LaunchPad deck)
        {
            deck = null;
            CelestialBody ground = null;
            DVec3 travel = position - start;
            double length = travel.Length;
            if (length < 1e-9) return null;
            double first = length;
            DVec3 dir = travel * (1 / length);
            for (int i = 0; i < CelestialBody.All.Count; i++)
            {
                CelestialBody body = CelestialBody.All[i];
                DVec3 from = start - body.CenterExact;
                double toward = -DVec3.Dot(from, dir);
                if (toward <= 0) continue;
                double dist = (from + dir * toward).Length;
                if (dist > body.Radius) continue;
                double hit = System.Math.Max(0, toward - System.Math.Sqrt(body.Radius * (double)body.Radius - dist * dist));
                if (hit > first) continue;
                first = hit;
                ground = body;
            }
            for (int i = 0; i < LaunchPad.Pads.Count; i++)
            {
                LaunchPad pad = LaunchPad.Pads[i];
                if (!pad || pad.IsDestroyed || !pad.Body) continue;
                DVec3 normal = DVec3.From(pad.transform.up);
                double closing = -DVec3.Dot(normal, dir);
                if (closing <= 0) continue;
                DVec3 deckPoint = DVec3.From(pad.transform.position) + normal * cfg.shipyardDeckHeight;
                double hit = DVec3.Dot(start - deckPoint, normal) / closing;
                if (hit < -cfg.collisionSkin || hit > first) continue;
                hit = System.Math.Max(0, hit);
                if (!pad.Covers((start + dir * hit).ToVector3())) continue;
                first = hit;
                ground = pad.Body;
                deck = pad;
            }
            if (ground) position = start + dir * first;
            return ground;
        }

        void SetMessage(string message)
        {
            LastMessage = message;
            MessageSerial++;
        }

        /// <summary>착륙 성공 문구 (순수 함수)</summary>
        public static string LandingText(CelestialBody body, float tilt, float speed)
        {
            return "착륙했습니다: " + (body != null ? body.DisplayName : "-") + " (경사 " + Mathf.RoundToInt(tilt) + "도, 속도 " + Mathf.RoundToInt(speed) + " m/s)";
        }

        /// <summary>착륙 실패(튕김) 문구 (순수 함수): 어느 기준을 넘었는지 말한다</summary>
        public static string BounceText(LandingReadiness result, float tilt, float speed)
        {
            SpaceshipConfig c = GameManager.Instance != null ? GameManager.Instance.Config.spaceship : new SpaceshipConfig();
            // 접지 판정은 실수로 한다 (경사 25.3도는 불가): 반올림하면 '경사 25도 (최대 25도)' 처럼 숫자가 불가 이유와 어긋나므로 HUD 와 같은 규칙(HudText.OverLimit / Limit)으로 보인다
            switch (result)
            {
                case LandingReadiness.TooTilted:
                    return "착륙 실패: 경사 " + HudText.OverLimit(tilt, c.landingMaxTiltDeg) + "도 (최대 " + HudText.Limit(c.landingMaxTiltDeg) + "도)";
                case LandingReadiness.TooFast:
                    return "착륙 실패: 속도 " + HudText.OverLimit(speed, c.landingMaxSpeed) + " m/s (최대 " + HudText.Limit(c.landingMaxSpeed) + " m/s)";
                default:
                    return "착륙 실패: 경사 " + HudText.OverLimit(tilt, c.landingMaxTiltDeg) + "도 · 속도 " + HudText.OverLimit(speed, c.landingMaxSpeed) + " m/s";
            }
        }

        // ── 천체 · 지면 ─────────────────────────────────────────

        /// <summary>월드 점에서 지표까지 가장 가까운 천체와 그 지표로부터의 고도 (double) · 그 천체의 위쪽 방향</summary>
        static void FindDominant(DVec3 point, out CelestialBody body, out double altitude, out Vector3 up)
        {
            body = null;
            altitude = double.MaxValue;
            up = Vector3.up;
            IReadOnlyList<CelestialBody> all = CelestialBody.All;
            for (int i = 0; i < all.Count; i++)
            {
                CelestialBody b = all[i];
                if (b == null) continue;
                DVec3 d = point - b.CenterExact;
                double length = d.Length;
                double alt = length - b.Radius;
                if (alt < altitude)
                {
                    altitude = alt;
                    body = b;
                    up = length > 1e-9 ? (d * (1.0 / length)).ToVector3() : Vector3.up;
                }
            }
        }

        /// <summary>
        /// 그 위치의 지면 높이 (m, 천체 지표 위): 건조소 갑판 위(가로 · 세로 범위 안)면 갑판 높이(<c>spaceship.shipyardDeckHeight</c>), 아니면 0.
        /// 다른 건물은 착륙장이 될 수 없고 선체 스윕에서 충돌한다.
        /// </summary>
        float GroundHeight(CelestialBody body, Vector3 worldPoint) => Ground(body, worldPoint, out _);

        float Ground(CelestialBody body, Vector3 worldPoint, out LaunchPad deck)
        {
            deck = null;
            if (body == null) return 0f;
            Vector3 radial = body.UpAt(worldPoint);
            Vector3 surface = body.Center + radial * body.Radius;
            IReadOnlyList<LaunchPad> pads = LaunchPad.Pads;
            for (int i = 0; i < pads.Count; i++)
            {
                LaunchPad pad = pads[i];
                if (pad == null || pad.IsDestroyed || pad.Body != body) continue;
                if (!pad.Covers(surface)) continue;
                Vector3 normal = pad.transform.up;
                float alignment = Vector3.Dot(normal, radial);
                if (alignment <= .001f) continue;
                float height = Vector3.Dot(pad.transform.position + normal * cfg.shipyardDeckHeight - surface, normal) / alignment;
                if (!pad.Covers(surface + radial * height)) continue;
                deck = pad;
                return Mathf.Max(0f, height);
            }
            return 0f;
        }

        string LandingBlockReason(CelestialBody body, DVec3 point)
        {
            if (!body) return "천체 없음";
            Vector3 world = point.ToVector3();
            float height = Ground(body, world, out LaunchPad deck);
            if ((point - body.CenterExact).Length - body.Radius - height > cfg.autoLandMaxAltitude) return "고도 초과";
            Vector3 up = body.UpAt(world);
            if (deck && Vector3.Angle(deck.transform.up, up) > cfg.landingMaxTiltDeg + .0001f) return "경사 초과";
            Vector3 site = body.Center + up * (body.Radius + height);
            if (gm != null && gm.Buildings != null && gm.Buildings.Blocker(body, site, cfg.footprintRadius, deck) != null) return "착륙 공간 부족";
            return string.Empty;
        }

        /// <summary>세계 중심에서 worldLimit 를 넘으려는 위치와 속도를 막는다 (좌표 정밀도를 지키는 부드러운 경계)</summary>
        void ClampToWorld()
        {
            double length = position.Length;
            if (length <= cfg.worldLimit) return;
            DVec3 outward = position * (1.0 / length);
            position = outward * cfg.worldLimit;
            Vector3 normal = outward.ToVector3();
            float outwardSpeed = Vector3.Dot(velocity, normal);
            if (outwardSpeed > 0f) velocity -= normal * outwardSpeed;
        }

        /// <summary>HUD · 시험이 읽는 값을 갱신한다</summary>
        void RefreshReadouts(Vector3 relative)
        {
            DVec3 point = State == ShipState.Flying ? position : DVec3.From(transform.position);
            FindDominant(point, out CelestialBody body, out double altitudeD, out Vector3 up);
            NearestBody = body;
            Altitude = body != null ? (float)altitudeD : 0f;
            Quaternion q = State == ShipState.Flying ? rotation : transform.rotation;
            TiltDeg = body != null ? SpaceshipMath.Tilt(q * Vector3.up, up) : 0f;
            RelativeSpeed = State == ShipState.Landed ? 0f : relative.magnitude;
            float aboveGround = Altitude - GroundHeight(body, point.ToVector3());
            AutoLandingBlockReason = State == ShipState.Landed ? string.Empty : LandingBlockReason(body, point);
            Readiness = State == ShipState.Landed || aboveGround >= cfg.gearDeployAltitude
                ? LandingReadiness.Away
                : SpaceshipMath.Evaluate(TiltDeg, RelativeSpeed, cfg);
        }
    }
}
