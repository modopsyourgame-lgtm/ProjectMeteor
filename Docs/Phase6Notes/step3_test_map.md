# 6차 3단계 인벤토리 전환 — 기존 시험 지도

상태: **미구현 후속 단계의 읽기 전용 조사**. 6차2단계 freeze/게이트 중 현재 소스와 원문을 rg로 읽었다. 제품/시험 소스·메타는 수정하지 않았고 Unity는 실행하지 않았다. 이 문서만 새로 작성한다. 실행 성공이나 Stage3 API 확정을 의미하지 않는다.

최신 설계 입력은 `GameConfig.inventory` 안의 Serializable `ItemDefinition[]`(id/name/Sprite/maxStack/useKind)이며, 별도 ItemCatalog SO나 stack 수치 복제는 만들지 않는다. 앞선 `step3_readonly_plan.md`의 별도 SO 제안은 이 최신 결정으로 대체된다. 원문의 데이터 아이템/임시 아이콘/stack500 요구와 충돌하지 않는다. 기본 storage30+hotbar9이며, 실제 Game 세계와 용량 시험은 이 크기를 엄격히 유지한다. 큰 옛 fixture만 명시적으로 시험 storage 용량을 확장한다.

## 1. 조사 범위와 공통 보존 원칙

현재 rg에서 `Fund/SetFunds/Drain/LeaveShort`는 PlayMode의 **43파일·162일치 줄**에 나타난다(정의/주석 포함 텍스트 조사 수이며 실행 시험 수가 아니다). `new Wallet(...)`는 세 시험 파일에 있다. Wallet helper를 고쳤다는 이유만으로 직접 Add/독립 Wallet/아이템 선택/파편 상태 경계가 자동 전환되지는 않는다.

- Balance/Wood/Ore/Amount의 권위 원천은 같은 슬롯 저장소다. 별도 정수 잔액을 남기거나 HUD만 슬롯 합계로 바꾸지 않는다.
- 기본30+9/stack500, 정확한 두 성분 결제, 실패 시 전부 불변, 성공 시 최종 Changed1회, F6 paid0/Changed0, 사망 강제20%는 기존 의미를 보존한다.
- 슬롯 이동은 Inventory의 version/UI를 바꾸되 자원 합계가 같으면 Wallet.Changed를 발송하지 않는다. 자동 입력 원장에서 같은 자원을 출금·입금한 것처럼 보이면 안 된다.
- 큰 fixture 금액을500으로 줄이거나 F6로 대신하지 않는다. fixture 증설도 정상500 stack 여러 개를 사용하며 실제 기본 용량 증거로 부르지 않는다.
- Stage3에서는 비용 수치 자체를 바꾸지 않는다. 포탑 비용/시작비 밸런스는 Stage5다. schema assert/표시만32로 갱신할 기존 호출은 이유를 남긴다.

## 2. 독립 Wallet 생성자와 큰 준비금

