using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 위성 시스템 (9차 3단계, <c>gm.Satellites</c>): 우주선 건조소를 바라보고 G 로 위성을 발사한다. 비용은 우주선 건조 비용과 같은 값(<c>satellite.buildCost / buildWood</c>),
    /// 최대 <c>satellite.maxCount</c> 기, 발사 순서대로 <c>satellite.orbits</c> 의 0, 1, 2 번 궤도를 받는다. 위성은 파괴되지 않으므로 슬롯이 다시 비는 일은 없다.
    /// 실패하면 아무것도 바꾸지 않고(자원 불변) 이유를 알림으로 띄운다. F6(비용 결제 생략)은 지갑이 처리한다 - 우주선 건조와 같은 길(<see cref="Wallet.TrySpend"/>)이다.
    /// </summary>
    public sealed class SatelliteSystem : MonoBehaviour
    {
        GameManager gm;
        readonly List<Satellite> satellites = new List<Satellite>();

        public void Init(GameManager manager) => gm = manager;

        public IReadOnlyList<Satellite> Active => satellites;
        public int Count => satellites.Count;
        public int MaxCount => gm != null && gm.Config.satellite != null ? Mathf.Max(0, gm.Config.satellite.maxCount) : 0;
        public int LaunchCount { get; private set; }

        /// <summary>마지막 발사 시도가 실패한 이유 (알림 문구와 같다). 성공하면 빈 문자열</summary>
        public string LastMessage { get; private set; } = string.Empty;

        /// <summary>위성 발사 비용 (설정, 최종 단위)</summary>
        public ResourceCost LaunchCost
        {
            get
            {
                SatelliteConfig c = gm != null && gm.Config.satellite != null ? gm.Config.satellite : new SatelliteConfig();
                return ResourceCost.FromTotal(c.buildCost, c.buildWood);
            }
        }

        /// <summary>i 번째로 발사한 위성 (없으면 null)</summary>
        public Satellite Get(int index) => index >= 0 && index < satellites.Count ? satellites[index] : null;

        bool Fail(string message, out string reason)
        {
            reason = message; LastMessage = message;
            if (gm != null) gm.Toast(message);
            return false;
        }

        /// <summary>
        /// 건조소 pad 를 바라보며 G: 위성을 발사한다. 발사했으면 true. 건조소가 없거나 파괴됐거나 게임 중이 아니거나 플레이어가 죽었거나 우주선에 타고 있으면 알림 없이 false(해당 없음),
        /// 최대 수 · 프리팹 없음 · 자원 부족은 이유를 알리고 false.
        /// </summary>
        public bool TryLaunch(LaunchPad pad, PlayerController player, out string reason)
        {
            reason = string.Empty; LastMessage = string.Empty;
            if (gm == null || gm.State != GameState.Playing || gm.Planet == null || gm.Config.satellite == null) return false;
            if (pad == null || pad.IsDestroyed || pad.Body == null) return false;
            if (player == null || player.IsRiding || gm.PlayerHealth != null && gm.PlayerHealth.IsDead) return false;
            SatelliteConfig config = gm.Config.satellite;
            if (satellites.Count >= MaxCount) return Fail("위성은 최대 " + MaxCount + "기입니다", out reason);
            if (config.orbits == null || satellites.Count >= config.orbits.Length || config.orbits[satellites.Count] == null)
                return Fail("위성 궤도 설정이 없습니다", out reason);
            GameObject prefab = gm.Catalog != null ? gm.Catalog.satellitePrefab : null;
            if (prefab == null) return Fail("위성 프리팹이 없습니다", out reason);
            ResourceCost cost = LaunchCost;
            if (!gm.Wallet.TrySpend(cost, out ResourceCost paid)) return Fail("자원이 부족합니다 (위성 발사 비용 " + cost + ")", out reason);

            int slot = satellites.Count;
            GameObject go = Instantiate(prefab, transform);
            Satellite satellite = go.GetComponent<Satellite>();
            if (satellite == null) satellite = go.AddComponent<Satellite>();
            satellite.Configure(gm, slot, config.orbits[slot], gm.PlayTime);
            satellites.Add(satellite);
            LaunchCount++;
            gm.Toast(satellite.DisplayName + " 발사 완료 (-" + paid + ")  지도(M)의 '핵 목표 지정'에서 위성 시점을 쓸 수 있습니다");
            return true;
        }

        /// <summary>모든 위성을 치운다 (시험 · 정리용)</summary>
        public void Clear()
        {
            for (int i = 0; i < satellites.Count; i++) if (satellites[i] != null) Destroy(satellites[i].gameObject);
            satellites.Clear();
        }
    }
}
