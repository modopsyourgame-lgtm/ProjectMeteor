# ProjectMeteor 인수인계 메모

마지막 갱신: 2026-11-25 (KST) | 갱신한 도구: Codex

## 0. 이 문서의 용도
Claude Code와 Codex가 번갈아 작업한다. 이 문서만 읽고 바로 이어서 작업할 수 있어야 한다. 기획 판단과 우선순위는 사용자와 기획 담당(claude.ai 채팅)이 정하고, 이 문서에 반영한다.

문서 표기: "(미확인)"은 저장소·문서·git 기록으로 확인하지 못한 것이다. 도구 이름(Claude Code/Codex)은 커밋의 `Co-Authored-By` 트레일러와 TestResults 파일 이름 접두사(`codex_…`)로 추정한 것이다(트레일러가 없고 `codex_` 결과가 있으면 Codex).

## 1. 프로젝트 개요
- Unity 6000.3.14f1(`ProjectSettings/ProjectVersion.txt`), URP 17.3.0, Input System 1.19.0. 경로 C:\Unity\ProjectMeteor. 3D 원본 작업 폴더 C:\Unity\MeteorArt(Blender 절차 모델, 그 폴더의 `CLAUDE_HANDOFF.md` 참고).
- git 작성자 SUL. 원격 저장소 없음(`git remote` 결과 없음). 브랜치 main 하나.
- 장르: 구형 행성(반지름 6,000m, 반대편까지 걸어서 약 39분 16초) 위의 1인칭 생존·기지 방어. 나무·광석을 모아 건설하고, 토착 생물(둥지)과 우주 침공을 막고, 소행성 전초기지로 확장한다. 운석은 가끔 오는 부수 이벤트.
- 주요 시스템: 추출기 3종x3레벨, 전선·전신주 Mk1~3(Socket_Power), 포탑·레이저·발사대(MissileLauncher)·보호막·레이더·송전탑·중계기, 광역 장치(NukeSilo, 좌표 지정, 반경 600m 오염 7,200초), 우주선(직접 비행, 이착륙, 체력·수리·재건), 본부(HQ), 플레이어 체력·부활, 핫바 9칸+인벤토리 30칸, M 3D 지구본 지도와 상단 나침반, 소행성 5개(궤도 2개: L 고도 2,500m 주기 1,200초에 3개, H 고도 6,000m 주기 2,400초에 2개).
- 개발 도구 키(에디터·개발 빌드만, 출시 빌드에는 없음): F5 비행, F6 비용 생략(지갑 잔고는 늘리지 않음), F7 샌드박스(적·운석·침공선·둥지 소환, 방어 배치, 환경 스위치, 무적, 지우기), `[` `]` 시간 배속(1·2·4·8·16·32·64배). 일반 키: F10 설정(효과음 볼륨 포함), M 지도, I 인벤토리.
- 문서 위치: 차수별 보고서 `Docs/PhaseNReport.md`(7~12차), 구조·함정 `Docs/DevNotes.md`, 전투 수치 `Docs/CombatNumbers.md`, 소리 `Docs/AudioReport.md`·`Docs/AudioLicenses.md`, 난이도 도구 `Tools/difficulty/README.md`.
- `TestResults/`는 `.gitignore` 대상이라 git에 없다(이 PC에만 있다). 보고서 속 XML·로그·스크린샷 링크는 다른 PC에서는 열리지 않는다.

