using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 모델의 Yaw / Pitch 노드를 돌려 소켓이 가리키는 방향을 목표 방향에 맞추는 조준 장치 (에셋 연결 4단계).
    /// 가져온 노드의 '실제' 로컬 축을 쓴다: Yaw 는 노드의 로컬 Z, Pitch 는 노드의 로컬 X (아트 핸드오프 4장). Unity 의 Y 가 위라고 가정하지 않는다.
    /// 월드 공간에서 푼다: 위쪽 축 둘레로 수평 각도를 맞춘 뒤(Yaw), 포신의 오른쪽 축 둘레로 고도를 맞춘다(Pitch). 그래서 노드 부모의 회전(FBX 축 변환의 X -90°)이나
    /// 건물이 놓인 방향에 상관없이 같은 답이 나오고, 목표가 바로 위에 있어도 불안정하지 않다 (수평 성분이 0 이면 Yaw 는 그대로 둔다).
    /// 방향의 기준은 소켓(Socket_*)이다: 포신 방향 = 소켓들 transform.forward 의 평균, 시작점 = 소켓들 위치의 평균.
    /// 송수신기 접시처럼 Yaw 노드가 따로 없는 모델은 접시 노드 하나를 Yaw 와 Pitch 로 함께 쓰고 위쪽 축을 건물(<paramref name="upReference"/>)에서 가져온다.
    /// </summary>
    public sealed class AimRig
    {
        readonly Transform yaw;
        readonly Transform pitch;
        readonly Transform[] sockets;
        readonly Transform upReference;

        public AimRig(Transform yaw, Transform pitch, Transform[] sockets, Transform upReference = null)
        {
            this.yaw = yaw;
            this.pitch = pitch;
            this.sockets = sockets;
            this.upReference = upReference;
        }

        /// <summary>노드와 소켓이 모두 있는가 (없으면 조준하지 않는다)</summary>
        public bool IsValid
        {
            get
            {
                if (yaw == null || pitch == null || sockets == null || sockets.Length == 0) return false;
                for (int i = 0; i < sockets.Length; i++)
                {
                    if (sockets[i] == null) return false;
                }
                return true;
            }
        }

        /// <summary>Pitch 노드의 위치 (월드). 목표 방향은 여기서 잰다 - 포신이 이 점에서 앞으로 뻗어 있다.</summary>
        public Vector3 PivotPosition => pitch.position;

        /// <summary>소켓들 위치의 평균 (월드). 포신 끝 / 발사 위치</summary>
        public Vector3 Origin
        {
            get
            {
                Vector3 sum = Vector3.zero;
                for (int i = 0; i < sockets.Length; i++) sum += sockets[i].position;
                return sum / sockets.Length;
            }
        }

        /// <summary>소켓들 transform.forward 의 평균 (월드, 단위 벡터). 포신이 지금 가리키는 방향</summary>
        public Vector3 Forward
        {
            get
            {
                Vector3 sum = Vector3.zero;
                for (int i = 0; i < sockets.Length; i++) sum += sockets[i].forward;
                return sum.sqrMagnitude > 1e-12f ? sum.normalized : sockets[0].forward;
            }
        }

        /// <summary>Yaw 회전축 (월드): 위쪽 기준이 있으면 그 위쪽, 없으면 Yaw 노드의 로컬 Z</summary>
        public Vector3 YawAxis => upReference != null ? upReference.up : yaw.TransformDirection(Vector3.forward);

        /// <summary>Pitch 회전축 (월드): Pitch 노드의 로컬 X</summary>
        public Vector3 PitchAxis => pitch.TransformDirection(Vector3.right);

        /// <summary>포신이 지금 가리키는 방향과 주어진 월드 방향 사이의 각도 (도)</summary>
        public float AngleTo(Vector3 worldDirection) => Vector3.Angle(Forward, worldDirection);

        /// <summary>
        /// 목표 방향(월드)으로 Yaw 와 Pitch 를 각각 최대 <paramref name="maxStepDegrees"/> 도씩 돌리고, 남은 조준 오차(도)를 돌려준다.
        /// 큰 값(360)을 주면 한 번에 맞춘다.
        /// </summary>
        public float Aim(Vector3 worldDirection, float maxStepDegrees)
        {
            if (!IsValid) return 180f;
            if (worldDirection.sqrMagnitude < 1e-12f) return 0f;
            Vector3 wanted = worldDirection.normalized;
            float step = Mathf.Max(0f, maxStepDegrees);

            // Yaw: 위쪽 축 둘레의 수평 각도
            Vector3 axis = YawAxis;
            Vector3 forwardFlat = Vector3.ProjectOnPlane(Forward, axis);
            Vector3 wantedFlat = Vector3.ProjectOnPlane(wanted, axis);
            if (forwardFlat.sqrMagnitude > 1e-8f && wantedFlat.sqrMagnitude > 1e-8f)
            {
                float delta = Vector3.SignedAngle(forwardFlat, wantedFlat, axis);
                yaw.Rotate(axis, Mathf.Clamp(delta, -step, step), Space.World);
            }

            // Pitch: 포신의 오른쪽 축 둘레의 고도 (Yaw 를 돌린 뒤의 축과 방향으로 다시 잰다)
            Vector3 right = PitchAxis;
            Vector3 forwardSide = Vector3.ProjectOnPlane(Forward, right);
            Vector3 wantedSide = Vector3.ProjectOnPlane(wanted, right);
            if (forwardSide.sqrMagnitude > 1e-8f && wantedSide.sqrMagnitude > 1e-8f)
            {
                float delta = Vector3.SignedAngle(forwardSide, wantedSide, right);
                pitch.Rotate(right, Mathf.Clamp(delta, -step, step), Space.World);
            }
            return AngleTo(wanted);
        }
    }
}