| 현재 파일/위치 | 의미와 보존할 단정 | 최소 fixture/API 전환 |
| --- | --- | --- |
| EditMode/ResourceCostTests.cs의 WalletPairTests | 초기(10,20), (100,150), (150,250), 부족 대조(99,1000)/(1000,499)/(1000,199)/(2,1000). 합계는 충분해도 한 성분 부족이면 Balance/Changed 불변, exact pair는 최종Changed1, Add 광석/나무 분리·zero/negative 예외 | 독립 Wallet도 실제 InventoryState backing을 사용한다. 1000은 정상500 stack2개이지 한 stack1000이 아니다. 이 초기값들은 기본 슬롯 수에 들어가므로 큰 용량 우회가 필요하지 않다. ctor negative 거절은 초기 슬롯을 부분 변경하기 전에 처리한다. |
| EditMode/Phase6DevToolsEditTests.cs | provider ON/OFF, paid0/실제 paid, income 정상, 음수 거절, TrySpendNormally 강제 결제 | 동일 fixture 값/이벤트 수 유지. provider가 inventory 부족을 우회해도 실제 슬롯·버전·Wallet 알림을 변조하지 않는다. F6는 획득 용량까지 우회하지 않는다. |
| PlayMode/Phase6DevToolsPlayTests.cs의 두 faultWallet ctor | Check 뒤 callback으로 연결 중복/길이 변경을 만들어 paid/free 실패 rollback 검증. 현재 Gm.Wallet만 reflection 교체 | facade 전환 후 **Gm.Wallet과 Gm.Inventory가 같은 backing**을 보게 구성해야 한다. 지갑만 바꾸고 원래 GM.Inventory를 남기는 fixture 이원화는 피한다. callback2회/Balance 원복/normal Changed2 vs free0/가짜 환불 mint0 단정은 유지한다. |
| PlayMode/TestWorld.cs | Fund=추가, SetFunds=정확 잔고, Drain=전량 제거, LeaveShort=정확히 한 성분 부족 | 시험 helper에서만 충분한 storage를 명시 준비하고 정상500 stack으로 전량 삽입한다. 반환값/최종Balance 확인 없이 실패를 무시하지 않는다. Drain은 F6와 무관한 실제 강제 차감 경로를 써야 한다. |

기존 `Wallet(ResourceCost)` 호환 ctor를 유지한다면 standalone 시험용 backing 생성과 실제 GameManager의 엄격한30+9 초기화를 구분한다. 실제 세계는 먼저 cfg 기준 Inventory를 만들고 Wallet을 그 저장소에 묶는 경로여야 한다. 사용자 시작 자금이 기본 용량을 넘는 경우까지 ctor가 몰래 기본 가방을 늘리는 동작은 피한다. 최종 constructor/fixture helper 서명은 Stage3 계약에서 확정한다.

기본 도구2개를 유지하고 hotbar에도 자원을 넣을 수 있다면 자원 칸은 최대37이다. `ceil(W/500)+ceil(O/500)<=37`가 필요하며 합계18500 이하만으로 충분하지 않다. 실제5분 가격/10분 채집/30분 흐름 시험은 이 제약을 우회하지 않는다.

| 현재 큰 fixture 그룹 | 파일/예 | 최소 준비 변경 |
| --- | --- | --- |
| 10000/10000 | BuildingHealthPlayTests, ResourceTransactionsPlayTests, HudHealthPlayTests, HudTargetCachePlayTests | 새 storage에 각20stack 이상이 실제 들어가도록 명시 fixture 증설. exact pair 지출/환불·HP·문자열 단정 유지. |
| 50000/50000 | EnergyPlayTests, ExtractorTierPlayTests, PylonPowerPlayTests, SurfaceMoverPlayTests, SurfaceNavTracePlayTests, PlanetSurfacePlayTests | geometry/nav/전력 fixture의 자금 목적만 보존. F6나 별도 은행으로 바꾸지 않는다. 기본 용량 시험과 분리한다. |
| 500000/500000 | FootprintPlayTests 여러 메서드 | 모든 쌍/업그레이드 점유 경계 단정·표본 수 유지. 큰 storage를 HUD 슬롯으로 매 refresh 전부 생성하지 않는다. |
| 999999/999999 | HudAllocationPlayTests | 여섯 자리 두 성분 표시와 warm0GC 기준 유지. 단순히 금액을 줄여 UI 폭/할당을 통과시키지 않는다. |

