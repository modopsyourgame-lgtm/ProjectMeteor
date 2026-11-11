using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>Actual Game startup and input-only player actions; no funded or staged combat world.</summary>
    public sealed class Phase5GameFlowPlayTests
    {
        const float FrameSeconds = 1f / 60f;
        GameManager gm;
        PlayerController player;
        PlayerCameraRig rig;
        BuildController build;
        GatheringController gathering;
        PlayerInteractor interactor;
        FakeInput input;
        Phase6HarvestBot strategy;
        Phase6DifficultyTelemetry combatObserver;
        string combatDirectory;
        bool waitingDefense, minimalPolicy, policyReady, naturalEndRecorded;
        string policyPrefix;
        IInputSource previousInput;
        int previousVsync, previousFps;
        float previousCapture;
        bool settingsSaved;
        Vector3 home, homeForward, homeRight, startingPosition;
        ResourceCost initial, previousBalance, deathLoss;
        int lastPaidDeath;
        int creditWood, creditOre, debitWood, debitOre, nextMinute = 5;
        int repairs, pickupPresses, walkedFrames;
        int wireWoodPaid;   // 9차 7단계: 지금까지 지불한 전선 나무 누계 - 건물이 부서져 전선이 사라지면 '현재 전선 합' 과 달라지므로 지갑 원장은 이 누계를 쓴다
        double walkedMeters, minimumWalkMeters;
        readonly List<Building> placed = new List<Building>();
        readonly StringBuilder rows = new StringBuilder();
        [SetUp]
        public void ResetFixture()
        {
            gm = null; player = null; rig = null; build = null; gathering = null; interactor = null;
            input = null; strategy = null; combatObserver = null; combatDirectory = null;
            waitingDefense = minimalPolicy = policyReady = naturalEndRecorded = settingsSaved = false;
            policyPrefix = "p6s6_basic_defense"; previousInput = null;
            previousVsync = previousFps = 0; previousCapture = 0;
            home = homeForward = homeRight = startingPosition = Vector3.zero;
            initial = previousBalance = ResourceCost.Zero;
            creditWood = creditOre = debitWood = debitOre = repairs = pickupPresses = walkedFrames = wireWoodPaid = 0;
            deathLoss = ResourceCost.Zero; lastPaidDeath = 0;
            nextMinute = 5; walkedMeters = minimumWalkMeters = 0;
            placed.Clear(); rows.Clear();
        }
        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            try
            {
                strategy?.Dispose(); strategy = null;
                if (gm != null)
                {
                    gm.Wallet.Changed -= OnWalletChanged;
                    if (rows.Length > 0) SaveRows();
                    if (combatObserver != null && combatDirectory != null)
                        combatObserver.Save(combatDirectory, policyPrefix);
                }
            }
            finally
            {
                combatObserver?.Dispose(); combatObserver = null;
                if (settingsSaved)
                {
                    GameInput.Source = previousInput;
                    QualitySettings.vSyncCount = previousVsync;
                    Application.targetFrameRate = previousFps;
                    Time.captureDeltaTime = previousCapture;
                }
            }
            yield return GameSceneDecor.UnloadGameScene();
        }

        // Harness waiting limit, not a game-performance requirement. Paid gathering now costs 10.85x.
        [UnityTest, Timeout(900000)]
        public IEnumerator DefaultStart_InputGatherBuildWireDefend_ThirtyGameMinutes_NoFunds([ValueSource(typeof(GameSceneDecor), nameof(GameSceneDecor.Seeds))] int seed)
        {
#if UNITY_EDITOR
            yield return SetupPolicy(false, seed);

            yield return HarvestOne(ResourceKind.Wood);
            yield return HarvestOne(ResourceKind.Ore);
            Assert.AreEqual(new ResourceCost(270, 444), gm.Wallet.Balance);
            Assert.AreEqual(30, gm.Stats.ResourcesCollected);
            yield return WalkTo(startingPosition, .35f);
            Assert.Greater(minimumWalkMeters, 0);
            Assert.GreaterOrEqual(walkedMeters, minimumWalkMeters - .75,
                "actual walked path covers the observed outbound distance twice, allowing only the declared .35+.4m home stopping bound");

            // Paid expansion is sequential: each new defense is connected before the next mining trip.
            // The starter only buys T1 plus short wires; all later costs come from observed real input harvests.
            yield return OpenBuild();
            yield return PlaceWithInput(BuildingKind.Extractor, 1, -14, 18);
            yield return SelectWire(); yield return ConnectWithInput(gm.Headquarters, placed[0]);
            yield return CloseBuild();
            yield return FundAndPlaceWithActualHarvest(BuildingKind.Turret, 2, 0, 25, gm.Headquarters);
            yield return FundAndPlaceWithActualHarvest(BuildingKind.Turret, 2, 14, 18, gm.Headquarters);
            // 9차 7단계: 적이 강해지면 건설 도중에도 건물이 부서질 수 있다. 부서진 건물은 Stats.BuildingsDestroyed 로 세므로 '지은 건물 = 살아 있는 건물 + 부서진 건물' 을 정확히 단언하고,
            // 아무것도 안 부서졌을 때는 8차까지와 같은 정확한 값(전선 수 · 전력)을 그대로 단언한다. 지갑 원장은 '지금 남은 전선' 이 아니라 지금까지 지불한 전선 누계를 쓴다
            // (건물이 부서지면 붙은 전선 값이 환불로 들어와 creditWood 에 잡히기 때문이다 - 부서지지 않았으면 두 값이 같아 8차와 같은 단언이다).
            int lostNow = gm.Stats.BuildingsDestroyed;
            Assert.AreEqual(4 - lostNow, Building.All.Count, "every placed building is either alive or counted as destroyed");
            if (lostNow == 0) Assert.AreEqual(3, gm.Power.Links.Count);
            Assert.AreEqual(new ResourceCost(651, 1736), gm.Buildings.CostOf(BuildingKind.Extractor) + gm.Buildings.CostOf(BuildingKind.Turret) + gm.Buildings.CostOf(BuildingKind.Turret));
            Assert.AreEqual(new ResourceCost(initial.Wood + creditWood - 651 - wireWoodPaid, initial.Ore + creditOre - 1736) - deathLoss, gm.Wallet.Balance,
                "new price ledger includes every real harvest and each actual paid anchor");
            if (lostNow == 0)
            {
                for (int i = 1; i < placed.Count; i++) Assert.AreEqual(1, placed[i].PowerSatisfaction, 1e-6);
                Assert.AreEqual(50, gm.Headquarters.Grid.Production, .001); Assert.AreEqual(24, gm.Headquarters.Grid.Consumption, .001);
            }
            else Metric.Log("[P7DIFFICULTY] note=buildingLostBeforeTheSecondTurretWasDone lost=" + lostNow + " t=" + F(gm.PlayTime));
            Assert.AreEqual(0, player.GetComponent<PistolWeapon>().ShotsFired, "all construction clicks were consumed by the build tool");
            Metric.Log("[P5S8FLOW] base ready t=" + F(gm.PlayTime) + " wallet=" + gm.Wallet.Balance + " paid=" + debitWood + "W/" + debitOre + "O; production50 consumption24");
            yield return ExpandWithEarnedResources();
            policyReady = true;
            yield return AimAt(() => gm.Headquarters.HitPosition);

            yield return strategy.UseMultiplier(64, 1f / 128); Assert.IsNull(strategy.Failure);
            Assert.IsNull(strategy.Failure, strategy.OutputDirectory);
            strategy.LogAction("paid_build_strategy_completed", "all_five_paid_buildings_and_wires_complete;new_cost_budget_in_step5_contract;remaining_time_uses_original_flow_ledger");
            strategy.Save(); strategy.Dispose(); strategy = null;
            waitingDefense = true;
            Assert.AreEqual(64, gm.Sim.Multiplier);
            for (int frame = 0; gm.PlayTime < 1800 - .0001 && frame < 2000; frame++)
            {
                Assert.AreEqual(GameState.Playing, gm.State, "early game-over is a failed 30-minute flow, not a passing shortened run");
                // Predetermined maintenance: stand at the original HQ exit, press E every two rendered frames,
                // and press R only when the actually aimed HQ is damaged. No direct repairs or collection.
                if (gm.PlayerControlActive)
                {
                    SetLook(gm.Headquarters.HitPosition);
                    input.InteractPressed = (frame & 1) == 0;
                    if (input.InteractPressed) pickupPresses++;
                    input.RepairPressed = (frame & 1) == 0 && interactor.AimedBuilding == gm.Headquarters && gm.Headquarters.IsDamaged;
                    if (input.RepairPressed) repairs++;
                }
                else { input.Look = Vector2.zero; input.InteractPressed = input.RepairPressed = false; }
                // Two rendered frames' worth per capture, still 128 unchanged <=1/60 simulation substeps.
                // This reduces rendering overhead without changing the 30-minute game duration or substep criteria.
                Time.captureDeltaTime = Phase6HarvestBot.CaptureWithinBoundary(2 * FrameSeconds, 1800 - gm.PlayTime, gm.Sim.Multiplier);
                yield return Tick();
                Assert.LessOrEqual(gm.Sim.LastStepSeconds, FrameSeconds + 1e-7f);
                Assert.AreEqual(64, gm.Sim.EffectiveMultiplier, .0001, "the accelerated capture must not drop simulation time");
            }
            input.Look = Vector2.zero; input.InteractPressed = input.RepairPressed = false;
            Assert.AreEqual(GameState.Playing, gm.State);
            Assert.That(gm.PlayTime, Is.InRange(1800 - .001, 1800 + .002));
            Assert.AreEqual(35, nextMinute, "all seven 0..30 minute rows captured");
            Assert.Greater(gm.Stats.NativeEnemiesSpawned, 0);
            double invasionElapsed = gm.Invasions.ElapsedSeconds;
            Assert.IsFalse(double.IsNaN(invasionElapsed) || double.IsInfinity(invasionElapsed));
            int expectedAttempts = 0;
            for (int ordinal = 0; 600d + 120d * ordinal <= invasionElapsed; ordinal++) expectedAttempts++;
            Assert.AreEqual(expectedAttempts, gm.Stats.InvasionAttempts, "only actual elapsed 600+120n deadlines are due at the unchanged 1800s boundary");
            Assert.AreEqual(expectedAttempts, gm.Invasions.AttemptCount);
            Metric.Log("[P6S6INVASION] elapsed=" + invasionElapsed.ToString("R", CultureInfo.InvariantCulture)
                + ";expected=" + expectedAttempts + ";next=" + gm.Invasions.NextAttemptSeconds.ToString("R", CultureInfo.InvariantCulture));
            Metric.Log("[P7DIFFICULTY] method=DefaultDefense seed=" + seed + " endedAt=" + F(gm.PlayTime) + " state=" + gm.State + " reason=" + gm.EndReason
                + " firstNativeHq50=" + F(combatObserver.FirstNativeHq50Seconds) + " buildingDamage=" + F(gm.Stats.BuildingDamageTaken) + " hqHp=" + F(gm.Headquarters.HitPoints)
                + " stalledWindows=" + combatObserver.StalledWindows + DifficultyTail());
            // 11차 1단계: 판마다 판정(30분 생존 + 30분 동안의 최저 본부 체력 20~95%)을 기록한다. 중앙값 · 개수 조건은 15판 모음이 필요해 Tools/difficulty/judge.py 가 본다.
            bool targetOk = DifficultyTargets.BasicGame(gm.State, gm.PlayTime, combatObserver.MinHeadquartersRatio, out string targetWhy);
            Metric.Log("[P11TARGET] method=DefaultDefense seed=" + seed + " pass=" + targetOk + " why=" + targetWhy);
            Assert.IsTrue(gm.Headquarters.IsAlive); Assert.IsTrue(gm.Waves.Running);
            Assert.Greater(gm.Stats.BuildingDamageTaken, 0, "the basic defense survives real cumulative building damage");
            Assert.IsFalse(double.IsNaN(combatObserver.FirstNativeHq50Seconds));
            Assert.That(combatObserver.FirstNativeHq50Seconds, Is.InRange(180d, 300d), "actual first native HQ50 arrival, not a geometric estimate");
            LogCombatOutcome();
            CheckLedger();
            SaveRows();
            Metric.Log("[P5S8FLOW] completed input-only30min; Epresses=" + pickupPresses + " Rpresses=" + repairs
                + "; no default balance changed, meteor seed remained0, natural invasion outcomes retained");
            Assert.IsTrue(targetOk, "11차 판정(기본 방어: 30분 생존 · 최저 본부 체력 20~95%): " + targetWhy);
#else
            yield break;
#endif
        }

        // Observation policy: a natural GameOver is retained, while bot/input/navigation failures still fail.
        [UnityTest, Timeout(900000)]
        public IEnumerator MinimalDefense_ActualT1OneTurretAndWires_ThenHarvestOnlyUntilThirtyMinutesOrGameOver([ValueSource(typeof(GameSceneDecor), nameof(GameSceneDecor.Seeds))] int seed)
        {
#if UNITY_EDITOR
            yield return SetupPolicy(true, seed);
            yield return BuildMinimalDefense();
            strategy.LogAction("minimal_policy_harvest_only", "setup_complete=" + policyReady
                + ";placed=" + placed.Count + ";no_repairs_or_additional_defense;natural_gameover_is_observed");
            yield return strategy.Run();
            AssertBotFailureIsOnlyNaturalEnd();
            if (gm.State == GameState.Playing)
            {
                Assert.That(gm.PlayTime, Is.InRange(1800 - .001, 1800 + .002));
                Assert.AreEqual(35, nextMinute, "the full run retains every 0..30 minute flow row");
            }
            else if (!naturalEndRecorded) { naturalEndRecorded = true; Record(-1); }
            Metric.Log("[P7DIFFICULTY] method=OneTurret seed=" + seed + " endedAt=" + F(gm.PlayTime) + " state=" + gm.State + " reason=" + gm.EndReason
                + " firstNativeHq50=" + F(combatObserver.FirstNativeHq50Seconds) + " buildingDamage=" + F(gm.Stats.BuildingDamageTaken) + " hqHp=" + F(gm.Headquarters != null ? gm.Headquarters.HitPoints : 0)
                + " stalledWindows=" + combatObserver.StalledWindows + DifficultyTail());
            // 9차 7단계: 새 난이도 목표(포탑 1기는 본부가 1200~1680초에 무너진다)와 견준 판정을 기록한다 - 기록인 이유는 기본 방어 쪽 주석과 같다.
            bool targetOk = DifficultyTargets.OneTurretGame(gm.State, gm.EndReason, gm.PlayTime, out bool targetSurvived, out string targetWhy);
            Metric.Log("[P11TARGET] method=OneTurret seed=" + seed + " pass=" + targetOk + " survived=" + targetSurvived + " why=" + targetWhy);
            Assert.AreEqual(0, repairs, "this policy never presses R");
            Assert.AreEqual(0, pickupPresses, "only actual resource harvesting follows construction");
            Assert.LessOrEqual(placed.Count, 2, "no defense is added after the one T1 and one turret");
            Assert.AreEqual(0, player.GetComponent<PistolWeapon>().ShotsFired, "build/harvest clicks never become pistol shots");
            CheckLedger(); LogCombatOutcome(); strategy.Save(); SaveRows();
            Metric.Log("[P6S6MINIMAL] ended t=" + F(gm.PlayTime) + " state=" + gm.State + " reason=" + gm.EndReason
                + ";setup_complete=" + policyReady + "; policy=T1+Turret1+wires_then_harvest; no survival outcome forced");
            Assert.IsTrue(policyReady, "natural ending data is retained, but this policy completes only after the actual T1, turret and two wires are built");
            Assert.IsTrue(targetOk, "11차 판정(포탑 1기: 본부 파괴 16~32분, 또는 30분 생존): " + targetWhy);
#else
            Assert.Fail("Actual Game policy requires the Editor runner."); yield break;
#endif
        }

        // 9차 7단계: 난이도 줄(P7DIFFICULTY)에 붙이는 공통 꼬리. 단언이 먼저 멈춰도 숫자가 남도록 단언 앞에서 한 줄로 찍는다.
        string DifficultyTail()
        {
            GameStats s = gm.Stats;
            return " deaths=" + s.PlayerDeaths + " kills=" + s.EnemiesKilled + " buildingsDestroyed=" + s.BuildingsDestroyed
                + " enemyKilledBuildings=" + combatObserver.BuildingsKilledByEnemies + " hqDamage=" + F(s.HeadquartersDamageTaken)
                + " natives=" + s.NativeEnemiesSpawned + " invaderUnits=" + s.InvaderEnemiesSpawned + " ships=" + s.InvasionsStarted
                + " troops=" + s.InvasionTroopsDeployed + " shotDown=" + s.InvasionShipsShotDown + " landed=" + combatObserver.LandedShips
                + " invaderBuildingDamage=" + F(combatObserver.InvaderBuildingDamage) + " buildings=" + Building.All.Count + " repairs=" + repairs
                + " minHqRatio=" + F(combatObserver.MinHeadquartersRatio);
        }

        bool MinimalGameOver => minimalPolicy && gm != null && gm.State != GameState.Playing;
        IEnumerator BuildMinimalDefense()
        {
            yield return HarvestOne(ResourceKind.Wood); if (MinimalGameOver) yield break;
            yield return HarvestOne(ResourceKind.Ore); if (MinimalGameOver) yield break;
            Assert.AreEqual(new ResourceCost(270, 444), gm.Wallet.Balance);
            Assert.AreEqual(30, gm.Stats.ResourcesCollected);
            yield return WalkTo(startingPosition, .35f); if (MinimalGameOver) yield break;
            Assert.Greater(minimumWalkMeters, 0);
            Assert.GreaterOrEqual(walkedMeters, minimumWalkMeters - .75);
            yield return OpenBuild(); if (MinimalGameOver) yield break;
            yield return PlaceWithInput(BuildingKind.Extractor, 1, -14, 18); if (MinimalGameOver) yield break;
            yield return SelectWire(); if (MinimalGameOver) yield break;
            yield return ConnectWithInput(gm.Headquarters, placed[0]); if (MinimalGameOver) yield break;
            yield return CloseBuild(); if (MinimalGameOver) yield break;
            yield return FundAndPlaceWithActualHarvest(BuildingKind.Turret, 2, 0, 25, gm.Headquarters);
            if (MinimalGameOver) yield break;
            Assert.AreEqual(3, Building.All.Count); Assert.AreEqual(2, gm.Power.Links.Count);
            Assert.AreEqual(new ResourceCost(434, 1085), gm.Buildings.CostOf(BuildingKind.Extractor) + gm.Buildings.CostOf(BuildingKind.Turret));
            int wireWood = 0; foreach (PowerNetwork.Link link in gm.Power.Links) wireWood += link.Cost;
            Assert.AreEqual(new ResourceCost(initial.Wood + creditWood - 434 - wireWood, initial.Ore + creditOre - 1085) - deathLoss, gm.Wallet.Balance);
            Assert.AreEqual(1, placed[1].PowerSatisfaction, 1e-6);
            Assert.AreEqual(50, gm.Headquarters.Grid.Production, .001); Assert.AreEqual(12, gm.Headquarters.Grid.Consumption, .001);
            Assert.AreEqual(0, player.GetComponent<PistolWeapon>().ShotsFired);
            policyReady = true;
            strategy.LogAction("minimal_defense_ready", "actualT1+Turret1+2wires;wallet=" + gm.Wallet.Balance + ";wire_wood=" + wireWood);
            Metric.Log("[P6S6MINIMAL] ready t=" + F(gm.PlayTime) + " wallet=" + gm.Wallet.Balance + " production50 consumption12");
        }

        IEnumerator SetupPolicy(bool minimal, int seed = 0)
        {
#if UNITY_EDITOR
            minimalPolicy = minimal;
            policyPrefix = (minimal ? "p6s6_minimal_defense" : "p6s6_basic_defense") + (seed == 0 ? "" : "_seed" + seed);
            previousInput = GameInput.Source;
            previousVsync = QualitySettings.vSyncCount; previousFps = Application.targetFrameRate;
            previousCapture = Time.captureDeltaTime; settingsSaved = true;
            input = new FakeInput(); GameInput.Source = input;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            Time.captureDeltaTime = FrameSeconds;
            GameSceneDecor.UseSeed(seed);   // 7차 3단계: 씨앗 0 = 에셋 그대로, 그 밖은 설정 복사본 (에셋은 건드리지 않는다)
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            gm = GameManager.Instance;
            GameInput.Source = input; // actual scene startup may reset the device route.
            Assert.IsNotNull(gm); Assert.IsTrue(gm.Headquarters.IsAlive);
            gm.Dev.LockForAutomation();
            Assert.IsFalse(gm.Dev.FlightEnabled); Assert.IsFalse(gm.Dev.InfiniteResourcesEnabled);
            Assert.IsFalse(gm.Dev.TrySetFlight(true)); Assert.IsFalse(gm.Dev.TrySetInfiniteResources(true));
            Assert.IsTrue(gm.Waves.Running); Assert.IsTrue(gm.Resources.isActiveAndEnabled);
            Assert.IsTrue(gm.Enemies.Running); Assert.IsTrue(gm.Invasions.Running);
            // 7차 3단계: 기본 둥지는 거리 고리 배치다 (예전 317 = 흩뿌림 count). 개수는 고리 개수의 합이다.
            int ringNests = 0; foreach (NestRingConfig ring in gm.Config.nest.rings) ringNests += ring.count;
            Assert.AreEqual(1, Building.All.Count); Assert.AreEqual(ringNests, Nest.Active.Count);
            Assert.AreEqual(new ResourceCost(250, 434), gm.Wallet.Balance);
            Assert.AreEqual(seed == 0 ? 0 : 20240131 + seed, gm.Config.wave.randomSeed, "seed 0 retains the actual nondeterministic default meteor seed; other seeds fix it");
            Assert.AreEqual(50, gm.Config.schemaVersion);
            Assert.AreEqual(600f, gm.Config.invasion.firstInvasionSeconds);
            Assert.AreEqual(120f, gm.Config.invasion.checkInterval);
            Assert.AreEqual(30, gm.Inventory.StorageCount); Assert.AreEqual(9, gm.Inventory.HotbarCount);
            Assert.AreEqual(new ItemStack(ItemId.Pistol, 1), gm.Inventory.GetSlot(new SlotRef(InventoryArea.Hotbar, 0)));
            Assert.AreEqual(new ItemStack(ItemId.GatherTool, 1), gm.Inventory.GetSlot(new SlotRef(InventoryArea.Hotbar, 1)));
            Assert.AreEqual(0, gm.Inventory.SelectedIndex); Assert.AreEqual(ItemUseKind.Pistol, gm.Inventory.SelectedUse);
            Assert.IsNotNull(gm.Config.map); Assert.AreEqual(30, gm.Config.map.mapLayer);
            Assert.AreEqual(1024, gm.Config.map.renderTextureSize);
            gm.CursorLockEnabled = false;
            player = gm.Player; rig = player.GetComponent<PlayerCameraRig>();
            build = player.GetComponent<BuildController>(); gathering = player.GetComponent<GatheringController>();
            interactor = player.GetComponent<PlayerInteractor>();
            Assert.IsTrue(player.enabled); Assert.IsTrue(rig.enabled);
            home = gm.Planet.transform.InverseTransformPoint(gm.Headquarters.transform.position).normalized;
            startingPosition = LocalPlayerDirection();
            homeForward = Vector3.ProjectOnPlane(startingPosition, home).normalized;
            homeRight = Vector3.Cross(home, homeForward).normalized;
            Assert.Greater(homeForward.sqrMagnitude, .9f);
            initial = previousBalance = gm.Wallet.Balance;
            gm.Wallet.Changed += OnWalletChanged;
            rows.AppendLine("minute,actualSeconds,state,enemiesAlive,nativeSpawned,invaderSpawned,killed,invasionAttempts,invasions,troops,shipsShotDown,hqHP,planetHP,buildingCount,buildingDamage,hqDamage,playerHP,playerDamage,deaths,respawns,wood,ore,woodCredits,oreCredits,woodDebits,oreDebits,collected,waves,meteors,shotDown,impacts,turretShots,missileShots,gridProduction,gridConsumption,policy,endReason,policyReady,nativeFirstHQ50,nativeFirstBuildingHit,landedShips,unloadingShips,invaderBuildingDamage");
            combatObserver = new Phase6DifficultyTelemetry(gm);
            strategy = new Phase6HarvestBot(gm, input, 1800, true, ObserveFrame, minimal ? "minimal_defense_1800s" : "paid_defense_1800s");
            combatDirectory = strategy.OutputDirectory;
            combatObserver.SetOutput(combatDirectory, policyPrefix);
            combatObserver.Save(combatDirectory, policyPrefix);
            Record(0);
            Metric.Log("[P5S8FLOW] setup config schema35/inventory+map settings, strict30+9 inventory/default tools, developer flight/free payments permanently locked OFF, actual Game scene, starting250W434O, nativeSeed="
                + gm.Config.nest.seed + " invasionSeed=" + gm.Config.invasion.seed + " waveSeed=0(runtime random); no direct grants/spawns/placements/teleports");

#else
            Assert.Fail("Actual Game policy requires the Editor runner."); yield break;
#endif
        }

        IEnumerator OpenBuild()
        {
            input.BuildMenuPressed = true; yield return Tick(); input.BuildMenuPressed = false;
            if (MinimalGameOver) yield break;
            Assert.IsTrue(build.MenuOpen);
        }
        IEnumerator CloseBuild()
        {
            input.BuildMenuPressed = true; yield return Tick(); input.BuildMenuPressed = false;
            if (MinimalGameOver) yield break;
            Assert.IsFalse(build.MenuOpen);
        }
        IEnumerator SelectWire()
        {
            input.NumberPressed = 3; yield return Tick(); input.NumberPressed = 0;
            if (MinimalGameOver) yield break;
            Assert.AreEqual(BuildTool.Wire, build.Tool);
        }
        IEnumerator FundAndPlaceWithActualHarvest(BuildingKind kind, int key, float right, float forward, Building connectedFrom)
        {
            // Reserve a real maximum-length ordinary wire (44W); unused earned wood stays in the wallet.
            ResourceCost needed = gm.Buildings.CostOf(kind) + new ResourceCost(44, 0);
            double started = gm.PlayTime;
            yield return strategy.CollectFor(needed); Assert.IsNull(strategy.Failure, strategy.OutputDirectory);
            if (MinimalGameOver) yield break;
            yield return WalkTo(startingPosition, .35f); if (MinimalGameOver) yield break;
            yield return OpenBuild(); if (MinimalGameOver) yield break;
            yield return PlaceWithInput(kind, key, right, forward); if (MinimalGameOver) yield break;
            yield return SelectWire(); if (MinimalGameOver) yield break;
            // 9차 7단계: 허브(T1)가 이미 부서졌으면 전선이 닿을 수 있는 다른 살아 있는 건물에 잇는다 (없으면 그 건물은 전력 없이 둔다 - 기록만 하고 계속).
            Building hub = WireHub(connectedFrom, placed[placed.Count - 1]);
            if (hub != null) { yield return ConnectWithInput(hub, placed[placed.Count - 1]); if (MinimalGameOver) yield break; }
            else strategy.LogAction("wire_hub_missing", "kind=" + kind + ";preferred_alive=" + (connectedFrom != null && connectedFrom.IsAlive));
            yield return CloseBuild(); if (MinimalGameOver) yield break;
            strategy.LogAction("defense_paid", "kind=" + kind + ";phase_seconds=" + F(gm.PlayTime - started) + ";wallet=" + gm.Wallet.Balance);
        }
        // 9차 7단계: 난이도가 오르면 건설 도중 허브(T1)가 부서질 수 있다. preferred 가 살아 있으면 그대로 쓰고, 아니면 본부 → 이미 지은 건물 순으로
        // 전선 규칙(gm.Wiring.Check)이 Ok 인 첫 살아 있는 건물을 고른다. 없으면 null.
        Building WireHub(Building preferred, Building target)
        {
            if (preferred != null && preferred.IsAlive) return preferred;
            var candidates = new List<Building> { gm.Headquarters };
            for (int i = 0; i < placed.Count; i++) candidates.Add(placed[i]);
            foreach (Building candidate in candidates)
            {
                if (candidate == null || !candidate.IsAlive || candidate == target) continue;
                if (gm.Wiring.Check(candidate, target, out double length, out int cost) == WireCheck.Ok) return candidate;
            }
            return null;
        }

        IEnumerator ExpandWithEarnedResources()
        {
            // 44W/130O per minute and the schema35 prices support two turrets plus detected long-range defense.
            // HQ + one T1 supply 50 at full planet health, enough for 24 + 10 + 14 consumption.
            // Both hubs use all three legal ports. Build the radar before the weapon that relies on it.
            yield return FundAndPlaceWithActualHarvest(BuildingKind.Radar, 7, -14, -5, placed[0]);
            yield return FundAndPlaceWithActualHarvest(BuildingKind.MissileLauncher, 4, 14, 7, placed[0]);
            // 9차 7단계: 레이더 · 미사일을 짓기 전에 건물이 부서졌을 수 있다 (같은 일반화: 지은 건물 = 살아 있는 건물 + 부서진 건물, 지갑 원장은 지불한 전선 누계,
            // 아무것도 안 부서졌을 때만 8차와 같은 정확한 전선 수 · 전력 값을 단언한다).
            int lostNow = gm.Stats.BuildingsDestroyed;
            Assert.AreEqual(6 - lostNow, Building.All.Count, "every placed building is either alive or counted as destroyed");
            if (lostNow == 0) Assert.AreEqual(5, gm.Power.Links.Count);
            Assert.AreEqual(new ResourceCost(1194, 3472), gm.Buildings.CostOf(BuildingKind.Extractor)
                + gm.Buildings.CostOf(BuildingKind.Turret) + gm.Buildings.CostOf(BuildingKind.Turret)
                + gm.Buildings.CostOf(BuildingKind.Radar) + gm.Buildings.CostOf(BuildingKind.MissileLauncher));
            Assert.AreEqual(new ResourceCost(initial.Wood + creditWood - 1194 - wireWoodPaid, initial.Ore + creditOre - 3472) - deathLoss, gm.Wallet.Balance,
                "all five paid buildings and five wires are paid from the initial kit plus actual earned resources");
            if (lostNow == 0)
            {
                Assert.AreEqual(48, gm.Headquarters.Grid.Consumption, .001);
                Assert.AreEqual(20 + 30 * gm.Planet.Life / gm.Planet.MaxLife, gm.Headquarters.Grid.Production, .001);
                Assert.Greater(placed[3].PowerSatisfaction, 0); Assert.Greater(placed[4].PowerSatisfaction, 0);
            }
            else Metric.Log("[P7DIFFICULTY] note=buildingLostBeforeTheExpansionWasDone lost=" + lostNow + " t=" + F(gm.PlayTime));
            var launcher = placed[4] as MissileLauncher;
            if (launcher != null && launcher.IsAlive)   // 부서진 발사기는 목표 방식을 바꿀 수 없다 (Unity 의 == null 은 파괴된 객체도 거른다)
            {
                yield return WalkTo(OffsetHome(2, 9), .35f);
                yield return AimAt(() => launcher.HitPosition);
                Assert.AreSame(launcher, interactor.AimedBuilding);
                for (int press = 0; press < 2; press++)
                {
                    input.TargetModePressed = true; yield return Tick(); input.TargetModePressed = false; yield return Tick();
                }
                Assert.AreEqual(TurretTargetMode.EarliestImpact, launcher.TargetMode);
                Assert.AreEqual(0, player.GetComponent<PistolWeapon>().ShotsFired);
            }
            yield return WalkTo(startingPosition, .35f);
            Metric.Log("[P5S8FLOW] earned expansion ready t=" + F(gm.PlayTime) + " wallet=" + gm.Wallet.Balance
                + "; actual nearest-resource receipts=" + strategy.Receipts + "; allWireWood=" + wireWoodPaid + "; actualTtwice MeteorFirst; schema35 defaults retained");
        }

        IEnumerator Tick()
        {
            if (!waitingDefense)
            {
                yield return strategy.InputTick("build_or_aim_input"); Assert.IsNull(strategy.Failure, strategy.OutputDirectory);
            }
            else { yield return null; ObserveFrame(); }
        }
        void AssertBotFailureIsOnlyNaturalEnd()
        {
            if (strategy == null || strategy.Failure == null) return;
            Assert.IsTrue(minimalPolicy && gm.State != GameState.Playing && strategy.Failure == "gameover_" + gm.EndReason,
                "actual input/navigation/receipt failure: " + strategy.Failure + "; artifacts=" + strategy.OutputDirectory);
        }
        void LogCombatOutcome()
        {
            combatObserver.ObserveFrame();
            Assert.IsTrue(combatObserver.PostSubscriptionBirthCoverageComplete, "every post-subscription native/ship birth was traced");
            Assert.IsTrue(combatObserver.ActiveListBirthCoverageComplete, "cumulative spawn totals match observed actors");
            Assert.AreEqual(0, combatObserver.UntracedObservedAttacks, "all observed attack ordinals are accounted for");
            Assert.AreEqual(0, combatObserver.UnknownHpAttackEvents, "actual built-in target HP losses are known");
            Metric.Log("[P6S6POLICY] " + policyPrefix + "; state=" + gm.State + "; t=" + F(gm.PlayTime)
                + "; nativeHQ50=" + F(combatObserver.FirstNativeHq50Seconds) + "; nativeBuildingHit=" + F(combatObserver.FirstNativeBuildingHitSeconds)
                + "; buildingDamage=" + F(gm.Stats.BuildingDamageTaken) + "; landed=" + combatObserver.LandedShips
                + "; unloading=" + combatObserver.UnloadingShips + "; troops=" + gm.Stats.InvasionTroopsDeployed
                + "; invaderBuildingDamage=" + F(combatObserver.InvaderBuildingDamage)
                + "; windows=" + combatObserver.CompletedWindows + "; stalled=" + combatObserver.StalledWindows + "; chase=" + combatObserver.ChaseWindows
                + "; gaps=" + combatObserver.WindowGapFrames + "; windowThreshold=" + gm.Config.nav.windowMinProgress + "m; progressOnlyWindows=" + combatObserver.ProgressOnlyWindows
                + "; minProgressOnly=" + F(combatObserver.MinProgressOnlyMeters));
            Assert.Greater(combatObserver.CompletedWindows, 0);
            Assert.AreEqual(0, combatObserver.WindowGapFrames, "no observation skips a whole 10s window");
            Assert.AreEqual(0, combatObserver.StalledWindows, "every complete 10s window has HQ50, an actual attack, or net progress toward the current target");
        }
        void ObserveFrame()
        {
            if (gm == null) return;
            combatObserver?.ObserveFrame();
            AssertBotFailureIsOnlyNaturalEnd();
            CheckLedger();
            while (nextMinute <= 30 && gm.PlayTime + .0001 >= nextMinute * 60) { Record(nextMinute); nextMinute += 5; }
            if (gm.State != GameState.Playing)
            {
                if (!naturalEndRecorded) { naturalEndRecorded = true; Record(-1); SaveRows(); }
                if (!minimalPolicy)
                    Assert.Fail("Default flow ended at " + F(gm.PlayTime) + "s: " + gm.EndReason + ". Actual partial rows saved; no balance override.");
            }
        }
        IEnumerator HarvestOne(ResourceKind kind)
        {
            ResourceCost before = gm.Wallet.Balance; int collected = gm.Stats.ResourcesCollected;
            yield return strategy.CollectOne(kind, checkPartialProgress: true); Assert.IsNull(strategy.Failure, strategy.OutputDirectory);
            if (MinimalGameOver) yield break;
            ResourceCost expected = kind == ResourceKind.Wood ? new ResourceCost(20, 0) : new ResourceCost(0, 10);
            Assert.AreEqual(before + expected, gm.Wallet.Balance); Assert.AreEqual(collected + expected.Total, gm.Stats.ResourcesCollected);
            Assert.AreEqual(kind == ResourceKind.Wood ? 1 : 2, strategy.PartialHoldChecks, "each opening hold observed progress>=.25, Holding true and unchanged wallet before payment");
            minimumWalkMeters = Math.Max(minimumWalkMeters, 2 * SurfaceDistance(startingPosition, LocalPlayerDirection()));
            Metric.Log("[P5S8FLOW] real nearest harvest " + kind + " t=" + F(gm.PlayTime) + " before=" + before + " after=" + gm.Wallet.Balance);
        }
        IEnumerator WalkTo(Vector3 destination, float stop)
        {
            double before = strategy.WalkedMeters;
            for (int attempt = 0; ; attempt++)
            {
                yield return strategy.WalkToDirection(destination); Assert.IsNull(strategy.Failure, strategy.OutputDirectory);
                if (MinimalGameOver) yield break;
                // 9차 7단계: 적이 강해지면 길 위에서 죽을 수 있다. 죽으면 걷기가 곧바로 중단되므로 부활을 기다렸다가 같은 목적지로 다시 걷는다 (최대 6번).
                // 도착 단언은 그대로다 - 끝내 선언한 정지 거리 안에 닿지 못하면 아래에서 실패한다.
                if (!gm.PlayerHealth.IsDead) break;
                Assert.Less(attempt, 6, "the player kept dying on the way to the declared destination");
                strategy.LogAction("flow_walk_interrupted_by_death", "attempt=" + attempt + ";t=" + F(gm.PlayTime));
                while (gm.State == GameState.Playing && gm.PlayerHealth.IsDead) { yield return Tick(); if (MinimalGameOver) yield break; }
            }
            walkedMeters = strategy.WalkedMeters; walkedFrames++;
            Assert.LessOrEqual(SurfaceDistance(LocalPlayerDirection(), destination), stop + .4, "actual WASD walk reached its declared stopping distance");
            strategy.LogAction("flow_walk", "meters=" + F(strategy.WalkedMeters - before) + ";arrival=" + F(SurfaceDistance(LocalPlayerDirection(), destination)));
        }
        IEnumerator AimAt(Func<Vector3> point)
        {
            yield return strategy.AimAt(point); Assert.IsNull(strategy.Failure, strategy.OutputDirectory);
            if (MinimalGameOver) yield break;
            Assert.Less(Vector3.Angle(rig.AimRay.direction, point() - rig.AimRay.origin), .2f);
        }
        void SetLook(Vector3 point)
        {
            Vector3 delta = point - (player.transform.position + player.Up * gm.Config.player.eyeHeight);
            Vector3 tangent = Vector3.ProjectOnPlane(delta, player.Up);
            float yaw = Vector3.SignedAngle(player.transform.forward, tangent, player.Up);
            float pitch = Mathf.Atan2(Vector3.Dot(delta, player.Up), tangent.magnitude) * Mathf.Rad2Deg;
            input.Look = new Vector2(yaw, pitch - rig.Pitch) / gm.Config.player.mouseSensitivity;
        }

        IEnumerator PlaceWithInput(BuildingKind kind, int key, float right, float forward)
        {
            Vector3 destination = OffsetHome(right, forward);
            yield return AimAt(() => WorldPoint(destination, 0)); if (MinimalGameOver) yield break;
            input.NumberPressed = key; yield return Tick(); input.NumberPressed = 0;
            if (MinimalGameOver) yield break;
            yield return Tick(); if (MinimalGameOver) yield break;
            Assert.AreEqual(PlaceResult.Ok, build.LastPlacement.Result, "actual ray preview for " + kind);
            Assert.Less(Vector3.Distance(build.LastPlacement.Point, WorldPoint(destination, 0)), .05f);
            ResourceCost before = gm.Wallet.Balance, cost = gm.Buildings.CostOf(kind);
            int beforeCount = Building.All.Count;
            input.FirePressed = true; yield return Tick(); input.FirePressed = false;
            if (MinimalGameOver) yield break;
            Assert.AreEqual(beforeCount + 1, Building.All.Count);
            Building added = Building.All[Building.All.Count - 1];
            Assert.AreEqual(kind, added.Kind); placed.Add(added);
            Assert.AreEqual(before - cost, gm.Wallet.Balance);
            Metric.Log("[P5S8FLOW] input-built " + kind + " offset=" + right + "/" + forward + " paid=" + cost);
            yield return Tick();
        }

        IEnumerator ConnectWithInput(Building first, Building second)
        {
            Assert.AreEqual(WireCheck.Ok, gm.Wiring.Check(first, second, out double length, out int cost));
            ResourceCost before = gm.Wallet.Balance;
            yield return AimAt(() => first.HitPosition); if (MinimalGameOver) yield break;
            Assert.IsTrue(Hitscan.Cast(rig.AimRay, gm.Config.wire.aimRange, player.transform, out RaycastHit firstHit));
            Assert.AreSame(first, firstHit.collider.GetComponentInParent<Building>(), "unobstructed real first wire click");
            input.FirePressed = true; yield return Tick(); input.FirePressed = false;
            if (MinimalGameOver) yield break;
            Assert.AreSame(first, build.WireFirst);
            yield return AimAt(() => second.HitPosition); if (MinimalGameOver) yield break;
            Assert.AreEqual(WireCheck.Ok, build.WirePreviewCheck);
            Assert.IsTrue(build.WirePreviewActive); Assert.IsFalse(build.WirePreviewToGround);
            input.FirePressed = true; yield return Tick(); input.FirePressed = false;
            if (MinimalGameOver) yield break;
            Assert.IsNull(build.WireFirst); Assert.AreEqual(before - new ResourceCost(cost, 0), gm.Wallet.Balance);
            wireWoodPaid += cost;
            Metric.Log("[P5S8FLOW] input-wire " + first.Kind + "-" + second.Kind + " length=" + F(length) + "m cost=" + cost + "W");
            yield return Tick();
        }

        Vector3 OffsetHome(float right, float forward)
        {
            Vector3 tangent = homeRight * right + homeForward * forward;
            return Quaternion.AngleAxis(tangent.magnitude / gm.Planet.Radius * Mathf.Rad2Deg, Vector3.Cross(home, tangent).normalized) * home;
        }
        Vector3 LocalPlayerDirection() => gm.Planet.transform.InverseTransformPoint(player.transform.position).normalized;
        Vector3 WorldPoint(Vector3 local, float height) => gm.Planet.transform.TransformPoint(local * (gm.Planet.Radius + height));
        double SurfaceDistance(Vector3 a, Vector3 b)
        {
            // atan2 avoids acos' float-dot quantization near a 6000m body's surface.
            double cx = (double)a.y * b.z - (double)a.z * b.y, cy = (double)a.z * b.x - (double)a.x * b.z, cz = (double)a.x * b.y - (double)a.y * b.x;
            return gm.Planet.Radius * Math.Atan2(Math.Sqrt(cx * cx + cy * cy + cz * cz), (double)a.x * b.x + (double)a.y * b.y + (double)a.z * b.z);
        }
        void OnWalletChanged(ResourceCost balance)
        {
            int wood = balance.Wood - previousBalance.Wood, ore = balance.Ore - previousBalance.Ore;
            if (wood > 0) creditWood += wood; else debitWood -= wood;
            if (ore > 0) creditOre += ore; else debitOre -= ore;
            if (gm.PlayerHealth.IsDead && (wood < 0 || ore < 0))
            {
                Assert.Greater(gm.Stats.PlayerDeaths, lastPaidDeath, "one inventory loss per death");
                var expected = HealthMath.DeathLoss(previousBalance, gm.Config.health.deathResourceLossRatio);
                Assert.AreEqual(new ResourceCost(-wood, -ore), expected, "loss must match the pre-death inventory");
                lastPaidDeath = gm.Stats.PlayerDeaths;
                deathLoss += expected;
            }
            previousBalance = balance;
        }
        void CheckLedger()
        {
            Assert.AreEqual(initial.Wood + creditWood - debitWood, gm.Wallet.Wood);
            Assert.AreEqual(initial.Ore + creditOre - debitOre, gm.Wallet.Ore);
            Assert.GreaterOrEqual(gm.Wallet.Wood, 0); Assert.GreaterOrEqual(gm.Wallet.Ore, 0);
        }
        void Record(int minute)
        {
            GameStats s = gm.Stats; int shots = 0, missileShots = 0;
            for (int i = 0; i < placed.Count; i++)
            {
                if (placed[i] is Turret turret && turret != null) shots += turret.ShotsFired;
                if (placed[i] is MissileLauncher launcher && launcher != null) missileShots += launcher.MissilesLaunched;
            }
            string row = string.Join(",", minute, F(gm.PlayTime), gm.State, Enemy.Active.Count, s.NativeEnemiesSpawned,
                s.InvaderEnemiesSpawned, s.EnemiesKilled, s.InvasionAttempts, s.InvasionsStarted, s.InvasionTroopsDeployed, s.InvasionShipsShotDown,
                gm.Headquarters != null ? F(gm.Headquarters.HitPoints) : "0", F(gm.Planet.Life), Building.All.Count,
                F(s.BuildingDamageTaken), F(s.HeadquartersDamageTaken), F(gm.PlayerHealth.HitPoints), F(s.PlayerDamageTaken), s.PlayerDeaths, s.PlayerRespawns,
                gm.Wallet.Wood, gm.Wallet.Ore, creditWood, creditOre, debitWood, debitOre, s.ResourcesCollected,
                s.WavesStarted, s.MeteorsSpawned, s.MeteorsShotDown, s.MeteorImpacts, shots, missileShots,
                gm.Headquarters != null ? F(gm.Headquarters.Grid.Production) : "0",
                gm.Headquarters != null ? F(gm.Headquarters.Grid.Consumption) : "0",
                policyPrefix, gm.EndReason, policyReady, F(combatObserver.FirstNativeHq50Seconds), F(combatObserver.FirstNativeBuildingHitSeconds),
                combatObserver.LandedShips, combatObserver.UnloadingShips, F(combatObserver.InvaderBuildingDamage));
            rows.AppendLine(row); Metric.Log("[P5S8FLOW] " + row);
        }
        void SaveRows()
        {
            string directory = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
            if (string.IsNullOrEmpty(directory)) directory = Path.Combine(Application.dataPath, "..", "TestResults", "screenshots", "phase5_flow");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, policyPrefix + "_30min.csv"), rows.ToString(), new UTF8Encoding(false));
            if (!minimalPolicy) File.WriteAllText(Path.Combine(directory, "p5s8_flow_30min.csv"), rows.ToString(), new UTF8Encoding(false));
        }
        static string F(double value) => value.ToString("F3", CultureInfo.InvariantCulture);
    }
}
