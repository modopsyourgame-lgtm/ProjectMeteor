# ProjectMeteor 5차 작업 인계 (Codex용) - 2~8단계

이 문서는 Claude Code 가 5차 작업의 **1단계까지 구현 · 검증 · 커밋**하고, 나머지(2~8단계)를 Codex 가 이어서 하도록 넘기는 인계서다. 사용자 명세 원문은 `Docs/Phase5Notes/phase5_spec.md` 에 그대로 있다 - **그 원문이 이 문서보다 우선**한다.

## 0. 지금 상태

- HEAD `b1b81a7 [5차-1단계] 시간 배속 · 착탄 HUD · 건물 철거` (그 뒤 `[5차-인계]` 문서 커밋 하나). 작업 트리 깨끗. 컴파일 오류 · 경고 0, **EditMode 545/545, PlayMode 770/770** (1단계 게이트).
- 남은 일: **2~8단계 + 최종 보고서(`Docs/Phase5Report.md`) + 사용자 체크리스트**. 단계마다 `Docs/Phase5Log.md` 에 1단계와 같은 형식으로 기록한다 (구현 / 정한 방식 / 기존 시험 변경과 이유 / 검증 수치 / 막힘 / 모델 문제 / 사람이 확인할 것).
- **시작 전 확인 (명세):** `git log` / `git status` 에서 HEAD 가 `[4차-5단계]` 커밋이거나 그 뒤이고 커밋 안 된 변경이 없을 것, **이 프로젝트(`C:\Unity\ProjectMeteor`)를 연 Unity 가 없을 것**. 하나라도 어긋나면 아무것도 바꾸지 말고 멈춰서 보고한다. (같은 컴퓨터에서 다른 프로젝트 `ProjectMine` / `ProjectBushfire` 의 Unity 가 돌고 있을 수 있다. `Tools/unity-run.ps1` 은 이 프로젝트 경로만 막으므로 진행에는 지장이 없지만 시간을 재는 시험이 흔들리니 성능 측정 전에는 겹치는지 확인한다.)

## 1. 먼저 읽을 것 (순서대로)

1. `Docs/Phase5Notes/phase5_spec.md` - 사용자 명세 원문 (단계 1~8, 진행 방식, 보고서, 사용자 체크리스트).
2. `Docs/Phase5Notes/P5map_SYNTHESIS.md` - **결정 목록 D1~D18 (0절)**, 키 표 (1절), 파일 겹침 표 (2절), 단계별로 깨지는 시험 (3절), 위험 순위 (4절), 단계 내 구현 순서와 파일 소유 분담 (6절), 아무도 못 정한 것 (7절). 맨 위 "LIVE STATE" 절은 1단계가 진행 중이던 때의 스냅샷이라 지금은 해당 없다.
3. `Docs/Phase5Log.md` - 1단계 기록과 공통 결정.
4. `Docs/Phase5Notes/step2_contract.md` - 2단계 상세 계약 (SYNTHESIS 와 어긋나면 SYNTHESIS 가 우선; 특히 D3: 옛 에너지 필드는 건드리지 않고 새 필드를 더한다).
5. 필요할 때 코드 지도 `Docs/Phase5Notes/P5map_A_time / B_economy / C1_health / C2_defense / D_planet / E_player_hud / F_tests_editor / G_ship_fx.md` (각각 "TL;DR" 가 맨 위에 있다. 줄 번호는 `7c5c01f` 기준이라 1단계 이후 일부 밀렸다).
6. `Docs/DevNotes.md` (맨 끝 "5차 1단계" 절과 Update 실행 순서 표), `Docs/Phase4Report.md`, `Docs/Phase3Log.md`. `C:\Unity\MeteorArt` 는 **읽기 전용** (이번에는 새 모델 없음).

## 2. 규칙 (사용자 명세 요약 - 원문이 우선)

