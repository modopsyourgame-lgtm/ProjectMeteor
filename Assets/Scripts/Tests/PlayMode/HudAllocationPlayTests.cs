using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 전역 HUD 의 힙 할당 (2차 10단계): 내용이 바뀌지 않는 프레임(정상 상태)에 HUD 갱신이 0 바이트를 쓰는가. 모든 글자는 보이는 값(정수)의 키가 바뀔 때만 문자열을 새로 만든다.
    /// 같은 프레임 안에서 <see cref="HudView.RefreshNow"/> + <see cref="HudView.RefreshMarkersNow"/>(Update + LateUpdate 가 하는 일)를 1000번 부르며 관리 힙 사용량 <c>GC.GetTotalMemory(false)</c> 의 차이를 잰다.
    /// <b>측정 도구 주의</b>: Unity Mono 에서 <c>GC.GetAllocatedBytesForCurrentThread()</c> 는 항상 0 을 돌려줘서 쓸 수 없다(대조군으로 확인) - 그래서 0 이 나와도 의미가 없는 도구로 '할당 0' 을 단정하지 않도록
    /// 알려진 할당(문자열 연결 · 배열)이 잡히는 도구(GetTotalMemory)를 쓰고, 측정 도중 수집(GC)이 일어난 시도는 버리고 다시 잰다.
    /// <b>측정 상태 맞추기(수정 라운드 11)</b>: 같은 코드가 실행마다 통과/실패했다 - 수집이 막 일어난 뒤에는 작은 할당이 수집이 남긴 빈 칸을 재사용해서 힙 사용량이 늘지 않아(알려진 할당도 0 으로 보여)
    /// '0 바이트' 단정이 아무것도 증명하지 못하는 상태가 된다. 그래서 잴 때마다 먼저 <see cref="PrimeHeap"/> 으로 빈 칸을 산 객체로 채워 이후의 작은 할당이 힙을 늘리게(= 잡히게) 한다.
    /// 값이 바뀌는 경우(낙하 구역 반경이 커지는 중)는 바뀐 프레임에만 문자열을 새로 만드는지(쓰기 횟수가 정수 m 이 바뀐 횟수와 같은지)와 그때의 바이트를 본다.
    /// 건설 메뉴가 열려 있는 상태(건설은 정상 플레이 중 가장 자주 있는 상태)도 같다: 도구 · 안내 문구를 정하는 값 · 도구별 비용 · 살 수 있는지가 그대로이면 0 바이트이고 바뀌는 때만 다시 만든다 (수정 라운드 11).
    /// 3차 5단계: 조준 건물 정보도 실제 표시 문자열과 같은 정밀도의 재사용 키로 비교하여 바뀔 때만 다시 만든다. 기존 경로를 같은 실행에서 켜서 알려진 할당 대조군을 측정한다.
    /// 3차 2단계: 우주선 옆의 탑승 안내 · 조종 중(착륙해 있음 / 날고 있음)의 우주선 계기 패널도 같은 정상 상태는 0 바이트다 (로켓 목적지 선택 화면 · 비행 중 구간은 없어졌다).
    /// 3차 3단계: 건설 메뉴가 도구 14개(전선 기둥 줄 3개 더)가 되었고, 전선 도구로 첫 건물을 고르면 메뉴 맨 아래에 미리보기 정보 줄(길이 · 최대 · 비용 / 이유)이 뜬다 - 정수 키(판정 · 정수 미터 · 최대 · 비용 · 빈 땅 여부)가
    /// 그대로이면 이 상태도 0 바이트다. 조준 건물 정보 패널의 '전선 연결 n/m' 줄도 정수 둘이 그대로이면 같은 문자열을 쓴다.
    /// 5차 1단계: 우상단 웨이브 패널('운석 착탄까지' · 배속 태그) · 철거 진행 막대 · 철거 안내의 정상 상태는 <see cref="HudTimerPlayTests"/> 가 이 파일의 측정 도구(<c>MeasureMinBytes</c>)로 잰다.
    /// </summary>
    public class HudAllocationPlayTests
    {
        const int Iterations = 1000;

        TestWorld world;
        HudView hud;

        GameManager Gm => world.Gm;

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            GameInput.ResetToDevice();
            HudShipTestUtil.DestroyShip(world);
            world?.Dispose();
        }

        IEnumerator Setup()
        {
            world = TestWorld.Create(c =>
            {
                foreach (MeteorConfig m in c.meteors) m.fallSpeed = 0.001f;
            }, withPlayer: true, asteroids: true);
            world.Planet.RotationSpeedDeg = 0f;
            GameInput.Source = new FakeInput();
            world.CreateCamera();
            var go = new GameObject("HUD (Test)");
            world.Track(go);
            hud = go.AddComponent<HudView>();
            yield return null;
            yield return null;
        }

        /// <summary>관리 힙 사용량 (바이트)</summary>
        static long Used() => GC.GetTotalMemory(false);

        /// <summary>
        /// 측정 상태 맞추기: 이전 수집이 남긴 빈 칸을 크기 부류마다 '산' 객체로 채운다.
        /// 수집 뒤에는 작은 할당이 수집이 남긴 칸(게으른 청소를 기다리는 블록)을 재사용해 힙 사용량이 안 늘고, 알려진 할당도 0 이나 일부만 잡힌다 (같은 HUD 갱신 1000번이 수집 직후에는 0 · 69KB · 176KB,
        /// 수집이 없던 때는 약 430KB 로 잡혔다 - 임시 진단으로 확인). 크기 부류별로 칸이 다 차야 그 부류의 새 할당이 새 블록을 받아 증가로 잡힌다.
        /// 문자열(길이 0~120) · 바이트 배열(0~240) · 참조 배열(1~33) 각 크기마다 300개씩 산 채로 할당하며 힙이 명목 크기의 절반 이상 자랄 때까지 반복한다.
        /// 도중에 수집이 일어나 앞서 채운 부류가 다시 비었을 수 있으니, 한 바퀴가 수집 없이 모든 부류에서 첫 묶음부터 자라 보일 때까지 최대 6바퀴 한다.
        /// 만든 객체는 곧 쓰레기가 되지만 다음 수집 전까지는 재사용되지 않는다.
        /// </summary>
        static void PrimeHeap()
        {
            var live = new System.Collections.Generic.List<object>(8192);
            for (int pass = 0; pass < 6; pass++)
            {
                int collections = GC.CollectionCount(0);
                bool allSightedAtOnce = true;
                for (int kind = 0; kind < 3; kind++)
                {
                    int steps = kind == 0 ? 21 : (kind == 1 ? 16 : 17);
                    for (int step = 0; step < steps; step++)
                    {
                        long nominal = 300L * (kind == 0 ? 22 + 2 * (step * 6) : (kind == 1 ? 32 + step * 16 : 24 + 8 * (1 + step * 2)));
                        for (int batch = 0; batch < 600; batch++)
                        {
                            long before = Used();
                            for (int i = 0; i < 300; i++)
                            {
                                switch (kind)
                                {
                                    case 0: live.Add(new string('a', step * 6)); break;
                                    case 1: live.Add(new byte[step * 16]); break;
                                    default: live.Add(new object[1 + step * 2]); break;
                                }
                            }
                            if (Used() - before >= nominal / 2) break;
                            allSightedAtOnce = false;
                        }
                    }
                }
                if (allSightedAtOnce && GC.CollectionCount(0) == collections) break;
            }
            GC.KeepAlive(live);
        }

        /// <summary>
        /// body 를 count 번 부르며 힙 사용량 증가를 잰다. 도중에 수집(GC)이 일어나면(증가가 줄거나 수집 횟수가 변함) 그 시도는 버리고 최대 5번 다시 한다.
        /// 5차 1단계: <c>HudTimerPlayTests</c>(웨이브 패널 · 철거 막대)가 같은 측정 도구를 쓰도록 internal 로 열었다 (본문은 그대로).
        /// </summary>
        internal static long MeasureBytes(int count, Action body, bool prime = true,
            Action beforeAttempt = null, Action afterAttempt = null)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                // A collection can leave the same-size slots empty again before a retry.
                if (prime) PrimeHeap();
                beforeAttempt?.Invoke();
                int collections = GC.CollectionCount(0);
                long before = Used();
                for (int i = 0; i < count; i++) body();
                long after = Used();
                bool valid = GC.CollectionCount(0) == collections && after >= before;
                afterAttempt?.Invoke();
                if (valid) return after - before;
            }
            Assert.Fail("측정 도중 수집이 계속 일어났다");
            return -1;
        }

        /// <summary>
        /// '할당이 없어야 한다' 는 측정용: 같은 측정을 세 번 해서 가장 작은 값을 쓴다. 진짜 할당은 세 번 모두 잡히고, 다른 스레드(에디터 · 테스트 러너)의 우연한 할당은 한 번에만 섞이기 때문이다.
        /// </summary>
        internal static long MeasureMinBytes(int count, Action body)
        {
            long min = long.MaxValue;
            for (int trial = 0; trial < 3; trial++) min = Math.Min(min, MeasureBytes(count, body));
            return min;
        }

        internal static byte[][] PrimeKnownArrayClass(out int collections, out long growth)
        {
            // One bounded preparation, separate from the unchanged 200-array positive sample.
            // Keep every 1KB object live so these same-size allocation slots cannot be recycled during measurement.
            const int count = 4096, length = 1024;
            var live = new byte[count][];
            int startCollections = GC.CollectionCount(0);
            long before = GC.GetTotalMemory(false);
            for (int i = 0; i < count; i++) live[i] = new byte[length];
            growth = GC.GetTotalMemory(false) - before;
            collections = GC.CollectionCount(0) - startCollections;
            return live;
        }

        void RefreshBoth()
        {
            hud.RefreshNow();
            hud.RefreshMarkersNow();
        }

        void Warm()
        {
            Gm.Power.Refresh();
            Gm.Detection.Refresh();
            for (int i = 0; i < 5; i++) RefreshBoth();
        }

        [Test]
        public void TheProbe_SeesKnownAllocations_SoAZeroMeansZero()
        {
            // 대조군 1: Unity Mono 의 GC.GetAllocatedBytesForCurrentThread 는 쓸 수 없다 (알려진 할당에도 0)
            long thread0 = GC.GetAllocatedBytesForCurrentThread();
            object keep = null;
            for (int i = 0; i < 200; i++) keep = new byte[1024];
            long threadDelta = GC.GetAllocatedBytesForCurrentThread() - thread0;

            // 대조군 2: GetTotalMemory 는 잡는다 - 1KB 배열 200개, 그리고 짧은 문자열 연결 5000번(각 수십 바이트).
            // GetTotalMemory 는 힙 청크(수 KB) 단위로 늘어서 작은 합계(수 KB)는 0 으로 보일 수 있다 - 그래서 대조군도 수백 KB 규모로 잡는다.
            const int stringCount = 5000;
            var retained = new byte[200][];
            byte[][] priming = null;
            long arrays = MeasureBytes(1, () =>
            {
                for (int i = 0; i < retained.Length; i++) retained[i] = new byte[1024];
            }, prime: false, beforeAttempt: () => priming = PrimeKnownArrayClass(out _, out _));
            GC.KeepAlive(priming);
            GC.KeepAlive(retained);
            string text = "";
            int counter = 0;
            long strings = MeasureBytes(stringCount, () => text = "낙하 구역 반경 " + (counter++) + " m");
            long nothing = MeasureBytes(Iterations, () => counter += 0);
            Assert.IsNotNull(keep);
            Assert.IsNotNull(text);
            Assert.AreEqual(0L, threadDelta, "(확인) GetAllocatedBytesForCurrentThread 는 알려진 200KB 할당에도 0 이다 -> 쓰지 않는다");
            Assert.GreaterOrEqual(arrays, 150L * 1024L, "1KB 배열 200개(약 200KB)가 잡힌다");
            Assert.Greater(strings, 64L * 1024L, "문자열 연결 5000번(수백 KB)이 잡힌다");
            Assert.AreEqual(0L, nothing, "아무것도 안 하면 0");
            Metric.Log($"할당 측정 도구 대조군: GetAllocatedBytesForCurrentThread 는 200KB 할당에도 {threadDelta}바이트(쓸 수 없음) / GetTotalMemory 는 1KB 배열 200개 {arrays}바이트, 문자열 연결 {stringCount}번 {strings}바이트(1번당 약 {strings / (double)stringCount:F0}바이트), 아무것도 안 할 때 {nothing}바이트");
        }

        [Test]
        public void AfterAFullCollection_ThePrimedProbeStillSeesAKnownMixedSizeAllocation()
        {
            // 쓰레기를 많이 만든 뒤 수집하면(같은 코드가 실행마다 다른 결과를 냈던 상태) 수집이 남긴 칸 때문에 작은 할당이 힙 증가로 덜 잡히거나 아예 안 잡힌다.
            // 프라이밍한 도구는 그 직후에도 알려진 혼합 크기 할당(길이 10/25/45/70 문자열 각 1000개, 명목 약 400KB)을 대부분 잡아야 한다 - 안 잡히면 이 파일의 모든 '0 바이트' 단정이 헛것이다.
            object keep = null;
            for (int i = 0; i < 300000; i++) keep = "쓰레기 " + i;
            int gcBefore = GC.CollectionCount(0);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            int gcAfter = GC.CollectionCount(0);
            object sink = null;
            Action mixed = () =>
            {
                sink = new string('a', 10);
                sink = new string('b', 25);
                sink = new string('c', 45);
                sink = new string('d', 70);
            };
            const int sets = 1000;
            const long nominal = sets * (48L + 72L + 112L + 168L);   // 22 + 2 x 길이, 8 바이트 단위로 올림
            long unprimed = MeasureBytes(sets, mixed, prime: false);
            GC.Collect();
            long primed = MeasureBytes(sets, mixed);
            Assert.IsNotNull(keep);
            Assert.IsNotNull(sink);
            Assert.GreaterOrEqual(primed, nominal * 7 / 10, "수집 직후에도 프라이밍한 도구는 명목 " + nominal + "바이트의 70% 이상을 잡는다");
            Assert.LessOrEqual(primed, nominal * 14 / 10, "(과대 측정도 아니다)");
            Metric.Log($"할당 측정 도구 상태 맞추기: 쓰레기 30만 개를 수집한 직후(수집 횟수 {gcAfter - gcBefore}) 혼합 크기 문자열 {sets}세트(명목 {nominal}바이트)가 프라이밍 없이 {unprimed}바이트 / 프라이밍 뒤 {primed}바이트");
        }

        [UnityTest]
        public IEnumerator ResourceAndShipCostPairs_RefreshWhenOnlyTheSplitChanges_AndStayAllocationFree()
        {
            yield return Setup();
            var resources = hud.Canvas.transform.Find("TopLeft/Resources").GetComponent<UnityEngine.UI.Text>();
            world.SetFunds(150, 250);
            hud.RefreshNow();
            Assert.AreEqual("나무 <b>150</b>  광석 <b>250</b>", resources.text);
            string previous = resources.text;
            world.SetFunds(151, 249);
            hud.RefreshNow();
            Assert.AreEqual(400, Gm.Wallet.Amount);
            Assert.AreEqual("나무 <b>151</b>  광석 <b>249</b>", resources.text);
            Assert.AreNotSame(previous, resources.text, "합계가 같아도 두 잔액을 새로 표시한다");

            world.SetFunds(999999, 999999);
            Warm();
            Assert.LessOrEqual(resources.preferredWidth, resources.rectTransform.rect.width, "두 자원이 각각 여섯 자리여도 자원 줄 안에 들어간다");
            Assert.LessOrEqual(resources.preferredHeight, resources.rectTransform.rect.height);
            previous = resources.text;
            Assert.AreEqual(0L, MeasureMinBytes(Iterations, RefreshBoth), "나무/광석 자원 표시의 정상 상태 할당 0");
            Assert.AreSame(previous, resources.text);

            var interactor = Gm.Player.GetComponent<PlayerInteractor>();
            interactor.enabled = false;
            LaunchPad pad = world.SpawnLaunchPad(Vector3.down);
            typeof(PlayerInteractor).GetProperty("AimedBuilding").SetValue(interactor, pad);
            hud.RefreshNow();
            ResourceCost cost = Gm.Ships.BuildCost;
            Assert.AreEqual(HudView.ShipBuildPromptText(cost, true), hud.PromptContent);
            string before = hud.PromptContent;
            Gm.Config.spaceship.buildWood++;
            hud.RefreshNow();
            Assert.AreEqual(cost.Total, Gm.Ships.BuildCost.Total);
            Assert.AreEqual(cost.Wood + 1, Gm.Ships.BuildCost.Wood);
            Assert.AreEqual(cost.Ore - 1, Gm.Ships.BuildCost.Ore);
            Assert.AreEqual(HudView.ShipBuildPromptText(Gm.Ships.BuildCost, true), hud.PromptContent);
            Assert.AreNotSame(before, hud.PromptContent, "우주선 총점이 같아도 두 가격을 새로 표시한다");
            Warm();
            previous = hud.PromptContent;
            Assert.AreEqual(0L, MeasureMinBytes(Iterations, RefreshBoth), "두 성분 우주선 건조 안내도 정상 상태 할당 0");
            Assert.AreSame(previous, hud.PromptContent);
        }

        [UnityTest]
        public IEnumerator InTheSteadyState_TheHudRefreshAllocatesNothing_WithAndWithoutShieldsAndDetectedMeteors()
        {
            yield return Setup();

            // ① 아무것도 없는 정상 상태
            Warm();
            long empty = MeasureMinBytes(Iterations, RefreshBoth);
            Assert.AreEqual(0L, empty, "빈 세계: HUD 갱신 " + Iterations + "번 동안 할당 0바이트");

            // ② 보호막 3기(가동 · 재가동 · 무전력) + 탐지 운석 12개 + 전체 비행 중 운석 15개
            Extractor plant = world.SpawnExtractor(TestWorld.Dir(30f, 70f), 2, 1);
            ShieldGenerator active = world.SpawnShield(TestWorld.Dir(0f, 80f));
            ShieldGenerator restarting = world.SpawnShield(TestWorld.Dir(20f, 80f));
            world.SpawnShield(TestWorld.Dir(40f, 80f));
            Gm.Power.Connect(plant, active);
            Gm.Power.Connect(plant, restarting);
            active.SetHealth(200f);
            restarting.SetHealth(0f);
            restarting.Tick(120f);
            for (int i = 0; i < 12; i++) world.SpawnMeteor(MeteorSize.Small, world.Planet.Center + world.Offset(Vector3.up, 30f + i * 30f, Vector3.right) * (world.Planet.Radius + 300f));
            for (int i = 0; i < 3; i++) world.SpawnMeteor(MeteorSize.Small, world.Planet.Center + world.Offset(Vector3.up, 30f + i * 30f, Vector3.forward) * (world.Planet.Radius + 3000f));
            yield return null;   // 프레임을 하나 지나 HUD 가 새 상태를 채우게 한다
            Warm();
            Assert.AreEqual("탐지 운석 12 / 전체 15", hud.Status.DetectionContent, "구성: 탐지 12 / 전체 15");
            StringAssert.Contains("보호막 3기: 가동 1 · 재가동 1", hud.Status.ShieldContent);
            int writesBefore = hud.Status.TextWriteCount;
            long busy = MeasureMinBytes(Iterations, RefreshBoth);
            Assert.AreEqual(0L, busy, "보호막 · 탐지 운석이 있어도 내용이 그대로인 프레임은 할당 0바이트");
            Assert.AreEqual(writesBefore, hud.Status.TextWriteCount, "문자열을 새로 만든 횟수도 0");
            Assert.Greater(hud.DetectionMarkerCount, 0, "탐지 마커도 같은 호출 안에서 갱신된다");

            // ③ 우주선 옆에서 탑승 안내가 떠 있는 정상 상태 (3차 2단계). 프레임을 지나지 않고 같은 프레임에서 잰다 (플레이어가 건조소 충돌체에 밀려나지 않게)
            TestWorld.Fund(Gm.Wallet, Gm.Ships.BuildCost.Wood, Gm.Ships.BuildCost.Ore);
            LaunchPad pad = world.SpawnLaunchPad(TestWorld.Dir(250f, 20f));
            Spaceship ship = HudShipTestUtil.BuildShip(world, pad);
            HudShipTestUtil.WalkToBoardSocket(world, ship);
            Warm();
            Assert.AreEqual(HudView.ShipBoardPromptText, hud.PromptContent, "구성: 탑승 소켓 가까이에서는 탑승 안내");
            long board = MeasureMinBytes(Iterations, RefreshBoth);
            Assert.AreEqual(0L, board, "탑승 안내가 떠 있어도 내용이 그대로인 프레임은 할당 0바이트");

            // ④ 조종 중, 착륙해 있음: 우주선 계기 패널이 떠 있는 정상 상태
            Assert.IsTrue(Gm.Ships.Board(Gm.Player), "탑승");
            Warm();
            Assert.IsTrue(hud.ShipPanelShown, "구성: 조종 중에는 계기 패널이 켜진다");
            Assert.AreEqual(HudLayout.ShipPanelRows, hud.ShipPanel.VisibleRowCount, "구성: 착륙해 있으면 하차 줄까지");
            int shipWritesBefore = hud.ShipPanel.TextWriteCount;
            int statusWritesBefore = hud.Status.TextWriteCount;
            long landed = MeasureMinBytes(Iterations, RefreshBoth);
            Assert.AreEqual(0L, landed, "조종 중(착륙해 있음)에도 내용이 그대로인 프레임은 할당 0바이트");
            Assert.AreEqual(shipWritesBefore, hud.ShipPanel.TextWriteCount, "계기 패널 문자열을 새로 만든 횟수 0");
            Assert.AreEqual(statusWritesBefore, hud.Status.TextWriteCount, "상태 패널 문자열을 새로 만든 횟수도 0");

            // ⑤ 조종 중, 날고 있음 (같은 프레임이면 속도 · 고도가 그대로)
            ship.Step(0.1f, new ShipInput { LandingPressed = true, Thrust = Vector3.up });
            Assert.IsFalse(ship.IsLanded, "구성: 이륙했다");
            Warm();
            Assert.AreEqual(HudLayout.ShipPanelRows, hud.ShipPanel.VisibleRowCount, "비행 중에는 마지막 줄에 Space 착륙 명령을 표시한다");
            long flight = MeasureMinBytes(Iterations, RefreshBoth);
            Assert.AreEqual(0L, flight, "조종 중(날고 있음)에도 같은 프레임 안에서는 할당 0바이트");
            Gm.Ships.Cancel();

            Metric.Log($"HUD 정상 상태 할당(같은 프레임에서 갱신 {Iterations}번, GetTotalMemory 차이): 빈 세계 {empty}바이트 / 보호막 3기 + 탐지 운석 12·전체 15 {busy}바이트 (문자열 새로 만든 횟수 0) / 우주선 옆 탑승 안내 {board}바이트 / 조종 중 착륙 {landed}바이트 / 조종 중 비행 {flight}바이트");
        }

        [UnityTest]
        public IEnumerator WithTheBuildMenuOpen_TheTextIsRebuiltOnlyWhenItsKeyChanges_AndTheSteadyFrameAllocatesNothing()
        {
            // 건설 메뉴를 열어 두고 짓는 것이 가장 흔한 정상 상태다. 이전에는 메뉴 글자를 프레임마다 새로 만들었다 (수정 라운드 11).
            yield return Setup();
            var build = Gm.Player.GetComponent<BuildController>();
            BuildConfig cost = Gm.Config.build;
            build.OpenMenu();
            build.SelectTool(BuildTool.Turret);
            yield return null;   // BuildController.Update 가 설치 판정(LastPlacement)을 평가한다
            yield return null;
            Warm();
            Assert.IsTrue(build.MenuOpen);
            StringAssert.Contains("건설 메뉴", hud.MenuContent);
            StringAssert.Contains("> [2]", hud.MenuContent, "포탑 도구가 선택돼 있다");

            // ① 정상 상태: 메뉴가 열려 있고 아무것도 안 바뀐 프레임은 0 바이트, 글자를 새로 만든 횟수도 0
            int writes = hud.MenuWriteCount;
            long steady = MeasureMinBytes(Iterations, RefreshBoth);
            Assert.AreEqual(0L, steady, "건설 메뉴가 열려 있어도 내용이 그대로인 프레임은 할당 0바이트 (키 비교)");
            Assert.AreEqual(writes, hud.MenuWriteCount, "메뉴 글자를 새로 만든 횟수도 0");

            // ② 도구를 바꾸면 한 번 다시 만든다
            int expected = writes;
            build.SelectTool(BuildTool.Pylon);
            hud.RefreshNow();
            Assert.AreEqual(++expected, hud.MenuWriteCount, "도구 바꿈: 다시 만든다");
            StringAssert.Contains("> [8]", hud.MenuContent);
            hud.RefreshNow();
            Assert.AreEqual(expected, hud.MenuWriteCount, "같은 상태로 다시 갱신하면 안 만든다");

            // ③ 지갑: 살 수 있는 도구가 바뀌면 다시 만든다 (비용이 모자란 줄은 경고색), 액수만 바뀌면 안 만든다
            string warnTag = "<color=#" + UiKit.Hex(UiKit.Warn) + ">";
            world.Drain();
            hud.RefreshNow();
            Assert.AreEqual(++expected, hud.MenuWriteCount, "지갑 0: 살 수 있는 도구가 바뀌었다");
            StringAssert.Contains(warnTag, hud.MenuContent);
            TestWorld.Fund(Gm.Wallet, Gm.Buildings.CostOf(BuildingKind.Pylon).Wood, Gm.Buildings.CostOf(BuildingKind.Pylon).Ore);   // 송전탑과 나무 위주 기둥은 살 수 있고, 광석 60이 필요한 포탑은 살 수 없다.
            hud.RefreshNow();
            Assert.AreEqual(++expected, hud.MenuWriteCount);
            StringAssert.DoesNotContain(warnTag, LineWith(hud.MenuContent, "[8]"), "송전탑은 살 수 있다");
            StringAssert.Contains(warnTag, LineWith(hud.MenuContent, "[2]"), "포탑(80)은 살 수 없다");
            world.Fund(0, 1);                // 광석 20 -> 21: 살 수 있는 도구는 그대로다.
            hud.RefreshNow();
            Assert.AreEqual(expected, hud.MenuWriteCount, "지갑 액수만 바뀌고 살 수 있는 도구가 그대로이면 안 만든다");

            // ④ 비용 설정이 바뀌면 다시 만든다 (모두 살 수 있는 상태에서 비용 값만 바꿔 본다)
            world.SetFunds(2604, 5425); // Component-wise maximum of the current building menu prices.
            hud.RefreshNow();
            Assert.AreEqual(++expected, hud.MenuWriteCount, "전부 살 수 있게 됨");
            StringAssert.DoesNotContain(warnTag, hud.MenuContent);
            int totalBefore = cost.pylonCost;
            cost.pylonWood++;
            hud.RefreshNow();
            Assert.AreEqual(++expected, hud.MenuWriteCount, "합계가 같은 나무/광석 재분배도 다시 만든다");
            Assert.AreEqual(totalBefore, cost.pylonCost);
            StringAssert.Contains(Gm.Buildings.CostOf(BuildingKind.Pylon).ToString(), LineWith(hud.MenuContent, "[8]"));
            cost.pylonCost += 1;
            hud.RefreshNow();
            Assert.AreEqual(++expected, hud.MenuWriteCount, "비용 설정 바뀜");
            StringAssert.EndsWith(Gm.Buildings.CostOf(BuildingKind.Pylon) + "</size>", LineWith(hud.MenuContent, "[8]"), "새 두 가격이 보인다 (살 수 있으니 경고색 없음)");

            // ④-2 전선 기둥 줄(12~14번째 도구, 키 = [ ] ): 비용 설정이 바뀌면 다시 만든다.
            cost.wirePoleMk2Cost += 1;
            hud.RefreshNow();
            Assert.AreEqual(++expected, hud.MenuWriteCount, "전선 기둥 Mk2 비용 설정 바뀜");
            StringAssert.EndsWith(Gm.Buildings.CostOf(BuildingKind.WirePoleMk2) + "</size>", LineWith(hud.MenuContent, "[[]"), "새 두 가격이 보인다");
            StringAssert.Contains("전선 기둥 Mk2", LineWith(hud.MenuContent, "[[]"));
            hud.RefreshNow();
            Assert.AreEqual(expected, hud.MenuWriteCount, "같은 상태로 다시 갱신하면 안 만든다");

            // ④-3 추출기 2단 · 3단의 비용과 선택도 캐시 키에 포함된다 (16 · 17번째 도구).
            foreach (BuildTool extractorTool in new[] { BuildTool.ExtractorTier2, BuildTool.ExtractorTier3 })
            {
                build.SelectTool(extractorTool);
                hud.RefreshNow();
                Assert.AreEqual(++expected, hud.MenuWriteCount, "상위 추출기 도구 선택");
                string key = extractorTool == BuildTool.ExtractorTier2 ? "[;]" : "[']";
                StringAssert.Contains("> " + key, hud.MenuContent);
                if (extractorTool == BuildTool.ExtractorTier2) cost.extractorTier2Cost++;
                else cost.extractorTier3Cost++;
                hud.RefreshNow();
                Assert.AreEqual(++expected, hud.MenuWriteCount, "상위 추출기 비용 설정 바뀜");
                BuildingKind kind = extractorTool == BuildTool.ExtractorTier2 ? BuildingKind.ExtractorTier2 : BuildingKind.ExtractorTier3;
                StringAssert.EndsWith(Gm.Buildings.CostOf(kind) + "</size>", LineWith(hud.MenuContent, key));
                Warm();
                Assert.AreEqual(0L, MeasureMinBytes(Iterations, RefreshBoth), "상위 추출기 선택 중에도 정상 상태 할당 0");
                Assert.AreEqual(expected, hud.MenuWriteCount);
            }

            // ⑤ 전선 도구: 안내 문구가 바뀐다 (3차 3단계: 시작 건물 선택 · 우클릭 전선 철거. 전선 도구는 우클릭 안내 줄이 따로 없다)
            build.SelectTool(BuildTool.Wire);
            hud.RefreshNow();
            Assert.AreEqual(++expected, hud.MenuWriteCount);
            StringAssert.Contains(HudText.WireHintStartWrapped, hud.MenuContent);
            StringAssert.DoesNotContain(HudView.MenuFooter, hud.MenuContent);

            // ⑥ 정상 상태로 돌아오면 다시 0 바이트
            Warm();
            Assert.AreEqual(expected, hud.MenuWriteCount);
            long steadyWire = MeasureMinBytes(Iterations, RefreshBoth);
            Assert.AreEqual(0L, steadyWire, "전선 도구로 바꾼 뒤에도 정상 상태는 0바이트");
            Assert.AreEqual(expected, hud.MenuWriteCount);

            // 메뉴를 닫으면 갱신하지 않는다 (글자 그대로)
            build.CloseMenu();
            hud.RefreshNow();
            Assert.AreEqual(expected, hud.MenuWriteCount, "메뉴가 닫혀 있으면 글자를 만들지 않는다");
            Metric.Log($"HUD 건설 메뉴 열림 할당(같은 프레임에서 갱신 {Iterations}번, GetTotalMemory 차이): 포탑 도구 {steady}바이트 / 전선 도구 {steadyWire}바이트 / 상위 추출기 2종 0바이트 (메뉴 글자를 새로 만든 횟수 0); 값이 바뀔 때 다시 만든 횟수: 도구 바꿈 1 · 지갑으로 살 수 있는 도구가 바뀜 3 · 액수만 바뀜 0 · 가격 총점/분배 바뀜 2 · 전선 기둥 비용 설정 바뀜 1 · 상위 추출기 선택·비용 4 · 전선 도구 1 (합계 {expected - writes})");
        }

        [UnityTest]
        public IEnumerator WithAWireSelected_TheInfoLineIsRebuiltOnlyWhenItsKeyChanges_AndTheSteadyFrameAllocatesNothing()
        {
            // 3차 3단계: 전선 도구로 첫 건물을 고르면 건설 메뉴 맨 아래에 길이 · 최대 · 비용 정보 줄이 뜬다. 정수 미터 · 판정 · 비용이 그대로이면 같은 키라 문자열을 새로 만들지 않는다.
            // 빈 땅을 가리키며 잰다: 조준한 건물이 없어 조준 건물 정보 패널이 꺼져 있다 (그 패널은 매 프레임 문자열을 만드는 예외라 섞이면 이 단정이 의미가 없다).
            yield return Setup();
            PlayerController player = Gm.Player;
            var build = player.GetComponent<BuildController>();
            var rig = player.GetComponent<PlayerCameraRig>();
            var interactor = player.GetComponent<PlayerInteractor>();
            Vector3 playerDir = (player.transform.position - world.Planet.Center).normalized;
            Vector3 forward = player.transform.forward;
            Turret first = world.SpawnTurret(world.Offset(playerDir, 12f, -forward));    // 등 뒤 12m: 시작 건물
            Turret far = world.SpawnTurret(world.Offset(playerDir, 130f, -forward));     // 등 뒤 130m: 너무 먼 시작 건물
            world.Drain();
            world.Fund(500, 500);
            build.OpenMenu();
            build.SelectTool(BuildTool.Wire);
            build.HandleWireClick(first);
            rig.SetPitch(-30f);   // 발밑 앞의 땅을 본다: 빈 땅 클릭 미리보기 (기둥 Mk1 자동 설치)
            yield return null;
            yield return null;
            yield return null;
            Warm();
            Assert.IsNull(interactor.AimedBuilding, "구성: 조준한 건물이 없다");
            Assert.IsTrue(build.WirePreviewActive, "구성: 빈 땅까지 전선 미리보기가 있다");
            Assert.IsTrue(build.WirePreviewToGround);
            Assert.AreEqual(WireCheck.Ok, build.WirePreviewCheck, "구성: 이을 수 있다");
            StringAssert.Contains("기둥 포함 비용 " + (Gm.Buildings.CostOf(BuildingKind.WirePoleMk1) + new ResourceCost(11, 0)), hud.MenuContent, "구성: 정보 줄이 떠 있다");

            // ① 정상 상태: 정보 줄이 떠 있고 아무것도 안 바뀐 프레임은 0 바이트, 글자를 새로 만든 횟수도 0
            int writes = hud.MenuWriteCount;
            long steady = MeasureMinBytes(Iterations, RefreshBoth);
            Assert.AreEqual(0L, steady, "전선 미리보기 정보 줄이 떠 있어도 내용이 그대로인 프레임은 할당 0바이트 (키 비교)");
            Assert.AreEqual(writes, hud.MenuWriteCount, "메뉴 글자를 새로 만든 횟수도 0");

            // 메뉴의 고정 가격을 바꾸지 않고 미리보기 pair만 재분배해 두 성분 키를 독립적으로 확인한다.
            ResourceCost previewCost = build.WirePreviewCost;
            var previewCostProperty = typeof(BuildController).GetProperty("WirePreviewCost");
            previewCostProperty.SetValue(build, previewCost + new ResourceCost(1, -1));
            hud.RefreshNow();
            Assert.AreEqual(writes + 1, hud.MenuWriteCount, "전선 미리보기 합계가 같은 재분배도 다시 만든다");
            StringAssert.Contains((previewCost + new ResourceCost(1, -1)).ToString(), hud.MenuContent);
            Warm();
            Assert.AreEqual(0L, MeasureMinBytes(Iterations, RefreshBoth));
            previewCostProperty.SetValue(build, previewCost);
            hud.RefreshNow();
            writes = hud.MenuWriteCount;

            // ② 판정이 바뀌면 (자원 부족: 경고색 이유) 다시 만들고, 그 상태도 정상 상태에서는 0 바이트
            world.Drain();
            world.Fund(5, 5);
            yield return null;
            yield return null;
            Warm();
            Assert.AreEqual(WireCheck.Funds, build.WirePreviewCheck, "구성: 자원이 모자란다");
            Assert.Greater(hud.MenuWriteCount, writes, "판정이 바뀌어 메뉴 글자를 다시 만들었다");
            StringAssert.Contains("자원 부족 (필요 " + (Gm.Buildings.CostOf(BuildingKind.WirePoleMk1) + new ResourceCost(11, 0)) + ")", hud.MenuContent);
            writes = hud.MenuWriteCount;
            long funds = MeasureMinBytes(Iterations, RefreshBoth);
            Assert.AreEqual(0L, funds, "자원 부족 이유가 떠 있어도 정상 상태는 할당 0바이트");
            Assert.AreEqual(writes, hud.MenuWriteCount);

            // ③ 너무 길다 (시작 건물이 130m 뒤)
            world.Fund(500, 500);
            build.HandleWireClick(first);   // 선택 취소
            build.HandleWireClick(far);
            yield return null;
            yield return null;
            Warm();
            Assert.AreEqual(WireCheck.TooLong, build.WirePreviewCheck, "구성: 너무 길다");
            StringAssert.Contains("너무 김 (", hud.MenuContent);
            writes = hud.MenuWriteCount;
            long tooLong = MeasureMinBytes(Iterations, RefreshBoth);
            Assert.AreEqual(0L, tooLong, "너무 김 이유가 떠 있어도 정상 상태는 할당 0바이트");
            Assert.AreEqual(writes, hud.MenuWriteCount);

            // ④ 시작 건물이 송전탑이고 정면 22m(조준 건물 정보 사거리 밖)의 송전탑을 가리킨다: 최대 길이를 알려고 HUD 가 십자선 광선을 한 번 더 쏜다 - 할당은 측정만 한다
            Pylon pylonA = world.SpawnPylon(world.Offset(playerDir, 20f, player.transform.right));   // 오른쪽 20m: 시작 송전탑
            Pylon pylonB = world.SpawnPylon(world.Offset(playerDir, 22f, forward));
            build.HandleWireClick(far);     // 선택 취소
            build.HandleWireClick(pylonA);
            rig.SetPitch(0f);
            yield return null;
            yield return null;
            yield return null;
            Warm();
            Assert.IsNull(interactor.AimedBuilding, "구성: 22m 는 조준 건물 정보 사거리 밖");
            Assert.IsFalse(build.WirePreviewToGround);
            StringAssert.Contains("/ 최대 300m", hud.MenuContent, "구성: 송전탑끼리는 최대 300m");
            writes = hud.MenuWriteCount;
            long pylonPath = MeasureMinBytes(Iterations, RefreshBoth);
            Assert.AreEqual(writes, hud.MenuWriteCount, "송전탑 경로도 글자를 다시 만들지 않는다");
            Assert.IsNotNull(pylonB);

            Metric.Log($"HUD 전선 미리보기 정보 줄 할당(같은 프레임에서 갱신 {Iterations}번, GetTotalMemory 차이): 빈 땅까지 {steady}바이트 / 자원 부족 {funds}바이트 / 너무 김 {tooLong}바이트 (모두 메뉴 글자를 새로 만든 횟수 0); 시작 건물이 송전탑일 때 십자선 광선을 쏘는 경로 {pylonPath}바이트 (단정 없이 측정만)");
        }

        static string LineWith(string text, string token)
        {
            foreach (string line in text.Split('\n'))
            {
                if (line.Contains(token)) return line;
            }
            Assert.Fail("줄이 없습니다: " + token);
            return null;
        }

        [UnityTest]
        public IEnumerator WhenTheZoneRadiusGrows_OnlyTheFramesWhereTheWholeMeterChangesWriteAString()
            => CheckZoneGrowth(forceFirstRetry: false);

        [UnityTest]
        public IEnumerator WhenGcDiscardsTheFirstZoneSample_TheRetryReplaysTheSameSixThousandFrames()
            => CheckZoneGrowth(forceFirstRetry: true);

        IEnumerator CheckZoneGrowth(bool forceFirstRetry)
        {
            yield return Setup();
            Gm.SetPlayTime(2000.0);
            Warm();
            const int frames = 6000;   // 60fps 로 100초 (GetTotalMemory 가 청크 단위라 문자열 수십 개의 합(수 KB)은 0 으로 보일 수 있어 수백 번 바뀌는 길이로 잰다)
            // 같은 프레임 수의 대조군: 시간을 안 흘리면 0바이트
            long still = MeasureMinBytes(frames, () => hud.RefreshNow());
            Assert.AreEqual(0L, still, "대조군: 시간이 멈춰 있으면 0바이트");

            int expectedChanges = 0;
            int previous = (int)Math.Floor(Gm.DropZone.RadiusAt(2000.0) + 0.5);
            for (int i = 1; i <= frames; i++)
            {
                double t = 2000.0 + i / 60.0;
                int meters = (int)Math.Floor(Gm.DropZone.RadiusAt(t) + 0.5);
                if (meters != previous) expectedChanges++;
                previous = meters;
            }
            int attempts = 0, checkedAttempts = 0, writesBefore = 0, writes = 0;
            long grown = MeasureBytes(1, () =>
            {
                for (int step = 1; step <= frames; step++)
                {
                    Gm.SetPlayTime(2000.0 + step / 60.0);
                    hud.RefreshNow();
                }
                if (forceFirstRetry && attempts == 1) GC.Collect();
            }, beforeAttempt: () =>
            {
                Gm.SetPlayTime(2000.0);
                hud.RefreshNow();
                writesBefore = hud.Status.ZoneWriteCount;
                attempts++;
            }, afterAttempt: () =>
            {
                writes = hud.Status.ZoneWriteCount - writesBefore;
                Assert.AreEqual(expectedChanges, writes, "문자열을 새로 만든 횟수 = 정수 m 이 바뀐 횟수 (6000프레임 중)");
                checkedAttempts++;
            });
            Assert.AreEqual(attempts, checkedAttempts);
            if (forceFirstRetry) Assert.GreaterOrEqual(attempts, 2, "강제 GC가 일어난 첫 시도는 바이트 표본에서 제외하고 같은 구간을 다시 측정");
            Assert.Greater(expectedChanges, 250);
            Assert.Less(expectedChanges, 450);
            Assert.Greater(grown, 0L, "바뀐 프레임에는 문자열을 새로 만들어 힙을 쓴다");
            Assert.Less(grown, 6000L * 500L, "그래도 6000프레임에 3MB 미만 (프레임 평균 500바이트 미만)");
            Metric.Log($"HUD 값이 바뀌는 경우(낙하 구역 반경이 커지는 중, 60fps {frames}프레임): 문자열을 새로 만든 프레임 {writes}개 (= 정수 m 이 바뀐 횟수 {expectedChanges}), 힙 증가 합계 {grown}바이트 = 프레임 평균 {grown / (double)frames:F1}바이트 = 바뀐 프레임 한 번에 약 {grown / (double)Math.Max(1, writes):F0}바이트 (시간이 멈춘 대조군 {still}바이트)");
        }

        [UnityTest]
        public IEnumerator TheAimedBuildingPanel_CachesVisibleValues_AndAllocatesNothingInTheSteadyState()
        {
            yield return Setup();
            PlayerController player = Gm.Player;
            Vector3 playerDir = (player.transform.position - world.Planet.Center).normalized;
            Turret turret = world.SpawnTurret(world.Offset(playerDir, 6f, player.transform.forward));
            var interactor = player.GetComponent<PlayerInteractor>();
            yield return null;
            yield return null;
            Assert.AreSame(turret, interactor.AimedBuilding, "구성: 정면 6m 앞의 포탑을 바라본다");
            hud.LegacyTargetRefresh = true;
            Warm();
            int legacyBefore = hud.TargetRebuildCount;
            long legacy = MeasureBytes(Iterations, RefreshBoth);
            int legacyBuilds = hud.TargetRebuildCount - legacyBefore;
            Assert.GreaterOrEqual(legacyBuilds, Iterations, "기존 경로는 매번 문자열 생성 (수집 중이면 측정 반복)");
            Assert.AreEqual(0, legacyBuilds % Iterations);
            Assert.Greater(legacy, 64L * 1024L, "이전 조준 문구의 알려진 할당 대조군");
            hud.LegacyTargetRefresh = false;
            Warm();
            int cachedBefore = hud.TargetRebuildCount;
            long cached = MeasureMinBytes(Iterations, RefreshBoth);
            Assert.AreEqual(0, hud.TargetRebuildCount - cachedBefore);
            Assert.AreEqual(0L, cached, "포탑 조준 중 안정 상태의 HUD 갱신 할당 0");
            // DisplayName 자체가 문자열을 만드는 추출기도 키를 읽는 동안 그 getter를 부르지 않아야 한다.
            turret.Dismantle();
            Extractor extractor = world.SpawnExtractor(world.Offset(playerDir, 6f, player.transform.forward));
            yield return null;
            yield return null;
            Assert.AreSame(extractor, interactor.AimedBuilding);
            Warm();
            cachedBefore = hud.TargetRebuildCount;
            long extractorBytes = MeasureMinBytes(Iterations, RefreshBoth);
            Assert.AreEqual(0, hud.TargetRebuildCount - cachedBefore);
            Assert.AreEqual(0L, extractorBytes, "추출기 이름/업그레이드 키도 무할당");
            // 실제 조준 경로는 위에서 확인했다. 아홉 조합은 대상만 고정하여 종류 · 레벨 · 최대 레벨 키의 할당을 각각 잰다.
            interactor.enabled = false;
            var aimedBuilding = typeof(PlayerInteractor).GetProperty("AimedBuilding");
            var targetLabel = hud.Canvas.transform.Find("Target/TargetText").GetComponent<UnityEngine.UI.Text>();
            for (int tier = 1; tier <= 3; tier++)
            {
                for (int level = 1; level <= 3; level++)
                {
                    Extractor sample = world.SpawnExtractor(Vector3.down, tier, level);
                    aimedBuilding.SetValue(interactor, sample);
                    Warm();
                    StringAssert.Contains("추출기 " + tier + "단 Lv." + level, targetLabel.text);
                    cachedBefore = hud.TargetRebuildCount;
                    Assert.AreEqual(0L, MeasureMinBytes(Iterations, RefreshBoth), "추출기 " + tier + "단 Lv." + level + " 정상 상태 할당 0");
                    Assert.AreEqual(cachedBefore, hud.TargetRebuildCount);
                }
            }
            Metric.Log($"HUD 조준 패널 동일 실행 전후: 기존 포탑 {Iterations}회 {legacy}바이트 / 캐시 포탑 {cached}바이트 / 캐시 추출기 {extractorBytes}바이트. 안정키 재생성 0회");
        }
    }
}
