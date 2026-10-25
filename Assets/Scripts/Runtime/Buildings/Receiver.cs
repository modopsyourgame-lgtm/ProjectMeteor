using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 수신기 (2차 9단계). 송신기와 짝지어 쓰는 순수 중계 노드(발전도 소비도 없다). 송전 방향성은 없어서(양방향 간선) 송신기와 하는 일이 같고 이름만 다르다 - 규칙은 <see cref="RelayNode"/> 참고.
    /// 정적 목록 <see cref="Receivers"/> 는 파괴/철거 즉시 빠진다.
    /// </summary>
    public sealed class Receiver : RelayNode
    {
        static readonly List<Receiver> ReceiverList = new List<Receiver>();

        /// <summary>살아 있는 모든 수신기 (읽기 전용). 파괴/철거 즉시 빠진다.</summary>
        public static IReadOnlyList<Receiver> Receivers => ReceiverList;

        public override BuildingKind Kind => BuildingKind.Receiver;

        public override string DisplayName => "수신기";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => ReceiverList.Clear();

        protected override void OnEnable()
        {
            base.OnEnable();
            if (!ReceiverList.Contains(this)) ReceiverList.Add(this);
        }

        protected override void RemoveFromList()
        {
            ReceiverList.Remove(this);
        }
    }
}
