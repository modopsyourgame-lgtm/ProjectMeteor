# 6차 3단계 계약 — 인벤토리와 핫바

## 2026-11-02 재개 계약

- 사용자 재개 지시에 따라 기존3WIP를 원본에서 마무리한 후32로 먼저 커밋한다. 지도는 별도 읽기 전용 작업 트리/백업에서 다음 단계에 병합하며33을 사용한다. 원본과 지도 코드/자산은 각각19f26a2/e2ee210과 같고, 이전 최종 Report/Log만 백업 이후 갱신된 상태로 시작했다. 모든 stash와 지도 폴더/브랜치를 보존한다.
- 확정된 HUD 시험 준비 오류는 실제 착지 파편10+20을 만들고, 비활성 Interactor의 실제 CountNearbyDebris 조회를 호출해 세 필드를 함께 갱신한다. 기대문구 광석+30/안내우선순위는 유지하고 count2/int30/pair(0,30)도 함께 단정한다. 사라짐은 파편 활성 상태를 바꾸고 같은 조회로 검사한다. 제품에 시험 전용 setter를 추가하지 않는다.
- 재개 후 수정은 새 두 회차 한도를 적용한다. 두 번 연속 실패하면 의존 없는 다음 단계로 건너뛰지 않고 전체 작업을 중단·보고한다. compile/build→출시 구성 포함 전체Edit→전체Play→독립검토→문서/커밋 순서를 유지한다. 아래의 '미실행/구현중'은 작성 당시 이력이다.

상태: **구현 중 계약**. 선행46b03c6(SUL2단계)와 clean/Unity 없음 확인 후 root 공유 파일부터 작성하고 구현을 시작했다. 아직3단계 Unity 게이트는 실행하지 않았다. 사용자 채팅 원문이 우선이며 읽기 전용 계획의 별도 ItemCatalog SO 제안은 이 계약으로 대체한다.

## 데이터와 공개 경계

- 마이그레이션은 32다. `GameConfig.inventory`에 `InventoryConfig`를 추가한다. `storageSlots=30`, `hotbarSlots=9`, `ItemDefinition[] items`가 권위 데이터다. GameConfig 자체가 ScriptableObject이므로 별도 아이템 SO와 최대 stack 수치를 중복 저장하지 않는다.
- 정의는 안정 id, 이름, 영속 Sprite 임시 아이콘, maxStack, useKind를 가진다. id는 Empty0/Pistol1/GatherTool2/Wood3/Ore4, use는 None/Pistol/Gather다. 기본 도구 stack1, 나무/광석500을 설정의 정의 배열에 둔다. 아이콘은 Editor가 기본 색 사각형 PNG/Sprite로 생성하며 기존 사용자 Sprite/이름/stack을 덮지 않는다. 제작 기능은 추가하지 않는다.
- `ItemStack`은 Id/Count 값이고 빈칸은 Empty/0이다. `SlotRef`는 Storage/Hotbar와 index다. `InventoryState`는 순수 저장소이며 `GetSlot`, `GetDefinition`, `Count`, `Balance`, `Version`, `Changed`, `SelectedIndex`, `SelectedUse`를 공개한다. UI는 수량 복사본을 보관하지 않는다.
- 초기 핫바0/1은 실제 권총/채집 도구1개, 선택0이다. Storage와 Hotbar 모두 실제 아이템 칸이며 두 영역의 자원 합계가 결제/사망 손실/HUD 기준이다. 가상 은행은 없다.
- `gm.Inventory => Wallet.Inventory`로 같은 저장소를 노출한다. Wallet은 기존 Balance/Wood/Ore/Amount/CanAfford/TrySpend/TrySpendNormally/Changed/실제 paid API를 유지하는 facade다. 별도 정수 잔액은 남기지 않는다. 기존 지갑 교체 fault fixture도 자동으로 같은 backing을 보게 한다.

## 순수 연산과 정책

