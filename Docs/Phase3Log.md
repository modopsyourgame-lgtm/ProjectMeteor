# 3차 작업 기록 (수정된 아트 다시 가져오기 · 로켓 -> 우주선 · 전선 개편 · 방어 사거리 · 성능)

에셋 연결 작업(`Docs/ArtLog.md`) 다음 작업의 단계별 기록이다. 2차 작업 기록은 `Docs/Phase2Log.md`, 개발 규칙과 함정은 `Docs/DevNotes.md`.
시작 기준: HEAD `b5376df` ([에셋연결-6단계]), 작업 트리 깨끗, 이 프로젝트를 연 Unity 에디터 없음 (Unity Hub 와 라이선스 클라이언트만 실행 중이었다). 아트 저장소 `C:\Unity\MeteorArt` HEAD `9b67216` (작업 트리 깨끗).

## 작업 규칙 (사용자 지시 요약)

- 단계 순서대로. 단계마다: 컴파일 에러·경고 0 -> 전체 EditMode/PlayMode 통과 -> git 커밋(작성자 SUL, `[3차-N단계]`) -> 다음 단계. 2회 연속 수정해도 안 되면 커밋하지 않고 "막힘"으로 표시한 뒤 의존 없는 다음 단계로.
- 기존 기능을 없애면서 깨지는 테스트는 새 동작 기준으로 바꾸고 무엇을 바꿨는지 문서에 기록한다.
- 새 수치는 전부 GameConfig (마이그레이션 추가, 사용자 수정값 보존). 정해야 하는 동작은 가장 단순하게 정하고 "정한 방식"에 기록.
- `C:\Unity\MeteorArt` 는 읽기만 (수정 · 커밋 금지). 모델 형태를 고치거나 새로 만들지 않는다 - 모델 문제는 "모델 문제"에 기록.
- 사용자 플레이 피드백: 이동 · 카메라 · 화면 · 건물 · 연출 · 조작 · 소행성은 좋음. 문제는 포탑 사거리가 짧아 실제 플레이 중 요격 장면을 한 번도 못 본 것.

## 단계 1: 수정된 아트 다시 가져오기

- 상태: 완료 (컴파일 error CS 0 / warning CS 0, EditMode 317/317, PlayMode 517/517 통과 - 마지막 전체 실행 `e1b` / `p1a`)
- 커밋: `[3차-1단계] 수정된 아트 14종 다시 가져오기 (송수신기 Yaw · 피스톤 접힘/펼침 · 전원 단자)` (해시는 `git log --oneline --grep "3차-1단계"` 로 확인)
- 구현 요약:
  - **FBX 14종 다시 복사** (Player, Extractor_Lv1~5, Turret, MissileLauncher, Laser, ShieldGenerator, Radar, InterplanetaryTransmitter / Receiver, LaunchPad): 아트 저장소와 해시를 비교해 정확히 이 14종만 달랐고 나머지 16종은 같은 파일이었다. `Docs/ArtModelSources.txt` 의 SHA-256 을 갱신했다. 가져오기 규칙은 `ArtModelPostprocessor` 가 자동으로 다시 적용한다 (같은 이름이라 GUID · 재질 연결 유지).
  - **합친 메시 다시 생성** (`-Mode build`): 건물 14종의 원래 부품 2,890 -> 2,968개, 그려지는 렌더러 153 -> 159개 (송수신기가 Yaw 덩어리를 더 가져 8 -> 11개씩). 고아가 된 합친 메시 에셋은 없다 (159개 모두 프리팹이 참조).
  - **송수신기 Yaw + Dish**: 새 모델의 `InterplanetaryTransmitter/Receiver_Yaw`(좌우, 원본 로컬 Z) 와 `_Dish`(상하, 로컬 X)로 짝의 안테나 지점을 조준한다 (`RelayNode.yawNode` 새 필드). 접시 노드 하나로 방위까지 돌리던 임시 처리를 없앴다: `AimRig` 의 `upReference`(건물 위쪽을 방위 축으로 쓰던 옵션)를 지웠고 Yaw 축은 항상 Yaw 노드의 로컬 Z 다. 합치기 쪽도 Yaw 와 Dish 를 각각 움직이는 덩어리로 넘긴다 (`ArtPrefabs`).
  - **추출기 피스톤**: manifest `linear_actuators` 대로 슬라이더는 접힌 상태(rest = retracted, 로컬 위치 (0,0,0))에서 로컬 +Z 로 0 ~ stroke 사이를 오간다. 예전의 "가운데 기준 +-행정/2" 임시 처리를 없앴다 (`ExtractorMotion.SliderOffset`).
  - **점유 반경**: 새 manifest bounds 로 다시 계산했다 (아래 표). 전선 기둥이 아직 있으므로 규칙은 그대로(모델 바닥 모서리와 기둥 끝 중 큰 값을 0.1m 올림)이고 바뀐 것은 포탑 하나 (2.5 -> 2.6m: 전원 단자 지주로 바닥 폭이 2.23 -> 2.88m 로 늘어 모서리까지 2.58m). 마이그레이션 14단계가 옛 기본값 2.5 그대로인 에셋만 2.6 으로 바꾼다.
  - **전원 단자 Socket_Power 13개**: 가져온 모델에서 모두 찾아지고(모델 루트의 고정 자식, 높이 1.755~2.005m, `socket.forward` = 건물 바깥) 테스트가 단정한다. 쓰는 일은 3단계(전선 개편)다 - `ArtModels.PowerSocketModels` 목록만 먼저 만들어 뒀다.
  - **Player**: 새 가중치 FBX 로 차렷 자세를 다시 확인했다 (Avatar isValid / isHuman, 팔 뼈만 돌아간다). 코드 변경 없음.
