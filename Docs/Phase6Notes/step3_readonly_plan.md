# 6차 3단계 인벤토리 — 선행 읽기 전용 설계안

상태: **미구현·미검증인 후속 단계 제안**. 6차 1단계 R1 게이트 중 기존 코드를 조사해 작성했다. 2단계 커밋 전에는 이 문서를 근거로 제품/시험 구현을 시작하지 않는다. 최종 공개 API·소유·세부 정책은 3단계 계약에서 확정한다. Unity는 실행하지 않았다.

## 1. 현재 연결과 바꾸어야 하는 경계

| 현재 파일/통로 | 확인한 동작 | 인벤토리 단계의 영향 |
| --- | --- | --- |
| Runtime/Game/Wallet.cs | Wood/Ore 정수와 pair 결제, Changed, F6 provider, 실제 paid 반환, TrySpendNormally | 외부 facade는 유지하되 합계의 실제 원천을 슬롯으로 교체한다. 별도 정수 잔액을 권위 데이터로 남기지 않는다. |
| Runtime/Game/GameManager.cs | 시작 pair로 Wallet 생성, PowerNetwork의 Action<int> 환불을 Wallet.Add로 지급 | Inventory 생성/기본 도구/시작 자원 순서와 위치가 있는 환불 sink가 필요하다. |
| Runtime/Buildings/BuildingService.cs | 설치/업그레이드/수리 Wallet 결제; 철거 본체 Add; 전선 환불은 철거 전후 Wallet.Wood 차이로 계산 | 결제 facade는 재사용 가능. 가방 밖으로 간 환불은 잔액 차이에 안 잡히므로 전선 환불 메시지를 바꾸어야 한다. |
| Runtime/Buildings/WireService.cs | 합산 사전 검사, 기둥/전선 결제, 실패 시 실제 paid만 Add로 롤백 | 두 성분 원자성/실제 paid/F6 실패 롤백 0을 유지한다. |
| Runtime/Buildings/PowerNetwork.cs | Links에 지불 Cost가 있고 Disconnect/RemoveBuilding이 Action<int> 호출 | 공간 부족 환불의 body/point를 전달해야 한다. RemoveBuilding 반환값은 **전선 수**이며 환불액이 아니다. |
| Runtime/Resources/ResourceField.cs:TryGather | 노드 생성/매장량 차감/재생 마감/장애물 버전을 먼저 바꾸고 Wallet.Add | 지급 공간 검사 전 원본을 소모하면 안 된다. 성공한 채집만 상태/통계 변경한다. |
| Runtime/Meteors/Debris.cs:Collect | Collected=true와 All.Remove를 먼저 하고 광석 Add, Destroy | 공간 없는 줍기는 원본을 남겨야 한다. 현재 Amount는 광석 전용이다. |
| Enemy/Nest/InvasionShip/Meteor | 기존 Debris.Spawn/SpawnMerged로 광석 드롭 | 기존 낙하/천체 추적/합치기/보상량을 보존하며 수용 능력 있는 수집으로 연결한다. |
| Runtime/Player/PlayerInteractor.cs | 근처 모든 파편 Collect 후 합계를 Stats.ResourcesCollected에 더함 | 실제 받은 수량만 세며, 나무/광석 문구와 환불 출처를 구분할 수 있어야 한다. |
| Runtime/Player/PlayerHealth.cs | 두 성분 20% floor를 TrySpendNormally로 강제 차감 | 30칸+핫바 전체 합계를 기준으로 같은 비율/반올림/F6 예외를 유지한다. |
| GatheringController/PistolWeapon | 숫자1/2가 HeldTool, 권총은 Gather 외 모두 발사 가능 | 선택 아이템이 도구가 아니면 둘 다 사용 불가인 상태가 필요하다. |
| BuildController.Update | B 메뉴가 열릴 때 1~17/휠을 소비 | 핫바는 메뉴가 닫혔을 때 1~9/휠만 소비한다. 0/-/기호 건설 키는 유지한다. |

모든 실제 수량 변경은 같은 InventoryState를 통과한다. UI가 별도 아이템 수량을 보관하거나 Wallet 숫자를 슬롯과 주기적으로 동기화하는 구조는 피한다.

## 2. 가장 작은 데이터/공개 facade 제안

