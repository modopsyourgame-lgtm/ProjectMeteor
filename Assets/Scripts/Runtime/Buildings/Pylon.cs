using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 송전탑 (2차 6단계). 전력망의 순수 중계 노드: 발전도 소비도 하지 않는다(생산 0 / 소비 0). 지표에 세우면 같은 천체 위에서 거리 &lt;= <see cref="Radius"/> 인
    /// 건물과 다른 송전탑에 자동으로 연결되고(무선 근접 간선, 순수 계산은 <see cref="PylonLinkMath"/>), 이 연결은 건물이 지어지거나 사라질 때마다 다시 계산되어
    /// 송전탑을 세운 뒤에 지은 건물도 반경 안이면 자동으로 이어진다. 전선으로도 이을 수 있고(별도 예외 처리 없음) 전선과 근접 간선은 같은 전력망으로 합쳐진다.
    /// 송전탑이 파괴되면(운석 피해 포함) 그 송전탑을 거치던 연결이 사라져 전력망이 갈라진다 - 각 망의 생산/소비/충족률이 따로 계산된다.
    /// 연결 계산과 표시는 <see cref="PowerNetwork"/> / <see cref="PylonLinkView"/> 가 맡고, 송전탑은 자기 반경과 연결 수만 내놓는다.
    /// </summary>
    public sealed class Pylon : Building
    {
        public override BuildingKind Kind => BuildingKind.Pylon;

        public override string DisplayName => "송전탑";

        /// <summary>이을 수 있는 전선 수 (3차 3단계, 설정 wire.pylonCapacity 4). 근접 자동 연결(반경 60m)은 세지 않는다. 송전탑끼리는 전선을 300m 까지 이을 수 있다 (wire.pylonMaxLength)</summary>
        public override int WireCapacity => WireSettings().pylonCapacity;

        /// <summary>연결 반경 (m, 설정). 게임이 없으면 코드 기본값</summary>
        public float Radius
        {
            get
            {
                GameManager gm = GameManager.Instance;
                return gm != null ? gm.Config.pylon.radius : new PylonConfig().radius;
            }
        }

        /// <summary>근접 간선으로 이어진 (송전탑이 아닌) 건물 수</summary>
        public int LinkedBuildingCount
        {
            get
            {
                CountLinks(out int buildings, out _);
                return buildings;
            }
        }

        /// <summary>근접 간선으로 이어진 다른 송전탑 수</summary>
        public int LinkedPylonCount
        {
            get
            {
                CountLinks(out _, out int pylons);
                return pylons;
            }
        }

        /// <summary>이 송전탑에 근접 간선으로 이어진 건물 수와 송전탑 수 (게임이 없으면 0, 0)</summary>
        public void CountLinks(out int buildings, out int pylons)
        {
            buildings = 0;
            pylons = 0;
            GameManager gm = GameManager.Instance;
            if (gm != null && !IsDestroyed) gm.Power.CountPylonLinks(this, out buildings, out pylons);
        }
    }
}
