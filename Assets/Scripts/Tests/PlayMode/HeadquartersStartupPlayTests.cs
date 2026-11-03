using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    public sealed class HeadquartersStartupPlayTests
    {
        TestWorld world;

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            GameInput.ResetToDevice();
            world?.Dispose(); world = null;
            yield return GameSceneDecor.UnloadGameScene();
        }

        static IEnumerator LoadDefaultScene()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            GameSceneDecor.StopCombat(GameManager.Instance);
#else
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator LegacyEconomicFixture_AffordsTwoTurretsTwoExtractorsAndWires_WithoutAnyGrant()
        {
            // Preserve the original four-building/power topology regression with explicit old prices.
            // The new default starter's one-extractor budget is covered separately in Phase6BalancePlayTests.
            // 7차 2단계 (6차 독립 검사 M9): 예전에는 실제 GameConfig 에셋을 메모리에서 옛 값으로 바꿨다가 복원했다(실패하거나 저장이 끼면 에셋이 오염될 수 있다).
            // 이제 옛 값을 명시한 설정 '복사본'으로 만든 월드를 쓴다 - 에셋은 건드리지 않고 정리는 world.Dispose 가 보장한다. 시작 본부 · 플레이어 · 소행성 · 자원 구역은 Game 씬과 같은 GameManager.Awake 경로다.
            world = TestWorld.Create(c =>
            {
                c.economy.startingResources = 400; c.economy.startingWood = 150;
                c.build.extractorCost = 60; c.build.extractorWood = 20;
                c.build.turretCost = 80; c.build.turretWood = 20;
                c.wire.costScaleTwentieths = 20;
            }, withPlayer: true, asteroids: true, withResources: true, withHeadquarters: true);
            yield return null;
            GameManager gm = world.Gm;
            Assert.IsNotNull(gm); Assert.IsNotNull(gm.Player); Assert.IsNotNull(gm.PlayerHealth);
            Headquarters hq = gm.Headquarters;
            Assert.IsNotNull(hq); Assert.AreEqual(1, Building.All.Count);
            Assert.AreEqual(new ResourceCost(150, 250), gm.Wallet.Balance);
            Assert.AreEqual(1000, hq.HitPoints); Assert.AreEqual(100, gm.PlayerHealth.HitPoints);
            Assert.AreEqual(20, hq.Production); Assert.AreEqual(3, hq.WireCapacity);
            Assert.AreEqual(5, gm.Asteroids.Count); Assert.IsNotNull(gm.Resources);
            Assert.AreEqual(ResourceCost.Zero, gm.Buildings.CostOf(BuildingKind.Headquarters));
            CelestialBody body = hq.Body;
            Vector3 up = body.UpAt(hq.transform.position), forward = hq.transform.forward, right = hq.transform.right;
            Assert.That(SphereMath.AngleBetween(up, gm.DropZone.CenterWorldDirection), Is.LessThan(.01f), "drop-zone center stays at HQ");
            float playerDistance = body.SurfaceDistance(hq.transform.position, gm.Player.transform.position);
            Assert.That(playerDistance, Is.EqualTo(hq.FootprintRadius + gm.Config.health.respawnClearance).Within(.02f));
            var kinds = new[] { BuildingKind.Extractor, BuildingKind.Extractor, BuildingKind.Turret, BuildingKind.Turret };
            var headings = new[] { right, -right, forward, -forward };
            var placed = new List<Building>();
            ResourceCost before = gm.Wallet.Balance;
            for (int i = 0; i < kinds.Length; i++)
            {
                Vector3 direction = PerfGeometry.Offset(body, up, 18, headings[i]);
                Vector3 point = body.Center + direction * body.Radius;
                Placement placement = gm.Buildings.EvaluateAt(body, point, forward, gm.Player.transform.position, kinds[i]);
                Assert.IsTrue(placement.IsValid, kinds[i] + ": " + placement.Result);
                Building built = gm.Buildings.Place(kinds[i], placement);
                Assert.IsNotNull(built); placed.Add(built);
            }
            Assert.AreEqual(before - new ResourceCost(80, 200), gm.Wallet.Balance);
            var from = new[] { (Building)hq, hq, placed[0], placed[1] };
            var to = new[] { placed[0], placed[1], placed[2], placed[3] };
            int paidWood = 0;
            for (int i = 0; i < from.Length; i++)
            {
                int woodBefore = gm.Wallet.Wood;
                Assert.IsTrue(gm.Wiring.TryConnect(from[i], to[i], out WireCheck result), result.ToString());
                paidWood += woodBefore - gm.Wallet.Wood;
            }
            Assert.Greater(paidWood, 0);
            Assert.AreEqual(new ResourceCost(70 - paidWood, 50), gm.Wallet.Balance);
            Assert.GreaterOrEqual(gm.Wallet.Wood, 0); Assert.GreaterOrEqual(gm.Wallet.Ore, 0);
            gm.Power.Refresh();
            Assert.AreEqual(80, gm.Power.TotalProduction); Assert.AreEqual(24, gm.Power.TotalConsumption);
            foreach (Building building in placed) Assert.AreEqual(1, building.PowerSatisfaction);
            Assert.AreEqual(5, Building.All.Count); Assert.AreEqual(4, gm.Power.Links.Count);
            Assert.AreEqual(0, gm.Stats.ResourcesCollected, "no harvest or grant was used to afford the base");
            Metric.Log($"HQ test world (config copy)/explicit legacy economic fixture/no subsidy: initial150W/250O, 2 extractors+2 turrets80W/200O, four wires{paidWood}W, final{gm.Wallet.Wood}W/{gm.Wallet.Ore}O, power80/24 satisfaction100%, player exit{playerDistance:F3}m, drop centerHQ.");
        }

        [UnityTest]
        public IEnumerator ActualRInput_IsIgnoredDuringGrace_ThenRestartsTheDefaultScene()
        {
            yield return LoadDefaultScene();
            GameManager old = GameManager.Instance;
            Assert.IsNotNull(old.Headquarters);
            old.CursorLockEnabled = false;
            var input = new FakeInput(); GameInput.Source = input;
            int notifications = 0; old.StateChanged += _ => notifications++;
            old.Headquarters.Break();
            Assert.AreEqual(GameState.GameOver, old.State);
            Assert.AreEqual(GameOverReason.HeadquartersDestroyed, old.EndReason);
            Assert.IsFalse(old.CanRestart); Assert.AreEqual(1, notifications);
            old.EndGame(GameOverReason.PlanetDestroyed);
            Assert.AreEqual(GameOverReason.HeadquartersDestroyed, old.EndReason);
            Assert.AreEqual(1, notifications, "game-over notification is emitted once");
            input.RestartPressed = true;
            yield return null;
            Assert.AreSame(old, GameManager.Instance, "the R press in the grace period does not reload");
            input.RestartPressed = false;
            yield return new WaitForSecondsRealtime(old.Config.health.restartGraceSeconds + .05f);
            Assert.IsTrue(old.CanRestart, "restart grace uses unscaled real time");
            input.RestartPressed = true;
            yield return null;
            input.RestartPressed = false;
            yield return null;
            GameManager restarted = GameManager.Instance;
            GameSceneDecor.StopCombat(restarted);
            Assert.IsNotNull(restarted); Assert.AreNotSame(old, restarted);
            Assert.AreEqual(GameState.Playing, restarted.State);
            Assert.AreEqual(GameOverReason.None, restarted.EndReason);
            Assert.IsNotNull(restarted.Headquarters); Assert.AreEqual(1000, restarted.Headquarters.HitPoints);
            Assert.AreEqual(new ResourceCost(250, 434), restarted.Wallet.Balance);
            Assert.AreEqual(0, restarted.Stats.PlayerDeaths);
            Metric.Log("HQ game over: reason stable/notification once; actual R ignored in first1s and reloads after unscaled grace; new HQ/health/wallet restored.");
        }

        [UnityTest]
        public IEnumerator PlanetDeath_UsesTheSameGameOverPath_WithItsOwnReason()
        {
            yield return LoadDefaultScene();
            GameManager gm = GameManager.Instance;
            gm.Planet.SetLife(0);
            Assert.AreEqual(GameState.GameOver, gm.State);
            Assert.AreEqual(GameOverReason.PlanetDestroyed, gm.EndReason);
            Assert.IsFalse(gm.Waves.Running); Assert.IsFalse(gm.PlayerControlActive);
            Assert.IsFalse(gm.CanRestart); Assert.IsTrue(gm.Headquarters.IsAlive);
        }
    }
}