- 정한 방식:
  - 피스톤 정지 위치는 manifest 의 rest(접힘) 그대로이고 한 주기는 접힘 -> 펼침 -> 접힘 (거리 = 행정 x (1 - cos 2 pi t) / 2). **홀수 번째 피스톤은 반 주기를 쉰 뒤 시작한다**: 모델이 접힌 채 들어오므로 모든 피스톤이 접힌 자세로 시작해야 처음 움직일 때 튀지 않는다 (예전의 "반 주기 어긋남"을 위상 더하기 대신 시작 지연으로 구현).
  - 송수신기 조준은 같은 프레임에 두 번 맞춘다: Dish 의 피벗은 Yaw 축 위가 아니라서(아트 검증 문서: "Dish 피벗은 부모 Yaw 회전에 따라 이동하는 것이 정상") Yaw 를 돌리면 피벗이 조금 움직여 목표 방향이 달라진다. 두 번째 조준이 이를 바로잡는다.
  - 마이그레이션 14단계는 포탑 반경 하나만 건드린다 (다른 점유 반경은 새 모델 기준으로 다시 계산해도 같은 값이다).
  - `GameConfigMigrationTests` 의 "버전 N 에셋에 적용되는 항목 수" 단정을 고정 숫자(13 등) 대신 `Latest - N` 으로 계산하게 바꿨다 (3차 작업이 마이그레이션 단계를 여러 개 더하므로 단계마다 숫자를 고치지 않게; 검사하는 내용은 같다).