- `CanAdd/TryAdd(ResourceCost)`, `TryAdd(ItemId,int)`는 전량 수용일 때만 성공한다. 두 자원 추가는 같은 마지막 빈칸을 이중 예약하지 않는다. `AddPartial(ResourceCost)`는 들어가는 pair를 한 번 commit해 반환하며 나머지는 호출자가 보존한다.
- 자원 추가 순서는 Storage의 기존 stack/빈칸, Hotbar의 기존 stack/빈칸이다. Wood를 먼저, Ore를 다음으로 계획한다. 결제도 고정 순서로 전체 합계에서 뺀다. 두 성분 결제는 먼저 둘 다 검사한 뒤 한 번 commit한다. 부족하면 슬롯·버전·알림 모두 불변이다.
- `TryMoveOrMergeOrSwap`은 빈칸 이동, 같은 id는 최대 stack까지 병합/나머지 원위치, 다른 id는 교환한다. `TryQuickMove`는 반대 영역에 전량이 들어갈 때만 이동하며 부족하면 무변경이다. 슬롯 분할/수동 버리기는 추가하지 않는다.
- 콘텐츠/슬롯 변경은 Version과 Changed를 한 번 갱신한다. 선택은 별도 SelectedIndex 캐시키로 표시한다. 자원 합계가 같은 이동/선택은 Wallet.Changed를 발송하지 않는다. 0수량 연산은 변경 알림이 없다.
- `SelectHotbar`와 `CycleHotbar`를 사용한다. 빈칸/자원은 도구 없음이다. HeldTool의 기존 Pistol0/Gather1 뒤에 None을 추가한다. 기존 SelectTool은 실제 핫바에서 해당 도구를 찾아 선택하는 호환 어댑터이며 아이템을 생성하지 않는다. 사망 시 기본 선택0으로 돌아가도 그 칸의 실제 아이템만 따른다.
- F6는 유효 결제만 우회해 paid0/Changed0을 유지한다. 획득 용량·기하·사망20% 손실은 우회하지 않는다. 손실은 슬롯별 floor가 아니라 전체 Wood/Ore 합계의 각20% floor이며 도구는 보존한다.
- Wallet.Add는 전량을 보장하지 못하면 명확히 실패를 드러내며 조용히 잘라 넣지 않는다. 정상 획득은 TryAdd, 공간 부족 환불은 GiveOrDrop으로 이동한다.

## 채집·줍기·환불

- ResourceField는 이번 pulse의 실제 gained를 계산한 뒤 전량 수용 가능한 경우에만 원본 잔량/재생 마감/장애물 버전/Stats를 바꾼다. 기존 TryGather overload를 보존하고 `out GatherFailure`를 추가한다. InventoryFull이면 안내하고 원본 상태는 전부 보존한다.
- 기존 Debris의 낙하/천체 추적/병합/줍기를 재사용하며 ItemId(Wood/Ore)와 출처(Loot/Refund)를 추가한다. 기존 int ore Spawn/SpawnMerged/Collect는 호환 wrapper다. 같은 아이템·천체·출처만 합친다.
- 파편은 들어가는 수량만 줍고 나머지를 바닥에 남긴다. 0수집이면 안내/Amount·Collected·목록 불변, 전량 수집 때만 Collected/제거/Destroy다. Interactor는 실제 받은 pair를 표시하며 기존 광석 단독 문구/보상량을 유지한다. 환불 드롭 재수집은 기존 즉시 환불처럼 채집 통계에 더하지 않는다.
- `GiveOrDrop(amount, body, point)`는 Accepted+Dropped=Requested를 성분별 보장한다. 기존 Debris 프리팹을 재사용하고 잔여를 원래 천체·위치에 떨어뜨린다. 플레이어가 다른 천체에 있다는 이유로 그곳에 지급하지 않는다.
- PowerNetwork의 기존 Action<int> 생성자 호환을 유지하며 선택적 네 번째 위치 포함 callback을 둔다. Disconnect/RemoveBuilding은 원래 endpoint/body/point를 넘긴다. 위치 callback이 있으면 그것만 호출해 이중 환불을 막는다.
- BuildingService의 철거 문구는 철거 전 Link.Cost 합계로 전선 환불을 계산한다. Wallet.Wood 전후 차이는 바닥 환불을 놓치므로 제거한다. WireService 실패 rollback은 실제 paid만 반환한다. F6 완료 건물의 정상 명목 철거 환불은 1단계 정책을 유지한다.

## 입력·모달·화면