## 2. 작업 규칙
- 게임 구현 단계마다 컴파일 → 빌드 → 전체 EditMode → 전체 PlayMode → 출시·개발 스모크를 통과한 뒤 커밋한다. 문서 전용 작업은 내용·참조·커밋 범위를 확인한다. 메시지 형식은 `[N차-M단계]`, 소리 작업은 `[소리-N단계]`, 문서는 `[문서]`다.
- 실행 도구: `Tools/unity-run.ps1`(-Mode compile|build|edit|play), `Tools/unity-report.ps1`(결과 읽기), `Tools/unity-smoke.ps1`(출시·개발 플레이어 스모크). 자세한 방법은 `Docs/DevNotes.md`의 `unity-run.ps1` 설명. Unity는 프로젝트당 인스턴스 하나만 열 수 있으니 절대 병렬로 두 번 돌리지 않는다.
- 같은 원인을 2번 고쳐도 실패하면 중단하고 보고. 다른 원인은 단계당 4번까지. (사용자 지시, 문서에는 이 문장이 없음)
- 시험을 약화하거나 단언을 지워 통과시키지 않는다. 사용자가 명시한 사양 변경으로 단언을 바꿀 때는 보고서에 "약화가 아니라 사양 변경"이라고 밝힌다. 판정 기준(DifficultyTargets, judge.py) 변경은 사용자 결정 사항이고, 두 곳(`DifficultyTargets`와 `Tools/difficulty/judge.py`)의 숫자는 같이 고친다.
- 명세에 없는 모양·형태를 추측해 만들지 않는다. 새 3D 모델은 코드 도구로 만들지 않는다(Meshy로 따로 제작 후 후처리). 호출 위치가 불확실하면 추측하지 말고 후보 위치를 보고한다.
- 설정 변경은 GameConfig 스키마 마이그레이션(`Assets/Scripts/Editor/GameConfigMigrations.cs`)으로 하고 기존 사용자 값을 보존한다. **스키마 번호를 올리면** 번호를 고정한 시험(`Phase5GameFlowPlayTests`, `Phase6BalancePlayTests`의 `schemaVersion` 단언)도 같이 올려야 한다. 빌드가 에셋에 저장한 설정 행은 코드 기본값을 바꿔도 갱신되지 않으니, 아직 커밋 전이면 `Assets/Settings/GameConfig.asset`의 행을 직접 맞춘다.
- Unity 자동 직렬화 변경은 내용 확인 후 포함하거나 원복한다. 에셋 빌드 뒤에는 `python Tools/audit_build_noise.py`로 프리팹·씬이 소음뿐인지 가르고(재질 · `Meteor_URP.asset`은 줄바꿈 차이뿐이었다), 소음이면 `git checkout`으로 되돌린다. 플레이어 스모크는 `DefaultVolumeProfile.asset`, `Meteor_URP.asset`, `UniversalRenderPipelineGlobalSettings.asset`, `ProjectSettings/ProjectSettings.asset`을 다시 쓰므로 diff가 자동 직렬화뿐이면 원복한다. 시험 실행기가 만드는 `Assets/InitTestScene*.unity`는 지운다.
- 성능 측정 전 Roblox 등 무거운 프로그램을 종료한다(`Docs/DevNotes.md`, `Docs/Phase7Report.md`).
- Sonniss GDC 2026 번들에서 가공한 음원이 `Assets/Audio`에 있으므로 저장소는 비공개로 유지한다. `Docs/AudioLicenses.md`의 사용 조건은 사용자가 제공한 요약이다. 라이선스 원문과 저장소 공개·공유에 적용되는 조건은 (미확인).
- 도구 한도나 오류로 중단되면 재현된 현상, 확인한 원인, 보존한 미커밋 변경, 다음 행동을 3·5·8절에 기록한다. 과거 특정 도구가 작업을 중단한 구체적인 사유는 저장소 기록에서 확인되지 않았다 (미확인).
- 결과 보고는 다른 Claude에게 전달할 수 있게 한 덩어리로 복사 가능한 요약 코드 블록을 항상 붙인다(사용자 요청).

