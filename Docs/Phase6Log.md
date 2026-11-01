# ProjectMeteor 6차 작업 기록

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