- I는 시간 정지 없이 가방을 열고 커서를 푼다. 1~9/휠은 B 메뉴가 닫혔고 탑승/사망/모달이 아닐 때만 핫바를 선택한다. B 열림/그 프레임의 B 누름은 기존17개 건설 선택과 휠을 우선한다. 탑승 중 핫바는 비활성이다.
- GM은 `InventoryUi.HandleInput()`을 actor와 일반 커서 재잠금보다 먼저 처리한다. 순수 데이터 `gm.Inventory`와 화면 입력 `gm.InventoryUi`를 구분한다. 열려 있는 화면은 PlayerControlActive로 닫기 키를 읽지 않는다. I/Esc/F10 전환 프레임은 커서 잠금 OFF fixture에서도 게임 입력을 소비하는 명시적인 frame latch를 사용한다.
- 가방 클릭에서 이어진 FireHeld는 release 전까지 권총/채집에 전달하지 않는다. 걷기와 세계 시간까지 누름 해제 대기시키지는 않는다. 모달 중 클릭이 커서를 다시 잠그지 않게 GM 재잠금에도 !ModalOpen을 검사한다.
- F10은 가방을 먼저 닫고 기존 설정 화면을 연다. 설정 중 I는 무시한다. 설정은 기존 일시정지, 가방은 비정지다. 사망/탑승/게임오버/씬 정리에서 가방과 drag ghost를 닫는다. 기존 GameOver R을 가로채지 않는다.
- EventSystem/InputSystemUIInputModule은 세계에서 하나를 보장해 두 UI가 재사용한다. Settings.Close가 공유 EventSystem을 꺼 버리지 않게 소유를 정리한다. 다른 기존 EventSystem이 있으면 중복 생성하지 않는다.
- 드래그 시작에는 데이터 대신 주소/Version의 ghost만 잡는다. drop 시 버전과 주소를 다시 검사해 원자 이동한다. 자동 결제/죽음으로 Version이 바뀌거나 화면 밖 drop/닫기/취소면 ghost만 폐기한다. ghost와 아이콘/라벨은 포인터를 가로채지 않는다.
- 새 UI는 단순 사각형·색·라벨이다. 하단9칸과 6×5 가방을 기존 HP/경보/Prompt/Toast/ShipPanel·21:9에 맞춘다. 가방은 모달이므로 조준·건설·도구 안내를 명시적으로 숨기되 자원/HP/경보를 유지하는 정책이다. 닫힌 HUD의 모든 기존 패널과 Hotbar를 실제 겹침 목록에 넣는다. 정수 키/Version 변경 때만 문자열을 다시 만든다.

## 기존 시험 준비금

- 기본 Game/용량/경제 자동 플레이는 엄격히30+9/정상500 stack이다. Fund/SetFunds/치트로 용량 시험이나 실제 수입을 통과시키지 않는다.
- TestWorld의 명시적인 준비금 helper만 필요할 때 storage를 확장한다. 정상 stack 여러 개에 기존10000/50000/500000/999999를 전량 저장하고 정확한 결제/부족/표시 단정을 유지한다. 확장은 시험 전용 이름/통로이며 출시 경로에 쓰지 않는다.
- Drain은 TrySpendNormally를 써 F6와 관계없이 실제 잔액을 비운다. 직접 Add fixture는 목적을 보존하고 필요한 준비 공간만 명시한다. 큰 준비금 때문에 정상 HUD 갱신에 수천 슬롯 view를 생성하지 않는다.
- TestWorld의 기존 Dispose 순서상 환불 드롭이 뒤늦게 생길 수 있으므로 실제 객체가 새 세계로 새지 않게 최종 정리도 확인한다. 초기자금이나 정의가 기본 용량을 넘는 사용자 설정은 조용히 값/수량을 잘라 내지 않는다. 처리 방식은 구현 전 공유 합의에 기록한다.

## 파일 소유와 검증

- root: GameConfig/마이그레이션32, GM 초기화·모달 입력/공유 EventSystem, FakeInput/TestWorld, 아이콘 Editor 생성/설정 에셋, 독립 순수 시험/문서/Unity/커밋. PrefabCatalog는 새 모델 참조가 필요할 때만 확장한다.
- runtime: InventoryState/아이템 타입/Wallet, ResourceField/Debris/ResourceDelivery, PowerNetwork/BuildingService/WireService, PlayerInteractor/PlayerHealth의 지급 경계.
- UI: GameInput, InventoryController/View/Slot, Gathering/Pistol 선택/시각, HudLayout/HudView 및 실제 UI 촬영. 공유 파일을 root가 먼저 만들고 API를 합의한 후 시작한다.
- tests: 새 독립 통합시험과 기존 fixture 전환. 소유 파일은 실제 시작 메시지로 세분화하며 구현자와 다른 사람이 최종 소스를 검토한다. 기존 시험 지도는 step3_test_map.md다.
- 필수 경계: 499/500/501, 마지막 빈칸 pair 원자성, 한 성분 부족, 양방향 이동/교환/Shift, Hotbar 자원 결제, 전량/부분/0수집 원본 보존, 같은 천체의 환불 바닥·실지불 rollback, 전체 합계 사망 손실, 기본 도구/None/B 우선/탑승, 실제 I/포인터/커서/시간 계속/자동 결제 중 drag 취소, 설정과 EventSystem 재진입, 6해상도/21:9·양성 대조 후 warm 할당.
- compile0/0 → build0/0 → 전체Edit/Play → 독립 검토/로그/보고서 → SUL `[6차-3단계]` 커밋. 기존 검사 삭제·완화·skip 금지, 보정2회 제한과 실패 로그 보존. 현재 구현 중이며 3단계 Unity 게이트는 미실행이다.

