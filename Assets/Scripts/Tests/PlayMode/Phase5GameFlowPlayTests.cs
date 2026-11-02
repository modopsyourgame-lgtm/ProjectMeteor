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
        bool waitingDefense;
        IInputSource previousInput;
        int previousVsync, previousFps;
        float previousCapture;
        bool settingsSaved;
        Vector3 home, homeForward, homeRight, startingPosition;
        ResourceCost initial, previousBalance;
        int creditWood, creditOre, debitWood, debitOre, nextMinute = 5;
        int repairs, pickupPresses, walkedFrames;
        double walkedMeters, minimumWalkMeters;
        readonly List<Building> placed = new List<Building>();
        readonly StringBuilder rows = new StringBuilder();
        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            strategy?.Dispose(); strategy = null;
            if (gm != null)
            {
                gm.Wallet.Changed -= OnWalletChanged;
                if (rows.Length > 0) SaveRows();
            }
            if (settingsSaved)
            {
                GameInput.Source = previousInput;
                QualitySettings.vSyncCount = previousVsync;
                Application.targetFrameRate = previousFps;
                Time.captureDeltaTime = previousCapture;
            }
            yield return GameSceneDecor.UnloadGameScene();
        }

        // Harness waiting limit, not a game-performance requirement. Paid gathering now costs 10.85x.
        [UnityTest, Timeout(900000)]
        public IEnumerator DefaultStart_InputGatherBuildWireDefend_ThirtyGameMinutes_NoFunds()
        {
#if UNITY_EDITOR
            previousInput = GameInput.Source;
            previousVsync = QualitySettings.vSyncCount; previousFps = Application.targetFrameRate;
            previousCapture = Time.captureDeltaTime; settingsSaved = true;
            input = new FakeInput(); GameInput.Source = input;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            Time.captureDeltaTime = FrameSeconds;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            gm = GameManager.Instance;
            Assert.IsNotNull(gm); Assert.IsTrue(gm.Headquarters.IsAlive);
            gm.Dev.LockForAutomation();
            Assert.IsFalse(gm.Dev.FlightEnabled); Assert.IsFalse(gm.Dev.InfiniteResourcesEnabled);
            Assert.IsFalse(gm.Dev.TrySetFlight(true)); Assert.IsFalse(gm.Dev.TrySetInfiniteResources(true));
            Assert.IsTrue(gm.Waves.Running); Assert.IsTrue(gm.Resources.isActiveAndEnabled);
            Assert.IsTrue(gm.Enemies.Running); Assert.IsTrue(gm.Invasions.Running);
            Assert.AreEqual(1, Building.All.Count); Assert.AreEqual(24, Nest.Active.Count);
            Assert.AreEqual(new ResourceCost(250, 434), gm.Wallet.Balance);
            Assert.AreEqual(0, gm.Config.wave.randomSeed, "retain the actual nondeterministic default meteor seed");
            Assert.AreEqual(34, gm.Config.schemaVersion);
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
            rows.AppendLine("minute,actualSeconds,state,enemiesAlive,nativeSpawned,invaderSpawned,killed,invasionAttempts,invasions,troops,shipsShotDown,hqHP,planetHP,buildingCount,buildingDamage,hqDamage,playerHP,playerDamage,deaths,respawns,wood,ore,woodCredits,oreCredits,woodDebits,oreDebits,collected,waves,meteors,shotDown,impacts,turretShots,missileShots,gridProduction,gridConsumption");
            strategy = new Phase6HarvestBot(gm, input, 1800, true, ObserveFrame, "paid_defense_1800s");
            Record(0);
            Metric.Log("[P5S8FLOW] setup config schema34/inventory+map settings, strict30+9 inventory/default tools, developer flight/free payments permanently locked OFF, actual Game scene, starting250W434O, nativeSeed="
                + gm.Config.nest.seed + " invasionSeed=" + gm.Config.invasion.seed + " waveSeed=0(runtime random); no direct grants/spawns/placements/teleports");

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
            Assert.AreEqual(4, Building.All.Count); Assert.AreEqual(3, gm.Power.Links.Count);
            Assert.AreEqual(new ResourceCost(651, 1736), gm.Buildings.CostOf(BuildingKind.Extractor) + gm.Buildings.CostOf(BuildingKind.Turret) + gm.Buildings.CostOf(BuildingKind.Turret));
            int savedWireWood = 0; foreach (PowerNetwork.Link link in gm.Power.Links) savedWireWood += link.Cost;
            Assert.AreEqual(new ResourceCost(initial.Wood + creditWood - 651 - savedWireWood, initial.Ore + creditOre - 1736), gm.Wallet.Balance,
                "new price ledger includes every real harvest and each actual paid anchor");
            for (int i = 1; i < placed.Count; i++) Assert.AreEqual(1, placed[i].PowerSatisfaction, 1e-6);
            Assert.AreEqual(50, gm.Headquarters.Grid.Production, .001); Assert.AreEqual(24, gm.Headquarters.Grid.Consumption, .001);
            Assert.AreEqual(0, player.GetComponent<PistolWeapon>().ShotsFired, "all construction clicks were consumed by the build tool");
            Metric.Log("[P5S8FLOW] base ready t=" + F(gm.PlayTime) + " wallet=" + gm.Wallet.Balance + " paid=" + debitWood + "W/" + debitOre + "O; production50 consumption24");
            yield return ExpandWithEarnedResources();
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
            Assert.AreEqual(8, gm.Stats.InvasionAttempts, "900,1020,...1740 seconds");
            Assert.IsTrue(gm.Headquarters.IsAlive); Assert.IsTrue(gm.Waves.Running);
            CheckLedger();
            SaveRows();
            Metric.Log("[P5S8FLOW] completed input-only30min; Epresses=" + pickupPresses + " Rpresses=" + repairs
                + "; no default balance changed, meteor seed remained0, natural invasion outcomes retained");
#else
            yield break;
#endif
        }

        IEnumerator OpenBuild()
        {
            input.BuildMenuPressed = true; yield return Tick(); input.BuildMenuPressed = false;
            Assert.IsTrue(build.MenuOpen);
        }
        IEnumerator CloseBuild()
        {
            input.BuildMenuPressed = true; yield return Tick(); input.BuildMenuPressed = false;
            Assert.IsFalse(build.MenuOpen);
        }
        IEnumerator SelectWire()
        {
            input.NumberPressed = 3; yield return Tick(); input.NumberPressed = 0;
            Assert.AreEqual(BuildTool.Wire, build.Tool);
        }
        IEnumerator FundAndPlaceWithActualHarvest(BuildingKind kind, int key, float right, float forward, Building connectedFrom)
        {
            // Reserve a real maximum-length ordinary wire (44W); unused earned wood stays in the wallet.
            ResourceCost needed = gm.Buildings.CostOf(kind) + new ResourceCost(44, 0);
            double started = gm.PlayTime;
            yield return strategy.CollectFor(needed); Assert.IsNull(strategy.Failure, strategy.OutputDirectory);
            yield return WalkTo(startingPosition, .35f);
            yield return OpenBuild(); yield return PlaceWithInput(kind, key, right, forward);
            yield return SelectWire(); yield return ConnectWithInput(connectedFrom, placed[placed.Count - 1]);
            yield return CloseBuild();
            strategy.LogAction("defense_paid", "kind=" + kind + ";phase_seconds=" + F(gm.PlayTime - started) + ";wallet=" + gm.Wallet.Balance);
        }
        IEnumerator ExpandWithEarnedResources()
        {
            // 44W/130O per minute and the schema34 prices support two turrets plus detected long-range defense.
            // HQ + one T1 supply 50 at full planet health, enough for 24 + 10 + 14 consumption.
            // Both hubs use all three legal ports. Build the radar before the weapon that relies on it.
            yield return FundAndPlaceWithActualHarvest(BuildingKind.Radar, 7, -14, -5, placed[0]);
            yield return FundAndPlaceWithActualHarvest(BuildingKind.MissileLauncher, 4, 14, 7, placed[0]);
            Assert.AreEqual(6, Building.All.Count); Assert.AreEqual(5, gm.Power.Links.Count);
            int allWireWood = 0; foreach (PowerNetwork.Link link in gm.Power.Links) allWireWood += link.Cost;
            Assert.AreEqual(new ResourceCost(1194, 3472), gm.Buildings.CostOf(BuildingKind.Extractor)
                + gm.Buildings.CostOf(BuildingKind.Turret) + gm.Buildings.CostOf(BuildingKind.Turret)
                + gm.Buildings.CostOf(BuildingKind.Radar) + gm.Buildings.CostOf(BuildingKind.MissileLauncher));
            Assert.AreEqual(new ResourceCost(initial.Wood + creditWood - 1194 - allWireWood, initial.Ore + creditOre - 3472), gm.Wallet.Balance,
                "all five paid buildings and five wires are paid from the initial kit plus actual earned resources");
            Assert.AreEqual(48, gm.Headquarters.Grid.Consumption, .001);
            Assert.AreEqual(20 + 30 * gm.Planet.Life / gm.Planet.MaxLife, gm.Headquarters.Grid.Production, .001);
            Assert.Greater(placed[3].PowerSatisfaction, 0); Assert.Greater(placed[4].PowerSatisfaction, 0);
            yield return WalkTo(OffsetHome(2, 9), .35f);
            var launcher = (MissileLauncher)placed[4]; yield return AimAt(() => launcher.HitPosition);
            Assert.AreSame(launcher, interactor.AimedBuilding);
            for (int press = 0; press < 2; press++)
            {
                input.TargetModePressed = true; yield return Tick(); input.TargetModePressed = false; yield return Tick();
            }
            Assert.AreEqual(TurretTargetMode.EarliestImpact, launcher.TargetMode);
            Assert.AreEqual(0, player.GetComponent<PistolWeapon>().ShotsFired);
            yield return WalkTo(startingPosition, .35f);
            Metric.Log("[P5S8FLOW] earned expansion ready t=" + F(gm.PlayTime) + " wallet=" + gm.Wallet.Balance
                + "; actual nearest-resource receipts=" + strategy.Receipts + "; allWireWood=" + allWireWood + "; actualTtwice MeteorFirst; schema34 defaults retained");
        }

        IEnumerator Tick()
        {
            if (!waitingDefense)
            {
                yield return strategy.InputTick("build_or_aim_input"); Assert.IsNull(strategy.Failure, strategy.OutputDirectory);
            }
            else { yield return null; ObserveFrame(); }
        }
        void ObserveFrame()
        {
            if (gm == null) return;
            CheckLedger();
            while (nextMinute <= 30 && gm.PlayTime + .0001 >= nextMinute * 60) { Record(nextMinute); nextMinute += 5; }
            if (gm.State != GameState.Playing)
            {
                Record(-1); SaveRows();
                Assert.Fail("Default flow ended at " + F(gm.PlayTime) + "s: " + gm.EndReason + ". Actual partial rows saved; no balance override.");
            }
        }
        IEnumerator HarvestOne(ResourceKind kind)
        {
            ResourceCost before = gm.Wallet.Balance; int collected = gm.Stats.ResourcesCollected;
            yield return strategy.CollectOne(kind, checkPartialProgress: true); Assert.IsNull(strategy.Failure, strategy.OutputDirectory);
            ResourceCost expected = kind == ResourceKind.Wood ? new ResourceCost(20, 0) : new ResourceCost(0, 10);
            Assert.AreEqual(before + expected, gm.Wallet.Balance); Assert.AreEqual(collected + expected.Total, gm.Stats.ResourcesCollected);
            Assert.AreEqual(kind == ResourceKind.Wood ? 1 : 2, strategy.PartialHoldChecks, "each opening hold observed progress>=.25, Holding true and unchanged wallet before payment");
            minimumWalkMeters = Math.Max(minimumWalkMeters, 2 * SurfaceDistance(startingPosition, LocalPlayerDirection()));
            Metric.Log("[P5S8FLOW] real nearest harvest " + kind + " t=" + F(gm.PlayTime) + " before=" + before + " after=" + gm.Wallet.Balance);
        }
        IEnumerator WalkTo(Vector3 destination, float stop)
        {
            double before = strategy.WalkedMeters;
            yield return strategy.WalkToDirection(destination); Assert.IsNull(strategy.Failure, strategy.OutputDirectory);
            walkedMeters = strategy.WalkedMeters; walkedFrames++;
            Assert.LessOrEqual(SurfaceDistance(LocalPlayerDirection(), destination), stop + .4, "actual WASD walk reached its declared stopping distance");
            strategy.LogAction("flow_walk", "meters=" + F(strategy.WalkedMeters - before) + ";arrival=" + F(SurfaceDistance(LocalPlayerDirection(), destination)));
        }
        IEnumerator AimAt(Func<Vector3> point)
        {
            yield return strategy.AimAt(point); Assert.IsNull(strategy.Failure, strategy.OutputDirectory);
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
            yield return AimAt(() => WorldPoint(destination, 0));
            input.NumberPressed = key; yield return Tick(); input.NumberPressed = 0;
            yield return Tick();
            Assert.AreEqual(PlaceResult.Ok, build.LastPlacement.Result, "actual ray preview for " + kind);
            Assert.Less(Vector3.Distance(build.LastPlacement.Point, WorldPoint(destination, 0)), .05f);
            ResourceCost before = gm.Wallet.Balance, cost = gm.Buildings.CostOf(kind);
            int beforeCount = Building.All.Count;
            input.FirePressed = true; yield return Tick(); input.FirePressed = false;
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
            yield return AimAt(() => first.HitPosition);
            Assert.IsTrue(Hitscan.Cast(rig.AimRay, gm.Config.wire.aimRange, player.transform, out RaycastHit firstHit));
            Assert.AreSame(first, firstHit.collider.GetComponentInParent<Building>(), "unobstructed real first wire click");
            input.FirePressed = true; yield return Tick(); input.FirePressed = false;
            Assert.AreSame(first, build.WireFirst);
            yield return AimAt(() => second.HitPosition);
            Assert.AreEqual(WireCheck.Ok, build.WirePreviewCheck);
            Assert.IsTrue(build.WirePreviewActive); Assert.IsFalse(build.WirePreviewToGround);
            input.FirePressed = true; yield return Tick(); input.FirePressed = false;
            Assert.IsNull(build.WireFirst); Assert.AreEqual(before - new ResourceCost(cost, 0), gm.Wallet.Balance);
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
                gm.Headquarters != null ? F(gm.Headquarters.Grid.Consumption) : "0");
            rows.AppendLine(row); Metric.Log("[P5S8FLOW] " + row);
        }
        void SaveRows()
        {
            string directory = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
            if (string.IsNullOrEmpty(directory)) directory = Path.Combine(Application.dataPath, "..", "TestResults", "screenshots", "phase5_flow");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "p5s8_flow_30min.csv"), rows.ToString(), new UTF8Encoding(false));
        }
        static string F(double value) => value.ToString("F3", CultureInfo.InvariantCulture);
    }
}
