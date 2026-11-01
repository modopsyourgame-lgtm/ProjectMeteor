using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 시뮬레이션 단계 (5차 1단계). <see cref="SimulationLoop"/> 가 한 하위 스텝 안에서 부르는 순서이고 값은 Unity 실행 순서(DefaultExecutionOrder)에 대응한다:
    /// World = 0 (운석 · 웨이브 · 보호막 · 새 월드 시스템), Defense = 10 (포탑 · 레이저 · 발사대 · 사일로), Projectile = 20 (미사일).
    /// </summary>
    public enum SimPhase { World = 0, Defense = 10, Projectile = 20 }

    /// <summary>
    /// 시뮬레이션 루프가 부르는 5차 새 시스템 (적 · 둥지 · 침공 · 재생 · 부활 ...). 새 시스템은 <c>Update()</c> 에서 <c>if (SimulationLoop.IsDriving) return; SimStep(Time.deltaTime);</c> 로
    /// 평소에는 자기가 돌고, 시간 배속 중에는 루프가 <see cref="SimStep"/> 을 잘게 나눈 h 로 여러 번 부른다. 월드 시간 타이머는 PlayTime 마감 시각이나 이 h 의 누적으로 센다.
    /// </summary>
    public interface ISimStep
    {
        void SimStep(float h);
    }

    /// <summary>
    /// 시간 배속의 중앙 구동기 (5차 1단계, 실행 순서 -150: GameManager -200 다음, 행성 -100 앞). 배율이 1 보다 클 때(또는 테스트가 강제할 때)만 각 시스템의 <c>Update</c> 대신
    /// 같은 갱신 순서를 잘게 나눈 하위 스텝(<see cref="Step"/>)을 프레임마다 여러 번 돌린다. 배율 1 에서는 구동하지 않으므로 기존 동작과 완전히 같다. <c>Time.timeScale</c> 은 건드리지 않는다 -
    /// 6차부터 플레이어/우주선 물리도 동일 하위 스텝을 쓴다. 마우스 · 카메라 · 권총 · HUD · 연출은 실제 프레임 시간이다.
    ///
    /// 한 스텝의 순서는 기존 Update 순서 그대로다: 게임 진행 시간 -> 행성 자전 -> 소행성 공전 -> [웨이브 -> 운석 -> 보호막 -> 등록된 World 시스템] -> 송수신 평가 -> 탐지 ->
    /// [포탑 · 레이저 · 발사대 · 사일로 -> 등록된 Defense 시스템 -> 미사일 -> 등록된 Projectile 시스템 -> 파편 낙하].
    /// 운석 · 미사일 · 파편은 스텝 맨 앞에서 목록을 복사해 두고 그 복사본만 움직인다: 이번 스텝에 새로 생기는 것(웨이브 운석, 발사대가 쏜 미사일, 격추로 생긴 파편)은 다음 스텝부터 움직인다
    /// (기존 Update 에서 '만들어진 프레임에는 움직이지 않는다'와 같다). 꺼진 컴포넌트(<c>enabled = false</c>)와 파괴된 건물 · 죽은 운석은 건너뛴다 - 시험이 꺼서 얼려 둔 것이 배속에서도 얼어 있다.
    ///
    /// 개발 도구라서 구동기 본체와 배속 키 읽기는 에디터와 개발 빌드(<c>UNITY_EDITOR || DEVELOPMENT_BUILD</c>)에만 컴파일된다. 출시 빌드에서는 배율이 1 이고 <see cref="Available"/> 은 false,
    /// <see cref="DrivesThisFrame"/> 도 false 이며 공개 메서드는 모두 아무것도 하지 않는다.
    /// </summary>
    [DefaultExecutionOrder(-150)]
    public sealed class SimulationLoop : MonoBehaviour
    {
        /// <summary>
        /// 지금 이 프레임을 구동기가 돌리고 있는가. 기존 시스템의 <c>Update()</c> 첫 줄이 이것으로 비켜선다: <c>if (SimulationLoop.IsDriving) return;</c>.
        /// 정적 플래그가 아니라 현재 GameManager 의 인스턴스 상태를 읽으므로 다른 테스트 세계로 새지 않는다. 출시 빌드에서는 항상 false.
        /// </summary>
        public static bool IsDriving
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                GameManager gm = GameManager.Instance;
                return gm != null && gm.Sim != null && gm.Sim.DrivesThisFrame;
#else
                return false;
#endif
            }
        }

        /// <summary>
        /// 지금 순수 연출(방어 예광 · 총구 섬광 · 스파크 · 격추 폭발)을 만들지 말아야 하는가. 구동기가 한 프레임의 하위 스텝을 돌리는 중 마지막이 아닌 스텝에서만 true 다
        /// (<see cref="MuteCosmeticFx"/>). <see cref="Fx"/> 의 입구가 읽는다. <see cref="IsDriving"/> 과 같은 이유로 정적 플래그가 아니라 현재 GameManager 의 인스턴스 상태를 읽는다.
        /// 출시 빌드에서는 항상 false.
        /// </summary>
        public static bool CosmeticFxMuted
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                GameManager gm = GameManager.Instance;
                return gm != null && gm.Sim != null && gm.Sim.MuteCosmeticFx;