그 밖의 helper 사용43파일 전체: ArtPrefabPlayTests, AsteroidFacilitiesPlayTests, BuildingHealthPlayTests, AsteroidBuildRulesPlayTests, BuildPlayTests, CelestialBodyPlayTests, DefenseBuildPlayTests, DemolishPlayTests, ExtractorTierPlayTests, EnergyPlayTests, FootprintPlayTests, HeadquartersPlayTests, GameSceneDecor, HudAllocationPlayTests, HudHealthPlayTests, HudShipPanelPlayTests, HudStatusPlayTests, HudTargetCachePlayTests, LaunchPadBuildPlayTests, NukeEffectsPlayTests, NukeEffectsVisualPlayTests, NukeInteractionPlayTests, NukeWeaponPlayTests, Phase6DevToolsPlayTests, PlanetSurfacePlayTests, PlayerHealthPlayTests, PowerCachePlayTests, PylonBuildPlayTests, PylonPowerPlayTests, RadarBuildPlayTests, ResourceFieldPlayTests, ResourceTransactionsPlayTests, ShipyardPlayTests, SpaceshipPlayTests, SpaceshipScenarioPlayTests, SurfaceMoverPlayTests, SurfaceNavTracePlayTests, TestWorld, TransmissionBuildPlayTests, TurretTargetingPlayTests, VisualSmokePlayTests, WireServicePlayTests, WireToolPlayTests。소유 배정은 이 문서가 아니라 Stage3 계약에서 한다.

## 3. Fund/SetFunds 밖의 직접 Wallet.Add

| 파일 | 현재 의도/보존할 단정 | 최소 전환 |
| --- | --- | --- |
| DefenseBuildPlayTests, ExtractorTierPlayTests, LaunchPadBuildPlayTests | LeaveShort 뒤 missing pair만 추가해 정확히 부족 경계를 넘김 | 같은 backing에 정확한 missing만 전량 삽입. 임의 큰 자금/자동 부분 삽입으로 바꾸지 않는다. |
| HudShipPanelPlayTests의 HudShipTestUtil.BuildShip 및 부족 경계 | 부족하면 ship cost만 준비, 실제 UseShipyard 결제/현재 cost split UI | 공용 helper의 준비금은 fixture 삽입임을 명시하고 필요한 용량만 확보. 정상 비용/이벤트/선박 실물 단정 유지. |
| HudAllocationPlayTests | ship/pylon 비용을 더해 affordable 상태로 바꾸고 다른 ore 부족은 남기는 캐시키 대조 | 실제 슬롯 합계로 같은 성분 상태를 만든다. 버전만 강제 증가시키거나 F6로 가능 상태를 만들지 않는다. |
| HudStatusPlayTests | Mk1/T2/T3 비용 추가·차액으로 건설 상태 문구를 바꿈 | 정상500 stack과 실제 pair 추가. 독립 golden·자원 부족/가능 문구·같은 총점 다른 split 캐시 유지. |
| Phase3PerformancePlayTests | 조종 fixture에서 실제 ship 건조비가 모자라면 한 번 추가 | 측정 전 준비에만 넣고 capacity 증설도 측정 밖. 동일 배우/건물/선박 부하·GC 표본 수와 시간 기준 유지. |
| DefenseScenarioPlayTests | 무지급 시도 뒤 spent 복원과 명시 grant를 넣어 두 시나리오 비교 | 원래 무지급 실패/준비금 비교라는 구분을 유지. 추가가 default 경제 통과 증거로 둔갑하지 않게 한다. |
| ResourceCostTests, Phase6DevToolsEditTests | 실제 income/wood refund/zero/invalid 입력의 순수 Wallet 계약 | 이 호출은 시험 준비가 아니라 본문 검증이다. helper로 통째로 바꾸지 않고 실제 facade 추가와 Changed 의미를 검사한다. |
| TestWorld.Fund | 나머지 공용 준비 통로 | 생산 획득의 full 거절 정책과 fixture 전량 준비를 구분한다. 생산 void Add가 조용히 잘라 넣는 동작은 금지한다. |

UI/성분 경계의 작은 직접 Add는 대부분 기본 용량 안에 들어가지만, 앞서 큰 fixture 준비금을 가진 상태에서는 여유가 없을 수 있다. 이때 준비 helper가 필요한 여유를 명시 확보하도록 하고, 정상 획득 API가 자동 용량을 키우게 하지 않는다.

## 4. SelectTool·숫자1/2·핫바 권위 전환

