using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 2단계 샌드박스(F7) 소환 로직: 적 · 우주선 · 둥지를 놓는 수량 · 간격 · 체력 · 공격력 덮어쓰기, 침공선의 하강 → 착륙 → 하차, 막힌 착륙지 거부,
    /// 소환물 지우기(자연 생성분은 남김), 자연 생성 스위치와 플레이어 무적, 자동 측정 잠금과 복구. 운석은 <see cref="Phase9SandboxMeteorPlayTests"/>.
    /// </summary>
    public sealed class Phase9SandboxSpawnPlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();

        static void StillPlanet(GameConfig c) => c.planet.rotationSpeedDeg = 0;
        SandboxSpot Spot(Vector3 direction) => world.Gm.Sandbox.SpotFromMap(world.Planet, direction);

        [Test]
        public void P12NativeTiers_UseTheNestDeadlineAndGiveEveryMemberOfTheCohortAnEligibleTier()
        {
            world = TestWorld.Create(c =>
            {
                StillPlanet(c);
                c.nest.rings = new[] { new NestRingConfig(1050f, 1) };
                c.nest.firstSpawnDelay = 0f;
                c.nest.spawnIntervals = new[] { 480f };
                c.nest.groupSizes = new[] { 2 };
                c.nest.populationCaps = new[] { 10 };
                c.enemy.nativeTiers.afterSpider = new[] { 0f, 1f, 0f, 0f };
            }, withHeadquarters: true, withEnemies: true);
            GameManager gm = world.Gm;
            Assert.AreEqual(1, gm.Enemies.NestCount);
            gm.Enemies.SimStep(479f);
            Assert.AreEqual(2, Enemy.Active.Count);
            Assert.AreEqual(NativeEnemyTier.Hatchling, Enemy.Active[0].NativeTier);
            Assert.AreEqual(NativeEnemyTier.Hatchling, Enemy.Active[1].NativeTier);
            gm.Enemies.SimStep(1f);
            Assert.AreEqual(4, Enemy.Active.Count);
            Assert.AreEqual(NativeEnemyTier.Spider, Enemy.Active[2].NativeTier);
            Assert.AreEqual(NativeEnemyTier.Spider, Enemy.Active[3].NativeTier);
            Assert.AreEqual(4, gm.Stats.NativeEnemiesSpawned);
        }

        [Test]
        public void P12Sandbox_SpawnsEveryNativeTierAndScalesOnlyTheExistingSpiderVisuals()
        {
            world = TestWorld.Create(StillPlanet, withHeadquarters: true);
            SandboxSpot spot = Spot(Vector3.right);
            GameManager gm = world.Gm;
            SandboxActor[] actors = { SandboxActor.Hatchling, SandboxActor.Spider, SandboxActor.Insect, SandboxActor.GiantSpider };
            float[] health = { 120, 750, 1125, 2500 };
            for (int i = 0; i < actors.Length; i++)
            {
                Assert.AreEqual(1, gm.Sandbox.SpawnActors(actors[i], 1, spot, null, null).Count);
                Assert.AreEqual((NativeEnemyTier)i, Enemy.Active[i].NativeTier);
                Assert.AreEqual(health[i], Enemy.Active[i].Health);
                Assert.AreEqual(gm.Config.nav.agentRadius, Enemy.Active[i].HitRadius, .001f);
            }
            foreach (int variant in new[] { 0, 3 })
            {
                Enemy enemy = Enemy.Active[variant];
                Transform visual = enemy.transform.Find("Native visual");
                Assert.IsNotNull(visual);
                NativeTierConfig cfg = gm.Config.enemy.nativeTiers;
                Assert.AreEqual(variant == 0 ? cfg.hatchlingScale : cfg.giantScale, visual.localScale.x);
                var block = new MaterialPropertyBlock();
                visual.GetChild(0).GetComponent<Renderer>().GetPropertyBlock(block);
                int colorProperty = Shader.PropertyToID("_BaseColor");
                // Unity converts colors to linear storage and back when reading a property block.
                var expected = new MaterialPropertyBlock();
                expected.SetColor(colorProperty, variant == 0 ? cfg.hatchlingColor : cfg.giantColor);
                Assert.AreEqual(expected.GetColor(colorProperty), block.GetColor(colorProperty));
            }
            Assert.AreEqual(4, gm.Stats.NativeEnemiesSpawned);
        }

        [Test]
        public void P12Sandbox_DefenseButtonsReproduceTheBotsGeometryAndWiringWithoutChargingTheWallet()
        {
            world = TestWorld.Create(StillPlanet, withPlayer: true, withHeadquarters: true);
            GameManager gm = world.Gm;
            Headquarters hq = gm.Headquarters;
            Assert.IsTrue(gm.SandboxUi.Open());
            ResourceCost initial = gm.Wallet.Balance;
            gm.SandboxUi.DefenseButtons[(int)SandboxDefensePreset.Basic].onClick.Invoke();
            Assert.AreEqual(6, Building.All.Count, gm.Sandbox.LastMessage);
            Assert.AreEqual(5, gm.Power.Links.Count);
            BuildingKind[] kinds = { BuildingKind.Extractor, BuildingKind.Turret, BuildingKind.Turret, BuildingKind.Radar, BuildingKind.MissileLauncher };
            Vector2[] offsets = { new Vector2(-14, 18), new Vector2(0, 25), new Vector2(14, 18), new Vector2(-14, -5), new Vector2(14, 7) };
            Vector3 up = gm.Planet.UpAt(hq.transform.position);
            Vector3 forward = Vector3.ProjectOnPlane(gm.HeadquartersExitDirection(), up).normalized;
            Vector3 right = Vector3.Cross(up, forward);
            for (int i = 0; i < kinds.Length; i++)
            {
                Building current = Building.All[i + 1];
                Assert.AreEqual(kinds[i], current.Kind);
                Vector3 tangent = Vector3.ProjectOnPlane(current.transform.position - hq.transform.position, up);
                Assert.AreEqual(offsets[i].x, Vector3.Dot(tangent, right), .02f);
                Assert.AreEqual(offsets[i].y, Vector3.Dot(tangent, forward), .02f);
                Assert.IsTrue(gm.Power.IsLinked(i < 3 ? hq : Building.All[1], current));
                Assert.IsTrue(current.InstallPaid.HasValue);
                Assert.AreEqual(default(ResourceCost), current.InstallPaid.Value);
            }
            Assert.AreEqual(50, hq.Grid.Production, .001);
            Assert.AreEqual(48, hq.Grid.Consumption, .001);
            gm.SandboxUi.DefenseButtons[(int)SandboxDefensePreset.OneTurret].onClick.Invoke();
            Assert.AreEqual(3, Building.All.Count);
            Assert.AreEqual(2, gm.Power.Links.Count);
            Assert.AreEqual(12, hq.Grid.Consumption, .001);
            gm.SandboxUi.DefenseButtons[(int)SandboxDefensePreset.None].onClick.Invoke();
            Assert.AreEqual(1, Building.All.Count);
            Assert.AreSame(hq, Building.All[0]);
            Assert.Zero(gm.Power.Links.Count);
            Assert.AreEqual(initial, gm.Wallet.Balance);
            Assert.IsFalse(gm.Dev.InfiniteResourcesEnabled);
            gm.Dev.LockForAutomation();
            Assert.Zero(gm.Sandbox.ApplyDefensePreset(SandboxDefensePreset.Basic).Count);
            Assert.AreEqual(1, Building.All.Count);
        }

        [Test]
        public void LockedForAutomation_RefusesEveryEntryPoint_AndRestoresOnlyWhatTheSandboxSwitchedOff()
        {
            world = TestWorld.Create(c => { StillPlanet(c); c.invasion.initialChance = 1; c.invasion.maxChance = 1; },
                withWaves: true, withEnemies: true, withInvasions: true, withHeadquarters: true);
            GameManager gm = world.Gm;
            Assert.IsTrue(gm.Sandbox.Allowed, "잠그기 전에는 샌드박스를 쓸 수 있다 (양성 대조)");
            gm.Invasions.Running = false;                                                    // 자동 흐름 시험이 따로 꺼 둔 것
            Assert.IsTrue(gm.Dev.TrySetNaturalSpawn(SandboxSwitch.NativeSpawns, false));     // 샌드박스가 끈 것
            Assert.IsTrue(gm.Dev.TrySetNaturalSpawn(SandboxSwitch.InvasionSpawns, false));   // 이미 꺼져 있던 것: 샌드박스가 끈 것으로 기억하지 않는다
            Assert.IsTrue(gm.Dev.TrySetPlayerInvincible(true));
            Assert.IsFalse(gm.Enemies.Running); Assert.IsTrue(gm.Dev.PlayerInvincible);
            gm.Dev.LockForAutomation();
            Assert.IsTrue(gm.Enemies.Running, "샌드박스가 끈 토착 생성은 되살아난다");
            Assert.IsFalse(gm.Invasions.Running, "시험이 따로 꺼 둔 침공은 그대로다");
            Assert.IsTrue(gm.Waves.Running);
            Assert.IsFalse(gm.Dev.PlayerInvincible);
            Assert.IsFalse(gm.Sandbox.Allowed);
            SandboxSpot spot = Spot(Vector3.up);
            Assert.AreEqual(0, gm.Sandbox.SpawnActors(SandboxActor.Spider, 1, spot, null, null).Count);
            Assert.AreEqual(0, gm.Sandbox.QueueMeteor(MeteorSize.Small, null, null, spot, null, null).Count);
            Assert.AreEqual(0, gm.Sandbox.SpawnMeteorNow(MeteorSize.Small, null, null, spot, null, null).Count);
            Assert.AreEqual(0, gm.Sandbox.ClearSpawned());
            Assert.IsFalse(gm.Dev.TrySetNaturalSpawn(SandboxSwitch.NativeSpawns, false)); Assert.IsTrue(gm.Enemies.Running);
            Assert.IsFalse(gm.Dev.TrySetPlayerInvincible(true));
            Assert.IsFalse(gm.SandboxUi.Open());
            Assert.AreEqual(0, Enemy.Active.Count); Assert.AreEqual(0, Meteor.Active.Count);
        }

        [TestCase(SandboxActor.Spider, EnemyKind.Spider)]
        [TestCase(SandboxActor.Insect, EnemyKind.Insect)]
        [TestCase(SandboxActor.Robot, EnemyKind.Robot)]
        [TestCase(SandboxActor.Drone, EnemyKind.Drone)]
        public void Enemies_AreSpawnedWithTheCountSpacingAndOverrides_AndTheConfigStaysUntouched(SandboxActor actor, EnemyKind kind)
        {
            world = TestWorld.Create(StillPlanet);
            float defaultHp = world.Config.enemy.Get(kind).hitPoints, defaultDamage = world.Config.enemy.Get(kind).damage;
            SandboxResult result = world.Gm.Sandbox.SpawnActors(actor, 7, Spot(Vector3.up), 777f, 4.5f);
            Assert.AreEqual(7, result.Count, result.Message);
            Assert.AreEqual(7, Enemy.Active.Count);
            foreach (Enemy enemy in Enemy.Active)
            {
                Assert.IsTrue(enemy.SandboxSpawned); Assert.AreEqual(kind, enemy.Archetype);
                Assert.AreEqual(777f, enemy.MaxHealth); Assert.AreEqual(777f, enemy.Health);
            }
            float closest = float.MaxValue;
            for (int i = 0; i < Enemy.Active.Count; i++)
                for (int j = i + 1; j < Enemy.Active.Count; j++)
                    closest = Mathf.Min(closest, SurfaceNav.ArcDistance(Enemy.Active[i].Mover.LocalDirection, Enemy.Active[j].Mover.LocalDirection, world.Planet.Radius));
            Assert.GreaterOrEqual(closest, SandboxMath.SpawnSpacingMeters * .99f, "7마리가 서로 겹치지 않게 펼쳐진다");
            Assert.AreEqual(defaultHp, world.Config.enemy.Get(kind).hitPoints, "설정 값은 건드리지 않는다");
            Assert.AreEqual(defaultDamage, world.Config.enemy.Get(kind).damage);
            // 덮어쓰지 않으면 설정 값 그대로 (양성 대조)
            world.Gm.Sandbox.ClearSpawned();
            Assert.AreEqual(0, Enemy.Active.Count);
            world.Gm.Sandbox.SpawnActors(actor, 1, Spot(Vector3.up), null, null);
            Assert.AreEqual(defaultHp, Enemy.Active[0].MaxHealth);
        }

        [Test]
        public void TheOverriddenDamage_IsWhatTheEnemyDeals_AndTheDefaultIsWhatItDealsWithoutOne()
        {
            world = TestWorld.Create(StillPlanet);
            WirePole target = world.SpawnWirePole(Vector3.up);
            float defaultDamage = world.Config.enemy.Get(EnemyKind.Robot).damage;
            Assert.AreNotEqual(4.5f, defaultDamage, "구성: 덮어쓴 값이 기본값과 달라야 의미가 있다");
            float Attack(float? damage)
            {
                world.Gm.Sandbox.ClearSpawned();
                SandboxResult result = world.Gm.Sandbox.SpawnActors(SandboxActor.Robot, 1, Spot(world.Offset(Vector3.up, 20, Vector3.forward)), null, damage);
                Assert.AreEqual(1, result.Count, result.Message);
                Enemy enemy = Enemy.Active[0];
                var traces = new List<EnemyAttackTrace>(); enemy.AttackTrace = traces.Add;
                float before = target.HitPoints;
                for (int i = 0; i < 400 && enemy.AttackCount == 0; i++) enemy.SimStep(.0625f);
                Assert.AreEqual(1, enemy.AttackCount, "로봇이 건물에 닿아 한 번 공격했다");
                Assert.AreEqual(before - traces[0].RequestedDamage, target.HitPoints, .0001f);
                return traces[0].RequestedDamage;
            }
            Assert.AreEqual(4.5f, Attack(4.5f), .0001f);
            Assert.AreEqual(defaultDamage, Attack(null), .0001f);
        }

        [Test]
        public void TheActiveEnemyLimit_ReportsAPartialSpawn()
        {
            world = TestWorld.Create(c => { StillPlanet(c); c.enemy.maxActive = 3; });
            SandboxResult result = world.Gm.Sandbox.SpawnActors(SandboxActor.Spider, 5, Spot(Vector3.up), null, null);
            Assert.AreEqual(3, result.Count); Assert.AreEqual(3, Enemy.Active.Count);
            StringAssert.Contains("3마리만", result.Message);
            SandboxResult none = world.Gm.Sandbox.SpawnActors(SandboxActor.Spider, 1, Spot(Vector3.up), null, null);
            Assert.AreEqual(0, none.Count); StringAssert.Contains("더 놓을 수 없습니다", none.Message);
        }

        [Test]
        public void AnInvasionShip_DescendsLandsAndUnloads_WithTheHullAndTroopDamageOverrides()
        {
            world = TestWorld.Create(StillPlanet);
            WirePole target = world.SpawnWirePole(world.Offset(Vector3.up, 30, Vector3.forward)); // 착륙지(위쪽 끝)에서 30m: 착륙을 막지 않는다
            SandboxResult result = world.Gm.Sandbox.SpawnActors(SandboxActor.InvasionShip, 1, Spot(Vector3.up), 500f, 3.25f);
            Assert.AreEqual(1, result.Count, result.Message);
            InvasionShip ship = InvasionShip.Active[0];
            Assert.IsTrue(ship.SandboxSpawned); Assert.AreEqual(500f, ship.MaxHealth); Assert.AreEqual(500f, ship.Health);
            Assert.AreEqual(3, ship.RemainingTroops, "자연 첫 침공과 같은 구성: 로봇 2 + 드론 1");
            ship.TakeDamage(499f);
            Assert.IsTrue(ship.IsAlive); Assert.AreEqual(1f, ship.Health, .001f, "하강 중에는 일반 무기로 선체에 피해를 준다");
            ship.SimStep(49.5f);
            Assert.AreEqual(InvasionShipState.Descending, ship.State);
            ship.SimStep(.5f);
            Assert.AreEqual(InvasionShipState.Landed, ship.State, "하강 → 착륙 흐름은 그대로 (50초)");
            ship.SimStep(5f);
            Assert.AreEqual(3, ship.DeployedCount); Assert.AreEqual(0, ship.SuppressedCount);
            Assert.AreEqual(3, Enemy.Active.Count);
            var traces = new List<EnemyAttackTrace>();
            foreach (Enemy trooper in Enemy.Active) { Assert.IsTrue(trooper.SandboxSpawned, "내려놓은 병력도 샌드박스 표식을 이어받는다"); trooper.AttackTrace = traces.Add; }
            for (int i = 0; i < 800 && traces.Count == 0; i++) foreach (Enemy trooper in Enemy.Active.ToArray()) trooper.SimStep(.0625f);
            Assert.Greater(traces.Count, 0, "병력이 건물을 공격했다");
            foreach (EnemyAttackTrace trace in traces) Assert.AreEqual(3.25f, trace.RequestedDamage, .0001f, "병력의 공격력 = 소환 때 넣은 값");
            Assert.AreSame(target, traces[0].Target);
        }

        [Test]
        public void ABlockedLandingSite_IsRefusedBeforeTheShipIsMade()
        {
            world = TestWorld.Create(StillPlanet);
            world.SpawnWirePole(Vector3.up);
            SandboxResult blocked = world.Gm.Sandbox.SpawnActors(SandboxActor.InvasionShip, 1, Spot(Vector3.up), null, null);
            Assert.AreEqual(0, blocked.Count); StringAssert.Contains("착륙 지점이 막혀", blocked.Message);
            Assert.AreEqual(0, InvasionShip.Active.Count);
            SandboxResult free = world.Gm.Sandbox.SpawnActors(SandboxActor.InvasionShip, 1, Spot(world.Offset(Vector3.up, 200, Vector3.forward)), null, null);
            Assert.AreEqual(1, free.Count, free.Message);
        }

        [Test]
        public void Nests_AreInertTargets_NotRegisteredWithTheDirector_AndAreDiscoverable()
        {
            world = TestWorld.Create(c => { StillPlanet(c); c.nest.rings = new NestRingConfig[0]; c.nest.count = 1; c.nest.minHeadquartersDistance = 0; c.nest.minSpacing = 0; }, withEnemies: true);
            int naturalNests = Nest.Active.Count, scheduled = world.Gm.Enemies.NestCount;
            SandboxResult result = world.Gm.Sandbox.SpawnActors(SandboxActor.Nest, 2, Spot(world.Offset(Vector3.up, 300, Vector3.right)), 123f, null);
            Assert.AreEqual(2, result.Count, result.Message);
            Assert.AreEqual(naturalNests + 2, Nest.Active.Count);
            Assert.AreEqual(scheduled, world.Gm.Enemies.NestCount, "번식 스케줄에 등록되지 않는다");
            int sandbox = 0;
            foreach (Nest nest in Nest.Active)
            {
                if (!nest.SandboxSpawned) continue;
                sandbox++;
                Assert.AreEqual(123f, nest.MaxHealth); Assert.AreEqual(123f, nest.Health); Assert.IsTrue(nest.IsDiscovered);
            }
            Assert.AreEqual(2, sandbox);
            Assert.AreEqual(2, world.Gm.Sandbox.ClearSpawned());
            Assert.AreEqual(naturalNests, Nest.Active.Count, "지우기는 샌드박스 둥지만 지운다");
        }

        [Test]
        public void ClearSpawned_RemovesOnlyWhatTheSandboxMade_WithoutStatsOrRewards()
        {
            world = TestWorld.Create(StillPlanet);
            GameManager gm = world.Gm;
            Enemy natural = Enemy.Spawn(gm, EnemyKind.Spider, world.Planet, world.Offset(Vector3.up, 100, Vector3.forward));
            Meteor naturalMeteor = world.SpawnMeteor(MeteorSize.Small, world.Planet.Center + Vector3.up * (world.Planet.Radius + 500f));
            Assert.IsNotNull(natural); Assert.IsNotNull(naturalMeteor);
            gm.Sandbox.SpawnActors(SandboxActor.Robot, 3, Spot(Vector3.up), null, null);
            gm.Sandbox.SpawnActors(SandboxActor.InvasionShip, 1, Spot(world.Offset(Vector3.up, 200, Vector3.right)), null, null);
            Assert.AreEqual(1, gm.Sandbox.SpawnMeteorNow(MeteorSize.Medium, null, 20f, Spot(world.Offset(Vector3.up, 400, Vector3.back)), null, null).Count);
            int shotDown = gm.Stats.MeteorsShotDown; ResourceCost balance = gm.Wallet.Balance; int debris = Debris.All.Count;
            Assert.AreEqual(1 + 3, Enemy.Active.Count); Assert.AreEqual(2, Meteor.Active.Count); Assert.AreEqual(1, InvasionShip.Active.Count);
            int cleared = gm.Sandbox.ClearSpawned();
            Assert.AreEqual(3 + 1 + 1, cleared, "적 3 + 우주선 1 + 운석 1");
            Assert.AreEqual(1, Enemy.Active.Count); Assert.AreSame(natural, Enemy.Active[0]);
            Assert.AreEqual(1, Meteor.Active.Count); Assert.AreSame(naturalMeteor, Meteor.Active[0]);
            Assert.AreEqual(0, InvasionShip.Active.Count);
            Assert.AreEqual(shotDown, gm.Stats.MeteorsShotDown, "지우기는 격추 통계를 올리지 않는다");
            Assert.AreEqual(balance, gm.Wallet.Balance); Assert.AreEqual(debris, Debris.All.Count, "광석 · 파편 보상이 없다");
            Assert.AreEqual(0, gm.Sandbox.ClearSpawned());
        }

        [Test]
        public void PlayerInvincibility_BlocksDamage_AndTheSwitchGivesTheDamageBack()
        {
            world = TestWorld.Create(StillPlanet, withPlayer: true);
            PlayerHealth health = world.Gm.PlayerHealth;
            float full = health.HitPoints;
            health.TakeHit(10f);
            Assert.AreEqual(full - 10f, health.HitPoints, .001f, "무적 전에는 피해를 받는다 (양성 대조)");
            double damageTaken = world.Gm.Stats.PlayerDamageTaken;
            Assert.IsTrue(world.Gm.Dev.TrySetPlayerInvincible(true));
            health.TakeHit(25f);
            Assert.AreEqual(full - 10f, health.HitPoints, .001f); Assert.AreEqual(damageTaken, world.Gm.Stats.PlayerDamageTaken);
            Assert.IsTrue(health.IsAlive);
            health.TakeHit(float.MaxValue / 4f);
            Assert.IsTrue(health.IsAlive, "치명적인 피해도 막는다");
            Assert.IsTrue(world.Gm.Dev.TrySetPlayerInvincible(false));
            health.TakeHit(10f);
            Assert.AreEqual(full - 20f, health.HitPoints, .001f);
        }

        [Test]
        public void TheInvasionSwitch_FreezesTheDirectorsClock_AndResumesWhereItStopped()
        {
            world = TestWorld.Create(c => { StillPlanet(c); c.invasion.initialChance = 1; c.invasion.maxChance = 1; }, withHeadquarters: true, withInvasions: true);
            GameManager gm = world.Gm;
            gm.Invasions.SimStep(599);
            Assert.AreEqual(0, gm.Invasions.AttemptCount);
            Assert.IsTrue(gm.Dev.TrySetNaturalSpawn(SandboxSwitch.InvasionSpawns, false));
            Assert.IsFalse(gm.Dev.NaturalSpawnEnabled(SandboxSwitch.InvasionSpawns));
            gm.Invasions.SimStep(1000);
            Assert.AreEqual(0, gm.Invasions.AttemptCount); Assert.AreEqual(0, InvasionShip.Active.Count, "꺼 두면 새 침공이 없다");
            Assert.IsTrue(gm.Dev.TrySetNaturalSpawn(SandboxSwitch.InvasionSpawns, true));
            gm.Invasions.SimStep(1);
            Assert.AreEqual(1, gm.Invasions.AttemptCount, "켜면 멈췄던 시계에서 이어진다 (한꺼번에 몰려 나오지 않는다)");
            Assert.AreEqual(1, InvasionShip.Active.Count);
        }

        [Test]
        public void TheNativeSwitch_FreezesTheNestClock_AndResumesWhereItStopped()
        {
            world = TestWorld.Create(c =>
            {
                StillPlanet(c);
                c.nest.rings = new NestRingConfig[0]; c.nest.count = 1; c.nest.minHeadquartersDistance = 0; c.nest.minSpacing = 0;
                c.nest.firstSpawnDelay = 2; c.nest.stageSeconds = 4;
                c.nest.spawnIntervals = new[] { 2f, 1f }; c.nest.groupSizes = new[] { 1, 2 }; c.nest.populationCaps = new[] { 99, 99 };
            }, withEnemies: true);
            GameManager gm = world.Gm;
            Assert.IsTrue(gm.Dev.TrySetNaturalSpawn(SandboxSwitch.NativeSpawns, false));
            gm.Enemies.SimStep(100);
            Assert.AreEqual(0, gm.Enemies.SpawnedCount); Assert.AreEqual(0, Enemy.Active.Count); Assert.AreEqual(0.0, gm.Enemies.ElapsedSeconds);
            Assert.IsTrue(gm.Dev.TrySetNaturalSpawn(SandboxSwitch.NativeSpawns, true));
            gm.Enemies.SimStep(5);
            Assert.AreEqual(5, gm.Enemies.SpawnedCount, "켠 뒤에는 처음부터 켜 둔 것과 같다 (t2:1, t4:2, t5:2)");
        }

        [Test]
        public void TheMeteorEventSwitch_FreezesTheWaveClock_AndNeverRevivesAfterGameOver()
        {
            world = TestWorld.Create(c =>
            {
                StillPlanet(c);
                c.wave.firstEventDelayMin = c.wave.firstEventDelayMax = 10f; c.wave.eventIntervalMin = c.wave.eventIntervalMax = 20f;
                c.wave.spawnSpreadSeconds = 0f; c.wave.eventMeteorMin = c.wave.eventMeteorMax = 1; c.wave.eventMeteorGrowth = 0;
            }, withWaves: true);
            GameManager gm = world.Gm; WaveManager waves = gm.Waves;
            Assert.IsTrue(gm.Dev.TrySetNaturalSpawn(SandboxSwitch.MeteorEvents, false));
            for (int i = 0; i < 600; i++) { gm.AdvancePlayTime(.1f); waves.Tick(.1f); }
            Assert.AreEqual(0, waves.WaveNumber, "60초가 지나도 꺼 두면 이벤트가 없다"); Assert.AreEqual(10f, waves.TimeToNextWave, 1e-3f);
            Assert.IsTrue(gm.Dev.TrySetNaturalSpawn(SandboxSwitch.MeteorEvents, true));
            for (int i = 0; i < 90; i++) { gm.AdvancePlayTime(.1f); waves.Tick(.1f); }
            Assert.AreEqual(0, waves.WaveNumber, "켠 뒤 9초: 멈췄던 시계라 아직 10초가 안 됐다");
            for (int i = 0; i < 20; i++) { gm.AdvancePlayTime(.1f); waves.Tick(.1f); }
            Assert.AreEqual(1, waves.WaveNumber);
            // 게임 오버 뒤에는 스위치가 아무것도 되살리지 못한다
            gm.EndGame(GameOverReason.PlanetDestroyed);
            Assert.IsFalse(waves.Running);
            Assert.IsFalse(gm.Dev.TrySetNaturalSpawn(SandboxSwitch.MeteorEvents, true));
            Assert.IsFalse(waves.Running);
        }
    }
}
