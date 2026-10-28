using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 우주선 건조소 (2차 8단계의 로켓 발사대를 3차 2단계에서 바꿨다. 클래스 · 건설 종류 · 프리팹 슬롯 이름은 직렬화 이름과 번호(건설 메뉴 9번)가 에셋과 테스트에 묶여 있어 그대로 두고 표시 이름과 역할만 바꿨다).
    /// 행성과 소행성 어디에나 세울 수 있다 (<see cref="BuildingRules.AllowedOn"/>). 소비전력도 생산도 없다(전력망과 무관: 가장 단순).
    /// 건조소를 바라보고(<c>player.interactRange</c> 안) E 키를 누르면 우주선이 없을 때는 우주선을 건조하고(<c>spaceship.buildCost</c>), 있을 때는 이 건조소의 갑판 위로 호출한다 (<see cref="SpaceshipSystem"/>).
    /// 갑판: 모델의 평평한 윗면(<c>spaceship.shipyardDeckHeight</c>, 1.1m) 위에 우주선이 앉는다. 갑판의 가로 · 세로는 모델(15m x 15m)이고 그 안에서는 우주선의 착륙 높이가 갑판 높이가 된다 (<see cref="Covers"/>).
    /// 천체의 자식이라 자전/공전하는 천체와 함께 움직인다. 정적 목록 <see cref="Pads"/> 는 <b>지은 순서</b>(활성화된 순서)이고 파괴/철거 즉시 빠진다.
    /// </summary>
    public sealed class LaunchPad : Building
    {
        static readonly List<LaunchPad> PadList = new List<LaunchPad>();

        /// <summary>살아 있는 모든 발사대, 지은(활성화된) 순서. 파괴/철거 즉시 빠진다.</summary>
        public static IReadOnlyList<LaunchPad> Pads => PadList;

        public override BuildingKind Kind => BuildingKind.LaunchPad;

        public override string DisplayName => "우주선 건조소";

        /// <summary>갑판의 한 변의 절반 (m): 모델 바닥 15m x 15m</summary>
        public const float DeckHalfSize = 7.5f;

        /// <summary>
        /// 월드 점이 갑판 위(가로 · 세로 범위 안)에 있는가. 갑판 위 어느 높이든 참이다 (우주선이 착륙할 때 갑판 높이를 지면으로 쓸지 정한다). 다만 갑판 아래 1m 보다 아래는 아니다:
        /// 건조소의 위쪽 축은 천체 중심을 지나므로 높이를 아예 안 보면 천체 반대편(대척점)의 15m x 15m 도 갑판으로 취급한다.
        /// </summary>
        public bool Covers(Vector3 worldPoint)
        {
            Vector3 local = transform.InverseTransformPoint(worldPoint);
            return local.y > -1f && Mathf.Abs(local.x) <= DeckHalfSize && Mathf.Abs(local.z) <= DeckHalfSize;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => PadList.Clear();

        /// <summary>
        /// 이 발사대의 위치를 그 천체 로컬 단위 방향(천체 중심 -> 발사대)으로 돌려준다. 발사대는 천체의 자식이라 로컬 좌표는 천체가 자전/공전해도 일정하다.
        /// (2차 8단계의 로켓이 '착륙 지점'으로 기록하던 값이다. 3차 2단계에서 로켓이 없어져 지금은 쓰는 곳이 없다.)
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
            GameManager gm = GameManager.Instance;
            if (gm != null && gm.Ships != null) gm.Ships.OnShipyardRemoved();   // 갑판 위에 앉아 있던 우주선은 지표로 내려앉는다
        }
    }
}
