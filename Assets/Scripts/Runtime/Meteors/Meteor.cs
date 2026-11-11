using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>운석 하나가 끝났을 때(지표 충돌 또는 격추)의 기록. <see cref="Meteor.Ended"/> 이벤트로 알린다.</summary>
    public struct MeteorEnd
    {
        /// <summary>끝난 운석 (이벤트 처리 중에는 아직 살아 있는 객체이고, 프레임 끝에 파괴된다)</summary>
        public Meteor Meteor;
        public MeteorSize Size;
        /// <summary>true = 지표에 닿았다(충돌), false = 격추당했다</summary>
        public bool Impacted;
        /// <summary>
        /// 끝난 순간 운석 바로 아래 지표 점 (행성 로컬 좌표). 충돌이면 실제 충돌 지점이고(충돌 프레임 안의 접촉 시각을 보간한 자전 각도로 구한다 - Meteor.Advance 참고),
        /// 격추면 파편이 떨어질 자리의 기준이다.
        /// </summary>
        public Vector3 LocalPoint;
        /// <summary>생성할 때 정해 둔 목표 충돌 방향(행성 로컬 단위 벡터)이 있었는가 (웨이브가 만든 운석만 있다)</summary>
        public bool HasPrediction;
        public Vector3 PredictedLocalDirection;
        /// <summary>
        /// true = 보호막 돔에 닿아 흡수돼 사라졌다 (2차 4단계). 격추(<see cref="Impacted"/> false)도 지표 충돌(true)도 아니다:
        /// 이때 Impacted 는 false 이고 파편은 없다. <see cref="LocalPoint"/> 는 흡수된 자리 바로 아래 지표 점이다.
        /// </summary>
        public bool Absorbed;
        /// <summary>
        /// true = 소행성에 부딪혀 사라졌다 (2차 7단계). 격추 · 지표 충돌 · 흡수 어느 것도 아니다: 이때 Impacted · Absorbed 는 false 이고 파편은 없으며 행성 생명력은 줄지 않는다
        /// (소행성에는 생명력이 없다). <see cref="LocalPoint"/> 는 <b>그 소행성의 로컬 좌표</b>로 본 충돌 지점(지표 위)이고 <see cref="Asteroid"/> 가 그 소행성이다.
        /// </summary>
        public bool AsteroidImpact;
        /// <summary>부딪힌 소행성 (<see cref="AsteroidImpact"/> 일 때만, 아니면 null)</summary>
        public Asteroid Asteroid;
    }

    /// <summary>
    /// 낙하하는 운석. 행성 중심을 향해 일직선으로 떨어지고, 체력이 0이 되면 격추되어 파편을 떨어뜨리며,
    /// 지표에 닿으면 크기별 피해 반경 안의 시설을 부수고 행성 생명력을 깎는다.
    /// 2차 7단계: 떨어지는 경로에서 소행성(움직이는 천체)과 부딪히면 거기서 사라지고 소행성 위 피해 반경 안의 시설만 부순다
    /// (행성 생명력 변화 없음 · 파편 없음 · 소행성에는 생명력이 없다). 운석은 소행성 중력의 영향을 받지 않고 여전히 행성 중심으로 곧게 떨어진다.
    /// </summary>
    public sealed class Meteor : MonoBehaviour, ICombatTarget
    {
        /// <summary>떠 있는 모든 운석. 포탑의 표적 탐색이 이 목록을 쓴다.</summary>
        public static readonly List<Meteor> Active = new List<Meteor>();

        /// <summary>
        /// 운석이 충돌하거나 격추될 때마다 알린다. 충돌 지점(행성 로컬)을 통계/테스트가 쓸 수 있게 하려는 것이다.
        /// 정적 이벤트라서 구독한 쪽이 반드시 해제해야 한다 (플레이 모드 진입 때 초기화된다).
        /// </summary>
        public static event System.Action<MeteorEnd> Ended;

        Planet planet;
        GameConfig config;
        DetectionSystem detection;
        Vector3 spinAxis = Vector3.up;
        // 낙하 상태: 행성 중심에서 본 방향(낙하 내내 일정) + 중심까지 거리(double). 월드 위치는 매 프레임 (중심 + 방향 x 거리)로 다시 만든다.
        // 2차 2단계에서 생성 고도가 200m -> 8000m 가 되어 한 번 떨어지는 동안 수만 프레임이 쌓인다: 위치에 매 프레임 이동량을 더해 가면
        // float 반올림이 한쪽으로 쌓여 (1/60초 프레임에서 충돌 지점이 직선 방향에서 대형 최대 1.372m 벗어나고 낙하 프레임 수가 최대 13프레임 달라짐: DropZoneFallPlayTests 의 이전 방식 재현 대조군) 상태로 들고 있는 방식으로 바꿨다.
        Vector3 fallDirection = Vector3.down;
        double fallDistance;
        Vector3 lastWrittenPosition;
        bool fallStateValid;
        // 충돌 프레임 보간용: 생성 때 / 지난 Advance 때의 행성 누적 자전 각도 (도). 충돌 프레임에서 접촉 시각의 자전 각도를 이 값과 지금 각도 사이로 구한다.
        double spinAtLastAdvance;
        // 충돌 프레임에서 정한 접촉 순간의 지표 방향 (행성 로컬 단위 벡터). Impact 가 충돌 지점으로 쓴다.
        bool hasContact;
        Vector3 contactLocalDirection;

        /// <summary>
        /// 관찰용(테스트): 낙하 상태(방향, 거리)를 transform 위치에서 새로 읽은 횟수. 생성할 때 1회, 이후에는 누군가 transform 을 직접 옮겼을 때만 늘어야 한다
        /// (Advance 가 스스로 쓴 위치를 외부 이동으로 오인해 매 프레임 다시 읽으면 float 반올림 누적이 되살아난다).
        /// </summary>
        public int FallStateCaptures { get; private set; }

        public MeteorSize Size { get; private set; }
        public MeteorConfig Settings { get; private set; }
        /// <summary>샌드박스(F7)가 만든 운석. '소환물 모두 지우기'가 이 표식으로 웨이브 운석과 가른다 (인스턴스 필드: 정적 목록은 시험 사이에 샌다).</summary>
        public bool SandboxSpawned { get; internal set; }
        public float Health { get; private set; }
        public bool IsAlive { get; private set; }

        /// <summary>
        /// 방어시설의 표적이 될 수 있는가 (<see cref="TargetSelector"/> 가 후보를 거를 때 쓰는 유일한 판정 지점).
        /// 살아 있고 탐지됐어야 한다 (2차 5단계: <see cref="IsDetected"/>). 포탑 · 미사일 발사대 · 레이저가 모두 이 한 곳을 거치므로 시설 코드에는 탐지 분기가 없다.
        /// 플레이어 권총(히트스캔)은 이 값을 쓰지 않는다 - 콜라이더에 맞으면 탐지 여부와 무관하게 피해를 준다. 이미 날고 있는 미사일도 이 값이 아니라 IsAlive 로 추적을 이어 간다.
        /// </summary>
        public bool IsPresent => IsAlive && isActiveAndEnabled;
        public bool IsTargetable => IsPresent && IsDetected;
        public CombatTargetKind Kind => CombatTargetKind.Meteor;
        public float HitRadius => Settings != null ? Settings.visualRadius : 0f;
        public Vector3 Velocity => FallVelocity;

        /// <summary>
        /// 탐지됐는가 (2차 5단계): 지표 위 고도 &lt;= 예상 낙하 지점의 탐지 고도. 값은 <see cref="DetectionSystem"/> 이 캐시한다(운석 이동 · 레이더 · 전력 변화 때만 다시 계산).
        /// 탐지 시스템이 없으면(게임 매니저 없는 환경) 항상 탐지된 것으로 본다.
        /// </summary>
        public bool IsDetected
        {
            get
            {
                DetectionSystem d = detection;
                return d == null || d.IsDetected(this);
            }
        }

        /// <summary>이 운석의 예상 낙하 지점에서의 탐지 고도 (m, 지표 위). 탐지 시스템이 없으면 +무한대.</summary>
        public float DetectionAltitude
        {
            get
            {
                DetectionSystem d = detection;
                return d == null ? float.PositiveInfinity : d.DetectionAltitudeFor(this);
            }
        }

        // 탐지 캐시 (DetectionSystem 이 채운다): 계산한 에포크 / 결과 / 그때의 탐지 고도. 에포크가 -1 이면 아직 계산 안 함(또는 이 운석이 움직여 무효)
        internal int DetectionEpoch = -1;
        internal bool DetectedCache;
        internal bool RadarWarningCache;
        internal float DetectionAltitudeCache;
        bool radarWarningAnnounced;

        internal void AnnounceRadarWarning()
        {
            if (radarWarningAnnounced) return;
            radarWarningAnnounced = true;
            CombatAudio.MeteorWarning();
        }

        /// <summary>
        /// 지표 위 고도 (m) = 행성 중심까지 거리 - 행성 반지름 (탐지 판정의 운석 고도). 낙하 상태(double)에서 읽고, 누가 transform 을 직접 옮겼으면 그 위치에서 잰다.
        /// 행성이 없으면 0.
        /// </summary>
        public double AltitudeMeters
        {
            get
            {
                if (planet == null) return 0.0;
                return CurrentDistanceToCenter() - planet.Radius;
            }
        }

        /// <summary>
        /// 예상 낙하 지점 (행성 로컬 단위 방향). 웨이브 운석은 생성 때 정한 목표(<see cref="PredictedImpactLocal"/>)이고,
        /// 없는 운석(테스트가 직접 만든 것 등)은 지금 낙하 방향을 낙하 시간(<see cref="SecondsToImpact"/>) 동안의 행성 자전만큼 돌려 구한다
        /// (<see cref="DetectionMath.ImpactLocalDirection"/>, 2단계 <see cref="DropZoneMath.SpawnDirection"/> 의 역). 죽은 행성은 더 돌지 않는다.
        /// </summary>
        public Vector3 ImpactLocalDirection
        {
            get
            {
                if (HasPredictedImpact) return PredictedImpactLocal;
                if (planet == null) return Vector3.up;
                float seconds = SecondsToImpact;
                if (float.IsInfinity(seconds) || float.IsNaN(seconds)) seconds = 0f;
                float rate = planet.IsDead ? 0f : planet.RotationSpeedDeg;
                return DetectionMath.ImpactLocalDirection(CurrentFallDirection(), planet.Axis, planet.SpinDegrees, rate, seconds);
            }
        }

        double CurrentDistanceToCenter()
        {
            Vector3 p = transform.position;
            if (!IsFallStateStale(p)) return fallDistance;
            Vector3 c = planet.Center;
            double dx = (double)p.x - c.x, dy = (double)p.y - c.y, dz = (double)p.z - c.z;
            return System.Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        Vector3 CurrentFallDirection()
        {
            Vector3 p = transform.position;
            if (!IsFallStateStale(p)) return fallDirection;
            Vector3 offset = p - planet.Center;
            return offset.sqrMagnitude > 1e-12f ? offset.normalized : Vector3.up;
        }

        /// <summary>표적 선정이 쓰는 운석 중심 (월드 좌표)</summary>
        public Vector3 TargetPosition => transform.position;
        public Vector3 FallVelocity => planet != null ? -CurrentFallDirection() * Mathf.Max(0, Settings.fallSpeed) : Vector3.zero;

        /// <summary>
        /// 지표에 닿기까지 남은 시간 (초) = max(0, (운석 중심에서 행성 중심까지 거리 - (행성 반지름 + 운석 시각 반지름)) / 낙하 속도).
        /// <see cref="Advance"/> 의 접촉 판정과 같은 식이고 거리는 낙하 상태(double)를 쓴다. 누가 transform 을 직접 옮겼으면 Advance 가 받아들일 그 위치에서 잰다.
        /// 낙하 속도가 0 이면(떠 있는 운석) 닿을 때까지 +무한대, 살아 있지 않거나 행성이 없으면 +무한대.
        /// 4단계(미사일/레이저)와 5단계(탐지)도 이 값을 쓴다.
        /// </summary>
        public float SecondsToImpact
        {
            get
            {
                if (!IsAlive || planet == null) return float.PositiveInfinity;
                double distance = IsFallStateStale(transform.position) ? (transform.position - planet.Center).magnitude : fallDistance;
                return TargetSelector.SecondsToImpact(distance, planet.Radius, Settings.visualRadius, Settings.fallSpeed);
            }
        }

        /// <summary>웨이브가 이 운석에 정해 준 목표 충돌 방향(행성 로컬 단위 벡터)이 있는가</summary>
        public bool HasPredictedImpact { get; private set; }

        /// <summary>목표 충돌 방향 (행성 로컬). 생성 방향은 낙하 시간 동안의 자전만큼 미리 돌려 이 방향에 떨어지게 정해졌다.</summary>
        public Vector3 PredictedImpactLocal { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Active.Clear();
            Ended = null;
        }

        /// <summary>웨이브가 생성 때 정한 목표 충돌 방향(행성 로컬)을 기록한다.</summary>
        public void SetPredictedImpact(Vector3 localDirection)
        {
            PredictedImpactLocal = localDirection;
            HasPredictedImpact = true;
            DetectionEpoch = -1; // 낙하 지점이 정해졌다 -> 탐지 고도를 다시 계산한다
        }

        public void Init(MeteorSize size, GameManager gm) => Init(size, gm, null);

        /// <summary>
        /// custom 이 있으면 이 운석 하나만 그 값을 쓴다(샌드박스가 복제본의 지름 · 체력 · 피해 반경 · 낙하 속도를 바꾼 것). 설정 자체는 건드리지 않는다.
        /// </summary>
        public void Init(MeteorSize size, GameManager gm, MeteorConfig custom)
        {
            Size = size;
            config = gm.Config;
            Settings = custom ?? config.GetMeteor(size);
            planet = gm.Planet;
            detection = gm.Detection;
            Health = Settings.health;
            IsAlive = true;
            DetectionEpoch = -1;
            radarWarningAnnounced = false;
            transform.localScale = Vector3.one * (Settings.visualRadius * 2f);
            spinAxis = Random.onUnitSphere;
            if (planet != null)
            {
                CaptureFallState();
                spinAtLastAdvance = planet.SpinDegrees;
            }
            if (!Active.Contains(this)) Active.Add(this);
        }

        /// <summary>지금 transform 위치를 낙하 상태(방향, 거리)로 읽어 둔다.</summary>
        void CaptureFallState()
        {
            FallStateCaptures++;
            Vector3 offset = transform.position - planet.Center;
            double distance = offset.magnitude;
            if (distance < 1e-6)
            {
                fallDirection = Vector3.up;
                fallDistance = 0.0;
            }
            else
            {
                fallDirection = offset / (float)distance;
                fallDistance = distance;
            }
            lastWrittenPosition = transform.position;
            fallStateValid = true;
        }

        /// <summary>낙하 상태가 아직 없거나, 마지막으로 쓴 위치와 transform 이 다른가(= 누가 직접 옮겼다)</summary>
        bool IsFallStateStale(Vector3 position)
        {
            return !fallStateValid || position.x != lastWrittenPosition.x || position.y != lastWrittenPosition.y || position.z != lastWrittenPosition.z;
        }

        void OnEnable()
        {
            if (IsAlive && !Active.Contains(this)) Active.Add(this);
        }

        void OnDisable()
        {
            Active.Remove(this);
        }

        void Update()
        {
            if (SimulationLoop.IsDriving) return; // 5차 1단계: 시간 배속 중에는 SimulationLoop 가 하위 스텝마다 Advance 를 부른다
            Advance(Time.deltaTime);
        }

        /// <summary>낙하 진행. 지표에 닿는 순간 충돌 처리까지 한다.</summary>
        public void Advance(float dt)
        {
            GameManager gm = GameManager.Instance;
            if (gm != null && gm.State != GameState.Playing) return;
            if (!IsAlive || planet == null) return;

            // 누군가 transform 을 직접 옮겼으면(텔레포트) 그 위치를 새 낙하 상태로 받아들인다 (PlayerController 와 같은 규칙)
            if (IsFallStateStale(transform.position))
            {
                CaptureFallState();
            }

            double contact = planet.Radius + Settings.visualRadius; // 구체가 지표에 닿는 거리
            double step = (double)Settings.fallSpeed * dt;
            bool reachesGround = fallDistance - step <= contact;
            double endDistance = reachesGround ? contact : fallDistance - step;

            // 소행성 (2차 7단계): 이번 프레임에 움직일 선분 전체가 소행성(같은 프레임에 움직인 구)에 닿는지 '소행성 기준 상대 선분'으로 본다 (AsteroidCollisionMath).
            // 소행성이 없으면 계산하지 않는다. 가장 먼저 닿는 소행성 하나만 본다.
            Asteroid asteroid = null;
            double asteroidT = 0.0;
            DVec3 asteroidDirection = default;
            if (Asteroid.Active.Count > 0)
            {
                DVec3 center = DVec3.From(planet.Center);
                DVec3 along = DVec3.From(fallDirection);
                if (!Asteroid.TryIntercept(center + along * fallDistance, center + along * endDistance, Settings.visualRadius, out asteroid, out asteroidT, out asteroidDirection))
                {
                    asteroid = null;
                }
            }

            // 보호막 돔 (2차 4단계): 이번 프레임에 움직일 선분(지표에 닿는 프레임이면 접촉 위치까지)이 켜진 돔에 닿으면 지표 충돌보다 먼저 막힌다.
            // 선분 전체를 보므로 한 프레임에 돔 지름보다 멀리 움직여도 뚫고 지나가지 않는다. 돔은 행성과 함께 돌므로 행성이 이 프레임에 돈 만큼도 넘겨 준다.
            // 소행성에 먼저 닿는 프레임이면 선분을 소행성 접촉 지점까지만 돔에 넘긴다 (선분 위 접촉 순서: 소행성보다 먼저 닿는 돔만 막을 수 있다).
            if (ShieldGenerator.Generators.Count > 0)
            {
                Vector3 segmentEnd = planet.Center + fallDirection * (float)endDistance;
                if (asteroid != null) segmentEnd = Vector3.Lerp(transform.position, segmentEnd, (float)asteroidT);
                double turned = planet.SpinDegrees - spinAtLastAdvance;
                Quaternion undoSpin = turned == 0.0 ? Quaternion.identity : SphereMath.SpinRotation(planet.Axis, -turned);
                if (ShieldGenerator.Intercept(this, transform.position, segmentEnd, undoSpin, asteroid != null ? (float)asteroidT : 1f)) return;
            }

            if (asteroid != null)
            {
                ImpactAsteroid(asteroid, asteroidDirection);
                return;
            }

            if (reachesGround)
            {
                MarkContact(contact, step);
                Impact();
                return;
            }

            fallDistance -= step;
            transform.position = planet.Center + fallDirection * (float)fallDistance;
            lastWrittenPosition = transform.position;
            spinAtLastAdvance = planet.SpinDegrees;
            DetectionEpoch = -1; // 움직였다 -> 탐지 여부(고도)를 다음에 물을 때 다시 계산한다
            transform.Rotate(spinAxis, config.fx.meteorSpinDeg * dt, Space.World);
        }

        /// <summary>
        /// 충돌 프레임: 구체가 지표에 닿는 순간은 이 프레임 안(프레임이 시작한 뒤 f = 남은 거리 / 이번 프레임 이동량 지점)이다.
        /// 행성은 Planet.Update(실행 순서 -100)에서 이미 이 프레임만큼 끝까지 돌아 있으므로, 그대로 충돌 처리하면 접촉이 실제보다 최대 한 프레임 늦은 것과 같아
        /// 충돌 지점이 목표에서 자전 반대 방향으로 (자전 속도 x 반지름 x sinβ x dt) 만큼 밀린다 (1/60초에서 최대 1.4m, 0.333초 히치에서는 약 28m).
        /// 그래서 접촉 순간의 행성 자전 각도 = 지난 Advance(또는 생성) 때 각도와 지금 각도 사이를 f 로 보간한 값으로 충돌 지점(행성 로컬 방향)을 정한다.
        /// 관찰한 각도만 쓰므로 프레임 길이와 무관하고, 행성이 돌지 않은 채 Advance 만 부르는 호출(자전 0, 일부 테스트)에서는 보정이 0 이다.
        /// </summary>
        void MarkContact(double contact, double step)
        {
            double f = step > 0.0 ? System.Math.Min(1.0, System.Math.Max(0.0, (fallDistance - contact) / step)) : 1.0;
            double turnedAfterContact = (1.0 - f) * (planet.SpinDegrees - spinAtLastAdvance); // 접촉 뒤 이 프레임에서 행성이 더 돈 각도
            Quaternion poseAtContact = turnedAfterContact == 0.0
                ? planet.transform.rotation
                : SphereMath.SpinRotation(planet.Axis, -turnedAfterContact) * planet.transform.rotation;
            contactLocalDirection = (Quaternion.Inverse(poseAtContact) * fallDirection).normalized;
            hasContact = true;
        }

        public void TakeDamage(float amount)
        {
            if (!IsAlive || amount <= 0f) return;
            Health -= amount;
            if (Health <= 0f) ShootDown();
        }

        /// <summary>
        /// 보호막 돔에 닿아 흡수돼 사라진다 (2차 4단계, <see cref="ShieldGenerator.Intercept"/> 가 부른다). 격추도 지표 충돌도 아니다:
        /// 파편 없음 · 격추 통계(MeteorsShotDown) 없음 · 충돌 통계(MeteorImpacts) 없음, 흡수 통계(MeteorsAbsorbed)만 +1. 돔의 충돌 이펙트는 돔이 낸다.
        /// 끝났다는 이벤트(Ended)는 Absorbed = true 로 알린다.
        /// </summary>
        public void AbsorbedByShield(Vector3 contactPoint)
        {
            if (!IsAlive) return;
            IsAlive = false;
            Active.Remove(this);

            GameManager gm = GameManager.Instance;
            if (gm != null) gm.Stats.MeteorsAbsorbed++;
            ReportEnd(false, true, contactPoint);
            Destroy(gameObject);
        }

        /// <summary>보호막에 뚫린 뒤 남은 체력 (운석 체력 - 보호막 체력). 운석은 이 체력으로 계속 낙하한다.</summary>
        public void SetHealthAfterShield(float remaining)
        {
            if (!IsAlive) return;
            Health = remaining;
        }

        /// <summary>격추: 그 자리 아래 지표로 파편을 떨어뜨린다.</summary>
        public void Vaporize()
        {
            if (IsAlive) ShootDown(false);
        }

        /// <summary>샌드박스의 '소환물 모두 지우기': 통계 · 파편 · 종료 알림(<see cref="Ended"/>) 없이 조용히 없앤다. 격추(Vaporize)와 달리 격추 수를 올리지 않는다.</summary>
        internal void Discard()
        {
            if (!IsAlive) return;
            IsAlive = false;
            Active.Remove(this);
            Destroy(gameObject);
        }

        void ShootDown(bool fragments = true)
        {
            IsAlive = false;
            Active.Remove(this);

            GameManager gm = GameManager.Instance;
            if (gm != null) gm.Stats.MeteorsShotDown++;
            if (fragments)
            {
                Fx.MeteorBurst(transform.position, Settings.visualRadius);
                CombatAudio.MeteorShotDown(transform.position);   // 소리-2단계: 터지는 이펙트와 같은 순간 (조용한 증발 Vaporize 는 이펙트도 소리도 없다)
                Debris.Spawn(transform.position, Settings.debrisAmount);
            }
            ReportEnd(false);
            Destroy(gameObject);
        }

        /// <summary>
        /// 지표 충돌: 피해 반경 안 시설 파괴 + 행성 생명력 감소. Advance 가 부르면 접촉 순간의 지표 점(MarkContact)을, 직접 부르면 바로 아래 지표 점을 충돌 지점으로 쓴다.
        /// </summary>
        public void Impact()
        {
            if (!IsAlive) return;
            IsAlive = false;
            Active.Remove(this);

            // 접촉 지점은 행성 로컬로 정해져 있으므로 지금 행성 자세로 월드 점을 만든다 (건물은 행성의 자식이라 같은 자세를 따른다)
            Vector3 point = hasContact
                ? planet.Center + planet.transform.rotation * (contactLocalDirection * planet.Radius)
                : planet.SurfacePointBelow(transform.position);
            Fx.Impact(point, Settings.damageRadius);
            ImpactResolver.Resolve(planet, point, Settings.damageRadius, Settings.planetDamage);

            GameManager gm = GameManager.Instance;
            if (gm != null) gm.Stats.MeteorImpacts++;
            ReportEnd(true);
            Destroy(gameObject);
        }

        /// <summary>
        /// 소행성 충돌 (2차 7단계): 접촉 지점(소행성 로컬 방향)을 중심으로 크기별 기존 피해 반경(행성 충돌과 같은 설정 <c>meteors[].damageRadius</c>) 안의
        /// 그 소행성 위 시설을 모두 부순다 (<see cref="ImpactResolver"/> 를 소행성에 그대로 쓴다). 행성 생명력은 줄지 않고(소행성에는 생명력이 없다) 파편도 만들지 않는다.
        /// 통계는 소행성 충돌(AsteroidImpacts)만 +1 이다 (행성 충돌 MeteorImpacts 와 따로 센다). 이펙트는 기존 Fx.Impact.
        /// </summary>
        void ImpactAsteroid(Asteroid asteroid, DVec3 worldDirection)
        {
            if (!IsAlive) return;
            IsAlive = false;
            Active.Remove(this);

            // 소행성은 자전하지 않지만(회전 고정) 일반적으로 로컬 방향으로 바꿔 둔다: 건물은 소행성의 자식이라 로컬 좌표가 곧 위치다
            Quaternion rotation = asteroid.transform.rotation;
            Vector3 localDirection = (Quaternion.Inverse(rotation) * worldDirection.ToVector3()).normalized;
            Vector3 point = asteroid.Center + rotation * (localDirection * asteroid.Radius);
            Fx.Impact(point, Settings.damageRadius, asteroid.transform);   // 소행성은 움직이므로 충돌 이펙트도 소행성과 함께 간다
            ImpactResolver.Resolve(asteroid, point, Settings.damageRadius, 0f);

            GameManager gm = GameManager.Instance;
            if (gm != null) gm.Stats.AsteroidImpacts++;
            if (Ended != null)
            {
                Ended.Invoke(new MeteorEnd
                {
                    Meteor = this,
                    Size = Size,
                    Impacted = false,
                    Absorbed = false,
                    AsteroidImpact = true,
                    Asteroid = asteroid,
                    LocalPoint = localDirection * asteroid.Radius,
                    HasPrediction = HasPredictedImpact,
                    PredictedLocalDirection = PredictedImpactLocal,
                });
            }
            Destroy(gameObject);
        }

        /// <summary>끝난 순간 바로 아래 지표 점을 행성 로컬 좌표로 바꿔 Ended 로 알린다. absorbed 면 흡수된 자리(contactPoint) 아래 지표 점.</summary>
        void ReportEnd(bool impacted, bool absorbed = false, Vector3 contactPoint = default)
        {
            if (Ended == null || planet == null) return;
            Vector3 local;
            if (impacted && hasContact) local = contactLocalDirection * planet.Radius;
            else if (absorbed) local = planet.transform.InverseTransformPoint(planet.SurfacePointBelow(contactPoint));
            else local = planet.transform.InverseTransformPoint(planet.SurfacePointBelow(transform.position));
            Ended.Invoke(new MeteorEnd
            {
                Meteor = this,
                Size = Size,
                Impacted = impacted,
                Absorbed = absorbed,
                LocalPoint = local,
                HasPrediction = HasPredictedImpact,
                PredictedLocalDirection = PredictedImpactLocal,
            });
        }
    }
}
