using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 한 번의 조종 입력 (한 스텝) (3차 2단계). 시험은 이 값을 직접 만들어 <c>Spaceship.Step</c> 에 넣는다 (GameInput 을 거치지 않는다).
    /// 실제 게임에서는 <c>SpaceshipSystem</c> 이 GameInput 에서 만든다.
    /// </summary>
    public struct ShipInput
    {
        /// <summary>추력 축 (각 -1~1): D/A, R/F, W/S.</summary>
        public Vector3 Thrust;
        public bool LandingPressed;

        /// <summary>이번 스텝에 마우스로 돌리려는 각도 (도): x = 요(오른쪽 +), y = 피치(기수를 위로 들면 +)</summary>
        public Vector2 LookDegrees;

        /// <summary>롤 입력 (-1~1): E = +1 (오른쪽으로 기울임), Q = -1</summary>
        public float Roll;

        /// <summary>부스트(Shift)</summary>
        public bool Boost;

        /// <summary>감속 보조를 켜고 끈다 (X, 이번 스텝에 눌림)</summary>
        public bool ToggleAssist;

        /// <summary>수평 자동 보정을 켜고 끈다 (H, 이번 스텝에 눌림)</summary>
        public bool ToggleLevel;

        /// <summary>고도 자동 유지 옵션을 켜고 끈다 (C, 이번 스텝에 눌림. 9차 6단계)</summary>
        public bool ToggleAltitudeHold;

        public bool HasThrust => Thrust.sqrMagnitude > 1e-6f;
    }

    /// <summary>지금 접지하면 어떻게 되는가 (착륙 판정 미리보기, HUD 의 '착륙 가능 여부')</summary>
    public enum LandingReadiness
    {
        /// <summary>착륙할 만큼 가깝지 않다 (고도가 다리 펼치는 고도보다 높다)</summary>
        Away = 0,
        /// <summary>경사 · 속도 모두 기준 안: 접지하면 착륙한다</summary>
        Ready = 1,
        /// <summary>경사가 기준(landingMaxTiltDeg)보다 크다: 접지하면 튕긴다</summary>
        TooTilted = 2,
        /// <summary>속도가 기준(landingMaxSpeed)보다 빠르다: 접지하면 튕긴다</summary>
        TooFast = 3,
        /// <summary>경사 · 속도 모두 기준을 넘었다</summary>
        TiltedAndFast = 4,
    }

    /// <summary>우주선의 순수 계산 (3차 2단계): 속도 상한 · 착륙 판정 · 감속 보조 · 수평 보정 · 착륙 다리 목표. 시험이 값을 직접 넣어 본다.</summary>
    public static class SpaceshipMath
    {
        /// <summary>천체 근처인가: 지표로부터 고도가 <c>nearAltitude</c> 보다 낮다</summary>
        public static bool IsNear(float altitude, SpaceshipConfig c) => altitude < c.nearAltitude;

        /// <summary>
        /// 우주선이 받는 중력 가속도 (m/s^2) = 천체 표면 중력 x <see cref="SpaceshipConfig.gravityScale"/> (9차 6단계, 기본 0.7 -> 22 이면 15.4).
        /// 숫자가 아니거나 무한이면 기본 0.7, 음수면 0 (중력 없음). 우주선에만 쓴다: 플레이어 · 파편의 중력은 천체 중력 그대로다.
        /// </summary>
        public static float ShipGravity(float bodyGravity, SpaceshipConfig c)
        {
            float scale = float.IsNaN(c.gravityScale) || float.IsInfinity(c.gravityScale) ? 0.7f : Mathf.Max(0f, c.gravityScale);
            return bodyGravity * scale;
        }

        /// <summary>최고 속도 (지표 기준 상대 속도): 천체 근처 150 / 먼 곳 600, 부스트 중에는 x3</summary>
        public static float MaxSpeed(float altitude, SpaceshipConfig c, bool boost)
        {
            float speed = IsNear(altitude, c) ? c.nearMaxSpeed : c.farMaxSpeed;
            return boost ? speed * c.boostSpeedMultiplier : speed;
        }

        /// <summary>
        /// 착륙 판정 (접지하는 순간): 경사가 <c>landingMaxTiltDeg</c> 이하이고 속도가 <c>landingMaxSpeed</c> 이하면 Ready (경계 값 포함), 아니면 이유에 따라 TooTilted / TooFast / TiltedAndFast.
        /// </summary>
        public static LandingReadiness Evaluate(float tiltDeg, float relativeSpeed, SpaceshipConfig c)
        {
            bool tilted = tiltDeg > c.landingMaxTiltDeg;
            bool fast = relativeSpeed > c.landingMaxSpeed;
            if (tilted && fast) return LandingReadiness.TiltedAndFast;
            if (tilted) return LandingReadiness.TooTilted;
            if (fast) return LandingReadiness.TooFast;
            return LandingReadiness.Ready;
        }

        /// <summary>착륙 경사: 우주선 위쪽 방향과 지표 위쪽 방향 사이의 각도 (도)</summary>
        public static float Tilt(Vector3 shipUp, Vector3 surfaceUp) => Vector3.Angle(shipUp, surfaceUp);

        /// <summary>
        /// 착륙 다리 목표 (1 = 펼침, 0 = 접음): 고도가 펼치는 고도보다 낮으면 펼치고, 접는 고도보다 높으면 접는다. 그 사이에서는 지금 쪽을 유지한다 (경계에서 깜박이지 않게).
        /// </summary>
        public static float GearTarget(float altitude, float currentDeploy, SpaceshipConfig c)
        {
            if (altitude < c.gearDeployAltitude) return 1f;
            if (altitude > c.gearRetractAltitude) return 0f;
            return currentDeploy >= 0.5f ? 1f : 0f;
        }

        /// <summary>value 를 target 쪽으로 최대 maxDelta 만큼 옮긴다</summary>
        public static float StepToward(float value, float target, float maxDelta) => Mathf.MoveTowards(value, target, maxDelta);

        /// <summary>
        /// 감속 보조: 기체 로컬 속도(x 오른쪽, y 위, z 앞)에서 <b>입력이 없는 축</b>의 속도를 assistAccel x dt 만큼 0 쪽으로 줄인다 (0 을 넘어 반대로 가지 않는다).
        /// 입력이 있는 축은 건드리지 않는다. 천체 근처에서 중력이 매 스텝 더하는 만큼(22 x dt)보다 크게 줄이므로 입력이 없으면 제자리에 뜬 채 멈춘다.
        /// </summary>
        public static Vector3 ApplyAssist(Vector3 localVelocity, Vector3 thrust, float assistAccel, float dt)
        {
            float step = assistAccel * dt;
            if (Mathf.Abs(thrust.x) < 0.01f) localVelocity.x = Mathf.MoveTowards(localVelocity.x, 0f, step);
            if (Mathf.Abs(thrust.y) < 0.01f) localVelocity.y = Mathf.MoveTowards(localVelocity.y, 0f, step);
            if (Mathf.Abs(thrust.z) < 0.01f) localVelocity.z = Mathf.MoveTowards(localVelocity.z, 0f, step);
            return localVelocity;
        }

        /// <summary>속도 상한: 속도 크기가 max 를 넘으면 decel x dt 만큼씩 줄여 max 로 맞춘다 (한 스텝에 max 아래로는 내리지 않는다)</summary>
        public static Vector3 LimitSpeed(Vector3 velocity, float max, float decel, float dt)
        {
            return LimitSpeed(velocity, velocity.magnitude, max, decel, dt);
        }

        /// <summary>
        /// 속도 상한 (한 스텝): velocity 는 이번 스텝에 추력 · 중력 · 보조를 더한 뒤의 속도, speedBefore 는 이 스텝을 시작할 때의 속도 크기다.
        /// 시작할 때 이미 상한(max) 이하였으면 이번 스텝의 추력이 더 커도 max 를 <b>절대 넘지 못한다</b> (부스트 추력 가속 140 이 초과 속도 감속 120 보다 커서, 감속만으로는 상한을 지키지 못했던 결함을 막는다).
        /// 시작할 때 이미 넘어 있었으면(부스트를 끄거나 천체 근처로 들어옴) 이번 스텝에는 speedBefore - decel x dt 까지만 허용해 서서히 줄이고, 추력이 있어도 더 빨라지지 않으며 max 아래로는 내리지 않는다.
        /// </summary>
        public static Vector3 LimitSpeed(Vector3 velocity, float speedBefore, float max, float decel, float dt)
        {
            float speed = velocity.magnitude;
            if (speed < 1e-6f) return velocity;
            float allowed = speedBefore <= max ? max : Mathf.Max(max, speedBefore - decel * dt);
            if (speed <= allowed) return velocity;
            return velocity * (allowed / speed);
        }

        /// <summary>
        /// 수평 자동 보정이 이번 스텝에 기체 앞쪽 축 둘레로 돌릴 각도 (도, 부호 있음, 최대 maxDegrees): 기체 위쪽을 '앞쪽 축에 수직인 평면에 투영한 지표 위쪽'에 맞춘다.
        /// 기수가 거의 위나 아래를 향해 투영이 사라지면 0 (롤 기준이 없다).
        /// </summary>
        public static float LevelRollDelta(Vector3 forward, Vector3 up, Vector3 surfaceUp, float maxDegrees)
        {
            Vector3 f = forward.normalized;
            Vector3 target = Vector3.ProjectOnPlane(surfaceUp, f);
            if (target.sqrMagnitude < 0.0025f) return 0f;   // 기수가 지표 위쪽에서 약 87도 안: 롤 기준이 모호하다
            Vector3 current = Vector3.ProjectOnPlane(up, f);
            if (current.sqrMagnitude < 1e-8f) return 0f;
            float angle = Vector3.SignedAngle(current, target, f);
            return Mathf.Clamp(angle, -maxDegrees, maxDegrees);
        }
    }
}
