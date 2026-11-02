# ProjectMeteor 6차 작업 기록

## 6단계 완료 — 사용자 기준 정정 후 재판정 (2026-11-02, Claude 재개)

- 재개 전 확인: HEAD a4f37ea, 6단계 WIP와 `TestResults/p6s6_blocked_r4_wip.zip`(+SHA json) 사본, ProjectMeteorP6Map 폴더·브랜치, stash 19f26a2·e2ee210·40838749가 지시와 같았고 Unity 0개였다. WIP를 되돌리지 않고 그 위에서 진행했다.
- 사용자 지시로 「무리 전원 HQ50 도달」 단언(`Spawned == Arrived`, 첫 무리 마지막 도착)을 제거했다. 대체 기준은 무리별 첫 도착(HQ50 진입 또는 첫 실제 건물 HP 손실 중 이른 시각)이 첫 무리 180~300초·이후 간격 120~240초 안, 그리고 모든 적의 10게임초 구간마다 HQ50 표본·실제 공격·현재 목표 쪽 순진행>0 중 하나다(정체 구간 0). 무리 크기 2/4/6/8, HQ 파괴 900~1500초, 침공 착륙·하차·건물 피해, 관측 누락0 검사는 유지했다. 같은 구간 검사를 최소·기본 방어 30분 흐름에도 넣었다.
- 구현: `Phase6DifficultyTelemetry`에 개체별 첫 건물 피해 시각, 무리 Engaged/FirstEngagement, 10초 구간 추적(TrackWindow/FinishWindow, `_windows.csv`, coverage 열)을 추가했다. `Phase6DifficultyDiagnosticPlayTests`와 `Phase5GameFlowPlayTests.LogCombatOutcome`이 `StalledWindows == 0`을 단언한다.
- 피해 통계 결함 수정: `GameStats.BuildingDamageTaken/HeadquartersDamageTaken/PlayerDamageTaken`을 double로 바꿨다. `PlayerHealth.TakeHit`은 요청값 대신 실제로 줄어든 HP(`before - hitPoints`)를 더한다(HP 동작 불변). 회귀 시험: 본부 0.1 피해 10001회 → 통계 정확히 1000(float 재생은 1000이 아님을 같은 시험에서 확인), 플레이어 0.1 피해 1001회 → 실제 손실 합 100과 통계 일치. 성능 시험의 피해 재생 변수도 double로 맞췄다.
- `p6s6_crit_c1` compile 89초·build 57초 C# 오류·경고 0, 전체 Edit 891/891(51.72초, 실제 비개발 출시 스크립트 컴파일 포함).
- `p6s6_crit_focus1` 집중 Play 115/115(2311.82초/실행기 2355초). 무방어: 본부 파괴 1272.70312499953초, 무리 첫 도착 291.656249971595/471.624999971595/656.562499971595/836.843749999534초(간격 179.968750/184.937500/180.281250초), 2/4/6/8 전원 첫 도착 사건, 10초 구간 1967·정체 0·추격 포함 284. 최소 방어: 1800초 생존, 본부 450.2007, 건물 피해 707.359008789063, 사망 1, 구간 2463·정체 0. 기본 방어: 1800초 생존, 건물 피해 6.6983642578125, 구간 2185·정체 0.
- `p6s6_crit_c1` 전체 Play 1233/1233(4724.73초/실행기 4764초), 실패·skip·inconclusive 0. 무방어 본부 파괴 1244.40624997718초, 첫 도착 291.656249971595/471.624999971595/656.562499971595/836.843749977183초, 3·4번째 무리는 4/6·6/8명이 HQ50 전 파괴됐지만 정정 기준(첫 도착·구간 정체 0)은 통과했다. 구간 1900·정체 0·추격 228. 최소 방어 건물 피해 706.879·구간 2464·정체 0, 기본 방어 건물 피해 6.698·구간 2183·정체 0. 서 있기 대조는 1237.15625초 본부 파괴.
- 무방어 실제 흐름의 본부 피해 통계가 두 실행 모두 정확히 1000으로 기록됐다(이전 999.8882).
- 기본 방어가 「30분 생존 + 건물 피해 발생」을 만족해 적 수·체력·공격력·생성 간격과 생성·표적 정책을 조정하지 않았다(조정 0회). 후보 3(tune_r4) 수치가 최종값이다.
- 성능(적 100+건물 50+숲, OFF/ON/ON/OFF, 소수 셋째 자리까지 표기·원값은 각 play.log의 [P5S8PERF] JSON): 집중 실행 평균 30.583/37.503/34.169/29.720ms, 전체 실행 24.743/29.161/29.144/25.039ms, 적 범위 쌍차 4.981/3.970ms, 전체 프레임 GC ON 1348.97/1347.38B. 5단계 최종(p6s5_complete_r3)은 17.736/20.722/20.843/18.002ms·적 범위 2.926ms·GC ON 1351.02B, 5차 최종은 18.014/21.061/21.048/17.926ms·3.0170ms·1278.39B였다. 적과 무관한 숲 스트리밍 평균도 3.97→6.70/5.53ms로 같은 비율(약 1.4~1.7배) 느려졌고 draw·삼각형·공격 275회·이동 스텝 18000은 5단계와 같다. 측정 중 사용자 Roblox 프로세스가 CPU를 쓰고 있었다(환경 JSON robloxProcesses 1, 측정 직후 CPU 56%). 코드 성능 저하로 단정하지 않으며, 적 범위/스트리밍 비율은 0.74(5단계)→0.72(전체 실행)로 같다.
- 빌드가 다시 만든 프리팹 13·씬 1은 엄격 그래프 동형 감사(`p6s6_crit_c1_native_audit.*`) 통과: 객체 903·내부 참조 1758·외부 참조 13 보존, 내부 fileID 번호만 685개 재생성. 잡음이라 HEAD로 되돌렸다. GameConfig는 승인한 schema35 후보 3 필드만 바뀌었다.
- 독립 검토: 컴파일·잘못된 통과 버그 없음. 잠재 항목(한 관측 사이 구간 2개 이상 경과 시 귀속, 성능 재생 정확성 검사)은 시험 강화로 7단계에서 반영한다. 순진행 문턱은 명세 문구(>0)를 유지하고, 순진행만으로 통과한 구간의 최소 진행은 14.45~26.09m였다(0에 가까운 구간 없음).
- 근거: `TestResults/p6s6_crit_c1_{compile,build,edit,play}.log`, `_edit/_play_results.xml`, `p6s6_crit_focus1_play.log`, `shots_p6s6_crit_focus1/`·`shots_p6s6_crit_c1/` CSV, `p6s6_crit_{focus1,c1}_tables.{md,json}`, `p6s6_crit_tables.py`, `p6s6_crit_c1_native_audit.*`.

## 이전 종료 상태 — 6단계 tune R4 실패로 중단 (기준 정정 전 이력)

- HEAD는 SUL `a4f37ea [6차-5단계]`다. 0~5단계는 커밋됐고, schema35의 6단계 WIP는 보존했다. 6단계 커밋과 7단계 구현은 하지 않는다. 아래 내용은 수행 순서별 이력이며, 이 절이 최신 판정이다.
- `p6s6_tune_r4`: compile39초/build29초, C#오류·경고0. 전체 Edit891/891(27.29초/실행기45초), 실제 비개발 StandaloneWindows64 스크립트 컴파일 Passed6.322732초. 출시 실행 파일의 플레이 검증은 아니다.
- `p6s6_tune_r4_focus`: 집중 Play6/7(315.51초/실행기336초), 실패1·skip/inconclusive0·C#0/0. 가까운 둥지 우선 회귀6개는 통과했고 실제 무방어 채집의 세 번째 무리 전원 도달 검사가 expected6/actual4로 실패했다. 최신 전체 Play는 실행하지 않았다.
- 첫 무리2/2는291.656250~293.140625초에HQ50에 도달했다. 후속 첫 도착 간격179.968750/184.937500/180.281250초, HQ파괴1244.406250초는 수치 목표 안이다. 다만 세 번째4/6, 네 번째6/8 도달에 그쳤다. 세 번째 간격·네 번째 무리·뒤따르는 침공 단언은 앞선 실패로 실행되지 않아 원본CSV의 독립 계산/관측으로만 보고한다.
- 미도착 ID7/8/13/14는 nest316 출신으로 플레이어를 공격하다가1033.734375초 치명타 뒤 귀환했다. 사망 관측1034.343750초의HQ거리962.81~963.65m, 마지막 유효1244.125초의거리125.20~128.04m다. Nav정체·복구0이며 정상 추격/귀환 때문에 본부 파괴 전 도달하지 못했다. 도착한188 출신2명의 부활 후 재추격과 구별한다.
- 침공은720.015625초 생성,770.015625초 착륙,775.015625초 병력3명 하차 완료,816.6875초 이탈했다. 시도6/발생1/하차3/격추0, 토착20+침략3생존·사망0이다. 실제10849공격과20/3/1출생의 귀속 누락0, 생성4438요청=20성공+4418토착상한거부다.
- 실제 채집1240W3680O/430영수증, 사망손실258W712O, 시작250W434O→최종1232W3402O가 일치한다. 별도지급·기타지출0, 플레이어사망/부활 각1회다. 계측 포함 실행 시간/6556프레임은 게임 성능 측정값으로 쓰지 않는다.
- 실제 HQ HP 손실 합계는1000(토착877.107338+침략122.892662)이나 기존 GameStats float 누적은999.8882다. 공격 순서대로 float 덧셈을 독립 재생해0.1118차를 재현했다. 중단 후 통계 코드나 허용오차를 바꾸지 않았으며 남은 결함으로 보고한다.
- 같은 플레이어 추격 원인의 수치 수정2회 뒤에도 해결되지 않았다. 이 단계 전체 수정은 census 정보 로그 준비, schema35 검사 준비, 수치 수정2회로4회다. 사용자 중단 규칙에 따라 추가 제품·시험 수정과 Unity 실행을 중단했다. 새 최소/기본 방어와100적+50건물+숲 성능은 준비 코드만 있고 미실행이다. 7단계는 TestResults의 읽기 초안만 존재한다.
- 최종 native 감사 통과: 프리팹13개+Game씬903객체/1758내부참조/13외부참조 보존, 승인Config14경로만 변경, native/meta1139개 해시 불변, 임시 InitTestScene/__P6파일0. git diff --check의11개 trailing whitespace는 해당 Unity 직렬화 m_Name 공백이며, 제품을 고치거나 정리하지 않고 WIP에 남겼다.
- 근거: `p6s6_tune_r4_{compile,build,edit}.log`, `_edit_results.xml`, `p6s6_tune_r4_focus_play.log`, `_play_results.xml`, `shots_p6s6_tune_r4_focus/`의CSV, `p6s6_tune_r4_focus_independent_analysis.*`, `p6s6_tune_r4_native_audit.*`. 최종 Unity실행0, Map폴더/브랜치와 기존 세 stash는 보존했다.

## 6단계 시작 — 기본 설정 원인 계측

- 선행 a4f37ea(SUL,[6차-5단계]) 커밋 뒤 clean·Unity0을 확인했다. 5단계 전체870/870·1194/1194와실제출시컴파일을통과했다. Map작업트리/브랜치와19f26a2/e2ee210/40838749는유지한다.
- step6_contract.md를공개API·소유·허용범위·판정의계약으로작성했다. 먼저선택적값형식spawn/HP공격/함선birth관측을추가하고기본설정에서standing대조와실제입력채집을실행한다. 현재밸런스값/마이그레이션은아직바꾸지않았고난이도목표통과로표시하지않는다.
- 최신30분흐름의HQ피해6/하차3때문에항상공격0이라는전제를버린다. 정확가해자와토착의첫HQ50m·기지공격시간,둥지거리/생성cap/표적/길찾기/복구를개체별로기록한다.7단계는읽기초안만이며제품은선행6커밋후수정한다.

### 6단계 기본값 원인 진단 — 수치 조정 전

- p6s6_diag_r1 compile C#0/0(125초), p6s6_trace_r1 선택적관측회귀17/17(5.88초/실행기35초)·C#0/0. null/ON기한·kind·방향/RNG·HP·게임오버·World→Defense즉시격추기록을비교했다. 아직6단계전체게이트가아니다.
- 실제Game기본설정둥지24개: HQ최소3315.382294m(nest18),평균11165.966287m,최대17327.948396m. 정적Free생략prefix의5328m를실측으로오인하지않는다. 실제가장빠른actor19(Insect)는30초·HQ3313.699m출생이며무장애HQ50도달하한845.92475초다.
- standing 대조 p6s6_baseline_stand 1/1(전체166.51초/실행기194초): 첫HQ50 853.828125,첫건물피해864.28125,본부파괴983.078125. actor19한마리100회×10HP=HQ1000. 전체40출생/100공격귀속,사전·미추적0,복구/순진행끼임0. 첫1초단위표본180/300/600초모든24개체가HQ로이동했으며스트리밍때문에멈춘것이아니다.
- 실제입력채집 p6s6_baseline_gather 1/1(전체222.97초/실행기251초): 첫HQ50 851.015624962281,첫피해861.468749962281,본부파괴980.265624962281. 동일actor19·100타격/1000HP,플레이어피해/사망0,실수입980W2950O/344영수증,최종1230W3384O. 실제WASD/Look/FireHeld·fastDefense프로필·기본용량,지급/결제/기타유입0. 게임오버에따른봇failure문구만있고helper오류없음. 이진단통과를전체난이도성공으로쓰지않는다.
- 두실행모두생성요청456=실제40+native cap거부416,global/NoFree/Factory0. 30초24개후90~870초14회×24가모두상한거부,930초cap40에서앞8둥지만각2추가되어가까운nest18도추가생성못했다. 침공은900초시도1/생성0이고다음시도1020초전에HQ파괴. 코드seed첫추첨0.781986>.2라는독립계산은추론으로구분한다. 이전방어기록의우주선격추1/하차0은별개다.
- 초기설정의문제는접근거리와전역개체상한의생성억제이며공격미작동/감지범위밖대기/숲스트리밍AI중단이아니다. 첫3~5분목표는기존24개배치에서불가능하다. 허용된count·생성지연/간격만의변경가능성을실제자원/배치census로더확인하고,기본방어에도같은관측을연결해침공하차/격추를귀속한다. 아직밸런스/마이그레이션35를바꾸지않았다.

### 6단계 배치·우선순위 승인과 첫 후보

