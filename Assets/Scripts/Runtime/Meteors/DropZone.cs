using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 운석 낙하 허용 구역의 현재 상태. 구역은 행성 표면에 고정된 원이다: 중심은 플레이어가 처음 스폰한 지점을 '행성 로컬 방향'으로 저장한 것이라
    /// 행성과 함께 돈다. 반경은 게임 진행 시간(GameManager.PlayTime)에 따라 DropZoneMath.Radius 로 정해진다 (계산식은 거기, 설정은 GameConfig.dropZone).
    /// 중심이 아직 정해지지 않았으면(플레이어를 만들지 않은 테스트 세계 등) 행성 로컬 위쪽(+Y) 방향을 쓴다.
    /// </summary>
    public sealed class DropZone
    {
        readonly GameManager gm;
        Vector3 centerLocal = Vector3.up;

        public DropZone(GameManager manager)
        {
            gm = manager;
        }

        /// <summary>중심이 플레이어 스폰 지점(또는 SetCenter...)으로 정해졌는가. false 면 기본값(행성 로컬 위쪽)이다.</summary>
        public bool HasCenter { get; private set; }

        /// <summary>구역 중심: 행성 로컬 단위 방향</summary>
        public Vector3 CenterLocal => centerLocal;

        /// <summary>구역 중심: 지금 행성 자전을 반영한 월드 방향</summary>
        public Vector3 CenterWorldDirection => gm.Planet.transform.rotation * centerLocal;

        /// <summary>목표 방향 표본 통계 (운석대 중심 표본은 제외): 뽑은 목표 수 / 구역 밖이라 다시 뽑은 횟수를 포함한 총 시도 수 / 끝내 클램프한 수</summary>
        public int TargetsSampled { get; private set; }
        public int TargetAttempts { get; private set; }
        public int TargetsClamped { get; private set; }

        /// <summary>월드 방향으로 중심을 정한다 (플레이어 최초 스폰 방향). 행성의 지금 회전으로 로컬 방향으로 바꿔 저장한다.</summary>
        public void SetCenterFromWorldDirection(Vector3 worldDirection)
        {
            SetCenterLocal(Quaternion.Inverse(gm.Planet.transform.rotation) * worldDirection);
        }

        /// <summary>행성 로컬 방향으로 중심을 정한다 (테스트/도구용).</summary>
        public void SetCenterLocal(Vector3 localDirection)
        {
            centerLocal = localDirection.sqrMagnitude > 1e-12f ? localDirection.normalized : Vector3.up;
            HasCenter = true;
        }

        /// <summary>게임 진행 시간 seconds 의 구역 반경 (m, 호 길이)</summary>
        public float RadiusAt(double seconds) => DropZoneMath.Radius(gm.Config.dropZone, gm.Planet.Radius, seconds);

        /// <summary>지금(GameManager.PlayTime)의 구역 반경 (m)</summary>
        public float Radius => RadiusAt(gm.PlayTime);

        /// <summary>구 전체를 덮는 반경 = π x 행성 반지름 (m)</summary>
        public float MaxRadius => DropZoneMath.MaxRadius(gm.Planet.Radius);

        /// <summary>게임 진행 시간 seconds 의 구역 반각 (rad)</summary>
        public double HalfAngleRadAt(double seconds) => DropZoneMath.HalfAngleRad(gm.Config.dropZone, gm.Planet.Radius, seconds);

        /// <summary>행성 로컬 방향 localDir 과 구역 중심 사이의 호 길이 (m)</summary>
        public double ArcFromCenter(Vector3 localDir) => DropZoneMath.AngleRad(centerLocal, localDir) * gm.Planet.Radius;

        /// <summary>행성 로컬 방향 localDir 이 시각 seconds 의 구역 안인가</summary>
        public bool Contains(Vector3 localDir, double seconds) => DropZoneMath.Contains(centerLocal, HalfAngleRadAt(seconds), localDir);

        /// <summary>웨이브 시작 때: 시각 seconds 의 구역 안에서 면적이 균일한 운석대 중심 (행성 로컬 방향)</summary>
        public Vector3 SampleBeltCenter(double seconds, System.Random rng)
        {
            return DropZoneMath.SampleInZone(centerLocal, HalfAngleRadAt(seconds), rng, out _, out _);
        }

        /// <summary>운석 하나의 충돌 목표 (행성 로컬 방향): 운석대(중심 beltCenter, 반각 beltHalfAngleDeg) 안에서 뽑되 시각 seconds 의 구역 안으로 제한</summary>
        public Vector3 SampleTarget(Vector3 beltCenter, float beltHalfAngleDeg, double seconds, System.Random rng)
        {
            Vector3 dir = DropZoneMath.SampleImpactDirection(centerLocal, HalfAngleRadAt(seconds), beltCenter, beltHalfAngleDeg, rng,
                out int attempts, out bool clamped);
            TargetsSampled++;
            TargetAttempts += attempts;
            if (clamped) TargetsClamped++;
            return dir;
        }
    }
}