- 검증 수치 (로그 [METRIC] 값 그대로):
  - `[METRIC] 모델 크기: 30종 x 3축이 manifest 와 최대 0.134% 차이 (Pistol 축 0, 허용 1.5%)` (수정 14종의 새 dimensions 로 단정 값을 바꿨다: 포탑 폭 2.23 -> 2.875, 미사일 발사대 2.26 -> 2.89, 레이저 2.564 -> 3.142)
  - `[METRIC] 노드/소켓: 필요한 이름 있는 노드 126개를 30종 모델 안에서 모두 찾았다` (이전 111개 + Socket_Power 13 + Yaw 2)
  - `[METRIC] 전원 단자: Socket_Power 13개 (모델 루트의 고정 자식, socket.forward = 건물 바깥) 높이 Extractor_Lv1 1.755m, Lv2 1.755, Lv3 1.755, Lv4 1.755, Lv5 1.855, Turret 1.755, MissileLauncher 1.755, Laser 1.755, ShieldGenerator 1.755, Radar 1.755, InterplanetaryTransmitter 1.755, InterplanetaryReceiver 1.755, LaunchPad 2.005`
  - `[METRIC] 노드 축: 회전 부품 28개의 로컬 축과 소켓 11개의 앞쪽 방향이 핸드오프 4장대로다 (Yaw/Drill/Gear/Slider 로컬 Z = 위, Pitch/Dish 로컬 X = 오른쪽, 소켓 로컬 +Z = 발사 방향)` (Yaw 28개 중 송수신기 Yaw 2개 추가)
  - `[METRIC] 송수신기 접시가 짝을 향한 오차 (Socket_Beam forward 기준): 행성 방위 0도: 송신기 0.0000도 / 수신기 0.0000도 / 120도: 0.0000 / 0.0198 / 250도: 0.0000 / 0.0000 / 소행성 L1 (고도각 -61.7도, 거리 13364m): 송신기 0.0198도 / 수신기 0.0000도` - 모두 1도 이하
  - `[METRIC] 송수신기 Yaw / 접시 분리: 방위 40도: Yaw 40.0도 (축 로컬 Z) / 접시 1.3도 (축 로컬 X) -> 오차 0.0000도 / 방위 160도: Yaw 160.0도 / 접시 1.3도 -> 0.0000도 / 방위 290도: Yaw 290.0도 / 접시 1.3도 -> 0.0000도` (Yaw 는 로컬 Z 둘레로만, 접시는 로컬 X 둘레로만 돈다)
  - `[METRIC] 피스톤 슬라이더: Lv1~5 모든 슬라이더가 접힌 상태(로컬 위치 0)로 들어오고 로컬 +Z 가 위쪽이다` / `[METRIC] 피스톤 행정: 코드의 표 {0.47, 0.69, 0.91, 1.13, 1.35}m 가 아트 manifest 의 linear_actuators stroke_m 과 Lv1~5 모두 같다 (rest = retracted, 방향 +로컬 Z, 이동 0 ~ stroke_m)`
  - `[METRIC] 피스톤 슬라이더 왕복 (로컬 Z, 접힘 0 -> 펼침 행정 -> 접힘, 한 주기 2초 = 0.5회/초 x 충족률): Lv1 행정 0.470m (manifest 0.47), 피스톤 2개, Lv2 0.690 (0.69) 2개, Lv3 0.910 (0.91) 2개, Lv4 1.130 (1.13) 4개, Lv5 1.350 (1.35) 4개` (가장 들어간 곳 0, 가장 나온 곳 = 행정, 한 주기 뒤 접힘으로 복귀)
  - `[METRIC] 점유 반경 (...): Extractor Lv1 5.4m (바닥 8.00x5.92, 모서리 4.98, 기둥 끝 5.35) / Lv2 6.9 (6.84 / 6.85) / Lv3 8.8 (8.71 / 8.35) / Lv4 11.2 (11.20 / 10.35) / Lv5 15.0 (14.93 / 13.35) / Turret 2.6m (바닥 2.88x3.01, 모서리 2.58, 기둥 끝 2.47) / MissileLauncher 2.5 (2.08 / 2.48) / Laser 2.7 (2.26 / 2.63) / ShieldGenerator 2.8 (2.05 / 2.80) / Radar 5.7 (5.65 / 5.41) / Pylon 3.2 (3.16) / LaunchPad 10.7 (10.61 / 8.85) / Transmitter 3.0 (2.29 / 2.97) / Receiver 3.2 (2.41 / 3.13)` (X 축은 FBX 를 왼손 좌표로 바꾸며 뒤집히므로 새 전원 단자 지주(원본 +X)는 Unity 왼쪽에 서 있고 전선 기둥(오른쪽)과 겹치지 않는다)
  - `[METRIC] 건물 사이 필요 거리: 포탑-포탑 6.2m (가장 가까운 쌍), 추출기 Lv5-Lv5 31.0m (가장 먼 쌍), 발사대-발사대 22.4m, 추출기 Lv1-포탑 9.0m` / `[METRIC] 콜라이더 겹침 검사: 건물 14종의 모든 쌍 196개 x 방위 8 x 방향 8 x 8 = 100352가지 자세에서 필요한 거리(최소 6.0m)에 두면 겹침 0`
  - `[METRIC] 플레이어 Avatar: isValid=True isHuman=True (생성된 플레이어에서)` / `[METRIC] 차렷 자세: 팔이 아래에서 바깥으로 9.99 / 9.99도 (설정 10도), ... 회전이 바뀐 뼈 LeftUpperArm · RightUpperArm (팔 뼈만), 다시 적용해도 변화 0` / `[METRIC] Player Avatar: isValid=True isHuman=True, 매핑된 사람 뼈 49개 (Chest -> Chest 포함)`
  - `[METRIC] 건물 프리팹 렌더러 합치기 (원래 부품 -> 그려지는 렌더러): ... Transmitter 119 -> 11, Receiver 125 -> 11 / 합계 2968 -> 159` / `[METRIC] 분홍색 정적 검사: 프리팹 23종의 렌더러 3226개 / 재질 슬롯 3278개 모두 재질이 있고 셰이더 오류 · 미지원 셰이더 0`
  - 스크린샷(`TestResults\shots_p1a\`, ArtShowcasePlayTests): 새 Player 는 차렷 자세로 서 있고 어깨 변형이 거슬리지 않는다. 포탑 옆에 새 전원 단자 지주가 보이고 송수신기의 접시가 받침 위에서 정상으로 보인다. 22장 모두 분홍색 화소 0.
- 갱신한 기존 테스트와 이유 (삭제 · 약화 없음):
  - `ArtModelImportTests`: 수정 14종의 새 manifest 크기 (포탑 / 미사일 발사대 / 레이저의 폭), 필요한 노드에 송수신기 `_Yaw` 와 13개 모델의 `Socket_Power` 를 더하고, 축 단정에 송수신기 Yaw (로컬 Z = 위)를 더했다. 새 테스트 `ThePowerSockets_Exist...` (13개 모델: 모델 루트의 고정 자식 / 높이 1.5~2.5m / socket.forward = 바깥 / 나머지 17종에는 없음).
  - `ArtPrefabTests`: 송수신기 프리팹의 `yawNode` 연결과 Yaw 아래 합친 메시 단정을 더했다. 피스톤 manifest 검사에 rest = retracted / 방향 +로컬 Z / 이동 0 ~ stroke_m 을 더했고, 새 테스트 `TheExtractorPistonSliders_AreDeliveredRetracted_AtTheirLocalOrigin`.
  - `MachineAimPlayTests`: 송수신기 `YawNode` 이름 · 접시가 Yaw 의 자식, 새 테스트 `TheYawNode_TurnsOnlyAroundItsLocalZ_AndTheDish_OnlyAroundItsLocalX`, 짝이 없으면 Yaw 도 가만히.
  - `MachineMotionPlayTests.ThePistonSliders_...`: "정지 위치를 가운데로 +-행정/2" -> "접힘 0 에서 행정까지, 한 주기 뒤 접힘으로 복귀, 홀수 번째 피스톤은 반 주기 쉰 뒤 시작해 두 거리의 합이 행정".
  - `ArtCombinedMeshPlayTests`: 송수신기를 돌려 둔 자세를 Yaw + Dish 로 바꿨다.
  - `FootprintTests` 는 코드 변경 없이 새 모델로 다시 계산해 포탑이 실패했고 설정값(2.6)을 고쳐 통과했다. `GameConfigMigrationTests`: 14단계 검증 (옛 기본값 2.5 만 2.6 으로, 사용자 값 보존), 코드 기본값 · YAML 의 포탑 반경 2.6, 항목 수 단정을 `Latest` 기준으로.
- 막힘 / 미해결: 없음.
- 모델 문제 (코덱스에 넘길 것): 이전 두 건(송수신기 Yaw 노드 없음 / 피스톤 정지 위치 불명)은 이번 아트 수정으로 **해결**됐다. 새로 발견한 것은 없다. 참고: 전원 단자 지주가 붙은 포탑 · 미사일 발사대 · 레이저는 바닥 외곽 폭이 늘었고(아트 문서에 있는 의도된 변경) 점유 반경에는 포탑만 영향을 줬다.
