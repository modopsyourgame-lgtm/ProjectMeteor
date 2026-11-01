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

        [UnityTest, Timeout(300000)]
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
            Assert.AreEqual(new ResourceCost(150, 250), gm.Wallet.Balance);
            Assert.AreEqual(0, gm.Config.wave.randomSeed, "retain the actual nondeterministic default meteor seed");
            Assert.AreEqual(33, gm.Config.schemaVersion);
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
            Record(0);
            Metric.Log("[P5S8FLOW] setup config schema33/inventory+map settings, strict30+9 inventory/default tools, developer flight/free payments permanently locked OFF, actual Game scene, starting150W250O, nativeSeed="
                + gm.Config.nest.seed + " invasionSeed=" + gm.Config.invasion.seed + " waveSeed=0(runtime random); no direct grants/spawns/placements/teleports");

            yield return HarvestOne(ResourceKind.Wood);
            yield return HarvestOne(ResourceKind.Ore);
            Assert.AreEqual(new ResourceCost(170, 260), gm.Wallet.Balance);
            Assert.AreEqual(30, gm.Stats.ResourcesCollected);
            yield return WalkTo(startingPosition, .35f);
            Assert.Greater(minimumWalkMeters, 0);
            Assert.GreaterOrEqual(walkedMeters, minimumWalkMeters - .75,
                "actual walked path covers the observed outbound distance twice, allowing only the declared .35+.4m home stopping bound");

            input.BuildMenuPressed = true; yield return Tick(); input.BuildMenuPressed = false;
            Assert.IsTrue(build.MenuOpen);
            yield return PlaceWithInput(BuildingKind.Extractor, 1, -14, 18);
            yield return PlaceWithInput(BuildingKind.Turret, 2, 0, 25);
            yield return PlaceWithInput(BuildingKind.Turret, 2, 14, 18);
            yield return PlaceWithInput(BuildingKind.Turret, 2, -25, 7);
            Assert.AreEqual(5, Building.All.Count);
            Assert.AreEqual(new ResourceCost(90, 40), gm.Wallet.Balance, "3 turrets + T1 extractor = 80W220O, paid through actual input");
            input.NumberPressed = 3; yield return Tick(); input.NumberPressed = 0;
            Assert.AreEqual(BuildTool.Wire, build.Tool);
            yield return ConnectWithInput(gm.Headquarters, placed[0]);
            yield return ConnectWithInput(gm.Headquarters, placed[1]);
            yield return ConnectWithInput(gm.Headquarters, placed[2]);
            yield return ConnectWithInput(placed[0], placed[3]);
            Assert.AreEqual(4, gm.Power.Links.Count);
            int savedWireWood = 0;
            foreach (PowerNetwork.Link link in gm.Power.Links) savedWireWood += link.Cost;
            Assert.AreEqual(new ResourceCost(90 - savedWireWood, 40), gm.Wallet.Balance, "sum the actual paid anchors, including heights");
            for (int i = 1; i < placed.Count; i++) Assert.AreEqual(1, placed[i].PowerSatisfaction, 1e-6);
            Assert.AreEqual(50, gm.Headquarters.Grid.Production, .001);
            Assert.AreEqual(36, gm.Headquarters.Grid.Consumption, .001);
            Assert.AreEqual(0, player.GetComponent<PistolWeapon>().ShotsFired, "all construction clicks were consumed by the build tool");
            Metric.Log("[P5S8FLOW] base ready t=" + F(gm.PlayTime) + " wallet=" + gm.Wallet.Balance
                + " walked=" + F(walkedMeters) + "m frames=" + walkedFrames + " paid=" + debitWood + "W/" + debitOre
                + "O production50 consumption36; wire lengths/costs logged separately");
            input.BuildMenuPressed = true; yield return Tick(); input.BuildMenuPressed = false;
            Assert.IsFalse(build.MenuOpen);
            yield return ExpandWithEarnedResources();
            yield return AimAt(() => gm.Headquarters.HitPosition);

            for (int key = 0; key < 6; key++)
            {
                input.TimeScaleStepPressed = 1; yield return Tick();
                input.TimeScaleStepPressed = 0; yield return Tick();
            }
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
                // This reduces rendering overhead, not the 30-minute duration or the 300s wall-clock test limit.
                Time.captureDeltaTime = (float)Math.Min(2 * FrameSeconds, Math.Max(.000001, (1800 - gm.PlayTime) / gm.Sim.Multiplier));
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

        IEnumerator ExpandWithEarnedResources()
        {
            // R1's fixed three-turret opening lost the planet at 1703.433s. Preserve that evidence,
            // the opening, seed0 and every survival assertion; extend only the player's paid strategy.
            // The corridor passes between the existing turrets before entering the unchanged forest.
            yield return WalkTo(OffsetHome(7, 10), .35f);
            yield return WalkTo(OffsetHome(7, 40), .35f);
            ResourceCost beforeGather = gm.Wallet.Balance;
            for (int harvest = 0; harvest < 16; harvest++) yield return HarvestOne(ResourceKind.Ore);
            Assert.AreEqual(beforeGather + new ResourceCost(0, 160), gm.Wallet.Balance);
            yield return WalkTo(OffsetHome(7, 40), .35f);
            yield return WalkTo(OffsetHome(7, 10), .35f);
            yield return WalkTo(startingPosition, .35f);
            Assert.AreEqual(200, gm.Wallet.Ore, "the expansion is affordable from actual mining, with no reserve");

            ResourceCost beforeBuild = gm.Wallet.Balance;
            input.BuildMenuPressed = true; yield return Tick(); input.BuildMenuPressed = false;
            yield return PlaceWithInput(BuildingKind.Extractor, 1, 14, -5);
            yield return PlaceWithInput(BuildingKind.MissileLauncher, 4, 14, 7);
            yield return PlaceWithInput(BuildingKind.Radar, 7, -14, -5);
            Assert.AreEqual(8, Building.All.Count);
            Assert.AreEqual(beforeBuild - new ResourceCost(70, 200), gm.Wallet.Balance);
            input.NumberPressed = 3; yield return Tick(); input.NumberPressed = 0;
            yield return ConnectWithInput(placed[0], placed[4]);
            yield return ConnectWithInput(placed[4], placed[5]);
            yield return ConnectWithInput(placed[4], placed[6]);
            Assert.AreEqual(7, gm.Power.Links.Count);
            int allWireWood = 0;
            foreach (PowerNetwork.Link link in gm.Power.Links) allWireWood += link.Cost;
            Assert.AreEqual(new ResourceCost(20 - allWireWood, 0), gm.Wallet.Balance);
            Assert.AreEqual(60, gm.Headquarters.Grid.Consumption, .001);
            Assert.AreEqual(20 + 60 * gm.Planet.Life / gm.Planet.MaxLife, gm.Headquarters.Grid.Production, .001);
            Assert.Greater(placed[5].PowerSatisfaction, 0);
            Assert.Greater(placed[6].PowerSatisfaction, 0);
            input.BuildMenuPressed = true; yield return Tick(); input.BuildMenuPressed = false;
            yield return WalkTo(OffsetHome(2, 9), .35f);
            var launcher = (MissileLauncher)placed[5];
            yield return AimAt(() => launcher.HitPosition);
            Assert.AreSame(launcher, interactor.AimedBuilding);
            for (int press = 0; press < 2; press++)
            {
                input.TargetModePressed = true; yield return Tick();
                input.TargetModePressed = false; yield return Tick();
            }
            Assert.AreEqual(TurretTargetMode.EarliestImpact, launcher.TargetMode);
            Assert.AreEqual(0, player.GetComponent<PistolWeapon>().ShotsFired);
            yield return WalkTo(startingPosition, .35f);
            Metric.Log("[P5S8FLOW] earned expansion ready t=" + F(gm.PlayTime) + " wallet=" + gm.Wallet.Balance
                + "; actual ore harvests+16, addedT1/Missile/Radar, allWireWood=" + allWireWood
                + "; production=" + F(gm.Headquarters.Grid.Production) + " consumption60, actual T twice MeteorFirst; defaults retained");
        }

        IEnumerator Tick()
        {
            yield return null;
            if (gm == null) yield break;
            CheckLedger();
            while (nextMinute <= 30 && gm.PlayTime + .0001 >= nextMinute * 60)
            { Record(nextMinute); nextMinute += 5; }
            if (gm.State != GameState.Playing)
            {
                Record(-1); SaveRows();
                Assert.Fail("Default flow ended at " + F(gm.PlayTime) + "s: " + gm.EndReason + ". Actual partial rows saved; no balance override.");
            }
        }

        IEnumerator HarvestOne(ResourceKind kind)
        {
            var cells = new List<ChunkId>(); var nodes = new List<ResourceNode>();
            ResourceMath.CellsInCap(home, 300.0 / gm.Planet.Radius, gm.Config.resources.cellDepth, cells);
            ResourceNode selected = default; double best = double.PositiveInfinity;
            foreach (ChunkId cell in cells)
            {
                gm.Resources.GetNodes(gm.Planet, cell, nodes);
                foreach (ResourceNode node in nodes)
                {
                    if (node.Kind != kind || !gm.Resources.IsAvailable(new ResourceHandle(gm.Planet, node.Id))) continue;
                    Vector3 heading = Vector3.ProjectOnPlane(node.LocalDirection, home).normalized;
                    if (Vector3.Dot(heading, homeForward) < .7f) continue; // walk out and back on the HQ exit side
                    double distance = SurfaceDistance(LocalPlayerDirection(), node.LocalDirection);
                    if (distance < best) { selected = node; best = distance; }
                }
            }
            Assert.IsFalse(double.IsPositiveInfinity(best), "default seed has an available " + kind + " within the front 300m cap");
            yield return WalkTo(selected.LocalDirection, 3.5f);
            minimumWalkMeters = Math.Max(minimumWalkMeters, 2 * SurfaceDistance(startingPosition, LocalPlayerDirection()));
            yield return AimAt(() => WorldPoint(selected.LocalDirection, selected.Height * .5f));
            ResourceHandle handle = new ResourceHandle(gm.Planet, selected.Id);
            for (int frame = 0; frame < 20 && !gm.Resources.TryPick(rig.AimRay, gm.Config.resources.gatherRange, out _); frame++) yield return Tick();
            Assert.IsTrue(gm.Resources.TryPick(rig.AimRay, gm.Config.resources.gatherRange, out ResourceHit hit));
            Assert.AreEqual(handle, hit.Handle, "actual loaded resource picking ray selects the walked-to node");
            ResourceCost before = gm.Wallet.Balance;
            int collected = gm.Stats.ResourcesCollected;
            input.NumberPressed = 2; yield return Tick(); input.NumberPressed = 0;
            Assert.AreEqual(HeldTool.Gather, gathering.Tool);
            input.FireHeld = true;
            for (int frame = 0; frame < 180 && gathering.Progress < .25f; frame++) yield return Tick();
            Assert.IsTrue(gathering.Holding); Assert.AreEqual(before, gm.Wallet.Balance);
            for (int frame = 0; frame < 180 && gm.Wallet.Balance == before; frame++) yield return Tick();
            input.FireHeld = false;
            ResourceCost expected = kind == ResourceKind.Wood ? new ResourceCost(20, 0) : new ResourceCost(0, 10);
            Assert.AreEqual(before + expected, gm.Wallet.Balance);
            Assert.AreEqual(collected + expected.Total, gm.Stats.ResourcesCollected);
            Metric.Log("[P5S8FLOW] real harvest " + kind + " node=" + selected.Id + " t=" + F(gm.PlayTime)
                + " before=" + before + " after=" + gm.Wallet.Balance + " walkRange=" + F(best));
            yield return Tick();
        }

        IEnumerator WalkTo(Vector3 destination, float stop)
        {
            for (int frame = 0; frame < 4500; frame++)
            {
                double distance = SurfaceDistance(LocalPlayerDirection(), destination);
                if (distance <= stop) break;
                Vector3 point = WorldPoint(destination, gm.Config.player.eyeHeight);
                Vector3 delta = Vector3.ProjectOnPlane(point - player.transform.position, player.Up).normalized;
                float yaw = Vector3.SignedAngle(player.transform.forward, delta, player.Up);
                input.Look = new Vector2(Mathf.Clamp(yaw, -12, 12) / gm.Config.player.mouseSensitivity, 0);
                input.Move = Mathf.Abs(yaw) < 35 ? new Vector2(0, Mathf.Clamp01((float)(distance - stop) * 3)) : Vector2.zero;
                Vector3 previous = LocalPlayerDirection();
                yield return Tick();
                walkedMeters += SurfaceDistance(previous, LocalPlayerDirection()); walkedFrames++;
            }
            input.Move = input.Look = Vector2.zero;
            for (int settle = 0; settle < 12; settle++) yield return Tick();
            Assert.LessOrEqual(SurfaceDistance(LocalPlayerDirection(), destination), stop + .4, "actual WASD walk reached its declared stopping distance");
        }

        IEnumerator AimAt(Func<Vector3> point)
        {
            for (int frame = 0; frame < 6; frame++) { SetLook(point()); yield return Tick(); }
            input.Look = Vector2.zero;
            yield return Tick(); yield return Tick();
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
