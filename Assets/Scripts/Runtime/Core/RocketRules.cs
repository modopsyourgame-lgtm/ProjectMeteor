using System.Collections.Generic;

namespace ProjectMeteor
{
    /// <summary>로켓 목적지 목록의 순수 규칙 (2차 8단계)</summary>
    public static class RocketRules
    {
        /// <summary>목적지 선택 패널의 최대 줄 수 = 숫자 키 1~9 (10번째 이후 항목은 만들지 않는다)</summary>
        public const int MaxDestinations = 9;

        /// <summary>
        /// 천체 목록(행성, 소행성들...)에서 목적지가 되는 천체의 인덱스. <b>현재 천체는 항상 뺀다.</b>
        /// requireDestinationPad 가 false 이면 그 밖의 모든 천체(발사대가 없는 소행성도: 소행성에 가려면 발사대가 필요한데 발사대를 지으려면 소행성에 있어야 하는 순환을 피한다),
        /// true 이면 살아 있는 발사대가 있는 천체만 (명세 그대로). 최대 <see cref="MaxDestinations"/> 개.
        /// </summary>
        /// <param name="currentIndex">현재 천체의 인덱스 (목록에 없는 천체이면 -1)</param>
        /// <param name="hasPad">천체마다 살아 있는 발사대가 있는가</param>
        public static List<int> DestinationIndices(int bodyCount, int currentIndex, IReadOnlyList<bool> hasPad, bool requireDestinationPad)
        {
            var result = new List<int>();
            FillDestinationIndices(result, bodyCount, currentIndex, hasPad, requireDestinationPad);
            return result;
        }

        /// <summary>
        /// <see cref="DestinationIndices"/> 와 같은 규칙으로 into 를 비우고 채운다 (2차 10단계: 목적지 선택 화면이 열려 있는 동안 프레임마다 목록을 다시 만들므로 목록을 새로 할당하지 않고 재사용하려는 것).
        /// </summary>
        public static void FillDestinationIndices(List<int> into, int bodyCount, int currentIndex, IReadOnlyList<bool> hasPad, bool requireDestinationPad)
        {
            into.Clear();
            for (int i = 0; i < bodyCount && into.Count < MaxDestinations; i++)
            {
                if (i == currentIndex) continue;
                if (requireDestinationPad && !(hasPad != null && i < hasPad.Count && hasPad[i])) continue;
                into.Add(i);
            }
        }

        /// <summary>
        /// 도착한 천체에서 다시 돌아오는 데 드는 자원 (2차 8단계 수정 라운드 11): 그 천체에 살아 있는 발사대가 있으면 발사 비용만, 없으면 발사대 건설 비용 + 발사 비용.
        /// 목적지 패널의 '귀환 주의' 판정이 쓴다.
        /// </summary>
        public static int ReturnCost(bool destinationHasPad, int launchPadCost, int launchCost)
        {
            return destinationHasPad ? launchCost : launchPadCost + launchCost;
        }

        /// <summary>
        /// 귀환 불능(편도 소프트락) 위험인가 (2차 8단계 수정 라운드 11): 행성이 아닌 천체(소행성)로 가는데 <b>발사한 뒤 남는 자원</b>이 귀환 비용(<see cref="ReturnCost"/>)보다 모자랄 때.
        /// 자원 수입은 운석을 격추해 얻는 파편뿐이라 소행성에서는 사실상 자원을 더 얻을 수 없고(소행성 충돌은 파편이 없고 소행성에는 발사대밖에 못 짓는다), 그래서 모자란 채 내리면 돌아올 수 없다.
        /// 행성은 파편을 모을 수 있으므로 위험이 아니다. 이 판정은 <b>경고만</b> 한다 - 발사를 막지는 않는다 (막을지는 사람이 정할 일: Phase2Log 8단계 정한 방식 0).
        /// </summary>
        /// <param name="walletAfterLaunch">발사 비용을 낸 뒤 남는 자원 (= 지금 자원 - 발사 비용)</param>
        public static bool IsStrandRisk(bool destinationIsPlanet, bool destinationHasPad, int walletAfterLaunch, int launchPadCost, int launchCost)
        {
            if (destinationIsPlanet) return false;
            return walletAfterLaunch < ReturnCost(destinationHasPad, launchPadCost, launchCost);
        }
    }
}