- 단계 순서대로. 단계마다 **컴파일 오류 · 경고 0 -> 전체 EditMode / PlayMode 통과 -> git 커밋 (작성자 SUL, 메시지 `[5차-N단계] ...`)** -> 다음 단계. (이 저장소의 이전 Codex 커밋은 Co-Authored-By 줄 없이 썼다.)
- 기존 시스템(건설 · 전력 · 탐지 · 조준 · 발사 · 피해 · 우주선 · 소행성)을 **재사용**하고 중복 시스템을 만들지 않는다.
- 규칙 변경으로 깨지는 기존 시험은 **새 기준으로 고치고 이유를 `Docs/Phase5Log.md` 에 기록** (삭제 · 약화 금지).
- 한 단계가 2회 연속 수정해도 안 되면 커밋하지 말고 **"막힘" 표시** 후 의존 없는 다음 단계로.
- 새 수치는 전부 GameConfig (마이그레이션 추가, 사용자 수정값 보존: 옛 기본값일 때만 교체). 정해야 하는 동작은 가장 단순하게 정하고 "정한 방식" 에 기록.
- 새 오브젝트(나무, 광석, 본부, 적, 침공 우주선, 둥지, 채집 도구)의 외형은 **Unity 기본 도형 임시 조합 + 색**으로만. 명세에 없는 형태를 추측해서 만들지 않는다. 나중에 모델로 교체하기 쉽게 프리팹 분리 + `PrefabCatalog` 등록. 애니메이션은 범위 아님. 모델 형상은 고치거나 새로 만들지 않고 문제는 "모델 문제" 에 기록.
- **실행하지 못한 검사는 완료로 표시하지 않는다.**
- 범위 아님: 실제 3D 모델 · 애니메이션, 무기 강화(+10), 상점, 성간 이동, 우주선 무기, 행성 회복.
- 사용자에게는 한국어로 답한다 (명령어 · 경로 · 코드 이름은 원문). **결과 보고는 마지막에 복사 가능한 코드 블록 한 덩어리**로 요약을 붙인다 (다른 AI 에게 전달할 수 있게).

## 3. 1단계에서 만든 기반 (재사용할 것)

- **시간 배속**: `gm.Sim` (`SimulationLoop`, 실행 순서 -150). 배율 1 이면 기존 Update 경로 그대로, 배율 > 1 또는 `ForceDriver` 면 기존 Update 순서를 잘게 나눈 하위 스텝(1/60초, 프레임당 128개 상한)으로 돈다. `Time.timeScale` 은 건드리지 않는다. 구동 중에는 각 시스템 `Update()` 첫 줄 `if (SimulationLoop.IsDriving) return;` 이 비켜선다 (소스 검사 시험 `DrivenSystemGateTests` 가 13개 시스템의 가드를 지킨다). **새 월드 시스템(4~7단계: 재생 · 둥지 · 적 · 침공 · 부활 ...)은 `ISimStep.SimStep(h)` 를 구현하고 `gm.Sim.Register(system, SimPhase.World/Defense/Projectile)` 로 등록**하며, 자기 `Update()` 는 `if (SimulationLoop.IsDriving) return; SimStep(Time.deltaTime);` 로 평소에 돈다. 월드 시간 타이머는 `gm.PlayTime` 마감 시각이나 `h` 누적, 플레이어가 직접 누르는 시간(X 철거 · 채집 · 권총)은 실제 `Time.deltaTime`. 시스템 하나의 예외는 `Debug.LogException` 으로 남기고 스텝을 이어 간다.
- **시험 도구**: `TestWorld.StepWorld(dt)` / `UseMultiplier(m)` / `RunSimFrames`, `SimHarness` (같은 장면을 x1 · x8 · x64 로 돌려 사건 목록 · 시각 · 지점이 같은지 견준다. 새 시스템도 이 하니스로 "배속에서도 같은 게임 시간 결과" 를 확인할 것), `FakeInput` (1단계에서 `TimeScaleStepPressed` / `DemolishHeld` / `RepairPressed` 추가 - 5단계의 수리 R 은 `RepairPressed` 가 이미 있다).
- **HUD**: 우측 위 웨이브 패널(크기 불변)에 "운석 착탄까지 N초" + 배속 태그, `HudHoldBar` (십자선 아래 진행 막대 - 4단계 채집이 `HudView.HoldBar.ShowNamed(동사, 진행 0~1, 이름)` 로 그대로 쓴다), `ImpactEta` (순수), `WaveManager.EarliestPendingImpactSeconds` / `NextWaveImpactEstimateSeconds`.
- **철거**: `BuildingService.CanDemolish / RefundOf / TryDemolish`, `Building.DemolishBlockReason` (5단계 본부가 override), `Building.UpgradeSpent` (2단계 제자리 업그레이드가 `+= 비용` 으로 이어야 철거가 업그레이드 지출의 50% 를 돌려준다), `GameStats.BuildingsDemolished`, `HoldProgress` (순수 길게 누르기 상태기계). 알림은 한 칸(마지막에 쓴 것이 남는다)이라 한 문장으로 합쳐 쓴다.
- **설정**: `GameConfig.devTools` / `demolish`, 마이그레이션 **최신 = 23** (다음 단계는 24, 단계당 한 항목: 2단계 = 24 ... 7단계 = 29, 8단계 필요하면 30).
- **키 지도**: 기존 키는 하나도 바꾸지 않는다. `[ ]` 시간 배속은 건설 메뉴가 닫혀 있을 때만(열려 있으면 도구 13 · 14), 숫자 1 · 2 무기 전환(4단계)도 같은 방식, X 길게 누르기는 우주선 조종 중이 아닐 때만, R 수리(5단계)는 게임 중에만 + 게임오버 R 재시작은 1초 유예, T 는 핵 사일로 자동 토글이 먼저 그 밖은 방어시설 우선순위 순환, 새 건설 도구 키는 `;` `'`.