- `ItemId`는 영구 식별자다. 첫 항목은 Empty, Pistol, GatherTool, Wood, Ore만 필요하다. enum/정수의 기존 값은 이후 바꾸지 않는다.
- `ItemCatalog : ScriptableObject` 하나에 직렬화 가능한 정의 배열(id, 표시 이름, 임시 Sprite, maxStack, 사용 종류)을 둔다. 개별 아이템마다 별도 MonoBehaviour/registry를 만들지 않는다. 현재 PrefabCatalog는 월드 프리팹 참조 역할을 유지하고 ItemCatalog 참조만 추가하는 안이 작다.
- 도구 stack은 1, 나무/광석 stack은 사용자 명세의 500이다. stack 최대치는 아이템 정의가 권위 데이터여야 한다. GameConfig에 같은 값을 중복 저장해 두 값이 어긋나게 하지 않는다. 새 일반 수치 규칙과의 배치는 최종 계약에서 명시한다.
- `ItemStack { ItemId Id; int Count; }`, `InventoryArea { Storage, Hotbar }`, `SlotRef { Area; Index; }`처럼 값 타입으로 주소와 내용을 분리한다. 비어 있는 슬롯은 Empty/0 하나로 정규화한다.
- `InventoryState`는 순수 C# 저장소이며 Storage 배열 30칸과 Hotbar 배열 9칸을 가진다. 슬롯 수 기본값은 GameConfig.inventory에 둔다. GameManager 한 판에 하나만 소유하고, 사망 시 같은 저장소를 유지한다.
- 필요한 최소 연산 후보는 `GetSlot`, `Count(ItemId)`, `CanAdd/TryAdd`, `CanTake/TryTake`, `TryMoveOrMergeOrSwap`, `TryQuickMove`, `Version/Changed`다. 결제/획득/이동은 재사용 작업 공간으로 검사 후 한 번 commit한다.
- `gm.Inventory`와 기존 `gm.Wallet`을 함께 노출한다. Wallet은 InventoryState의 Wood/Ore 합계와 결제 연산을 제공하는 facade다. 기존 Balance/Wood/Ore/Amount/CanAfford/TrySpend/TrySpendNormally/Changed/실제 paid API는 유지하는 것이 변경 범위가 작다.
- 슬롯 이동은 Inventory.Version/UI를 바꾸지만 자원 합계가 같으면 Wallet.Changed를 불필요하게 발송하지 않는다. 두 성분 결제는 최종 합계 한 번만 알린다. F6 성공은 실차감0/Changed0을 유지한다.
- 기존 void `Wallet.Add`를 조용히 잘라 넣지 않는다. 공간을 요구하는 정상 획득은 bool TryAdd로 옮기고, 공간 부족을 허용하는 환불은 별도 delivery를 쓴다. 남은 Add는 초기화/명시 fixture 등 전량 삽입을 보장하는 통로로 한정하고 실패를 드러낸다.

## 3. 30+9칸과 입력 의미

- 두 배열은 **실제 아이템 슬롯**이다. 기본 핫바 1번 권총/2번 채집 도구, 나머지 빈칸이며 인벤토리는 30칸이다. 핫바에도 자원을 옮길 수 있고 그 수량 역시 결제/손실 합계에 포함된다. 기본 도구 2칸을 포함한 전체 39칸이며, 가상의 자원 은행은 만들지 않는다.
- 기본 선택은 핫바 1번이다. 빈칸/자원 선택은 도구 없음이다. 도구를 가방으로 옮기거나 선택 슬롯의 내용이 자동 결제로 사라져도 현재 선택을 즉시 다시 평가한다.
- 기존 HeldTool의 Pistol=0/Gather=1 번호를 보존하고 None 상태를 추가하거나, `SelectedUse`를 별도로 제공한다. PistolWeapon/GatheringController/아바타 표시가 같은 선택 결과를 읽어 빈칸에서 권총이 발사되지 않게 한다.
- B 메뉴가 닫혔을 때만 숫자1~9/휠이 핫바 선택이다. B 메뉴가 열리면 기존 17도구 선택/휠을 그대로 쓴다. I 화면에서는 슬롯 포인터 입력을 우선하고 월드 사격/채집/철거/건설/시점 회전은 막는다. 우주선 조종 중 핫바 선택은 비활성이다.
- 일반 획득은 Storage 기존 stack → Storage 빈칸 → Hotbar 기존 stack → Hotbar 빈칸처럼 고정 순서를 제안한다. 결제 순서도 고정해 재현 가능하게 한다. UI의 선택 위치 때문에 결제 가능 합계가 달라져서는 안 된다.
- 드래그: 빈칸은 이동, 같은 아이템은 maxStack까지 병합 후 원래 칸에 나머지, 다른 아이템은 두 stack 교환을 제안한다. 우클릭 반으로 나누기/한 개 이동은 명세 밖이다.
- Shift클릭은 반대 배열에만 자동 병합/이동한다. 가장 단순한 정책은 원래 stack 전량이 들어갈 때만 commit하는 것이다. 부족하면 아무 변화도 없고 안내한다. 부분 quick move를 택한다면 계약과 시험에서 별도로 확정한다.
- 드래그 시작 때 데이터를 꺼내지 않고 ghost만 만든다. drop 때 주소/아이템/수량 또는 버전을 재검사한 뒤 실제 이동한다. 화면 밖 drop, Esc/I 닫기, 사망/탑승/GameOver, 도중 결제/손실로 source 변경은 ghost 취소이며 아이템이 사라지거나 복제되지 않는다. 월드에 임의로 아이템 버리기는 범위 밖이다.

