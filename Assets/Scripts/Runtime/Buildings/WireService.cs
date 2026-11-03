using System.Globalization;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 전선 규칙 서비스 (3차 3단계, <c>gm.Wiring</c>): 플레이어가 전선을 이을 때의 판정 · 지불 · 환불 · 철거 선택. 입력 처리(<c>BuildController</c>)와 분리해 테스트가 직접 부른다.
    /// <b>규칙</b>: 같은 천체 위의 두 건물(송수신기 포함) / 두 전선 고정점 사이 직선거리 &lt;= 최대 길이 (100m, 양 끝이 송전탑이면 300m, 경계 포함) /
    /// 양쪽 모두 연결 수 한도(<see cref="Building.WireCapacity"/>) 미만 / 이미 이어진 쌍이 아님 / 비용 ceil(길이 / 25) 을 지불할 수 있음. 실패하면 아무것도 바꾸지 않는다 (지출 0).
    /// <see cref="PowerNetwork.Connect"/> 는 규칙 없는 원시 연산으로 남아 있다 (테스트 픽스처가 규칙 밖의 연결을 만든다) - 도구 경로는 이 서비스를 거친다.
    /// 지불한 자원은 <see cref="PowerNetwork.Link.Cost"/> 에 저장돼 철거 · 건물 파괴 때 설정이 바뀌었어도 정확히 환불된다.
    /// </summary>
    public sealed class WireService
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        readonly GameManager gm;

        public WireService(GameManager manager)
        {
            gm = manager;
        }

        WireConfig Cfg => gm.Config.wire;

        // ── 판정 ────────────────────────────────────────────────

        /// <summary>두 건물 사이 전선의 최대 길이 (m): 양 끝이 모두 송전탑이면 wire.pylonMaxLength, 아니면 wire.maxLength</summary>
        public float MaxLengthOf(Building a, Building b)
        {
            WireConfig c = Cfg;
            bool bothPylons = a != null && b != null && a.Kind == BuildingKind.Pylon && b.Kind == BuildingKind.Pylon;
            return (float)WireMath.MaxLength(bothPylons, c.maxLength, c.pylonMaxLength);
        }

        /// <summary>길이(m)에 대한 전선 비용 (설정 wire.metersPerCost, 올림)</summary>
        public int CostOf(double length) => WireMath.Cost(length, Cfg.metersPerCost, Cfg.costScaleTwentieths);

        /// <summary>
        /// 두 건물을 전선으로 이을 수 있는가. 순서대로: 같은 건물 / 다른 천체 / 이미 이어짐 / 너무 김 / 첫 번째 건물 가득 참 / 두 번째 건물 가득 참 / 자원 부족.
        /// length = 두 전선 고정점(Socket_Power / Socket_Wire) 사이 직선거리 (m), cost = 그 길이의 전선 비용 (이을 수 있거나 자원만 모자랄 때 채워진다).
        /// </summary>
        public WireCheck Check(Building a, Building b, out double length, out int cost)
        {
            length = 0.0;
            cost = 0;
            if (a == null || b == null || a == b || a.IsDestroyed || b.IsDestroyed) return WireCheck.Self;
            if (a.Body == null || a.Body != b.Body) return WireCheck.DifferentBody;
            if (gm.Power.IsLinked(a, b)) return WireCheck.Duplicate;

            length = WireMath.Length(DVec3.From(a.WireAnchorPosition), DVec3.From(b.WireAnchorPosition));
            cost = CostOf(length);
            if (!WireMath.Within(length, MaxLengthOf(a, b))) return WireCheck.TooLong;
            if (gm.Power.WireCountOf(a) >= a.WireCapacity) return WireCheck.CapacityA;
            if (gm.Power.WireCountOf(b) >= b.WireCapacity) return WireCheck.CapacityB;
            if (!gm.Wallet.CanAfford(new ResourceCost(cost, 0))) return WireCheck.Funds;
            return WireCheck.Ok;
        }

        /// <summary>두 건물을 전선으로 잇는다 (규칙을 지킨다). 이으면 비용을 차감하고 true. 아니면 아무것도 바꾸지 않고 false, result 에 이유.</summary>
        public bool TryConnect(Building a, Building b, out WireCheck result)
        {
            result = Check(a, b, out _, out int cost);
            if (result != WireCheck.Ok) return false;
            CelestialBody refundBody = a.Body;
            Vector3 refundPoint = a.transform.position;
            if (!gm.Wallet.TrySpend(new ResourceCost(cost, 0), out ResourceCost paid))
            {
                result = WireCheck.Funds;
                return false;
            }
            if (!gm.Power.Connect(a, b, paid.Wood))   // 전선이 든 환불액은 실제로 낸 나무다 (F6 무료 전선은 0) - 7차 2단계
            {
                gm.GiveOrDrop(paid, refundBody, refundPoint);
                result = WireCheck.Self;
                return false;
            }
            return true;
        }

        /// <summary>두 건물을 잇는 전선을 철거하고 지불한 자원을 환불한다 (우클릭). 이어져 있지 않았으면 false. refund = 돌려받은 자원</summary>
        public bool TryRemove(Building a, Building b, out int refund)
        {
            return gm.Power.Disconnect(a, b, out refund);
        }

        // ── 빈 땅 클릭: 전선 기둥 Mk1 자동 설치 + 연결 ─────────────

        /// <summary>전선 기둥(등급)의 건설 비용</summary>
        public ResourceCost PoleCost(int tier) => gm.Buildings.CostOf(WirePole.KindOfTier(tier));

        /// <summary>
        /// 새로 세울 전선 기둥의 전선 고정점 월드 위치 (아직 세우기 전에 길이를 미리 재기 위해): 프리팹의 고정점(<c>Socket_Wire</c>)의 로컬 위치를 배치 자세에 얹는다.
        /// 프리팹이 없으면 위쪽 2m (전선 기둥 모델의 고정점 높이).
        /// </summary>
        public Vector3 PoleAnchorAt(Placement placement, BuildingKind kind)
        {
            Vector3 offset = Vector3.up * 2f;
            GameObject prefab = gm.Buildings.PrefabOf(kind);
            Building prefabBuilding = prefab != null ? prefab.GetComponent<Building>() : null;
            if (prefabBuilding != null) offset = prefab.transform.InverseTransformPoint(prefabBuilding.WireAnchorPosition);
            return placement.Point + placement.Rotation * offset;
        }

        /// <summary>
        /// 첫 건물에서 빈 땅(배치 판정 placement)으로 전선을 뽑는다면 이을 수 있는가: Mk1 기둥 자리가 유효하고(점유 · 거리 · 프리팹) 첫 건물의 연결 수가 남고 길이가 최대 이하이고
        /// <b>기둥 비용 + 전선 비용</b> 합계를 낼 수 있어야 한다. NoPlacement / DifferentBody / CapacityA / TooLong / Funds / Ok.
        /// </summary>
        public WireCheck CheckNewPole(Building first, Placement placement, out double length, out int wireCost, out ResourceCost totalCost)
        {
            length = 0.0;
            wireCost = 0;
            totalCost = ResourceCost.Zero;
            if (first == null || first.IsDestroyed) return WireCheck.Self;
            if (placement.Result != PlaceResult.Ok && placement.Result != PlaceResult.NotEnoughResources) return WireCheck.NoPlacement;   // 자원은 아래에서 합계로 본다
            if (placement.Body == null || placement.Body != first.Body) return WireCheck.DifferentBody;
            if (gm.Power.WireCountOf(first) >= first.WireCapacity) return WireCheck.CapacityA;

            BuildingKind kind = BuildingKind.WirePoleMk1;
            length = WireMath.Length(DVec3.From(first.WireAnchorPosition), DVec3.From(PoleAnchorAt(placement, kind)));
            wireCost = CostOf(length);
            totalCost = gm.Buildings.CostOf(kind) + new ResourceCost(wireCost, 0);
            if (!WireMath.Within(length, Cfg.maxLength)) return WireCheck.TooLong;
            if (!gm.Wallet.CanAfford(totalCost)) return WireCheck.Funds;
            return WireCheck.Ok;
        }

        /// <summary>
        /// 첫 건물에서 빈 땅으로 전선을 잇는다: Mk1 기둥을 자동으로 세우고 (기둥 비용) 첫 건물과 기둥을 전선으로 잇는다 (전선 비용). 먼저 합계로 판정하므로 실패하면 기둥도 세우지 않고 아무것도 지불하지 않는다.
        /// 성공하면 true 와 새 기둥 (이어서 그 기둥에서 다음 전선을 뽑을 수 있다). 실패하면 false 와 이유.
        /// </summary>
        public bool TryConnectNewPole(Building first, Placement placement, out WireCheck result, out Building pole)
        {
            pole = null;
            result = CheckNewPole(first, placement, out _, out _, out _);
            if (result != WireCheck.Ok) return false;

            BuildingKind kind = BuildingKind.WirePoleMk1;
            Building built = gm.Buildings.Place(kind, placement, out ResourceCost polePaid);
            if (built == null)
            {
                result = WireCheck.NoPlacement;
                return false;
            }
            if (!TryConnect(first, built, out WireCheck connect))
            {
                // 미리 잰 기대와 실제 고정점이 어긋나 연결이 실패하면 기둥을 치우고 기둥 비용을 돌려준다 (자원을 잃지 않는다)
                built.Dismantle();
                gm.GiveOrDrop(polePaid, placement.Body, placement.Point);
                result = connect;
                return false;
            }
            pole = built;
            return true;
        }

        // ── 우클릭 철거 선택 ─────────────────────────────────────

        /// <summary>
        /// 시선 광선이 가리키는 전선 (3차 3단계, 우클릭 철거): 광선과 처진 곡선(<see cref="WireCurve"/>) 사이 거리가 <paramref name="pickRadius"/> 이하이고
        /// 광선을 따라 <paramref name="maxDistance"/> 안에서 만나는 전선 중 가장 가까운 것. 없으면 false.
        /// </summary>
        public bool PickWire(Ray ray, float maxDistance, float pickRadius, out PowerNetwork.Link picked)
        {
            picked = null;
            System.Collections.Generic.IReadOnlyList<PowerNetwork.Link> links = gm.Power.Links;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < links.Count; i++)
            {
                PowerNetwork.Link link = links[i];
                if (link.A == null || link.B == null || link.A.IsDestroyed || link.B.IsDestroyed) continue;
                CelestialBody body = link.A.Body;
                if (body == null || body != link.B.Body) continue;

                var curve = new WireCurve(body, link.A.WireAnchorPosition, link.B.WireAnchorPosition, false, Cfg, gm.Config.fx.wireSegmentLength);
                Vector3 previous = curve.Point(0);
                for (int s = 1; s <= curve.Segments; s++)
                {
                    Vector3 next = curve.Point(s);
                    float miss = WireCurve.RaySegmentDistance(ray, previous, next, out float along);
                    if (miss <= pickRadius && along <= maxDistance && along < bestDistance)
                    {
                        bestDistance = along;
                        picked = link;
                    }
                    previous = next;
                }
            }
            return picked != null;
        }

        // ── 문구 ────────────────────────────────────────────────

        /// <summary>
        /// 판정 결과의 알림 문구 (한 번 눌렀을 때만 만든다 - 프레임마다 부르지 않는다). a · b 는 판정에 쓴 두 건물 (b 가 없으면 null), length = 직선거리, cost = 전선 비용 (자동 기둥이면 기둥 + 전선 합계).
        /// </summary>
        public string Describe(WireCheck check, Building a, Building b, double length, int cost)
            => Describe(check, a, b, length, new ResourceCost(cost, 0));

        public string Describe(WireCheck check, Building a, Building b, double length, ResourceCost cost)
        {
            switch (check)
            {
                case WireCheck.Ok: return string.Empty;
                case WireCheck.Self: return "연결할 두 번째 건물을 고르세요";
                case WireCheck.RelayPair: return RelayRules.RejectOrdinaryMessage;
                case WireCheck.DifferentBody: return PowerNetwork.DifferentBodyMessage;
                case WireCheck.Duplicate: return "이미 전선으로 이어져 있습니다 (우클릭으로 철거)";
                case WireCheck.TooLong:
                    return "전선이 너무 깁니다 (" + length.ToString("F1", Inv) + "m / 최대 " + MaxLengthOf(a, b).ToString("F0", Inv) + "m)";
                case WireCheck.CapacityA:
                    return (a != null ? a.DisplayName : "건물") + " 의 전선 연결이 가득 찼습니다 (" + (a != null ? a.WireCapacity : 0) + "개)";
                case WireCheck.CapacityB:
                    return (b != null ? b.DisplayName : "건물") + " 의 전선 연결이 가득 찼습니다 (" + (b != null ? b.WireCapacity : 0) + "개)";
                case WireCheck.Funds: return "자원이 부족합니다 (필요 " + cost + ")";
                case WireCheck.NoPlacement: return "전선 기둥을 세울 수 없는 자리입니다";
                default: return string.Empty;
            }
        }
    }
}