#else
                return false;
#endif
            }
        }

        GameManager gm;
        int multiplierIndex;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        bool actorFirstStep = true;
        float actorMouseSeconds;
#endif
        public float FrameGameSeconds { get; private set; }

        /// <summary>이 프레임을 구동기가 돌리는가 (프레임 맨 앞 <see cref="BeginFrame"/> 에서 정해 프레임 끝까지 유지한다). 출시 빌드에서는 항상 false</summary>
        public bool DrivesThisFrame { get; private set; }

        /// <summary>
        /// 시험용: 배율이 1 이어도 구동기가 돌린다 (구동기 경로가 기존 Update 경로와 같은 결과를 내는지 견주는 데 쓴다).
        /// 개발 도구를 쓸 수 없으면(<see cref="Available"/> false) 켜도 소용없다.
        /// </summary>
        public bool ForceDriver { get; set; }

        /// <summary>
        /// 마지막으로 구동한 프레임의 (실제 시뮬레이션한 게임 초 / 실제 프레임 초). 구동하지 않은 프레임은 1.
        /// 하위 스텝 상한에 걸려 시간을 버린 프레임에서만 <see cref="Multiplier"/> 보다 작다 - 걸리지 않았으면 정확히 선택한 배율이다 (HUD 가 '실제 배속' 꼬리표를 붙일지 가르는 기준).
        /// </summary>
        public float EffectiveMultiplier { get; private set; } = 1f;

        /// <summary>마지막으로 구동한 프레임의 하위 스텝 수 (구동하지 않은 프레임은 0)</summary>
        public int LastStepCount { get; private set; }

        /// <summary>마지막으로 구동한 프레임의 하위 스텝 하나의 길이 h (게임 초, 구동하지 않은 프레임은 0)</summary>
        public float LastStepSeconds { get; private set; }

        /// <summary>
        /// 지금 순수 연출(예광 · 섬광 · 스파크 · 격추 폭발)을 만들지 않게 하는 플래그: 구동기가 한 프레임의 하위 스텝을 돌릴 때 <b>마지막 스텝을 뺀 모든 스텝</b>에서 true.
        /// 렌더 프레임 하나에 보이는 연출은 하위 스텝 하나 분량이면 충분하고, 64배에서 포탑 하나가 프레임당 수십 발의 예광 · 섬광을 만들면 풀이 끝없이 커진다 (예광 수명은 실시간 0.15초).
        /// 피해 · 파편 · 통계 같은 게임 규칙에는 영향이 없다. <see cref="Step"/> 을 직접 부르는 시험에서는 항상 false (연출을 모두 만든다). 출시 빌드에서는 항상 false.
        /// </summary>
        public bool MuteCosmeticFx { get; private set; }

        /// <summary>개발 도구를 쓸 수 있는가: 개발 도구가 컴파일돼 있고(에디터 · 개발 빌드) 설정(<c>devTools.enabled</c>)이 켜져 있을 때. 출시 빌드에서는 항상 false (<see cref="DevTools.IsAvailable"/>)</summary>
        public bool Available => gm != null && DevTools.IsAvailable(gm.Config);

        /// <summary>
        /// 선택한 배속 (<c>devTools.timeMultipliers[MultiplierIndex]</c>, 1 미만이면 1). 개발 도구를 쓸 수 없으면 항상 1.
        /// 우주선을 조종하는 동안에도 같은 배율로 세계와 기체를 구동한다.
        /// </summary>
        public int Multiplier => Available ? SimStepPlans.MultiplierAt(gm.Config.devTools.timeMultipliers, multiplierIndex) : 1;

        /// <summary>선택한 배속의 사다리 번호 (0 = 첫 단계, 범위 안으로 자른 값). 개발 도구를 쓸 수 없으면 0</summary>
        public int MultiplierIndex => Available ? SimStepPlans.ClampIndex(multiplierIndex, LadderLength()) : 0;

        int LadderLength()
        {
            int[] ladder = gm.Config.devTools.timeMultipliers;
            return ladder != null ? ladder.Length : 0;
        }

        public void Init(GameManager manager)
        {
            gm = manager;
        }

        /// <summary>
        /// 배속 사다리의 번호를 직접 고른다 (범위 밖이면 양 끝으로 자른다). 적용했으면 true (이미 같은 단계여도 true), 개발 도구를 쓸 수 없으면 아무것도 바꾸지 않고 false.
        /// 키 입력과 달리 알림(토스트)은 띄우지 않는다.
        /// </summary>
        public bool SetMultiplierIndex(int index)
        {
            if (!Available) return false;
            multiplierIndex = SimStepPlans.ClampIndex(index, LadderLength());
            return true;
        }

        /// <summary>배속을 한 단계 올리거나(direction &gt; 0) 내린다(direction &lt; 0). 양 끝에서는 그대로이고 false, 단계가 바뀌었으면 true. 개발 도구를 쓸 수 없으면 false.</summary>
        public bool StepMultiplier(int direction)
        {
            if (!Available || direction == 0) return false;
            int count = LadderLength();
            int before = SimStepPlans.ClampIndex(multiplierIndex, count);
            int after = SimStepPlans.StepIndex(before, direction, count);
            multiplierIndex = after;
            return after != before;
        }

        /// <summary>
        /// GameManager.Update(-200)에서 배속 키를 읽고(개발 도구 사용 가능 · 조작 활성 · 건설 메뉴 닫힘), 이 프레임 구동 여부를 정한다.
        /// 건설 메뉴가 열려 있으면 같은 [ ] 키는 전선 기둥 도구 선택이다. 우주선에서도 배속 키를 사용할 수 있다.
        /// 배율이 바뀌면 토스트로 알린다. 구동하지 않는 프레임이면 실제 배속 · 마지막 스텝 정보를 1 · 0 으로 되돌린다.
        /// </summary>
        public void BeginFrame()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            FrameGameSeconds = 0f;
            if (gm == null)
            {
                DrivesThisFrame = false;
                return;
            }

            bool available = Available;
            if (available)
            {
                // 키는 눌린 프레임에만 의미가 있으니 먼저 읽고, 눌렸을 때만 나머지 조건을 본다 (정상 프레임의 비용은 키 두 개를 읽는 것뿐이고 할당은 없다)
                int stepKey = GameInput.TimeScaleStepPressed;
                if (stepKey != 0 && gm.PlayerControlActive && !IsBuildMenuOpen() && StepMultiplier(stepKey))
                {
                    gm.Toast("시간 배속 x" + Multiplier); // 문자열은 배율이 바뀐 프레임에만 만든다
                }
            }

            // 꺼진 구동기(enabled = false)는 아무것도 돌리지 못하므로 구동으로 치지 않는다 - 기존 Update 들이 평소처럼 돈다
            bool drives = available && isActiveAndEnabled && (Multiplier > 1 || ForceDriver);
            DrivesThisFrame = drives;
            if (!drives)
            {
                EffectiveMultiplier = 1f;
                LastStepCount = 0;
                LastStepSeconds = 0f;
                FrameGameSeconds = 0f;
                MuteCosmeticFx = false;
            }
