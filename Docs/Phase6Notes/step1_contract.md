# 6차1단계 계약

선행:9e7c93e 이후/Unity없음 확인. 사용자 승인 재질6개 diff는_Color동기화·공백뿐이며0e3b138로 별도 커밋, clean확인. 자동직렬화 동기화/공백은 이후에도 내용을 확인해 단계커밋에 포함 가능. 의미변경이 섞이면 중단.

## API·구동

- `gm.Dev:DevToolState`는 세계별 세션상태. Available=기존 DevTools.IsAvailable, FlightEnabled/InfiniteResourcesEnabled 기본false/비직렬화. `TrySetFlight(bool)`, `TrySetInfiniteResources(bool)`, `ToggleInput()`; 출시/설정OFF는 유효상태false. F5는 탑승/사망 때 OFF, 탑승 중 ON불가. `LockForAutomation()`은 영구적으로 F5/F6를 막고 끈다(자동 흐름·부하·밸런스에 사용).
- GameInput/IInputSource/FakeInput: FlightTogglePressed(F5),InfiniteResourcesTogglePressed(F6). GameManager.Update의 BeginFrame 앞에서 Dev.ToggleInput을1회 호출. HUD는 기존 전력망 줄의 상태 상수4개+정수캐시로 표시. 새패널 없음. 우주선조종도배속이므로조종중x1문구제거.
- SimulationLoop: 조종 중 구동/배속키 차단 제거. 기존 시간/천체 스텝 바로 다음에 `Ships.SimulateInput(h,firstStep,mouseSeconds)`→`Player.SimulateInput(h,firstStep)`를 호출. GameState/activeEnabled 검사. RunFrame의 첫하위스텝만first=true/mouseSeconds=실제realDt,나머지false/0. 직접 Step(h)는한프레임h의 입력이다. 기존 max128/1/60·cap/drop 계산 유지.
- Player/Ships Update 첫줄Driving return, 평소엔 같은 공개 입력 메서드 재사용. Player yaw/jump은첫스텝만, held이동은매h. 우주선V/E/X/H edge는한번, throttle/roll은gameh. `Spaceship.Step(dt,input,mouseDt)` 오버로드에서 마우스XY관성/회전은 첫스텝에 실제프레임시간으로 한 번, 롤/추력/중력/착륙은gameh. 기존 Step(dt,input)는동일mouseDt=dt로동작보존. 시간상한이 뒤에서 배속을 자르지 않게 중앙h를 사용.
- `SimulationLoop.FrameGameSeconds`=실제로소비한하위스텝총시간. `DevTools.GameplayDeltaTime(realDt)`는Driving이면그시간,아니면realDt. Gathering.Update/Interactor.StepDemolish에서만이helper사용; 공개Step/StepDemolish의dt는호출자가준게임초다. 마우스/camera blend/FX/UI는실시간. Time.timeScale 사용안함.
- F5: 정상 지표방향/시점 축 기준 자유이동, 중력/충돌해소OFF, 실제colliderOFF. 설정 flightSpeed=40m/s,flightBoostMultiplier=10(GameConfig.devTools). OFF면 지표아래고도0으로복귀·정상중력/충돌/접지회복, 사망/탑승의 collider규칙보존. 마이그레이션30은누락devTools그룹만초기화/새필드직렬화, 사용자값보존.
- Wallet optional결제우회provider를한번바인드. CanAfford/유효cost TrySpend는우회ON시성공/실차감0/Changed없음. `TrySpend(cost,out ResourceCost paid)`는실차감반환, `TrySpendNormally`는사망손실강제실차감. WireService 실패rollback은paid만돌려자원생성방지. 정상완료건물·업그레이드·전선의명목철거환불은기존규칙유지(개발치트라경제검증대상아님). F6는거리/충돌/연결수/레벨/상태제약을면제하지않음.

## 파일 소유

- root: DevToolState/DevTools,GameConfig/Migrations,GameManager,SimulationLoop,Wallet,WireService,PlayerHealth,GatheringController/PlayerInteractor의Update시간만,문서·Unity실행·직렬화검토·커밋.
- runtime: PlayerController.cs,SpaceshipSystem.cs,Spaceship.cs,새 Phase6ActorToolsPlayTests.cs/meta. 중앙호출API/마우스분리/비행·충돌회복·선박배속/각도시험. 다른파일수정금지.
- UI: GameInput.cs,TestWorld.cs의FakeInput멤버만,HudView/HudText,새 Phase6DevHudInputTests.cs/meta 및관련키/HUD기존시험. 실제F5/F6키/표시/GC캐시/조종x1기대갱신.
- tests: 새 Phase6DevToolsPlayTests/EditTests와메타,기존TimeMultiplierPlayTests/GatheringPlayTests/Phase5GameFlowPlayTests/Phase5CombatPerfPlayTests. 비용/자동LOCK/시간/마이그레이션·releaseguard 계약검증,옛실시간/조종OFF기대만변경하고정확도·음성대조·실제장부유지。

## 검증

1/8/64 실제루프 플레이어거리·점프·비행상하/Shift10倍·건물noclip/복귀, 우주선추력+마우스방향불변/roll별도, 실제채집·철거완료시간. F6모든비용경로/정상복귀/음수/죽음20%/기하제약·자동LOCK/미결제실패환불0. 세션누출0/HUD문구·0GC. 컴파일→build→전체Edit→전체Play→독립검토→문서→SUL커밋,두보정한도。release는#가드와기존비개발컴파일검사방법을사용하고실행범위를기록한다。
