using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 궤도를 도는 위성 (9차 3단계). 충돌체 · 체력이 없고 파괴되지 않으며 천체도 아니다 (<c>CelestialBody.All</c> · 운석 충돌 · 건설 판정에 끼어들지 않는다).
    /// 위치는 게임 진행 시간만의 해석식이라(<see cref="PositionAt"/>) 시간 배속에서도 1배와 같은 값이다 - 하위 스텝에 등록하지 않고 프레임 끝(LateUpdate)에 한 번만 옮긴다.
    /// 판정(바로 아래 점 · 지정 가능 범위)은 transform 이 아니라 이 해석식의 double 위치로 한다.
    /// </summary>
    public sealed class Satellite : MonoBehaviour
    {
        GameManager gm;
        SatelliteOrbitConfig orbit;
        double phase;

        /// <summary>몇 번째로 발사했는가 (0부터). 이 번호의 궤도(<c>satellite.orbits[Slot]</c>)를 쓴다</summary>
        public int Slot { get; private set; }
        public string DisplayName => "위성 " + (Slot + 1);
        /// <summary>발사한 순간의 게임 진행 시간 (초)</summary>
        public double LaunchedAt { get; private set; }
        public SatelliteOrbitConfig Orbit => orbit;
        /// <summary>궤도 위상 (도): 발사 순간 궤도 각도가 설정한 시작 각도가 되도록 정한 값</summary>
        public double PhaseDeg => phase;

        public void Configure(GameManager manager, int slot, SatelliteOrbitConfig config, double launchPlayTime)
        {
            gm = manager; Slot = slot; orbit = config; LaunchedAt = launchPlayTime;
            phase = SatelliteMath.PhaseForStartAngle(config.startAngleDeg, launchPlayTime, config.periodSeconds);
            gameObject.name = DisplayName;
            Place(launchPlayTime);
        }

        /// <summary>게임 진행 시간 playTime(초)일 때의 위성 중심 (월드, double). 순수 해석식이라 같은 시간이면 항상 같은 값이다.</summary>
        public DVec3 PositionAt(double playTime)
        {
            Planet planet = gm.Planet;
            DVec3 relative = SatelliteMath.RelativePosition(planet.Axis, planet.Radius, orbit.altitude, orbit.inclinationDeg,
                orbit.ascendingNodeDeg, phase, orbit.periodSeconds, playTime);
            return planet.CenterExact + relative;
        }

        /// <summary>지금 (게임 진행 시간) 위성 중심 (월드, double)</summary>
        public DVec3 Position => PositionAt(gm.PlayTime);

        /// <summary>지금 위성 바로 아래 점의 행성 로컬 방향 (행성의 현재 자전을 반영)</summary>
        public bool TrySubPoint(out Vector3 localDirection)
        {
            Planet planet = gm.Planet;
            return SatelliteMath.TrySubPointLocal(Position, planet.CenterExact, planet.transform.rotation, out localDirection);
        }

        void LateUpdate()
        {
            if (gm == null || orbit == null || gm.Planet == null) return;
            Place(gm.PlayTime);
        }

        void Place(double playTime)
        {
            if (gm == null || orbit == null || gm.Planet == null) return;
            DVec3 position = PositionAt(playTime);
            Vector3 up = (position - gm.Planet.CenterExact).Normalized.ToVector3();
            // 진행 방향: 1초 뒤 위치와의 차이를 접평면에 투영 (판 양쪽이 궤도 진행 방향과 직각이 되도록 본체 긴 변이 진행 방향)
            Vector3 ahead = (PositionAt(playTime + 1.0) - position).ToVector3();
            Vector3 forward = Vector3.ProjectOnPlane(ahead, up);
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.ProjectOnPlane(Vector3.forward, up);
            transform.SetPositionAndRotation(position.ToVector3(), Quaternion.LookRotation(forward.normalized, up));
        }
    }
}