#else
            DrivesThisFrame = false;
#endif
        }

        /// <summary>
        /// 실제 프레임 시간 realDt(초) 한 프레임을 선택한 배율로 돌린다: <see cref="SimStepPlans.Compute"/> 가 정한 스텝 수만큼 <see cref="Step"/> 을 부른다.
        /// 구동기가 구동하는 프레임에는 Update(-150)가 <c>Time.deltaTime</c> 으로 부르고, 프레임이 없는 시험은 직접 부른다. realDt 가 0 이하이면(Time.timeScale 0 의 일시정지 포함) 아무것도 하지 않는다.
        /// 배율이 1 이고 <see cref="ForceDriver"/> 도 아니면 구동하지 않는다 - 기존 Update 들이 그 프레임을 돌린다 (이 호출은 아무것도 하지 않는다).
        /// 하위 스텝 상한에 걸리면 나머지 시간은 버리고(밀리지 않는다) <see cref="EffectiveMultiplier"/> 가 낮아진다. 마지막 스텝을 뺀 스텝에서는 순수 연출을 만들지 않는다 (<see cref="MuteCosmeticFx"/>).
        /// </summary>
        public void RunFrame(float realDt)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            FrameGameSeconds = 0f;
            if (gm == null || inFrame || !(realDt > 0f) || !Available) return;

            DevToolsConfig cfg = gm.Config.devTools;
            int multiplier = Multiplier;
            SimStepPlan plan = SimStepPlans.Compute(realDt, multiplier, cfg.maxSubstepSeconds, cfg.maxStepsPerFrame, ForceDriver);
            if (!plan.Drives || plan.Steps <= 0) return;

            failureLogs = 0;
            LastStepCount = plan.Steps;
            LastStepSeconds = plan.StepSeconds;
            FrameGameSeconds = plan.SimulatedSeconds;
            // 상한에 걸리지 않았으면 정확히 선택한 배율 (나눗셈 오차로 '실제 배속이 더 낮다'는 꼬리표가 잘못 붙지 않게)
            EffectiveMultiplier = plan.DroppedSeconds > 0f ? plan.SimulatedSeconds / realDt : multiplier;

            inFrame = true;
            try
            {
                for (int i = 0; i < plan.Steps; i++)
                {
                    actorFirstStep = i == 0;
                    actorMouseSeconds = i == 0 ? realDt : 0f;
                    MuteCosmeticFx = i < plan.Steps - 1; // 렌더 프레임 하나에는 마지막 스텝 분량의 연출만 만든다
                    Step(plan.StepSeconds);
                }
            }
            finally
            {
                MuteCosmeticFx = false;
                inFrame = false;
                actorFirstStep = true;
                actorMouseSeconds = 0f;
            }
