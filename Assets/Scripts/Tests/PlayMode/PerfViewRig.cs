using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 최종 성능 측정(2차 P단계)의 자유 카메라. 플레이어 카메라(PlayerCameraRig) 대신 매 프레임 LateUpdate 에서 카메라를 정해진 자리에 놓는다.
    /// 자세는 게임 진행 시간(gm.PlayTime)의 해석식으로 구하므로 소행성 게임 오브젝트가 꺼져 있어도(소행성 없는 대조 세계) 두 세계에서 카메라 경로가 똑같다.
    /// 실행 순서 5: 메인 카메라를 읽는 HUD 마커 투영(30)과 지표 청크 갱신(100) 앞에서 카메라를 놓는다.
    /// </summary>
    [DefaultExecutionOrder(5)]
    public sealed class PerfViewRig : MonoBehaviour
    {
        public enum Kind
        {
            /// <summary>행성 지표의 한 점(행성 로컬 위치, 행성과 함께 돈다)에서 소행성을 계속 올려다본다</summary>
            SurfaceLooksAtAsteroid,
            /// <summary>소행성의 궤도 위, 궤도 진행 반대쪽으로 LeadMeters 만큼 뒤에서 행성 쪽을 바라본다(소행성이 시야에 들도록 소행성 쪽으로 AimBlend 만큼 기울인다)</summary>
            OrbitBeside,
        }

        public Kind Mode;
        public GameManager Gm;
        public Camera Cam;
        public Asteroid Target;
        /// <summary>SurfaceLooksAtAsteroid: 행성 로컬 눈 위치</summary>
        public Vector3 EyeLocal;
        /// <summary>OrbitBeside: 소행성 뒤(궤도 진행 반대쪽)로 떨어진 궤도 호 길이 (m)</summary>
        public float LeadMeters = 600f;
        /// <summary>OrbitBeside: 시선 = 행성 중심 방향(0) ~ 소행성 방향(1) 사이를 이 비율만큼 소행성 쪽으로 기울인 방향</summary>
        public float AimBlend = 0.6f;
        public float Fov = 80f;

        /// <summary>마지막으로 놓은 자세의 관찰값 (로그용)</summary>
        public float LastDistanceToAsteroid;
        public float LastPlanetCenterAngleDeg;
        public float LastAsteroidAngleDeg;
        public float LastCameraRadius;

        void LateUpdate()
        {
            Apply();
        }

        public void Apply()
        {
            if (Gm == null || Cam == null || Target == null || Gm.Planet == null) return;
            Planet planet = Gm.Planet;
            double now = Gm.PlayTime;
            Vector3 asteroid = Target.ExactCenterAt(now).ToVector3();

            if (Mode == Kind.SurfaceLooksAtAsteroid)
            {
                Vector3 eye = planet.transform.TransformPoint(EyeLocal);
                Vector3 up = (eye - planet.Center).normalized;
                Vector3 toAsteroid = asteroid - eye;
                Cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(toAsteroid, up));
                Cam.fieldOfView = Fov;
                LastDistanceToAsteroid = toAsteroid.magnitude;
                LastCameraRadius = (eye - planet.Center).magnitude;
                LastAsteroidAngleDeg = 0f;
                LastPlanetCenterAngleDeg = Vector3.Angle(Cam.transform.forward, planet.Center - eye);
                return;
            }

            // OrbitBeside: 같은 궤도 원 위에서 소행성보다 LeadMeters 만큼 늦게 지나는 점 (궤도 반지름은 소행성과 똑같다)
            double speed = 2.0 * System.Math.PI * Target.OrbitRadius / Target.Orbit.periodSeconds; // m/s
            double behind = LeadMeters / speed;                                                      // 초
            DVec3 p = Target.ExactCenterAt(now - behind);
            DVec3 q = Target.ExactCenterAt(now - behind + 1.0);
            Vector3 pos = p.ToVector3();
            Vector3 radial = pos - planet.Center;
            Vector3 velocity = (q - p).ToVector3();
            Vector3 normal = Vector3.Cross(radial, velocity).normalized;
            Vector3 toPlanet = (planet.Center - pos).normalized;
            Vector3 toAst = (asteroid - pos).normalized;
            Vector3 aim = Vector3.Slerp(toPlanet, toAst, Mathf.Clamp01(AimBlend));
            Cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(aim, normal));
            Cam.fieldOfView = Fov;
            LastDistanceToAsteroid = (asteroid - pos).magnitude;
            LastCameraRadius = radial.magnitude;
            LastPlanetCenterAngleDeg = Vector3.Angle(aim, toPlanet);
            LastAsteroidAngleDeg = Vector3.Angle(aim, toAst);
        }
    }
}
