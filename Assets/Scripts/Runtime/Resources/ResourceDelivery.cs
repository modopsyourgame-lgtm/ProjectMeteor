using System;
using UnityEngine;

namespace ProjectMeteor
{
    public readonly struct DeliveryResult
    {
        public ResourceCost Accepted { get; }
        public ResourceCost Dropped { get; }
        public DeliveryResult(ResourceCost accepted, ResourceCost dropped) { Accepted = accepted; Dropped = dropped; }
    }

    /// <summary>가방 밖의 환불/시작 자원을 원래 천체의 줍는 아이템으로 보존한다.</summary>
    public static class ResourceDelivery
    {
        public static DeliveryResult GiveOrDrop(GameManager gm, ResourceCost amount, CelestialBody body, Vector3 point,
            ResourceDropSource source = ResourceDropSource.Refund)
        {
            if (gm == null) throw new ArgumentNullException(nameof(gm));
            if (!amount.IsValid) throw new ArgumentOutOfRangeException(nameof(amount));
            if (amount.IsZero) return new DeliveryResult(default, default);
            Wallet wallet = gm.Wallet;
            if (wallet.CanAdd(amount))
            {
                if (!wallet.TryAdd(amount)) throw new InvalidOperationException("자원 지급 계획이 바뀌었습니다");
                return new DeliveryResult(amount, default);
            }
            // 원본을 지운 뒤 지급할 수 없게 되지 않도록 저장/드롭 가능 여부를 먼저 확인한다.
            if (body == null || gm.Catalog == null || gm.Catalog.debrisPrefab == null || gm.Catalog.debrisPrefab.GetComponent<Debris>() == null)
                throw new InvalidOperationException("공간 밖의 자원을 보존할 천체/파편 프리팹이 없습니다");
            ResourceCost accepted = wallet.AddPartial(amount), dropped = amount - accepted;
            if (dropped.Wood > 0 && Debris.SpawnMerged(gm, body, point, ItemId.Wood, dropped.Wood, source, true) == null)
                throw new InvalidOperationException("나무 지급 잔여를 보존하지 못했습니다");
            if (dropped.Ore > 0 && Debris.SpawnMerged(gm, body, point, ItemId.Ore, dropped.Ore, source, true) == null)
                throw new InvalidOperationException("광석 지급 잔여를 보존하지 못했습니다");
            return new DeliveryResult(accepted, dropped);
        }
    }
}