| 현재 파일/경로 | 유지해야 할 행동 | 최소 fixture 변경/새 위험 |
| --- | --- | --- |
| GatheringPlayTests의 공용 GatherTestRig | disabled Gather의 OnDisable wait를 Step0 release로 해제하고 실제 노드·ray를 고정, Gather 선택 후 StartHold0 | `SelectTool(Gather)`가 별도 Tool 필드만 바꾸면 다음 Update의 슬롯 선택과 충돌한다. compatibility adapter가 실제 해당 도구가 있는 슬롯을 선택하도록 하거나 rig가 새 선택 API를 사용한다. 도구를 만들어 넣거나 강제로 현재 Tool만 덮어쓰지 않는다. |
| GatheringPlayTests.DigitsSwitchToolsOnlyWithTheMenuClosed... | 같은 프레임2 선택이 권총을 먼저 쏘지 않음, B 열린1은 추출기 선택이며 Gather 유지, B 닫힌1은 실제 권총 | 새 hotbar 입력을 Pistol.Update 전에 처리. B 열린 동안1~17/휠은 기존 건설 도구가 단독 소비. hotbar가 동시에 바뀌지 않아야 한다. |
| GatheringPlayTests 직접 Fire 대조/CombatPlayTests/Phase6PistolRangePlayTests | 공개 Pistol.Fire(ray)는 기존 피해 시험용 직접 seam이며 선택과 독립 | 실제 Update 사격 허용은 선택 아이템 useKind로 제한하되 직접 Fire의 테스트 계약은 유지한다. 빈칸/자원 선택을 enum0 Pistol로 떨어뜨리지 않는다. |
| HudGatherTests | 메뉴 밖 도구 힌트/글자 공간, 메뉴 안 숫자2가 권총→Gather로 새지 않음, holdbar와 철거 표시 배타 | 실제 선택을 반영하는 adapter/입력 경로 사용. 새 핫바 문구가 생기면 독립 golden만 새 규칙에 맞추고 기존 width/height·hold/취소 단정 유지. |
| PlayerHealthPlayTests의 death/tool/input cases | 사망 시 두 도구·몸/capsule 숨김, 이동/건설/수리/철거/사격 차단, 부활까지 camera 유지 | 기존 CancelForDeath는 Tool=Pistol로 설정한다. 슬롯 권위 후 선택을 기본1로 돌릴지 유지할지 명시해야 한다. 기본 fixture에서는 기존 Pistol 단정을 보존할 수 있지만, 도구를 다른 칸으로 옮긴 뒤 사망 때 가짜 권총을 만들면 안 된다. 숨김/입력 중지 단정을 지우지 않는다. |
| Phase6DevToolsPlayTests의 실제 Update Gather x1/8/64 | 256/32/4 실제 프레임, 정확1게임초/10O1회, pause·first-arm·one-pulse 보존 | GatherTestRig 선택 adapter만 전환. 인벤토리/핫바 Update가 disabled Gathering의 직접 Step fixture와 이원화되지 않게 한다. 시간·yield 기준은 변경하지 않는다. |
| Phase5GameFlowPlayTests | 실제 숫자2 채집, B 안1/2/3/... 건설·전선, F5/F6 lock, 무지급·실제 장부·1800초 | 기본 hotbar1권총/2채집을 실제 데이터로 확인하고 schema31→32 표시/단정 갱신. 기존 비용·채집량·시간·정확도·원장은 유지한다. 슬롯 이동은 Wallet.Changed를 불필요하게 만들지 않아야 한다. |
| Phase5IndependentShowcasePlayTests | 실제2 입력, 채집 중/완료 PNG,20W1회/나무 고갈/도구·holdbar·ETA/x4 양성 | 실제 슬롯2 도구 선택으로 이어져야 한다. 새 핫바로 도구/나무/HUD ROI가 가려지면 실제 레이아웃을 고친다. 기존 픽셀 문턱을 낮추지 않는다. |

