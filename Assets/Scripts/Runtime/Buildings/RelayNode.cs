using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 송신기/수신기의 공통 기반 (2차 9단계). 전력망의 순수 중계 노드다: 발전도 소비도 하지 않는다(생산 0 / 소비 0).
    /// 송신기 하나와 수신기 하나가 1:1 로 짝지어지고(<see cref="Partner"/>), 짝의 두 안테나 지점 사이가 거리 · 시야 규칙을 만족하면 '연결됨'이 되어
    /// 두 건물이 속한 전력망이 하나로 합쳐진다 (규칙은 <see cref="TransmissionMath"/>, 평가와 짝짓기는 <see cref="TransmissionSystem"/>, 합치는 일은 <see cref="PowerNetwork"/>).
    /// 송전 방향성은 없다(양방향 간선): 송신기/수신기라는 이름은 표시용이다.
    /// 건물이 파괴 · 철거되면 짝은 사라진다.
    /// </summary>
    public abstract class RelayNode : Building
    {
        [SerializeField, Tooltip("짝을 바라보는 모델 노드 (송신기 / 수신기 _Dish): 건물의 위쪽 축 둘레로 방위를, 자기 로컬 X 둘레로 고도를 맞춘다")] Transform dish;
        [SerializeField, Tooltip("접시의 앞쪽 소켓 (Socket_Beam): 이 소켓의 transform.forward 가 짝을 향한다")] Transform beamSocket;

        RelayNode partner;
        TransmissionState state = TransmissionState.NoPartner;
        double partnerDistance;
        AimRig dishRig;

        /// <summary>짝 (없으면 null). 파괴된 짝은 null 이다.</summary>
        public RelayNode Partner => partner != null && !partner.IsDestroyed ? partner : null;

        /// <summary>마지막 평가 때의 연결 상태 (짝이 없으면 <see cref="TransmissionState.NoPartner"/>)</summary>
        public TransmissionState State => state;

        /// <summary>마지막 평가 때의 두 안테나 지점 사이 거리 (m). 짝이 없으면 0</summary>
        public double PartnerDistance => partnerDistance;

        /// <summary>짝과 연결됨</summary>
        public bool IsConnected => state == TransmissionState.Connected;

        AimRig DishRig => dishRig ?? (dishRig = new AimRig(dish, dish, new[] { beamSocket }, transform));

        public Transform Dish => dish;

        public Transform BeamSocket => beamSocket;

        /// <summary>접시가 짝의 안테나 지점을 향한 정도: 접시 앞쪽(Socket_Beam 의 forward)과 짝 방향 사이의 각도 (도). 짝이 없거나 접시 노드가 없으면 -1</summary>
        public float DishErrorToPartner
        {
            get
            {
                RelayNode other = Partner;
                if (other == null || !DishRig.IsValid) return -1f;
                return DishRig.AngleTo(other.AntennaPosition - DishRig.PivotPosition);
            }
        }

        void Update()
        {
            FaceThePartner();
        }

        /// <summary>
        /// 접시를 짝의 안테나 지점 쪽으로 바로 돌린다 (에셋 연결 4단계). 연결이 끊겨도 짝이 있으면 그쪽을 본다. 짝이 없으면 마지막 방향 그대로.
        /// 송수신기 모델에는 방위 노드가 따로 없어서 접시 노드 하나를 방위(건물의 위쪽 축 둘레)와 고도(자기 로컬 X 둘레)로 함께 돌린다.
        /// 남은 오차(도)를 돌려준다 (짝이 없으면 -1).
        /// </summary>
        public float FaceThePartner()
        {
            RelayNode other = Partner;
            if (other == null || !DishRig.IsValid) return -1f;
            return DishRig.Aim(other.AntennaPosition - DishRig.PivotPosition, 360f);
        }

        /// <summary>안테나 높이 (m, 설정). 게임이 없으면 코드 기본값</summary>
        public float AntennaHeight
        {
            get
            {
                GameManager gm = GameManager.Instance;
                return gm != null ? gm.Config.transmission.antennaHeight : new TransmissionConfig().antennaHeight;
            }
        }

        /// <summary>안테나 지점 (월드) = 건물 위치 + 건물의 위쪽 방향 x 안테나 높이</summary>
        public Vector3 AntennaPosition => transform.position + transform.up * AntennaHeight;

        /// <summary>안테나 지점 (월드, double). 연결 판정이 쓴다.</summary>
        public DVec3 AntennaPositionD => DVec3.From(transform.position) + DVec3.From(transform.up) * AntennaHeight;

        /// <summary>정적 목록에서 이 노드를 뺀다 (파괴 · 철거 · 비활성화 때)</summary>
        protected abstract void RemoveFromList();

        /// <summary>짝을 정하거나 푼다 (<see cref="TransmissionSystem"/> 만 부른다). 상태는 호출한 쪽이 바로 이어서 정한다.</summary>
        internal void SetPartner(RelayNode other)
        {
            partner = other;
            if (other == null)
            {
                state = TransmissionState.NoPartner;
                partnerDistance = 0.0;
            }
        }

        /// <summary>평가 결과를 기록한다 (<see cref="TransmissionSystem"/> 만 부른다). 상태가 바뀌었으면 true</summary>
        internal bool SetLinkState(TransmissionState newState, double distance)
        {
            bool changed = state != newState;
            state = newState;
            partnerDistance = distance;
            return changed;
        }

        protected override void OnRemoved()
        {
            Detach();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            Detach();
        }

        /// <summary>짝을 풀고(상대의 짝도) 정적 목록에서 빠진 뒤 연결 상태를 다시 평가한다. 여러 번 불려도 안전하다.</summary>
        void Detach()
        {
            RelayNode other = partner;
            partner = null;
            state = TransmissionState.NoPartner;
            partnerDistance = 0.0;
            if (other != null && other.partner == this) other.SetPartner(null);
            RemoveFromList();

            GameManager gm = GameManager.Instance;
            if (gm != null && gm.Transmission != null) gm.Transmission.Evaluate();
        }
    }
}
