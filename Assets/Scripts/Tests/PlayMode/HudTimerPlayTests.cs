using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 우상단 웨이브 패널의 "운석 착탄까지" 와 시간 배속 태그, 십자선 아래 철거 진행 막대, 하단 안내 줄의 철거 안내 (5차 1단계) 통합 검증.
    /// 실제 플레이어가 있는 세계에 <see cref="HudView"/> 를 붙이고 (다른 HUD 시험과 같다) 프레임 두 개 뒤부터는 프레임을 지나지 않는다 - <c>[UnitySetUp]</c> 이 세계와 HUD 를 만들고
    /// 각 <c>[Test]</c> 는 <c>hud.RefreshNow()</c> 를 직접 불러 같은 순간의 글자를 읽는다. 운석은 <c>Update</c> 가 돌지 않으니 만든 자리에서 움직이지 않아 남은 시간이 정해진다
    /// (소형 운석 낙하 속도를 100m/s 로 맞춰 거리 = 초 x 100m). 입력은 <see cref="PlayerInteractor.StepDemolish"/> 에 값으로 넣고 (상호작용 컴포넌트는 꺼 둔다) 조준 건물은 시험이 정한다.
    /// 실제 Update 순서(키 -> 구동기 -> HUD)를 보는 시험 하나만 <c>[UnityTest]</c> 다. 순수 문구 · 경계 · 키 횟수는 EditMode <c>ImpactEtaTests</c>.
    /// 정상 상태 프레임이 문자열을 만들지 않는지는 <see cref="HudAllocationPlayTests"/> 와 같은 측정 도구로 본다.
    /// 생성 대기 운석의 착탄 시간은 웨이브 매니저의 private 상태(대기 목록 · 웨이브 시계)를 반사로 읽어 시험이 따로 계산해 맞댄다 (공식의 '- elapsed' 누락 · 생성 간격 0 고정을 잡는다).
    /// 웨이브 패널 키가 10분의 1초 모드를 빼먹으면 같은 정수의 두 모드(4.5초 -> 45초)가 낡은 글자로 남는 것도 따로 확인한다. 실제 착탄 시각과의 정확도는 <c>ImpactEtaAccuracyPlayTests</c>.
    /// </summary>
    public class HudTimerPlayTests
    {
        const int Iterations = 1000;

        /// <summary>시험 세계의 소형 운석 낙하 속도 (m/s): 지표까지 거리 = 초 x 100 + 지표와 운석 반지름이라 남은 시간을 쉽게 맞춘다</summary>
        const float FallSpeed = 100f;

        const float FirstWaveDelay = 25f;
        const string Nothing = "운석 착탄까지 -";

        static readonly PropertyInfo AimProperty = typeof(PlayerInteractor).GetProperty("AimedBuilding");
        static readonly MethodInfo CountDebrisMethod = typeof(PlayerInteractor).GetMethod("CountNearbyDebris", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly PropertyInfo SiloStateProperty = typeof(NukeSilo).GetProperty("State");
        // 웨이브 매니저의 private 상태: 대기 중인 운석 목록(Pending 구조체: Time = 생성할 웨이브 시계 시각, Size)과 웨이브 시계(elapsed, double)
        static readonly FieldInfo WavePendingField = typeof(WaveManager).GetField("pending", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo WaveElapsedField = typeof(WaveManager).GetField("elapsed", BindingFlags.Instance | BindingFlags.NonPublic);

        TestWorld world;
        HudView hud;
        PlayerInteractor interactor;

        GameManager Gm => world.Gm;

        [UnitySetUp]
        public IEnumerator Setup()
        {
            world = TestWorld.Create(c =>
            {
                c.GetMeteor(MeteorSize.Small).fallSpeed = FallSpeed;
                c.wave.firstEventDelayMin = c.wave.firstEventDelayMax = FirstWaveDelay;
                c.wave.eventMeteorMin=c.wave.eventMeteorMax=3; c.wave.eventMeteorGrowth=0; c.wave.eventMeteorCap=3;
                c.meteors[0].minimumGameSeconds=0;
                c.meteors[1].minimumGameSeconds=FirstWaveDelay+300;
                c.meteors[2].minimumGameSeconds=FirstWaveDelay+900;
                foreach(MeteorConfig meteor in c.meteors) meteor.lateWeightMultiplier=1;
                c.demolish.holdSeconds = 1f;
            }, withWaves: false, withPlayer: true, asteroids: false);
            world.Planet.RotationSpeedDeg = 0f;
            GameInput.Source = new FakeInput();   // 월드를 만들면 입력이 장치로 되돌려지므로 그 뒤에 꽂는다
            world.CreateCamera();
            var go = new GameObject("HUD (Timer test)");
            world.Track(go);
            hud = go.AddComponent<HudView>();
            yield return null;
            yield return null;
            Assert.IsNotNull(hud.HoldBar, "구성: HUD 가 만들어졌다");
            interactor = Gm.Player.GetComponent<PlayerInteractor>();
            Assert.IsNotNull(interactor, "구성: 플레이어에 상호작용 컴포넌트가 있다");
            interactor.enabled = false;   // 조준 · 철거 진행은 시험이 값으로 넣는다 (Update 가 덮어쓰지 않게)
        }

        [TearDown]
        public void TearDown()
        {
            GameInput.ResetToDevice();
            HudShipTestUtil.DestroyShip(world);
            world?.Dispose();
        }

        // ── 도우미 ──────────────────────────────────────────────

        /// <summary>HUD 를 한 번 갱신하고 웨이브 패널의 두 줄을 돌려준다 (0 = 웨이브 번호 + 배속 태그, 1 = 운석 착탄까지)</summary>
        string[] Lines()
        {
            hud.RefreshNow();
            string[] lines = hud.WaveContent.Split('\n');
            Assert.AreEqual(2, lines.Length, "운석 이벤트 패널은 항상 두 줄: '" + hud.WaveContent + "'");
            return lines;
        }

        string Second() => Lines()[1];

        static string Exact(string number) => "운석 착탄까지 <b>" + number + "</b>초";

        static string Estimate(string number) => "운석 착탄까지 약 <b>" + number + "</b>초";

        /// <summary>10초 이상의 정수 초 글자 (HUD 와 따로 쓴 반올림)</summary>
        static string Whole(float seconds) => ((int)Math.Floor(seconds + 0.5)).ToString(CultureInfo.InvariantCulture);

        /// <summary>지표에 secondsAway 초 뒤에 닿는 소형 운석을 만든다: 행성 중심에서 위쪽으로 (행성 반지름 + 운석 반지름 + 초 x 낙하 속도) 떨어진 자리</summary>
        Meteor SpawnMeteorAway(float secondsAway)
        {
            MeteorConfig small = Gm.Config.GetMeteor(MeteorSize.Small);
            float distance = world.Planet.Radius + small.visualRadius + secondsAway * small.fallSpeed;
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, world.Planet.Center + Vector3.up * distance);
            Assert.IsNotNull(meteor, "구성: 소형 운석 프리팹");
            Assert.AreEqual(secondsAway, meteor.SecondsToImpact, 0.05f, "구성: 지표에 닿기까지 남은 시간");
            return meteor;
        }

        /// <summary>
        /// 배속을 고르고 구동기를 프레임 하나(1/60초) 돌려 '실제 배속' 을 정한다. 구동기를 한 번도 돌리지 않은 세계의 실제 배속은 1 이라(HUD 규칙: 선택한 배속보다 5% 넘게 낮으면 꼬리표가 붙는다)
        /// 배속만 바꾸고 HUD 를 읽으면 "x16 (실제 x1.0)" 이 된다 - 실제 게임에서는 배속 키를 읽은 프레임에 구동기가 바로 돌아 이 어긋남이 없다.
        /// </summary>
        void SelectMultiplier(int multiplier)
        {
            world.UseMultiplier(multiplier, forceDriver: multiplier > 1);
            Gm.Sim.BeginFrame();
            Gm.Sim.RunFrame(1f / 60f);
            if (multiplier > 1) Assert.AreEqual((float)multiplier, Gm.Sim.EffectiveMultiplier, 1e-3f, "구성: 구동기가 한 프레임을 막힘없이 돌렸다");
        }

        /// <summary>조준 건물을 정하고 (상호작용 컴포넌트는 꺼져 있다) HUD 를 갱신한다</summary>
        void Aim(Building building)
        {
            AimProperty.SetValue(interactor, building);
            hud.RefreshNow();
        }

        /// <summary>
        /// X 길게 누르기를 값으로 진행한다 (<see cref="PlayerInteractor.StepDemolish"/>): 새로 누른 틱은 시작만 하고 시간을 세지 않으므로 이어서 seconds 만큼 진행한다.
        /// 철거 시간 1초 중 seconds 초가 지난 상태가 된다.
        /// </summary>
        void HoldDemolish(Building target, float seconds)
        {
            Assert.IsFalse(interactor.StepDemolish(0.016f, true, true, target), "구성: 새로 눌러 시작한다");
            if (seconds > 0f) Assert.IsFalse(interactor.StepDemolish(seconds, true, true, target), "구성: 아직 끝나지 않았다");
            Assert.IsTrue(interactor.DemolishHolding, "구성: 길게 누르는 중");
        }

        void ReleaseDemolish(Building target) => interactor.StepDemolish(0.016f, false, true, target);

        /// <summary>지정 게임 시각에 나올 수 있는 크기 중 가장 빠른 낙하 시간. 이 fixture의 끝 가중치 배수는 모두1이다.</summary>
        float FastestFallAt(double seconds)
        {
            GameConfig cfg = Gm.Config;
            float fastest = float.PositiveInfinity;
            foreach (MeteorConfig m in cfg.meteors)
            {
                Assert.AreEqual(1,m.lateWeightMultiplier,"fixture weights stay constant while testing ETA");
                if (m.minimumGameSeconds > seconds || !(m.spawnWeight > 0f)) continue;
                fastest = Mathf.Min(fastest, DropZoneMath.FallSeconds(cfg.wave.spawnAltitude, m.visualRadius, m.fallSpeed));
            }
            return fastest;
        }

        /// <summary>
        /// 웨이브 시계가 지금 몇 초인가 (WaveManager 의 private double elapsed). 이 값이 0 이 아니어야 '생성까지 남은 시간 = 생성 시각 - elapsed' 에서 '- elapsed' 가 빠진 공식이 드러난다.
        /// </summary>
        double WaveClock()
        {
            Assert.IsNotNull(WaveElapsedField, "WaveManager.elapsed 필드가 바뀌었다 - 이 시험의 반사 이름을 고친다");
            return (double)WaveElapsedField.GetValue(Gm.Waves);
        }

        /// <summary>
        /// 생성 대기 중인 운석 각각의 (생성까지 남은 초, 크기). WaveManager 의 private 대기 목록과 웨이브 시계를 반사로 읽어 시험이 착탄 시간을 <b>따로</b> 계산하는 재료로 쓴다 -
        /// 구현의 EarliestPendingImpactSeconds 를 거치지 않으므로 공식이 잘못되면 (예: '- elapsed' 누락, 생성까지 남은 시간을 0 으로 고정) 둘이 어긋난다.
        /// </summary>
        List<(double untilSpawn, MeteorSize size)> PendingMeteors()
        {
            Assert.IsNotNull(WavePendingField, "WaveManager.pending 필드가 바뀌었다 - 이 시험의 반사 이름을 고친다");
            double clock = WaveClock();
            var list = new List<(double untilSpawn, MeteorSize size)>();
            foreach (object item in (IEnumerable)WavePendingField.GetValue(Gm.Waves))
            {
                Type type = item.GetType();
                FieldInfo timeField = type.GetField("Time");
                FieldInfo sizeField = type.GetField("Size");
                Assert.IsNotNull(timeField, "WaveManager.Pending.Time 필드가 바뀌었다");
                Assert.IsNotNull(sizeField, "WaveManager.Pending.Size 필드가 바뀌었다");
                list.Add(((double)timeField.GetValue(item) - clock, (MeteorSize)sizeField.GetValue(item)));
            }
            return list;
        }

        /// <summary>생성 고도에서 지표까지 떨어지는 시간 (초) = (생성 고도 - 운석 반지름) / 낙하 속도. DropZoneMath.FallSeconds 를 거치지 않고 설정에서 다시 계산한다</summary>
        double FallSecondsOf(MeteorSize size)
        {
            MeteorConfig m = Gm.Config.GetMeteor(size);
            return (Gm.Config.wave.spawnAltitude - m.visualRadius) / m.fallSpeed;
        }

        // ── 1줄: 웨이브 번호와 배속 태그 ─────────────────────────

        [Test]
        public void TheFirstLine_IsTheWaveNumberAtX1_AndGainsABoldTagAtOtherSpeeds()
        {
            string warn = UiKit.Hex(UiKit.Warn);
            string wave = "운석 이벤트 " + Gm.Waves.WaveNumber;
            Assert.AreEqual(1, Gm.Sim.Multiplier, "구성: 처음 배속은 x1");
            Assert.AreEqual(wave, Lines()[0], "x1: 태그가 없다");
            StringAssert.DoesNotContain("<", Lines()[0], "x1: 서식 코드도 없다");

            SelectMultiplier(16);
            Assert.AreEqual(wave + "  <color=#" + warn + "><b>x16</b></color>", Lines()[0], "x16: 굵은 태그");
            SelectMultiplier(64);
            Assert.AreEqual(wave + "  <color=#" + warn + "><b>x64</b></color>", Lines()[0], "x64");
            StringAssert.DoesNotContain("실제", Lines()[0], "구동이 상한에 걸리지 않으면 실제 배속은 붙지 않는다");
            SelectMultiplier(2);
            StringAssert.Contains("<b>x2</b>", Lines()[0], "x2");
            SelectMultiplier(1);
            Assert.AreEqual(wave, Lines()[0], "다시 x1: 태그가 사라진다");
            Assert.AreEqual(Nothing, Second(), "태그는 2줄을 건드리지 않는다");
        }

        [Test]
        public void TheTag_AlsoShowsTheEffectiveMultiplier_WhenTheLoopFellMoreThanFivePercentShort()
        {
            // x64 는 60fps 프레임 하나에 64스텝이 필요하다. 프레임당 스텝 상한(maxStepsPerFrame)에 걸려 덜 돌리면 구동기의 실제 배속이 낮아진다 (남은 시간은 버린다).
            string warn = UiKit.Hex(UiKit.Warn);
            string wave = "운석 이벤트 " + Gm.Waves.WaveNumber;
            DevToolsConfig dev = Gm.Config.devTools;
            world.UseMultiplier(64);
            var table = new (int maxSteps, string tag)[]
            {
                (8, "x64 (실제 x8.0)"),     // 8 / 64 = 12.5%
                (60, "x64 (실제 x60.0)"),   // 93.75%: 5% 넘게 모자란다
                (61, "x64"),                // 95.3%: 5% 이내
                (62, "x64"),
                (128, "x64"),               // 상한에 걸리지 않는다
            };
            var report = new StringBuilder();
            foreach (var row in table)
            {
                dev.maxStepsPerFrame = row.maxSteps;
                Gm.Sim.BeginFrame();
                Gm.Sim.RunFrame(1f / 60f);
                string expected = wave + "  <color=#" + warn + "><b>" + row.tag + "</b></color>";
                Assert.AreEqual(expected, Lines()[0], "프레임당 최대 " + row.maxSteps + "스텝 (실제 배속 " + Gm.Sim.EffectiveMultiplier + ")");
                report.Append(row.maxSteps).Append("스텝 -> ").Append(row.tag).Append(" / ");
            }
            world.UseMultiplier(1, forceDriver: false);
            Assert.AreEqual(wave, Lines()[0], "x1 이면 실제 배속 값이 남아 있어도 태그가 없다");
            Metric.Log("HUD 배속 태그 (x64, 구동 상한별): " + report);
        }

        // ── 2줄: 운석 착탄까지 ──────────────────────────────────

        [Test]
        public void ALiveMeteor_ShowsItsExactTime_TheNearestOneWins_AndTenSecondsIsTheBoundary()
        {
            // ① 203초 뒤에 닿는 운석 하나: 정수 초, 숫자만 굵게. 아직 레이더에 잡히지 않은 먼 운석도 센다.
            Meteor far = SpawnMeteorAway(203f);
            Assert.IsFalse(far.IsTargetable, "구성: 지표 위 2만 m 의 운석은 탐지되지 않았다 (최대 탐지 고도 7500m)");
            Assert.AreEqual(Exact("203"), Second());

            // ② 더 가까운 운석이 생기면 그것을 보인다. 10초 미만은 소수 첫째 자리까지.
            Meteor near = SpawnMeteorAway(4.5f);
            Assert.AreEqual(Exact("4.5"), Second());

            // ③ 가장 가까운 운석이 사라지면 다음으로 가까운 것
            Meteor mid = SpawnMeteorAway(60f);
            Object.DestroyImmediate(near.gameObject);
            Assert.AreEqual(Exact("60"), Second(), "60초가 203초보다 가깝다");
            Object.DestroyImmediate(mid.gameObject);
            Assert.AreEqual(Exact("203"), Second());
            Object.DestroyImmediate(far.gameObject);
            Assert.AreEqual(Nothing, Second(), "운석이 하나도 없고 웨이브가 멈춰 있으면 '-'");

            // ④ 10초 경계: 반올림한 10분의 1초가 10.0 이상이면 정수 모드 ("10.0" 이 아니라 "10")
            var cases = new (float away, string shown)[] { (9.93f, "9.9"), (9.97f, "10"), (10f, "10"), (10.44f, "10"), (10.6f, "11"), (0.5f, "0.5") };
            var report = new StringBuilder();
            foreach (var row in cases)
            {
                Meteor meteor = SpawnMeteorAway(row.away);
                Assert.AreEqual(Exact(row.shown), Second(), row.away + "초");
                report.Append(row.away).Append("초 -> ").Append(row.shown).Append(" / ");
                Object.DestroyImmediate(meteor.gameObject);
            }
            Metric.Log("HUD 착탄 시간 (실제 운석, 10초 경계): " + report);
        }

        [Test]
        public void AMeteorThatDoesNotFall_IsNotACandidate_AndADestroyedOneIsSkipped()
        {
            // 낙하 속도 0 인 운석의 남은 시간은 +무한대다: 정수로 바꾸기 전에 걸러야 하고, 후보도 아니다
            Gm.Config.GetMeteor(MeteorSize.Small).fallSpeed = 0f;
            Meteor floating = world.SpawnMeteor(MeteorSize.Small, world.Planet.Center + Vector3.up * (world.Planet.Radius + 500f));
            Assert.IsTrue(float.IsPositiveInfinity(floating.SecondsToImpact), "구성: 떠 있는 운석");
            Assert.AreEqual(Nothing, Second(), "떠 있는 운석뿐이면 '-'");
            Object.DestroyImmediate(floating.gameObject);   // 운석은 설정의 낙하 속도를 그대로 읽으므로 속도를 되돌리기 전에 치운다

            // 파괴된 유니티 객체가 목록에 남아 있어도 읽지 않는다 (가짜 null)
            Gm.Config.GetMeteor(MeteorSize.Small).fallSpeed = FallSpeed;
            Meteor gone = SpawnMeteorAway(30f);
            Meteor alive = SpawnMeteorAway(80f);
            var list = new System.Collections.Generic.List<Meteor> { gone, alive };
            Object.DestroyImmediate(gone.gameObject);
            Assert.AreEqual(alive.SecondsToImpact, ImpactEta.LiveMin(list), 1e-3f, "파괴된 운석(30초)은 건너뛰고 80초를 고른다");
            Assert.AreEqual(Exact("80"), Second(), "HUD 는 살아 있는 운석만 본다 (떠 있는 운석은 후보가 아니다)");
        }

        [Test]
        public void WhenOnlyPendingMeteorsExist_TheExactTimeIsTheEarliestPendingOne_AndItBeatsTheEstimate()
        {
            Gm.Waves.Running = true;   // 예상(estimate)도 유한하게 만든다: 정확한 값이 있으면 예상은 쓰이지 않는다
            Gm.Waves.StartWave();
            Assert.AreEqual(0, Meteor.Active.Count, "구성: 아직 하나도 생성되지 않았다");
            Assert.Greater(Gm.Waves.PendingCount, 0, "구성: 생성 대기 중인 운석이 있다");
            float pending = Gm.Waves.EarliestPendingImpactSeconds;
            Assert.IsFalse(float.IsInfinity(pending), "구성: 대기 중인 운석의 착탄 시간");
            Assert.GreaterOrEqual(pending, FastestFallAt(FirstWaveDelay) - 0.01f, "대기 시간(0 이상) + 낙하 시간");
            Assert.IsFalse(float.IsInfinity(Gm.Waves.NextWaveImpactEstimateSeconds), "구성: 예상도 유한하다");

            string line = Second();
            Assert.AreEqual(Exact(Whole(pending)), line, "대기 중인 운석 중 가장 먼저 닿을 것");
            StringAssert.DoesNotContain("약", line, "정확한 값이 있으면 '약' 이 없다");

            // 떨어지는 운석과 함께 있으면 둘 중 먼저 닿는 것
            Meteor far = SpawnMeteorAway(pending + 400f);
            Assert.AreEqual(Exact(Whole(pending)), Second(), "더 먼 운석보다 대기 중인 운석이 먼저 닿는다");
            Meteor near = SpawnMeteorAway(5.5f);
            Assert.AreEqual(Exact("5.5"), Second(), "더 가까운 운석이 대기 중인 운석보다 먼저 닿는다");
            Object.DestroyImmediate(near.gameObject);
            Object.DestroyImmediate(far.gameObject);
            Assert.AreEqual(Exact(Whole(pending)), Second());
        }

        [Test]
        public void ThePendingTime_IsTheEarliestSpawnOffsetPlusTheFall_FromTheWavesOwnClock_ShrinksWithIt_AndHandsOverSmoothlyWhenTheMeteorSpawns()
        {
            // 위 시험은 대기 운석의 착탄 시간이 '낙하 시간 이상' 임만 본다 - 생성까지 남은 시간(= 생성 시각 - 웨이브 시계)에서 '- elapsed' 가 빠지거나 그 시간이 0 으로 고정된 공식도 통과한다.
            // 여기서는 대기 목록과 웨이브 시계를 반사로 읽어 값을 시험이 따로 계산해 맞대고, 웨이브 시계를 먼저 10초 흘려 elapsed 가 0 이 아니게 한다. 생성 간격은 시드가 정한 값이라 고정된 값(3초 같은)을 가정하지 않는다.
            Gm.Waves.Running = true;
            Gm.Waves.Tick(10f);   // 첫 웨이브는 25초 뒤라 아직 시작하지 않는다 (다음 웨이브까지 15초가 남아 아래 틱들이 두 번째 웨이브를 부르지 않는다)
            Assert.AreEqual(0, Gm.Waves.WaveNumber, "구성: 첫 웨이브 전");
            Assert.AreEqual(10.0, WaveClock(), 1e-4, "구성: 웨이브 시계 10초 (0 이 아니어야 '- elapsed' 누락이 드러난다)");
            Gm.Waves.StartWave();
            Assert.AreEqual(0, Meteor.Active.Count, "구성: 아직 하나도 생성되지 않았다");

            List<(double untilSpawn, MeteorSize size)> pendingList = PendingMeteors();
            Assert.AreEqual(3, pendingList.Count, "구성: 웨이브 1 의 운석이 모두 대기 중이다");
            double minOffset = double.PositiveInfinity;
            double expected = double.PositiveInfinity;
            foreach (var p in pendingList)
            {
                Assert.AreEqual(MeteorSize.Small, p.size, "명시한 시간 gate에서 이 이벤트는 소형만 나온다");
                Assert.Greater(p.untilSpawn, 0.0, "구성: 생성까지 남은 시간은 양수다 (시드가 정한 값)");
                Assert.Less(p.untilSpawn, Gm.Config.wave.spawnSpreadSeconds + 1e-6, "구성: 생성 간격은 흩어짐 시간 이내다");
                minOffset = Math.Min(minOffset, p.untilSpawn);
                expected = Math.Min(expected, p.untilSpawn + FallSecondsOf(p.size));
            }
            float fall = (float)FallSecondsOf(MeteorSize.Small);
            Assert.AreEqual(FastestFallAt(FirstWaveDelay), fall, 1e-3f, "구성: 시험이 따로 계산한 낙하 시간 = 구현이 쓰는 낙하 시간");

            float pending = Gm.Waves.EarliestPendingImpactSeconds;
            Assert.AreEqual(expected, pending, 1e-3, "대기 운석의 착탄 시간 = 모든 대기 운석의 (생성까지 + 낙하) 중 최솟값 (시험이 따로 계산)");
            Assert.AreEqual(fall + minOffset, pending, 1e-3, "= 낙하 시간 + 가장 이른 생성 간격 " + minOffset.ToString("F3", CultureInfo.InvariantCulture) + "초 (웨이브 시계 10초가 섞이지 않는다)");
            Assert.Greater(pending, fall, "생성까지 남은 시간이 양수라 낙하 시간보다 엄격히 크다 (그 시간을 0 으로 고정한 공식은 정확히 낙하 시간이 된다)");
            Assert.Less(pending - fall, Gm.Config.wave.spawnSpreadSeconds, "그 차이는 흩어짐 시간 이내다 (웨이브 시계를 빼지 않으면 10초가 더 붙는다)");
            Assert.AreEqual(Exact(Whole(pending)), Second(), "HUD 둘째 줄이 그 숫자를 보인다");

            // 웨이브 시계가 흐르는 만큼 정확히 줄어든다 (운석이 하나도 생성되기 전)
            float dt = (float)Math.Min(minOffset / 2.0, 0.5);
            Gm.Waves.Tick(dt);
            Assert.AreEqual(0, Meteor.Active.Count, "구성: 아직 생성되지 않았다");
            float shrunk = Gm.Waves.EarliestPendingImpactSeconds;
            Assert.AreEqual(pending - dt, shrunk, 1e-3f, "운석 이벤트 시계가 " + dt.ToString("F3", CultureInfo.InvariantCulture) + "초 흐르면 대기 운석의 착탄 시간도 정확히 그만큼 줄어든다");
            Assert.AreEqual(Exact(Whole(shrunk)), Second());

            // 가장 이른 운석이 생성되는 순간을 가로지른다: 대기 값이 떨어지는 운석의 값으로 넘어가도 카운트다운은 끊기지 않는다 (올라가지 않고, 시계가 흐른 만큼보다 더 줄지도 않는다)
            double remaining = double.PositiveInfinity;
            foreach (var p in PendingMeteors()) remaining = Math.Min(remaining, p.untilSpawn);
            float margin = (float)Math.Min(0.01, remaining / 4.0);
            Gm.Waves.Tick((float)remaining - margin);
            Assert.AreEqual(0, Meteor.Active.Count, "구성: 생성 직전이다");
            float before = Math.Min(ImpactEta.LiveMin(Meteor.Active), Gm.Waves.EarliestPendingImpactSeconds);
            Assert.AreEqual(fall + margin, before, 2e-3f, "생성 직전: 낙하 시간 + 남은 생성 간격");
            Gm.Waves.Tick(2f * margin);
            Assert.GreaterOrEqual(Meteor.Active.Count, 1, "구성: 가장 이른 운석이 생성됐다");
            float after = Math.Min(ImpactEta.LiveMin(Meteor.Active), Gm.Waves.EarliestPendingImpactSeconds);
            Assert.AreEqual(fall, after, 2e-3f, "생성 직후: 이제 막 만들어져 아직 떨어지지 않은 운석의 남은 시간 = 낙하 시간");
            Assert.LessOrEqual(after, before + 2e-3f, "넘어가는 순간 카운트다운이 올라가지 않는다");
            Assert.GreaterOrEqual(after, before - 2f * margin - 2e-3f, "시계가 흐른 시간보다 더 줄어들지도 않는다");
            Assert.AreEqual(Exact(Whole(after)), Second());
        }

        [Test]
        public void ThePendingTime_UsesEachMeteorsOwnFallTime_WhenTheWaveMixesSizes()
        {
            // 낙하 시간은 크기마다 다르다 (소 · 중 · 대). 생성 고도를 120m 로 낮춰 낙하 시간 차(몇 초)가 생성 흩어짐(12초)과 비슷하게 하면 '가장 먼저 닿는 운석'이 '가장 먼저 생성되는 운석'이라는 보장이 없다 -
            // 그래서 공식은 대기 운석 하나하나의 (생성까지 + 자기 크기의 낙하) 중 최솟값이어야 한다 (소형 낙하를 모두에게 쓰거나 가장 이른 생성 간격만 쓰는 공식과 구별된다).
            Gm.Config.wave.spawnAltitude = 120f;
            Gm.Config.wave.eventMeteorMin = Gm.Config.wave.eventMeteorMax = 9;
            Gm.Config.wave.eventMeteorCap = 9;
            foreach (MeteorConfig m in Gm.Config.meteors)
            {
                m.minimumGameSeconds = 0; m.lateWeightMultiplier = 1;
                m.spawnWeight = 1f;
            }
            Gm.Waves.Running = true;
            Gm.Waves.Tick(10f);
            Gm.Waves.StartWave();
            Assert.AreEqual(0, Meteor.Active.Count, "구성: 아직 하나도 생성되지 않았다");

            List<(double untilSpawn, MeteorSize size)> pendingList = PendingMeteors();
            Assert.AreEqual(9, pendingList.Count, "구성: 웨이브 운석 9개가 대기 중이다");
            var sizes = new HashSet<MeteorSize>();
            double expected = double.PositiveInfinity;
            foreach (var p in pendingList)
            {
                sizes.Add(p.size);
                expected = Math.Min(expected, Math.Max(0.0, p.untilSpawn) + FallSecondsOf(p.size));
            }
            Assert.GreaterOrEqual(sizes.Count, 2, "구성: 웨이브에 크기가 섞여 있다 (같은 크기 9개는 확률 1e-4)");

            float pending = Gm.Waves.EarliestPendingImpactSeconds;
            Assert.AreEqual(expected, pending, 1e-3, "대기 운석의 착탄 시간 = 각 운석의 (생성까지 + 자기 크기의 낙하) 중 최솟값");
            Assert.AreEqual(Exact(ShownNumber(pending)), Second(), "HUD 둘째 줄 (10초 미만이면 소수 첫째 자리)");
        }

        [Test]
        public void BeforeTheFirstWave_NothingFalls_SoTheNextWavesFirstMeteorIsEstimated_UntilTheWaveStarts()
        {
            Gm.Waves.Running = true;
            Assert.AreEqual(0, Gm.Waves.WaveNumber, "구성: 첫 웨이브 전");
            Assert.AreEqual(0, Meteor.Active.Count);
            Assert.AreEqual(0, Gm.Waves.PendingCount);
            float fastest = FastestFallAt(FirstWaveDelay);
            float estimate = Gm.Waves.NextWaveImpactEstimateSeconds;
            Assert.AreEqual(FirstWaveDelay + fastest, estimate, 0.01f, "구성: 예상 = 첫 웨이브까지 + 첫 웨이브에 나올 수 있는 가장 빠른 낙하 시간");

            string line = Second();
            StringAssert.StartsWith("운석 착탄까지 약", line, "예상은 '운석 착탄까지 약' 으로 시작한다");
            Assert.AreEqual(Estimate(Whole(estimate)), line);

            // 시간이 지나면 예상도 줄어든다 (웨이브 타이머가 흐르는 만큼)
            Gm.Waves.Tick(FirstWaveDelay - 5f);
            Assert.AreEqual(Estimate(Whole(5f + fastest)), Second(), "웨이브까지 5초 남았다");

            // 웨이브가 시작되면 운석이 대기열에 들어가 정확한 값으로 바뀐다
            Gm.Waves.Tick(5f);
            Assert.AreEqual(1, Gm.Waves.WaveNumber, "구성: 첫 웨이브가 시작됐다");
            float pending = Gm.Waves.EarliestPendingImpactSeconds;
            line = Second();
            StringAssert.DoesNotContain("약", line, "웨이브가 시작되면 더는 예상이 아니다");
            Assert.AreEqual(Exact(Whole(pending)), line);
            Assert.AreEqual("운석 이벤트 1", Lines()[0]);

            // 웨이브가 멈춰도 이미 대기 중인 운석은 그대로 센다 (멈추는 것은 다음 웨이브의 예상뿐이다)
            Gm.Waves.Running = false;
            Assert.IsTrue(float.IsPositiveInfinity(Gm.Waves.NextWaveImpactEstimateSeconds), "구성: 멈춘 웨이브는 예상이 없다");
            Assert.AreEqual(Exact(Whole(pending)), Second());
        }

        [Test]
        public void WithNoMeteorsAndTheWavesStopped_TheLineIsADash()
        {
            Assert.IsFalse(Gm.Waves.Running, "구성: 웨이브가 멈춰 있다");
            Assert.AreEqual(Nothing, Second());
            Assert.AreEqual("운석 이벤트 " + Gm.Waves.WaveNumber, Lines()[0]);
        }

        [Test]
        public void WhenTheGameIsOver_TheSecondLineSaysItEnded_EvenWithMeteorsFalling()
        {
            Gm.Waves.Running = true;
            SpawnMeteorAway(30f);
            Assert.AreEqual(Exact("30"), Second(), "구성: 게임 중에는 착탄 시간");
            Gm.Planet.SetLife(0f);
            Assert.AreEqual(GameState.GameOver, Gm.State, "구성: 행성이 죽어 게임오버");
            string[] lines = Lines();
            Assert.AreEqual("종료", lines[1]);
            Assert.AreEqual("운석 이벤트 " + Gm.Waves.WaveNumber, lines[0]);

            SelectMultiplier(8);
            StringAssert.Contains("<b>x8</b>", Lines()[0], "게임오버에도 배속 태그는 1줄에 남는다");
            Assert.AreEqual("종료", Second());
        }

        [Test]
        public void TheText_IsRebuiltOnlyWhenAVisibleIntegerChanges_AcrossAWholeCountdown()
        {
            Meteor meteor = SpawnMeteorAway(203.2f);
            hud.RefreshNow();
            int start = hud.WaveWriteCount;
            for (int i = 0; i < 50; i++) hud.RefreshNow();
            Assert.AreEqual(start, hud.WaveWriteCount, "같은 상태로 50번 갱신해도 문자열을 새로 만들지 않는다");

            // 0.05초씩 운석을 떨어뜨리며 (203초 -> 3초) 화면에 보이는 숫자가 바뀐 횟수만큼만 다시 만드는지 본다: 10초 이상은 초마다, 10초 미만은 0.1초마다
            string previous = ShownNumber(meteor.SecondsToImpact);   // 지금 화면에 있는 숫자 (위에서 이미 만들어 둔 글자)
            int expected = 0;
            int steps = 0;
            for (; steps < 6000 && meteor.SecondsToImpact > 3f; steps++)
            {
                meteor.Advance(0.05f);
                hud.RefreshNow();
                string shown = ShownNumber(meteor.SecondsToImpact);
                if (shown != previous)
                {
                    expected++;
                    previous = shown;
                }
            }
            int rebuilt = hud.WaveWriteCount - start;
            Assert.Greater(steps, 3000, "구성: 운석이 수천 걸음 떨어졌다");
            Assert.Less(meteor.SecondsToImpact, 3.1f, "구성: 3초 가까이 내려왔다");
            Assert.AreEqual(expected, rebuilt, "문자열을 새로 만든 횟수 = 화면에 보이는 숫자가 바뀐 횟수 (" + steps + "걸음)");
            Assert.Less(rebuilt, steps / 2, "걸음마다 다시 만들지 않는다");
            StringAssert.Contains("<b>" + previous + "</b>", Second(), "마지막 글자");
            Metric.Log($"HUD 착탄 시간 카운트다운 203초 -> {meteor.SecondsToImpact:F1}초 ({steps}걸음): 문자열을 새로 만든 횟수 {rebuilt} (숫자가 바뀐 횟수 {expected})");
        }

        /// <summary>화면에 보여야 할 숫자 글자 (HUD 와 따로 쓴 규칙: 반올림한 10분의 1초가 10.0 미만이면 소수 첫째 자리, 아니면 정수 초)</summary>
        static string ShownNumber(float seconds)
        {
            double tenths = Math.Floor(Math.Max(0.0, seconds) * 10.0 + 0.5);
            if (tenths < 100.0) return (tenths / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            return Math.Floor(seconds + 0.5).ToString("0", CultureInfo.InvariantCulture);
        }

        [Test]
        public void TheWavePanelKey_IncludesTheTenthsMode_SoTheSameIntegerIsRedrawnWhenOnlyTheModeChanges()
        {
            // 웨이브 패널의 키는 (웨이브 번호, 배속, 실제 배속, 종류, 값, 10분의 1초 모드). 4.5초는 값 45 + 10분의 1초 모드("4.5"), 45초는 값 45 + 정수 초 모드("45") -
            // 값(정수)이 같으니 모드가 키에서 빠지면 HUD 가 '바뀐 것이 없다'고 보고 글자를 낡은 채로 둔다. 실제 플레이에서 일어나는 방향으로 확인한다:
            // 가까운 운석이 닿고 나서 다음 운석이 먼 곳에 있는 경우 (10분의 1초 모드 -> 정수 초 모드), 그리고 되돌아오는 경우.
            // 사이에 HUD 를 갱신하지 않는다 (갱신하면 운석이 없는 순간의 '-' 로 키가 바뀌어 같은 정수가 이어지는 상황이 사라진다). 이 시험을 따로 둔 것은 앞의 시험 실패에 가려지지 않게 하려는 것이다.
            var cases = new (float near, string nearText, float far, string farText)[]
            {
                (4.5f, "4.5", 45f, "45"),
                (9.9f, "9.9", 99f, "99"),
                (5.0f, "5.0", 50f, "50"),
            };
            var report = new StringBuilder();
            foreach (var row in cases)
            {
                string tag = row.nearText + "초 <-> " + row.farText + "초";
                Meteor near = SpawnMeteorAway(row.near);
                Assert.AreEqual(Exact(row.nearText), Second(), tag + ": 10분의 1초 모드로 시작한다");
                int writes = hud.WaveWriteCount;

                // 10분의 1초 모드 -> 정수 초 모드: 화면의 정수(45 · 99 · 50)는 그대로이고 모드만 바뀐다
                Object.DestroyImmediate(near.gameObject);
                Meteor far = SpawnMeteorAway(row.far);
                Assert.AreEqual(Exact(row.farText), Second(), tag + ": 정수 초 모드로 바뀌었다 (모드가 키에 없으면 '" + row.nearText + "' 가 낡은 채 남는다)");
                Assert.AreEqual(writes + 1, hud.WaveWriteCount, tag + ": 모드가 바뀌었으니 글자를 다시 만들었다");

                // 되돌아오기: 정수 초 모드 -> 10분의 1초 모드
                Object.DestroyImmediate(far.gameObject);
                near = SpawnMeteorAway(row.near);
                Assert.AreEqual(Exact(row.nearText), Second(), tag + ": 다시 10분의 1초 모드 (모드가 키에 없으면 '" + row.farText + "' 가 낡은 채 남는다)");
                Assert.AreEqual(writes + 2, hud.WaveWriteCount, tag + ": 글자를 다시 만들었다 (되돌아옴)");
                Object.DestroyImmediate(near.gameObject);
                report.Append(tag).Append(" / ");
            }
            Metric.Log("HUD 웨이브 패널 키(10분의 1초 모드 포함): 같은 정수의 두 모드가 서로 다른 글자로 바뀐다 - " + report);
        }

        // ── 철거 진행 막대 ──────────────────────────────────────

        [Test]
        public void TheHoldBar_IsPlacedByItsLayoutBox_StartsHidden_AndLeavesThePanelSizesAlone()
        {
            HudHoldBar bar = hud.HoldBar;
            UiBox box = HudHoldBar.Box;
            RectTransform rect = bar.Rect;
            Assert.AreSame(hud.Canvas.transform, rect.parent, "캔버스 바로 아래");
            Assert.AreEqual(box.Anchor, rect.anchorMin);
            Assert.AreEqual(box.Anchor, rect.anchorMax);
            Assert.AreEqual(box.Pivot, rect.pivot);
            Assert.AreEqual(box.Position, rect.anchoredPosition);
            Assert.AreEqual(box.Size, rect.sizeDelta);
            Assert.AreEqual(new Vector2(0.5f, 0.5f), box.Anchor, "십자선(화면 가운데) 기준");
            Assert.AreEqual(new Vector2(0f, -36f), box.Position, "십자선 아래 36px");
            Assert.AreEqual(new Vector2(80f, 8f), box.Size);
            Assert.IsFalse(rect.gameObject.activeSelf, "평소에는 꺼져 있다");
            Assert.IsFalse(bar.Visible);

            // 웨이브 패널 크기는 그대로다 (패널 430x92, 글자 상자 404x80) - 두 줄이 이 안에 들어간다
            var topRight = (RectTransform)hud.Canvas.transform.Find("TopRight");
            Assert.IsNotNull(topRight, "운석 이벤트 패널");
            Assert.AreEqual(new Vector2(430f, 92f), topRight.sizeDelta, "운석 이벤트 패널 크기");
            var waveLabel = (RectTransform)topRight.Find("Wave");
            Assert.IsNotNull(waveLabel, "운석 이벤트 글자 상자");
            Assert.AreEqual(new Vector2(404f, 80f), waveLabel.sizeDelta, "운석 이벤트 글자 상자 크기");
        }

        [Test]
        public void TheHoldBar_IsHiddenAtRest_ShowsTheProgressWhileTheInteractorReportsIt_AndHidesOnRelease()
        {
            Turret turret = world.SpawnTurret(TestWorld.Dir(30f, 70f));
            Aim(turret);
            HudHoldBar bar = hud.HoldBar;
            Assert.IsFalse(bar.Visible, "누르지 않으면 숨어 있다");
            Assert.IsFalse(bar.Rect.gameObject.activeSelf);
            Assert.AreEqual(string.Empty, bar.Label);
            Assert.AreEqual(0f, bar.FillRatio, 0f);

            // 새로 누른 순간: 시작만 한다 (0%)
            HoldDemolish(turret, 0f);
            hud.RefreshNow();
            Assert.IsTrue(bar.Visible, "길게 누르는 중에는 보인다");
            Assert.IsTrue(bar.Rect.gameObject.activeSelf);
            Assert.AreEqual(0, bar.Percent);
            Assert.AreEqual("철거 0%  " + turret.DisplayName, bar.Label);
            Assert.AreEqual("철거 0%  " + turret.DisplayName, hud.PromptContent, "라벨은 하단 안내 줄에 뜬다");

            // 1초 중 0.62초
            Assert.IsFalse(interactor.StepDemolish(0.62f, true, true, turret));
            hud.RefreshNow();
            Assert.AreEqual(interactor.DemolishProgress, 0.62f, 1e-4f, "구성: 상호작용 컴포넌트가 62% 를 알린다");
            Assert.AreEqual(62, bar.Percent);
            Assert.AreEqual(0.62f, bar.FillRatio, 1e-4f);
            Assert.AreEqual(0.62f, bar.FillRect.anchorMax.x, 1e-4f, "채움 사각형의 오른쪽 끝이 진행 비율");
            Assert.AreEqual(1f, bar.FillRect.anchorMax.y, 0f);
            Assert.AreEqual(0f, bar.FillRect.anchorMin.x, 0f);
            Assert.AreEqual("철거 62%  기관총 포탑", bar.Label, "명세 예: '철거 62%  <건물 이름>'");
            Assert.AreEqual("철거 62%  기관총 포탑", hud.PromptContent);
            Assert.AreSame(turret, interactor.DemolishTarget, "구성: 대상은 포탑");

            // 같은 값으로 다시 갱신해도 라벨을 다시 만들지 않는다
            int writes = bar.LabelWriteCount;
            for (int i = 0; i < 20; i++) hud.RefreshNow();
            Assert.AreEqual(writes, bar.LabelWriteCount, "퍼센트 · 동사 · 대상이 그대로면 라벨을 다시 만들지 않는다");

            // 놓으면 사라진다 (취소)
            ReleaseDemolish(turret);
            hud.RefreshNow();
            Assert.IsFalse(interactor.DemolishHolding, "구성: 취소됐다");
            Assert.IsFalse(bar.Visible, "놓으면 숨는다");
            Assert.IsFalse(bar.Rect.gameObject.activeSelf);
            Assert.AreEqual(string.Empty, bar.Label);
            Assert.AreEqual(HudView.DemolishHintText, hud.PromptContent, "막대가 사라지면 다시 철거 안내 (아직 건물을 바라본다)");
            Assert.IsNotNull(turret, "취소했으니 건물은 그대로");
            Assert.IsFalse(turret.IsDestroyed);
        }

        [Test]
        public void TheBar_CanBeDrivenDirectly_ForOtherHoldActionsLikeGathering()
        {
            // 4단계 채집이 같은 막대를 쓴다: 건물이 아닌 대상은 이름 문자열로 (같은 문자열 참조면 바뀌지 않은 것으로 본다)
            HudHoldBar bar = hud.HoldBar;
            bar.ExternalControl = true;   // 시험 이음매: HUD 갱신이 상호작용 컴포넌트를 읽어 덮어쓰지 않는다
            const string wood = "나무";
            bar.ShowNamed("채집", 0.25f, wood);
            hud.RefreshNow();
            Assert.IsTrue(bar.Visible);
            Assert.AreEqual(25, bar.Percent);
            Assert.AreEqual("채집 25%  나무", bar.Label);
            Assert.AreEqual("채집 25%  나무", hud.PromptContent, "라벨은 같은 안내 줄에 뜬다");

            int writes = bar.LabelWriteCount;
            bar.ShowNamed("채집", 0.25f, wood);
            Assert.AreEqual(writes, bar.LabelWriteCount, "같은 값이면 라벨을 다시 만들지 않는다");
            bar.ShowNamed("채집", 0.26f, wood);
            Assert.AreEqual(writes + 1, bar.LabelWriteCount, "퍼센트가 바뀌면 다시 만든다");
            Assert.AreEqual("채집 26%  나무", bar.Label);

            bar.Hide();
            hud.RefreshNow();
            Assert.IsFalse(bar.Visible);
            Assert.AreEqual(string.Empty, bar.Label);
            Assert.AreEqual(string.Empty, hud.PromptContent, "막대가 사라지면 안내 줄도 비는다 (바라보는 건물이 없다)");
            bar.Hide();   // 이미 꺼져 있으면 아무것도 하지 않는다
            Assert.IsFalse(bar.Visible);
        }

        // ── 하단 안내 줄의 철거 안내 ─────────────────────────────

        [Test]
        public void LookingAtABuilding_ShowsTheDemolishHint_ButNotForABuildingThatCannotBeDemolished()
        {
            Turret turret = world.SpawnTurret(TestWorld.Dir(30f, 70f));
            hud.RefreshNow();
            Assert.AreEqual(string.Empty, hud.PromptContent, "건물을 바라보지 않으면 안내가 없다");

            Aim(turret);
            Assert.AreEqual(HudView.DemolishHintText, hud.PromptContent);
            Assert.AreEqual("[X] 길게 눌러 철거", hud.PromptContent, "명세 문구");

            Aim(null);
            Assert.AreEqual(string.Empty, hud.PromptContent, "시선을 돌리면 사라진다");

            // 경보 · 발사 중인 핵 사일로는 철거할 수 없다: X 를 눌러도 시작하지 않으니 안내하지 않는다
            var silo = (NukeSilo)world.SpawnBuilding(BuildingKind.NukeSilo, TestWorld.Dir(80f, 60f));
            Aim(silo);
            Assert.IsNull(Gm.Buildings.CanDemolish(silo), "구성: 대기 중인 사일로는 철거할 수 있다");
            Assert.AreEqual(HudView.DemolishHintText, hud.PromptContent, "철거할 수 있는 사일로에는 안내");
            foreach (NukeState state in new[] { NukeState.Warning, NukeState.Launching })
            {
                SiloStateProperty.SetValue(silo, state);
                hud.RefreshNow();
                Assert.AreEqual(NukeSilo.DemolishBlockedMessage, Gm.Buildings.CanDemolish(silo), "구성: " + state + " 중에는 철거할 수 없다");
                Assert.AreEqual(string.Empty, hud.PromptContent, state + ": 철거할 수 없으니 안내가 없다");
            }
            SiloStateProperty.SetValue(silo, NukeState.Reloading);
            hud.RefreshNow();
            Assert.AreEqual(HudView.DemolishHintText, hud.PromptContent, "재장전 중에는 철거할 수 있다");
        }

        [Test]
        public void TheDemolishHint_IsTheLowestPriorityPrompt_AndTheHoldLabelIsAboveTheOthers()
        {
            Turret turret = world.SpawnTurret(TestWorld.Dir(30f, 70f));
            Aim(turret);
            Assert.AreEqual(HudView.DemolishHintText, hud.PromptContent, "구성: 건물을 바라보면 철거 안내");

            // Use the real nearby-item query so count, legacy amount and typed resources agree.
            Debris first = Debris.SpawnItem(Gm, Gm.Planet, Gm.Player.transform.position, ItemId.Ore, 10, landImmediately: true);
            Debris second = Debris.SpawnItem(Gm, Gm.Planet, Gm.Player.transform.position, ItemId.Ore, 20, landImmediately: true);
            Assert.IsNotNull(first);
            Assert.IsNotNull(second);
            void QueryDebris(bool present)
            {
                first.gameObject.SetActive(present);
                second.gameObject.SetActive(present);
                CountDebrisMethod.Invoke(interactor, new object[] { Gm.Config.player.pickupRadius });
                Assert.AreEqual(present ? 2 : 0, interactor.NearbyDebrisCount);
                Assert.AreEqual(present ? 30 : 0, interactor.NearbyDebrisAmount);
                Assert.AreEqual(new ResourceCost(0, present ? 30 : 0), interactor.NearbyDebrisResources);
            }

            // 파편 줍기 안내가 더 높다
            QueryDebris(true);
            hud.RefreshNow();
            Assert.AreEqual("[E] 파편 줍기  (광석 +30)", hud.PromptContent, "파편 줍기가 철거 안내보다 먼저");
            QueryDebris(false);
            hud.RefreshNow();
            Assert.AreEqual(HudView.DemolishHintText, hud.PromptContent, "파편이 없으면 다시 철거 안내");

            // 우주선 건조소를 바라보면 건조 안내가 더 높다
            LaunchPad pad = world.SpawnLaunchPad(TestWorld.Dir(60f, 40f));
            Aim(pad);
            ResourceCost cost = Gm.Ships.BuildCost;
            Assert.AreEqual(HudView.ShipBuildPromptText(cost, Gm.Wallet.CanAfford(cost)), hud.PromptContent, "건조소: 우주선 건조 안내가 철거 안내보다 먼저");
            Aim(turret);

            // 길게 누르는 중의 진행 라벨은 모든 안내보다 높다
            QueryDebris(true);
            HoldDemolish(turret, 0.4f);
            hud.RefreshNow();
            Assert.AreEqual("철거 40%  " + turret.DisplayName, hud.PromptContent, "진행 라벨이 파편 줍기 안내보다 먼저");
            ReleaseDemolish(turret);
            hud.RefreshNow();
            Assert.AreEqual("[E] 파편 줍기  (광석 +30)", hud.PromptContent, "놓으면 다시 파편 줍기");

            // 조작이 멈춰 있으면(커서가 풀렸으면) 조작 재개 안내가 가장 높고 철거 안내는 없다
            QueryDebris(false);
            hud.RefreshNow();
            Assert.AreEqual(HudView.DemolishHintText, hud.PromptContent);
            Gm.CursorLockEnabled = true;
            Gm.CursorControl = new FakeCursor();   // LockState None: 커서가 풀린 상태
            hud.RefreshNow();
            Assert.IsFalse(Gm.InputLive, "구성: 커서가 풀려 입력이 멈췄다");
            Assert.AreEqual(HudView.PausedPromptText, hud.PromptContent, "조작 재개 안내가 가장 높다");
        }

        [Test]
        public void WhenTheGameIsOver_ThereIsNoDemolishHint()
        {
            Turret turret = world.SpawnTurret(TestWorld.Dir(30f, 70f));
            Aim(turret);
            Assert.AreEqual(HudView.DemolishHintText, hud.PromptContent, "구성: 게임 중에는 철거 안내");
            Gm.Planet.SetLife(0f);
            Assert.AreEqual(GameState.GameOver, Gm.State);
            hud.RefreshNow();
            Assert.AreEqual(string.Empty, hud.PromptContent, "게임오버에서는 조작이 죽어 있어 X 가 듣지 않으니 안내도 없다");
        }

        [Test]
        public void WhilePiloting_TheHoldBarAndTheDemolishHintAreHidden_AndTheTagShowsTheActualAcceleratedLoop()
        {
            Turret turret = world.SpawnTurret(TestWorld.Dir(30f, 70f));
            Aim(turret);
            HoldDemolish(turret, 0.5f);
            hud.RefreshNow();
            Assert.IsTrue(hud.HoldBar.Visible, "구성: 걷는 동안에는 막대가 보인다");

            HudShipTestUtil.BuildAndBoard(world, out _);
            Assert.IsTrue(Gm.Ships.IsPiloting, "구성: 조종 중");
            hud.RefreshNow();
            Assert.IsFalse(hud.HoldBar.Visible, "우주선을 몰 때의 X 는 감속 보조라 철거 막대는 숨는다");
            Assert.IsFalse(hud.HoldBar.Rect.gameObject.activeSelf);
            Assert.AreEqual(string.Empty, hud.PromptContent, "조종 중에는 안내 줄이 비어 있다 (철거 안내도 없다)");
            Assert.IsTrue(hud.ShipPanelShown, "구성: 우주선 계기 패널이 켜졌다");

            // 6차 1단계: 조종 중에도 세계·선박 입력을 같은 배속 구동기가 진행한다.
            world.UseMultiplier(16);
            Gm.Sim.BeginFrame();
            Gm.Sim.RunFrame(1f / 60f);
            string line = Lines()[0];
            Assert.IsTrue(Gm.Sim.DrivesThisFrame);
            Assert.AreEqual(16, Gm.Sim.EffectiveMultiplier, 1e-3f);
            StringAssert.Contains("<b>x16</b>", line, "조종 중에도 실제로 진행한 배속을 표시한다");
            StringAssert.DoesNotContain("조종 중 x1", line);
            StringAssert.DoesNotContain("실제", line, "구동 상한에 걸리지 않으면 추가 꼬리표가 없다");

            Gm.Config.devTools.maxStepsPerFrame = 8;
            Gm.Sim.BeginFrame();
            Gm.Sim.RunFrame(1f / 60f);
            StringAssert.Contains("x16 (실제 x8.0)", Lines()[0], "조종 중에도 실제 상한 손실은 같은 방식으로 표시한다");
            Assert.AreEqual(Nothing, Second(), "조종 배속 표시는 착탄 두번째 줄을 바꾸지 않는다");
        }

        // ── 실제 Update 순서: 키 -> 구동기 -> HUD ─────────────────

        [UnityTest]
        public IEnumerator TheTag_FollowsTheBracketKeys_InTheFrameThePressIsRead()
        {
            var input = (FakeInput)GameInput.Source;
            string wave = "운석 이벤트 " + Gm.Waves.WaveNumber;
            Assert.AreEqual(wave, hud.WaveContent.Split('\n')[0], "구성: x1 에는 태그가 없다");

            input.TimeScaleStepPressed = 1;   // ]
            yield return null;
            input.TimeScaleStepPressed = 0;
            Assert.AreEqual(2, Gm.Sim.Multiplier, "] 한 번: x2");
            StringAssert.Contains("<b>x2</b>", hud.WaveContent, "키를 읽은 프레임에 HUD 가 태그를 보인다 (구동기가 먼저, HUD 가 나중)");
            StringAssert.DoesNotContain("실제", hud.WaveContent, "x2 는 상한에 걸리지 않는다");

            yield return null;
            StringAssert.Contains("<b>x2</b>", hud.WaveContent, "키를 놓은 뒤에도 배속은 유지된다");

            input.TimeScaleStepPressed = -1;  // [
            yield return null;
            input.TimeScaleStepPressed = 0;
            Assert.AreEqual(1, Gm.Sim.Multiplier, "[ 한 번: x1");
            Assert.AreEqual(wave, hud.WaveContent.Split('\n')[0], "x1 로 돌아오면 태그가 사라진다");
        }

        // ── 글자 크기 ───────────────────────────────────────────

        [Test]
        public void TheLongestWavePanelTexts_StillFitTheTwoLineLabel()
        {
            var panel = (RectTransform)hud.Canvas.transform.Find("TopRight");
            var labelRect = (RectTransform)panel.Find("Wave");
            Text label = labelRect.GetComponent<Text>();
            string hex = UiKit.Hex(UiKit.Warn);
            var texts = new[]
            {
                HudText.WavePanel(123, 64, 319, hex, false, EtaKind.Estimate, 99999, false),   // 가장 긴 1줄 (세 자리 웨이브 + 실제 배속) + 가장 긴 2줄 (약 + 다섯 자리)
                HudText.WavePanel(12, 64, 319, hex, false, EtaKind.Exact, 99999, false),
                HudText.WavePanel(12, 1, 0, hex, false, EtaKind.Exact, 45, true),
                HudText.WavePanel(12, 1, 0, hex, true, EtaKind.None, 0, false),
            };
            var report = new StringBuilder();
            foreach (string text in texts)
            {
                label.text = text;
                float width = label.preferredWidth, height = label.preferredHeight;
                if (float.IsNaN(width) || float.IsInfinity(width) || float.IsNaN(height) || float.IsInfinity(height))
                {
                    Assert.Ignore("글꼴 · 캔버스 배율을 쓸 수 없는 환경이라 글자 크기를 잴 수 없다 (그래픽 장치 없이 실행)");
                }
                Assert.LessOrEqual(width, labelRect.rect.width, "글자 가로 '" + text.Replace('\n', '/') + "'");
                Assert.LessOrEqual(height, labelRect.rect.height, "글자 세로 (두 줄) '" + text.Replace('\n', '/') + "'");
                report.Append(width.ToString("F1", CultureInfo.InvariantCulture)).Append('x').Append(height.ToString("F1", CultureInfo.InvariantCulture)).Append(" / ");
            }
            Metric.Log("HUD 운석 이벤트 패널 글자 크기 (상자 404x80, 글자 " + label.fontSize + "): " + report);
        }

        // ── 정상 상태 할당 ──────────────────────────────────────

        /// <summary>
        /// 같은 상태로 HUD 를 Iterations 번 갱신하며 할당을 잰다 (<see cref="HudAllocationPlayTests"/> 의 측정 도구): 관리 힙 증가가 0 바이트이고,
        /// 웨이브 글자 · 진행 라벨을 새로 만든 횟수도 0 이어야 한다.
        /// </summary>
        void AssertSteady(string state, StringBuilder report)
        {
            Gm.Power.Refresh();
            Gm.Detection.Refresh();
            for (int i = 0; i < 5; i++) hud.RefreshNow();
            int waveWrites = hud.WaveWriteCount;
            int labelWrites = hud.HoldBar.LabelWriteCount;
            long bytes = HudAllocationPlayTests.MeasureMinBytes(Iterations, hud.RefreshNow);
            Assert.AreEqual(0L, bytes, state + ": 같은 상태로 " + Iterations + "번 갱신해도 할당 0바이트");
            Assert.AreEqual(waveWrites, hud.WaveWriteCount, state + ": 웨이브 글자를 새로 만든 횟수 0");
            Assert.AreEqual(labelWrites, hud.HoldBar.LabelWriteCount, state + ": 진행 라벨을 새로 만든 횟수 0");
            report.Append(state).Append(' ').Append(bytes).Append("바이트; ");
        }

        [Test]
        public void InEverySteadyState_TheWavePanelTheHoldBarAndThePromptAllocateNothing()
        {
            var report = new StringBuilder();
            Turret turret = world.SpawnTurret(TestWorld.Dir(30f, 70f));

            // ① 운석도 웨이브도 없다 ("-")
            Assert.AreEqual(Nothing, Second());
            AssertSteady("착탄 없음 (-)", report);

            // ② 시간 배속 태그: x16, 그리고 구동이 잘려 실제 배속 꼬리표가 붙은 x64
            SelectMultiplier(16);
            StringAssert.Contains("<b>x16</b>", Lines()[0]);
            AssertSteady("x16 태그", report);
            world.UseMultiplier(64);
            Gm.Config.devTools.maxStepsPerFrame = 8;
            Gm.Sim.BeginFrame();
            Gm.Sim.RunFrame(1f / 60f);
            StringAssert.Contains("x64 (실제 x8.0)", Lines()[0]);
            AssertSteady("x64 실제 배속 꼬리표", report);
            world.UseMultiplier(1, forceDriver: false);
            Gm.Config.devTools.maxStepsPerFrame = 128;

            // ③ 첫 웨이브 전 예상 ("약")
            Gm.Waves.Running = true;
            StringAssert.StartsWith("운석 착탄까지 약", Second());
            AssertSteady("예상 (약)", report);
            Gm.Waves.Running = false;

            // ④ 떨어지는 운석: 정수 초, 소수 첫째 자리
            Meteor far = SpawnMeteorAway(203f);
            Assert.AreEqual(Exact("203"), Second());
            AssertSteady("정확 203초", report);
            Meteor near = SpawnMeteorAway(4.5f);
            Assert.AreEqual(Exact("4.5"), Second());
            AssertSteady("정확 4.5초", report);
            Object.DestroyImmediate(near.gameObject);
            Object.DestroyImmediate(far.gameObject);

            // ⑤ 생성 대기 중인 운석만
            Gm.Waves.StartWave();
            Assert.AreEqual(0, Meteor.Active.Count);
            StringAssert.DoesNotContain("약", Second());
            AssertSteady("대기 중인 운석", report);

            // ⑥ 철거 안내, 그리고 길게 누르는 중의 진행 막대 (62%)
            Aim(turret);
            Assert.AreEqual(HudView.DemolishHintText, hud.PromptContent);
            AssertSteady("철거 안내", report);
            HoldDemolish(turret, 0.62f);
            hud.RefreshNow();
            Assert.AreEqual(62, hud.HoldBar.Percent);
            AssertSteady("철거 진행 62%", report);
            ReleaseDemolish(turret);

            // ⑦ 게임오버 ("종료")
            Gm.Planet.SetLife(0f);
            Assert.AreEqual("종료", Second());
            AssertSteady("게임오버 (종료)", report);

            Metric.Log($"HUD 웨이브 패널 · 철거 막대 정상 상태 할당(같은 프레임에서 갱신 {Iterations}번, GetTotalMemory 차이): " + report);
        }
    }
}