## 4. 단계별 계획 (요약 - 자세한 근거는 SYNTHESIS 0 · 6절과 지도)

- **2단계 추출기 3종**: `Docs/Phase5Notes/step2_contract.md` 대로. `BuildingKind.ExtractorTier2=14 / ExtractorTier3=15` (1단 = 기존 `Extractor`), 같은 클래스 `Extractor` 에 프리팹에 굽는 `tier` + 런타임 `level` (1..3), 프리팹 `Extractor_L1 / L3 / L5` 재사용, **제자리 업그레이드** (공간 검사 없음), 새 필드 `energy.outputByTier[9]` {30,45,60, 90,120,150, 220,290,360} · `tierMaxLevel` 3 · `upgradeCostRatios` {0.6, 1.0} · `levelGlow`, `build.extractorTier2Cost` 240 / `Tier3Cost` 720 (1:4:12), `wire.extractorCapacity` 3 (`aimRange` 뒤), 레벨 구분은 발광 밝기만 (`MaterialPropertyBlock`, `Building.SetHighlight(null)` 이 속성 블록을 지우니 `OnHighlightCleared` 훅으로 다시 건다), 도구 16 · 17 (`;` `'`), 메뉴 17줄 (698px, 캔버스 높이 994). **`-Mode build` 필요** (프리팹의 `level` -> `tier`). 시험 변경이 큼: `TestWorld.SpawnExtractor(dir, tier, level)` (두 번째 인수 뜻이 바뀜, 호출 120곳), 약한 추출기(10 < 포탑 12)에 기댄 부족 시험, 종류 개수 시험(BuildingKind 16 개 / 쌍 개수 256/2/2/56/196), 업그레이드 공간 시험은 "절대 막히지 않는다" 로. 검증: 9가지 출력값, 업그레이드 비용, 철거 회수액(업그레이드 포함), 전선 3개 한도, 전력 표.
- **3단계 나무 · 광석**: 결정 D4 "옵션 C" - 기존 `int *Cost` 는 **총점으로 남기고** 항목별 나무 몫(wood)을 그룹 끝에 추가 (`wood = 몫`, `ore = 총점 - wood`), `ResourceCost(wood, ore)` 구조체, `Wallet.Wood / Ore / Amount(=합)`, `Add / CanAfford / TrySpend(ResourceCost)` (int 중복 정의를 조용히 두지 않는다), 전선은 25m 마다 나무 1 (`Link.Cost` 는 int = 나무 단위), 탄두는 광석만, 파편 = 광석 (E 줍기), 시작 지갑은 총 400 을 유지하고 `economy.startingWood`(제안 150) 를 더해 광석 250, 추출기 나무 몫 1:4:12 가 나무 · 광석 양쪽에서 정확히 유지 (제안표 `P5map_B_economy.md` 7.1b: 1단 20/40, 2단 80/160, 3단 240/480). **비용 재분배표를 보고서에 낸다.** 웨이브 간격 40 -> 300초 (+ `DefenseScenarioPlayTests` 의 650초 상한 · 5웨이브 가정이 깨지므로 시험에서 간격을 명시하거나 배속 구동기를 쓴다). HUD 좌상단에 "나무 N  광석 M", 메뉴 비용 두 숫자. 시험 변경이 가장 큼 (지갑 345줄 / 38 파일, 비용 370줄 / 32 파일): 시험 도우미 `world.Fund(wood, ore)` / `Drain` / `LeaveShort(cost)` 로 기계적으로 바꾼다.
- **4단계 채집 · 배치**: 결정 D(지도 D 9절). `ResourceField`: 큐브스피어 위 **독립 고정 깊이 칸**(깊이 7, 약 70m) 집합을 플레이어 둘레 약 450m 만 스트리밍, 노드 = (시드, 칸 id) 의 순수 함수 (상태 없는 SplitMix64 류 해시를 Core 에 둔다 - `gm.Rng` / `UnityEngine.Random` 금지), 변이 상태(베임 · 매장량 · 재생 마감)는 별도 사전에 `PlayTime` 마감 시각으로, 렌더는 `Graphics.RenderMeshInstanced` (프로토타입당 한 번, 인스턴싱 켠 **에셋 재질** - 이 프로젝트에는 지금 GPU 인스턴싱이 0 이다), 행성이 자전하므로 보이는 인스턴스의 월드 행렬을 프레임마다 다시 계산, **콜라이더를 달지 않고** 해석적 광선 판정 (Hitscan 의 64슬롯 RaycastNonAlloc 와 `CorrectForBigSphere` 때문), 소행성은 광석만 적게 고정 목록(런타임에 자식으로 추가 - `AsteroidAssetTests` 가 프리팹 자식 수를 못 박는다). 도구 슬롯 1 권총 / 2 채집 (`HeldTool`, 메뉴 닫혀 있을 때만), 좌클릭 길게 누르기 = 베기/캐기 (`HudHoldBar` 재사용), 건물 배치 영역의 노드 자동 제거는 `Building.OnEnable` 훅 (D11). 새 시스템은 `TestWorld` 기본 OFF + 실제 씬 ON (D10), 정적 목록은 `ResetStatics`. 검증: 채집 획득량 · 시간, 재생 시간, 스트리밍 이동 시 생성/제거 수와 프레임 시간, 같은 시드 같은 배치.
- **5단계 본부 · 체력 · 부활**: `BuildingKind.Headquarters = 16` (도구 없음, 프리팹 하나, 루트 BoxCollider 하나, 점유 반경 5.7 이하, `CostOf` 0, 전력 20, 전선 3 `wire.hqCapacity`, `DemolishBlockReason` 항상), **건물 체력 이름은 `HitPoints / MaxHitPoints`** (`ShieldGenerator.Health` 와 충돌 방지), 적이 공격하는 대상은 `IHealthTarget`, **`Building` · 플레이어는 `IDamageable` 을 구현하지 않는다** (권총이 `IDamageable` 이면 아무거나 때린다), 운석 충돌 파괴 규칙(`Break`)은 그대로, 수리 R = 잃은 체력 비율 x 설치비 x 0.5 (성분마다 올림, 설치비만), 본부 파괴 -> `EndGame(이유)` 게임오버 (행성 생명력 0 게임오버 유지, 문구가 이유별), 플레이어 체력 · 사망 · 5초 뒤 본부에서 부활(본부 점유 밖으로 접선 방향 +3m) · 자원 20% 손실, 죽은 플래그는 `GameManager.PlayerControlActive` 에, HUD Vitals 패널(좌하단 330x96, x24 y84)과 조준 패널 제목 줄 체력, 게임 시작에 본부를 **실제 건설 API 로** 스폰 지점에 짓고 포탑 2 + 1단 추출기 2 + 전선을 지을 수 있는 시작 자원(나무 · 광석)을 정해 **API 로 가능함을 시험으로 증명**. 낙하 구역 중심 = 본부. 메테오가 본부를 맞힐 확률 메모는 지도 C1 TL;DR 16.
- **6단계 구면 길찾기 (가장 큰 기술 위험)**: 첫 커밋에서 `Hitscan.CorrectForBigSphere` 와 `PlayerCameraRig.ClampToWorld` 를 "천체 자신의 충돌 구" 로만 좁힌다 (D8; 적 콜라이더를 천체 자식으로 둘 수 있게). 순수 수학 코어 `Core/SurfaceNav` (EditMode 시험): 접선 방향, 대원 전진(`up` 을 `cross(up, heading)` 둘레로 회전), 접평면 원 장애물 조향, 끼임 감지 + 작은 접평면 격자 A*, 비행(일정 고도, 지상 장애물 무시). 장애물 = 건물 점유 원 + 나무/광석(**결정적 칸 데이터를 필요할 때 만들어 쓰는 캐시** - 렌더용 링과 독립이어야 먼 곳의 적도 나무를 본다). 검증: 무작위 100곳 -> 본부 도달률 · 평균 시간 · 끼임(10초 이상 정지) 비율, 건물 관통 0, 적 100마리 동시 이동 프레임 시간.
- **7단계 적과 침공**: `ICombatTarget : ITargetCandidate, IDamageable` (적 · 둥지 · 침공 우주선 · 운석), 적의 `SecondsToImpact = +무한대` 로 두면 기존 `EarliestImpact` 가 "운석 우선" 그대로이고 `Nearest` 가 "가장 가까운 것" - **`TurretTargetMode.EnemyFirst = 2` 하나만 추가**, 순환 `Nearest -> EnemyFirst -> EarliestImpact`, 레이저 · 미사일 발사대도 인스턴스별 모드(`defaultTargetMode` 필드 그룹 끝에 추가; 지금은 가장 가까운 것 고정), 핵은 운석과 하강 중 침공 우주선만(D17), `Turret.Target` 등 Meteor 형식은 유지(바꾸면 시험 9줄 깨짐 + CS0252 경고), 레이더 사전 탐지(고도 규칙은 행성 중심이라 소행성 습격은 천체 로컬 변형 필요) + 우측 위 HUD 첫 줄에 경보(3번째 줄 금지), 침공 우주선은 `Spaceship` 재사용 금지 - 새 운동학 `InvasionShip`(하강 -> 착륙 -> 병력 하차 -> 이륙), 토착 생물은 행성 둥지에서만(시작 지점에서 최소 거리, 시간에 따라 증가), 처음 15분 토착만, 그 뒤 일정 간격 확률로 침공(착륙 천체 = 건물이 있는 천체, 건물 수 가중, 소행성 전진기지 포함), 드롭 = `Debris.Spawn` 광석(근처 파편과 병합 D16), 권총은 `IDamageable` + 콜라이더로 자동 피해, FX 는 `Fx` 재사용, 설정 그룹은 자기 파일(D15), 마이그레이션 25~29.
- **8단계 전체 흐름 검증**: 기본 시작 상태에서 정해진 자동 행동(채집 -> 포탑 · 추출기 건설 -> 방어)을 **실제 API 로** 30분 시뮬레이션(배속 구동기 사용 가능), 시간대별 적 수 · 침공 횟수 · 본부/건물 피해 · 플레이어 사망 수 · 자원 흐름 표, 적 100 + 건물 50 + 나무 스트리밍 프레임 시간 · GC (`Phase3PerformancePlayTests` / `PerfWorld` / `FinalPerformancePlayTests` 방식: Stopwatch, ProfilerRecorder, 전후 AB/BA), 스크린샷(숲과 광석이 있는 지표, 채집 장면, 둥지와 토착 생물, 침공 우주선 착륙, 방어시설이 적을 공격하는 장면, 착탄 HUD, 시간 배속 HUD).