BuildController.SelectTool(BuildTool.*)는 Gather의 SelectTool과 다른 API다. AsteroidSystems/Build/CelestialBody/DefenseRange/HudAllocation/HudStatus/HudShipPanel/PylonPower/TransmissionPairing/TurretTargeting/VisualSmoke/WireTool 등에 광범위하지만 이름만 보고 핫바 선택으로 바꾸면 안 된다. B 메뉴 입력/차폐/취소·전선 상태 시험은 그대로다. 새 직접 슬롯 선택 시험은 Pistol/Gather 도구를 가방으로 옮기기, 빈칸/자원 선택, 선택 stack이 결제로 사라짐, 동일선택 중 슬롯 교환을 별도 검증한다.

## 5. HUD 고정 패널·EventSystem·Modal·I/GameOver

| 파일 | 보존할 단정 | 추가 fixture/새 경계 |
| --- | --- | --- |
| EditMode/HudLayoutTests | 1280×720/1920×1080/2560×1440/1024×768/2560×1080/3440×1440의 canvas/모든 활성 panel 안쪽·겹침0 | Hotbar를 pure panel 목록에 넣고 새 actual rect와 대조. 기존11개 패널과의 비교를 유지한다. |
| PlayMode/HudLayoutPlayTests | actual CanvasScaler·모든 활성 panel/text bounds·최대 상태/조준/건설/HoldBar·선박 모드 겹침0 | 현재 고정 name 배열은 새 Hotbar를 자동 검사하지 않는다. actual 목록에도 추가하고 I 닫힘/열림/탑승 hotbar 비활성 상태를 나눠 검사한다. 큰 fixture capacity가 기본30칸 화면을 늘리는 증거로 쓰이지 않게 한다. |
| HudInvasionPlayTests, HudHealthPlayTests, HudTimerPlayTests, HudStatusPlayTests | 표적/침공 마커와 패널 분리, HP/HoldBar/Prompt/Toast·두 줄 ETA 유지 | Hotbar와 I창이 기존 HP·중앙안내·마커를 가리지 않는 실제 rect/촬영 대조 필요. 모든 panel을 새 UI 때문에 숨겨 기존 겹침 검사를 통과시키지 않는다. |
| HudAllocationPlayTests, Phase6DevHudInputTests | 잔고 split·상태 캐시·고정 golden·양성 probe 후 warm0GC | 데이터 슬롯 이동의 합계 불변 시 resourceText rewrite/Wallet 이벤트0. selected item/slotVersion 변화는 hotbar만 갱신. 매 frame 전체 아이콘·문자열/수천 fixture칸을 만들지 않는다. |
| SettingsMenuPlayTests | F10은 Time.timeScale0, 실제 slider EventSystem, Esc 닫기, 클릭 재잠금 차단, 원래 시간/커서·preferences 복원 | **I는 시간이 계속**이므로 Settings.Open/Close를 그대로 재사용하면 안 된다. I→close→F10→close→I drag 조합으로 EventSystem.current/owner/module·선택 복원을 확인한다. 다른 화면 소유 EventSystem을 끄거나 중복으로 두지 않는다. |
| CursorLockPlayTests, EditMode/CursorUnlockRuleTests | generic ModalOpen 중 Esc를 GM이 가로채지 않음, 실제 FakeCursor·InputLive/PlayerControlActive | 기존 generic modal seam은 유지하고 새 실제 I 입력 시험을 추가. I에서 슬롯 클릭이 GM.FirePressed cursor 재잠금/권총 발사/설치로 새지 않아야 한다. 닫는 frame의 click도 소비한다. |
| HeadquartersStartupPlayTests, HudHealthPlayTests, PlayerHealthPlayTests | GameOver 이유와 재시작 grace·R 실제 입력, 즉시 combat/input 중지, death/respawn | I/drag가 열린 채 HQ 또는Planet 파괴 시 창·ghost를 닫고 Modal을 정리한다. `Inventory.HandleInput`의 IsOpen return이 GameOver의 R분기를 계속 막지 않게 한다. death/boarding/scene reload 뒤 ghost·EventSystem·커서 상태가 새 세계로 새지 않아야 한다. |
| Phase5CombatShowcase/IndependentShowcase, Phase6GroundStripe | actual renderer/HUD ON/OFF·고정ROI·현재 PNG decode·배우 가시 양성 | 새 하단 핫바/인벤토리 baseline을 실제 Canvas로 포함. 조명/배우/물리 조건을 바꾸거나 원래 초기 캡처를 지우지 않는다. 새 UI용 촬영은 독립 상태로 추가한다. |