## 3. 현재 상태 (2026-11-25)
- 최신 게임 구현 커밋은 `107eb25` `[12차-4단계] 토착 생물 단계와 방어 난이도 조정`(2026-11-18)이다. 최초 인수인계 문서 커밋은 `c1c03c0`(2026-11-25)이고, 현재 HEAD는 `git log -1 --oneline`으로 확인한다. 문서 작성 전 미커밋 변경은 0건이었다. 이 인수인계 작업이 남기는 미커밋 게임 코드·설정 변경은 없다.
- 현재 스키마: 51(마이그레이션 번호 47 = 12차 1단계, 48~49 = 소리 1~2단계, 50 = 12차 2단계, 51 = 12차 4단계).
- 마지막 게임 구현 검증은 EditMode 1,299/1,299, PlayMode 1,678/1,678이다. 컴파일·에셋 빌드와 Windows 출시·개발 스모크도 통과했다. [12차 보고서의 최종 검증](Phase12Report.md#4단계-최종-전체-시험과-커밋)을 로컬 `TestResults/codex_p12s4_resume_r2_edit_results.xml`, `TestResults/codex_p12s4_resume_r2_play_results.xml`, `TestResults/smoke/codex_p12s4_resume_r2_{release,dev}/report.txt`와 대조했다.
- 사용자 직접 플레이 확인: 9차~12차와 소리 작업의 보고서 체크리스트가 모두 미체크다. 사용자가 실제로 플레이했는지는 (미확인).
- Claude Code가 최초 문서 3개를 `c1c03c0`으로 커밋했고, Codex는 그 커밋을 보존한 채 이 메모의 검증 결과를 보완했다. 다음 작업 시작 전에는 현재 `git status`와 같은 폴더를 쓰는 도구·Unity 세션을 확인한다.

## 4. 기획 확정 사항과 주요 수치
### 차수별 완료 내용
- 7차(2026-11-03~04, 6단계): 6차 독립 검사에서 나온 문제 수정. 출시 빌드 지도 셰이더 크래시(H1), 채집 홀드 프레임(H2), F6 철거 환불 정정 등. 시험 896/896 · 1,271/1,271. 공식 성능 재측정 2회(Roblox 종료 후). `Docs/Phase7Report.md`.
- 8차(5단계): 지면 격자·둥지 표시·나침반, 권총 명중 피드백, 방어 DPS 포탑 60 / 레이저 90 / 발사대 120, 지상·공중 방어와 전역 미사일·수동 핵 좌표 공격, 우주선 고도 유지·자동 착륙·충돌 피해·재건조, 첫 무리 분산. 시험 915/915 · 1,383/1,383. `Docs/Phase8Report.md`.
- 9차: F7 샌드박스(b3934e5), 지도 드래그 방향·핵 마커·HUD 위도 경도·좌표/위성 조준(09d9dad), 전투 소리 체계(교체 가능한 파일 구조, 882ffcc), 발사대 발사관 탄창(발사관 4개, 재장전 시계 하나로 빈 발사관 하나가 2.5초마다 참, 연사 간격 0.5초, db14ea2), 지상 대상 규칙(발사대 기준 지표 거리 300m 이내는 사선이 열리면 레이더 없이 직사 가능, 300m 밖은 전원이 들어간 레이더 구역 필요, 쏘지 않을 때 이유 표시), 우주선 고도 자동 유지 기본 끔·중력 70%(4c68e24), 8차 기본 프레임 회귀 해결(d980e3c). `Docs/Phase9Report.md`.
- 10차: 발사대 표적 선택 최적화(50기+적 300마리 프레임 +20.5ms -> +6.6~7.0ms, 4a76157), 난이도 분석(91085c8). `Docs/Phase10Report.md`.
- 11차: 난이도 판정 기준을 분포 기준으로 재정의(25229cd), 후보 3 + 후반 무리 증가 채택(8137cb8). `Docs/Phase11Report.md`.
- 12차(Codex): 1단계 지상 장거리 발사체 곡선 비행(정점 = 지표 거리 x0.2, 최대 회전 360도/초, 72dfa70), 2단계 좌표 지정 지도 화면 90%·최대 확대 약 200m 폭·좌표 범위 검사(721e67b), 3단계 레이더 범위 운석 빨간 표시+운석당 1회 경보음(e09b222), 4단계 토착 생물 4단계·F7 방어 배치(107eb25). `Docs/Phase12Report.md`.
- 소리 작업(Claude Code): c67273d(1단계 기존 자리) / ccbd1fe(2단계 신규 자리 호출) / fbb1e9f(3단계 라이선스). `Docs/AudioReport.md`, `Docs/AudioLicenses.md`.

### 난이도 판정 기준 (씨앗 0~14, 경우마다 15판)
- 방어 없음: 본부 파괴 시각 중앙값 10~15분, 모든 판 8~18분.
- 포탑 1기: 중앙값 20~28분(30분 생존은 1800초로 셈), 모든 판 16~32분, 30분 생존 2판까지 허용.
- 기본 방어: 모든 판 30분 생존, 30분 중 최저 본부 체력 중앙값 40~80%, 모든 판 20~95%, 건물 파괴 9/15판 이상.
- 최종 결과(12차-4단계): 방어 없음 중앙값 843.297초, 포탑 1기 1,550.828초, 기본 방어 최저 체력 중앙값 72.7%. 45/45 통과.
- 기본 방어 구성: 1단 추출기 1, 포탑 2, 레이더 1, 발사대 1, 전선 5(본부 포함 건물 6개).

### 토착 생물 단계
- 새끼 거미 120HP(0분), 거미 750HP(8분), 곤충 1,125HP(14분, 1회 피해 0.28), 대형 거미 2,500HP(22분). 이전 단계도 계속 섞여 나옴. 새끼·대형 거미는 기존 거미 모델 렌더러의 크기(각각 0.65배·1.7배)와 색으로 구분한다. 곤충은 기존 곤충 모델이다.

### 전투 수치 (`Docs/CombatNumbers.md`가 기준)
- 권총 400m / 초당 50. 포탑 지상 150m·공중 300m / 초당 60. 레이저 지상 200m·공중 600m / 초당 90. 발사대 1발 300, 재장전 2.5초(초당 120, 발사관 4개·시계 하나), 직사 미사일 250m/s·수명 8초, 장거리 지상 미사일 600m/s·수명 90초. 보호막 반경 80m 체력 400. 건설 비용 배율 F=10.85(포탑 217/651 기준, `Docs/Phase6Report.md`).

### 소리 연결 현황
- 연결됨: LaserBeamLoop, LaserHit(+LaserHitB 무작위), LaserFireStart, MissileFlightLoop, BulletWhiz, NukeExplosion(+NukeBlastLayer 겹침), NukeSiren, PistolKill, PlayerHurt, ShieldHit, MeteorShotDown, Demolish, UiDeny, Pickup, MeteorWarning(12차 3단계에서 전력 레이더 첫 탐지 때 운석당 한 번 재생 요청, 실제 재생에는 최소 간격 1초·동시 재생 1개 적용), ExtractorHum(파일명 `ExtractorHumLoop.wav`).
- 미선택(임시 합성음 유지): TurretBurstLoop, BulletHit, MissileLaunch, MissileExplosion, PistolShot, EnemyShot, PistolHit. BuildingHit, BuildDone, UiClick은 `PrefabCatalog`에 빈 슬롯만 있다(소리 없음, 재생 코드 없음).
- 구조: 소리 종류 21개(`CombatSound`), 새 외부 소리 파일은 `SoundImportPolicy.ChosenFiles` + `SoundSlotFilesTests.Slots` + `CombatAudioAssets.PathOf` + 마이그레이션에 함께 더한다. 임포트 정책: 모노 강제, 2초 미만 PCM 풀어서 로드 / 2초 이상 Vorbis 압축, 정규화 끔. 루프 보이스 기본 12.
- 후보 파일: C:\Unity\SoundWork(원본 WAV 347개, `index.csv`, `processed` 가공본 18개와 `report.json`), C:\Unity\SoundPick(분류 12개 후보, `_이전_후보정리`, `Reserve\텔레포트용_운석경보_3.wav`는 보관만).

## 5. 다음 할 일 (위에서부터)
1. 사용자 직접 플레이 피드백이 왔는지 확인한다. 도착한 피드백은 7절과 대조해 최우선으로 반영한다. 피드백이 없고 사용자가 이어서 진행하라고 하면 2번부터 진행한다.
2. 미선택 소리 10자리(TurretBurstLoop · BulletHit · MissileLaunch · MissileExplosion · PistolShot · EnemyShot · PistolHit + 빈 슬롯 BuildingHit · BuildDone · UiClick)의 2차 후보 찾기: SoundWork 색인에서 이전 후보와 겹치지 않게 자리당 6~8개, C:\Unity\SoundPick\round2에 listen2.html(재생·채택·다시 찾기·메모·결과 복사). 프로젝트 파일은 건드리지 않음.
3. 발사대 새 외형: Meshy로 생성 -> 조각내기·소켓(Socket_Missile_01~04, Socket_Power)·회전부(Yaw/Pitch) 후처리 -> 교체. 사용자가 Meshy 결과를 준비하면 진행. (소켓 이름은 `Docs/DevNotes.md`: 발사대는 MissileLauncher_Yaw/Pitch + Socket_Missile_01~04, 전원 단자 Socket_Power)
4. (필요 시) 토착 생물 외형 모델: 크기·색만으로 구분이 부족하다는 피드백이 오면 Meshy로.
5. 보류: 발사대 50기+적 300마리 프레임 +6.6~7.0ms(표적 선택 밖 원인: 발사대 그리기, 적 쪽). 난이도 B안(적응형 압력)은 콘텐츠가 굳은 뒤.
6. 장기: 소행성 전초기지 확장, 우주 침공 내용 확장.

## 6. 알려진 문제와 주의
- 11차에서 포탑 1기 씨앗 6의 시험 봇이 걷기에 실패해 씨앗 15로 대체했다(`Docs/Phase11Report.md`). 12차-4단계의 최종 측정은 씨앗 0~14 전부 15/15 통과라 대체 없이 측정됐다. 11차의 실패를 현재 재현할 수 있는지는 (미확인).
- NukeSiren 반복 이음새의 도약 수치가 다른 반복음보다 크다(안쪽 도약 99.9% 분위값의 0.738배, 다른 반복음은 0.04~0.35배, 기준 1 이하라 통과). 박자 경계는 귀로 확인해야 한다.
- 운석 경보 70개를 함께 표시하는 스트레스 시험에서 배치 수정 후 일반 모드 평균은 15.761ms·18,005B/프레임이었다. 2단계 동일 부하 기준은 6.484ms·466B/프레임이다. [12차 보고서](Phase12Report.md#3단계--레이더-운석-경보)
- 소리 일부는 최대 음량 -1dBFS 상한 때문에 목표 음량보다 조금 작다: NukeBlastLayer, MeteorShotDown, MeteorWarning, PistolKill, Demolish(`C:\Unity\SoundWork\processed\report.json`의 `peak_limited`).
- 긴 소리(2초 이상)는 압축 로드라 에디터에서 표본을 읽을 수 없어 반복 이음매·정규화 끔을 `.meta` 값으로만 확인했다.
- 소리 3~11초짜리가 많다(레이저 명중 3.5초, 보호막 접촉 3.5초, 운석 격추 3.5초, 레이저 발사 시작 4초, 핵 폭발 7.2초). 같은 소리 동시 상한(`combatAudio.sounds`)에 걸리면 그 사이의 같은 사건 소리는 나지 않는다.
- 운석 격추 때 미사일 폭발음(임시)과 새 격추음이 함께 난다. 미사일 폭발의 새 소리가 정해지면 함께 들어 보고 균형을 정한다.

## 7. 사용자 확인 대기 (사람만 할 수 있는 것)
- [ ] 좌표 지정 지도 크기와 커서 기준 확대
- [ ] 레이더 운석 경고 표시와 경보음이 함께 나오는지
- [ ] 토착 생물 네 단계가 크기·색으로 구분되는지
- [ ] F7 방어 없음·포탑 1기·기본 방어 난이도 체감
- [ ] 효과음 크기 균형, NukeSiren 이음새, 겹침, x8·x64 배속
- [ ] 장거리 발사체 곡선이 부드러운지, 비행 시간(반대편 약 49초)이 길지 않은지
- [ ] 발사대 표적 전환(0.2초 간격) 반응
- [ ] 9차 기능: F7 패널, 지도 드래그, 위도·경도 입력, 우주선 고도 유지·중력

## 8. 작업 기록 (최신이 위)
- 2026-11-25 | Codex | 이 정정 커밋(`git log -1 --oneline --grep='인수인계 사실과 검증 상태 정정'`으로 조회) | 최초 문서 커밋 보존, 설정·시험 결과·소리 관련 사실 보완 | 사용자 플레이·청감 확인과 2차 소리 후보 선정
- 2026-11-25 | Claude Code | `c1c03c0` | 인수인계 메모와 도구 공용 규칙(AGENTS.md · CLAUDE.md) 작성, 초안의 사실을 git·Docs에 대조 | 사용자 플레이·청감 확인 대기
- 2026-11-18 | Codex | 107eb25 | 12차 4단계 토착 생물 4단계·F7 방어 배치·난이도 조정 | 사용자 플레이 확인 대기
- 2026-11-11 | Codex | 721e67b, e09b222 | 12차 2단계 좌표 지정 지도·3단계 레이더 운석 경보 | 사용자 플레이 확인 대기
- 2026-11-11 | Claude Code | c67273d, ccbd1fe, fbb1e9f | 소리 1~3단계 | 미선택 소리 자리
- 2026-11-11 | Codex | 72dfa70 | 12차 1단계 곡선 비행 | -
- 2026-11-06 | Claude Code | 25229cd, 8137cb8 | 11차 난이도 기준·후보 3 | -
- 2026-11-06 | Claude Code | 4a76157, 91085c8 | 10차 표적 선택 최적화·난이도 분석 | -