## 4. 원자 결제·획득·공간 부족 환불

### 결제/손실

1. Storage+Hotbar 전체에서 Wood/Ore 수량을 읽는다.
2. 두 성분이 모두 충분한지 먼저 확인한다. 한 성분 부족이면 슬롯/버전/알림/HP/레벨/탄두 상태 전부 불변이다.
3. 확정된 계획대로 두 아이템을 빼고 빈 stack을 정규화해 한 번 commit한다.
4. F6는 유효 비용의 결제 검사/차감만 우회한다. 용량/획득/사망 손실/기하·상태 제한은 우회하지 않는다.
5. 사망 손실은 현재 전체 합계의 각20% floor이며 도구는 잃지 않는다. 슬롯별 floor가 아니다. 예: Wood 499+1은 총500의20%=100을 잃는다.

### 채집/줍기

- Wood와 Ore를 따로 CanAdd 검사해 같은 마지막 빈칸을 두 번 예약하지 않는다. pair 추가는 하나의 가상 슬롯 배치 계획에서 두 성분을 모두 검사한다.
- ResourceField는 실제 이번 pulse의 gained(마지막 광석 잔량 포함)을 먼저 계산하고 **전량이 들어갈 때만** 노드 매장량/마감/장애물 버전/지갑/Stats를 commit하는 안을 권장한다. 부족하면 node 상태/통계/지갑을 모두 그대로 두고 채집 controller가 안내한다.
- 현재 bool TryGather는 실패 사유가 없다. 기존 overload를 보존하고 `out GatherFailure` 같은 작은 추가 overload나 용량 검사 seam을 둬, 가방 부족을 고갈로 취급하거나 재생을 기다리게 하지 않도록 한다. 공간을 비운 뒤의 재시작 정책도 기존 release 규칙과 함께 시험한다.
- Debris 수집은 용량 검사보다 먼저 Collected/All.Remove/Destroy를 하면 안 된다. **단일 아이템의 들어가는 수량만 수집하고 나머지는 바닥에 유지**하는 안을 권장한다. 합쳐진 파편이 가방 전체 용량보다 커져도 영구적으로 줍지 못하는 문제가 없다. 실제 수집0이면 안내/원본 유지, 양수면 실제 받은 양만 통계/표시한다. 전량 수집 때만 Collected=true/제거한다.
- 채집의 전량 pulse 정책과 파편의 부분 수집 정책은 서로 다르므로 최종 계약에 명시한다. 기존 여유 공간 시험의 보상량은 그대로다.

### 환불/바닥 아이템

