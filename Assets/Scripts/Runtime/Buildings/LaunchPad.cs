using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 로켓 발사대 (2차 8단계). 행성과 소행성 어디에나 세울 수 있다 (<see cref="BuildingRules.AllowedOn"/>: 8단계에는 소행성에 지을 수 있는 유일한 건물이었고 9단계부터는 모든 건물을 소행성에도 지을 수 있다). 소비전력도 생산도 없다(전력망과 무관: 가장 단순).
    /// 발사대를 바라보고(<c>player.interactRange</c> 안) E 키를 누르면 목적지 선택 패널이 열리고(<see cref="RocketSystem"/>), 목적지를 고르면 로켓이 발사된다.
    /// 천체의 자식이라 자전/공전하는 천체와 함께 움직인다. 정적 목록 <see cref="Pads"/> 는 <b>지은 순서</b>(활성화된 순서)이고 파괴/철거 즉시 빠진다 -
    /// 목적지 천체의 도착 지점은 그 천체에 살아 있는 발사대 중 가장 먼저 지은 것의 위치다.
    /// </summary>
    public sealed class LaunchPad : Building
    {
        static readonly List<LaunchPad> PadList = new List<LaunchPad>();

        /// <summary>살아 있는 모든 발사대, 지은(활성화된) 순서. 파괴/철거 즉시 빠진다.</summary>
        public static IReadOnlyList<LaunchPad> Pads => PadList;

        public override BuildingKind Kind => BuildingKind.LaunchPad;

        public override string DisplayName => "발사대";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => PadList.Clear();

        /// <summary>
        /// 이 발사대의 위치를 그 천체 로컬 단위 방향(천체 중심 -> 발사대)으로 돌려준다. 발사대는 천체의 자식이라 로컬 좌표는 천체가 자전/공전해도 일정하다.
        /// 로켓은 이 방향을 '착륙 지점'으로 기록해 두므로 발사대가 도중에 파괴돼도 그 지점에 내린다.
        /// </summary>
        public Vector3 LocalDirection
        {
            get
            {
                CelestialBody b = Body;
                if (b == null) return Vector3.up;
                Vector3 local = transform.parent == b.transform
                    ? transform.localPosition
                    : b.transform.InverseTransformPoint(transform.position);
                return local.sqrMagnitude > 1e-12f ? local.normalized : Vector3.up;
            }
        }

        /// <summary>그 천체 위에서 가장 먼저 지은 살아 있는 발사대. 없으면 null</summary>
        public static LaunchPad FirstOn(CelestialBody body)
        {
            if (body == null) return null;
            for (int i = 0; i < PadList.Count; i++)
            {
                LaunchPad pad = PadList[i];
                if (pad != null && !pad.IsDestroyed && pad.Body == body) return pad;
            }
            return null;
        }

        /// <summary>그 천체 위의 살아 있는 발사대 수</summary>
        public static int CountOn(CelestialBody body)
        {
            int count = 0;
            for (int i = 0; i < PadList.Count; i++)
            {
                LaunchPad pad = PadList[i];
                if (pad != null && !pad.IsDestroyed && pad.Body == body) count++;
            }
            return count;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (!PadList.Contains(this)) PadList.Add(this);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            PadList.Remove(this);
        }

        protected override void OnRemoved()
        {
            PadList.Remove(this);
        }
    }
}
