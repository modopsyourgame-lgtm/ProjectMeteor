using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 송전탑 연결선 표시 (2차 6단계): 근접 간선마다 건물 전선 고정점 사이에 가는 발광 선(전선과 다른 재질, 풀링)이 그려지는가 /
    /// 간선 구성이 바뀔 때만 다시 놓는가 / 행성의 자식이라 자전을 따라가는가.
    /// </summary>
    public class PylonDisplayPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create();

        [TearDown]
        public void TearDown() => world.Dispose();

        static readonly Vector3 Origin = TestWorld.Dir(20f, 10f);

        PowerNetwork Power => world.Gm.Power;

        Vector3 At(float meters) => world.Offset(Origin, meters, Vector3.right);

        [Test]
        public void TheConnectionLines_AreDrawnForEveryProximityEdge_BetweenTheWireAnchors()
        {
            Pylon p = world.SpawnPylon(At(0f));
            Extractor e = world.SpawnExtractor(At(-40f), 1, 1);
            Turret t = world.SpawnTurret(At(30f));
            Radar r = world.SpawnRadar(At(55f));
            Extractor far = world.SpawnExtractor(At(200f), 1, 1);
            Power.SyncPylonLinks();

            PylonLinkView view = world.Gm.PylonLinks;
            Assert.IsNotNull(view);
            Assert.AreEqual(3, Power.PylonLinks.Count, "송전탑 - 추출기 40m / 포탑 30m / 레이더 55m (200m 추출기는 반경 밖)");
            Assert.AreEqual(3, view.ActiveCount);

            var ends = new List<string>();
            for (int i = 0; i < view.ActiveCount; i++)
            {
                PowerNetwork.Link link = Power.PylonLinks[i];
                LineRenderer lr = view.LineAt(i);
                Assert.IsTrue(lr.gameObject.activeSelf);
                Assert.AreEqual(2, lr.positionCount, "건물 사이 직선");
                Assert.IsFalse(lr.useWorldSpace, "천체의 자식(로컬 좌표)이라 천체와 함께 움직인다");
                Assert.AreSame(world.Planet.transform, lr.transform.parent);
                Vector3 a = lr.transform.TransformPoint(lr.GetPosition(0)), b = lr.transform.TransformPoint(lr.GetPosition(1));
                Assert.AreEqual(0f, Vector3.Distance(a, link.A.WireAnchorPosition), 2e-3f, "한 끝은 건물 A 의 전선 고정점");
                Assert.AreEqual(0f, Vector3.Distance(b, link.B.WireAnchorPosition), 2e-3f, "다른 끝은 건물 B 의 전선 고정점");
                Assert.IsTrue(link.A == p || link.B == p, "모든 연결선은 송전탑에서 나간다");
                Assert.AreSame(world.Catalog.pylonLinkMaterial, lr.sharedMaterial, "전선과 다른 연결선 재질");
                Assert.AreEqual(world.Config.pylon.linkWidth, lr.widthMultiplier, 1e-6f);
                ends.Add(((link.A == p ? link.B : link.A).DisplayName));
            }
            Assert.Less(world.Config.pylon.linkWidth, world.Config.fx.wireWidth, "연결선은 전선보다 가늘다");
            Assert.AreEqual(0, world.Gm.Wires.LineCount, "근접 연결선은 전선(WireView)이 아니다");

            // 같은 장면에 전선을 하나 이으면 전선과 연결선은 다른 객체/다른 재질이다
            Power.Connect(e, t);
            Assert.AreEqual(1, world.Gm.Wires.LineCount);
            Assert.AreSame(world.Catalog.wireMaterial, world.Gm.Wires.LineAt(0).sharedMaterial);
            Assert.AreNotSame(world.Gm.Wires.LineAt(0).sharedMaterial, view.LineAt(0).sharedMaterial);
            Assert.AreEqual(3, view.ActiveCount, "전선을 잇는다고 연결선이 바뀌지 않는다");
            Assert.IsNotNull(r);
            Assert.IsNotNull(far);
            Metric.Log($"송전탑 연결선: 근접 간선 {Power.PylonLinks.Count}개 = 선 {view.ActiveCount}개 (풀 {view.PoolSize}개, 끝점 오차 2mm 이내, 천체의 자식 로컬 좌표), 연결된 건물 {string.Join("/", ends)}, 굵기 {world.Config.pylon.linkWidth}m (전선 {world.Config.fx.wireWidth}m), 전선 선 {world.Gm.Wires.LineCount}개와 재질이 다르다");
        }

        [Test]
        public void TheLines_AreRedrawnOnlyWhenTheEdgeSetChanges_AndThePoolIsReused()
        {
            Pylon p = world.SpawnPylon(At(0f));
            world.SpawnExtractor(At(-40f), 1, 1);
            world.SpawnTurret(At(30f));
            Power.SyncPylonLinks();
            PylonLinkView view = world.Gm.PylonLinks;
            Assert.AreEqual(2, view.ActiveCount);
            Assert.AreEqual(2, view.PoolSize);
            int rebuilds = view.RebuildCount;
            int recomputes = Power.PylonRecomputeCount;

            // 반경 밖에 건물을 지어도 간선 구성은 그대로: 계산은 하지만 선은 다시 놓지 않는다
            world.SpawnExtractor(At(300f), 1, 1);
            Power.SyncPylonLinks();
            Assert.AreEqual(recomputes + 1, Power.PylonRecomputeCount);
            Assert.AreEqual(rebuilds, view.RebuildCount, "간선이 그대로면 선도 그대로");

            // 반경 안에 건물을 지으면 선이 하나 늘어난다 (풀에서 새 선 하나)
            Building near = world.SpawnRadar(At(55f));
            Power.SyncPylonLinks();
            Assert.AreEqual(rebuilds + 1, view.RebuildCount);
            Assert.AreEqual(3, view.ActiveCount);
            Assert.AreEqual(3, view.PoolSize);

            // 그 건물이 부서지면 선이 하나 줄어든다 (선 객체는 풀에 남는다)
            near.Break();
            Power.SyncPylonLinks();
            Assert.AreEqual(rebuilds + 2, view.RebuildCount);
            Assert.AreEqual(2, view.ActiveCount);
            Assert.AreEqual(3, view.PoolSize, "풀은 줄지 않는다");
            Assert.IsFalse(view.LineAt(2).gameObject.activeSelf, "남는 선은 꺼 둔다");

            // 다시 지으면 꺼 둔 선을 다시 쓴다 (새 객체를 만들지 않는다)
            world.SpawnTurret(At(-50f));
            Power.SyncPylonLinks();
            Assert.AreEqual(rebuilds + 3, view.RebuildCount);
            Assert.AreEqual(3, view.ActiveCount);
            Assert.AreEqual(3, view.PoolSize, "풀 재사용");
            Assert.IsTrue(view.LineAt(2).gameObject.activeSelf);

            // 송전탑이 사라지면 선이 모두 꺼진다
            p.Break();
            Power.SyncPylonLinks();
            Assert.AreEqual(0, view.ActiveCount);
            Assert.AreEqual(3, view.PoolSize);
            for (int i = 0; i < view.PoolSize; i++) Assert.IsFalse(view.LineAt(i).gameObject.activeSelf);
            Metric.Log($"연결선 다시 놓기: 기준 {rebuilds}회 -> 반경 밖 건물 건설(재계산 +1, 다시 놓기 0) -> 반경 안 건물 건설 {rebuilds + 1}회 -> 파괴 {rebuilds + 2}회(선 3 -> 2, 풀 3 유지) -> 재건설 {rebuilds + 3}회(풀 재사용, 풀 {view.PoolSize}개) -> 송전탑 파괴 후 선 {view.ActiveCount}개");
        }

        [Test]
        public void TheLines_FollowThePlanetRotation_BecauseTheyAreChildrenOfIt()
        {
            Pylon p = world.SpawnPylon(At(0f));
            Extractor e = world.SpawnExtractor(At(-40f), 1, 1);
            Turret t = world.SpawnTurret(At(30f));
            Power.SyncPylonLinks();
            PylonLinkView view = world.Gm.PylonLinks;
            Assert.AreEqual(2, view.ActiveCount);

            var localBefore = new List<Vector3>();
            for (int i = 0; i < view.ActiveCount; i++)
            {
                localBefore.Add(view.LineAt(i).GetPosition(0));
                localBefore.Add(view.LineAt(i).GetPosition(1));
            }
            Vector3 worldBefore = view.LineAt(0).transform.TransformPoint(view.LineAt(0).GetPosition(0));

            world.Planet.Rotate(30f);
            int rebuilds = view.RebuildCount;
            Power.SyncPylonLinks();

            float moved = Vector3.Distance(worldBefore, view.LineAt(0).transform.TransformPoint(view.LineAt(0).GetPosition(0)));
            Assert.Greater(moved, 100f, "행성이 30도 도는 동안 지표의 점은 수백 m 움직인다");
            float worstLocal = 0f, worstEnd = 0f;
            for (int i = 0; i < view.ActiveCount; i++)
            {
                LineRenderer lr = view.LineAt(i);
                worstLocal = Mathf.Max(worstLocal, Vector3.Distance(localBefore[2 * i], lr.GetPosition(0)), Vector3.Distance(localBefore[2 * i + 1], lr.GetPosition(1)));
                PowerNetwork.Link link = Power.PylonLinks[i];
                worstEnd = Mathf.Max(worstEnd,
                    Vector3.Distance(lr.transform.TransformPoint(lr.GetPosition(0)), link.A.WireAnchorPosition),
                    Vector3.Distance(lr.transform.TransformPoint(lr.GetPosition(1)), link.B.WireAnchorPosition));
            }
            Assert.AreEqual(0f, worstLocal, 1e-6f, "로컬 좌표는 그대로 (다시 놓지 않았다)");
            Assert.AreEqual(rebuilds, view.RebuildCount, "자전은 간선 구성을 바꾸지 않는다");
            Assert.AreEqual(0f, worstEnd, 5e-3f, "행성이 돌아도 끝점은 건물 전선 고정점 그대로");
            Assert.IsNotNull(p);
            Assert.IsNotNull(e);
            Assert.IsNotNull(t);
            Metric.Log($"연결선과 행성 자전: 행성 30° 자전 뒤 선 끝점이 월드에서 {moved:F1}m 움직였고 건물 전선 고정점과 최대 {worstEnd:F5}m 차이, 로컬 좌표 변화 {worstLocal:F6}m, 다시 놓기 0회");
        }
    }
}
