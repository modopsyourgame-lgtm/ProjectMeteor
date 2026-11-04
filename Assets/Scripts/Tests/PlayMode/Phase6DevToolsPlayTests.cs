using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public sealed class Phase6DevToolsPlayTests
    {
        const float BinaryFrame = 1f / 256f;
        static readonly Vector3 Home = TestWorld.Dir(30, 20);
        static readonly PropertyInfo WalletProperty = typeof(GameManager).GetProperty(nameof(GameManager.Wallet));
        TestWorld world;
        GatherTestRig gatherScene;
        float oldCapture, oldScale;
        GameManager Gm => world.Gm;
        Wallet Wallet => Gm.Wallet;

        [SetUp] public void SaveClock() { oldCapture = Time.captureDeltaTime; oldScale = Time.timeScale; }
        [TearDown]
        public void Cleanup()
        {
            Time.captureDeltaTime = oldCapture; Time.timeScale = oldScale;
            gatherScene?.Dispose(); gatherScene = null;
            world?.Dispose(); world = null;
        }

        void Create(bool player = false)
        {
            world = TestWorld.Create(c => { foreach (MeteorConfig meteor in c.meteors) meteor.fallSpeed = 0; }, withPlayer: player);
            world.Planet.RotationSpeedDeg = 0;
            GameInput.Source = new FakeInput();
            Assert.IsTrue(Gm.Dev.Available);
            Assert.IsFalse(Gm.Dev.FlightEnabled); Assert.IsFalse(Gm.Dev.InfiniteResourcesEnabled);
        }

        [Test]
        public void SessionFlags_DefaultOff_ConfigOffAndPermanentAutomationLockPreventCheats()
        {
            Create(true);
            Assert.IsTrue(Gm.Dev.TrySetFlight(true)); Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(true));
            Assert.IsTrue(Gm.Dev.FlightEnabled); Assert.IsTrue(Gm.Dev.InfiniteResourcesEnabled);
            world.Config.devTools.enabled = false;
            Assert.IsFalse(Gm.Dev.Available); Assert.IsFalse(Gm.Dev.FlightEnabled); Assert.IsFalse(Gm.Dev.InfiniteResourcesEnabled);
            Assert.IsFalse(Gm.Dev.TrySetFlight(true)); Assert.IsFalse(Gm.Dev.TrySetInfiniteResources(true));
            world.Config.devTools.enabled = true;
            Gm.Dev.LockForAutomation();
            Assert.IsFalse(Gm.Dev.Available); Assert.IsFalse(Gm.Dev.FlightEnabled); Assert.IsFalse(Gm.Dev.InfiniteResourcesEnabled);
            var input = new FakeInput { FlightTogglePressed = true, InfiniteResourcesTogglePressed = true };
            GameInput.Source = input; Gm.Dev.ToggleInput();
            Assert.IsFalse(Gm.Dev.TrySetFlight(true)); Assert.IsFalse(Gm.Dev.TrySetInfiniteResources(true));
            Assert.IsFalse(Gm.Dev.FlightEnabled); Assert.IsFalse(Gm.Dev.InfiniteResourcesEnabled);
            input.FlightTogglePressed = input.InfiniteResourcesTogglePressed = false;
            world.UseMultiplier(8); Gm.Sim.BeginFrame(); double before = Gm.PlayTime;
            Gm.Sim.RunFrame(BinaryFrame);
            Assert.AreEqual(before + 8 * (double)BinaryFrame, Gm.PlayTime, 1e-8, "automation lock preserves developer time acceleration");
            world.Dispose(); world = null;
            Create(true);
            Assert.IsTrue(Gm.Dev.Available); Assert.IsFalse(Gm.Dev.FlightEnabled); Assert.IsFalse(Gm.Dev.InfiniteResourcesEnabled);
        }

        public static IEnumerable<BuildingKind> PaidKinds()
        {
            foreach (BuildingKind kind in Enum.GetValues(typeof(BuildingKind)))
                if (kind != BuildingKind.Headquarters) yield return kind;
        }

        [TestCaseSource(nameof(PaidKinds))]
        public void EveryPaidBuilding_UsesTheRealFreePaymentPath_AndRestoresTheOrdinaryFundsGate(BuildingKind kind)
        {
            Create(); world.Drain();
            ResourceCost price = Gm.Buildings.CostOf(kind);
            Assert.Greater(price.Total, 0);
            Assert.AreEqual(PlaceResult.NotEnoughResources, At(Home, kind).Result);
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(true));
            int events = 0; Wallet.Changed += _ => events++;
            Placement allowed = At(Home, kind);
            Assert.AreEqual(PlaceResult.Ok, allowed.Result);
            Building built = Gm.Buildings.Place(kind, allowed, out ResourceCost paid);
            Assert.IsNotNull(built); Assert.AreEqual(kind, built.Kind);
            Assert.AreEqual(ResourceCost.Zero, paid); Assert.AreEqual(ResourceCost.Zero, Wallet.Balance);
            Assert.AreEqual(0, events); Assert.AreEqual(price, Gm.Buildings.CostOf(kind), "bypass does not rewrite configured prices");
            Assert.AreEqual(PlaceResult.TooClose, At(Home, kind).Result, "placement geometry is still enforced");
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(false));
            Assert.AreEqual(PlaceResult.NotEnoughResources, At(world.Offset(Home, 500, Vector3.forward), kind).Result);
            Assert.AreEqual(0, events);
        }

        Placement At(Vector3 direction, BuildingKind kind) => Gm.Buildings.EvaluateAt(world.SurfacePoint(direction), Vector3.forward, null, kind);

        [Test]
        public void UpgradeAndRepair_AreFreeOnlyWhileEnabled_AndKeepTheirLevelAndHealthRules()
        {
            Create(); world.Drain();
            Extractor extractor = world.SpawnExtractor(Home);
            Assert.IsFalse(Gm.Buildings.TryUpgrade(extractor, out _));
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(true));
            int events = 0; Wallet.Changed += _ => events++;
            Assert.IsTrue(Gm.Buildings.TryUpgrade(extractor, out _)); Assert.AreEqual(2, extractor.Level);
            // 7차 2단계: 무료 업그레이드는 낸 것이 없으므로 환불 기준에 쌓이지 않는다 (예전 기대값은 명목 비용 131W/260O - 6차 검사 M2). 정상 지불 쪽은 Phase7PaidRefundPlayTests.
            Assert.AreEqual(ResourceCost.Zero, extractor.UpgradeSpent, "a free upgrade paid nothing, so it adds no refund basis");
            extractor.TakeHit(20); Assert.IsTrue(extractor.IsDamaged);
            Assert.IsTrue(Gm.Buildings.TryRepair(extractor, out _)); Assert.AreEqual(extractor.MaxHitPoints, extractor.HitPoints);
            Assert.AreEqual(ResourceCost.Zero, Wallet.Balance); Assert.AreEqual(0, events);
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(false));
            Assert.IsFalse(Gm.Buildings.TryUpgrade(extractor, out _)); Assert.AreEqual(2, extractor.Level);
            extractor.TakeHit(20); float damaged = extractor.HitPoints;
            Assert.IsFalse(Gm.Buildings.TryRepair(extractor, out _)); Assert.AreEqual(damaged, extractor.HitPoints);
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(true));
            Assert.IsTrue(Gm.Buildings.TryUpgrade(extractor, out _)); Assert.AreEqual(3, extractor.Level);
            Assert.IsFalse(Gm.Buildings.TryUpgrade(extractor, out _), "the maximum level is not bypassed");
            extractor.Break();
            Assert.IsFalse(Gm.Buildings.TryRepair(extractor, out _), "a destroyed building is not repaired by the payment cheat");
            Assert.AreEqual(ResourceCost.Zero, Wallet.Balance); Assert.AreEqual(0, events);
        }

        [Test]
        public void WireAndAutomaticPole_UseFreeChecksAndPayments_ButStillEnforceLengthAndPorts()
        {
            Create(); world.Drain();
            Building first = world.SpawnTurret(Home);
            Building second = world.SpawnTurret(world.Offset(Home, 60, Vector3.forward));
            Assert.AreEqual(WireCheck.Funds, Gm.Wiring.Check(first, second, out _, out _));
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(true));
            int events = 0; Wallet.Changed += _ => events++;
            Assert.IsTrue(Gm.Wiring.TryConnect(first, second, out WireCheck result), result.ToString());
            // 7차 2단계: 무료로 이은 전선은 낸 것이 없으므로 환불액 0이다 (예전 기대값은 명목 33 - 6차 검사 M2). 정상 지불 쪽은 Phase7PaidRefundPlayTests.
            Assert.AreEqual(0, Gm.Power.LinkBetween(first, second).Cost, "a wire built for free carries no refund");
            Assert.AreEqual(ResourceCost.Zero, Wallet.Balance); Assert.AreEqual(0, events);
            Assert.AreEqual(WireCheck.Duplicate, Gm.Wiring.Check(first, second, out _, out _));
            Building third = world.SpawnTurret(world.Offset(Home, 30, Vector3.right));
            Assert.AreEqual(WireCheck.CapacityA, Gm.Wiring.Check(first, third, out _, out _));
            Building far = world.SpawnTurret(world.Offset(Home, 500, Vector3.right));
            Assert.AreEqual(WireCheck.TooLong, Gm.Wiring.Check(third, far, out _, out _));
            Building poleSource = world.SpawnTurret(world.Ring(Home, 300, 180));
            Vector3 poleDirection = world.Offset((poleSource.transform.position - world.Planet.Center).normalized, 40, Vector3.forward);
            Placement spot = At(poleDirection, BuildingKind.WirePoleMk1);
            Assert.AreEqual(WireCheck.Ok, Gm.Wiring.CheckNewPole(poleSource, spot, out _, out _, out ResourceCost total));
            Assert.Greater(total.Wood, 163); Assert.AreEqual(54, total.Ore);
            Assert.IsTrue(Gm.Wiring.TryConnectNewPole(poleSource, spot, out _, out Building pole)); Assert.IsNotNull(pole);
            Assert.AreEqual(ResourceCost.Zero, Wallet.Balance); Assert.AreEqual(0, events);
            Gm.Dev.TrySetInfiniteResources(false);
            Building offA = world.SpawnTurret(world.Ring(Home, 700, 90));
            Building offB = world.SpawnTurret(world.Offset((offA.transform.position - world.Planet.Center).normalized, 40, Vector3.forward));
            Assert.AreEqual(WireCheck.Funds, Gm.Wiring.Check(offA, offB, out _, out _));
        }

        [Test]
        public void ShipConstruction_AndNuclearWarheadChecks_UseTheSameToggleAndRestoreNormalPayment()
        {
            Create(true); world.Drain();
            LaunchPad pad = world.SpawnLaunchPad(Home);
            Assert.IsTrue(Gm.Ships.UseShipyard(pad, Gm.Player)); Assert.IsFalse(Gm.Ships.Exists);
            Gm.Dev.TrySetInfiniteResources(true);
            int events = 0; Wallet.Changed += _ => events++;
            Assert.IsTrue(Gm.Ships.UseShipyard(pad, Gm.Player)); Assert.IsTrue(Gm.Ships.Exists);
            Assert.AreEqual(1, Gm.Ships.BuildCount); Assert.AreEqual(ResourceCost.Zero, Wallet.Balance);
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(false));
            Assert.IsFalse(Wallet.CanAfford(Gm.Ships.BuildCost)); Assert.AreEqual(0, events);

            // A completed ship remains owned by its system. Use a new world to exercise
            // the construction payment path again rather than destroying its tracked ship.
            world.Dispose(); world = null;
            Create(true); world.Drain();
            pad = world.SpawnLaunchPad(Home);
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(true));
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(false));
            events = 0; Wallet.Changed += _ => events++;
            Assert.IsTrue(Gm.Ships.UseShipyard(pad, Gm.Player)); Assert.IsFalse(Gm.Ships.Exists);
            Assert.AreEqual(0, Gm.Ships.BuildCount); Assert.AreEqual(ResourceCost.Zero, Wallet.Balance); Assert.AreEqual(0, events);
            var silo = (NukeSilo)world.SpawnBuilding(BuildingKind.NukeSilo, Vector3.up);
            Extractor source = world.SpawnExtractor(world.Offset(Vector3.up, 25, Vector3.right), 2);
            Assert.IsTrue(Gm.Power.Connect(source, silo)); silo.EnsureRound();
            for (int i = 0; i < 3; i++) world.SpawnMeteor(MeteorSize.Small, silo.LaunchSocket.position + Vector3.up * 300 + Vector3.right * ((i - 1) * 20));
            Assert.IsFalse(silo.TryOrderStrike(world.Planet, Vector3.forward, out _)); Assert.AreEqual(NukeState.Idle, silo.State);
            Gm.Dev.TrySetInfiniteResources(true);
            Assert.IsTrue(silo.TryOrderStrike(world.Planet, Vector3.forward, out _)); Assert.AreEqual(NukeState.Warning, silo.State);
            Gm.Dev.TrySetInfiniteResources(false);
            silo.Tick(world.Config.nuke.warningSeconds);
            Assert.AreEqual(0, silo.LaunchCount); Assert.AreEqual(NukeState.Idle, silo.State, "turning F6 off also restores the launch-time ore check");
            Gm.Dev.TrySetInfiniteResources(true);
            Assert.IsTrue(silo.TryOrderStrike(world.Planet, Vector3.forward, out _)); Assert.AreEqual(NukeState.Warning, silo.State);
            silo.Tick(world.Config.nuke.warningSeconds); Assert.AreEqual(1, silo.LaunchCount);
            Assert.AreEqual(ResourceCost.Zero, Wallet.Balance); Assert.AreEqual(0, events);
        }

        [Test]
        public void DeathLoss_StillConsumesTwentyPercentOfEachActualBalance_WhileFreePaymentsRemainEnabled()
        {
            Create(true); world.SetFunds(101, 209); Gm.Dev.TrySetInfiniteResources(true);
            int events = 0; Wallet.Changed += _ => events++;
            Gm.PlayerHealth.TakeHit(Gm.PlayerHealth.MaxHitPoints);
            Assert.IsTrue(Gm.PlayerHealth.IsDead); Assert.AreEqual(1, Gm.Stats.PlayerDeaths);
            Assert.AreEqual(new ResourceCost(81, 168), Wallet.Balance);
            Assert.AreEqual(1, events); Assert.IsTrue(Gm.Dev.InfiniteResourcesEnabled);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AConnectionThatFailsAfterItsCheck_RollsBackOnlyWhatTheAttemptActuallyPaid(bool free)
        {
            Create();
            Building a = world.SpawnTurret(Home), b = world.SpawnTurret(world.Offset(Home, 60, Vector3.forward));
            Gm.Dev.TrySetInfiniteResources(free);
            int calls = 0; bool injected = false;
            var faultWallet = new Wallet(new ResourceCost(185, 23), () =>
            {
                if (++calls == 2) injected = Gm.Power.Connect(a, b);
                return Gm.Dev.InfiniteResourcesEnabled;
            });
            WalletProperty.SetValue(Gm, faultWallet);
            int events = 0; faultWallet.Changed += _ => events++;
            Assert.IsFalse(Gm.Wiring.TryConnect(a, b, out WireCheck result));
            Assert.AreEqual(WireCheck.Self, result); Assert.IsTrue(injected); Assert.AreEqual(2, calls);
            Assert.AreEqual(new ResourceCost(185, 23), faultWallet.Balance);
            Assert.AreEqual(free ? 0 : 2, events, "an unpaid failed connection cannot mint a nominal wire refund");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AnAutomaticPoleThatCannotConnect_RollsBackItsActualPolePaymentWithoutMintingResources(bool free)
        {
            Create(); Building first = world.SpawnTurret(Home);
            Placement spot = At(world.Offset(Home, 40, Vector3.forward), BuildingKind.WirePoleMk1);
            Gm.Dev.TrySetInfiniteResources(free);
            int calls = 0;
            var faultWallet = new Wallet(new ResourceCost(217, 209), () =>
            {
                if (++calls == 2) world.Config.wire.maxLength = 1;
                return Gm.Dev.InfiniteResourcesEnabled;
            });
            WalletProperty.SetValue(Gm, faultWallet);
            int events = 0; faultWallet.Changed += _ => events++;
            int count = Building.All.Count;
            Assert.IsFalse(Gm.Wiring.TryConnectNewPole(first, spot, out WireCheck result, out Building pole));
            Assert.AreEqual(WireCheck.TooLong, result); Assert.IsNull(pole); Assert.AreEqual(2, calls);
            Assert.AreEqual(count, Building.All.Count); Assert.AreEqual(0, Gm.Power.Links.Count);
            Assert.AreEqual(new ResourceCost(217, 209), faultWallet.Balance);
            Assert.AreEqual(free ? 0 : 2, events);
        }

        [Test]
        public void FrameGameSecondsAndGameplayDelta_UseTheActualCap_AndNeverReuseThePreviousFrameAfterPause()
        {
            world = TestWorld.Create(c => c.devTools.maxStepsPerFrame = 4);
            world.UseMultiplier(64); Gm.Sim.BeginFrame(); Gm.Sim.RunFrame(1f / 60f);
            Assert.AreEqual(4, Gm.Sim.LastStepCount);
            Assert.AreEqual(4f / 60f, Gm.Sim.FrameGameSeconds, 1e-7);
            Assert.AreEqual(4f / 60f, DevTools.GameplayDeltaTime(1f / 60f), 1e-7);
            Assert.Less(DevTools.GameplayDeltaTime(1f / 60f), 64f / 60f);
            Gm.Sim.BeginFrame(); Assert.AreEqual(0, Gm.Sim.FrameGameSeconds);
            Gm.Sim.RunFrame(1f / 60f); Gm.Sim.RunFrame(0);
            Assert.AreEqual(0, Gm.Sim.FrameGameSeconds); Assert.AreEqual(0, DevTools.GameplayDeltaTime(0));
            Gm.Sim.RunFrame(1f / 60f); Gm.Sim.RunFrame(float.NaN);
            Assert.AreEqual(0, Gm.Sim.FrameGameSeconds);
            world.Config.devTools.enabled = false; Gm.Sim.BeginFrame();
            Assert.AreEqual(.125f, DevTools.GameplayDeltaTime(.125f), "the non-driving legacy path consumes its caller's real frame time");
        }

        [UnityTest]
        public IEnumerator ActualGatherUpdate_AtOneEightAndSixtyFour_CompletesAtTheSameOneGameSecondBoundary()
        {
            Time.captureDeltaTime = BinaryFrame; Time.timeScale = 1;
            foreach (int multiplier in new[] { 1, 8, 64 })
            {
                gatherScene = new GatherTestRig(ResourceKind.Ore);
                gatherScene.World.UseMultiplier(multiplier, multiplier > 1);
                yield return null;
                gatherScene.Gather.enabled = true;
                gatherScene.StartHold();
                double started = gatherScene.Gm.PlayTime;
                ResourceCost balance = gatherScene.Gm.Wallet.Balance;
                int frames = 256 / multiplier;
                for (int i = 1; i < frames; i++) yield return null;
                Assert.AreEqual(balance, gatherScene.Gm.Wallet.Balance);
                Assert.AreEqual(1f - multiplier * BinaryFrame, gatherScene.Gather.Progress, 1e-6);
                yield return null;
                Assert.AreEqual(balance + new ResourceCost(0, 10), gatherScene.Gm.Wallet.Balance);
                Assert.AreEqual(1, gatherScene.Gm.PlayTime - started, 1e-6);
                Assert.AreEqual(10, gatherScene.Gm.Stats.ResourcesCollected);
                Metric.Log("Gameplay gather x" + multiplier + ": " + frames + " actual frames, gameSeconds=" + (gatherScene.Gm.PlayTime - started) + ", ore10 once");
                gatherScene.Input.FireHeld = false; gatherScene.Dispose(); gatherScene = null;
            }
        }

        [UnityTest]
        public IEnumerator ActualDemolitionUpdate_AtOneEightAndSixtyFour_CompletesAtTheSameOneGameSecondBoundary()
        {
            Time.captureDeltaTime = BinaryFrame; Time.timeScale = 1;
            foreach (int multiplier in new[] { 1, 8, 64 })
            {
                PlayerInteractor interactor = DemolitionFixture(out FakeInput input, out Turret turret);
                world.UseMultiplier(multiplier, multiplier > 1);
                yield return null; yield return null;
                Assert.AreSame(turret, interactor.AimedBuilding);
                input.DemolishHeld = true;
                Assert.IsFalse(interactor.StepDemolish(0, true, true, turret));
                ResourceCost balance = Wallet.Balance;
                double started = Gm.PlayTime;
                int frames = 256 / multiplier;
                for (int i = 1; i < frames; i++) yield return null;
                Assert.IsFalse(turret.IsDestroyed);
                Assert.AreEqual(1f - multiplier * BinaryFrame, interactor.DemolishProgress, 1e-6);
                yield return null;
                Assert.IsTrue(turret.IsDestroyed); Assert.AreEqual(1, Gm.Stats.BuildingsDemolished);
                Assert.AreEqual(0, Gm.Stats.BuildingsDestroyed);
                Assert.AreEqual(balance + new ResourceCost(217, 651), Wallet.Balance);
                Assert.AreEqual(1, Gm.PlayTime - started, 1e-6);
                Metric.Log("Gameplay demolition x" + multiplier + ": " + frames + " actual frames, gameSeconds=" + (Gm.PlayTime - started) + ", refund217W651O once");
                input.DemolishHeld = false; world.Dispose(); world = null;
            }
        }

        PlayerInteractor DemolitionFixture(out FakeInput input, out Turret turret)
        {
            Create(true); Camera camera = world.CreateCamera();
            Gm.Player.EnterBody(world.Planet, Vector3.up, 0, Vector3.forward);
            Gm.Player.enabled = false;
            var rig = Gm.Player.GetComponent<PlayerCameraRig>(); rig.enabled = false; rig.Place(1);
            turret = world.SpawnTurret(world.Offset(Vector3.up, 8, Vector3.forward));
            camera.transform.rotation = Quaternion.LookRotation(turret.HitPosition - camera.transform.position, Gm.Player.Up);
            input = new FakeInput(); GameInput.Source = input;
            return Gm.Player.GetComponent<PlayerInteractor>();
        }

        [UnityTest]
        public IEnumerator PausedActualFrames_PreserveBothGatherAndDemolitionProgress_AtSixtyFour()
        {
            Time.captureDeltaTime = BinaryFrame;
            gatherScene = new GatherTestRig(ResourceKind.Ore); gatherScene.World.UseMultiplier(64);
            gatherScene.StartHold(); gatherScene.Gather.Step(.25f); gatherScene.Gather.enabled = true;
            ResourceCost before = gatherScene.Gm.Wallet.Balance;
            Time.timeScale = 0;
            for (int i = 0; i < 3; i++) yield return null;
            Assert.AreEqual(.25f, gatherScene.Gather.Progress, 1e-6); Assert.AreEqual(before, gatherScene.Gm.Wallet.Balance);
            Assert.AreEqual(0, gatherScene.Gm.Sim.FrameGameSeconds);
            gatherScene.Input.FireHeld = false; gatherScene.Dispose(); gatherScene = null;
            PlayerInteractor interactor = DemolitionFixture(out FakeInput input, out Turret turret);
            world.UseMultiplier(64); input.DemolishHeld = true;
            interactor.StepDemolish(0, true, true, turret); interactor.StepDemolish(.25f, true, true, turret);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.AreEqual(.25f, interactor.DemolishProgress, 1e-6); Assert.IsFalse(turret.IsDestroyed);
            Assert.AreEqual(0, Gm.Sim.FrameGameSeconds); Assert.AreEqual(0, Gm.Stats.BuildingsDemolished);
        }
    }
}
