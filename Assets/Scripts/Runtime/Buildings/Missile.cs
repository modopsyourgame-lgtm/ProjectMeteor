using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    public enum MissileOutcome { Flying, Hit, Expired, Blocked }

    /// <summary>
    /// 미사일 발사대가 쏜 유도 미사일 (2차 4단계). 표적 운석 하나를 매 프레임 추적한다: 비행 방향을 표적 방향으로 초당 turnSpeedDeg 까지 돌리며 일정한 속도로 날아간다.
    /// 명중 판정은 이번 프레임에 움직인 선분과 표적 구(운석 반지름 + 여유)의 교차로 한다: 표적도 움직이므로 '표적에 대한 상대 위치'의 선분으로 바꿔 판정하고
    /// (ShieldMath.SegmentSphereEntry), 그래서 한 프레임에 표적 지름보다 멀리 날아가도 뚫고 지나가지 않는다. 명중하면 표적에 damage 를 주고 사라진다.
    /// 표적이 사라지면(격추/충돌/보호막에 흡수) 마지막 방향으로 직진하다가 수명이 끝나면 사라진다. 재조준은 하지 않는다.
    /// 실행 순서: 운석(<see cref="Meteor"/>, 기본 순서 0)이 이번 프레임 위치로 옮겨 간 뒤에 <c>Update</c> 가 불려야 표적 위치를 같은 시점의 값으로 읽는다
    /// (앞서 불리면 표적 위치가 한 프레임 전 값이라 45m/s · 20fps 에서 2.25m 어긋나 판정 반경 1.7m 와 비슷해진다). 그래서 20 으로 고정한다
    /// (발사대 <see cref="MissileLauncher"/> 는 10: 미사일을 만들며 읽는 표적 위치도 운석이 움직인 뒤의 값이어야 한다).
    /// </summary>
    [DefaultExecutionOrder(20)]
    public sealed class Missile : MonoBehaviour
    {
        /// <summary>날고 있는 모든 미사일 (명중/소멸하면 바로 빠진다)</summary>
        public static readonly List<Missile> Active = new List<Missile>();

        [SerializeField, Tooltip("꼬리 불꽃 궤적. 미사일 발사대의 발사관에 얹혀 있는 동안(컴포넌트가 꺼진 채 만들어진다)은 그리지 않고, 발사할 때(InitCombat) 켠다")] TrailRenderer trail;

        Renderer[] shadowlessWhileMounted;   // 얹혀 있는 동안 그림자를 끈 렌더러 (InitCombat 가 되돌리고 비운다)

        ICombatTarget target;
        Transform launchOwner;
        bool collideWithWorld;
        CelestialBody directGroundBody, routeBody;
        SurfaceFlightPath route;
        ArcFlight arc;            // 12차 1단계: 발사대 로켓의 지상 호 비행 (핵은 route 를 그대로 쓴다)
        Vector3 targetVelocity;   // 공중 표적의 속도 추정 (시간 상수 0.05초의 지수 평균, 첫 표본은 그대로): 요격점을 앞서 겨눈다
        bool velocityKnown;
        float leadWeight;
        Vector3 coordinate;
        System.Action<Missile> coordinateArrival;
        Vector3 direction = Vector3.forward;
        float speed;
        float turnSpeedDeg;
        float lifetime;
        float damage;
        float hitMargin;
        System.Func<Missile, Vector3> pointGuidance;
        System.Func<Missile, bool> pointReached;
        // 지난 Step 에서 본 표적 위치: 표적 쪽 선분의 시작점 (미사일 선분과 같은 시각의 표본이라야 상대 위치가 맞는다)
        Vector3 lastTargetPosition;

        public MissileOutcome Outcome { get; private set; }

        /// <summary>추적하던 표적 (사라졌어도 마지막 참조가 남는다. 지금도 유효한지는 <see cref="IsTracking"/>)</summary>
        public Meteor Target => target as Meteor;
        public ICombatTarget CurrentTarget => target;

        /// <summary>표적이 살아 있어 지금 쫓고 있는가</summary>
        public bool IsTracking => CombatTargets.Present(target);

        public Vector3 Direction => direction;
        public float Speed => speed;
        public float Damage => damage;
        public bool IsSurfaceFlight => route != null || arc != null;

        /// <summary>쏜 뒤 흐른 시간 (초)</summary>
        public float Age { get; private set; }

        /// <summary>Step 을 부른 횟수 (프레임 수)</summary>
        public int Steps { get; private set; }

        /// <summary>표적 중심에 가장 가까이 지나간 거리 (m, 표적에 대한 상대 이동 선분 기준). 표적을 한 번도 못 쫓았으면 +무한대</summary>
        public float ClosestApproach { get; private set; } = float.PositiveInfinity;

        /// <summary>명중한 지점 (월드 좌표, Outcome == Hit 일 때)</summary>
        public Vector3 HitPoint { get; private set; }

        /// <summary>지난 Step(첫 Step 전에는 Init)에서 읽은 표적 위치 = 다음 Step 의 상대 선분이 시작하는 표적 쪽 점 (관찰용: 테스트가 실행 순서와 갱신을 확인한다)</summary>
        public Vector3 LastTargetSample => lastTargetPosition;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Active.Clear();

        public void Init(Meteor targetMeteor, Vector3 launchDirection, MissileLauncherConfig cfg)
            => InitCombat(targetMeteor, launchDirection, cfg);

        /// <summary>
        /// 발사관에 얹힐 때 부른다 (9차 5단계): 얹혀 있는 동안은 그림자를 그리지 않는다. 0.4m x 1.2m 물체라 티가 거의 안 나고, 발사대마다 네 발이 상주하므로
        /// 그림자 패스의 그리기 호출이 절반이 된다. <see cref="InitCombat"/> 가 날기 시작할 때 되돌린다 (날아가는 미사일은 예전처럼 그림자를 드리운다).
        /// </summary>
        public void SetMounted()
        {
            if (shadowlessWhileMounted == null) shadowlessWhileMounted = GetComponentsInChildren<MeshRenderer>(false);
            for (int i = 0; i < shadowlessWhileMounted.Length; i++)
                if (shadowlessWhileMounted[i] != null) shadowlessWhileMounted[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public void InitCombat(ICombatTarget combatTarget, Vector3 launchDirection, MissileLauncherConfig cfg, Transform owner = null)
        {
            pointGuidance = null;
            pointReached = null;
            target = combatTarget;
            launchOwner = owner;
            collideWithWorld = CombatTargets.Alive(target) && target.Kind != CombatTargetKind.Meteor;
            directGroundBody = TargetSelector.TryGetTroopSurface(target, out CelestialBody body, out _) ? body : null;
            route = null; routeBody = null; coordinateArrival = null; arc = null; targetVelocity = Vector3.zero; velocityKnown = false;
            direction = launchDirection.sqrMagnitude > 1e-8f ? launchDirection.normalized : transform.forward;
            speed = cfg.missileSpeed;
            turnSpeedDeg = cfg.turnSpeedDeg;
            lifetime = cfg.missileLifetime;
            damage = cfg.damage;
            hitMargin = cfg.hitMargin;
            lastTargetPosition = CombatTargets.Present(target) ? target.TargetPosition : transform.position;
            // Close shots spend much of their flight turning out of the launcher. An immediate
            // lead command can send them past the target on a long frame. Enable prediction
            // progressively for shots with more time to turn, and keep that weight on approach.
            float turnDistance = speed * 360f / Mathf.Max(1f, turnSpeedDeg);
            leadWeight = directGroundBody == null && turnDistance > 0f
                ? Mathf.Clamp01(Vector3.Distance(lastTargetPosition, transform.position) / turnDistance - 1f)
                : 0f;
            Outcome = MissileOutcome.Flying;
            transform.rotation = Quaternion.LookRotation(direction);
            if (!Active.Contains(this)) Active.Add(this);
            // 9차 5단계: 발사관에 얹혀 있던 미사일(컴포넌트가 꺼져 있고 궤적을 그리지 않는다)은 여기서 날기 시작한다. 이미 켜진 미사일에는 아무 일도 없다.
            // 위치는 호출한 쪽이 먼저 옮겨 두어야 한다: 궤적을 여기서 비우므로 옛 자리에서 새 자리로 이어지는 줄이 남지 않는다.
            enabled = true;
            if (trail != null) { trail.Clear(); trail.emitting = true; }
            if (shadowlessWhileMounted != null)
            {
                for (int i = 0; i < shadowlessWhileMounted.Length; i++)
                    if (shadowlessWhileMounted[i] != null) shadowlessWhileMounted[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                shadowlessWhileMounted = null;
            }
        }

        public void BeginGroundApproach(CelestialBody body, MissileLauncherConfig cfg)
        {
            speed = Mathf.Max(.1f, cfg.groundFlightSpeed);
            lifetime = Mathf.Max(.1f, cfg.groundLifetime);
            // 12차 1단계: 수직 상승 -> 순항 -> 수직 하강(직각 꺾임) 대신 방향이 끊기지 않는 포물선. 핵(BeginCoordinateApproach)은 예전 경로 그대로다
            routeBody = body; route = null;
            Transform frame = body.transform;
            arc = new ArcFlight(frame.InverseTransformPoint(transform.position), frame.InverseTransformDirection(direction), speed, cfg.groundArcPeakRatio, cfg.groundTurnSpeedDeg);
        }

        public void BeginCoordinateApproach(CelestialBody body, Vector3 localDirection, float cruiseHeight, System.Action<Missile> arrived)
        {
            arc = null;
            coordinate = localDirection.normalized * body.Radius;
            coordinateArrival = arrived;
            pointGuidance = null; pointReached = null;
            SetSurfacePath(body, cruiseHeight);
        }

        void SetSurfacePath(CelestialBody body, float height)
        {
            routeBody = body;
            route = new SurfaceFlightPath(body.transform.InverseTransformPoint(transform.position), body.Radius + Mathf.Max(0f, height));
        }

        /// <summary>같은 발사체/수명/목록/정리 경로에 지점 유도를 연결한다. waypoint 도착 콜백의 false는 다음 구간, true는 폭발 완료다.</summary>
        public void InitPointFlight(float metersPerSecond, float seconds, System.Func<Missile, Vector3> guidance, System.Func<Missile, bool> reached)
        {
            target = null;
            directGroundBody = null; route = null; routeBody = null; coordinateArrival = null; arc = null;
            launchOwner = null; collideWithWorld = false;
            speed = Mathf.Max(1, metersPerSecond);
            lifetime = Mathf.Max(.01f, seconds);
            pointGuidance = guidance; pointReached = reached;
            direction = transform.forward;
            Age = 0; Steps = 0; Outcome = MissileOutcome.Flying;
            enabled = true;
            if (!Active.Contains(this)) Active.Add(this);
        }

        void OnEnable()
        {
            if (Outcome == MissileOutcome.Flying && speed > 0f && !Active.Contains(this)) Active.Add(this);
        }

        void OnDisable()
        {
            Active.Remove(this);
        }

        void Update()
        {
            if (SimulationLoop.IsDriving) return; // 5차 1단계: 시간 배속 중에는 SimulationLoop 가 하위 스텝마다 Step 을 부른다
            Step(Time.deltaTime);
        }

        /// <summary>한 프레임 진행: 표적 쪽으로 방향을 돌리고, 날아가고, 명중을 판정하고, 수명을 줄인다.</summary>
        public void Step(float dt)
        {
            GameManager gm = GameManager.Instance;
            if (gm != null && gm.State != GameState.Playing) return;
            if (Outcome != MissileOutcome.Flying || !(dt > 0f)) return;
            Steps++;
            if (arc != null)
            {
                StepArc(dt);
                return;
            }
            if (route != null)
            {
                StepSurface(dt);
                return;
            }
            if (pointGuidance != null)
            {
                StepPoint(dt);
                return;
            }
            Age += dt;

            Vector3 from = transform.position;
            bool tracking = IsTracking;
            Vector3 targetNow = default;
            if (tracking)
            {
                targetNow = target.TargetPosition;
                Vector3 toTarget = targetNow - from;
                // 12차 1단계: 표적 속도로 도착 시각만큼 앞선 요격점을 겨눠 옆으로 빠르게 지나가는 표적에서도 급하게 꺾지 않는다
                Vector3 toAim = toTarget;
                if (leadWeight > 0f)
                {
                    Vector3 measured = Vector3.ClampMagnitude((targetNow - lastTargetPosition) / dt, speed * 4f);
                    targetVelocity = velocityKnown ? Vector3.Lerp(targetVelocity, measured, 1f - Mathf.Exp(-dt / .05f)) : measured;
                    velocityKnown = true;
                    toAim += targetVelocity * (leadWeight * Mathf.Min(toTarget.magnitude / Mathf.Max(speed, .1f), 3f));
                }
                if (toAim.sqrMagnitude > 1e-8f)
                {
                    direction = Vector3.RotateTowards(direction, toAim.normalized, turnSpeedDeg * Mathf.Deg2Rad * dt, 0f);
                }
            }
            Vector3 to = from + direction * (speed * dt);
            bool sphereHit = false;
            float fraction = 0;

            if (tracking)
            {
                // 표적에 대한 상대 위치의 선분: 시작 = (미사일 시작 - 지난 번 본 표적 위치), 끝 = (미사일 끝 - 지금 표적 위치)
                Vector3 relStart = from - lastTargetPosition;
                Vector3 relEnd = to - targetNow;
                float closest = ShieldMath.SegmentMinDistanceToOrigin(relStart, relEnd);
                if (closest < ClosestApproach) ClosestApproach = closest;

                float radius = target.HitRadius + hitMargin;
                sphereHit = ShieldMath.SegmentSphereEntry(relStart, relEnd, radius, out fraction);
            }
            Vector3 flightEnd = sphereHit ? Vector3.Lerp(from, to, fraction) : to;
            // Stop the physical flight at first contact. Across the remaining hit margin, check
            // toward the target at that same instant so a thin wall in front still protects it.
            if (collideWithWorld && (WorldBlock(from, flightEnd, out Vector3 obstruction) ||
                sphereHit && WorldBlock(flightEnd, Vector3.Lerp(lastTargetPosition, targetNow, fraction), out obstruction)))
            {
                HitPoint = obstruction; transform.position = HitPoint;
                Outcome = MissileOutcome.Blocked; Fx.Spark(HitPoint); CombatAudio.Hit(HitWeapon.Missile, HitPoint); Finish(); return;
            }
            if (tracking)
            {
                if (sphereHit)
                {
                    HitPoint = flightEnd;
                    transform.position = HitPoint;
                    Outcome = MissileOutcome.Hit;
                    Fx.Spark(HitPoint);
                    CombatAudio.Hit(HitWeapon.Missile, HitPoint);   // 9차 4단계: 맞은 자리의 폭발음 (피해 규칙 앞뒤를 바꾸지 않는다)
                    target.TakeDamage(damage);
                    Finish();
                    return;
                }
                lastTargetPosition = targetNow;
            }

            transform.position = to;
            transform.rotation = Quaternion.LookRotation(direction);
            if (Age >= lifetime)
            {
                Outcome = MissileOutcome.Expired;
                Finish();
            }
        }

        void Finish()
        {
            Active.Remove(this);
            Destroy(gameObject);
        }

        /// <summary>
        /// 12차 1단계: 지상 표적 호 비행 한 프레임. 천체 로컬 좌표에서 1/120초 이하 하위 스텝으로 <see cref="ArcFlight"/> 를 돌리고(방향 회전율 제한), 표적 반지름 안으로 들어오면 명중이다.
        /// 표적이 죽었으면 마지막 방향으로 직진한다 (예전과 같다).
        /// </summary>
        void StepArc(float dt)
        {
            float flightTime = Mathf.Min(dt, Mathf.Max(0, lifetime - Age));
            if (routeBody == null || !IsTracking)
            {
                transform.position += direction * (speed * flightTime);
                Age += flightTime;
            }
            else
            {
                Transform frame = routeBody.transform;
                int sub = Mathf.Max(1, Mathf.CeilToInt(flightTime * 120f));
                double h = flightTime / (double)sub;
                float radius = target.HitRadius + hitMargin;
                bool hit = false; Vector3 hitLocal = default; double used = 0;
                for (int i = 0; i < sub && !hit; i++)
                {
                    Vector3 targetLocal = frame.InverseTransformPoint(target.TargetPosition);
                    hit = arc.Step(h, targetLocal, radius, out double consumed, out hitLocal);
                    used += consumed;
                }
                Age += (float)used;
                lastTargetPosition = target.TargetPosition;
                Vector3 worldPosition = frame.TransformPoint(hit ? hitLocal : arc.LocalPosition);
                Vector3 worldDirection = frame.TransformDirection(arc.LocalDirection);
                if (worldDirection.sqrMagnitude > 1e-10f) { direction = worldDirection.normalized; transform.rotation = Quaternion.LookRotation(direction); }
                transform.position = worldPosition;
                ClosestApproach = Mathf.Min(ClosestApproach, Vector3.Distance(worldPosition, lastTargetPosition));
                if (hit)
                {
                    // 명중 반지름 안에서 닿은 점을 표적 위치로 옮긴다: 예전 호 비행(지표 경로)처럼 맞은 점 오차가 0 이다 (옮기는 거리는 명중 반지름 이하다)
                    Outcome = MissileOutcome.Hit; HitPoint = lastTargetPosition; transform.position = HitPoint;
                    Fx.Spark(HitPoint, frame); CombatAudio.Hit(HitWeapon.Missile, HitPoint); target.TakeDamage(damage);
                    Finish();
                    return;
                }
            }
            if (Age >= lifetime - 1e-5f) { Outcome = MissileOutcome.Expired; Finish(); }
        }

        void StepSurface(float dt)
        {
            float flightTime = Mathf.Min(dt, Mathf.Max(0, lifetime - Age));
            if (routeBody == null || (coordinateArrival == null && !IsTracking))
            {
                // A projectile whose target died keeps its last heading and never acquires another one.
                transform.position += direction * (speed * flightTime);
                Age += flightTime;
            }
            else
            {
                Transform frame = routeBody.transform;
                Vector3 goal = coordinate;
                if (coordinateArrival == null)
                {
                    lastTargetPosition = target.TargetPosition;
                    goal = frame.InverseTransformPoint(lastTargetPosition);
                }
                Vector3 previous = route.LocalPosition;
                bool reached = route.Advance(goal, (double)speed * flightTime, out double consumed);
                Vector3 current = route.LocalPosition;
                Vector3 delta = frame.TransformDirection(current - previous);
                if (delta.sqrMagnitude > 1e-10f)
                {
                    direction = delta.normalized;
                    transform.rotation = Quaternion.LookRotation(direction);
                }
                transform.position = frame.TransformPoint(current);
                Age += (float)(consumed / speed);
                if (coordinateArrival == null) ClosestApproach = Mathf.Min(ClosestApproach, Vector3.Distance(current, goal));
                if (reached)
                {
                    Outcome = MissileOutcome.Hit; HitPoint = transform.position;
                    if (coordinateArrival != null) coordinateArrival(this);
                    else { Fx.Spark(HitPoint, frame); CombatAudio.Hit(HitWeapon.Missile, HitPoint); target.TakeDamage(damage); }
                    Finish();
                    return;
                }
            }
            if (Age >= lifetime - 1e-5f) { Outcome = MissileOutcome.Expired; Finish(); }
        }

        bool WorldBlock(Vector3 from, Vector3 to, out Vector3 obstruction)
        {
            obstruction = from;
            GameManager manager = GameManager.Instance;
            if (directGroundBody != null && manager != null && manager.Resources != null &&
                manager.Resources.TreeBlocksSegment(directGroundBody, from, to)) return true;
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            if (!(distance > 0f) || !Hitscan.Cast(new Ray(from, delta / distance), distance, launchOwner, out RaycastHit hit)) return false;
            if (IsTracking && target is Component component && component != null && hit.collider.transform.IsChildOf(component.transform))
                return false;
            obstruction = hit.point;
            return true;
        }

        void StepPoint(float dt)
        {
            float remaining = Mathf.Min(dt, Mathf.Max(0, lifetime - Age));
            // 안전 이탈 구간에서 남은 프레임 시간을 다음 구간에 넘겨 속도300m/s를 유지한다.
            for (int waypoint = 0; waypoint < 4 && remaining > 0; waypoint++)
            {
                if (route != null) { StepSurface(remaining); return; }
                Vector3 goal = pointGuidance(this);
                Vector3 delta = goal - transform.position;
                float distance = delta.magnitude;
                if (distance > 1e-6f) direction = delta / distance;
                float travelTime = Mathf.Min(remaining, distance / speed);
                transform.position = Vector3.MoveTowards(transform.position, goal, speed * travelTime);
                transform.rotation = Quaternion.LookRotation(direction);
                Age += travelTime;
                remaining -= travelTime;
                if (distance > speed * travelTime + 1e-4f) break;
                if (pointReached != null && pointReached(this))
                {
                    HitPoint = transform.position;
                    Outcome = MissileOutcome.Hit;
                    Finish();
                    return;
                }
            }
            if (Age >= lifetime - 1e-5f)
            {
                Outcome = MissileOutcome.Expired;
                Finish();
            }
        }
    }
}
