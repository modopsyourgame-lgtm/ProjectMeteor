using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 송신기 (2차 9단계). 수신기와 짝지어 쓰는 순수 중계 노드(발전도 소비도 없다). 전선 도구로 송신기와 수신기를 차례로 클릭하면 짝지어지고,
    /// 두 안테나 지점 사이 거리가 <c>transmission.maxDistance</c> 이하이고 행성이 시야를 가리지 않을 때만 연결되어 두 전력망이 합쳐진다. 규칙은 <see cref="RelayNode"/> 참고.
    /// 정적 목록 <see cref="Transmitters"/> 는 파괴/철거 즉시 빠진다 (<see cref="TransmissionSystem"/> 이 프레임마다 이 목록의 짝들을 평가한다).
    /// </summary>
    public sealed class Transmitter : RelayNode
    {
        static readonly List<Transmitter> TransmitterList = new List<Transmitter>();

        /// <summary>살아 있는 모든 송신기 (읽기 전용). 파괴/철거 즉시 빠진다.</summary>
        public static IReadOnlyList<Transmitter> Transmitters => TransmitterList;

        public override BuildingKind Kind => BuildingKind.Transmitter;

        public override string DisplayName => "송신기";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => TransmitterList.Clear();

        protected override void OnEnable()
        {
            base.OnEnable();
            if (!TransmitterList.Contains(this)) TransmitterList.Add(this);
        }

        protected override void RemoveFromList()
        {
            TransmitterList.Remove(this);
        }
    }
}