## 초안 교차 검토 후 확정할 공개 이름

아래는 3단계 시작 시 root 공유 파일부터 적용한 공개 계약이다. 검증 완료를 뜻하지 않는다.

- root는 `ItemTypes.cs`에 ItemId/ItemUseKind/InventoryArea와 readonly ItemStack(Id,Count)/SlotRef(Area,Index)를 만든다. GameConfig 쪽 ItemDefinition 필드는 id/name/icon/maxStack/useKind다. runtime 소유자는 타입을 중복 선언하지 않는다.
- `InventoryState(InventoryConfig, bool initializeTools=true)`가 기본 도구를 seed한다. 기존 독립 Wallet 호환 생성자는 initializeTools=false인 backing을 사용한다. 순수 상태 API는 GetSlot/GetDefinition/Count/Balance/Version/event Action Changed/SelectedIndex/SelectedUse, CanAdd/TryAdd(ResourceCost),TryAdd(ItemId,int),AddPartial(ResourceCost)→accepted,CanTake/TryTake(ResourceCost),TryMoveOrMergeOrSwap(SlotRef,SlotRef)→bool,TryQuickMove(SlotRef)→bool,SelectHotbar(int)→bool,CycleHotbar(int)다.
- Wallet은 Inventory getter와 CanAdd/TryAdd/AddPartial facade를 추가한다. provider는 CanAfford/각 TrySpend 호출당 정확히 한 번 평가하고 Inventory는 provider를 모른다. 기존 callback2회 fault fixture와 paid0/실제 rollback을 보존한다. UI/지급 코드가 Awake의 옛 Wallet/Inventory를 영구 캐시하지 않으며 gm에서 현재 backing을 읽는다.
- `InventoryController`는 Init(GameManager),bool HandleInput(),Open/Close/RefreshNow(),IsOpen/BlocksToolAction/Canvas/HotbarRect를 공개한다. GM은 `InventoryUi` property로 노출한다. 순수 InventoryState에 입력 메서드를 넣지 않는다. root는 `ConsumeUiInput()`/프레임 억제 seam을 제공하고 UI 소유자가 연결한다.
- `GatherFailure{None,Unavailable,InventoryFull}`와 TryGather(handle,out gained,out failure), 기존 두 인자 overload를 유지한다. Debris는 Id/Source/기존 Amount와 CollectResources(Wallet)→ResourceCost를 공개하며 기존 Collect는 pair.Total 호환이다.
- `ResourceDropSource{Loot,Refund,Starting}`를 사용한다. Loot만 기존 채집 통계에 더한다. `ResourceDelivery.GiveOrDrop(gm,amount,body,point,source=Refund)`와 gm의 같은 facade는 `DeliveryResult{Accepted,Dropped}`를 반환한다. 시작 자금 초과분은 Starting 출처로 분리한다.
- 실제 GM은 기본 도구/빈 자원 backing과 Wallet을 먼저 만들고, 원래 초기 pair를 Awake 지역 변수로 보관한 뒤 시작 천체/HQ/Player 생성 직후 GiveOrDrop을 한 번 실행한다. 기본 가방을 확장하거나 금액을 자르지 않는다. 넘친 초기 자원은 플레이어 시작 지표의 줍는 아이템이며 재수집이 새 채집 수입으로 집계되지 않는다.
- 필수 네 아이템 id 누락/중복, Empty를 실제 아이템 정의로 사용, maxStack≤0, storage<1 또는 hotbar<2는 생성 전에 명확히 거부한다. 설정을 자동 수정하거나 아이템을 잃게 하지 않는다. 정상 사용자 maxStack/아이콘/이름/슬롯 값은 보존한다.
- `EnsureStorageCapacityForFixture(ResourceCost incoming)`는 명시적인 Editor/시험 전용 확장 seam이다. 독립 Wallet의 초기값 호환에 필요한 저장소 크기는 생성 시 결정하고 실제 GM은 그 호환 생성자를 사용하지 않는다. 정상 획득/환불 경로에는 증설 호출이 없다.