#endif
        }

        /// <summary>
        /// 하위 스텝 하나 (h 게임 초): 위 클래스 설명의 순서 전체를 한 번 돌린다. 구동기가 <see cref="RunFrame"/> 안에서 부르고, 시험이 직접 부르기도 한다
        /// (직접 부르면 연출을 모두 만든다). h 가 0 이하이거나 숫자(NaN · 무한대)가 아니면 아무것도 하지 않는다 (시간이 흐르지 않는 스텝은 없고, 무한대 시간은 PlayTime 을 망가뜨린다).
        /// </summary>
        public void Step(float h)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (gm == null || stepping || !(h > 0f) || float.IsInfinity(h)) return;
            if (!inFrame) failureLogs = 0; // RunFrame 안의 스텝은 프레임 하나로 센다
            stepping = true;
            try
            {
                RunPipeline(h);
            }
            finally
            {
                stepping = false;
            }
#endif
        }

        /// <summary>
        /// 5차 새 시스템을 등록한다 (같은 객체를 다시 등록하면 무시한다). phase 에 따라 스텝 안의 정해진 자리에서 <see cref="ISimStep.SimStep"/> 이 불린다:
        /// World = 보호막 다음 · 송수신 평가 앞, Defense = 포탑 · 레이저 · 발사대 · 사일로 다음 · 미사일 앞, Projectile = 미사일 다음 · 파편 낙하 앞.
        /// 값이 정의된 세 단계 사이에 있으면 바로 앞 단계로 본다. 같은 단계 안에서는 등록한 순서대로 부른다. 꺼진(비활성) 컴포넌트와 파괴된 객체는 건너뛴다.
        /// </summary>
        public void Register(ISimStep system, SimPhase phase)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (system == null || IsRegistered(system)) return;
            PhaseList(phase).Add(system);
