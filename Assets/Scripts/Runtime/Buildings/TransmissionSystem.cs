using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>건물 한 쌍 (순서 있음). 송신기-수신기 연결을 전력망에 넘길 때 쓴다.</summary>
    public readonly struct BuildingPair
    {
        public readonly Building A;
        public readonly Building B;

        public BuildingPair(Building a, Building b)
        {
            A = a;
            B = b;
        }
    }

    /// <summary>전선 도구로 두 건물을 차례로 클릭했을 때 송수신기 규칙의 처리 결과 (2차 9단계)</summary>
    public enum PairResult
    {
        /// <summary>잘못된 입력 (없는 건물, 파괴된 건물, 같은 건물)</summary>
        Invalid,
        /// <summary>둘 다 송수신기가 아니다: 호출한 쪽이 기존 전선 규칙으로 처리한다</summary>
        NotRelay,
        /// <summary>짝지었다 (기존 짝은 풀렸을 수 있다)</summary>
        Paired,
        /// <summary>이미 짝이던 둘을 다시 클릭해 짝을 풀었다</summary>
        Unpaired,
        /// <summary>송신기-송신기 또는 수신기-수신기: 거부</summary>
        RejectedSameKind,
        /// <summary>송수신기-일반 건물: 거부</summary>
        RejectedOrdinary,
    }

    /// <summary>
    /// 송신기-수신기 연결 평가와 짝짓기 (2차 9단계). 실행 순서 3: 행성(-100) · 소행성(-50) · 운석(0)이 이번 프레임 위치로 간 뒤, 탐지(5) · 방어시설(10)보다 먼저 -
    /// 연결 상태가 바뀌면 같은 프레임의 탐지/방어시설이 새 전력망 수치를 본다.
    ///
    /// 매 프레임 짝지어진 송신기-수신기 쌍마다 두 안테나 지점의 <b>지금 월드 위치</b>(행성 자전 · 소행성 공전 반영)로 연결 규칙을 평가한다(<see cref="TransmissionMath"/>, 쌍당 계산 몇 번).
    /// 전력망을 다시 푸는 일은 <b>연결된 쌍의 집합이 바뀔 때만</b> 한다: 집합을 <see cref="PowerNetwork.SetTransmissionPairs"/> 에 넘기면 이전과 같을 때는 아무 일도 없고
    /// (프레임마다 재계산하지 않는다), 달라졌을 때만 전력망 간선을 갈아 끼우고 <see cref="PowerNetwork.MarkDirty"/> 를 부른다 (관찰값 <see cref="PowerNetwork.TransmissionRecomputeCount"/>).
    /// 짝짓기(<see cref="ClickPair"/>) · 파괴로 짝이 사라질 때는 바로 한 번 평가한다 (프레임을 기다리지 않는다).
    /// </summary>
    [DefaultExecutionOrder(3)]
    public sealed class TransmissionSystem : MonoBehaviour
    {
        GameManager gm;
        readonly List<BuildingPair> connected = new List<BuildingPair>();

        /// <summary>관찰용(테스트): <see cref="Evaluate"/> 를 부른 횟수 (Update 가 프레임마다 한 번 + 짝짓기 · 파괴 때)</summary>
        public int EvaluationCount { get; private set; }

        /// <summary>관찰용(테스트): 짝지어진 쌍 하나를 평가한 총 횟수</summary>
        public long PairEvaluationCount { get; private set; }

        /// <summary>관찰용(테스트): 쌍의 연결 상태(<see cref="TransmissionState"/>)가 바뀐 횟수 (처음 평가해 NoPartner 에서 바뀐 것 포함)</summary>
        public int StateChangeCount { get; private set; }

        public void Init(GameManager manager)
        {
            gm = manager;
        }

        void Update()
        {
            Evaluate();
        }

        /// <summary>
        /// 짝지어진 모든 쌍의 연결 상태를 지금 월드 위치로 평가하고, 연결된 쌍의 집합을 전력망에 알린다 (집합이 바뀔 때만 전력망이 다시 풀린다).
        /// Update 가 프레임마다 부르고, 프레임이 없는 테스트는 천체를 움직인 뒤 직접 부른다.
        /// </summary>
        public void Evaluate()
        {
            if (gm == null || gm.Power == null) return;
            EvaluationCount++;

            TransmissionConfig cfg = gm.Config.transmission;
            Planet planet = gm.Planet;
            // 행성만 시야를 가리는 물체다. 행성이 없으면(정리 중) 가리는 것이 없다.
            DVec3 center = planet != null ? DVec3.From(planet.Center) : default;
            double radius = planet != null ? planet.Radius : 0.0;

            connected.Clear();
            IReadOnlyList<Transmitter> list = Transmitter.Transmitters;
            for (int i = 0; i < list.Count; i++)
            {
                Transmitter t = list[i];
                if (t == null || t.IsDestroyed) continue;
                RelayNode r = t.Partner;
                if (r == null)
                {
                    if (t.SetLinkState(TransmissionState.NoPartner, 0.0)) StateChangeCount++;
                    continue;
                }

                PairEvaluationCount++;
                DVec3 a = t.AntennaPositionD, b = r.AntennaPositionD;
                TransmissionState state = TransmissionMath.Evaluate(a, b, cfg.maxDistance, center, radius);
                double distance = TransmissionMath.Distance(a, b);
                bool changedT = t.SetLinkState(state, distance);
                bool changedR = r.SetLinkState(state, distance);
                if (changedT || changedR) StateChangeCount++;
                if (state == TransmissionState.Connected) connected.Add(new BuildingPair(t, r));
            }
            gm.Power.SetTransmissionPairs(connected);
        }

        // ── 짝짓기 ──────────────────────────────────────────────

        /// <summary>
        /// 전선 도구로 first, second 를 차례로 클릭했을 때(순서 무관)의 송수신기 규칙 (<see cref="RelayRules"/>): 송신기-수신기면 짝짓기(이미 짝이면 해제), 같은 종류끼리 · 일반 건물과는 거부.
        /// 둘 다 송수신기가 아니면 <see cref="PairResult.NotRelay"/> 를 돌려주고 아무것도 하지 않는다. message 는 알림 문구.
        /// </summary>
        public PairResult ClickPair(Building first, Building second, out string message)
        {
            message = string.Empty;
            if (first == null || second == null || first.IsDestroyed || second.IsDestroyed || first == second) return PairResult.Invalid;

            switch (RelayRules.Classify(first.Kind, second.Kind))
            {
                case RelayClick.NotRelay:
                    return PairResult.NotRelay;
                case RelayClick.RejectOrdinary:
                    message = RelayRules.RejectOrdinaryMessage;
                    return PairResult.RejectedOrdinary;
                case RelayClick.RejectSameKind:
                    message = RelayRules.RejectSameKindMessage;
                    return PairResult.RejectedSameKind;
            }

            var transmitter = (first.Kind == BuildingKind.Transmitter ? first : second) as Transmitter;
            var receiver = (first.Kind == BuildingKind.Receiver ? first : second) as Receiver;
            if (transmitter == null || receiver == null) return PairResult.Invalid;

            if (transmitter.Partner == receiver)
            {
                Unpair(transmitter);
                message = RelayRules.UnpairedMessage;
                return PairResult.Unpaired;
            }
            bool replaced = Pair(transmitter, receiver);
            message = RelayRules.PairedMessage(transmitter.State, replaced);
            return PairResult.Paired;
        }

        /// <summary>
        /// 송신기와 수신기를 짝짓는다 (1:1). 어느 한쪽에 이미 다른 짝이 있으면 그 기존 짝은 풀린다. 이미 서로 짝이면 아무것도 안 한다.
        /// 기존 짝이 풀렸으면 true. 짝지은 직후 한 번 평가한다.
        /// </summary>
        public bool Pair(Transmitter transmitter, Receiver receiver)
        {
            if (transmitter == null || receiver == null || transmitter.IsDestroyed || receiver.IsDestroyed) return false;
            if (transmitter.Partner == receiver) return false;

            RelayNode oldReceiver = transmitter.Partner;
            RelayNode oldTransmitter = receiver.Partner;
            bool replaced = oldReceiver != null || oldTransmitter != null;
            if (oldReceiver != null) oldReceiver.SetPartner(null);
            if (oldTransmitter != null) oldTransmitter.SetPartner(null);
            transmitter.SetPartner(receiver);
            receiver.SetPartner(transmitter);
            Evaluate();
            return replaced;
        }

        /// <summary>node 의 짝을 푼다 (상대의 짝도). 짝이 있었으면 true. 푼 직후 한 번 평가한다.</summary>
        public bool Unpair(RelayNode node)
        {
            if (node == null) return false;
            RelayNode other = node.Partner;
            if (other == null) return false;
            node.SetPartner(null);
            other.SetPartner(null);
            Evaluate();
            return true;
        }
    }
}
