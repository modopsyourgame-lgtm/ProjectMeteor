# 5차 1단계 계약 (리드가 정함 - 에이전트는 이 계약과 파일 소유를 지킨다)

작업: 프로젝트 `C:\Unity\ProjectMeteor` (Unity 6000.3.14f1, URP, C# 9). 명세는 `phase5_spec.md` 의 [단계 1] (시간 배속 · 착탄 HUD · 철거). 코드 지도는 같은 폴더의 `P5map_*.md`
(A_time = 시간 배속 설계 / B_economy = 철거 · 환불 / C1_health = 건물 수명 주기 / E_player_hud = 입력 · HUD / F_tests_editor = 시험 도구 / SYNTHESIS = 결정 목록과 키 표) - 필요한 절을 읽을 것.

## 모두가 지킬 규칙
- 에이전트는 Unity 를 실행하지 않는다 (리드가 컴파일 · 시험을 돌린다). 컴파일 오류 · 경고(CS) 0 이 목표이므로 코드를 읽으며 시그니처를 정확히 맞춘다. `Debug.LogError` 는 런타임에 쓰지 않는다 (PlayMode 시험이 실패한다).
- 자기 소유가 아닌 파일은 고치지 않는다. 필요하면 최종 보고(`neededFromOthers`)에 적는다. 리드가 이미 끝낸 것(아래)은 다시 하지 않는다.
- 주석은 한국어, 주변 코드의 밀도 · 이름 · 관용을 따른다 ("5차 1단계" 표기). 새 정적 목록은 `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)] ResetStatics` 가 필요하다. HUD 문자열은 정수 키가 바뀔 때만 만들고 정상 상태 프레임은 할당 0 이어야 한다 (HudAllocationPlayTests 규약).
- 기존 시험을 지우거나 약하게 만들지 않는다. 새 규칙 때문에 깨지는 기존 시험은 새 기준으로 고치고 그 이유를 최종 보고(`changedExistingTests`)에 적는다 (리드가 Docs/Phase5Log.md 에 옮긴다).
- 새 수치는 GameConfig (리드가 이미 `devTools` · `demolish` 그룹을 넣었다). 정해야 하는 동작은 가장 단순하게 정하고 `decisions` 에 적는다.
- 시험은 `[Test]` (프레임 없이 직접 Tick/Step 호출) 를 우선한다. 시험용 월드는 `TestWorld.Create(...)`; 입력은 `FakeInput` (`GameInput.Source = fake` 를 Create 뒤에 지정, 끝나면 `GameInput.ResetToDevice()`).

## 리드가 이미 끝낸 것 (읽기만)
- `GameConfig.devTools` (`DevToolsConfig`: enabled, timeMultipliers {1,2,4,8,16,32,64}, maxSubstepSeconds 1/60, maxStepsPerFrame 128) 와 `GameConfig.demolish` (`DemolishConfig`: holdSeconds 1, refundRatio 1, upgradeRefundRatio 0.5), 마이그레이션 Step 23.
- `IInputSource` 에 `int TimeScaleStepPressed` (]=+1, [=-1), `bool DemolishHeld` (X 누르는 동안), `bool RepairPressed` (R) 추가 + `GameInput.TimeScaleStepFromKeys(Func<Key,bool>)` + `FakeInput` 세 속성.
- `Runtime/Game/DevTools.cs` (`DevTools.IsAvailable(config)`, `DevTools.CompiledIn`).
- `Runtime/Game/SimulationLoop.cs` **뼈대**: `SimPhase` 열거형 {World=0, Defense=10, Projectile=20}, `ISimStep { void SimStep(float h); }`, `SimulationLoop` (`[DefaultExecutionOrder(-150)]`) 의 `static bool IsDriving`, `bool DrivesThisFrame`, `Init(GameManager)`, `BeginFrame()` 빈 몸체. `GameManager.Sim` 프로퍼티(Awake 에서 AddComponent + Init), `GameManager.Update` 맨 앞에서 `Sim.BeginFrame()` 을 부르고 `if (!SimulationLoop.IsDriving) AdvancePlayTime(Time.deltaTime);`.
- 아래 시스템의 `Update()` 첫 줄에 `if (SimulationLoop.IsDriving) return;` 가 이미 있다: Planet (+ 새 공개 `Step(float dt)`), Asteroid, Meteor, DetectionSystem, TransmissionSystem, Turret, Laser, MissileLauncher, NukeSilo, Missile, ShieldGenerator; Debris 는 낙하만 건너뛰고 자전 연출은 그대로.
- `WaveManager`: `elapsed` double 로 바뀜, 새 공개 프로퍼티 `float EarliestPendingImpactSeconds` (대기 중 운석 중 가장 먼저 닿을 것의 남은 초, 없으면 +inf), `float NextWaveImpactEstimateSeconds` (다음 웨이브까지 + 가장 빠른 낙하 시간, 멈춰 있으면 +inf).
- 컴파일 확인 완료 (error CS 0 / warning CS 0).

## SimulationLoop 공개 계약 (SIM-IMPL 이 구현, 다른 에이전트는 이 면만 쓴다)
```csharp
public sealed class SimulationLoop : MonoBehaviour {
    public static bool IsDriving { get; }                // 이미 있음
    public bool DrivesThisFrame { get; }                 // 프레임 맨 앞 BeginFrame 에서 정해 프레임 끝까지 유지
    public bool Available { get; }                       // DevTools.IsAvailable(gm.Config)
    public int Multiplier { get; }                       // 선택한 배속 (config.devTools.timeMultipliers[MultiplierIndex]); 개발 도구가 꺼져 있으면 항상 1
    public int MultiplierIndex { get; }
    public bool SetMultiplierIndex(int index);           // 범위로 자른다; !Available 이면 false
    public bool StepMultiplier(int direction);           // -1/+1, 양 끝에서는 그대로
    public bool ForceDriver { get; set; }                // 시험용: 배율 1 이어도 구동기가 돌린다
    public float EffectiveMultiplier { get; }            // 마지막으로 구동한 프레임의 (실제 시뮬레이션한 게임 초 / 실제 프레임 초). 구동 안 한 프레임은 1
    public int LastStepCount { get; }                    // 마지막 프레임의 하위 스텝 수
    public float LastStepSeconds { get; }                // 그 스텝 하나의 길이 h
    public bool MuteCosmeticFx { get; }                  // 구동 중 마지막이 아닌 하위 스텝(또는 배율 > 4)에서 순수 연출(예광 · 섬광 · 스파크 · 격추 폭발)을 만들지 않게 하는 플래그
    public void BeginFrame();                            // 배속 키를 읽고(Available && gm.PlayerControlActive && 건설 메뉴 닫힘 && 우주선 조종 중 아님) DrivesThisFrame 을 정한다
    public void RunFrame(float realDt);                  // Update(-150) 가 DrivesThisFrame 일 때 Time.deltaTime 으로 부르고, 시험은 직접 부른다. realDt<=0 이면 아무것도 안 한다
    public void Step(float h);                           // 하위 스텝 하나: 아래 파이프라인 전체
    public void Register(ISimStep system, SimPhase phase);   // 5차 새 시스템용 (중복 등록 무시)
    public void Unregister(ISimStep system);
}
```
스텝 계획은 순수 함수 `SimStepPlans.Compute(float realDt, int multiplier, float maxSubstepSeconds, int maxStepsPerFrame, bool force)` -> `SimStepPlan { int Steps; float StepSeconds; float SimulatedSeconds; float DroppedSeconds; bool Drives }`
(`Core/SimStepPlan.cs`). 규칙: 배율 1 이고 force 아님 -> Drives=false. 그 밖에는 `k = max(1, ceil(realDt / hMax - 1e-3))`, `n = M * k`(M=1 이면 k), `h = realDt / k`;
n > maxStepsPerFrame 이면 n 을 자르고 나머지 시간은 버린다(SimulatedSeconds = n*h, DroppedSeconds = 버린 양). realDt<=0 이면 Steps=0. 2의 거듭제곱 M 과 realDt<=hMax 이면 정확히 M 번의 realDt 스텝.

### Step(h) 파이프라인 (기존 Update 실행 순서 그대로, P5map_A_time.md 3.3 / 7.1)
1. `gm.AdvancePlayTime(h)`  2. `Planet.Step(h)` (gm.Planet)  3. 켜진 소행성마다 `UpdateOrbit()`
4. 이번 스텝 시작 시점의 운석 · 미사일 · 파편 목록을 **스냅샷**한다 (이번 스텝에 새로 생기는 것은 다음 스텝부터 움직인다 - DropZonePlayTests.cs:693 · ShieldGeneratorPlayTests.cs:804 · MissileLauncherPlayTests.cs:673 가 요구)
5. `Waves.Tick(h)` -> 스냅샷 운석 `Advance(h)` (살아 있고 isActiveAndEnabled) -> `ShieldGenerator.Generators` 마다 `Tick(h)` -> 등록된 `SimPhase.World` 시스템 `SimStep(h)`
6. `Transmission.Evaluate()` -> `Detection.Refresh()`
7. `Building.All` 스냅샷 중 `Turret/Laser/MissileLauncher/NukeSilo` 의 `Tick(h)` (IsDestroyed · !isActiveAndEnabled 건너뜀) -> 등록된 `SimPhase.Defense` 시스템 -> 스냅샷 미사일 `Step(h)` -> 등록된 `SimPhase.Projectile` 시스템 -> 스냅샷 파편 `Fall(h)`
- 비활성(`enabled=false`)이거나 `IsDestroyed` 인 것은 건너뛴다 (시험이 `enabled=false` 로 얼려 둔다). 목록은 재사용 `List<T>` 에 복사 (할당 0). 우주선 · 플레이어 · 카메라 · 권총 · HUD · FX 는 구동기 밖에서 실제 `Time.deltaTime` 으로 평소처럼 돈다.
- 구동기는 우주선을 조종 중이면(`gm.Ships.Ship` 이 탑승 상태 - 정확한 속성은 SpaceshipSystem/Spaceship 을 읽고 고를 것) 구동하지 않는다 (배율 1 취급, 배속 키 무시, 선택한 배율 값은 유지).

## 입력 / 상태 계약 (철거)
`PlayerInteractor` (DEMOLISH 가 추가) 가 공개: `float DemolishProgress` (0..1, 길게 누르는 중이 아니면 0), `bool DemolishHolding`, `Building DemolishTarget` (진행 중인 대상, 없으면 null).
`BuildingService` (DEMOLISH 가 추가): `string CanDemolish(Building b)` (철거할 수 있으면 null, 아니면 사유 문장), `int RefundOf(Building b)`, `bool TryDemolish(Building b, out string message)`.
`Building` (DEMOLISH 가 추가): `public virtual string DemolishBlockReason => null;` 와 `public int UpgradeSpent { get; set; }` (업그레이드에 쓴 누적 비용 - TryUpgrade 가 새 시설로 이어 준다).
`HoldProgress` (DEMOLISH, `Core/HoldProgress.cs`): 순수 상태기계 - `Tick(float dt, bool held, bool allowed, int targetKey, float duration)`, `Progress`, `Active`, `Completed`(완료한 틱에만 true), `Cancel()`.
규칙: 새로 누른 순간(held 의 상승 에지) **그때 allowed && targetKey != 0** 일 때만 시작한다 (우주선에서 X 를 누른 채 내려도 · 죽은 채 · 모달 중에 누른 것은 시작하지 않는다). 시작 뒤 held 가 풀리거나 allowed 가 풀리거나 targetKey 가 바뀌거나 0 이 되면 취소(진행 0).
progress >= 1 이 되는 틱에 Completed=true 를 한 번 내고, 다시 시작하려면 키를 떼었다 눌러야 한다. duration = `config.demolish.holdSeconds`, dt = 실제 `Time.deltaTime` (배속과 무관, F10 일시정지에서는 0).
철거 규칙: 설치비는 손상과 무관하게 `round(CostOf(kind) * demolish.refundRatio)` 회수 + `round(UpgradeSpent * demolish.upgradeRefundRatio)`; 전선은 `Dismantle()` 안의 기존 환불 경로(Power.RemoveBuilding -> Link.Cost 환불)로 지불액 그대로; 전선 기둥 본체도 100% (기존 "기둥 본체 환불 없음"은 **운석 파괴(Break)와 업그레이드 교체(Dismantle)에는 그대로**, 플레이어 철거에만 새 규칙). 메시지(토스트)는 한 문장으로 합친다 ("철거: 건물 +A, 전선 +B" - 전선 환불 토스트가 여러 번 덮어쓰므로 마지막에 한 번 쓴다).
철거 불가: `DemolishBlockReason != null` (NukeSilo 가 Warning/Launching 중이면 사유 반환; 본부(5단계)는 그때 override). 막힌 건물에 X 를 새로 누르면 토스트로 사유만 알린다.

## HUD 계약 (HUD 가 구현)
- 우측 위 웨이브 패널(HudLayout.TopRight 430x92, 라벨 404x80): **크기를 바꾸지 않는다**. 1줄: "웨이브 N" + (배율 != 1 이면) 굵은 태그 `x16` (구동이 잘려 실제 배율이 더 낮으면 `x16 (실제 x9.8)`); 2줄: 운석 착탄 시간.
- 2줄 규칙: `liveMin` = `Meteor.Active` 중 살아 있는 것의 `SecondsToImpact` 최솟값(+inf 제외), `pending` = `Waves.EarliestPendingImpactSeconds`, `estimate` = `Waves.NextWaveImpactEstimateSeconds`.
  `min(liveMin, pending)` 이 유한하면 "운석 착탄까지 <b>N</b>초" (정확), 아니면 `estimate` 가 유한하면 "운석 착탄까지 <b>약 N</b>초" (예상, 다음 웨이브 첫 운석의 하한), 둘 다 아니면 "운석 착탄까지 -". 게임오버면 "종료". 10초 미만은 소수 첫째 자리까지, 이상은 정수 초. 키는 정수(초 또는 0.1초)라서 정상 상태 프레임 할당 0. +inf/NaN 은 `HudText.Tenths` 에 넣기 전에 거른다 (정의되지 않은 캐스트).
  순수 함수로 `Core/ImpactEta.cs` 에 둔다 (EditMode 시험).
- 철거 진행 표시 `HudHoldBar` (새 plain class, 새 파일): 십자선 아래 `(anchor .5,.5; pivot .5,1; 0,-36; 80x8)` 막대 + 라벨은 기존 Prompt 줄에 ("철거 62%  <건물 이름>"). `PlayerInteractor.DemolishHolding` 일 때만 보이고, 4단계(채집)에서 재사용한다. 건물을 바라보고 있고 우주선 조종 중이 아닐 때 Prompt 줄에 "[X] 길게 눌러 철거" 힌트(기존 프롬프트들과 겹치지 않게, 우선순위가 낮다).
- 패널 크기 · 개수(`HudLayout.Panels().Count == 11`)는 바꾸지 않는다.

## 파일 소유
- SIM-IMPL: `Runtime/Game/SimulationLoop.cs`, `Runtime/Core/SimStepPlan.cs`(새), `Runtime/Game/Fx.cs`(연출 억제만), `Tests/EditMode/SimStepPlanTests.cs`(새), `Tests/EditMode/DevToolsTests.cs`(새; 키 매핑 `TimeScaleStepFromKeys` · 사다리 · DevTools 가용성 · 마이그레이션 23 기본값 포함)
- SIM-VERIFY: `Tests/PlayMode/SimHarness.cs`(새), `Tests/PlayMode/TimeMultiplierPlayTests.cs`(새), `Tests/PlayMode/TestWorld.cs`(`StepWorld(dt)` 등 도우미 추가만 - 이 파일의 유일한 소유자)
- HUD: `Runtime/Core/ImpactEta.cs`(새), `Runtime/UI/HudText.cs`, `Runtime/UI/HudView.cs`, `Runtime/UI/HudHoldBar.cs`(새), `Tests/EditMode/ImpactEtaTests.cs`(새), `Tests/PlayMode/HudTimerPlayTests.cs`(새) 와 기존 HUD 시험의 필요한 수정
- DEMOLISH: `Runtime/Core/HoldProgress.cs`(새), `Runtime/Buildings/Building.cs`, `Runtime/Buildings/BuildingService.cs`, `Runtime/Buildings/NukeSilo.cs`, `Runtime/Player/PlayerInteractor.cs`, `Runtime/Game/GameManager.cs`(GameStats 에 `BuildingsDemolished` 한 줄만), `Tests/EditMode/HoldProgressTests.cs`(새), `Tests/PlayMode/DemolishPlayTests.cs`(새)
- 리드: GameConfig · GameInput · GameManager(나머지) · WaveManager · 마이그레이션 · 마이그레이션 시험 · 문서.

## 최종 보고 형식 (JSON)
`files` (만들거나 고친 파일), `summary`, `decisions` (정한 방식), `changedExistingTests` (파일 + 이유), `neededFromOthers`, `uncertain` (컴파일 · 동작이 불확실한 곳), `testsAdded` (시험 이름 목록).
