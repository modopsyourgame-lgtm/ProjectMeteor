# 5차3단계 계약: 나무·광석 (Codex)

기준37cd3dd,2단계게이트통과. 원문/SYNTHESIS D4우선. 기존설정int Cost는총점보존,실제거래만ResourceCost. Wood몫은그룹끝에추가하며Ore=총점-Wood. 7.1b제안표채택. 시작150wood/250ore=400,웨이브300초(마이그레이션25:옛40일때만교체). 기존사용자값보존.

## 공개API

- readonly ResourceCost(Wood,Ore): Total/IsZero/IsValid/Zero, +/-,성분별Equals,ScaleRounded(float),FromTotal(total,wood) (설정총점0이상·wood0~총점). 생성자는음수보관,Wallet은음수거래거부. 정수암시변환/Wallet int오버로드없음.
- Wallet(ResourceCost),Wood/Ore/Amount합계/Balance,Changed(Action<ResourceCost>),Add/CanAfford/TrySpend(ResourceCost). 실패시양쪽·이벤트무변경. Add음수예외,TrySpend음수false. 업그레이드와철거반올림은성분별RoundToInt(정확.5짝수).
- BuildingService.CostOf/RefundOf,Extractor.NextUpgradeCost,Building.UpgradeSpent,SpaceshipSystem.BuildCost,WireService.PoleCost,BuildController.WirePreviewCost는ResourceCost.
- WireMath.Cost/WireService.CostOf/Check의outcost/Link.Cost/PowerNetwork환불sink/TryRemove.refund는int나무단위유지. CheckNewPole의wireCost만int,totalCost는ResourceCost. 탄두는광석만,파편획득int계수·통계는유지하고지급만orepair.
- TestWorld Fund(w,o)잔고에추가,Drain(),SetFunds(w,o),LeaveShort(cost,lacking=Ore,shortage=1):성분하나만부족시킴(그성분비용0이면다른성분). 반환ResourceCost는보충해야할실제부족액. 같은기능Wallet을첫인수로받는static오버로드제공. 모든자금준비는의도를따져옮긴다.

## 비용 나무/광석

추출기20/40·80/160·240/480,포탑20/60,미사일20/100,레이저10/90,보호막30/120,레이더30/60,송전탑50/20,건조소60/40,송수신기각40/160,기둥15/5·30/10·50/20,사일로100/500,탄두0/200,우주선100/150,전선25m당1/0.

## 파일소유

- 리드: ResourceCost/Wallet/Building.UpgradeSpent,GameConfig/마이그레이션25/GameManager/TestWorld,GameConfigMigration/Phase5Config/Phase4Balance시험,DefenseScenario,Docs,Unity/git. 시나리오실제기본간격300을입증하는새시험추가,기존5wave시나리오만40명시후복원. 실제배치179/350=529,준비금29/100=129.
- ECON(p5s2_runtime): BuildingService/WireService/PowerNetwork/Extractor/EnergyMath/BuildController/NukeSilo/SpaceshipSystem/Debris/PlayerInteractor. 신규거래경계Play시험. 구현후N~Z기존시험(다음항제외)전환.
- UI(p5s2_ui): HudView/HudText/HudLayout와모든Hud*시험,FootprintTests의비용문구. 정수키Wood/Ore모두포함,합계같은재분배도캐시무효. 상단자원두성분,메뉴두가격,알림자원종류명시. 기존0GC유지.
- TESTS(p5s2_tests): 나머지 A~M 기존Edit/Play시험+신규ResourceCost/Wallet단위시험. Root/UI소유제외. N~Z는ECON완료뒤그담당전환. UpgradeSpent/가격리턴pair변경시핵심거래는두성분을각각검사.

## 게이트·주의

공유먼저→구현/시험전환→compile/build/edit/play전체→독립검토/반박→문서/커밋. Unity는리드만실행. 다른단계구현금지. 잘못된시험완화/삭제금지. 부족은합계만으로만들지않는다. 핵시험금액은ore-only,전선시험wood-only,자동기둥은pair+wireWood. int총점설정그대로이므로가격표총점단정은유지하고API가격은.Total과성분둘다검사. Runtime새수치전부GameConfig.