#endif
        }

        /// <summary>등록을 해제한다 (등록돼 있지 않으면 아무것도 하지 않는다)</summary>
        public void Unregister(ISimStep system)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (system == null) return;
            worldSteps.Remove(system);
            defenseSteps.Remove(system);
            projectileSteps.Remove(system);
#endif
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // 하위 스텝마다 쓰는 재사용 목록 (정상 상태에서 할당 0). 스냅샷은 '이번 스텝에 새로 생기는 것은 다음 스텝부터 움직인다'를 지키려고 스텝 맨 앞에서 복사해 둔다.
        readonly List<Meteor> meteorScratch = new List<Meteor>();
        readonly List<Missile> missileScratch = new List<Missile>();
        readonly List<Debris> debrisScratch = new List<Debris>();
        readonly List<Building> buildingScratch = new List<Building>();
        readonly List<ShieldGenerator> shieldScratch = new List<ShieldGenerator>();
        readonly List<ISimStep> simScratch = new List<ISimStep>();
        readonly List<ISimStep> worldSteps = new List<ISimStep>();
        readonly List<ISimStep> defenseSteps = new List<ISimStep>();
        readonly List<ISimStep> projectileSteps = new List<ISimStep>();
        // 건설 메뉴 확인용 캐시: 플레이어가 바뀔 때만 건설 컨트롤러를 다시 찾는다
        PlayerController buildOwner;
        BuildController build;
        bool inFrame;
        bool stepping;
        const int MaxFailureLogsPerFrame = 3;
        int failureLogs;

        void Update()
        {
            if (DrivesThisFrame) RunFrame(Time.deltaTime);
        }

        void OnDisable()
        {
            // 꺼진 구동기는 아무것도 돌리지 못한다: 기존 Update 들이 다시 돌도록 구동 표시를 내린다
            DrivesThisFrame = false;
            MuteCosmeticFx = false;
        }

        void OnDestroy()
        {
            meteorScratch.Clear();
            missileScratch.Clear();
            debrisScratch.Clear();
            buildingScratch.Clear();
            shieldScratch.Clear();
            simScratch.Clear();
            worldSteps.Clear();
            defenseSteps.Clear();
            projectileSteps.Clear();
            buildOwner = null;
            build = null;
        }

        /// <summary>건설 메뉴가 열려 있는가. 플레이어(또는 건설 컨트롤러)가 없으면 닫힌 것으로 본다. 배속 키를 누른 프레임에만 부른다.</summary>
        bool IsBuildMenuOpen()
        {
            PlayerController player = gm.Player;
            if (player == null)
            {
                buildOwner = null;
                build = null;
                return false;
            }
            if (buildOwner != player)
            {
                buildOwner = player;
                player.TryGetComponent(out build);
            }
            return build != null && build.MenuOpen;
        }

        bool IsRegistered(ISimStep system)
        {
            return worldSteps.Contains(system) || defenseSteps.Contains(system) || projectileSteps.Contains(system);
        }

        List<ISimStep> PhaseList(SimPhase phase)
        {
            if ((int)phase >= (int)SimPhase.Projectile) return projectileSteps;
            if ((int)phase >= (int)SimPhase.Defense) return defenseSteps;
            return worldSteps;
        }

        /// <summary>
        /// 등록된 시스템 하나가 이번 스텝에 돌 수 있는가: 꺼진 컴포넌트와 파괴된 Unity 객체는 아니다 (기존 Update 가 꺼진 컴포넌트에 불리지 않는 것과 같다).
        /// 파괴된 객체의 멤버를 만지면 예외가 나므로 Unity 의 null 판정을 먼저 거친다. 평범한 C# 객체는 항상 돈다.
        /// </summary>
        static bool IsRunnable(ISimStep system)
        {
            if (system == null) return false;
            var behaviour = system as Behaviour;
            if (behaviour != null) return behaviour.isActiveAndEnabled;
            var unityObject = system as UnityEngine.Object;
            if (!ReferenceEquals(unityObject, null)) return unityObject != null; // Unity 객체인데 Behaviour 가 아니거나 이미 파괴된 것
            return true;
        }

        /// <summary>등록된 시스템을 등록 순서대로 부른다. 도중에 등록 · 해제가 일어나도 흔들리지 않게 복사본을 돈다.</summary>
        void RunRegistered(List<ISimStep> systems, float h)
        {
            if (systems.Count == 0) return;
            simScratch.Clear();
            simScratch.AddRange(systems);
            for (int i = 0; i < simScratch.Count; i++)
            {
                ISimStep system = simScratch[i];
                if (!IsRunnable(system)) continue;
                try { system.SimStep(h); }
                catch (Exception e) { ReportFailure(e); }
            }
            simScratch.Clear();
        }

        /// <summary>
        /// 시스템 하나의 예외를 기록하고 스텝을 이어 간다. 기존 Unity Update 는 컴포넌트마다 예외가 갈라져 한 시스템의 실패가 다른 시스템의 갱신을 막지 않았는데,
        /// 중앙 구동기에서는 예외가 스텝 전체를 끊어 이후 시스템이 매 프레임 멈추게 된다 (4~7단계의 새 시스템도 여기에 등록된다). 같은 격리를 지킨다.
        /// 예외는 Debug.LogException 으로 남으므로 시험에서는 여전히 실패로 잡힌다.
        /// </summary>
        void ReportFailure(Exception exception)
        {
            // 64배에서 같은 예외가 하위 스텝마다 나면 프레임당 백여 줄이 쌓여 콘솔이 묻힌다: 렌더 프레임(또는 직접 부른 Step) 하나에 처음 몇 개만 남긴다
            if (failureLogs < MaxFailureLogsPerFrame) Debug.LogException(exception);
            else if (failureLogs == MaxFailureLogsPerFrame) Debug.LogWarning("시뮬레이션 하위 스텝의 예외가 이 프레임에 더 있었다 (예외 로그는 프레임당 " + MaxFailureLogsPerFrame + "개까지만 남긴다)");
            failureLogs++;
        }

        /// <summary>한 하위 스텝의 전체 순서 (기존 Update 실행 순서를 그대로 잇는다 - 번호는 DefaultExecutionOrder)</summary>
        void RunPipeline(float h)
        {
            // 게임 진행 시간 (GameManager -200) -> 행성 자전 (Planet -100) -> 소행성 공전 (Asteroid -50).
            // 행성은 스텝마다 돌려야 한다: 운석의 충돌 보간(Meteor.MarkContact)과 보호막 돔의 역회전이 '지난 Advance 이후 행성이 돈 각도'를 쓰기 때문이다.
            gm.AdvancePlayTime(h);
            Planet planet = gm.Planet;
            if (planet != null && planet.isActiveAndEnabled)
            {
                try { planet.Step(h); }
                catch (Exception e) { ReportFailure(e); }
            }
            IReadOnlyList<Asteroid> asteroids = gm.Asteroids;
            for (int i = 0; i < asteroids.Count; i++)
            {
                Asteroid asteroid = asteroids[i];
                if (asteroid == null || !asteroid.isActiveAndEnabled) continue;
                try { asteroid.UpdateOrbit(); }
                catch (Exception e) { ReportFailure(e); }
            }

            // Actors share the current celestial frame; input edges and mouse run once per rendered frame.
            if (gm.State == GameState.Playing)
            {
                bool first = !inFrame || actorFirstStep;
                float mouseSeconds = inFrame ? actorMouseSeconds : h;
                if (gm.Ships != null && gm.Ships.isActiveAndEnabled)
                {
                    try { gm.Ships.SimulateInput(h, first, mouseSeconds); }
                    catch (Exception e) { ReportFailure(e); }
                }
                if (gm.Player != null && gm.Player.isActiveAndEnabled)
                {
                    try { gm.Player.SimulateInput(h, first); }
                    catch (Exception e) { ReportFailure(e); }
                }
            }

            // 스냅샷: 이번 스텝 시작 시점의 운석 · 미사일 · 파편. 이번 스텝에 새로 생기는 것은 목록에 없으니 다음 스텝부터 움직인다.
            // (DropZonePlayTests · ShieldGeneratorPlayTests · MissileLauncherPlayTests 가 '만들어진 프레임에는 움직이지 않는다'를 요구한다)
            // 땅에 놓인 파편은 낙하할 일이 없으니 복사하지 않는다.
            meteorScratch.Clear();
            meteorScratch.AddRange(Meteor.Active);
            missileScratch.Clear();
            missileScratch.AddRange(Missile.Active);
            debrisScratch.Clear();
            List<Debris> allDebris = Debris.All;
            for (int i = 0; i < allDebris.Count; i++)
            {
                Debris debris = allDebris[i];
                if (debris != null && !debris.Landed) debrisScratch.Add(debris);
            }

            // 웨이브 -> 운석 낙하 -> 보호막 -> 새 월드 시스템 (모두 실행 순서 0)
            WaveManager waves = gm.Waves;
            if (waves != null && waves.isActiveAndEnabled)
            {
                try { waves.Tick(h); }
                catch (Exception e) { ReportFailure(e); }
            }
            for (int i = 0; i < meteorScratch.Count; i++)
            {
                Meteor meteor = meteorScratch[i];
                if (meteor == null || !meteor.IsAlive || !meteor.isActiveAndEnabled) continue;
                try { meteor.Advance(h); }
                catch (Exception e) { ReportFailure(e); }
            }
            meteorScratch.Clear();

            IReadOnlyList<ShieldGenerator> generators = ShieldGenerator.Generators;
            shieldScratch.Clear();
            for (int i = 0; i < generators.Count; i++) shieldScratch.Add(generators[i]);
            for (int i = 0; i < shieldScratch.Count; i++)
            {
                ShieldGenerator shield = shieldScratch[i];
                if (shield == null || shield.IsDestroyed || !shield.isActiveAndEnabled) continue;
                try { shield.Tick(h); }
                catch (Exception e) { ReportFailure(e); }
            }
            shieldScratch.Clear();

            RunRegistered(worldSteps, h);

            // 송수신 평가 (3) -> 탐지 (5): 이번 스텝의 새 위치와 전력 상태로 방어시설이 표적을 고른다
            TransmissionSystem transmission = gm.Transmission;
            if (transmission != null && transmission.isActiveAndEnabled)
            {
                try { transmission.Evaluate(); }
                catch (Exception e) { ReportFailure(e); }
            }
            DetectionSystem detection = gm.Detection;
            if (detection != null && detection.isActiveAndEnabled)
            {
                try { detection.Refresh(); }
                catch (Exception e) { ReportFailure(e); }
            }

            // 방어시설 (10). 이번 스텝에 부서진 건물(IsDestroyed)은 건너뛴다 - 파괴는 프레임 끝에 반영되지만 목록에서는 바로 빠진다.
            buildingScratch.Clear();
            buildingScratch.AddRange(Building.All);
            for (int i = 0; i < buildingScratch.Count; i++)
            {
                Building building = buildingScratch[i];
                if (building == null || building.IsDestroyed || !building.isActiveAndEnabled) continue;
                try
                {
                    var turret = building as Turret;
                    if (turret != null)
                    {
                        turret.Tick(h);
                        continue;
                    }
                    var laser = building as Laser;
                    if (laser != null)
                    {
                        laser.Tick(h);
                        continue;
                    }
                    var launcher = building as MissileLauncher;
                    if (launcher != null)
                    {
                        launcher.Tick(h);
                        continue;
                    }
                    var silo = building as NukeSilo;
                    if (silo != null) silo.Tick(h);
                }
                catch (Exception e) { ReportFailure(e); }
            }
            buildingScratch.Clear();

            RunRegistered(defenseSteps, h);

            // 미사일 (20): 방어시설이 방금 쏜 미사일은 스냅샷에 없으니 다음 스텝에 처음 움직인다
            for (int i = 0; i < missileScratch.Count; i++)
            {
                Missile missile = missileScratch[i];
                if (missile == null || missile.Outcome != MissileOutcome.Flying || !missile.isActiveAndEnabled) continue;
                try { missile.Step(h); }
                catch (Exception e) { ReportFailure(e); }
            }
            missileScratch.Clear();

            RunRegistered(projectileSteps, h);

            // 파편 낙하 (자전 연출은 파편 자신의 Update 가 실제 시간으로 한다)
            for (int i = 0; i < debrisScratch.Count; i++)
            {
                Debris debris = debrisScratch[i];
                if (debris == null || debris.Landed || !debris.isActiveAndEnabled) continue;
                try { debris.Fall(h); }
                catch (Exception e) { ReportFailure(e); }
            }
            debrisScratch.Clear();
        }
#endif
    }
}
