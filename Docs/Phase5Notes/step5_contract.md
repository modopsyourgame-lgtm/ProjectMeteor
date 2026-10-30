# 단계5 계약 (Codex)

단계4 5643a3a 뒤 시작. 명세 원문과 SYNTHESIS D5/D6/D9/D10/D12/D13 우선. 단계별 전체 게이트와 독립 검토 뒤 커밋한다.

## 공유·설정 (root 먼저 수정)

- Kind.Headquarters=16, BuildTool/단축키 추가 없음. 서비스 설치비0, 카탈로그 hq 슬롯, 점유5.7m, 전선 hqCapacity3. 실제씬 spawnHeadquarters 명시ON; CreateForTests/TestWorld 마지막 withHeadquarters=false.
- GameConfig.health: BuildingHealthConfig 별도파일. Kind순 HP {150,150,150,150,200,120,100,400,100,100,40,60,80,500,300,600,1000}. 종류별 고정으로 추출기 레벨 업은 HP를 회복하거나 최대HP를 바꾸지 않는다.
- health repairRatio.5, playerHitPoints100, respawnSeconds5(game seconds), deathResourceLossRatio.2, respawnClearance3m, restartGraceSeconds1(unscaled). 새값 전부 설정. GameConfig.headquarters 별도그룹 production20, repairReferenceCost200/repairReferenceWood100. 마이그레이션27 하나, 기존/사용자값 보존.
- 본부는 무료 시작시설이므로 수리 기준가는 별도 나무100/광석100이다. 실제 수리비=성분별 ceil(기준가×잃은HP비율×.5). 일반건물은 설치비만, 업그레이드 지출 제외.
- IHealthTarget: IsAlive/HitPoints/MaxHitPoints/HitPosition/Body/TakeHit(float). Building과 PlayerHealth만 이 아군 인터페이스, **IDamageable 구현 금지**.
- GameManager: Headquarters/PlayerHealth, RegisterHeadquarters/UnregisterHeadquarters, EndReason : GameOverReason(None,PlanetDestroyed,HeadquartersDestroyed), EndGame(reason), CanRestart. PlayerControlActive는 살아 있을 때만. EndGame는 기존 행성사망/본부 Destroyed가 공유하고 한 번만 StateChanged. R재시작은 CanRestart 뒤에만. 직접 Restart API는 기존호환.
- HQ는 먼저 활성화된 한 개를 gm.Headquarters로 등록한다. 기본게임은 한 개만 시작하고 건설메뉴에 없으므로 추가 설치 경로가 없다. 서비스/시험은 Kind 전체 검사를 위해 생성 가능하다. Break는 OnRemoved 뒤에 Destroyed를 보내므로 **HQ 구독정리는 OnDisable에서만**, Dismantle/씬정리는 게임오버 없음.
- 시작 방향을 한 번 정해 실제 EvaluateAt→Place로 HQ를 놓고, 낙하중심은HQ. 플레이어는 같은 시작방향에서 접선으로 HQ반경+health.respawnClearance 밖에 놓는다. 재생성 때도 살아 있는 HQ의 현재 천체/방향 기준 같은 원칙. 기본150wood250ore 유지하고 실제API로2포탑+2추출기+4전선 무보조 설치를 검증한다.
- 기존 씬 회귀 PrepareScene는 HQ를 Dismantle로 조용히 제거/등록해제하고 플레이어를 DropZone.CenterWorldDirection에 돌려놓는다. 자원 시스템 비활성은 유지. 새 실제시작 시험은 PrepareScene 호출 금지.

## 건물·수리 (p5s2_runtime 소유)