- `GiveOrDrop(ResourceCost amount, CelestialBody body, Vector3 worldPoint, origin)` 같은 한 통로가 들어가는 양을 넣고 정확한 잔여를 바닥 아이템으로 만든다. 결과는 `Accepted + Dropped == Requested`를 성분별 보장한다. 숫자 상한/예외 때문에 잔여를 없애지 않는다.
- 기존 Debris 낙하/자전/천체부모/줍기 통로를 확장해 Wood/Ore 아이템 payload를 보관하는 쪽이 별도 낙하 시스템보다 작다. 기존 `Spawn(position,int ore)`/`SpawnMerged(...,int ore)`/광석 Collect 호출은 호환 wrapper로 남긴다. 병합은 같은 아이템/천체/출처에만 한다.
- 본체 철거 환불은 제거 전 body/point를 캡처한다. 전선 refund callback은 현재 int만 받으므로 위치가 없다. 기존 Action<int> 생성자 호환을 유지하며 선택적인 위치 포함 callback을 추가하는 안을 권장한다. Disconnect는 살아 있는 endpoint, RemoveBuilding은 제거되는 건물의 같은 body/위치가 기준이다. 환불을 무조건 현재 플레이어/행성에 떨어뜨리지 않는다.
- TryDemolish는 Dismantle 전 기존 `gm.Power.Links`에서 해당 건물 링크들의 Cost를 더할 수 있다. 그 명목 전선 환불액을 문구에 사용하면 새 Building lifecycle API 없이 Wallet.Wood 전후 차이 의존을 제거한다. RemoveBuilding의 기존 반환(제거 전선 수)을 환불액으로 오해하지 않는다.
- WireService의 실패 rollback은 실제 paid만 돌린다. 성공한 치트 건설/업그레이드/전선의 명목 철거 환불 정책은 1단계 계약대로 유지한다. rollback과 정상 환불을 같은 명목액으로 처리하지 않는다.
- 환불 드롭은 출처를 표시해 채집/전리품 수집 원장과 구분하는 편이 안전하다. 지갑에 바로 들어간 환불과 바닥을 거쳐 받은 환불이 경제적으로 같은 한 번의 환불이어야 한다. 기존 Stats.ResourcesCollected의 의미를 임의로 늘리지 않도록 계약에서 태그/집계 정책을 확정한다.

## 5. I 화면·EventSystem·커서

확인한 기존 기반:

- `ICursorControl`/FakeCursor, `gm.ModalOpen`, `PlayerControlActive`, `LockCursor()`의 cursorLockFrame이 있다.
- SettingsMenu는 F10의 **일시정지** 화면이며 Time.timeScale=0을 사용한다. 따라서 Open/Close를 그대로 I 화면에 재사용하면 명세를 어긴다.
- SettingsMenu.BuildUi는 GraphicRaycaster와 EventSystem/InputSystemUIInputModule.AssignDefaultActions를 만들 수 있다. 자체 EventSystem은 Close 때 비활성화한다. UiKit.Panel/Label은 기본 raycastTarget=false다.
- GM의 일반 커서 재잠금은 FirePressed로 동작한다. Inventory가 열렸는데 이 경로까지 내려가면 슬롯 클릭으로 커서가 다시 잠길 수 있다.

제안:

- InventoryController/InventoryView는 I/Esc 닫기와 cursor 저장/복원만 맡고 **Time.timeScale을 변경하지 않는다**. PlayTime/적/운석/재생/자동 탄두 결제는 계속 진행한다.
- GM 입력 라우팅에서 I 열기/닫기를 actor/월드 입력보다 먼저 처리하고, 열려 있는 동안 일반 FirePressed 커서 재잠금까지 가지 않게 한다. 다만 GM/SimulationLoop의 세계 시간 진행은 건너뛰지 않는다. 닫을 때 LockCursor를 써 그 프레임 클릭이 발사/설치로 새지 않게 한다.
- 최소 단계에서는 Settings/Inventory가 동시에 열리지 않게 한다. F10이 Inventory를 닫은 뒤 설정을 열고, Settings 중 I는 무시하는 정책이 단순하다. 각 화면은 자신이 연 modal만 닫고 저장한 커서를 복원한다. 미래 M 지도도 시간 계속 화면으로 같은 규칙을 쓸 수 있다.
- GameManager 자식의 EventSystem 하나를 필요 시 만들고 게임 세션 내내 활성 유지하는 공용 helper가 작다. Settings가 소유한 EventSystem을 Inventory가 재사용했다가 Settings.Close가 꺼 버리는 경우를 막는다. 씬에 이미 EventSystem이 있으면 중복 생성하지 않는다.
- Inventory Canvas에 GraphicRaycaster를 두고 slot 배경만 raycastTarget=true로 만든다. 아이콘/수량 라벨/drag ghost는 포인터를 가로채지 않는다. 표준 IBeginDragHandler/IDragHandler/IEndDragHandler/IDropHandler/IPointerClickHandler를 사용한다.
- 화면이 열려 있는 동안도 자동 결제/죽음으로 슬롯이 바뀐다. source version 변화 때 ghost를 취소하는 정책이 가장 단순하다. 사망/탑승/GameOver에서는 controller가 화면과 ghost를 닫는다. 핫바는 탑승 중 숨거나 비활성으로 두되 저장 데이터는 유지한다.

## 6. 기존 큰 지갑 시험의 의미 보존

확인한 현재 fixture:

