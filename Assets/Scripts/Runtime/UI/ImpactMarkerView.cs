using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 예상 낙하 지점 월드 표시 (2차 5단계): 탐지된 운석의 예상 낙하 지점(<c>Meteor.ImpactLocalDirection</c>, 행성 로컬)을 지표에 링 + 기둥으로 보여 준다.
    /// 표시 최대 개수는 <c>GameConfig.detection.impactMarkerMax</c>, 넘으면 낙하가 임박한(지표에 닿을 시간이 짧은) 운석부터. 표시 객체는 풀링한다(부족할 때만 만든다).
    /// 실행 순서 30: 탐지 시스템(5)이 이번 프레임의 탐지 목록을 만든 뒤에 읽는다.
    /// </summary>
    [DefaultExecutionOrder(30)]
    public sealed class ImpactMarkerView : MonoBehaviour
    {
        GameManager gm;
        readonly List<ImpactMarker> pool = new List<ImpactMarker>();
        readonly List<Meteor> scratch = new List<Meteor>();
        readonly List<ImpactMarker> shipPool = new List<ImpactMarker>();
        readonly List<InvasionShip> ships = new List<InvasionShip>();
        public int ShipActiveCount { get; private set; }
        public int ShipPoolSize => shipPool.Count;
        public ImpactMarker ActiveShipMarker(int index) => shipPool[index];

        /// <summary>지금 보이는 표시 수</summary>
        public int ActiveCount { get; private set; }

        /// <summary>지금까지 만든 표시 객체 수 (풀 크기)</summary>
        public int PoolSize => pool.Count;

        /// <summary>보이는 표시 i (0 ~ ActiveCount-1)</summary>
        public ImpactMarker ActiveMarker(int index) => pool[index];

        public void Init(GameManager manager)
        {
            gm = manager;
        }

        void Update()
        {
            Refresh();
        }

        /// <summary>탐지된 운석에 맞춰 표시를 갱신한다 (Update 가 프레임마다 부르고, 프레임 없는 테스트는 <c>Detection.Refresh()</c> 뒤에 직접 부른다)</summary>
        public void Refresh()
        {
            Planet planet = gm != null ? gm.Planet : null;
            GameObject prefab = gm != null && gm.Catalog != null ? gm.Catalog.impactMarkerPrefab : null;
            DetectionSystem detection = gm != null ? gm.Detection : null;

            int count = 0;
            if (planet != null && prefab != null && detection != null)
            {
                DetectionConfig cfg = gm.Config.detection;
                detection.CopySoonest(scratch, cfg.impactMarkerMax);
                for (int i = 0; i < scratch.Count; i++)
                {
                    Meteor m = scratch[i];
                    ImpactMarker marker = Acquire(i, prefab);
                    if (marker == null) break;
                    marker.Show(planet, m, m.ImpactLocalDirection, m.Settings.damageRadius, cfg);
                    count++;
                }
            }
            for (int i = count; i < pool.Count; i++) pool[i].Hide();
            ActiveCount = count;
            int shipCount = 0;
            if (prefab != null && detection != null)
            {
                detection.CopySoonestShips(ships, gm.Config.invasion.markerLimit);
                for (int i = 0; i < ships.Count; i++)
                {
                    ImpactMarker marker = AcquireFrom(shipPool, i, prefab);
                    if (marker == null) break;
                    InvasionShip ship = ships[i];
                    marker.SetMaterial(gm.Catalog.invasionMarkerMaterial);
                    marker.ShowAt(ship.Body, ship.LandingLocalDirection, gm.Config.invasion.markerRadius, gm.Config.detection);
                    shipCount++;
                }
            }
            for (int i = shipCount; i < shipPool.Count; i++) shipPool[i].Hide();
            ShipActiveCount = shipCount;
        }

        ImpactMarker Acquire(int index, GameObject prefab)
            => AcquireFrom(pool, index, prefab);

        ImpactMarker AcquireFrom(List<ImpactMarker> items, int index, GameObject prefab)
        {
            while (items.Count <= index)
            {
                GameObject go = Instantiate(prefab);
                go.name = prefab.name;
                var marker = go.GetComponent<ImpactMarker>();
                if (marker == null)
                {
                    Destroy(go);
                    return null;
                }
                go.SetActive(false);
                items.Add(marker);
            }
            return items[index];
        }

        void OnDestroy()
        {
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i] != null) Destroy(pool[i].gameObject);
            }
            pool.Clear();
            for (int i = 0; i < shipPool.Count; i++) if (shipPool[i] != null) Destroy(shipPool[i].gameObject);
            shipPool.Clear();
        }
    }
}
