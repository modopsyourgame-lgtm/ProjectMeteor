using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 5단계: 미사일 발사대의 발사관 탄창 - 발사관마다 실제 미사일이 얹혀 있고, 쏘면 그 객체가 떨어져 나가 날아가고, 2.5초마다 빈 발사관 하나가 찬다.
    /// 규칙 자체(시계 하나 · 순환 · 이월)는 <see cref="Phase9TubeMagazineTests"/> 가 보고 여기서는 실제 건물 · 프리팹에 제대로 연결됐는지 본다.
    /// </summary>
    public sealed class Phase9MissileTubePlayTests
    {
        TestWorld world;

        [TearDown] public void Cleanup() { world?.Dispose(); world = null; }

        MissileLauncher Launcher(bool powered = true)
        {
            MissileLauncher launcher = world.SpawnMissileLauncher(Vector3.up);
            if (powered) world.PowerUp(launcher);
            return launcher;
        }

        void Create() => world = TestWorld.Create(c =>
        {
            c.planet.rotationSpeedDeg = 0f;
            c.meteors[2].health = 1e9f; c.meteors[2].fallSpeed = 0f;
        });

        Meteor StationaryTarget(MissileLauncher launcher) => world.SpawnMeteor(MeteorSize.Large, launcher.transform.position + launcher.transform.up * 120f + launcher.transform.forward * 30f);

        static int MissileChildren(Transform socket) => socket.GetComponentsInChildren<Missile>(true).Length;

        [Test]
        public void EveryTube_StartsWithARealMissileOnItsSocket_ThatDoesNotFlyOrDrawATrail()
        {
            Create();
            MissileLauncher launcher = Launcher();
            launcher.Tick(0f);
            Assert.AreEqual(4, launcher.TubeCount, "기존 모델의 발사관 4개"); Assert.AreEqual(4, launcher.LoadedTubes);
            Assert.AreEqual(0, Missile.Active.Count, "얹힌 미사일은 날고 있는 목록에 없다");
            for (int i = 0; i < 4; i++)
            {
                Missile missile = launcher.MountedMissile(i);
                Assert.IsNotNull(missile, "발사관 " + i);
                Transform socket = launcher.Sockets[i];
                Assert.AreSame(socket, missile.transform.parent, "소켓에 붙어 발사 장치를 따라 돈다");
                Assert.AreEqual(1, MissileChildren(socket), "발사관마다 한 발");
                float offset = world.Config.missileLauncher.mountForwardOffset;
                Assert.AreEqual(0f, Vector3.Distance(socket.position + socket.forward * offset, missile.transform.position), 1e-3f, "소켓에서 앞쪽으로 mountForwardOffset 만큼 (모양만의 값: 발사 위치는 소켓이다)");
                Assert.Less(Vector3.Angle(socket.forward, missile.transform.forward), .01f, "앞을 보고 얹혀 있다");
                Assert.AreEqual(1f, missile.transform.lossyScale.x, 1e-3f, "노드 스케일이 미사일 크기를 바꾸지 않는다");
                Assert.IsFalse(missile.enabled, "스스로 날지 않는다");
                TrailRenderer trail = missile.GetComponentInChildren<TrailRenderer>(true);
                Assert.IsNotNull(trail); Assert.IsFalse(trail.emitting, "돌아도 궤적을 그리지 않는다");
                Assert.Greater(missile.GetComponentsInChildren<MeshRenderer>().Length, 0);
            }
            for (int i = 0; i < 30; i++) launcher.Tick(1f / 60f);
            for (int i = 0; i < 4; i++) Assert.AreEqual(1, MissileChildren(launcher.Sockets[i]), "틱을 더 돌아도 더 얹지 않는다");
        }

        [UnityTest]
        public IEnumerator AMountedMissile_SurvivesRealFrames_WithoutExpiringOnItsOwn()
        {
            Create();
            MissileLauncher launcher = Launcher();
            launcher.Tick(0f);
            Missile first = launcher.MountedMissile(0);
            for (int i = 0; i < 5; i++) yield return null;
            Assert.IsTrue(first != null, "수명 0 인 미사일 컴포넌트가 켜져 있으면 첫 Update 에서 사라진다");
            Assert.AreSame(first, launcher.MountedMissile(0));
        }

        [Test]
        public void Firing_DetachesThatVeryMissile_InTubeOrder_AndLeavesTheTubeEmpty()
        {
            Create();
            MissileLauncher launcher = Launcher();
            launcher.Tick(0f);   // 표적 없이 한 번: 네 발이 얹힌다
            var expected = new Missile[4];
            for (int i = 0; i < 4; i++) { expected[i] = launcher.MountedMissile(i); Assert.IsNotNull(expected[i]); }
            StationaryTarget(launcher);

            float salvo = world.Config.missileLauncher.salvoIntervalSeconds;
            for (int tube = 0; tube < 4; tube++)
            {
                Assert.AreEqual(tube, launcher.NextTube, "발사 순서는 발사관 번호");
                launcher.Tick(tube == 0 ? 0f : salvo);
                Assert.AreEqual(tube + 1, launcher.MissilesLaunched, "연사 간격마다 한 발");
                Missile flying = Missile.Active[Missile.Active.Count - 1];
                Assert.AreSame(expected[tube], flying, "얹혀 있던 바로 그 미사일이 날아간다");
                Assert.IsNull(flying.transform.parent, "발사대에서 떨어져 나갔다");
                Assert.IsTrue(flying.enabled, "이제 스스로 난다");
                Assert.IsTrue(flying.GetComponentInChildren<TrailRenderer>(true).emitting, "떨어져 나가면 궤적이 켜진다");
                Assert.Less(Vector3.Distance(flying.transform.position, launcher.Sockets[tube].position), 1e-3f, "발사 위치 = 그 발사관 소켓");
                Assert.Less(Vector3.Angle(flying.Direction, launcher.Sockets[tube].forward), .01f, "발사 방향 = 그 발사관 소켓의 앞쪽");
                Assert.IsFalse(launcher.IsTubeLoaded(tube)); Assert.IsNull(launcher.MountedMissile(tube));
                Assert.AreEqual(0, MissileChildren(launcher.Sockets[tube]), "발사관이 비었다");
            }
            Assert.AreEqual(0, launcher.LoadedTubes, "4발 연사 뒤 전부 비었다");
            launcher.Tick(0f);
            Assert.AreEqual(4, launcher.MissilesLaunched, "빈 탄창으로는 쏘지 않는다");
            Assert.AreEqual(FireBlock.Reloading, launcher.FireBlock, "빈 탄창 + 표적 = 재장전 대기");
        }

        [Test]
        public void AfterASalvo_ItWaits_AndTheTubesRefillOneEveryReloadInterval_WithNewMissiles_InFiringOrder()
        {
            Create();
            MissileLauncher launcher = Launcher();
            Meteor target = StationaryTarget(launcher);
            MissileLauncherConfig cfg = world.Config.missileLauncher;
            launcher.Tick(0f);
            for (int i = 1; i < 4; i++) launcher.Tick(cfg.salvoIntervalSeconds);
            Assert.AreEqual(4, launcher.MissilesLaunched);
            Assert.AreEqual(0, launcher.LoadedTubes);
            // 첫 발사 때 시작한 시계가 이미 3 x 0.5 = 1.5초 흘렀다. 표적을 없애 쏘지 않고 차는 것을 본다.
            float expectedFirst = cfg.reloadSeconds - 3 * cfg.salvoIntervalSeconds;
            Assert.AreEqual(expectedFirst, launcher.ReloadRemaining, 1e-3f, "재장전 시계는 하나이고 첫 발사부터 흐른다");
            Object.DestroyImmediate(target.gameObject);

            launcher.Tick(expectedFirst - .01f);
            Assert.AreEqual(0, launcher.LoadedTubes, "아직");
            launcher.Tick(.02f);
            Assert.AreEqual(1, launcher.LoadedTubes, "한 발이 찼다");
            Assert.IsTrue(launcher.IsTubeLoaded(0), "먼저 쏜 발사관부터"); Assert.IsNotNull(launcher.MountedMissile(0)); Assert.AreEqual(1, MissileChildren(launcher.Sockets[0]));
            launcher.Tick(cfg.reloadSeconds - .02f);
            Assert.AreEqual(1, launcher.LoadedTubes, "다음 한 발은 2.5초 뒤");
            launcher.Tick(.03f);
            Assert.AreEqual(2, launcher.LoadedTubes); Assert.IsTrue(launcher.IsTubeLoaded(1)); Assert.IsFalse(launcher.IsTubeLoaded(2));
            for (int i = 0; i < 100; i++) launcher.Tick(.1f);
            Assert.AreEqual(4, launcher.LoadedTubes, "빈 발사관이 모두 찬다"); Assert.AreEqual(0f, launcher.ReloadRemaining, "모두 차면 시계는 쉰다");
            for (int i = 0; i < 4; i++) Assert.AreEqual(1, MissileChildren(launcher.Sockets[i]), "발사관마다 정확히 한 발");
            Assert.AreEqual(4, launcher.MissilesLaunched, "표적이 없어 더 쏘지 않았다");
        }

        [Test]
        public void TheLongRunDamageRate_StaysAt120PerSecond_AfterTheFirstSalvo()
        {
            Create();
            MissileLauncher launcher = Launcher();
            StationaryTarget(launcher);
            MissileLauncherConfig cfg = world.Config.missileLauncher;
            Assert.AreEqual(2.5f, cfg.reloadSeconds); Assert.AreEqual(300f, cfg.damage); Assert.AreEqual(.5f, cfg.salvoIntervalSeconds);
            const float dt = 1f / 60f;
            var times = new List<float>();
            for (int i = 1; i <= 60 * 120; i++)
            {
                int before = launcher.MissilesLaunched;
                launcher.Tick(dt);
                if (launcher.MissilesLaunched > before) times.Add(i * dt);
            }
            for (int i = 1; i < 4; i++) Assert.AreEqual(cfg.salvoIntervalSeconds, times[i] - times[i - 1], dt + 1e-3f, "연사 간격");
            Assert.GreaterOrEqual(times[4] - times[0], cfg.reloadSeconds - dt - 1e-3f, "연사 뒤에는 첫 발사 + 2.5초까지 기다린다");
            Assert.AreEqual(cfg.reloadSeconds, times[4] - times[0], dt + 1e-3f);
            for (int i = 5; i < times.Count; i++) Assert.AreEqual(cfg.reloadSeconds, times[i] - times[i - 1], dt + 1e-3f, i + "번째 간격");
            float rate = (times.Count - 5) * cfg.damage / (times[times.Count - 1] - times[4]);   // 연사 다음 첫 발부터 마지막 발까지: 간격 수 = 발 수 - 5
            Assert.AreEqual(120f, rate, 1f, "연사 뒤 평균 초당 피해");
            Metric.Log($"[P9S5TUBES] 120초 {times.Count}발, 연사 {times[0]:F3}/{times[1]:F3}/{times[2]:F3}/{times[3]:F3}초, 다음 {times[4]:F3}초, 연사 뒤 평균 초당 피해 {rate:F2}");
        }

        [Test]
        public void WithoutPower_TheRefillAndTheSalvoStop_AndTheMountedMissilesStayVisible()
        {
            Create();
            MissileLauncher launcher = Launcher(false);
            StationaryTarget(launcher);
            launcher.Tick(1f);
            Assert.AreEqual(0f, launcher.Efficiency);
            Assert.AreEqual(4, launcher.LoadedTubes); Assert.IsNotNull(launcher.MountedMissile(0), "전력이 없어도 얹혀 있는 모습은 보인다");
            Assert.AreEqual(0, launcher.MissilesLaunched, "전력이 없으면 쏘지 않는다");
            Assert.AreEqual(FireBlock.NoPower, launcher.FireBlock);
        }

        [UnityTest]
        public IEnumerator DestroyingTheLauncher_TakesTheMountedMissilesWithIt_ButNotTheOnesInFlight()
        {
            Create();
            MissileLauncher launcher = Launcher();
            StationaryTarget(launcher);
            launcher.Tick(0f);
            Assert.AreEqual(1, Missile.Active.Count);
            Missile flying = Missile.Active[0];
            Missile mounted = launcher.MountedMissile(1);
            Assert.IsNotNull(mounted);
            launcher.TakeHit(launcher.HitPoints);
            yield return null;
            Assert.IsTrue(launcher == null, "시험의 전제: 건물이 사라졌다");
            Assert.IsTrue(mounted == null, "얹힌 미사일은 건물과 함께 사라진다");
            Assert.IsTrue(flying != null, "떠난 미사일은 계속 난다");
        }

        [Test]
        public void TheHighlight_NeverTouchesTheMountedMissiles_SoAFlyingOneIsNotLeftGlowing()
        {
            // 건물을 가리키면 렌더러에 발광 속성이 걸린다. 렌더러 캐시는 한 번만 만들므로 얹힌 미사일이 들어 있으면 떠난 미사일이 강조색을 단 채 날고 새로 얹힌 것은 강조되지 않는다.
            Create();
            MissileLauncher launcher = Launcher();
            launcher.Tick(0f);
            launcher.SetHighlight(new Color(1f, .5f, 0f));
            var block = new MaterialPropertyBlock();
            int emission = Shader.PropertyToID("_EmissionColor");   // Building.SetHighlight 가 거는 속성
            foreach (Missile missile in new[] { launcher.MountedMissile(0), launcher.MountedMissile(3) })
                foreach (Renderer r in missile.GetComponentsInChildren<Renderer>(true))
                {
                    r.GetPropertyBlock(block);   // 꼬리 궤적 렌더러처럼 원래 비어 있지 않은 블록도 있어서 '발광색이 걸렸는가'로 본다
                    Assert.IsFalse(block.HasColor(emission), "얹힌 미사일의 렌더러(" + r.name + ")에는 강조 발광색이 걸리지 않는다");
                }
            bool bodyGlows = false;
            foreach (Renderer r in launcher.GetComponentsInChildren<Renderer>(true))
            {
                if (r.GetComponentInParent<Missile>(true) != null) continue;
                r.GetPropertyBlock(block);
                if (block.HasColor(emission)) bodyGlows = true;
            }
            Assert.IsTrue(bodyGlows, "건물 본체는 강조된다");
            launcher.SetHighlight(null);
        }

        [Test]
        public void AMountedMissile_HasNoShadow_UntilItLeaves_ThenCastsOneAgain()
        {
            // 얹혀 있는 동안은 그림자를 끈다(발사대마다 네 발이 상주해 그림자 패스의 그리기 호출을 줄인다). 날아가는 미사일은 예전처럼 그림자를 드리운다.
            Create();
            MissileLauncher launcher = Launcher();
            launcher.Tick(0f);
            Missile mounted = launcher.MountedMissile(0);
            var drawn = new List<MeshRenderer>();
            foreach (MeshRenderer r in mounted.GetComponentsInChildren<MeshRenderer>(false)) if (r.enabled) drawn.Add(r);
            Assert.Greater(drawn.Count, 0);
            foreach (MeshRenderer r in drawn) Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, r.shadowCastingMode, "얹힌 동안 그림자 없음: " + r.name);
            StationaryTarget(launcher);
            launcher.Tick(0f);
            Assert.AreSame(mounted, Missile.Active[0], "시험의 전제: 바로 그 미사일이 떠났다");
            foreach (MeshRenderer r in drawn) Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.On, r.shadowCastingMode, "날아가면 그림자를 다시 드리운다: " + r.name);
        }

        [Test]
        public void TheTubesKeepAimingWithTheHead_SoTheShotLeavesAlongTheCurrentSocketForward()
        {
            Create();
            MissileLauncher launcher = Launcher();
            launcher.Tick(0f);
            Missile mounted = launcher.MountedMissile(2);
            Vector3 before = mounted.transform.forward;
            Meteor target = world.SpawnMeteor(MeteorSize.Large, launcher.transform.position + launcher.transform.up * 60f + launcher.transform.right * 80f);
            launcher.Tick(0f);
            Assert.Greater(Vector3.Angle(before, mounted.transform.forward), 10f, "발사 장치를 따라 돌았다");
            Assert.Less(Vector3.Angle(launcher.Sockets[2].forward, mounted.transform.forward), .01f);
            float headError = Vector3.Angle(launcher.AimForward, target.TargetPosition - launcher.AimPivotPosition);
            Assert.Less(headError, .5f, "조준 오차 (발사 장치와 표적 방향)");
            Metric.Log($"[P9S5TUBES] 조준 오차 {headError:F4}도");
        }
    }
}