## 5. 실행 방법과 함정

- 실행: `powershell -NoProfile -File Tools\unity-run.ps1 -Mode compile|build|edit|play -Tag <이름> [-Filter <시험 필터>] [-ShotDir <폴더>]` 후 `powershell -NoProfile -File Tools\unity-report.ps1 -Tag <이름> [-Errors] [-Metrics]`. 로그/XML 은 `TestResults\<Tag>_<mode>.log` / `_results.xml`. 한 번에 Unity 는 하나. 전체 한 번이 대략 컴파일 1.5분 + EditMode 1.5분 + PlayMode 8분 (그래픽 켠 PlayMode, `-NoGraphics` 는 스크린샷/화면 시험을 못 돌린다).
- **config 나 프리팹을 바꾼 뒤에는 `-Mode build` 를 먼저** (PlayMode `TestWorld.Create` 는 저장된 `Assets/Settings/GameConfig.asset` 을 읽고, 에셋은 build 만 다시 쓴다). build 는 프리팹 · `Game.unity` 를 다시 직렬화해 노이즈 diff 가 나온다 -> 의도한 변경이 아니면 `git checkout -- Assets/Prefabs Assets/Scenes/Game.unity`. `GameConfig.asset` 은 의도한 줄만 바뀌었는지 확인. 시험 실행기가 죽으면 `Assets/InitTestScene*.unity` 가 남는다 - 커밋하지 말고 지운다.
- 커밋 전에 `-Mode compile` 로 `.meta` 가 만들어졌는지 확인하고 새 파일의 `.meta` 도 함께 담는다.
- Windows PowerShell 5.1: `&&` 없음, `.ps1` 파일에 한글 리터럴 금지(BOM 없는 UTF-8 오독). Git Bash heredoc 에 한글/역슬래시를 넣으면 깨지니 스크립트 파일은 파일 쓰기 도구로 만든다.
- 샌드박스 안 Unity 는 라이선스 IPC 접근 실패로 시작하지 못한 적이 있다 (3차) - 승인된 실행 환경에서 돌린다.
- 컴파일 오류가 나면 `unity-run.ps1` 이 10분쯤 멈춰 있을 수 있다. `WaitForEndOfFrame` 은 배치 PlayMode 를 멈추게 한다. 런타임 코드의 `Debug.LogError` 는 PlayMode 시험을 실패시킨다 (런타임은 `LogWarning` 만 쓰고, 구동기의 예외 격리가 쓰는 `LogException` 은 일부러 시험 실패로 잡힌다).
- 새 `TestWorld.Create` / `GameManager.CreateForTests` 옵션은 **끝에 선택 인수로, 기본 OFF** (호출 215곳). 새 정적 목록은 `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)] ResetStatics` + `TestWorld.ResetStatics/Dispose` 한 줄. HUD 문자열은 정수 키가 바뀔 때만 만들고 정상 상태 프레임 할당 0 (`HudAllocationPlayTests` 규약). YAML 정규식 시험이 그룹 안 키 **순서**를 못 박으므로 새 필드는 그룹 끝에 추가하고 정규식 시험도 같은 단계에 고친다.
- 그 밖의 전체 함정 목록: SYNTHESIS 2.2 (H1~H12), 지도 F 의 TL;DR, `Docs/DevNotes.md` 6장.

