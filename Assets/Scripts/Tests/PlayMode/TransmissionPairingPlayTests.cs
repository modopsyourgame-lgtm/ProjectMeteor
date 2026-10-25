using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 송신기/수신기 짝짓기 규칙 (2차 9단계): 송신기-수신기 클릭(순서 무관, 거리 무관) · 1:1 · 새 상대와 짝지으면 기존 짝 해제 · 같은 짝 다시 클릭하면 해제 ·
    /// 송신기-송신기 / 수신기-수신기 / 송수신기-일반 건물 거부 + 알림 · 건물이 파괴되면 짝 소멸 · 전선 도구 경로(BuildController)와 일반 전선 규칙(같은 천체만).
    /// </summary>
    public class TransmissionPairingPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create(asteroids: true);

        [TearDown]
        public void TearDown() => world.Dispose();

        TransmissionSystem Sys => world.Gm.Transmission;

        /// <summary>행성 위에서 서로 50m 떨어진 송신기/수신기 (방향 인덱스 i 의 둘레, 같은 행성이라 연결됨)</summary>
        (Transmitter t, Receiver r) PlanetPair(int i)
        {
            Vector3 home = TestWorld.Dir(30f * i, 20f);
            return (world.SpawnTransmitter(home), world.SpawnReceiver(world.Offset(home, 50f, Vector3.right)));
        }

        static int PairedTransmitterCount() => Transmitter.Transmitters.Count(t => t.Partner != null);

        static void AssertOneToOne()
        {
            foreach (Transmitter t in Transmitter.Transmitters)
            {
                if (t.Partner == null) continue;
                Assert.AreSame(t, t.Partner.Partner, "짝은 서로를 가리킨다");
            }
            foreach (Receiver r in Receiver.Receivers)
            {
                if (r.Partner == null) continue;
                Assert.AreSame(r, r.Partner.Partner, "짝은 서로를 가리킨다");
            }
        }

        // ── 짝짓기 ──────────────────────────────────────────────

        [Test]
        public void ATransmitterAndAReceiver_ArePaired_InEitherClickOrder_AtAnyDistance()
        {
            Asteroid far = world.AsteroidNamed("H2");
            world.SetSky(0.0);
            Vector3 oppositeSide = -(far.Center - world.Planet.Center).normalized;   // H2 의 정반대편 지표 (행성이 아직 돌지 않았으니 로컬 방향 = 월드 방향)
            Transmitter t = world.SpawnTransmitter(oppositeSide);
            Receiver r = (Receiver)world.SpawnBuildingLocal(far, BuildingKind.Receiver, Vector3.up);
            Transmitter t2 = world.SpawnTransmitter(TestWorld.Dir(120f, 10f));
            Receiver r2 = world.SpawnReceiver(world.Offset(TestWorld.Dir(120f, 10f), 50f, Vector3.right));

            // 송신기 -> 수신기 순서
            PairResult first = Sys.ClickPair(t, r, out string m1);
            Assert.AreEqual(PairResult.Paired, first);
            Assert.AreSame(r, t.Partner);
            Assert.AreSame(t, r.Partner);
            Assert.AreNotEqual(TransmissionState.NoPartner, t.State, "짝이 생기면 바로 평가된다");
            Assert.AreNotEqual(TransmissionState.Connected, t.State, "다른 천체의 먼 소행성: 연결되지 않아도 짝짓기는 된다 (거리와 무관)");
            Assert.AreEqual(t.State, r.State, "양쪽이 같은 상태를 본다");
            Assert.Greater(t.PartnerDistance, world.Config.transmission.maxDistance, "9000m 를 넘는 거리");
            StringAssert.Contains("짝지었습니다", m1);
            StringAssert.Contains("끊김", m1, "짝은 지어졌지만 끊김 상태라고 알린다");

            // 수신기 -> 송신기 순서 (다른 쌍)
            PairResult second = Sys.ClickPair(r2, t2, out string m2);
            Assert.AreEqual(PairResult.Paired, second, "클릭 순서 무관");
            Assert.AreSame(r2, t2.Partner);
            Assert.AreSame(t2, r2.Partner);
            Assert.AreEqual(TransmissionState.Connected, t2.State, "같은 행성 위 50m: 연결됨");
            StringAssert.Contains("연결됨", m2);
            Assert.AreEqual(2, PairedTransmitterCount());
            AssertOneToOne();
            Metric.Log($"송수신기 짝짓기: 송신기->수신기 순서 / 수신기->송신기 순서 모두 Paired, 거리와 무관(행성 송신기 - 소행성 H2 수신기 {t.PartnerDistance:F0}m = 끊김이어도 짝은 지어짐, 상태 '{TransmissionMath.Label(t.State)}'), 행성 위 50m 쌍은 '{TransmissionMath.Label(t2.State)}', 알림 '{m1}' / '{m2}'");
        }

        [Test]
        public void Pairing_IsOneToOne_AndANewPartnerReleasesTheOldPairOfEitherSide()
        {
            (Transmitter t1, Receiver r1) = PlanetPair(0);
            (Transmitter t2, Receiver r2) = PlanetPair(1);

            Assert.AreEqual(PairResult.Paired, Sys.ClickPair(t1, r1, out string m0));
            StringAssert.DoesNotContain("기존 짝", m0);
            Assert.AreEqual(1, PairedTransmitterCount());

            // t1 을 r2 와 짝지으면 t1 의 기존 짝 r1 이 풀린다
            Assert.AreEqual(PairResult.Paired, Sys.ClickPair(t1, r2, out string m1));
            StringAssert.Contains("기존 짝은 풀림", m1);
            Assert.AreSame(r2, t1.Partner);
            Assert.AreSame(t1, r2.Partner);
            Assert.IsNull(r1.Partner, "r1 은 짝이 풀렸다");
            Assert.AreEqual(TransmissionState.NoPartner, r1.State);
            Assert.AreEqual(0.0, r1.PartnerDistance);
            Assert.IsNull(t2.Partner);
            Assert.AreEqual(1, PairedTransmitterCount());
            AssertOneToOne();

            // 수신기 r2 를 다른 송신기 t2 와 짝지으면 r2 의 기존 짝 t1 이 풀린다 (수신기 쪽에서도 1:1)
            Assert.AreEqual(PairResult.Paired, Sys.ClickPair(r2, t2, out string m2));
            StringAssert.Contains("기존 짝은 풀림", m2);
            Assert.AreSame(t2, r2.Partner);
            Assert.IsNull(t1.Partner, "t1 은 짝이 풀렸다");
            Assert.AreEqual(TransmissionState.NoPartner, t1.State);
            Assert.AreEqual(1, PairedTransmitterCount());
            AssertOneToOne();

            // 풀린 둘끼리 다시 짝지을 수 있다
            Assert.AreEqual(PairResult.Paired, Sys.ClickPair(t1, r1, out string m3));
            StringAssert.DoesNotContain("기존 짝", m3);
            Assert.AreEqual(2, PairedTransmitterCount());
            Assert.AreSame(r1, t1.Partner);
            Assert.AreSame(r2, t2.Partner);
            AssertOneToOne();

            // 두 쌍이 교차하는 재짝짓기 (t1-r1, t2-r2 -> t1-r2: t2 와 r1 이 한꺼번에 풀림)
            Assert.AreEqual(PairResult.Paired, Sys.ClickPair(t1, r2, out string m4));
            Assert.IsNull(t2.Partner);
            Assert.IsNull(r1.Partner);
            Assert.AreSame(r2, t1.Partner);
            Assert.AreEqual(1, PairedTransmitterCount());
            AssertOneToOne();
            Metric.Log($"짝짓기 1:1: t1-r1 -> t1-r2 (r1 풀림) -> r2-t2 (t1 풀림) -> t1-r1 (두 쌍) -> t1-r2 (t2 · r1 한꺼번에 풀림), 매 단계 짝은 서로를 가리키고 쌍 수 1/1/2/1, 알림 '{m1}'");
        }

        [Test]
        public void ClickingTheSamePairAgain_UnpairsIt_AndAnotherClickPairsItAgain()
        {
            (Transmitter t, Receiver r) = PlanetPair(2);
            Assert.AreEqual(PairResult.Paired, Sys.ClickPair(t, r, out _));
            Assert.AreEqual(TransmissionState.Connected, t.State);
            Assert.AreEqual(1, world.Gm.Power.TransmissionLinks.Count);

            Assert.AreEqual(PairResult.Unpaired, Sys.ClickPair(t, r, out string off), "같은 짝을 다시 클릭하면 해제");
            Assert.AreEqual(RelayRules.UnpairedMessage, off);
            Assert.IsNull(t.Partner);
            Assert.IsNull(r.Partner);
            Assert.AreEqual(TransmissionState.NoPartner, t.State);
            Assert.AreEqual(TransmissionState.NoPartner, r.State);
            Assert.AreEqual(0, world.Gm.Power.TransmissionLinks.Count, "연결도 사라졌다");

            Assert.AreEqual(PairResult.Paired, Sys.ClickPair(r, t, out _), "수신기부터 클릭해도 다시 짝지어진다");
            Assert.AreEqual(PairResult.Unpaired, Sys.ClickPair(r, t, out _), "순서를 바꿔 다시 클릭해도 해제");
            Assert.AreEqual(0, PairedTransmitterCount());

            // API: Unpair 는 짝이 없으면 false
            Assert.IsFalse(Sys.Unpair(t));
            Assert.IsFalse(Sys.Unpair(null));
            Assert.IsFalse(Sys.Pair(t, r), "처음 짝지을 때는 기존 짝이 없어 replaced 가 false");
            Assert.AreSame(r, t.Partner);
            Assert.IsTrue(Sys.Unpair(r));
            Assert.IsNull(t.Partner);
        }

        [Test]
        public void TheRejectedCombinations_ChangeNothing_AndTellWhy()
        {
            (Transmitter t1, Receiver r1) = PlanetPair(3);
            Transmitter t2 = world.SpawnTransmitter(world.Offset(TestWorld.Dir(90f, 20f), 100f, Vector3.right));
            Receiver r2 = world.SpawnReceiver(world.Offset(TestWorld.Dir(90f, 20f), 150f, Vector3.right));
            Building extractor = world.SpawnExtractor(world.Offset(TestWorld.Dir(90f, 20f), 200f, Vector3.right), 3);
            Building pylon = world.SpawnPylon(world.Offset(TestWorld.Dir(90f, 20f), 250f, Vector3.right));
            Assert.AreEqual(PairResult.Paired, Sys.ClickPair(t1, r1, out _));
            int recompute = world.Gm.Power.TransmissionRecomputeCount;

            var log = new List<string>();
            void Rejected(Building a, Building b, PairResult expected, string message)
            {
                PairResult result = Sys.ClickPair(a, b, out string text);
                Assert.AreEqual(expected, result, a.DisplayName + " -> " + b.DisplayName);
                Assert.AreEqual(message, text, a.DisplayName + " -> " + b.DisplayName + " 알림");
                log.Add(a.DisplayName + "-" + b.DisplayName + " " + result);
            }
            Rejected(t1, t2, PairResult.RejectedSameKind, RelayRules.RejectSameKindMessage);
            Rejected(r1, r2, PairResult.RejectedSameKind, RelayRules.RejectSameKindMessage);
            Rejected(t2, extractor, PairResult.RejectedOrdinary, RelayRules.RejectOrdinaryMessage);
            Rejected(extractor, t2, PairResult.RejectedOrdinary, RelayRules.RejectOrdinaryMessage);
            Rejected(r2, pylon, PairResult.RejectedOrdinary, RelayRules.RejectOrdinaryMessage);
            Rejected(pylon, r1, PairResult.RejectedOrdinary, RelayRules.RejectOrdinaryMessage);

            Assert.AreSame(r1, t1.Partner, "거부는 기존 짝을 건드리지 않는다");
            Assert.AreSame(t1, r1.Partner);
            Assert.IsNull(t2.Partner);
            Assert.IsNull(r2.Partner);
            Assert.AreEqual(1, PairedTransmitterCount());
            Assert.AreEqual(recompute, world.Gm.Power.TransmissionRecomputeCount, "거부는 전력망을 다시 풀지 않는다");

            // 일반 건물끼리는 이 규칙의 대상이 아니다 (기존 전선 규칙)
            Assert.AreEqual(PairResult.NotRelay, Sys.ClickPair(extractor, pylon, out string none));
            Assert.AreEqual(string.Empty, none);
            // 잘못된 입력
            Assert.AreEqual(PairResult.Invalid, Sys.ClickPair(null, r1, out _));
            Assert.AreEqual(PairResult.Invalid, Sys.ClickPair(t1, t1, out _), "같은 건물");

            // 어떤 경로로든 송수신기에는 전선을 이을 수 없다 (PowerNetwork.Connect 도 거부)
            Assert.IsFalse(world.Gm.Power.Connect(t2, extractor));
            Assert.IsFalse(world.Gm.Power.Connect(extractor, r2));
            Assert.IsFalse(world.Gm.Power.Connect(t2, r2));
            Assert.AreEqual(0, world.Gm.Power.Links.Count);
            Metric.Log("짝짓기 거부 조합(바꿔 클릭하는 순서 포함): " + string.Join(", ", log) + " - 기존 짝 · 전력망 재계산 횟수 그대로, 일반 건물끼리는 NotRelay, 송수신기에는 Power.Connect 도 거부");
        }

        // ── 전선 도구 경로 ──────────────────────────────────────

        [Test]
        public void TheWireTool_PairsAndUnpairs_RefusesTheBadCombinations_AndKeepsTheOrdinaryWireRules()
        {
            world.CreateCamera();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var build = player.GetComponent<BuildController>();
            build.SelectTool(BuildTool.Wire);
            (Transmitter t, Receiver r) = PlanetPair(4);
            Transmitter t2 = world.SpawnTransmitter(world.Offset(TestWorld.Dir(120f, 20f), 100f, Vector3.right));
            Building turret = world.SpawnTurret(world.Offset(TestWorld.Dir(120f, 20f), 200f, Vector3.right));
            Building extractor = world.SpawnExtractor(world.Offset(TestWorld.Dir(120f, 20f), 230f, Vector3.right), 2);

            // 첫 클릭의 안내: 송신기를 고르면 수신기를, 수신기를 고르면 송신기를 누르라고
            build.HandleWireClick(t);
            Assert.AreSame(t, build.WireFirst);
            Assert.AreEqual("짝지을 수신기를 클릭하세요", world.Gm.ToastText);
            build.HandleWireClick(r);
            Assert.IsNull(build.WireFirst, "두 번째 클릭 뒤 선택 해제");
            Assert.AreSame(r, t.Partner, "전선 도구로 짝지어졌다");
            StringAssert.Contains("짝지었습니다", world.Gm.ToastText);
            Assert.AreEqual(0, world.Gm.Power.Links.Count, "짝짓기는 전선을 만들지 않는다");

            // 수신기부터 클릭하면 안내가 다르고, 같은 짝을 다시 누르면 해제
            build.HandleWireClick(r);
            Assert.AreEqual("짝지을 송신기를 클릭하세요", world.Gm.ToastText);
            build.HandleWireClick(t);
            Assert.AreEqual(RelayRules.UnpairedMessage, world.Gm.ToastText);
            Assert.IsNull(t.Partner);

            // 거부 조합: 알림이 뜨고 아무것도 안 바뀐다
            build.HandleWireClick(t);
            build.HandleWireClick(t2);
            Assert.AreEqual(RelayRules.RejectSameKindMessage, world.Gm.ToastText, "송신기-송신기");
            build.HandleWireClick(r);
            build.HandleWireClick(turret);
            Assert.AreEqual(RelayRules.RejectOrdinaryMessage, world.Gm.ToastText, "수신기-일반 건물");
            build.HandleWireClick(turret);
            build.HandleWireClick(t);
            Assert.AreEqual(RelayRules.RejectOrdinaryMessage, world.Gm.ToastText, "일반 건물-송신기 (순서 무관)");
            Assert.AreEqual(0, PairedTransmitterCount());
            Assert.AreEqual(0, world.Gm.Power.Links.Count);

            // 일반 건물끼리의 전선은 그대로 (연결 -> 다시 클릭하면 끊김)
            build.HandleWireClick(turret);
            build.HandleWireClick(extractor);
            Assert.AreEqual("전선을 연결했습니다", world.Gm.ToastText);
            Assert.AreEqual(1, world.Gm.Power.Links.Count);
            build.HandleWireClick(turret);
            build.HandleWireClick(extractor);
            Assert.AreEqual("전선을 끊었습니다", world.Gm.ToastText);
            Assert.AreEqual(0, world.Gm.Power.Links.Count);
            build.CloseMenu();
            Metric.Log("전선 도구 경로: 송신기->수신기 짝짓기(전선 0개) / 수신기->송신기 다시 클릭 해제 / 송신기-송신기 · 수신기-일반 건물 · 일반 건물-송신기 거부 알림, 일반 건물끼리는 연결 -> 끊기 그대로");
        }

        [Test]
        public void TheWireTool_RefusesAWireBetweenDifferentBodies_WithANotice()
        {
            world.CreateCamera();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var build = player.GetComponent<BuildController>();
            build.SelectTool(BuildTool.Wire);
            Asteroid a = world.AsteroidNamed("L2");
            world.SetSky(10.0);
            Building onPlanet = world.SpawnTurret(TestWorld.Dir(10f, 10f));
            Building onAsteroid = world.SpawnBuildingLocal(a, BuildingKind.Extractor, Vector3.up, 3);
            Vector3 twentyMetersAway = Quaternion.AngleAxis(20f / a.Radius * Mathf.Rad2Deg, Vector3.right) * Vector3.up;
            Building second = world.SpawnBuildingLocal(a, BuildingKind.Turret, twentyMetersAway);

            build.HandleWireClick(onPlanet);
            build.HandleWireClick(onAsteroid);
            Assert.AreEqual(PowerNetwork.DifferentBodyMessage, world.Gm.ToastText, "다른 천체: 거부 + 알림");
            Assert.AreEqual(0, world.Gm.Power.Links.Count);
            Assert.IsNull(build.WireFirst);
            build.HandleWireClick(onAsteroid);
            build.HandleWireClick(second);
            Assert.AreEqual("전선을 연결했습니다", world.Gm.ToastText, "같은 소행성 위 건물끼리는 이어진다");
            Assert.AreEqual(1, world.Gm.Power.Links.Count);
            build.CloseMenu();
            Metric.Log($"전선 도구의 다른 천체 거부: 행성 포탑 -> 소행성 L2 추출기 클릭 = 알림 '{PowerNetwork.DifferentBodyMessage}' (전선 0개), 같은 소행성 위 두 건물은 전선 1개");
        }

        // ── 파괴 ────────────────────────────────────────────────

        [TestCase("break", true)]
        [TestCase("break", false)]
        [TestCase("dismantle", true)]
        [TestCase("dismantle", false)]
        [TestCase("destroy", true)]
        [TestCase("destroy", false)]
        public void ThePairVanishes_WhenEitherBuildingIsDestroyedDismantledOrRemoved(string how, bool destroyTheTransmitter)
        {
            (Transmitter t, Receiver r) = PlanetPair(5);
            Transmitter t2 = world.SpawnTransmitter(world.Offset(TestWorld.Dir(150f, 20f), 100f, Vector3.right));
            Receiver r2 = world.SpawnReceiver(world.Offset(TestWorld.Dir(150f, 20f), 150f, Vector3.right));
            Sys.ClickPair(t, r, out _);
            Sys.ClickPair(t2, r2, out _);
            Assert.AreEqual(2, world.Gm.Power.TransmissionLinks.Count);
            int recompute = world.Gm.Power.TransmissionRecomputeCount;

            RelayNode victim = destroyTheTransmitter ? (RelayNode)t : r;
            RelayNode survivor = destroyTheTransmitter ? (RelayNode)r : t;
            switch (how)
            {
                case "break": victim.Break(); break;
                case "dismantle": victim.Dismantle(); break;
                default: Object.DestroyImmediate(victim.gameObject); break;
            }

            Assert.IsNull(survivor.Partner, "남은 쪽의 짝이 사라졌다");
            Assert.AreEqual(TransmissionState.NoPartner, survivor.State);
            Assert.AreEqual(1, world.Gm.Power.TransmissionLinks.Count, "연결된 쌍이 하나 줄었다 (다른 쌍은 그대로)");
            Assert.IsFalse(world.Gm.Power.IsTransmissionLinked(t, r));
            Assert.IsTrue(world.Gm.Power.IsTransmissionLinked(t2, r2));
            Assert.AreEqual(recompute + 1, world.Gm.Power.TransmissionRecomputeCount, "집합이 바뀐 한 번만 전력망을 다시 푼다");
            Assert.AreSame(r2, t2.Partner, "다른 쌍은 영향 없음");
            AssertOneToOne();

            // 남은 건물은 새 짝과 짝지을 수 있다
            Receiver r3 = world.SpawnReceiver(world.Offset(TestWorld.Dir(150f, 20f), 60f, Vector3.right));
            Transmitter t3 = world.SpawnTransmitter(world.Offset(TestWorld.Dir(150f, 20f), 40f, Vector3.right));
            if (destroyTheTransmitter) Assert.AreEqual(PairResult.Paired, Sys.ClickPair(survivor, t3, out _));
            else Assert.AreEqual(PairResult.Paired, Sys.ClickPair(survivor, r3, out _));
            Metric.Log($"짝 소멸({how}, {(destroyTheTransmitter ? "송신기" : "수신기")} 쪽): 남은 건물 짝 없음 / 연결된 쌍 2 -> 1 / 전력망 재계산 +1 / 다른 쌍 그대로 / 새 짝과 다시 짝지을 수 있음");
        }

        [Test]
        public void AMeteorImpact_DestroysTheRelay_AndItsPairWithIt()
        {
            (Transmitter t, Receiver r) = PlanetPair(6);
            Sys.ClickPair(t, r, out _);
            Assert.AreEqual(TransmissionState.Connected, t.State);
            int destroyedBefore = world.Gm.Stats.BuildingsDestroyed;
            ImpactResolver.Resolve(world.Planet, t.transform.position, 12f, 0f);   // 송신기를 덮는 충돌 (피해 반경 12m)
            Assert.IsTrue(t.IsDestroyed);
            Assert.IsFalse(r.IsDestroyed, "50m 떨어진 수신기는 무사");
            Assert.IsNull(r.Partner);
            Assert.AreEqual(TransmissionState.NoPartner, r.State);
            Assert.AreEqual(0, world.Gm.Power.TransmissionLinks.Count);
            Assert.AreEqual(destroyedBefore + 1, world.Gm.Stats.BuildingsDestroyed);
        }
    }
}