- BuildingHealth/ResourceTransactions: SetFunds(10000,10000).
- Energy/ExtractorTier/PylonPower/SurfaceMover/SurfaceNavTrace/PlanetSurface: Fund(50000,50000) 등.
- Footprint: Fund(500000,500000).
- HudAllocation: SetFunds(999999,999999).

500은 **한 stack의 한도**이며 지갑 전체 한도가 아니다. 이 값들을500으로 잘라 넣거나 F6로 대체하면 기존 부족/차감/환불/표시/캐시 검사가 약해진다. 기본 도구2칸을 포함한 일반39칸에는 위 준비금이 모두 들어갈 수 없다.

권장 분리:

- 실제 Game 씬과 새 capacity/overflow/입력 UI 검사는 항상 기본30+9칸/stack500을 사용한다. 숨은 reserve/bank와 무한 capacity는 없다.
- 기존 순수 Wallet 생성/결제 시험은 새 InventoryState를 backing으로 써도 원래 정확한 Balance/Changed 검사를 유지한다. 500초과는 여러 정상 stack으로 표현한다.
- TestWorld.Fund/SetFunds는 **시험 준비 전량 설정 도구**라는 기존 의미를 유지한다. 필요하면 명시적으로 fixture storage capacity를 확장해 정상500 stack 여러 개에 원래 준비금 전량을 저장한다. 슬롯 최대 stack을 높이거나 지갑에만 별도 금액을 넣지 않는다. auto-expansion은 helper에 분명히 기록하고 로그/문서에서 기본 인벤토리 용량 검증이라고 주장하지 않는다.
- 새 용량 시험은 이 Fund 확대 도구를 쓰지 않고 기본39칸에 TryAdd로 직접 합법 배치를 만든다. 기존 UI 합계/할당 시험의 큰 금액은 보존하고, 기본30칸 화면 크기 시험과 분리한다. UI 슬롯 생성은 열 때 필요한 수만 만들며 큰 준비금 fixture 때문에 매 HUD refresh에 수천 슬롯을 만들지 않는다.
- `Drain/SetFunds`는 F6 provider와 관계없이 실제 차감 경로를 사용해야 한다. 전량 setup에 실패했는데 성공처럼 진행하거나 반환값을 버리는 경로를 두지 않는다.
- fixture 용량 확장이 최종 계약에서 허용되지 않으면 기존 큰 준비금 시험을 한 건씩 목적/최대 실지출에 맞게 재설계해야 한다. 금액을 임의 축소하거나 검사 제거로 해결하지 않는다. 이 결정은 구현 전 확정한다.

## 7. 제안 소유와 검증 묶음

- shared/root: GameConfig.inventory/마이그레이션, ItemCatalog 에셋/기본 임시 아이콘 생성, GM.Inventory/초기화/커서 라우팅/EventSystem, TestWorld 큰 준비금 정책, 문서/Unity/커밋.
- economy/runtime: 순수 InventoryState/stack 연산/Wallet facade, ResourceField 획득 경계, Debris payload/부분 수집, BuildingService/PowerNetwork/Wire 환불 라우팅, PlayerHealth 실제 손실.
- UI: InventoryController/View/SlotView·드래그, 핫바/선택 use seam, GameInput/FakeInput I·Shift, Gathering/Pistol/Avatar 연동, Hud 합계/레이아웃/캐시.
- tests: 독립 순수 stack/merge/swap/atomic 계획 시험, 실제 입력 I/드래그/Shift/B 우선순위, 게임시간 계속/커서 클릭 누출/죽음·탑승취소, 모든 결제·환불·드롭·손실 기존 회귀.

필수 새 경계: stack499/500/501, 마지막 빈칸을 두 성분이 동시에 요구함, 충분한 총점/부족한 성분, Hotbar 자원 결제와 슬롯 비움, 환불 Accepted+Dropped 성분 보존, Wood 드롭/광석 병합/부분 수집 후 원본, full gather 원본 매장량·버전·마감 불변, F6 획득 공간 제한/사망 강제 손실, 실제30+9 칸 및 도구 기본 배치, 큰 fixture Balance 보존, UI 열림 중 자동 탄두 결제/죽음이 drag source를 바꿈.

시각 검증은 여러 해상도/21:9의 기존 HUD 전체와 함께 핫바/30칸 화면을 촬영하고 겹침/클릭 영역을 검사한다. 39칸 데이터 변화가 없을 때 텍스트/아이콘을 매 프레임 다시 만들지 않는다. 기존 성능/할당 기준은 보존하되 새 UI/Inventory 비용은 실제 측정 후 보고하며 임의의 새 성능 기준을 만들지 않는다.