현재 GM.Update는 Dev/Sim.BeginFrame와 시간 진행 뒤 Settings.HandleInput을 처리하고 GameOver R을 검사한다. I 입력은 세계 시간 갱신을 건너뛰는 조기 return 앞에 잘못 넣지 않는다. Modal은 player controls를 막는 것이며 세계·재생·자동 탄두 결제를 멈추는 장치가 아니다. I 열린 동안 실제 playTime/낙하/적·자동 결제 진행 양성 대조와 플레이어 이동·마우스/Fire/건설·채집 차단을 함께 시험한다. F10 pause와 I non-pause를 서로 대체하지 않는다.

## 6. Debris.Collected·보상/환불·통계

| 파일/경로 | 기존 단정의 의미 | 인벤토리 전환 후 최소 보존/추가 |
| --- | --- | --- |
| ResourceTransactionsPlayTests.Debris_GrantsOnlyOre... |25O1회, 두번째 Collect0, Wood 불변 | 충분한 가방 상태를 유지해 기존25/0/Balance17W48O를 그대로 검증. 새 Wood 환불 payload를 도입해도 기존 Spawn(position,int)은 ore wrapper다. |
| MeteorPlayTests.PickingUp_Adds... | 줍기 반경 안25만 획득·near.Collected=true/far=false·Stats25·이동 후40/잔고총증가65 | 기존 원본 표본/반경/보상 유지. 새 full fixture에서 Collect0/원본Amount·Collected=false/All 유지·Stats0을 별도로 확인한다. |
| EnemyPlayTests.DeathDropsOreOnce... 및 Nest/Invasion/Combat 드롭 | 죽음 한 번, merge는 실제body/거리·착지, 지급은 Collect 시만·8O1회/재수집0 | Wood/환불 출처와 ore 전리품을 잘못 합치지 않는다. drop 생성/merge 자체는 Wallet/Stats 수입이 아니다. |
| ShipyardPlayTests | 동일E의 우선순위: 건조/탑승/하차가 pickup을 소비, 파편 Collected=false·잔고비용만 | 인벤토리 UI/새 tooltip으로 E 우선순위를 바꾸지 않는다. 원래 default 여유에서25씩 전량 줍기 단정 유지. |
| AsteroidWalk/CelestialBody/Precision/ArtPrefabPlayTests | 실제 천체 낙하/부모·위치·정밀도, 소행성 수집25·Stats25 | 아이템 payload 변경으로 Body를 nearest 다른천체에 재할당하거나 낙하/자전 정확도 기준을 바꾸지 않는다. |
| ResourceFieldPlayTests, GatheringPlayTests | 실제 tree20W/ore10O/마지막잔량·1회 지급/고갈·재생·영구 clear0보상·Stats | 실제 이번 gained가 들어갈 공간을 먼저 검사. full이면 Remaining/regrowAt/availability·obstacleVersion/Wallet/Stats 전부 불변. 마지막ore 잔량이 yield보다 적을 때 실제잔량만 용량 검사한다. |
| PlayerHealthPlayTests, Phase6DevToolsPlayTests | 사망 각성분20% floor1회·F6 켜도 강제 실차감·도구숨김 | 전체 슬롯 합계 기준으로 floor한다. 예:499+1 Wood 두 stack은총500의100손실이며 slot별99+0으로 계산하면 안 된다. 도구 두 개는 손실/복제하지 않는다. |
| Demolish/BuildingHealth/ResourceTransactions/WireService/WireTool | body/upgrade·전선 환불 pair·실제 paid 실패 rollback·power link cost·StatsDestroyed와Demolished 구분 | 기본 여유 fixture는 기존 잔고/문구 그대로. full 환불은 Accepted+Dropped=Requested 성분 보존과 실제body/위치·수집 가능 바닥 아이템을 추가. 전선 refund는Wood이며 RemoveBuilding 반환(선수)을금액으로쓰지않는다. |

