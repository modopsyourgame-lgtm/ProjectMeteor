using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 전선 기둥 (3차 3단계). 플레이어가 직접 세우는 전선 중계점: 생산도 소비도 하지 않는 순수 중계 노드이고 전선 고정점은 모델의 <c>Socket_Wire</c> 다.
    /// 세 등급이 같은 모델(<c>WirePole.fbx</c>)에 Accent 색만 다르고 연결 수가 다르다: Mk1 4 / Mk2 7 / Mk3 10 (설정 <c>wire.poleCapacityMk1~3</c>), 건설 비용 Mk1 &lt; Mk2 &lt; Mk3 (<c>build.wirePoleMk1Cost~3</c>).
    /// 전선 도구로 첫 건물을 고른 뒤 빈 땅을 클릭하면 Mk1 이 자동으로 서고 전선이 이어진다 (<see cref="WireService.TryConnectNewPole"/>).
    /// 기둥이 파괴(운석 포함)되거나 철거되면 붙은 전선이 함께 사라지고 지불액을 돌려준다 (<see cref="PowerNetwork.RemoveBuilding"/>).
    /// 송전탑(<see cref="Pylon"/>)과 달리 무선 근접 연결은 없다 (근접 간선은 송전탑이 있는 쪽만 만든다).
    /// </summary>
    public sealed class WirePole : Building
    {
        static readonly string[] Names = { "전선 기둥 Mk1", "전선 기둥 Mk2", "전선 기둥 Mk3" };

        [SerializeField, Tooltip("등급 1~3 (Mk1~Mk3). 같은 모델의 Accent 재질과 연결 수 · 건설 비용을 가른다")] int tier = 1;

        /// <summary>등급 (1~3)</summary>
        public int Tier => Mathf.Clamp(tier, 1, 3);

        public override BuildingKind Kind
        {
            get
            {
                switch (Tier)
                {
                    case 2: return BuildingKind.WirePoleMk2;
                    case 3: return BuildingKind.WirePoleMk3;
                    default: return BuildingKind.WirePoleMk1;
                }
            }
        }

        public override string DisplayName => Names[Tier - 1];

        /// <summary>이을 수 있는 전선 수: Mk1 4 / Mk2 7 / Mk3 10 (설정 wire.poleCapacityMk1~3)</summary>
        public override int WireCapacity => CapacityOf(Tier, WireSettings());

        /// <summary>등급(1~3)의 전선 수 한도</summary>
        public static int CapacityOf(int tier, WireConfig wire)
        {
            switch (tier)
            {
                case 2: return wire.poleCapacityMk2;
                case 3: return wire.poleCapacityMk3;
                default: return wire.poleCapacityMk1;
            }
        }

        /// <summary>등급(1~3)에 해당하는 건물 종류</summary>
        public static BuildingKind KindOfTier(int tier)
        {
            switch (tier)
            {
                case 2: return BuildingKind.WirePoleMk2;
                case 3: return BuildingKind.WirePoleMk3;
                default: return BuildingKind.WirePoleMk1;
            }
        }

        /// <summary>건물 종류가 전선 기둥인가</summary>
        public static bool IsPoleKind(BuildingKind kind)
        {
            return kind == BuildingKind.WirePoleMk1 || kind == BuildingKind.WirePoleMk2 || kind == BuildingKind.WirePoleMk3;
        }
    }
}
