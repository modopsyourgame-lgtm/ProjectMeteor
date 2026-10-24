using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 테스트 전용 이동 천체. 코드로 공전(월드 XZ 평면의 원 궤도) + 자전을 시키고, 움직일 때마다 Moved 로 알린다.
    /// 같은 포즈 전이를 두 가지 경로로 보낼 수 있다:
    ///  - Step: delta 를 일반 행렬 곱 + 역행렬(after * before.inverse)로 계산해 NotifyMoved 를 직접 부른다.
    ///  - StepViaMoveTo: 기반 클래스의 MoveTo(Planet.Rotate 가 쓰는 경로, 이동 성분 dp 포함)를 그대로 쓴다.
    /// 두 경로의 delta 가 같은 움직임에서 일치하는지는 CelestialBodyPlayTests.MoveTo_Delta_* 가 비교한다.
    /// Update 에서는 움직이지 않는다. 테스트가 Step/StepViaMoveTo/Advance 를 직접 부른다.
    /// </summary>
    public sealed class TestBody : CelestialBody
    {
        public float BodyRadius = 80f;
        public float BodyGravity = 10f;
        public Vector3 SpinAxis = new Vector3(0.3f, 1f, 0.2f).normalized;

        Vector3 orbitCenter;
        float orbitRadius;
        float orbitDegPerSec;
        float spinDegPerSec;
        float orbitAngleDeg;

        public override string BodyName => "테스트 천체";
        public override float Radius => BodyRadius;
        public override float Gravity => BodyGravity;

        /// <summary>궤도 중심 주위 반지름 radius 의 원 궤도(각도 0 = +X 쪽)를 돌며 spin 도/초로 자전한다. 즉시 궤도 시작점으로 옮긴다(알림 없음).</summary>
        public void StartOrbit(Vector3 center, float radius, float orbitDegPerSecond, float spinDegPerSecond)
        {
            orbitCenter = center;
            orbitRadius = radius;
            orbitDegPerSec = orbitDegPerSecond;
            spinDegPerSec = spinDegPerSecond;
            orbitAngleDeg = 0f;
            transform.position = center + new Vector3(radius, 0f, 0f);
        }

        /// <summary>한 프레임 뒤의 포즈(공전 + 자전)를 계산하고 궤도 각도를 진행시킨다. 천체는 아직 옮기지 않는다.</summary>
        void NextPose(float dt, out Vector3 position, out Quaternion rotation)
        {
            position = transform.position;
            if (orbitRadius > 0f)
            {
                orbitAngleDeg += orbitDegPerSec * dt;
                float a = orbitAngleDeg * Mathf.Deg2Rad;
                position = orbitCenter + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * orbitRadius;
            }
            rotation = Quaternion.AngleAxis(spinDegPerSec * dt, SpinAxis) * transform.rotation;
        }

        /// <summary>한 프레임 이동: 공전 + 자전 뒤, delta 를 일반 행렬 곱 · 역행렬로 계산해 Moved 로 보낸다. (MoveTo 를 쓰지 않는다)</summary>
        public void Step(float dt)
        {
            Matrix4x4 before = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);

            NextPose(dt, out Vector3 position, out Quaternion rotation);
            transform.SetPositionAndRotation(position, rotation);

            Matrix4x4 after = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
            NotifyMoved(after * before.inverse);
            Physics.SyncTransforms();
        }

        /// <summary>한 프레임 이동: Step 과 같은 포즈 전이를 기반 클래스의 MoveTo 로 보낸다. (Planet.Rotate 와 같은 경로)</summary>
        public void StepViaMoveTo(float dt)
        {
            NextPose(dt, out Vector3 position, out Quaternion rotation);
            MoveTo(position, rotation);
        }

        /// <summary>viaMoveTo 에 따라 StepViaMoveTo 또는 Step 으로 한 프레임 이동한다.</summary>
        public void Advance(float dt, bool viaMoveTo)
        {
            if (viaMoveTo) StepViaMoveTo(dt);
            else Step(dt);
        }
    }
}