현재 Debris.Collect는 Collected/All 제거를 **Wallet.Add보다 먼저** 수행하고, ResourceField.TryGather도 원본 감소 뒤 Add한다. 그대로 두면 full에서 원본을 잃을 수 있다. 정상 수용 가능을 먼저 확인하고 commit해야 한다. 부분 pickup을 택하면 Amount 잔량>0 동안 Collected=false/All유지, 전체를 받은 때만true/제거해야 하며 그 정책은 Stage3 계약에서 확정한다. 원문의 "가득 차면 줍기 불가+안내"는 최소 수입0/원본보존을 요구한다. 부분 여유에서 전량 거절 또는 부분 수집 중 무엇을 쓸지는 원문만으로 단정하지 않는다.

`PlayerInteractor.CollectNearby`는 현재 받은 int 합계를 Stats.ResourcesCollected에 더하고 "광석 +N"으로 표시한다. Wood/환불 바닥을 넣으면 실제 accepted pair·출처를 구분해야 한다. 현재 직접 환불 Wallet.Add는 ResourcesCollected를 올리지 않으므로 환불을 바닥으로 우회한 뒤 다시 주울 때 채집 통계를 새 수입처럼 중복 가산할지 여부를 명시한다. 권장안은 refund origin을 유지하고 순수 채집/전리품 통계와 구분하는 것이다. 기존 ore pickup의25/65와 enemy8 보상은 그대로다.

## 7. 최소 새 독립 fixture 묶음

1. Serializable ItemDefinition의 안정 id/useKind, 이름/Sprite/500 및 도구1, duplicate/missing/invalid 정의 정책, 기본30+9/기본1권총2채집; migration32 missing group만 생성·custom array/아이콘/값·기존group 보존·idempotence.
2. stack499/500/501, merge/swap/empty move/Shift 양방향, 한 마지막빈칸을 Wood/Ore가 동시에 요구하는 원자 추가/결제, hotbar 자원 실제결제/비움, 합계불변슬롯이동의 Wallet.Changed0.
3. full Gather/Collect는 원본·시계·버전·통계 불변+안내, 한 성분/부분stack 여유 양성, 실제Wood/ore 드롭과전선Wood환불 Accepted+Dropped 성분보존·같은body·중복수집0.
4. death의 aggregate floor/F6 강제손실/도구보존, 실제1~9/휠·B우선·빈칸무기없음·탑승 hotbar 비활성·즉시프레임 사격차단.
5. 실제 I/drag/Shift/EventSystem/커서 non-pause, world진행·자동결제 중 sourceVersion변경 취소, 사망/탑승/GameOver/reload ghost/Modal/현재EventSystem 정리.
6. 기존6해상도+21:9 actual Hotbar/30칸 화면/HP·마커·패널 겹침0, 충분한 픽셀 양성/Canvas대조, 실제 변경없는 warm GC 양성probe후0. 큰fixture capacity와 기본 UI 용량 증거를 분리한다.

이 지도는 기존 시험의 삭제·문턱 완화·skip 또는 Stage3 구현 승인이 아니다. 소유/최종 API와 위 미정 정책을 계약에 적은 뒤 기존 기준을 유지하며 전환한다. 현재 확인한 최신 Serializable 정의 설계와 원문 사이의 확정 충돌은 없다.