- Building.cs(Kind header는root완료), BuildingService.cs(CostHQ분기는root완료), PowerNetwork.cs, 새 Buildings/Headquarters.cs, Core/HealthMath.cs.
- Building: IHealthTarget, HitPoints/MaxHitPoints/HitPointRatio/IsDamaged/IsAlive/HitPosition, TakeHit(float), RestoreHitPoints() 공개. 초기HP는 runtime지연 초기화, 손상과최대값을바꿔도 불필요한회복없음. 0이면기존Break 경로(한번). Break/Dismantle후HP0. 기존 ShieldGenerator의 Health/MaxHealth는돔이고건물HitPoints와분리.
- HealthMath.RepairCost(ResourceCost basis,float missingRatio,float repairRatio), DeathLoss(ResourceCost balance,float lossRatio): 수리는성분별올림, 사망손실은각각내림. invalid/비율클램프 순수함수.
- Service.RepairCostOf(Building), TryRepair(Building,out string): 손상된살아있는대상만, 원자적pair결제뒤회복, 부족시HP/잔고불변. 본부철거상수거부, 생산20상시/소행성배율없음, hqCapacity3.
- HQ register OnEnable/unregister OnDisable, OnRemoved는구독해제금지. PowerNetwork.ObserveSettings는hq생산을관찰해값변경시에만dirty, 간선재계산불필요.

## 플레이어·HUD (p5s2_ui 소유)

- 새 Player/PlayerHealth.cs(MonoBehaviour,IHealthTarget,ISimStep): Max/현재HP, IsAlive/IsDead, RespawnRemaining; TakeHit. gm.Sim World 등록/해제, Update 첫줄 IsDriving가드. GameOver/탑승중 피해 무시. 사망시한번만성분별20%floor지출, 5게임초마감. 자동재생없음. 같은Player객체를살아있는HQ밖으로부활/HP최대복원, GameOver/HQ없으면부활안함.
- PlayerController.cs는dead일때Step/Update이동금지(입력만0으로는관성남음). 죽은몸/캡슐/도구숨김, 카메라유지. Build메뉴/철거/채집취소, 권총초기화. 기존PlayerAvatar가몸체표시를되돌리는경로도읽고필요한최소수정.
- PlayerInteractor.cs의R RepairPressed를게임중/비탑승/살아있음 조건에서Service.TryRepair. 기존R재시작과상태분리. GameInput멤버이미있음, 추가금지.
- UI/HudView, HudLayout, HudText, 새HudVitalsPanel 필요시. Vitals bottom-left330×96,x24/y84. PlayerHP/HQHP/부활남은시간 정수캐시키0GC. 조준HP는제목줄에넣고키도LaunchPadearlyreturn전에. 수리가능안내는철거금지HQ에서도표시. GameOver사유/CanRestart 캐시. 기존타깃패널크기불변, 최소캔버스높이1058로메뉴/새Vitals 비겹침,1080안전. Hud*시험/새PlayerHealthPlayTests/HudHealthPlayTests도담당.
- root가에디터Player프리팹에PlayerHealth추가하므로 ArtPrefabs/PrefabFactory/카탈로그는건드리지않음.

## 시험·에디터 (root/p5s2_tests)

- root: 새HQ primitive builder, PrefabFactory호출, ArtPrefabs PlayerHealth컴포넌트, TestWorld flag/SpawnHeadquarters, GM/설정/마이그레이션/기존GameConfigMigration YAML, 실제무보조시작API시험/게임오버사유·유예검증, 문서/Unity/git.
- p5s2_tests: 모든기존 non-Hud*시험 개수/enum/비용/프리팹 갱신, 새 HealthMathTests/BuildingHealthPlayTests/HeadquartersPlayTests. 원래판정유지/삭제약화금지. BuildingKind17/BuildTool18,Relay전쌍289/2/2/60/225,가격HQ0/0. 환불가능16종목록그대로+HQ별도거부. ConfigMigration은root소유. UI새건강시험과겹치지않음.
- 필수: HP피해/한번파괴/운석Break그대로,17종가격·HP/본부20·3전선,수리성분올림·양성분부족·업그레이드제외·부족무변화,사망5초·20%floor·입력/시각차단·탑승무적·배속·HQ/행성게임오버·R유예·HUD0GC/해상도.
- 구현완료→compile→build→전체edit/play→교차독립검토→Docs→커밋. 구현자외검토는발견마다반박후진짜만고친다. 막힘규칙은원문그대로.