- 기본방어관측 p6s6_baseline_basic도1800초완료했다. 가까운토착actor19는HQ248.185m밖에서803.9375~804.5초에사망,토착공격0이다. 침공은1020.015625생성→1070.015625착륙HP365→3하차→1116.6875이탈,드론actor44의1075.03125초HQ1000→994를직접귀속했다. 과거격추1/하차0과이번정상하차를분리한다.
- 실제배치census p6s6_census_r2 1/1,1000요청/800실배치,기존24prefix와전체재생성일치.최근316/HQ1215.020159m,첫5분기하후보255/HQ1235.019981m. 자원48828개제거0·에셋/시간/잔고보존. R1은검사말미LogAssert가자신의정보로그를미기대로그로검출해실패했고,로그2건을정확히Expect한R2로수정했다. 게임판정/NoUnexpected검사는유지했다.
- 사용자2026-11-02추가승인:같은생성기한에HQ가까운둥지우선. 코드의유일한정책예외로기한→캐시HQ거리→StableId를사용한다. 기존배치seed/최소거리/spacing/속도/RNG/Sequence/blocked재예약은유지한다. 기존순서로수백~수천slot을점유해야하는문제를소수예산으로피한다.
- 후보1:count317,first1초,180초stage/간격,group2/3/4/5·cap2/5/9/14,global200유지. Spider/Insect HP1200/1800·damage.2/.24,Robot/Drone기존HP·damage.5/.5,침공첫600초. 단일migration35는정확한옛기본만바꾸며custom배열은전체/참조를보존한다. 새12개Edit/native보존회귀,우선순위6개Play회귀,실제세정책·코호트도착/공격귀속을추가했다.
- p6s6_tune_r1 compile42초/build35초C#0/0,전체Edit891개중885통과/6실패(42.86초/실행기66초). 출시컴파일Passed. 실패는Inventory5/Map1의마이그레이션최신번호34·옛적용횟수기대뿐이었다. 첫수정으로LatestVersion−source와최종35를반영하고,검색된BalancePlay의저장schema2줄도35로맞췄다. 모든기존설정·가격·수확·경로·시간단정은유지한다. 튜닝자체는변경하지않고p6s6_tune_r2로재검증한다.
- 기존Enemy/Nest/900초침공순수회귀는명시한옛fixture로원표본/기준을보존했고새600초곡선9표본·기한회귀를추가했다. 부하시험HP100000에서소수피해가float로반올림되므로새피해를유지한채개체별공격횟수로HP감산을독립재생하고Stats실손실과비교한다. 기존.01오차/100적/50건물/OFF-ON-ON-OFF/GC기준은그대로다.

- tune R2 compile40초/build42초C#0/0,전체Edit891/891(38.76초/실행기65초)·출시컴파일Passed. 집중Play24개중Trace/Priority23통과·실제채집1실패(실행기384초). 첫무리291.656/293.141,두번째471.531~473.812,HQ파괴965.844로각목표를충족했지만세번째4와네번째5가Player를따라가708.577초사망뒤843.344~843.484에같이HQ로돌아왔다. 후속도착간격371.844초실패를수정대상으로남겼다. Nav정체/복구/계측누락0,채집940W2810O·328영수증·사망손실194W506O·최종996W2738O는일치했다.
- 수치수정1(분산후보2): stage/interval180초유지,per-nest group2/2/2/4·cap2/6/12/20으로총2/4/6/8을최근여러둥지에서생성. HP300/450·피해.18/.216,Robot/Drone.5유지. 수치이외정책추가변경없음. 정확deadline은CSV에보존하고같은생성주기내미세한blocked기한차는명시180초반개구간으로집계한다. 전원도달/간격/게임오버/경로기준불변. 새튜닝골든과2개float반올림검사를추가하고tune R3검증으로진행한다.

- tune R3 compile27초/build25초C#0/0,전체Edit891/891(26.53초/실행기42초),집중Play7중6통과(254.69초/실행기273초). HQ971.734초파괴,4차8중4미도착. 독립계산상4차첫도착간격285.75초도기준초과(시험은앞선전원도달단정에서실패해간격단정미실행). 796초플레이어사망후316추격군6명이942초복귀했으나801.094초부활이255의4차4명재추격을일으켰다. 5503공격/20+3출생·함선1전수귀속,Nav정체/복구0,원장일치.
- 같은추격원인수치수정2(마지막후보3):group2/2/2/2로4차도4방향분산,cap20유지,Spider/Insect피해.1/.12·Robot/Drone.1/.1,HP300/450/100/60유지. 모든도착/전원/시간단정과기존금액/fixture/성능기준은유지. migration35골든동기화와float반올림2case추가(기존7개유지),tune R4 compile/build/edit/play진행. 실패하면추가게임수정/커밋/7단계진행없이중단한다.

## 최신 재개 상태 — 2026-11-02 finish R4 이후

- 시작 확인: HEAD31b2088, 원본WIP는finish R4 소스·schema34·80m자산을포함, 별도Map46b03c6·브랜치와19f26a2/e2ee210/40838749 유지,Unity0·버전6000.3.14f1. 기존파일/백업을되돌리지않았다.
- 사용자 예외 허용에 따라 Flow벽시계timeout300→900초, 새설치비/실측44W130O매분에맞춘T1→포탑2→레이더→미사일(본부포함6건물5선)로정책을정한다. 독립가격근거/누적표/전력50대48/단자3+3은step5_contract.md 최상단에기록한다. 기존1800게임초·실제입력·원장·도착·충돌·순진행·수령·하위스텝검사는유지한다.
- 재개수정1태그p6s5_complete_r1. compile→build→출시포함전체Edit→그래픽전체Play를최신소스로실행한 후독립검토/문서/커밋한다. 아직실행결과없으며6/7단계는읽기설계만허용한다. 같은원인2회/단계최대4회중단규칙을이번재개에도적용한다.

- complete R1 compile27초/build36초 C#0/0, 전체Edit864/865(22.60초/실행기41초), 실제출시컴파일Passed다. 유일한 실패는 DevToolsTests.ThePipelineOrder_MatchesTheExecutionOrdersOfTheUpdatesItReplaces가 기존Shield order0 동률을 기대한 것이다. finish R3에서 실제피격프레임차이로확정·수정한 order1을 아직 이 전체회귀에 반영하지 못했다. 이번 수정2는 정확 order1 및 Meteor<Shield<Transmission의 엄격한순서로 검사한다. 나머지행렬/전체시간비교는유지한다. 제품코드/새수치변경없음, timeout과 다른원인이다. 새태그p6s5_complete_r2로전체게이트를다시실행한다.