## 6. 권장 작업 방식 (1단계에서 효과를 본 순서)

1. 단계 시작 전: 해당 단계의 지도 절 + SYNTHESIS 를 읽고 **계약**(공개 API, 설정 필드, 파일 소유)을 먼저 적는다. 2. 여러 단계가 같이 만지는 공유 파일(`GameConfig` · `GameInput` · `GameManager` · 마이그레이션 · `PrefabCatalog` · `TestWorld`)을 먼저 고쳐 컴파일 확인. 3. 나머지 구현과 시험 수정은 파일 소유를 나눠 병렬로(가능하면) 진행. 4. 컴파일 -> build -> edit -> play 전체. 5. **커밋 전 독립 검토**: 변경분을 구현자와 다른 눈(다른 에이전트/세션)으로 읽고, 발견마다 반박을 시도해 진짜인 것만 고친다. 1단계에서 이 검토가 실제 결함을 잡았다 (빈 비교 시험 - 포탑 0 == 0, 구동기 예외 격리 부재, 환불 비율 상한 없음, 프레임 시간 흔들림 때문에 스텝 수가 두 배로 튀는 허용오차). 6. 문서(`Phase5Log.md` + 필요하면 `DevNotes.md`) -> 커밋.

## 7. 최종 보고서와 사용자 체크리스트 (명세 원문 기준)

- `Docs/Phase5Report.md` 에도 저장: 요약 / 단계별 결과 / 검증 수치 / **비용 재분배표** / 정한 방식(임시 수치 목록) / 막힘 / 사람이 판단할 것 / **필요한 새 모델 목록**(이름 · 크기 · 움직이는 부품 · 소켓 제안, 추출기 3종 x 3레벨 포함) / 스크린샷 경로 / 커밋 목록.
- 마지막에 사람만 판단할 수 있는 것만 체크리스트로: 착탄 HUD 가 이해하기 쉬운지 · 시간 배속 조작 / 철거 조작 · 추출기 3종 출력 · 비용 균형 / 채집 손맛(속도 · 획득량) · 숲 · 광석 분포 / 토착 생물 · 침공의 빈도와 난이도 · 침공 경보와 착륙 장면 / 방어시설 우선순위 전환이 쓸 만한지 / 본부 · 부활 규칙, 전체적으로 재미 방향이 맞는지 / 그 밖의 버그 · 이상 동작.