- complete R2 compile24초/build29초 C#0/0, 전체Edit865/865(20.54초/실행기38초), 출시컴파일Passed. 그래픽전체Play는실행209초에소유배치프로세스만중단했다(최종XML없음/전체통과아님). 독립검토에서schema33의custom spawnWeight9와명시late=.5/3을1로덮는마이그레이션결함을확인해최신수정상태로전체를다시실행하기위함이다. 비용·30분정책실패때문에중단한것이아니다.
- 원인확인 native_probe Edit14중11통과/3실패(1.85초/실행기29초,C#0/0). 명시.5/1/3+custom9가Apply34후1/1/1로바뀌는결함1건을실제YAML임포트로재현했다. 추가한missing=-1가정검사2건도실패했고실제값은.5였다. Unity가GameConfig배열initializer의CreateDefaults를재사용하기때문이다. 단순clobber분기삭제로는누락옛가중치보존을깨므로그초안만적용하지않았다.
- 재개수정3: GameConfig배열의임포트초기값은late=-1로두고기존fresh OnEnable(schema0/EditorPersistentfalse)경로에서만.5/1/3을채운다. Apply34는누락표식만보정하고명시값clobber2줄은제거한다. 기존옛fixture는필드없음을-1로준비하고기존expect1·모든다른값검사는유지한다. 실제native누락/명시0·1·2.75/.5·1·3,새CreateInstance/CreateDefault,구schema0누락도검사한다. GameConfig수치·추가마이그레이션번호변경없음. p6s5_complete_r3 compile→build→전체Edit/출시→전체Play예정,아직통과결과없다.

### complete R3 최종 — 5단계 전체 통과

- 최신 compile26초/build28초 C#0/0, 출시 스크립트 포함 전체Edit870/870(26.2150289초/실행기44초), 전체Play1194/1194(1959.1719727초/실행기1981초), 실패·skip·inconclusive0. 과거rules R1실패28개 fullname 전부 실제 실행Passed, Flow332.823812초Passed. 새로운 전체 게이트 없이 집중 결과로 대신하지 않았다.
- 실제30분:1800.000초Playing·6건물5선,설치/연결/조준전환/귀환1279.750초. 채집1060W3060O(359영수증),시설1194W3472O+전선88W+HQ유료수리11W11O,최종17W11O. HQ피해6은전체건물피해6에포함,회복후1000. 침공8시도1발생3하차0격추,적40·토착43/침략3생성6사망,플레이어피해/사망0. 운석1이벤트3개전부충돌·행성815·전력44.45/48. 미사일3발을운석3요격으로쓰지않는다. 봇1281.625 external_stop은정상대기인계이며본Flow완료와구분한다.
- 새기본600초440W1300O/152영수증,포탑충족313.039030663203초·실제결제355.593718초재확인.80m보호막촬영18/19/20/52,새가격메뉴02,24px텍스트와필수5해상도나침반을직접확인.권총가림은7단계잔여다.
- 독립검토와native참조감사를완료했다. 동결Assets변경0/nativeSHA22/22동일/예상외재질·asset0.19프리팹+씬ID노이즈와의도된Dome60→160만포함. 러너임시InitTestScene1쌍은삭제자동승인거부후TestResults로안전하게이동·보존하고커밋에서제외했다. Map폴더/브랜치와세stash는그대로보존한다.
- 사용자승인재개이후수정3회: 비용/대기한도정책,기존Shieldorder검사정합,실제native가중치마이그레이션결함. 동일원인의두번째실패없으며게임판정완화/삭제/skip없다. SUL `[6차-5단계] 채집 기반 비용·운석 이벤트·80m 보호막과 유료 30분 흐름 검증`으로이단계를커밋한다. 6/7단계는이게이트로완료처리하지않는다.

## 0단계 — Unity 재질 자동 직렬화

- Unity종료 뒤발생한6개재질의diff를재확인했다. Enemy_Insect/Nest/Spider,HQ_Accent/Body,Resource_GatherTool의_Color를기존_BaseColor로동기화한float반올림과빈필드공백뿐이다. BaseColor/Emission/Shader/texture 등 다른의미값변경없음.
- 사용자별도승인에따라SUL `0e3b138 [6차-0단계] Unity 재질 자동 직렬화 반영` 커밋, 이후clean/Unity없음확인. 코드/설정수치변경이없는별도정리단계이므로0단계전용Unity시험은실행하지않았다.

## 1단계 — 테스트 도구 (구현 시작)

- 계약은Phase6Notes/step1_contract.md. 사용자원문요구는phase6_spec.md. DevNotes/Phase5Log/Phase5Report의기존중앙시간·캐시·시험·구동순서함정을대조했다.
- 중앙하위스텝에플레이어/우주선물리를붙이고,마우스입력·카메라는실시간한번으로분리한다. 채집/철거Update는실제소비게임초를쓴다. F5/F6는세계별·기본OFF·releaseOFF,자동시험에는LOCK.
- 새수치 flightSpeed40m/s,Boost10배는GameConfig.devTools/마이그레이션30. F6는지갑비용만우회하고사망손실정상유지,실패rollback은실지불만반환한다. 치트무료설치의완료후철거환불은기존명목규칙유지로정했다.
- 아직1단계Unity컴파일/빌드/시험/출시구성검사는실행하지않았다.

### 최초 게이트와 보정1

- p6s1_initial compile오류0/경고0(39초),build0/0(32초). GameConfig.asset의의도변경은schema29→30 및flightSpeed40/flightBoostMultiplier10만이다. 프리팹/씬의재생성ID·하위오브젝트순서노이즈는복원했다. 추가4재질(Enemy_Drone/Robot,Invasion_Accent/Ship)은HEAD와_Color줄제외·행끝공백정규화비교가전부같고_Color=_BaseColor 채널오차1e-6이하인동기화만이라사용자추가규칙에따라포함한다.
- 전체Edit는699/700(33.69초/실행기51초),실패1/skip0. 실제StandaloneWindows64 options=None 스크립트컴파일과별도Runtime바이트로드의CompiledIn/Available/IsDriving/CosmeticFxMuted=false 검사는통과했다. 출시플레이어실행까지검사한것은아니다.
- 첫집중Play p6s1_initialcase는121/123(6.14초/실행기28초),실패2/skip0. 신규Actor11개·HUD12개,실제채집/철거1/8/64등은통과했다. 보행1실제초의거리7.5333/63.5333/511.5334m가독립oracle와일치했고,채집/철거는256/32/4렌더프레임에정확1게임초경계를통과했다. 기존세계S1~S7의사건시각·충돌·재장전동등성도유지했다.
- 실패3건은시험준비오류로확정했다. Edit의F5첫누름은InputSystem이EditMode에서Editor업데이트를선택해ButtonControl의player/device프레임카운터와맞지않았기때문이다. 보정1은임시InputSettings복사본에RUN_PLAYER_UPDATES_IN_EDIT_MODE를켜실제playerupdate를사용하고finally원상복원한다. 키매핑/pressed/held/다른키단정은유지한다.
- HUD실패는수동RunFrame앞BeginFrame누락으로DrivesThisFrame이이전x1상태였던것이다. 실제GM순서대로각BeginFrame을추가하고배속16/상한8·착탄/탑승철거금지단정은유지한다.
- F6실패는직접파괴한ship에UseShipyard를다시호출한fixture다. 기존Exists는명시bool이고Cancel도그값을초기화하지않는다. 기존무료건조/정상해제CanAfford검사뒤새세계에서ON→OFF후정상건조부족검사와기존핵결제를실행한다. 실제생산코드는바꾸지않는다. 보정1후에도실패면두번째보정까지만허용한다.

### 보정1 중간 게이트

- p6s1_r1 compile0/0(27초),전체Edit700/700(11.9553초/실행기29초),실패/skip0. 입력시험은복제InputSettings의공개featureflag로player-update를사용하고원래객체/가상장치/flag/소스를복원했다. HUD수동실행에는실제BeginFrame순서를복구했다.
- 직전실패2개만재실행한p6s1_r1case는2/2(0.6401초/실행기21초),실패/skip0다. 무료건조후새세계에서ON→OFF정상부족을확인해파괴객체fixture만제거했다. 생산코드는초기build와동일하여그build0/0을사용한다.
- 동일소스로전체Play p6s1_r1을실행중이며아직전체통과/커밋으로표시하지않는다. 측정전다른Unity프로젝트가없음을환경JSON에기록했다. 새Play시험은52개(Actor11/HUD12/결제·시간29),기존1043개와합쳐1095개실행예상이며최종XML의실제목록으로확정한다.

### 1단계 최종 게이트 — 통과

- p6s1_r1 전체Play1095/1095(934.4929초/실행기954초),실패/skip/inconclusive0. 전체Edit700/700,compile/edit/play로그C#0/0. 생산이같은p6s1_initial build0/0을사용한다. 새Play52개가실제포함됐고첫보정안에전체통과했다. 삭제·skip·정밀도완화없음.
- 실제보행1초: x1 7.5333m/x8 63.5333m/x64 511.5334m. 중복Update·한번의큰dt 음성대조를배제한작은h oracle와일치한다. 비행상하/Shift10배/실제얇은건물통과·해제충돌·죽음/탑승복구,선박XY관성·시점불변/롤·추력게임시간/예전두인자장프레임보존을검사했다.
- 실제채집/철거는각각256/32/4렌더프레임에1게임초경계를통과했다(고정렌더dt1/256초). 최초arm에시간0·미만불가·완료1회·정지/상한손실검사유지. F6는16유료건물/업그레이드/수리/전선/자동기둥/우주선/핵,정상해제·음수거부·기하조건·사망20%·실차감rollback를통과했다.
- 기존실제기본흐름은F5/F6영구잠금/준비금없음으로1800초Playing,행성920/본부1000·건물피해0·사망0,운석33생성/31격추/1충돌/1비행중을관측했다. 난수0의한실행이며6단계새난이도목표의검증은아니다. 기존전행성100/100·정체/관통/안전복구작동0도유지했다.
- 기존실제Enemy100+Building50+숲측정도전체안에서통과했고다른Unity0/자체배치1을측정중환경JSON에기록했다. 이는1단계회귀이며최종6단계난이도수정뒤성능을대신하지않는다.
- 구현자외교차검토/실행XML감사를마치고SUL `[6차-1단계] 비행·무한 자원과 플레이어·우주선·채집 시간 배속`으로커밋한다. 미래2/3/5단계읽기전용계획은미구현표시그대로참고문서에만포함한다. 자동재질4개는확인된동기화/공백만포함,불필요한프리팹·씬ID재생성은포함하지않는다.

## 2단계 — 지표 청록 띠와 권총 사거리

- 선행 커밋은 SUL 50f962c다. 계약은 Phase6Notes/step2_contract.md이며 제품 수정 전에 원인을 계측했다. 같은 실제 Game 씬을 반경 376m·운석 2회·전력 110/14로 통제한 재현이다. 원래 사용자 위치의 복원이나 자연 플레이 검증은 아니다.
- p6s2_diag compile 오류·경고 0(26초), p6s2_diagcase 집중 Play 8/8(4.2901초/실행기25초), 실패·skip 0. 고정 ROI의 밝은 청록 화소는 발광 ON/OFF/원복 355880/0/355880, 어두운 참고 문턱은 417516/56120/417516이다. 원복 RGB 차이 0, OFF RGB 차이 합계 99713064다. 사진에서 넓은 띠 소실과 기존 지면·숲의 잔존을 직접 확인했다. 초기 증거는 TestResults/shots_p6s2_diag에 보존한다.
- 원인은 이동·자전 참고용 지표 발광 격자다. 원본 전체 지지 폭 18/512픽셀, 실제 주기1047.197551m에서36.815539m이며 HDR (0.4,1.36,1.6)이 블룸 문턱0.9를 넘는다. 당시 장면에 보이지 않는 다른 후보의 보편적 무결성은 주장하지 않는다.
- 수정은 공유 런타임 마스크의 전체 명목 폭4m·원본 발광 배율0.1이다. GameConfig 새 필드/마이그레이션31을 추가하고 사용자값/명시0은 보존한다. 원본 PNG·재질·격자 간격·기본 지면색/디테일은 보존한다. 커스텀 발광맵은 관리 대상에서 제외한다. 변경된 수치 키에서만 마스크를 다시 만들고 같은 캐시를 청크 전체가 공유하며 수명 종료 시 해제한다.
- 권총은 코드·저장 설정400m 그대로다. 실제 구/상자 콜라이더의 앞면399.99/400/400.01m에서 400m까지 피해10, 밖은0이며7건이 통과했다. 실제 Collider.Raycast의 더 긴 양성 대조와 총구 발사도 포함한다.
- 후속 전후 촬영은 원본과 SHA가 같은 fixture로 baseline을 유지한다. 고정 ROI/색 문턱에서 밝은 청록90% 감소, 남은 얇은 선의 ON/OFF 기여가 양수, 양쪽 OFF가 동일, 재복귀 동일을 검사한다. 실제 폭·마이그레이션·0GC 양성 대조·소유권/해제 시험을 추가했다. 기존 P5Flow는 schema30→31 단정과 안내 두 줄만 갱신하며 나머지 기준은 유지한다.
- p6s2_initial compile0/0(29초), build0/0(29초). 저장 GameConfig diff는 schema30→31과 폭4/배율0.1뿐이다. 최종 Edit/Play는 아직 진행 중이며 통과로 표시하지 않는다.

### 2단계 중간 게이트

- 전체 Edit 727/727(16.3245초/실행기34초), 집중 Play 24/24(5.4619초/실행기27초), 실패·skip·inconclusive0. 새 Edit27개/격자 Play16개/권총7개/촬영1개가 포함된다. 컴파일·빌드 뒤 생성된 프리팹/씬의 ID·하위 메시 순서/공백 노이즈는 의도한 제품 변경이 아니므로 집중·전체 Play 전에 복원했다.
- TestResults/shots_p6s2_initialcase의 같은 시점 before/after 사진을 직접 열어 확인했다. 밝은 청록355885→0, 어두운 참고417790→76532다. after 발광 ON/OFF 차이는23060화소/RGB차이합872362로 선이 완전히 삭제된 것이 아니다. 양쪽 OFF와 after재복귀는RGB차이0. 실제 생성 마스크의 비영점2열 폭은4.090615m이고 명목support4m와 필터링 한계를 구분한다.
- 격자 warm1000회 재적용+실제 Surface 갱신의 scoped할당0B, 같은 probe의200KiB 양성 대조204800B를 확인했다. 이는 정상 격자 갱신 범위이며 게임 전체 GC0 주장이 아니다. source맵/색/지면/디테일 보존과 설정·재구성·파괴 때 수명 검사도 통과했다.
- p6s2_initial 전체 Play를 실행 중이다. 실패가 아직 없어 제품/시험 보정 회수는0이다. 완료 뒤에만 최종 통과·커밋으로 기록한다.

### 초기 전체 결과와 보정1

- p6s2_initial 전체 Play1119/1119(937.2850초/실행기957초), 실패·skip·inconclusive0. 기존1095개와 신규24개가 모두 통과했다. 전행성100/100·관통0 회귀도 유지했다.
- 독립 로그 감사에서 p6s2_initial_edit의 실제 비개발 Player 재컴파일에 CS0414가 발견됐다. SimulationLoop.actorFirstStep의 사용처는 개발 조건 안이지만 필드 선언은 밖이라 생긴 경고1건이 로그에 두 번 기록됐다. Editor compile/build의0/0과 출시 구성 재컴파일을 구분한다. 초기 Edit727/727·Play1119/1119라도 이 경고가 남아 최종 게이트로 채택하지 않는다.
- 보정1은 actorFirstStep/actorMouseSeconds의 선언에 사용처와 같은 UNITY_EDITOR||DEVELOPMENT_BUILD 조건을 적용한다. 경고 억제 지시문이나 시험 변경은 없다. Editor/개발 경로의 동작은 유지하며, 출시 스크립트 컴파일을 포함해 compile/build/전체Edit/전체Play를 다시 실행한다. 아직 보정1 최종 게이트는 미완료다.

- p6s2_r1 compile0/0(22초), build0/0(28초), 전체Edit727/727(15.2913초/실행기34초), 실패·skip·inconclusive0. 실제 비개발 Player 재컴파일을 포함한 Edit 로그에서도 error CS/ warning CS가 모두0이다. R1 전체Play는 실행 중이며 아직 최종 게이트로 표시하지 않는다.

### 2단계 최종 게이트 — 통과

- p6s2_r1 전체Play1119/1119(932.6421초/실행기953초), 실패·skip·inconclusive0. compile/build/Edit/Play 네 로그 모두 C# 오류0/경고0이고, Edit의 실제 출시 구성 컴파일에서도 CS0414가 사라졌다. 신규 Edit27·Play24와 기존 전체 검사를 유지했고 보정1 안에 통과했다.
- 최종 같은 시점 비교는 TestResults/shots_p6s2_r1이다. 밝은 청록355877→0, 어두운 참고417442→76323, after ON/OFF 차이23057화소/RGB합872458이다. 양쪽 OFF/재복귀 차이0, 마스크2열/4.090615m, scoped warm할당0B와204800B 양성 대조를 다시 확인했다. root가 최종 before/after PNG를 직접 열어 넓고 밝은 띠 감소·남은 얇은 격자를 확인했다. 다른 실행의 화소 수와 섞지 않는다.
- 전행성100/100 도달·정체0·건물/자원관통0, 기존 실제 기본30분 흐름도 유지했다. 이번 기본 흐름은 seed0의 무작위 실행이므로 행성405/HQ1000·건물/플레이어피해0·토착43생성/3사망/40생존을 후속 난이도 개선의 통과 수치로 사용하지 않는다.
- 저장 GameConfig의 의도한 변경은 schema31/폭4/발광0.1뿐이며 원본 PNG·Planet 재질은 보존했다. 별도 의미 있는 재질 자동 변경은 없다. 프리팹/씬 재생성 노이즈와 임시 시험 씬은 포함하지 않는다. 3단계 계약/시험 지도·4/6단계 읽기 전용 계획은 미구현 표시 그대로 참고 문서로 포함한다.
- 구현자 외 소스 검토와 XML/로그 독립 감사를 거쳐 SUL `[6차-2단계] 지표 청록 격자 띠 조정과 권총 사거리 검증`으로 커밋한다. 이후3단계부터 진행한다.

## 3단계 — 핫바·인벤토리 (막힘 / 미커밋)

- 선행은 SUL46b03c6이며 커밋 뒤 clean/Unity 없음 확인 후 시작했다. 계약은 Phase6Notes/step3_contract.md, 기존 시험 지도는 step3_test_map.md다. 공유 타입/설정/마이그레이션32/GM 초기화·입력 latch/공유EventSystem/FakeInput/TestWorld부터 root가 작성하고 runtime/UI/독립 통합시험으로 소유를 나눴다.
- GameConfig 자체의 inventory 정의 배열(id/이름/Sprite/maxStack/useKind)을 권위 데이터로 쓴다. 별도 SO와 최대stack 숫자를 중복 저장하지 않는다. 기본30 storage+9 hotbar, 도구1개씩/자원stack500이다. `gm.Inventory => Wallet.Inventory`로 현재 지갑과 같은 저장소만 노출한다.
- 시작 자원은 저장소/시작 천체/본부/플레이어 생성 뒤 한 번 지급한다. 정상 기본 용량에 넣고 초과만 Starting 출처의 줍는 아이템으로 남겨 수량을 보존한다. 초기금/환불 재수집은 채집 통계에 더하지 않는다. 잘못된 정의는 값/수량을 자르지 않고 생성 전 명시 오류로 거부한다.
- 전량 채집 pulse/원자 pair 결제, 부분 파편 수집, 같은 천체의 환불 드롭, 실제 paid rollback을 기존 서비스에 붙인다. I는 비정지, F10은 기존 정지이며 공유 EventSystem을 끄지 않는다. UI 전환 frame latch와 FireHeld 해제 전 도구 차단을 구분한다.
- 기존 큰 준비금은 TestWorld의 명시 helper만 정상 stack으로 보관할 저장 공간을 증설한다. 기본 용량/실제 경제 시험은 이 helper를 쓰지 않는다. Drain은 F6와 무관한 실제 차감이다. 기존 검사 숫자/표본/정밀도/할당 문턱은 유지하고 새 슬롯/선택의 실제 입력 경로에 맞게 fixture만 전환한다.
- 임시 아이콘은 기존 UI 팔레트의 단순 문자 사각형 PNG/Sprite이며 기존 PNG/사용자 icon 참조는 덮지 않는다. 아직3단계 compile/build/Edit/Play/촬영은 실행하지 않았다.

### 3단계 초기 게이트와 보정1 진행

- p6s3_initial compile0/0(31초), build0/0(30초). 설정 diff는 schema31→32와 inventory30/9·아이템4종·도구1/자원500·영속 Sprite 참조뿐이다. 기존 재질/다른설정 값 변경은 없다. 프리팹/씬 ID·하위 메시 순서·공백 재생성 노이즈는 복원했다.
- 전체 Edit745/747(16.29초/실행기35초), 실패2/skip0, 실제 출시 스크립트 컴파일 포함 C#0/0. 신규 순수 Inventory19개와 열린 가방 layout1개는 통과했다. 실패는 HudLayoutTests와 ImpactEtaTests의 패널 수12 기대값으로, 핫바 추가 후13개인 새 목록을 아직 반영하지 못한 fixture다. 모든 기존 패널/겹침/해상도 검사는 유지하고 count/name 설명만 새 기준으로 갱신한다.
- 초기 집중 Play p6s3_initialcase는203/220(6.1347초/실행기30초), 실패17/skip0이다. 같은 초기 소스를 유지한 채 결제/채집/체력/전선/설정/GUI 회귀를 계측한 것이며 최종 전체 Play는 아직 미실행이다. 오류/실패를 숨기거나 기대 로그로 무시하지 않는다.
- 실제 제품 결함은 HUD가 먼저 파괴되는 순서에서 InventoryView의 plain 객체가 이미 삭제된 RectTransform에 접근한 수명 처리다. Close/CancelDrag/HideGhost/SetOpen/Refresh/Destroy를 idempotent하게 정리하고 HUD-first 파괴 회귀를 추가한다.
- 추가로 새 UI 촬영 fixture가 Camera.targetTexture로 연결된 RenderTexture를 먼저 해제해 오류를 냈다. 바인딩을 해제한 다음 해제하며 사진/화소/6해상도 기준은 유지한다. 기존 ShipPanel 좌표 실패는 Hotbar를 목록 끝에 넣은 뒤 `rects[Count-1]`을 ShipPanel로 읽은 fixture의 순서 의존이다. 실측628은 핫바의(1920-664)/2와 맞으며 우주선 패널의 기존1456 기준을 바꾸지 않고 이름으로 조회한다.
- 이 발견들을 보정1 묶음으로 처리 중이다. 실제 GraphicRaycaster의 storage/hotbar top-hit 양성 대조와 HUD 파괴 순서 검사를 함께 넣는다. 아직 보정1 compile/전체 게이트는 실행하지 않았으며 보정 한도2회 중 첫 묶음이다.

### 보정1 결과와 렌더 전제 계측, 보정2 시작

- p6s3_r1 compile0/0(29초), build0/0(29초), 전체Edit747/747(15.1914초/실행기33초), 실제 출시 구성 포함 C#0/0. 12→13 패널 수와 ShipPanel 이름 조회를 고쳤으며 기존 배치/해상도/글자 기준은 유지했다.
- p6s3_r1case 집중Play219/221(7.1890초/실행기30초), 실패2/skip0. 기존17실패의 원인은 모두 해소됐고 그중16시험은PASS, PointerDrag는 이전 정리 오류가 사라진 뒤 새 top-raycast 단정에서 실패했다. MissingReference·RT해제 오류0이다. 새 HUD-first 회귀는 시험 카메라에 AudioListener가 없어 NoUnexpectedReceived가 일반 로그를 검출했고, 새 포인터 양성검사는 hit0이었다.
- 기준/타이밍을 바꾸지 않고 로그만 추가한 p6s3_raydiag는0/1(0.6305초/실행기28초)로 같은 양성 단정에 실패했다. frame14, Overlay640×480, pointer(250.72,240), slot활성/Canvas활성, graphic등록185개·raycast등록41개에해당slot있음, raycastTarget=true/cull=false, RectangleContains=true/Graphic.Raycast=true, raycaster활성·등록을 확인했다. 유일한 제외 조건은 bgDepth=-1이었다. 로컬UGUI 원본의 '실제 Canvas draw 전 graphic.depth==-1 제외'와 일치한다. 진단 실행은 보정1 소스의 동일 실패를 계측한 것이며 성공 표본 재선정이 아니다.
- 최종 보정2는 제품을 바꾸지 않고 UI 시험 장면에 첫 프레임 전 단일 활성 AudioListener를 제공하며, 실제 화면 크기의 카메라RT/Canvas 렌더2프레임 후 slot깊이>=0와 기존 hits>0/top-slot 기준을 검사한다. ghost도 실제2프레임 렌더 뒤 깊이·가시성·499/Version불변을 확인하고 기존 top-hit/drop/Shift/498/취소 단정을 수행한다. NoUnexpectedReceived·수명·픽셀·할당·6해상도 기준은 유지했다. LogAssert.Expect/ignore/skip는 없다.
- 보정2 compile부터 다시 실행 중이며 최종 전체 게이트는 아직 미완료다. 두 번째 보정 후에도 실패하면 추가 보정/커밋 없이 막힘으로 보고한다.

### 보정2 중간 결과

- p6s3_r2 compile0/0(24초), build0/0(29초), 전체Edit747/747(11.8750191초/실행기30초), 실제 출시 스크립트 컴파일 포함 C#0/0이다. p6s3_r2case 집중Play221/221(7.3229868초), 실패·skip·inconclusive0으로 두 번째 보정 안에 집중 검사를 통과했다. 최종 전체Play p6s3_r2는 실행 중이다.
- 실제 렌더 뒤 StorageSlot0의 depth71/hits3, HotbarSlot2의 depth32/hits2이며 양쪽 top-hit가 해당 슬롯이다. ghost가 포인터를 가로채지 않는 검사와 드래그·Shift·동시 버전 변경 취소 기준도 유지했다. 열린/닫힌 화면 scoped1000갱신 각각0B·텍스트재작성0이며 같은 probe의 양성 대조262144B다.
- root가 TestResults/shots_p6s3_r2case의1920×1080·3440×1440 PNG를 직접 열어30칸/9칸·아이콘·선택·기존HUD 배치를 확인했다. 실제 Game 씬/저장 Sprite/드래그의 Canvas ON/OFF 차이는353012/629525화소, 그중 가방199683/354840·핫바58081/103859화소다. 화면 시간 계속 검사는 촬영을 통제하기 전에 별도 수행했다. 전체Play 완료 전에는 3단계 최종 완료·커밋으로 표시하지 않는다.

### 보정2 전체 결과 — 막힘, 추가 수정·커밋 없음

- p6s3_r2 전체Play1139/1140, 실패1·skip/inconclusive0, 시험956.9849108초/실행기978초다. compile/build/Edit/Play 모두 C#오류0·경고0, Edit747/747이다. 두 번째 보정 뒤 전체 게이트에 실패했으므로 사용자 규칙에 따라 3단계 제품/시험을 추가 수정하거나 커밋하지 않는다. HEAD46b03c6와 WIP를 보존한다.
- 실패: `HudTimerPlayTests.TheDemolishHint_IsTheLowestPriorityPrompt_AndTheHoldLabelIsAboveTheOthers`713행, 기대 `[E] 파편 줍기  (광석 +30)`, 실제 `[E] 파편 줍기  (광석 +0)`. XML은TestResults/p6s3_r2_play_results.xml, 로그는p6s3_r2_play.log다.
- root와 독립 검토2명이 소스로 원인을 확인했다. 이 시험은 Interactor를 비활성화하고 count2/옛 정수amount30만 reflection으로 넣는다(710~711,727~728행). 새 HUD가 읽는 typed `NearbyDebrisResources`는0으로 남는다. 실제 UpdateNearbyDebris는 count/int/pair를 함께 갱신한다. 따라서 이 합성 fixture의 새 pair 주입 누락이며, 용량 부족·실제 줍기·안내 우선순위가 원인인 것으로 표시하지 않는다. 기준을 유지한 준비 전환이 남았지만 보정 한도를 넘겨 적용하지 않았다.
- 기존 전행성100/100·정지10초0·건물/자원관통0, 기본30분 Playing/HQ1000·건물피해0·플레이어사망0을 유지했다. 이번 seed0의 무작위 운석 결과는 행성705/생성33·격추25·충돌4이며 난이도 목표 통과 근거로 사용하지 않는다. root가 최종 shots_p6s3_r2의 두 해상도 PNG도 직접 확인했다. 최종 Canvas차이는353012/629526화소(집중실행과 구분), scoped warm열림/닫힘 각각0B다.
- 새 재질 자동 의미값 변경은 없고 저장 설정은 schema32/inventory 정의의 의도 변경뿐이다. 자동 시험 씬은 실행기 종료 후 없어졌고 Unity도 종료됐다. 후속 단계의 독립성을 검토 중이며 4~6단계 완료로 표시하지 않는다.

## 4단계 — 독립 지도·나침반 (구현 중)

- 3단계는 추가 수정 없이 원본 C:/Unity/ProjectMeteor에 보존하고 `p6-step3-blocked-r2-backup` stash19f26a2d44ec3b70c3749222964bea817cd64c4f를 남긴 뒤 다시 적용했다. 옛 p5-step6-wip-backup도 보존했다. 실패 원인을 확인한 것으로 수정/통과를 대신하지 않는다.
- root와 독립3인이 clean2단계의 기존 천체/HQ/건물/시점/모달/시간 API만으로 지도 원문 전체가 성립함을 git show로 대조했다. 따라서 C:/Unity/ProjectMeteorP6Map, codex/phase6-map-independent를46b03c6에서 만들었다. 현재 branch에는 인벤토리 소스가 없다. I/핫바 연동은 후속 통합이며 완료 표시하지 않는다. 5단계 전체 경제/6단계 새 비용 난이도는3단계에 의존해 미실행이다.
- 계약 step4_contract.md를 먼저 작성했다. 실제 최신31 다음 마이그레이션32는 지도다. 미출시 인벤토리 WIP의32는 후속 통합 시 다음 번호로 옮겨야 하며, 출시된 지도32의 뜻을 바꾸지 않는다.
- 새 작업 트리 초기 가져오기와 기준 compile p6s4_base는 오류0/경고0,188초에 종료했다. 재질/설정의 의미 값 자동 변경은 없으며 ShaderGraphSettings.asset은 git diff상내용변경0이다. 이 기준 실행은 새 지도 제품의 검증이 아니다.
- root 공유 MapConfig/MapTypes/GM observer·모달frame·EventSystem/Settings/FakeInput/Map30 레이어부터 적용하고 순수 기하·UI·독립 시험을 나누어 작성 중이다. 지도는 비정지이며 소행성에서도 Planet.Axis를 북으로, 같은천체는 대원/다른천체·우주비행은 직선거리로 정했다. 아직4단계 제품 compile/build/전체Edit/Play/촬영은 미실행이다.

### 최초 게이트 전 교차 검토

- 제품/독립 시험 작성 뒤 공유 UI입력 module 누락, 정사영 앞반구 가시성, 방향 화살표·소행성 이름·지도 안 핵 경보, 삭제된 사용자/건물 표시의 수명, disabled controller 직접 호출, 먼 비행선 표시 범위를 실제 기존 API와 대조했다. 확인한 문제만 초기 구현에 반영하고 소유별로 다시 동결했다. 이 과정은 Unity 통과 증거가 아니며 실패 기준·표본·오차를 바꾸지 않았다.
- 기존 EventSystem이 bare 객체면 입력 module만 추가하고 기존 module은 보존한다. 지도는 전용 layer30의 충돌체 없는 SphereMeshBuilder 구와 궤도를 별도 RT로 그린다. 카메라의 지도 비트만 복구하며 RT 분리 후 해제한다. 정사영 앞면은 -camera.forward·radial로 판정한다. 거리는 float로 내리기 전에 double에서 반올림한다.
- 나침반은 현재 각도의 실제 중앙 안내 위치를 유지하며 HQ 아이콘을 위에 그린다. label/tick의 최종 가시성은 한 번만 반영해 가리지 않은 화면을 매 갱신 껐다 켜지 않는다. 지도 Pin은 정상 상태 재사용, 삭제된 사용자 Pin은 재사용하고 파괴된 건물 Pin은 제거한다. 아직 초기 게이트·할당·사진은 실행하지 않았다.
- 기존 패널 수12→13(Compass존재 추가)과 ShipPanel의 마지막 index 가정을 이름 조회로 바꿨다. 모든 기존 패널/여섯 해상도/겹침/정밀도 검사는 유지한다. P5Flow는 schema31→32/지도30번 레이어·RT1024만 추가하고 원래 준비금 없음/150W250O/1800초/원장을 유지한다. Play시험 assembly의 InputSystem 참조1개는 실제 Mouse→공유UI module 검사를 위해 추가했다.

### 최초 게이트와 원인 진단

- p6s4_initial compile0/0(31초), build0/0(31초), 전체Edit748/748(25.5280999초/실행기53초), 실제 release 스크립트 컴파일 포함 C#0/0이다. 새 순수21개가 포함됐고 실패·skip·inconclusive0이다. 의미 있는 저장 diff는 schema31→32/map 설정과 TagManager의Map30뿐이다. 자동 재생성의 프리팹/씬 ID·순서/공백은 복원했고 다른 재질·에셋은 canonical blob이 같았다.
- p6s4_initialcase 집중Play99/101(19.3120588초/실행기41초), 실패2·skip/inconclusive0, C#0/0이다. 새Play는observer/marker/대원보행11, 모달입력4, UI8이며 현재 UI2건만 실패했다. 아직 전체Play는 실행하지 않았다.
- 실패는 실제 Map/Compass 여섯 해상도 시험의 yMin2±0.1 기대에1.7425537, bare EventSystem의 실제 Mouse 클릭에 marker증가1 기대/0 관측이다. 허용치를 바꾸거나 manual ExecuteEvents로 실제 device 검사를 대체하지 않는다. 기존 실패/큐잉/대기/기준 그대로 로그만 추가한 p6s4_diag로 원인을 계측한다. 아직 보정1은 적용하지 않았다.
- 실제WASD 대원보행은 행성 x1/8/64 거리80.00241/79.99991/79.99986m, 남은거리 각0.00037m·평면이탈 최대0.00064m, 소행성x8 남은0.00015m·평면이탈0.00023m로 통과했다. 각11게임초, A*/순간이동/회피 없이 실제 입력이다.
- 촬영에 빈 검은 RT도 양성으로 오인할 수 없도록 모형ON/OFF/원복과 실제 지도 camera end-render를 검사했다. 1920×1080의 viewport/나침반/모형 화소차288854/2086/79070,3440×1440은512525/3295/140372, 양쪽 원복차0/nativeMapRenders4다. root가 초기1920PNG를 직접 열어 구·궤도·표식을 확인했고, 총 모델이 지도 우측을 가리는 실제 시각 결함도 발견했다. 보정1에서 기존 도구 시각 경로로 모달 중 손 무기만 숨기는 최소안을 검토하며 planeDistance를 무작정 늘리지 않는다.

- p6s4_diag는 원래2개 실패의 큐잉·대기·허용치·판정을 그대로 둔 logging 전용 실행으로0/2(1.053669초/실행기29초)다.1280×720/FOV80/plane1,canvas y5999.58545/scale0.001553888에서 실제 Compass localPosition(0,538)/anchored(0,-2)/rect640×20을 확인했다. 옛 absolute-world float 왕복은y1.742554/height20.11786, 실제 local TRS 계층 계산 preview는y2/height20이다. 이0.257px오차는 해당 월드float1ULP≈0.314Canvas단위 안이며 시험 측정 오차로 확정했다. 논리 Canvas 기하와 실제 native 픽셀 정밀도를 구분하고, ±0.1을 늘리지 않는다.
- 같은 진단에서 Mouse는 move/press/release 모두enabled=false, position/action0, module actions enabled/Waiting, ESfocus=true/AppFocus=false, runInBackground=true, 기본ResetAndDisableNonBackgroundDevices·PointersAndKeyboardsRespectGameViewFocus, actualCursor=None, lastHit=null이었다. 장치 입력 전달 전제의 실패이며 지도 이벤트 함수 결함으로 단정하지 않는다.
- 첫 보정은 실제 local corner→부모 local TRS로 Canvas기하를 측정하고0.25px 의도적 이동을 검출하는 양성 대조를 더하되 모든0.1/0.6/6해상도/겹침 기준을 유지한다. native Mouse 시험1건에만 InputSettings를 복제해 Dynamic/IgnoreFocus/모든 장치 GameView 전달을 적용하고 실제 장치·action·native hit를 검사한 뒤 원본/Mouse.current를 복원한다. 사진으로 확인한 손 무기 가림은 기존 GatheringController 시각 경로에 지도 열림 조건을 추가해 닫으면 복구한다. 아직 보정1 게이트는 미실행이다.

### 보정1 중간 게이트 — 전체Play 진행 중

- p6s4_r1 compile0/0(25초),build0/0(30초),전체Edit748/748(15.2668418초/실행기35초),release구성포함 C#0/0이다. p6s4_r1case 집중Play101/101(16.8537662초/실행기39초),실패·skip·inconclusive0이다. 최초2실패가 첫 보정 안에 통과했다. 제품 수정은 GatheringController의지도중손무기숨김2조건뿐이며 시험 한도·표본·허용치 완화가 없다.
- native Mouse 장치는enabled=true,위치/action(248.41,233.91),click0→1→0,정상module의lastHit=MapViewport로 관측됐다. 이는 InputSystem.AddDevice<Mouse>() 가상 장치 이벤트→보통 EventSystem.Update의 검증이며 사람이 물리 마우스를 조작한 검사는 아니다. 원본InputSettings와이전Mouse.current복구 단정을 포함했다.
- 여섯 해상도의 실제localTRS top2/height20과0.25px변위 검출이 통과했다. 원래world왕복의1.742554진단도 남겨 측정 대상/정밀도 차이를 구분했다. 구·궤도 ON/OFF 차79070/140372화소,원복차0·실제Maprender4회다. root가R1지도1920과채집도구숨김3440PNG를직접열어지도위모델가림해소를확인했다.
- 독립XML/로그·소스감사에서새Edit21/Play23개 포함,기존검사삭제·skip·오차완화0,meta13개N32/중복0,인벤토리소스혼입0을확인했다. 원래3WIP의tracked와untracked29개도백업과동일해R3수정없다. 현재전체Play p6s4_r1진행중이며아직최종통과·커밋으로표시하지않는다.

### 보정1 전체 결과 — 기존 성능 부하 준비1건 실패

- p6s4_r1 전체Play1141/1142(918.0208184초/실행기938초),실패1·skip/inconclusive0,compile/build/Edit/Play C#0/0이다. 신규 지도23개는 모두 통과했다. 기존 FinalPerformancePlayTests.GcAllocationSources_LoadWorld_ByDisablingOneSystemAtATime의ValidateLoadWorld746행에서60운석 기대/59관측으로 실패했으므로 아직4단계커밋하지않는다.
- 실패는 GC 표본 측정 시작 전 ResetState→Reseed→3실제프레임→Validate 순서다. Meteor/소행성/시뮬레이션/기존perf코드의2단계대비변경은0이다. 지도는 닫힌 전용world/camera/UI만 만들고 실제천체·운석·충돌체를 추가하지않음을 독립 검토했다. 로드/프레임시간의 간접 영향은 배제하지않는다.
- 실제 레이저4개가 활성인3가변프레임 동안 낮은450~1100m 부하운석을 요격할 수 있다. 같은 기존 파일의CPU측정은 이 문제 때문에2000~2200m를 쓰지만GC출처측정은그보정을쓰지않는다. 현재XML에는 종료 이유가 없어 격추로 확정하지 않고, 같은시드·위치·3프레임·60단정을 유지한Ended/Health/피해/delta 계측을 준비한다. 운석 수를59로내리거나실패회차를빼지않는다. 마지막 보정2는 원인확정 뒤에만 적용한다.

### 준비 프레임 계측 — 측정 전 레이저 격추 재현

- 첫 logging 패치의 지역 배열명 frames가 기존 측정 상수 frames와 충돌해 p6s4_perfdiag는 컴파일 단계에서 멈췄다. 진단 배열 이름만 고친 p6s4_perfdiag2는1/1통과(42.6891282초/실행기69초)했지만, 준비3프레임 dt0.06765579/0.03552891/0.00709330초·합0.110278초에서60개/최소HP25/레이저피해0이었다. 이 음성 결과를 원인 확정이나 실패 해결로 해석하지 않는다.
- 동일seed·60개·위치·HP·원래3프레임을 유지하고 그 구간에만 Time.captureDeltaTime=1/6초를 적용한 p6s4_perfdiag_slow는0/1(1.6664244초/실행기29초), 원래60기대/59관측으로 재현됐다. finally에서 원래 captureDeltaTime=0을 복구한 뒤 로그·Validate를 실행했으며 실제 GC 표본은 실패로 시작하지 않았다.
- frame1: 소형 index27 HP25→18.3333321, 레이저 누적피해6.66666698, 생존60. frame2: 같은 개체 HP-1.66666889, 누적피해26.66666794, 생존59·격추1. Ended도 게임초0.333333343에 같은 개체를 기록했고 지표충돌/소행성충돌/보호막흡수는 모두0이다. frame3은59를 유지했다. 따라서 느린 준비 프레임이 실제 전투를 진행시켜 검증 전에 부하를 훼손하는 경로를 확인했다. R1 전체 실행에는 Ended 계측이 없으므로 그 회차의 종료 이유까지 직접 관측했다고 쓰지 않는다.
- 마지막 보정2는 세계 구성 전에 시간을 정지하고 zero-delta 장벽 뒤 원래 구성·3정착프레임을 수행한 다음 finally에서 정상 시간을 복구하는 fixture 준비 변경으로 한정한다. 원래 운석 배치/체력/속도/60개·성능 warmup120/표본240·무기 동작은 바꾸지 않는다. 아직 보정2 게이트는 미실행이다.

### 보정2 — 준비 원자성만 수정

- FinalPerformancePlayTests 한 파일에서 시간을 보관→0→일반 zero-delta 장벽→원래 Reset/Build/Reset→원래3정착프레임→finally 원래 배율 복구로 바꿨다. 기존 ValidateLoadWorld의40건물/60운석·탐지·전력·마커 기준과 이후 warmup120/표본240/시스템별 측정을 유지했다. 진단/stress 코드는 제거했고 소스 diff는 ignored TestResults/p6s4_perfdiag_slow_diagnostic_source.diff에 보관했다.
- 추가 단정은 준비 중 delta/게임시계0, 동일60개체·Active·체력 불변이다. Advance(0)의 최초 float 재투영량은 허용치를 만들어 통과시키지 않고 로그만 남기며 이후2프레임 자세 동일성을 검사한다. 실제 baseline 후 시계 진행·레이저피해 양성으로 시간 복구/전투 활성도 확인한다. 측정 중 자연스럽게 죽는 운석을 보충·제외하거나 전체 구간60개 생존으로 강제하지 않는다.
- 보정2 compile부터 게이트를 다시 실행 중이다. 이 보정 뒤 추가 실패가 있으면 보정3 없이 미커밋/막힘으로 보고한다.
- 독립 런타임 검토는 실제 diff에서 준비 장벽/원래 구성과 기준 유지/시간 finally 복구/실제 전투 양성을 확인해 소스 승인했다. UI 별도 검토도 제품 결함·미설명 native asset 변경을 찾지 못했다. 이는 최종 시험 통과를 대신하지 않는다.
- p6s4_r2 compile0/0(24초), build0/0(29초), 전체Edit748/748(12.0765301초/실행기32초), 실제 release 컴파일 포함 C#0/0이다. 재생성의 프리팹/씬 ID·순서/공백만 복원했고 의도된 native diff는 GameConfig.map/schema32와 TagManager.Map30뿐이다. p6s4_r2case는 직전 실패 GC시험1개를 실행 중이다.
- p6s4_r2case는1/1(42.5206023초/실행기63초), 실패·skip/inconclusive0, C#0/0으로 통과했다. 준비60개/HP/게임시계/3개 dt0 프레임이 보존됐고 최초 float 재투영 최대0.00048828125m·이후 자세 exact 불변, 복원TimeScale1이다. baseline 실제 게임시간1.69028609758초·레이저피해72.94959244·종료시58개로, 정지한 시험으로 양성을 만든 것이 아님을 확인했다. 측정 전체에서60개가 살아 있다고 주장하지 않는다.
- 전체Play p6s4_r2(사진 shots_p6s4_r2)를 시작했다. 다른 프로젝트 Unity 겹침은 시작 전0이다. 아직 전체 최종 통과·커밋 전이다.

### 보정2 최종 결과 — 자동시험 통과, 시각 검토 막힘

- p6s4_r2 전체Play1142/1142(959.0499257초/실행기979초), 실패·skip·inconclusive0, compile/build/Edit/Play C#0/0이다. 전체Edit748/748(12.0765301초)이며 새Edit21/Play23개도 실제 포함됐다. FinalPerformance 소스 SHA256 D4D807AEDF4EE14A8CCF9EACBB8FED2CBECBDF44BE73791954110115E58DB98F로 compile 전후 동일하다.
- 전체 실행의 준비60개·HP 보존, 첫 float 재투영 최대0.00027295752079m·후속 exact, 복구Scale1이 통과했다. 실제 baseline 게임시간1.71825020295초/레이저피해75.10020448/종료58개로 자연 전투를 유지했다. 기존 전행성100/100·정지10초0·건물/자원관통0과 실제 입력30분 Playing/HQ1000·행성845/건물피해0·플레이어사망0도 통과했다. 이번 seed0 관측33생성/28격추/4충돌은 새 난이도 목표 검증이 아니다.
- 최종1920 촬영의 viewport/compass/geometry 차287792/2075/79070화소,3440은512525/3295/140372,양쪽 원복차0·nativeMapRenders4다. root가 실제PNG 두 장을 열어 도구 가림 해소와 실제 지도 렌더를 확인했다. 그러나 새 내부 가림을 발견했고 root·UI·런타임 독립 검토자가 소스와 열린/닫힌 지도 사진으로 확정했다.
- 미해결 결함: HudCompass.UpdateTarget이 HQ/표식 아이콘을 시야 끝에 clamp하지만 ReservePriorityLabels/Place/Clear는 아이콘 영역을 예약하지 않는다. HQ icon은 맨 위에 그려 사용자 표식0개여도 방위 글자를 가릴 수 있다. 최종사진에서 녹색HQ icon이065°의0,청록icon이#2 1639m×5의앞자리1을 가려639처럼 보인다. 지도닫힘사진에서도 발생해 우측목록을 면책으로 쓸 수 없다. 13패널 사각형 겹침0 시험은 이 내부 아이콘/문자 비가림을 검증하지 못했다.
- 앞선 소스/UI 승인은 이 부분을 놓쳐 철회했다. 임시 UI의 미감 문제가 아니라 방위/거리 가독성 결함이므로, 자동시험 pass를 단계 완료로 대신하지 않는다. 두 번째 보정 이후라 수정3·4단계커밋·main fast-forward를 하지 않고 막힘으로 남긴다. 기존 시험 삭제/완화/skip은 없다. 지도 안 HQ9m/플레이어/user0m 글자 겹침은 별도의 근접 투영 한계로 기록했다.
- 3단계 원본 코드와 자산은 추가 수정하지 않는다. 별도4작업트리의 WIP도 stash-u 백업 후 재적용해 남기고 최종 Report/Log만 원본 경로로 옮긴다. Unity 종료·임시시험씬 제거·재질/asset의 의도 외 의미 diff0을 확인했다. 5/6단계는3/5의 선행 의존으로 미실행이다.
- 마이그레이션 후속 조언 정정: 처음에는4커밋/전달을 예상해 지도32유지·인벤토리33을 제안했지만 현재3/4모두 미커밋이다. 실제 먼저 커밋하는 단계에32/다음33을 배정하고 두 그룹의 사용자 값을 모두 보존해야 하며, 이미 출시된 지도32는 없다.
- 별도4작업트리에서 stash push -u `p6-step4-blocked-r2-ui-backup`→해시e2ee210c1d790bf2e071cbce661d0791ef93c1f5로apply를 완료했다. 원본3백업19f26a2d44ec3b70c3749222964bea817cd64c4f/옛5차40838749e832cc42a5db5aa71f856520fe1d6788도 유지한다. 원본3소스/자산은 그대로이며 양쪽 WIP는 적용 상태다. main/codex branch HEAD 모두46b03c6,3/4커밋·병합·원격push0이다. 최종 문서만 원래Docs로 복사한다.
- 마지막 독립 감사도 XML/네CS로그/메타/최종 보고서와 백업을 재대조했다. 자동748/1142 전부통과와 시각 검토막힘을 분리했고, 원본의untracked Assets29개·지도의untracked 소스26개(전체27에는계약포함)와 tracked소스/자산이 각백업에 모두 일치했다. 최종 Report/Log/계약은 두 경로에 동일하게 저장했다. 추가제품수정·Unity재실행·커밋은 없다.

## 2026-11-02 재개 — 3단계 R1

- 사용자 최신 지시에 따라 재개했다. 시작 HEAD46b03c6, 원본의3단계·별도ProjectMeteorP6Map의4단계 분리, 백업19f26a2/e2ee210/40838749 존재와 두 프로젝트 Unity 종료를 확인했다. 각 백업 대비 소스·자산은 동일하며 원본 untracked Assets29개도 Git blob 단위로 일치했다. 백업 후 차이는 기존 최종 보고서·로그다. 별도 작업 트리·브랜치와 모든 stash는 보존한다.
- 재개 계약: 인벤토리32를 먼저 커밋한 뒤 지도33을 병합한다. 이번 재개에서 단계별 수정2회가 연속 실패하면 모든 후속 단계를 중지한다. 이전 실행 이력을 지우거나 그 실패를 통과로 바꾸지 않는다.
- HudTimerPlayTests의 기존 합성 준비는 파편 count/정수 amount만 설정하고 NearbyDebrisResources를 누락했다. 실제 생산 조회 이름은 CountNearbyDebris다. R1은 광석10/20의 실제 착지 파편2개를 생성하고 활성 여부를 바꾼 뒤 그 조회를 호출하도록 수정했다. count2·amount30·ResourceCost(0,30)를 함께 단정한다. 기존 `광석 +30`, 철거40%, 건조소·커서 안내 우선순위 기대값은 그대로다. 제품 코드와 HUD 문구는 변경하지 않았다.
- 독립 검토에서 SpawnItem의 즉시 착지·Debris.All 등록/해제·5m 반경·비활성 Interactor 직접 조회·월드 폐기 시 비활성 파편 정리를 확인했다. 인벤토리 전체 명세 대조에서도 확인된 누락은 없었다. 검토는 시험 통과를 대신하지 않는다.
- p6s3_resume_r1 compile은 C# 오류0·경고0, 종료코드0이다. build 및 전체 Edit/Play는 진행 중이며 아직 통과·커밋으로 표시하지 않는다.
- 재개 R1 최종: compile/build/Edit/Play C# 오류0·경고0. build87초, 전체Edit747/747(35.7145495초/실행기87초), 전체Play1140/1140(1077.5003925초/실행기1129초), 실패/skip/inconclusive0. 실제 출시 스크립트 컴파일과 기존 HudTimer 실패Passed를 XML/로그로 확인했다.
- 새1920/3440 실제Game 사진을 root와 독립 검토자가 열어30칸 가방·9핫바·250/150 숫자와 주변HUD 가독성을 확인했다. Canvas 차353012/629525화소, 가방199683/354840·핫바58081/103859화소다. UI갱신1000회 열린/닫힌 범위 각각0B·문구재작성0, 할당양성249856B다. 전체프레임 GC0 또는 사람이 물리 입력을 했다는 뜻은 아니다.
- build의19프리팹+Game씬 재생성은 독립 참조 대응 비교에서 ID/블록순서/공백만 달랐고 의미값 차이0이었다. Unity 종료 후 이 노이즈만 복원했다. 의도된 native 변경은 GameConfig.inventory/schema32와 아이템 Sprite/메타다. 임시시험씬은 실행기 종료 후 없고 diff --check도 통과했다.
- 기존 전행성100/100·정체/관통0과 실제입력30분 회귀가 통과했다. 이번30분은Playing/HQ1000·행성600/건물피해0·사망0이며, 아직 새 비용·토착 난이도 검증이 아니다. 별도Map폴더/브랜치·세 stash는 변경하지 않았다.
- 최종 독립 XML/로그 감사는 신규Edit20(Inventory19+modal layout1), 신규Play21(경제11+UI9+HudGather1), 기존HudTimer22개와출시컴파일Passed를확인했다. stage후새Sprite meta5개에서Unity행끝공백만정규화했으며GUID/수치/이미지는변경하지않았다. cached diff --check통과후SUL513ce49 `[6차-3단계] 아이템 인벤토리·핫바와 실제 파편 조회 HUD 회귀 수정`으로커밋,원본작업트리clean을확인했다.

## 2026-11-02 재개 — 4단계 통합 R1

- 최신 통합 계약은Phase6Notes/step4_contract.md 맨앞이다. 513ce49 위에 e2ee210의tracked source/TagManager변경만git apply --3way로가져오고신규소스/meta26개는백업untracked tree에서가져왔다. GameConfig.asset/문서는옛지도상태로덮지않았다. 별도Map작업트리/브랜치와stash는변경하지않았다.
- 12개공유파일에예상된병합충돌이발생했다. GameConfig/마이그레이션/GM/입력/Settings, Gather, HudLayout/View, 레이아웃·ImpactEta·P5흐름시험이다. 파일소유를분리해인벤토리32·실제Wallet/환불/핫바/None·공용EventSystem을보존하는방향으로해결중이다. 아직컴파일/테스트전이며병합완료로표시하지않는다.
- 나침반은눈금숫자/아이콘/거리3행으로분리하고중앙HP를아래로옮기는방식을택했다. 기존글자/거리기준을줄이지않고내부아이콘과모든문자영역교차를검사한다. 새배치기본/최소높이수치는MapConfig, 사용자저장높이는보존한다. 큰custom설정한계는별도로기록한다.
- 별도MapWIP의FinalPerformance 준비수정도변경으로가져왔다. 이전느린준비3프레임의실제레이저격추계측근거는위이력에남아있다. 생성전zero-delta장벽과원래3정착프레임만정지하고측정전finally로복구한다. 기존60운석/HP/배치/워밍업120·표본240과성능한도는유지하며실제시계/레이저피해재개를추가검사한다. 이를다시전체게이트에서확인한다.
- R1 병합동결: Inventory32/Map33·두그룹사용자값·Wallet/Starting/위치환불을보존했다. F10은두모달닫기→설정, M/I는가용성확인후상대모달닫기/drag취소, 동시입력은F10>M>I다. 비활성controller나탑승중I는다른유효모달을닫지않는다. 두held-click대기는OR하고시각숨김은열림상태만따라닫은뒤즉시원래도구를보인다.
- UI: compassHeight의저장기본20과사용자값은유지하며실제최소52를사용한다. 숫자20/아이콘12/거리16·간격2, HQ틀테두리2/안쪽userdot8, mapLabelHeight20을분리했다. 실제숫자·HQ거리preferredHeight가더크면그요구높이를쓴다. HP는기본top62/height60(글자30·바20·패딩4·간격2),글꼴24유지다. 기본14패널검사에맞춰옛배치golden만갱신하며화면경계/오차/비겹침기준은낮추지않았다.
- 방위눈금숫자는실제각도x에고정하고화면끝만clamp한다. 별도현재방위셀과충돌하는끝라벨만숨기고눈금선은원위치에남긴다. 아이콘밀도때문에숫자를숨기거나다른각도위치로밀지않는다. 0→100표식에서보이는눈금목록불변과현재방위/HQ거리·최소4눈금숫자를검사한다.
- 게이트전독립읽기에서새시험준비문제4건을수정했다: 우주선관성시험은실제X로기본감속보조를끈뒤원래>1m기준유지, 건설숫자+휠은기존동시순차처리를보존하며각프레임별검증, Rect.Contains의상한제외대신정확한경계포함비교, 겹친동색dot의화소대조는단일dot이아닌겹친그룹OFF/원복이다. 제품을잘못된시험기대에맞추거나기준을낮추지않았다.
- 새내부검사는6해상도/100표식/본부양쪽clamp/000·065·359방위/모달3상태에서활성Image×Text와Text×Text교차0,글자전체폭/높이,실제I슬롯과14패널을검사한다. 고의겹침양성대조와필수5해상도PNG(Map/닫힌Compass/가방Compass), 실제HQ틀/userdot·지도구/궤도화소ON/OFF/원복을추가했다. 기존.1/.6오차·GC양성/0할당·nativeMouse/렌더조건은보존했다.
- root와구현자외검토자는병합API/기하/수명/시험oracle에서추가확정결함을찾지못했다. p6s4_resume_r1 compile을시작했으며실제폰트·화소·전체게이트결과는아직대기중이다.
- p6s4_resume_r1 compile125초/build50초·C#0/0, 전체Edit774/774(25.7425611초/실행기60초)·실패/skip/inconclusive0이다. 실제StandaloneWindows64 출시스크립트컴파일과31/32→33 양쪽설정보존이포함됐다. p6s4_resume_r1focus로지도/인벤토리/HudTimer/레이아웃Play와5해상도촬영을시작했다. 전체Play는아직미실행이다.
- 최종생산9파일해시재검토에서HudCompass의승인된tick6줄변경외추가차이0을확인했다. build native재검토는19프리팹+Game씬의ID/참조대응의미차이0·root prefab ID불변, mat차이0이다. GameConfig는map블록제외/schema33→32역변환시HEAD원문과완전히동일하고TagManager.Map은정확히layer30이다. 의도외의미변경은없다.

### 통합 R1 집중 시험 실패와 경계 계측

- p6s4_resume_r1focus는 74/75(25.3817628초), C# 오류/경고0, skip/inconclusive0이다. 실패는 새 100표식/6해상도 시험의 같은 본부 위치 HQ/user icon x일치 단정이다. 원래 기대/표본/허용치 .1은 그대로 유지한다. 전체Play는 아직 실행하지 않았다.
- logging만 추가한 p6s4_resume_diag와 p6s4_resume_diag_unit도 같은 단정에서 실패했다. 후자는 실제 제품과 동일하게 double radial을 단위화한 뒤 float up으로 투영했다. 1280×720/map열림에서 heading90.17816, HQ bearing270.178131/delta+179.999969/icon+314, 같은 위치의 정규화된 user pin bearing270.178162/delta-180/icon-314를 기록했다. 동일 observer/camera에서 발생하므로 카메라 교체나 모달 차이가 아니다. float 정규화 차이가 정확히 뒤쪽 ±180 표시 분기 양쪽으로 갈리는 제품 경계 결함이다.
- 진단은 보정 시도가 아닌 계측이며 통과로 표시하지 않는다. 원래 R1 시험 SHA256 12526E780FF72154DB85BFD8F2002DCD0BE26990F5949CB08590556632A08543을 보관/복원했고 계측 diff는 TestResults/p6s4_resume_seam_diagnostic_source.diff다. 마지막 보정 R2는 이 원인에 한정하며 실패하면 후속5/6단계도 중지한다.
- R1 집중 실행에서 필수5해상도 지도/닫힌나침반/인벤토리 사진15장은 생성되었다. 독립 육안 검토에서 이전065°/거리 앞자리 가림이 해소됐지만 실패 시험의 남은 해상도/모달/경계 조건까지 통과했다고 주장하지 않는다. 행성 전체 지구본에서 가까운100표식의 직접 라벨은 함께 투영되어 겹칠 수 있고 우측목록으로 구분한다. 나침반 내부의 비겹침 조건과 이 지도 표면 라벨 한계를 구별한다.

### 통합 R2 — 표시 분기 안정화

- 원인 계측에 맞춰 HudCompass.UpdateTarget의 표시 상대각만 보정한다. GameConfig.map.compassRearSeamDegrees 기본 .001° 안의 시야 밖 후방 방향은 -180°로 통일한다. 기본640px/FOV180에서 .001°의 연속각 차이는0.00356px이며 실제 거리·방위 계산을 바꾸지 않는다. 0은보정OFF, 음수/비유한값은기본fallback, 양수는MapConfig 기술상한1°로표시만제한한다. FOV360은해당방향이시야안이므로보정하지않는다. 저장custom값은덮지않는다.
- 미출시지도마이그레이션33에새field를포함하고현재의도된GameConfig.asset map블록에 .001을명시한다. 인벤토리32·나머지map사용자값보존. 같은본부위치원래실패표본/100표식/모달/6해상도/.1오차단정은그대로다. 후방범위안/밖·0OFF·FOV360과설정보존회귀를추가한다. R2는마지막보정이며게이트실패시다음단계없이중지한다.

- 통합R2 compile59초/build48초 C#0/0. 독립검토에서새후방실제HUD회귀/기존100표식후반부·설정보존시험에확정문제없음. native재감사도19프리팹+Game의의미차이0, GameConfig는schema33/map37행만추가되어기존인벤토리·경제필드원문보존, Map layer30이다. 전체Edit/출시컴파일을실행중이다.

- 통합R2 전체Edit774/774(18.889초/실행기58초)·실제출시컴파일포함C#0/0, 집중Play76/76(25.8101837초/실행기71초)·skip/inconclusive0. 원래100표식6해상도3모달/아이콘×글자·글자×글자0/본부양끝/000·065·359/사용자높이/고의겹침검출과새rear seam경계회귀를포함했다. 전체Play p6s4_resume_r2를시작했고사전Unity겹침0이다. 아직최종통과나커밋으로표시하지않는다.

- 독립UI검토자가최신focus15사진을모두직접열어나침반숫자/거리읽힘과가방·핫바패널비겹침을확인했다. root도필수5해상도를각각열었다. 720p의작은거리폰트, 밀집Map표면라벨중첩, 일반1인칭총모형의핫바오른쪽끝/프롬프트가림은별도한계로Report에기록했다. 총모형위치/크기및CameraSpace HUD깊이는기존값이며Map/I에서는모형이숨겨진다. 새나침반내부0교차결과를화면전체모형무가림으로확대하지않는다.

### 통합 R2 최종 통과

- p6s4_resume_r2 전체Edit774/774(18.8890862초/실행기58초), 전체Play1170/1170(1048.1779207초/실행기1093초), 실패/skip/inconclusive0. compile/build/Edit/Play C# 오류0·경고0이며 실제비개발Player 스크립트컴파일Passed다. 집중76/76도원래실패표본과추가후방경계회귀를포함했다.
- 전행성100/100도달·정지10초0·건물/자원관통0. 기존실제입력30분은Playing/HQ1000·행성595/건물피해0·플레이어사망0, 자연seed0 운석33생성/29격추/4충돌이다. 아직새비용/토착난이도결과가아니다.
- root와독립UI검토는최신focus15장(필수5해상도×3화면)을확인했다. 신규meta13개N32/중복0·충돌표시0, 원R1 UI시험SHA12526E78...보존, 별도Map tracked/untracked27파일과세stash해시불변을독립감사했다. Unity종료후의미차이0인19프리팹+Game 재생성노이즈만복원했으며임시InitTestScene없음, 의도native설정은map/schema33·Map30뿐이다.

- 독립최종감사도Full1170/Edit774/출시컴파일/네CS0/0·Map30·HudTimer기존실패Passed·Nav100·실제30분원장을확인했다. SUL31b2088 `[6차-4단계] 지도·나침반과 인벤토리 통합 및 표시 경계 수정`으로커밋하고원본clean확인. 다음5단계는step5_contract.md의실제입력10분baseline측정부터시작한다.

- 5단계 baseline 제품값을 바꾸기 전 실제 Game 600초 측정 코드를 추가했다. 독립 소스 검토에서 배수 변경 입력이 있는 프레임의 종료 경계 계산을 다음 배수까지 포함하도록 보정했다. p6s5_baseline_r1 compile C# 오류/경고0(26초), 이어 동일 태그 집중Play 측정 실행 중. 아직 실측 가격/밸런스 완료 결과는 없다.

- baseline R1은162.374927초, Ore F2/D7(97;103)/100 선택 직후 no_nav_path를 기록했다. 실제선택거리1.672659m, ore1.1+nav agent.5+clearance.1=1.7m여서 출발점이보수경로반경 안에있다는 점을 소스/CSV로 독립확인했다. 직전wood101의정지후stand_error.385924m가있으며, 봇입력gain3을moveSpeed8이 다시곱해목표속도gain24가되는 접근제어가원인후보다. R1 원본은600초까지실패대기로보존하며이양을가격산정에쓰지않는다. 아직R2수정/실행전이며두번째실패면후속작업전체를중단한다.

- R1 종료: Play0/1, 실패no_nav_path·skip0, 시험387.73초/실행기409초, C#0/0. 600.000000초/43영수증/순수140W360O/초기150W250O→현재290W610O/기타입출금·사망0이다. 실패후정지중에도로컬재투영누적walk_m이늘어나므로정확한명령보행거리로해석하지않는다. 실행소스2개를해당태그CSV폴더에보존했다. R2는실제목표속도3*(거리-.04)m/s를moveSpeed로나눠입력하는감속교정과정지전후속도/여유계측만허용한다. 반경·선정·도착.1·600초/영수증조건은불변이다.

- R2 최소diff를 구현자와 다른 root가 직접 대조했다. 입력 m/s 환산과읽기진단만변경, 기존Balance시험 SHA6D977FBD...불변, Bot SHA5A117FFB...다. p6s5_baseline_r2 compile C#0/0(85초), 현재같은기본Game600초집중Play진행중이다.

- baseline R2 집중Play1/1통과(621.35초/실행기706초), CS0/0, 실제600.000000초/순수440W1300O/152영수증/초기150W250O→590W1550O/기타입출금·사망0. 원본CSV와실행소스2개보존. q217/F10.85, 새starter250W434O, 새포탑217W651O 계산. 원본실패는수입평균에서섞지않는다.
- 제품구현: GameConfig의실측가격·새이벤트범위/시간가중치·보호막80m, migration34의옛costpair/custom시간·가중치보존, WireMath3인자의정확정수올림과WireService단일가격경로를작성했다. 아직compile/build/출시/전체시험전이다. 새T3의17자원칸이최대이며기본37칸이내다.
- 기존시험변경사유(root소유): Inventory/Map은32·33단계번호와모든사용자값불변검사를유지하고누적최신번호/적용횟수만34기준으로갱신. SpaceshipConfig의250/100가격golden은2713/1085로, NukeModel의600설치비golden은6510으로명세상밸런스변경만반영했다. 물리·모델·단정정밀도는불변이다.

- 5단계 정적 독립검토: 비용의 포화 순서 반례 `WireMath.Cost(53687093675,25,1)`에서107374183이던 계산을 최종가격에서만포화해107374188로수정했다. 신규 운석 lateWeightMultiplier는 구 .asset에필드가없을때기본1로만들어질위험을 -1 누락표식/34단계초기화로막고 명시0/1/custom을보존한다. 실제native에셋이행회귀를추가하며 아직실행전이다.
- 기존 비용 회귀는 새 독립 golden으로 갱신하고 구매 자체가목적이아닌미리보기/우주선·핵효과 fixture만해당실제구매액을준비했다. 전체TestWorld기본잔액/용량을늘리지않는다. LaunchPad/송수신미리보기/방어메뉴·wire·nuke가해당한다. Demolish의16시설환불은각표본잔액0에서시작해이전표본누적이37칸을차지하지않도록했다(용량초과환불·바닥드롭은별도Inventory회귀유지).
- 업그레이드/철거의기존제품반올림은나무·광석각각ToEven이다. 새홀수가격에서합계에한번반올림한옛시험식이달라지는부분은각성분의독립golden으로갱신하고원래쌍검사도유지했다. ResourceCost의정확1:4:12반올림회귀는기존60/240/720나눠떨어지는fixture를명시해모든단정을유지한다. 새217/434등실제비용은별도수치golden으로확인한다.
- 새starter는4시설을즉시설치할수없으므로HeadquartersStartup의2추출기+2포탑+4전선/전력80·24시험은옛경제설정을명시한actualGamefixture로정직하게이름을바꿨다. 원본설정JSON은TearDown에서복원한다. 신규기본starter의T1+전선3개지불가능/실제입력T1·포탑구매검증은별개유지한다.
- ShieldGenerator의관통전상태·자전히치대조군·겹친돔순서·사격통과4기하회귀는원30mfixture를명시하여샘플과오차를보존했다. 첫실제기본흡수시험은80m돔/160m표시,같은47.5m외부낙하거리에서검사한다. 나머지기본성능·실제Update자전흡수는80m를사용한다.

- p6s5_rules_r1 compile38초/build42초 C#오류0·경고0. GameConfig.asset 실제diff는schema33→34·명세가격·운석event9필드/시간gate·late배율.5/1/3·보호막80·전선배율217·HQ수리뿐이다. 새가격/배율의native저장이확인됐으며전체Edit819/819(18.66초/실행기45초),skip/inconclusive0·출시구성StandaloneWindows64실제스크립트컴파일Passed/C#0/0다.
- 독립사전검토로직렬화YAMLgolden/캐시전선11W·all-affordable준비금/추출기old60/20cache sequence를그대로의도로수정했다. 소행성moving-dome의±60m원표본은80m돔에서음성표본이없어지므로해당2케이스만30mfixture를명시해양·음성개수와오차를보존한다. 실제80m양성·경계검사는별도다.
- 실제30분Flow는새비용을실제채집으로벌면서7시설을차례로설치·연결한다. 가격원장golden868W2387O(첫4시설)/1628W4557O(총7시설)를독립합산했고8건물·7전선/1800±.002초/벽시계Timeout300000/도착·조준·설치오차/8침공시도는유지했다. 공용봇재사용중기존walk4500·hold180·stream20프레임상한을defenseProfile전용으로명시보존했다. 4~6분가격검증은기존R2봇정책OFF profile그대로이며차이를독립diff검토했다. 아직Flow/실제구매실행전이다.

- 전체Play R1 실행중독립원문대조로파생비용gap확정: 기존반올림식을새설치비에적용한것은‘다른모든비용총점×F올림’과다르다(T1Lv2 390/정답391,T3Lv2 4687/4688,HQ1HP 2/22). 기존자체계약해석을정정하고Config의옛계산기준·배율/이행eligible기록→기존EnergyMath/HealthMath→최종총점·나무올림을준비한다. Wallet/UpgradeSpent/환불은재사용하며현재실행중소스는건드리지않았다. 초안은TestResults/p6s5_derived_draft뿐이다.
- Play R1중actual포탑구매조건313.039031초/220W660O와실제지불기록을확인했으나최종XML판정은대기중. 반면30분Flow는189.5625초no_nav_path,nav안전반경안.154097m/속도8m/s기록으로중단됐다. R1원본CSV/소스zip/전체diff를보존하고방어프로필관성추종의원인을분석중이다. 사용자기준/반경/원자결제/30분한도완화없음.

### 새 규칙 R1 전체 결과와 마지막 보정 R2

- `p6s5_rules_r1` 전체 Play는 1146/1174, 실패 28, skip/inconclusive 0이다. 시험 1641.4208129초, 실행기 1671초, C# 오류·경고 0. 원본 XML/로그와 `TestResults/p6s5_rules_r1_evidence`의 실행 소스·diff·SHA를 보존했다. 이 결과로 5단계를 완료하거나 커밋하지 않는다.
- 새 기본값의 실제 600초 채집은 440W/1300O, 152영수증으로 통과했다. starter250W/434O→690W/1734O, 기타 유입·사망 0, 플레이어100/HQ1000/행성1000. T1와 유료 HQ 전선을 설치한 뒤 같은 채집 정책으로 포탑 자원을 모으는 별도 시험도 통과했고 최초 충족 313.039031초, 실제 설치 결제217W/651O를 확인했다.
- 28건에는 옛 가격의 준비금·전선/잔고 golden, 80m로 음성 표본이 사라진 옛 30m 기하 fixture, 실제 HUD 최장 제목 폭423.486>404px, 힙 양성 대조131072<153600B, 자동 방어 행동의 `no_nav_path`가 포함된다. 전체 세계의 기본 잔액/인벤토리 용량을 늘리지 않고 각 비용과 무관한 fixture만 실제 필요한 비용을 준비한다. 기하 시험은 기존 30m 배치와 표본·판정 기준을 유지하고 실제 80m 검사는 별도로 유지한다.
- R2 파생 가격: `DerivedPriceConfig`의 옛 계산 기준과217/20배율 → 기존 EnergyMath/HealthMath로 옛 실제 결제 쌍 → 총점·나무를 각각 올림, 광석은 차액으로 계산한다. 기존 Wallet·원자결제·UpgradeSpent·환불 경로를 재사용한다. T1Lv2=131/260, T3Lv2=1563/3125, HQ1HP=11/11. 이전 가격이 사용자 변경값인지 migration34를 적용하기 전에 기록하고, 새 기본 가격과 우연히 일치하는 옛 사용자 가격도 보존한다. fresh CreateInstance와 저장된 구 에셋의 구분은 native import 시험으로 검증할 예정이며 아직 통과라고 쓰지 않는다.
- R2 자동 행동: 방어 프로필만 관성 속도/목표 방향 오차가1°를 넘으면 정지→정렬→이동하고 장애물 여유3m 이내는 .03125게임초 입력으로 움직인다. 기존 4500보행/180hold/20stream 프레임 한도, 10초 순진행, 실제 nav 반경과 .1m 정지 기준은 유지한다. 실패의 source가 마지막 경로 선분에서1.4085m 옆으로 벗어났고 나무 안전반경 안으로 .154096m 들어갔음을 원본 CSV에서 확인했다. 관성 회전 중 거친 .25초/2m 입력이 선분을 벗어나는 경로가 소스와 맞지만, 과거 모든 틱의 실제 회전값은 기록되지 않아 그 수치까지 직접 관측했다고 주장하지 않는다. R2에는 실패 직전 실제 입력·속도·회전·경로 설치 위치 계측을 추가한다. 가격용 채집 프로필은 변경하지 않는다.
- 마지막 R2를 위해 root가 만든 R1 GameConfig.asset만 검토·증거 보존 후 HEAD의 schema33으로 복원했다. build가 원래 옛 기본 가격으로 migration34의 사용자 값 보존 여부를 결정하도록 하기 위함이다. 3/4단계 커밋, 별도 Map 작업 트리와 stash는 보존한다. R2 실패 시 추가 보정·5단계 커밋·6단계 진행 없이 중단한다.

- R2 UI: 운석 이벤트 최장 제목의26px 글자가423.486px로404px 상자를 넘은 실제 결함에 대응해 새 `hud.waveFontSize=24`를 설정에 추가했다. 상자430×92/문자404×80·두 줄·모든 기존 문자열/폭·높이 단정은 유지한다. 1KB 할당 양성 대조의 기존 준비는 최대240바이트 배열까지만 포함한다. 빈 칸 재사용이 누락 양성의 원인이라는 설명은 소스 기반 추론이며, R2는 같은1KB 크기의 살아있는 준비 객체를 측정 밖에서 보유하고 GC 변화/실제 증가량을 기록한 뒤 기존200×1024 표본·150KiB 문턱·정상1000×3/0B를 그대로 검사한다. 카메라 촬영은80m 돔 밖으로 옮기고 같은 표적·방어 종류·흡수/체력 조건을 유지한다.

### 마지막 R2 결과 — 5단계 막힘 / 전체 작업 중단

- `p6s5_rules_r2`: compile32초/build28초 C# 오류0·경고0. 전체 Edit864/865, 실패1·skip/inconclusive0, 시험25.8244531초/실행기44초다. 실제 비개발 StandaloneWindows64 스크립트 컴파일은 Passed이며 compile/build/edit 전부 C#0/0이다.
- 유일한 실패는 `GameConfigMigrationTests.TheAssetFile_ActuallyContainsTheNewValues`, 소스730행이다. 기존 정규식은 `hud:` 바로 다음에 `shieldListMaxLines: 4`를 요구한다. 실제 에셋503~505행에는 root가 이번에 추가한 `waveFontSize: 24`가 그 사이에 저장됐다. 새 설정 필드를 파일 검사식에 반영하지 않은 누락이며 실제 설정 값이 지워진 현상은 아니다. root의 사전 검토에서 이 연관 검사를 놓쳤다.
- 사용자의 두 번째 보정 실패 시 중단 규칙을 적용한다. 이 작은 검사 누락도 보정3으로 고치지 않고, R2 Play/스크린샷 재촬영/5단계 커밋/6단계를 실행하지 않았다. R1의28실패가 R2에서 해결됐다고 표시하지 않는다. WIP와 R1/R2 로그·XML·소스 zip·SHA를 그대로 남긴다. 실패 요약은 `TestResults/p6s5_rules_r2_failure_summary.json`이다.
- 추가한 파생 가격 경계11/11, 실제 native origin27/27, 신규 균형 Edit41/41·경계12/12가 통과했다. native 구0/33 에셋 이행·옛custom==새default17종·명시custom그룹·재임포트/idempotence는 실제 실행으로 확인했다. 실제GameConfig의17종이 enabled이고 사용자 인벤토리·지도 그룹을 보존한 결과는 독립 에셋 감사에 따로 남긴다.
- 고정seed20261102·12000표본 운석 이벤트: 첫 지연 평균900.635113초, 다음 간격897.097446초. 600~1200초를100초씩 나눈 첫 분포1959/1977/2015/2062/2029/1958, 다음2068/2048/2022/1884/2005/1973, 개수1/2/3 분포3950/3945/4105. 전 표본 범위/개수·원래 통계 한도를 통과했다.
- R2 build 후와 Edit 후 GameConfig SHA256은 모두 cfee7e80a12a2a21d2c53d9b48193306df7970ed88e37d8f517c2c10c3fdeaa1이다. 시험이 저장 설정을 바꿔 실패한 것이 아니다. 실행소스는 `TestResults/p6s5_rules_r2_evidence`에 보관했다. 이후 작업은 이 중단 보고와 읽기 감사만 한다.
- 남은 검증: 정규식이 새 필드를 포함해 기존 모든 값과 함께 검사하도록 수정된 상태의 전체 게이트, R2 실제 HUD24px·양성할당 준비·수리/업그레이드 실제결제·자동방어 봇30분·80m촬영. 이것들은 현재 소스 수정만 되어 있고 아직 Play에서 검증되지 않았다. 6단계 토착 생물 원인·3정책 난이도·성능은 모두 미실행이다.

- 최종 독립 감사: R2 단일 정규식 실패/출시 스크립트 Passed/분포12000 수치가 XML·로그와 일치한다. 별도Map tracked 소스·자산과 untracked27개 blob은 e2ee210에 그대로 일치하며, 기존 보고 문서 차이만 유지한다. 모든 stash·SUL3/4커밋은 보존했고 Unity0, 임시시험씬·임포트probe0이다.
- R2 native 의미 감사는 object ID의 참조 대응을 포함해19프리팹+Game의 속성·연결 차이0을 확인했다. 이20개 자동 ID/공백 노이즈만 built_native_assets.zip/SHA 보존 후 HEAD로 복원했다. ShieldGenerator의 실제 Dome60→160과 GameConfig의 의도된 schema34·가격·17개계산기준·waveFontSize24는 WIP로 유지한다. 인벤토리·지도 설정은 HEAD와 동일, 재질·PrefabCatalog diff0, 예상외 의미 변경0이다. 5단계 소스/시험은 R2 검증 이후 추가 수정하지 않았다.

## 2026-11-02 두 번째 재개 — 5단계 마무리 R1

- 최신 사용자 지시로 다시 시작한다. HEAD31b2088, 미커밋5단계 WIP·schema34·보호막80m, Map 작업 트리/브랜치와19f26a2·e2ee210·40838749를 확인했다. 두 프로젝트 Unity 실행0, Unity6000.3.14f1이다. 기존 WIP는 지우거나 되돌리지 않는다.
- 최신 중단 규칙: 같은 원인의 실패를 두 번 고쳐도 해결되지 않으면 중단한다. 서로 다른 원인은 계속 해결하되 한 단계 최대4회 수정한다. 이전 실패 이력은 그대로 보존하고 이번 재개 수정 회차와 원인별 이력을 구분한다. 5단계 커밋 전에6단계 구현,6단계 커밋 전에7단계 구현은 하지 않는다.
- 재개 수정1은 GameConfigMigrationTests730의HUD 정규식에 `waveFontSize: 24` 한 줄을 명시적으로 추가한다. 기존 shieldListMaxLines부터 statusBackgroundAlpha까지 모든 값과 순서 검사를 그대로 유지한다. 생산 코드·설정·기존 오차/성능/표본 수는 바꾸지 않는다. 이전 R2의 미검증 Play 수정은 이번 전체 게이트에서 확인한다.
- 실행 태그는 `p6s5_finish_r1`, 사진 폴더는 `TestResults/shots_p6s5_finish_r1`이다. 실제 새600초 채집·포탑 구매4~6분·80m돔·운석분포/수리·업그레이드와 기존 전체 회귀/출시컴파일을 포함한다. 아직 재실행 완료로 표시하지 않는다.

- `p6s5_finish_r1` compile117초/build49초 C#0/0, 전체Edit865/865(33.1879248초/실행기61초), 실패·skip/inconclusive0. 기존HUD파일검사와 실제출시스크립트컴파일이통과했다. build 후GameConfig SHA는이전R2의cfee7e80...와동일하며원본사용자값을다시쓰지않았다. 그래픽전체Play와shots_p6s5_finish_r1 촬영진행중이며아직전체완료/커밋으로표시하지않는다.

- 진행 중 실제 방어 CSV: 이전189.5625초의 `no_nav_path`를 지나 실제 포탑1대와 전선을 결제했지만,420초에서 `simulation_time_was_capped`가 발생했다. 당시 프레임은0.40625게임초/8배/24스텝/하위스텝0.016927083954초다. 독립 재계산에서도 남은 실제시간13/256초를 제품의 기존5% 분할 여유가3조각으로 나누므로 같은 값이 나온다. EffectiveMultiplier8·DroppedSeconds0이어서 실제 시간 누락은 아니다. 분 단위 경계를 맞추는 봇이 strict1/60초 검사와 맞지 않는 캡처를 요청한 별도 원인이다. 전체Play 종료 전에는 실행 소스를 수정하지 않는다.
- 재개 수정2 예정: 분/종료 경계로 캡처가 짧아지는 경우만 기존MoveCapture1/256초 이하로 추가 분할한다. 기존1/60초·무손실 검사, 실제600/1800초, 모든 입력/잔고/경로 기준과300초 실행 제한을 유지한다. Flow 마지막 대기에도 동일 원칙을 적용한다. 제품의5% 분할 정책은 바꾸지 않는다. 이 수정의 검증 결과는 아직 없다.

### 재개 R1 전체 결과와 원인별 후속 확인

- 전체Play는1192개 중1189Passed/3Failed, skip·inconclusive0, 시험2705.6626912초/실행기2741초다. compile/build/edit/play C# 오류·경고0. 이전28개 실패 이름을 대조해27개가Passed이고, Flow만 새로운 경계 시간 원인으로Failed였다. 새 실패2개는 지면 GC 양성 대조147456B<153600B, 실제1배 루프 비교의 보호막988.666687 대989다. 원본XML·로그·`p6s5_finish_r1_failures.json`을 보존한다.
- 새 기본600초 채집은440W1300O/152회, 시작250W434O→690W1734O, 별도지급·사망·손실0이다. 실제 추출기와28.634733m 전선22W 결제 뒤 남은11W0O에서 포탑 가격을 모으기까지313.039030663203초, 순수수입220W660O다. 이동·복귀·실제 포탑 결제까지355.593718초/잔액14W9O이며600초 측정과 구매3개Balance 시험이모두Passed다.
- 기존 실제수리·업그레이드/원자결제/잔고·기하 fixture/HUD최장제목은통과했다. 24px최장4제목폭361.1/348.1/210.4/158.5px, 높이57.2px로404×80내다. DevHud4상태의200×1024B 양성대조274432/270336/270336/270336B, 정상1000회0B·문자열재작성0이며측정중GC0회다. 다른Grid시험은같은1KB준비가아직없어양성대조에서실패했고, 정상surface1000회 측정까지도달하지않았다. 이를제품GC0통과로표시하지않는다.
- 80m 실드 판정과촬영을확인했다. 별도접촉표본82.5000m=80+운석2.5m/HP400→280, 실제Update 흡수는지표충돌보다0.835초빠르고지표충돌·파편0이다. `shots_p6s5_finish_r1/18_defense_overview.png`는카메라202.1m로80m돔전체바깥윤곽,19는안쪽시설근접,20은흡수후375/400와밝아진돔이다.52는실드3기/최저35%HUD상태사진이며형상증거는아니다.02는새가격17줄메뉴증거이고붉은ghost라유효배치증거로쓰지않는다. 다섯해상도나침반의아이콘가림0은유지됐고권총의핫바8/9가림은미수정7단계대상으로남는다.
- 재개R2 첫 적용은실행종료후3개시험파일의경계캡처수정이다. `CaptureWithinBoundary`는경계에서만기존1/256초로세분화하고, 실제.40625초표본의13프레임정확합과24576개게임/실시간잔여×배율1/8/64회귀를추가했다. 제품수치·5%정책·기존한도는변경없다. compile88초C#0/0후 `p6s5_finish_r2flow`로Flow와경계시험집중실행중이다.
- 보호막 차이는회복20/60의한틱과맞고, 기존Meteor/Shield가모두Update order0인데중앙루프는Meteor→Shield순서다. 원인확정을위해hit프레임의공개타이머·체력을비교할계획이며아직제품순서를변경하거나동일원인확정실측을주장하지않는다. 미완료3건이있으므로5단계커밋/6·7단계구현은아직하지않는다.

### 재개 R2 집중 확인 / R3·R4 입력 비용 보정

- `p6s5_finish_r2flow`: 경계24,576표본 통과, 실제 방어도420초를 통과했다. 다만 원래Timeout300000ms에 걸려 시험300.255814초/게임888.40625초/9069Tick에서 종료됐다. Playing/HQ1000/사망0, 채집720W1960O이며 세 번째 포탑 재료를 마련하고 돌아오는 중이었다. 경계 원인이 재발한 것이 아니라 실행 시간 제한 실패다. 이 실행의 총2개 중1Passed/1Failed, skip0, 시험302.1904555초/실행기324초다.
- `p6s5_finish_r2diag`: 29개 중28Passed/1Failed,4.1117977초/실행기36초, C#0/0. Grid의공용1KB준비후양성274432B·정상surface1000회0B·재질/마스크/생성수동일검사가통과했다. 기존153600B기준과200×1024표본은유지했다. DevHud와Grid는같은힙준비원인으로분류하며제품할당변화로해석하지않는다.
- 같은진단실행에서실제보호막피격프레임458/497을양쪽경로에서관측했다. Legacy는PlayTime7.650000398978591/8.300000432878733초에HP985/980·SinceHit0,driver는같은프레임·시각·HP에서SinceHit0.0166666675였다. 이는선행추측이아니라실제순서차이의확정근거다. ShieldGenerator에DefaultExecutionOrder(1)를주어Meteor0뒤/Transmission3앞을명시했다. 회복식·체력·반경은바꾸지않았고기존RealLoop단정전체에실제hit표본>0/양쪽타이머한틱/프레임·카운터·HP동일을추가했다.
- 실행비용원인분해: R2의fine직진174.3125게임초,실제brake/turn32.15625초였다. 명목캡처로나눈fine5578프레임상당은9069Tick의61.5%지만, 전체렌더프레임실측과구분한다. R3부터Tick범위와전체Time.frameCount차이를별도CSV열로기록한다. 프레임수감소가300초통과를보장한다고쓰지않는다.
- R3는정렬된직진만waypoint남은거리절반·현재Nav장애물여유절반내에서binary캡처를고른다. near≤3m는최대1/64,far는기존1/32,여유가없으면기존1/256이며brake/turn1도·기존12도입력상한은유지했다. 각실제Before→After호구간을동일agent/clearance의ClearArc로검사하고사망·부활이동은별도분리했다. 순수2112조합을추가했고기존.1m도착·10초진행·4500/180/20프레임한도·1800게임초·300000ms는불변이다. 가격용600초프로필에는적용하지않는다.
- `p6s5_finish_r3` compile57초C#0/0, `p6s5_finish_r3focus`92개중91Passed/1Failed,시험315.7365319초/실행기358초다. 보호막·시간배속32개·Grid·DevHud·두캡처회귀는통과했고유일한실패는Flow의Timeout300.395194초다. 실제1097.375게임초/7566Tick/7766전체프레임,채집900W2410O,포탑3대와T1·전선4개완료/총건물5개,본부1000·사망0·실제이동구간검사실패0이다. Timeout원인첫보정으로진행구간이늘었지만기준을충족하지못했다.
- R4는같은Timeout원인의두번째이자마지막보정이다. 완전정지·Move0에서만full-yaw마우스입력후다음관측의1도가드를유지한다. fast프로필의조준은실제AimRay<.2도후Look0한틱재확인으로조기완료하되6command/8tick상한과별도20stream/대체stand는유지한다. 광석주기1초·같은선택handle·첫실제수령후·Holding·Progress0·부분진행시험아님인연속채집만capture1/8을사용한다. 첫수령·나무·부분진행·놓기는1/16이며수령/잔고/노드감소량대조는불변이다. 기존직진상한·실제ClearArc·모든원한도·baseline(false)은유지했다. 독립검토후compile22초C#0/0,출시스크립트집중Edit1/1(실행기24초)을확인하고 `p6s5_finish_r4focus`를실행중이다. 같은Timeout이다시실패하면추가수정·커밋·6/7단계진행없이중단한다.

### 재개 R4 최종 결과 — 같은 Timeout 두 번 보정 실패, 중단

- `p6s5_finish_r4focus`: 92개 중91Passed/1Failed, skip/inconclusive0, 시험313.0625133초/실행기339초. 유일한 실패는 `Phase5GameFlowPlayTests.DefaultStart_InputGatherBuildWireDefend_ThirtyGameMinutes_NoFunds`의 Timeout300000ms(실패 case300.309894초)다. R3·R4로 같은 원인을 두 번 보정해도 해결되지 않아 사용자 규칙에 따라 추가 소스 수정·시험 실행·커밋·6/7단계 진행을 중단했다.
- 최종 CSV는1530.03125게임초,9049Tick/9335전체엔진프레임,본부 포함7건물/6전선이다. 추출기2·포탑3·미사일1을 지었고 마지막 레이더 재료를 모으는 중이었다. 순수1240W3660O/428영수증, 기타유입0, 실제지불1401W3906O, 잔고89W188O, 본부1000·플레이어100·행성975·사망0이다. 내부 경로/엄격한 하위스텝/실제이동구간 실패 없이 external_stop으로 끝났다. 목표1800게임초·8건물·7전선과300초를 충족한 것이 아니다.
- 다른91개는 Grid16,DevHUD12,Shield29,TimeMultiplier32,경계/직진 순수2다. 원래 기준의 할당 양성 대조·정상0B, 실제 Legacy/driver 피격458/497프레임의 SinceHit=.0166666675와 HP985/980 동일을 확인했다. 원래 기대값/허용치/성능 한도를 낮추거나 시험을 skip·삭제하지 않았다.
- 마지막 compile/release/focus 모두 C#오류0·경고0. release Edit1/1의 시험시간8.8938521초이며 실제 비개발 StandaloneWindows64 스크립트 컴파일이지 standalone 실행은 아니다. 전체Edit865/865·전체Play1189/1192는 finish R1 소스의 결과다. 그 이후 수정된 마지막 소스의 build·전체Edit/Play는 재실행하지 않았으므로 전체 회귀 통과로 쓰지 않는다.
- 증거: `TestResults/p6s5_finish_r4_failure_summary.json`, `p6s5_finish_r4focus_play_results.xml`, `shots_p6s5_finish_r4focus/p6s5_paid_defense_1800s_{summary,events}.csv`, 실행소스95개 ZIP·SHA는 `p6s5_finish_r4focus_evidence`다. 입력 프레임/세계 갱신/렌더 비용의 분리 계측 및1800게임초 안 마지막 건설 완료 가능성은 남은 조사 과제이며 수행 완료로 표시하지 않는다.
- 보고서에 finish R1~R4를 이전 rules R1/R2와 구분하고 최신 채집·구매·80m 촬영/비용표/조작키/미실행6·7단계/사람 체크리스트를 기록했다. 마지막 읽기 확인 HEAD31b2088, Unity0, 임시 InitTestScene0, GameConfig SHA cfee7e80...불변, Map46b03c6/브랜치·세 stash 유지다. 이번 build의19프리팹+Game ID노이즈는 의미 차이0 감사 후 WIP에 남겨 두었고 보호막60→160도 보존했다. 추가 커밋은 없다.
