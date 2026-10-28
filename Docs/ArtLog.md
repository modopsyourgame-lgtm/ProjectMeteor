# 에셋 연결 작업 기록 (C:\Unity\MeteorArt 3D 모델 -> ProjectMeteor)

임시 기본 도형(구/큐브/실린더)을 아트 쪽이 만든 실제 모델(FBX)로 교체하는 작업의 단계별 기록이다. 2차 작업 기록은 `Docs/Phase2Log.md`, 개발 규칙과 함정은 `Docs/DevNotes.md`.
시작 기준: HEAD `dcbcdae` ([2차-P단계]), 작업 트리 깨끗, 이 프로젝트를 연 Unity 에디터 없음(다른 프로젝트 `ProjectCargo` 의 배치 모드 Unity 가 돌고 있었지만 이 프로젝트와 무관).

## 작업 규칙 (사용자 지시 요약)

- `C:\Unity\MeteorArt` 는 **읽기만** 한다 (수정 · 커밋 금지). 필요한 FBX 는 `Assets/Art/Models/` 로 복사한다. **Rocket**(곧 우주선으로 교체 예정)과 **Spaceship**(다른 작업에서 제작 중)은 복사도 연결도 하지 않는다 (로켓 본체는 기존 임시 모양 유지). [3차 2단계에서 달라졌다: Spaceship 을 31번째 모델로 복사해 연결했고 Rocket 은 우주선으로 교체돼 없어졌다 - 아래 '3차 2단계: 우주선 모델 연결'.]
- 모델 형태를 고치거나 새로 만들지 않는다. 모델이 안 맞으면 고치지 말고 이 문서의 "모델 문제"에 기록한다 (아트 수정은 코덱스 담당).
- 단계마다: 컴파일 에러·경고 0 -> EditMode/PlayMode 전체 통과 -> 커밋(`[에셋연결-N단계]`) -> 다음 단계. 2회 연속 수정해도 안 되면 커밋하지 않고 원인을 기록한 뒤 "막힘".
- 새 수치는 전부 GameConfig(마이그레이션 추가, 사용자 수정값 보존). 정해야 하는 동작은 가장 단순하게 정하고 "정한 방식"에 기록.
- 범위 아님: 걷기 등 애니메이션, 로켓 · 우주선, 새 모델 제작 · 수정, 밸런스 조정, 전선 규칙 변경.

아트 쪽 기준 문서: `C:\Unity\MeteorArt\CLAUDE_HANDOFF.md` (4장 Unity 적용 규칙), `assets.md`, `manifests\*.json`. MeteorArt 저장소는 HEAD `5e4e40a` 이고 작업 트리에 이 작업과 무관한 미커밋 변경(Spaceship 모델 · 검증 스크립트 등)이 있었다 - 복사한 30개 FBX 는 모두 HEAD 와 같은 파일이다 (3차 2단계에서 `Spaceship.fbx` 가 31번째로 더해졌다 - 아래 절).

## 단계 1: 가져오기 설정 + 공유 재질

- 상태: 완료 (컴파일 error CS 0 / warning CS 0, EditMode 294/294, PlayMode 479/479 통과)
- 커밋: `[에셋연결-1단계] 가져오기 설정 + 공유 재질 (FBX 30종 복사)` (해시는 `git log --oneline --grep "에셋연결-1단계"` 로 확인)
- 구현 요약:
  - **FBX 30종 복사**: `Assets/Art/Models/<이름>.fbx` (납품 폴더 stage1~5 의 같은 이름 파일, 단계 폴더 없이 평평하게). 복사 목록과 SHA-256 은 `Docs/ArtModelSources.txt`. 아트 쪽이 같은 이름으로 FBX 를 새로 만들어 덮어써도 GUID/설정이 이어진다.
  - **가져오기 설정 자동 적용**: `ArtModelPostprocessor`(`AssetPostprocessor.OnPreprocessModel`)가 이 폴더의 FBX 를 가져올 때마다 `ArtModels.ApplyImporterSettings` 를 적용한다 - Scale Factor 1 / Bake Axis Conversion OFF / 애니메이션 가져오기 OFF(애니메이션 · 카메라 · 조명 · 블렌드셰이프 · 제약 모두) / 메시 콜라이더 없음 / 탄젠트 없음 / 계층 그대로 보존(`preserveHierarchy`). **Player 만 Rig = Humanoid(이 모델에서 Avatar 생성), 나머지 29종은 Rig = None**(움직이는 부품은 Transform 으로 제어).
  - **Player Chest 수동 연결**: 자동 매핑은 필수 뼈 + 손가락 48개만 잡고 선택 뼈 Chest 를 잡지 않는다 -> `ArtModels.EnsureHumanChest` 가 Chest 뼈(이름 Chest)를 사람 뼈 Chest 에 직접 연결한다 (Configure 에서 수동 연결한 것과 같은 결과, .meta 에 저장). 매핑된 사람 뼈 49개, `Avatar.isValid = true`, `Avatar.isHuman = true`.
  - **공유 재질 4종 + 모델별 변형 11종** (`ArtMaterials`, URP Lit, `Assets/Art/Materials/`): 모든 모델의 재질 슬롯 이름이 Body / Mech / Accent / Emissive 라서 슬롯 이름으로 자동 연결한다 (가져오기 때 `ModelImporter.AddRemap`, 결과는 FBX .meta 의 `externalObjects` 에 저장되므로 새로 내려받아도 이어진다). `-Mode build`(PrototypeBuilder -> `ArtModels.EnsureReady`)가 재질을 만들고(이미 있으면 같은 에셋 = GUID 유지로 갱신) 모델을 다시 가져온다.
  - **개발 도구**: `ArtModelInspector`(가져온 모델의 노드 · 경계 · 슬롯별 삼각형 읽기), `MaterialFactory.LitAt`(경로를 지정해 같은 설정의 무광 URP Lit 을 쓴다).
- 정한 방식:
  - **재질 색**: 아트 `common.py` 의 COLORS(Blender 선형: Body (0.68, 0.76, 0.79) / Mech (0.045, 0.067, 0.09) / Accent (0.95, 0.24, 0.045) / Emissive (0.025, 0.8, 1))를 선형 -> 감마로 바꿔 쓰되, 이 장면은 톤맵이 없고 항성광이 강해(세기 2.4) 선형 0.68 이 햇빛에 통째로 하얗게 날아가므로 밝은 슬롯에는 노출 배율을 곱했다 - Body x0.42, Accent x0.45, Mech x1.6(그늘에서 새까맣게 묻히지 않게). 선형 채널 비율(색조)은 아트 팔레트와 같다(테스트가 단정). Emissive 는 어두운 청록 베이스 + 청록 HDR 발광 피크 1.45 (블룸이 색을 흰색 쪽으로 끌어서 1.4~1.5, 프로젝트 함정 4단계). 프로젝트 규칙대로 모두 무광(금속성 0, 스페큘러/환경 반사 끔).
  - **모델별 재질 변형(사용자 허용)**: 아트 스크립트 `stage1.py` 의 recolor 값을 따랐다 - 운석 9종: 균열(Emissive) 주황빨강 (0.95, 0.115, 0.012) 발광 피크 1.7 / 파편 1 청록 (0.012, 0.61, 0.72) / 파편 2 주황 (0.98, 0.22, 0.018) / 파편 3 청록-초록 (0.08, 0.75, 0.56) 발광 피크 1.3 (Accent 는 발광색의 40% 어두운 칠), 몸체/벽은 어두운 청회색 암석(Art_Rock_Body/Mech). **Player 의 Emissive 는 발광 청록이 아니라 불투명한 어두운 청록 바이저**(아트 `player_cloth.py`: base (0.012, 0.055, 0.075), 발광 거의 없음) -> `Art_Player_Visor` 변형을 따로 만들었다 (사용자가 말한 변형 허용의 같은 취지; 공유 Emissive 를 쓰면 바이저가 형광 청록 거울이 된다).
  - 슬롯 이름이 곧 연결 키다: FBX 안의 재질 이름이 Body/Mech/Accent/Emissive 가 아니면 연결되지 않는다 (30종 모두 4개 이름, 렌더러 2519개 / 슬롯 2571개가 전부 공유 재질에 이어져 있는 것을 테스트가 단정).
  - FBX 폴더는 평평하다(`Assets/Art/Models/Turret.fbx`). 아트 쪽 단계 폴더(stage1~5)는 따르지 않았다 - 같은 이름 파일 교체가 쉽다.
- 검증 수치 (로그 [METRIC] 값 그대로):
  - `[METRIC] 아트 모델 30종 연결: 폴더 안 FBX 30개, Rocket/Spaceship 없음`
  - `[METRIC] 가져오기 설정: 30종 모두 Scale Factor 1 / Bake Axis Conversion OFF / 애니메이션 OFF, Humanoid 1종(Player) + Rig None 29종`
  - `[METRIC] 재질 연결: 렌더러 2519개 / 슬롯 2571개 모두 공유 재질 (임베디드 · 빈 슬롯 0)`
  - `[METRIC] 공유 재질: 15종(공유 4 + 변형 11) 모두 URP Lit / 금속성 0 / 스페큘러 끔 / 발광 피크 1.8 이하`
  - `[METRIC] 모델 크기: 30종 x 3축이 manifest 와 최대 0.134% 차이 (Pistol 축 0, 허용 1.5%)` (Blender (X, Y, Z) -> Unity (X, Z = 높이, Y = 앞뒤))
  - `[METRIC] 노드/소켓: 필요한 이름 있는 노드 111개를 30종 모델 안에서 모두 찾았다 (루트 · Yaw/Pitch · Dish · Drill/Gear/Piston/Slider · Socket_*)`
  - `[METRIC] 노드 축: 회전 부품 26개의 로컬 축과 소켓 11개의 앞쪽 방향이 핸드오프 4장대로다 (Yaw/Drill/Gear/Slider 로컬 Z = 위, Pitch/Dish 로컬 X = 오른쪽, 소켓 로컬 +Z = 발사 방향)`
  - `[METRIC] Player Avatar: isValid=True isHuman=True, 매핑된 사람 뼈 49개 (Chest -> Chest 포함)`
  - 스크린샷 `ArtModelLineupPlayTests`(컷 A1~A6, 게임 씬의 항성광 + 블룸에 모델을 줄 세움): 분홍색 픽셀 0 / 흰색으로 날아간 픽셀 0.00% (6장 모두). 눈으로 확인: 윗면이 햇빛을 받는 몸체는 밝은 회백색, 그늘은 파란 보조광만 받아 남색, 기계부는 어두운 슬레이트, 청록 발광과 주황 포인트가 보이고, 운석은 회색 암석에 주황 균열이 빛난다.
- 갱신한 기존 테스트와 이유: 없음 (게임 프리팹은 아직 안 바꿨다 - 2단계). 새 테스트: EditMode `ArtModelImportTests` 11개, PlayMode `ArtModelLineupPlayTests` 1개.
- 막힘 / 미해결:
  - **가져온 모델 루트의 회전**: Unity 가 FBX 좌표 변환을 모델 루트 노드(`<이름>_Root`)의 X=270.02°(-89.98°)로 나타낸다. 정상이며 0 으로 되돌리지 않는다 (테스트 `TheImportedRootRotation_IsTheFbxAxisConversion_NotZero`). 0.02° 의 어긋남은 높이 35m 의 추출기 꼭대기에서 약 1.2cm 라 무시한다 - "모델 문제" 참고.
  - Unity 가 FBX 를 오른손 -> 왼손 좌표로 바꾸며 노드 로컬 위치의 X 를 뒤집는다 (예: 포탑 Socket_Muzzle_01 은 Blender x = -0.32 인데 Unity 로컬 x = +0.32). 월드 방향(소켓 +Z = 모델 앞)은 맞으므로 코드는 로컬 좌표 부호에 기대지 않는다.
  - 모델 한 개의 렌더러 수가 많다 (추출기 Lv1 151 / Lv2 207 / Lv3 324 / Lv4 411 / Lv5 497, 레이더 115, 송전탑 158, 발사대 130). 성능 영향은 6단계에서 잰다.
  - 실제 키보드/마우스 흐름과 게임 화면의 색 · 밝기 판단은 사람이 봐야 한다.

## 단계 2: 프리팹 시각 교체

- 상태: 완료 (컴파일 error CS 0 / warning CS 0, EditMode 304/304, PlayMode 485/485 통과 - 마지막 전체 실행 `a2j`)
- 커밋: `[에셋연결-2단계] 프리팹 시각 교체 (임시 도형 -> 아트 모델)` (해시는 `git log --oneline --grep "에셋연결-2단계"` 로 확인)
- 구현 요약:
  - **프리팹 15종 + 파편 · 운석 · 미사일 · 플레이어를 모델로 교체** (`Assets/Scripts/Editor/ArtPrefabs.cs`, `PrefabFactory` 가 `-Mode build` 때마다 다시 만든다): 추출기 Lv1~5 · 포탑 · 미사일 발사대 · 레이저 · 보호막 발생기 · 레이더 · 송전탑(PowerTower) · 발사대 · 송신기 · 수신기 · 미사일 · 운석 소/중/대 · 파편 · 플레이어(+권총). 구조는 **루트(게임 로직 컴포넌트 + 콜라이더) > `Visual`(회전 0) > FBX 프리팹 인스턴스**다. 모델 루트의 X -90°(FBX 축 변환)는 초기화하지 않는다 (테스트가 단정). FBX 파일을 같은 이름으로 교체하면 프리팹이 따라간다 (프리팹 인스턴스로 연결).
  - **콜라이더**: 메시 콜라이더 없이 모델 크기에 맞춘 박스/캡슐이 루트에 하나씩. 추출기는 **지상 부분만** (높이 10/14/19/26/35m, 지하 드릴 4/7/11/16/22m 는 지면 아래로 들어가고 콜라이더가 감싸지 않는다), 포탑 · 미사일 발사대 · 레이저 · 보호막 · 송수신기는 캡슐, 레이더 · 송전탑 · 발사대 · 추출기는 박스.
  - **전선 고정점 = `Socket_Wire`**: 건물마다 옆(모델 오른쪽 가장자리 + 1.0m)에 `WirePole` 모델을 세우고 그 `Socket_Wire`(높이 2m)를 건물의 `wireAnchor` 로 쓴다. 송전탑은 PowerTower 꼭대기의 자기 `Socket_Wire`(12m)가 고정점이다 (전선 규칙 자체는 그대로).
  - **운석 · 파편 변형 무작위** (`VisualVariants`): 소/중/대 각 3종, 파편 3종을 프리팹 안에 모두 넣고 생성(Awake)할 때 하나만 남긴다. 무작위 회전도 준다. 자체 `System.Random` 을 써서 `UnityEngine.Random` 수열(운석 생성 방향 · 낙하 지점 · 같은 시드 웨이브 비교 테스트)을 건드리지 않는다.
  - **건설 유령(`BuildPreview`)**: 모델은 서브메시가 렌더러마다 여러 개(재질 슬롯 4)라서 슬롯마다 유령 재질을 입힌다 (슬롯 수만큼 반복 배열, 재질이 같으면 다시 입히지 않는다).
  - **플레이어**: `Model`(회전 0) 아래에 Player 모델(Humanoid) 과 권총 모델. 권총은 우선 오른쪽 허리 앞에 두었다 (5단계가 오른손 뼈 부착 · 차렷 자세 · 1인칭 숨김을 맡는다). 발사 위치는 권총의 `Socket_Muzzle`. 캡슐 콜라이더 · 카메라 리그 참조(`bodyModel`)는 그대로.
  - **임시 보조 노드**: 포탑 · 미사일 발사대는 `Head`/`Muzzle`, 레이저는 `Emitter` 를 모델의 Pitch 노드 · 소켓 위치에 만들어 둔다 (조준 코드가 아직 이것을 쓴다 - 4단계가 모델의 Yaw/Pitch/Socket 로 대체하고 지운다).
  - **그대로 둔 것**: 로켓(기본 도형, 곧 우주선으로 교체), 낙하 지점 표시, 소행성 · 행성 메시, 보호막 돔(반투명 구, 건설 유령에서는 뺀다).
- 정한 방식:
  - 전선 기둥 해석: 명세의 "전선 기둥"을 건물마다 옆에 놓는 WirePole 로 해석했다 (건물의 전선 고정점이 곧 그 기둥의 Socket_Wire). 송전탑만 자기 모델의 소켓을 쓴다.
  - 운석 시각 크기: 루트 스케일은 `Meteor.Init` 이 설정 지름(`visualRadius x 2` = 2.4 / 5 / 10m)으로 정하므로, 시각부(`Visual`) 스케일을 1/모델 지름(2 / 5 / 10m)으로 두어 곱하면 설정 지름이 된다 (소형만 모델 2.0m -> 2.4m 로 x1.2). 구 콜라이더 반지름은 0.5 그대로 (루트 스케일이 곱해진다). 눈에 보이는 가장 긴 변이 설정 지름과 같음을 테스트가 잰다.
  - 파편은 모델 지름 0.5m 그대로 쓴다 (스케일 1).
  - 발광 구분: 모든 모델이 공유 재질 4종을 써서 건물을 발광색으로 가를 수 없다 -> 기존 '발광색 · 도형 구성으로 구분' 테스트를 '모델 구성(렌더러 수 · 삼각형 수 · 콜라이더 크기)으로 구분'으로 바꿨다 (사람이 보는 구분은 모델 모양이다).
- 검증 수치 (로그 [METRIC] 값 그대로):
  - `[METRIC] 프리팹 시각부: 15개가 '회전 0 인 Visual 부모 > FBX 프리팹 인스턴스' 구조이고 모델 루트 회전 X -90° 를 그대로 둔다`
  - `[METRIC] 프리팹 렌더러: 교체한 프리팹의 렌더러 2975개에 기본 도형 0개, 모두 Assets/Art/Materials 의 공유 재질 (로켓은 임시 모양 그대로)`
  - `[METRIC] 콜라이더: Extractor_L1 Box 8.0x10.0x5.9 (모델 8.0x14.0x5.9) / L2 Box 11.0x14.0x8.1 / L3 Box 14.0x19.0x10.4 / L4 Box 18.0x26.0x13.3 / L5 Box 24.0x35.0x17.8 / Turret Capsule 2.2x3.0 / MissileLauncher Capsule 2.2x3.0 / Laser Capsule 2.6x4.0 / ShieldGenerator Capsule 2.9x4.0 / Radar Box 8.1x6.0x7.4 / Pylon Box 5.5x12.0x3.1 / LaunchPad Box 15.0x3.0x15.0 / Transmitter Capsule 3.2x8.0 / Receiver Capsule 3.2x8.0`
  - `[METRIC] 전선 고정점: 건물 프리팹 13개는 건물 옆 WirePole 의 Socket_Wire(높이 2m), 송전탑은 PowerTower 꼭대기 Socket_Wire(12m)`
  - `[METRIC] 프리팹 렌더러/삼각형(전선 기둥 포함)`: 추출기 Lv1 189개/11246 · Lv2 245/13198 · Lv3 362/16646 · Lv4 449/19042 · Lv5 535/23310, 포탑 105/8900, 미사일 발사대 113/10252, 레이저 101/8548, 보호막 80/7976, 레이더 153/10908, 송전탑 158/6284, 발사대 168/9644, 송신기 113/10056, 수신기 119/10224, 미사일 11/1730
  - `[METRIC] 운석 생성 60번씩: Small 변형 20/21/19 회전 60종, Medium 변형 23/21/16 회전 60종, Large 변형 24/15/21 회전 60종` / `[METRIC] 파편 생성 60번: 변형 16/21/23` / `[METRIC] 변형 고르기 20번 전후의 UnityEngine.Random 수열 8개가 같다`
  - `[METRIC] 운석 보이는 크기: Small 설정 지름 2.4m, 보이는 가장 긴 변 2.40~2.40m / Medium 5.00 / Large 10.00` (회전을 푼 축 정렬 경계)
  - `[METRIC] 건설 유령: 모델 건물 14종 모두 유령 재질이 모든 서브메시 슬롯(2891개)에 입혀진다`
  - 성능 참고 (6단계에서 번갈아 재측정): 부하 세계(건물 40 + 운석 60, 시점 A, 소행성 5개 켬) 실제 Unity 루프 프레임 시간 평균 **32.6ms (30.7 fps)**, 스크립트 Update + LateUpdate 합계 1.44ms. 2차 P단계의 같은 조건은 **2.726ms (366.8 fps)**. 비용 거의 전부가 렌더링(렌더러 약 8천 개 - 추출기 Lv5 9개만 4,815개)이다. 이 PC 는 Intel Iris Xe 내장 GPU 이고 에디터 PlayMode 값이다.
- 갱신한 기존 테스트와 이유 (삭제 · 약화 없음):
  - **정점을 읽는 테스트** (`PrecisionPlayTests.VertexWorldPositions_...`, `AsteroidWalkPlayTests.TheCameraAndTheRenderedVertices_...`, 그리고 이를 다시 도는 `FinalPerformancePlayTests.PrecisionRecheck_...`): 모델 메시는 읽기 불가(`isReadable=false`, 메모리)라 정점을 읽을 수 없다 -> 포탑에 탐침 큐브(`TestWorld.AddProbeCube`)를 붙여 같은 검사(떨림 한계)를 한다.
  - `DefenseBuildPlayTests.CostsAndPrefabs_AreWiredForAllKinds` (콜라이더 단정: 캡슐 -> 박스/캡슐 하나), `TheThreePrefabs_AreToldApartByColourAndShape` -> `..._AreToldApartByTheirModels_AndKeepTheEmissionPeakRule` (발광색 -> 모델 구성, 발광 피크 1.8 이하 유지).
  - `ExtractorPlayTests.EachLevel_HasItsOwnPrefab_DifferingInHeightAndColor` -> `..._DifferingInHeightAndSize` (캡슐 높이 -> 박스 높이 10/14/19/26/35, 너비 8/11/14/18/24, 단계마다 커짐).
  - `LaunchPadBuildPlayTests` · `PylonBuildPlayTests` · `RadarBuildPlayTests` · `TransmissionBuildPlayTests` 의 프리팹 테스트: 색 · 기본 도형 구성 · 임시 도형 구조 단정을 `ModelPrefabChecks`(모델 구성 구분 + 기본 도형 없음 + 루트 박스/캡슐 하나 + 발광 피크 + 전선 고정점)로 바꿨다. 연결선 재질 검사, 로켓 프리팹 검사, 10종이 서로 다른 프리팹 에셋이라는 검사는 그대로 둔다.
  - `VisualSmokePlayTests`: HUD 컷 58 은 15m 발사대(전 컷에서 14m 앞에 둔 것)가 '정면 9m 수신기' 조준선을 가려 치웠고, 로켓 컷 39 는 옛 `Ring` 노드 참조를 없애고 큰 발사대에 맞게 카메라 · 간격을 넓혔다.
  - `FinalPerformancePlayTests.SystemCpuCosts_...` + `PerfWorld.PerfMeteors.Replenish`: 프레임이 길어지면(32ms) 같은 프레임 수(720) 동안 월드 시간이 더 흘러 낮은 고도 운석이 측정 도중 지표에 닿아 60 -> 35개로 줄었다. 회차 시작(`ResetState`)마다 사라진 운석을 같은 크기로 다시 채워 60개 부하를 지킨다 (회차 끝에 부족하면 기존대로 '측정 무효' 경고만 남긴다).
  - 새 테스트: EditMode `ArtPrefabTests` 10개, PlayMode `ArtPrefabPlayTests` 6개, 공용 검사 `ModelPrefabChecks`.
- 막힘 / 미해결:
  - **성능** (위 참고): 렌더러 수가 많아 프레임 시간이 크게 늘었다. 6단계에서 번갈아 재측정하고, 모델 모양은 건드리지 않는 방식(작은 부품의 그림자 끄기 · 거리별 부품 숨김 등)으로 줄일 수 있는지 본다.
  - 발사대 점유 15m x 15m 인데 `rocket.landingOffsetMeters` 는 8m, 건설 최소 간격은 8m: 3단계에서 건물별 점유 반경으로 바꾸고 마이그레이션한다.
  - 송수신기 모델 높이 8m 대 `transmission.antennaHeight` 6m: 4단계에서 접시 높이를 보고 정한다.
  - 도구: 다른 Unity 프로젝트가 같이 돌면 `Tools/unity-run.ps1` 의 `Start-Process -Wait` 가 고아가 된 `Unity.Licensing.Client.exe` 를 기다리며 끝나지 않을 수 있다 (결과 xml 은 이미 있음). 이때는 스크립트(powershell) 프로세스를 끝내고 다음 모드를 따로 실행한다.
- 모델 문제 (코덱스에 넘길 것): 이 단계에서 새로 발견한 것 없음 (1단계의 모델 루트 X 270.02° 0.02° 어긋남 그대로).

## 단계 3: 건물별 점유 반경 (전역 최소 간격 8m 대체)

- 상태: 완료 (컴파일 error CS 0 / warning CS 0, EditMode 310/310, PlayMode 492/492 통과 - 마지막 전체 실행 `a3f`)
- 커밋: `[에셋연결-3단계] 건물별 점유 반경 (전역 최소 간격 8m 대체)` (해시는 `git log --oneline --grep "에셋연결-3단계"` 로 확인)
- 구현 요약:
  - `build.minSpacing`(8m) 필드를 없애고 `build.footprint`(`FootprintConfig`)를 새로 만들었다: 건물 14종(추출기는 레벨마다)의 점유 반경과 여백(gap) 1.0m. 값은 전부 GameConfig 에 있다.
  - 새 건물은 같은 천체의 모든 기존 건물에 대해 중심 거리가 (새 반경 + 그 건물 반경 + 여백) 이상이어야 지을 수 있다 (`BuildingService.HasClearance(body, point, radius, ignore)` / `Blocker`, `Building.FootprintRadius`, 순수 규칙 `BuildRules.RequiredDistance`). 다른 천체의 건물은 보지 않는다.
  - 추출기 업그레이드: 다음 레벨 반경으로 같은 검사를 한다(자기 자신은 뺀다, `BuildingService.UpgradeBlocker`). 겹치면 "공간 부족 (Lv.N 점유 반경 R m 가 <건물 이름> 와 겹칩니다)" 로 거절하고 자원은 쓰지 않는다. 조준 패널의 업그레이드 줄에도 미리 "(공간 부족)" 이 붙는다 (`HudView.ExtractorUpgradeLine`).
  - 로켓이 플레이어를 내려놓는 거리 `rocket.landingOffsetMeters` 8m -> 13m (발사대 모델 15m x 15m, 점유 반경 10.7m 밖).
  - 마이그레이션 11단계: `build.footprint` 새 그룹을 코드 기본값으로, 착륙 거리는 옛 기본값 8 그대로인 에셋만 13 으로 (사용자가 고친 값은 보존). `minSpacing` 은 필드가 없어져서 에셋 파일에서는 다시 저장될 때 사라진다.
- 정한 방식:
  - 반경 정의: 건물 원점에서 건물이 땅에 차지하는 가장 먼 곳까지의 거리 = 모델 바닥 네 모서리까지의 거리와 건물 옆 전선 기둥 끝(모델 오른쪽 가장자리 + 1m + 기둥 반폭 0.35m) 중 큰 값을 0.1m 단위로 올린 값. 그래서 어느 방향으로 돌려 놓아도 모델과 전선 기둥이 원 안에 든다 (콜라이더 100,352가지 자세 검사로 확인).
  - 반경: 추출기 Lv1~5 5.4 / 6.9 / 8.8 / 11.2 / 15.0, 포탑 2.5, 미사일 발사대 2.5, 레이저 2.7, 보호막 발생기 2.8, 레이더 5.7, 송전탑 3.2 (전선 기둥 없음), 발사대 10.7, 송신기 3.0, 수신기 3.2. 여백 1.0m (플레이어가 지나다닐 틈).
  - 업그레이드는 공간을 먼저 보고 자원은 그 뒤에 쓴다 (거절하면 자원이 그대로).
  - 건설 판정은 두 건물 위치 사이의 직선 거리로 본다 (행성 반지름 6000m, 소행성 150m 에서 호와 현의 차이는 필요 거리 규모에서 6cm 이하).
- 검증 수치 (로그 [METRIC] 값 그대로):
  - `[METRIC] 건물 사이 필요 거리: 포탑-포탑 6.0m (가장 가까운 쌍), 추출기 Lv5-Lv5 31.0m (가장 먼 쌍), 발사대-발사대 22.4m, 추출기 Lv1-포탑 8.9m (전역 최소 간격은 8m 였다)`
  - `[METRIC] 점유 반경 쌍 검사: 기존 건물 14종 x 새 건물 10종 x 거리 4곳 = 560번, 필요한 중심 거리 6.0m ~ 26.7m (모두 반경 합 + 여백 1m 미만 TooClose / 이상 Ok)`
  - `[METRIC] 콜라이더 겹침 검사: 건물 14종의 모든 쌍 196개 x 방위 8 x 방향 8 x 8 = 100352가지 자세에서 필요한 거리(최소 6.0m)에 두면 겹침 0`
  - `[METRIC] 같은 자리 판정: 포탑 옆 7m 에서 작은 건물 7종 Ok / 추출기 Lv1 · 레이더 · 발사대 TooClose, 9.5m 에서는 발사대만 TooClose`
  - `[METRIC] 업그레이드 공간: 추출기 Lv1 - 포탑 9.7m (Lv1 필요 8.9m < 9.7m < Lv2 필요 10.4m)` -> 공간 부족 거절, 거절 때 자원 변화 0, 문구에 공간 부족 · Lv.2 · 이웃 이름, 이웃을 치우면 Lv2 로 올라가고 새 추출기는 Lv2 반경을 읽는다.
  - 점유 반경 표는 `FootprintTests` 가 모델 바닥 크기와 전선 기둥 위치에서 다시 계산해 설정값과 0.1m 안에서 같음을 단정한다.
- 갱신한 기존 테스트와 이유 (삭제 · 약화 없음, 전역 8m 를 건물별 반경으로 바꾼 데 따른 기대 값 변경):
  - 간격 단정: `BuildPlayTests`(이름 `Placement_IsRefusedBelowTheFootprintDistance_AndAllowedFromIt`) · `LaunchPadBuildPlayTests` · `PylonBuildPlayTests` · `RadarBuildPlayTests` · `TransmissionBuildPlayTests` · `DefenseBuildPlayTests` (같은 종류 둘의 반경 합 + 여백), `AsteroidBuildRulesPlayTests`(발사대 둘 22.4m, 발사대 옆 포탑 14.2m), `CelestialBodyPlayTests`(`HasClearance` 에 반경을 넘긴다).
  - 자리 간격: `AsteroidBuildRulesPlayTests` 두 곳과 `AsteroidFacilitiesPlayTests` 는 종류마다 다른 자리를 12~14m 간격으로 잡았는데 가장 큰 발사대 쌍이 22.4m 라 24m 로 넓혔다. `PylonPowerPlayTests` 는 포탑 A 를 10m -> 12m (추출기 Lv2 필요 10.4m 보다 멀게, 그래야 업그레이드 단계가 거절되지 않는다).
  - 착륙 거리: `RocketConfigAndTextTests` · `RocketMathTests` (8 -> 13, 발사대 받침 3m -> 점유 반경 10.7m), `RocketFlightPlayTests` (하드코딩 8m -> 설정의 착륙 거리).
  - `PylonLinkMathTests` (송전탑 반경 > 최소 간격 8m -> 가장 큰 건물 쌍(추출기 Lv5 둘 + 여백)), `GameConfigMigrationTests` (11단계 항목 수 · YAML 정규식 · 착륙 거리 13 · 점유 반경 그룹 · 11단계 보존 검사).
  - 새 테스트: EditMode `FootprintTests` 6개, PlayMode `FootprintPlayTests` 7개.
- 막힘 / 미해결:
  - 성능 부하 세계(`PerfCluster`)는 9m 격자로 건물을 직접 세워서(건설 규칙을 거치지 않는다) 큰 모델끼리 겹쳐 있다. 6단계에서 P단계와 같은 조건의 비교용과 현실적인 배치 중 무엇으로 잴지 정한다.
  - 송수신기 모델 높이 8m 대 `transmission.antennaHeight` 6m: 접시 높이 6.2~6.4m (4단계에서 접시 조준과 함께 본다).
- 모델 문제 (코덱스에 넘길 것): 새로 발견한 것 없음. 참고로 레이더 모델은 앞뒤로 치우쳐 있어(y -3.93 ~ +3.43) 원점에서 모서리까지가 5.65m 다.

## 단계 4: 조준 · 소켓 · 기계 동작

- 상태: 완료 (컴파일 error CS 0 / warning CS 0, EditMode 312/312, PlayMode 506/506 통과 - 마지막 전체 실행 `a4c`)
- 커밋: `[에셋연결-4단계] 조준 · 소켓 · 기계 동작` (해시는 `git log --oneline --grep "에셋연결-4단계"` 로 확인)
- 구현 요약:
  - **조준 장치 `AimRig`** (`Assets/Scripts/Runtime/Buildings/AimRig.cs`): 모델의 Yaw / Pitch 노드를 노드의 **실제 로컬 축**으로 돌린다 - Yaw = 노드의 로컬 Z, Pitch = 노드의 로컬 X (Unity 의 Y 가 위라고 가정하지 않는다). 월드 공간에서 푼다: 위쪽 축 둘레로 수평 각도를 맞춘 뒤 포신의 오른쪽 축 둘레로 고도를 맞춘다. 노드 부모의 회전(FBX 축 변환 X -90°)에 상관없이 같은 답이고, 목표가 바로 위여도 안정적이다. 방향의 기준은 소켓: 포신 방향 = 소켓 transform.forward 의 평균, 시작점 = 소켓 위치의 평균.
  - **포탑**: Turret_Yaw / Turret_Pitch 를 `turret.turnSpeedDeg`(기존 설정)로 돌려 조준하고, 총알(예광)은 포구 소켓 Socket_Muzzle_01 / 02 에서 **번갈아**, 소켓의 위치에서 소켓의 transform.forward 로 표적까지의 거리만큼 나간다. 피해는 전과 같이 조준 오차가 허용 범위 안일 때 표적에 바로 준다.
  - **미사일 발사대**: MissileLauncher_Yaw / Pitch 로 표적 쪽에 바로 맞추고(예전 머리처럼 회전 시간 없음) 미사일은 Socket_Missile_01~04 에서 번갈아 소켓의 위치 · transform.forward 로 나간다 (이후 유도).
  - **레이저**: Laser_Yaw / Pitch 로 표적 쪽에 바로 맞추고 빔은 Socket_Beam 에서 시작한다 (빔 방향 = 소켓 forward, 조준이 바로 맞으므로 끝이 표적).
  - **레이더**: Radar_Dish 가 로컬 Z 둘레로 천천히 돈다 (`motion.radarDishDegPerSecond` 15도/초 x 전력 효율, 전력이 없으면 멈춘다).
  - **송수신기**: *_Dish 가 짝의 안테나 지점을 향한다 (매 프레임 바로, 연결이 끊겨도 짝이 있으면 그쪽, 짝이 없으면 마지막 방향). 접시 앞쪽 = Socket_Beam 의 forward.
  - **추출기 `ExtractorMotion`**: Drill / Gear / (Lv5) AuxDrill_01 · 02 는 로컬 Z 둘레로 돌고 Piston_0N_Slider 는 로컬 Z 로 manifest 의 stroke 만큼 왕복한다. 속도는 전력망 충족률에 비례 (0 이면 멈춤). 설정은 새 그룹 `motion`.
  - 프리팹 빌더(`ArtPrefabs`)가 모델 안의 노드 44개를 이름으로 찾아 컴포넌트에 잇는다. 2단계의 임시 보조 노드(Head / Muzzle / Emitter)는 없앴다. 마이그레이션 12단계(`motion` 그룹)를 추가했다.
- 정한 방식:
  - 드릴은 + 방향, 기어와 보조 드릴은 반대 방향으로 돈다 (맞물려 보이게). 속도 드릴 120 / 기어 60 / 보조 드릴 180 도/초, 피스톤 0.5회/초 (모두 `motion` 설정, 충족률 100% 기준).
  - 피스톤: manifest 에는 행정(stroke_m)만 있고 정지 위치가 행정의 어느 쪽인지는 없어서 **정지 위치를 가운데로 +-행정/2** 를 오간다. 피스톤마다 반 주기씩 어긋난다. 행정은 Lv1~5 0.47 / 0.69 / 0.91 / 1.13 / 1.35m (코드의 표 `ArtModels.ExtractorPistonStroke`, 아트 저장소가 있는 PC 에서는 테스트가 manifest 와 맞는지 확인).
  - 송수신기 모델에는 방위 노드가 없어서 접시 노드 하나를 방위(건물의 위쪽 축 둘레, 접시 자기 위치를 중심으로)와 고도(자기 로컬 X)로 함께 돌린다 - "모델 문제" 참고.
  - 미사일 발사대 · 레이저는 회전 시간을 두지 않는다 (새 수치를 늘리지 않으려고 예전 동작을 그대로 두었다). 포탑만 기존 `turnSpeedDeg` 로 돈다.
  - 송수신기 연결선은 그대로 안테나 지점(건물 위 6m, 설정)에서 나간다: 접시 소켓(6.2~6.4m 높이, 접시 앞 1.6m)과 조금 어긋나지만 선 길이가 수백 m 라 눈에 띄지 않는다.
- 검증 수치 (로그 [METRIC] 값 그대로):
  - `[METRIC] 포탑 조준 오차 (Pitch 노드 기준, 표적 30m): (0도, 8도) 0.000도, (100도, 35도) 0.000도, (-160도, 72도) 0.000도, (0도, 89.5도) 0.020도 - 모두 1도 이하 (정면 낮게 / 옆 100도 높게 / 뒤 160도 높이 / 바로 위)`
  - `[METRIC] 미사일 발사대 조준 오차 (표적 40m): (0도, 8도) 0.028도, (100도, 35도) 0.000도, (-160도, 72도) 0.000도, (0도, 89.5도) 0.000도` / `[METRIC] 레이저 조준 오차 (표적 35m): (0도, 8도) 0.000도, (100도, 35도) 0.000도, (-160도, 72도) 0.028도, (0도, 89.5도) 0.000도`
  - `[METRIC] 포탑 발사: 첫 발 Socket_Muzzle_01 / 둘째 발 Socket_Muzzle_02 위치 오차 0.00000m / 방향 오차 0.0000도` , `[METRIC] 미사일 발사: 소켓 4개에서 번갈아 (8발) 위치 오차 0.00000m / 방향 오차 0.0000도`, `[METRIC] 레이저 빔: 시작점 오차 0.00000m, 빔 방향과 소켓 forward 의 차이 0.0000도`
  - `[METRIC] 송수신기 접시가 짝을 향한 오차: 행성 방위 0도 0.0000 / 120도 0.0000 / 250도 수신기 0.0198도, 소행성 L1 (고도각 -61.7도, 거리 13364m) 0.0000도` (모두 1도 이하)
  - `[METRIC] 노드/소켓 이름: 포탑 Yaw · Pitch · 포구 2 / 미사일 발사대 Yaw · Pitch · 소켓 4 / 레이저 Yaw · Pitch · 빔 소켓 / 송수신기 접시 + Socket_Beam / 레이더 접시 = 14개를 생성된 건물에서 이름으로 모두 찾았다` + `[METRIC] 조준/동작 노드 연결: ... = 44개를 이름으로 찾아 프리팹에 이었다`
  - `[METRIC] 추출기 드릴 회전 속도: Lv1~5 모두 충족률 0% 0.0도/초 / 50% 60.0도/초 / 100% 120.0도/초` (기어 반대로 60, Lv5 보조 드릴 반대로 180, 회전축은 로컬 Z 로 돌려도 그대로)
  - `[METRIC] 피스톤 슬라이더 왕복: Lv1 행정 0.470m / Lv2 0.690 / Lv3 0.910 / Lv4 1.130 / Lv5 1.350 (manifest 와 같음), 피스톤 2 / 2 / 2 / 4 / 4개`, 충족률 0 이면 정지, 충족률 50% 는 100% 의 절반 속도
  - `[METRIC] 레이더 접시 회전: 효율 0% 0도/초, 100% 15.0도/초, 50% 7.5도/초` / `[METRIC] 실제 Update 루프 0.50초: 충족률 0.455 -> 드릴 27.3도 (기대 27.3), 레이더 접시 3.41도 (기대 3.41)`
  - 스크린샷(`VisualSmokePlayTests` 컷 47): 송신기와 수신기의 접시가 서로를 마주 보고 노란 연결선이 두 접시 사이를 잇는다. 눈으로 확인: 레이더 접시, 레이저가 위쪽 표적을 향해 서 있는 모습이 자연스럽다.
- 갱신한 기존 테스트와 이유 (삭제 · 약화 없음):
  - `MissileLauncherPlayTests.Launch_AimsTheTubesAndTheMissileAtTheTarget`: 미사일이 소켓의 위치 · forward 로 나가므로 "발사 방향 = 소켓 forward(0.01도 이하), 발사 위치 = 소켓 위치, 소켓에서 본 표적과의 시차 2도 이하, 발사 장치 노드의 조준 오차 0.5도 이하" 로 바꿨다 (예전에는 발사 방향 = 표적 방향이었고 시차가 없었다. 소켓은 발사 장치 축에서 최대 0.9m 비껴 있어 45m 에서 약 0.6도 시차가 생기고 유도가 이어서 맞춘다).
  - `GameConfigMigrationTests`: 12단계 항목 수 · 버전별 블록 · YAML(`motion` 그룹) · 코드 기본값 · 사용자 값 보존 (버전 11 블록 추가).
  - 새 테스트: EditMode `ArtPrefabTests` 2개 (노드 연결 · 피스톤 행정), PlayMode `MachineAimPlayTests` 9개, `MachineMotionPlayTests` 4개.
- 막힘 / 미해결:
  - 성능 (2단계 기록 그대로): 6단계에서 재측정과 완화를 본다. 이번 전체 PlayMode 실행 시간이 1362초로 늘었다 (3단계 698초) - 이 PC 에서 다른 작업이 같이 돌았는지 6단계에서 번갈아 재측정한다.
- 모델 문제 (코덱스에 넘길 것):
  - **송신기 / 수신기 모델에 방위(Yaw) 노드가 없다**: 노드는 `*_Dish`(고도 축 = 로컬 X) 하나뿐이고 받침 팔 · 칼라는 정적 메시라서, 접시를 방위까지 돌리면 접시만 제자리에서 돈다. `*_Yaw` 노드(로컬 Z, 접시와 받침 팔을 자식으로)를 추가해 주면 코드가 그것으로 방위를 돌릴 수 있다.
  - 추출기 피스톤 슬라이더의 정지 위치가 행정의 어느 쪽인지(펼친 상태 / 접은 상태 / 가운데) manifest 에 없다. 지금은 가운데 기준 +-행정/2 로 움직인다.

## 단계 5: 플레이어 모델 · 권총 · 1인칭 숨김

- 상태: 완료 (컴파일 error CS 0 / warning CS 0, EditMode 312/312, PlayMode 513/513 통과 - 마지막 전체 실행 `a5b`)
- 커밋: `[에셋연결-5단계] 플레이어 차렷 자세 · 권총 부착 · 1인칭 숨김` (해시는 `git log --oneline --grep "에셋연결-5단계"` 로 확인)
- 구현 요약:
  - **`PlayerAvatar`** (`Assets/Scripts/Runtime/Player/PlayerAvatar.cs`, 플레이어 프리팹의 `Model` 에 붙는다): 모델이 맡는 자세 · 권총 위치 · 몸체 보이기를 한 곳에서 한다. 카메라 장치(`PlayerCameraRig`)가 카메라를 놓은 직후 `Apply` 를 부른다 (`bodyModel.SetActive` 를 대신한다).
  - **차렷 자세 (3인칭)**: 모델은 T 자세로 가져와지므로 시작할 때(Awake) 위팔 뼈(LeftUpperArm / RightUpperArm)만 월드 방향으로 돌려 양팔을 아래로 내린다 (몸 바깥으로 10도). 뼈 회전만 쓴다 - 걷기 같은 애니메이션 없음, 컨트롤러 없는 Animator 는 뼈를 덮어쓰지 않는다 (프레임이 흘러도 그대로임을 테스트). 아래 팔 · 손 · 손가락은 위팔의 자식이라 따라온다.
  - **권총 (3인칭)**: 시작할 때 오른손 뼈(RightHand)의 자식으로 옮긴다. 권총을 캐릭터 앞쪽을 향하게 두고 **Socket_Grip 을 손바닥 위치**(손목과 가운뎃손가락 첫 마디의 가운데)에 맞춘다. 손이 움직이면 같이 간다.
  - **1인칭**: 몸체 메시는 안 보이지만 **그림자는 그대로**다 - 렌더러를 끄지 않고 `ShadowCastingMode.ShadowsOnly` 로 바꾼다 (몸체 오브젝트도 켜진 채라 뼈 · 그림자가 살아 있다). 권총은 카메라 앞에 고정되어 총구(Socket_Muzzle)가 카메라 기준 오른쪽 0.18 / 아래 0.15 / 앞 0.6m 에 온다 (예전 1인칭 궤적 시작 위치와 같다).
  - **사격 위치 = 권총의 Socket_Muzzle** (1인칭 · 3인칭 모두, `PistolWeapon.TracerStart`). 예전의 "1인칭이면 화면 기준 고정 위치" 분기는 없어졌다.
  - 설정: 새 그룹 `avatar` (팔 벌림 10도 / 1인칭 총구 오른쪽 0.18 · 아래 0.15 · 앞 0.6m), 마이그레이션 13단계.
- 정한 방식:
  - 팔은 곧게 내리지 않고 몸 바깥으로 10도 벌린다 (두꺼운 우주복 몸통에 파고들지 않게). 팔꿈치는 굽히지 않는다.
  - 권총은 팔이 아래로 내려와 있어도 총구가 캐릭터 앞쪽(수평)을 향한다 (손에 붙인 채로 방향만 정한다). 총구가 그립보다 0.25m 앞이다.
  - 몸체가 보이는 경계는 카메라 전환 보간 blend 0.15 (기존 값 그대로): 전환 시작 2프레임째에 나타난다.
  - 1인칭에서 몸체의 그림자에는 손에 든 권총이 빠진다 (권총은 카메라 앞에 있으므로). 권총 자신의 그림자는 드리운다.
- 검증 수치 (로그 [METRIC] 값 그대로):
  - `[METRIC] 플레이어 Avatar: isValid=True isHuman=True (생성된 플레이어에서), Animator 컨트롤러 없음, 몸체 렌더러 1개 (권총 제외)`
  - `[METRIC] 차렷 자세: 팔이 아래에서 바깥으로 9.99 / 9.99도 (설정 10도), 오른손 높이 0.91m, 회전이 바뀐 뼈 LeftUpperArm · RightUpperArm (팔 뼈만), 다시 적용해도 변화 0`
  - `[METRIC] 프레임 21개 뒤에도 팔 자세 그대로 (회전 변화 0.001도 미만, 아래에서 9.99도)`
  - `[METRIC] 3인칭: 몸체 렌더러 1개 보임 (그림자 켬), 권총은 오른손 뼈의 자식, Socket_Grip 과 손바닥 거리 0.0000m, 권총 방향과 캐릭터 앞쪽 0.000도, 총구가 그립보다 0.25m 앞`
  - `[METRIC] 1인칭: 몸체 렌더러 1개는 켜진 채 ShadowsOnly (메시 안 보임 + 그림자 유지), 권총 총구가 카메라 기준 (오른쪽 0.18 / 아래 0.15 / 앞 0.6m) 위치에서 0.00000m, 권총은 카메라와 같은 방향, 3인칭 <-> 1인칭 전환을 두 번 해도 상태가 같다`
  - `[METRIC] 카메라 전환 2프레임째(blend 0.200 > 0.15)에 몸체가 나타난다`
  - `[METRIC] 사격 위치: 1인칭 · 3인칭 모두 예광이 권총의 Socket_Muzzle 위치에서 시작한다 (오차 1mm 미만)`
  - 스크린샷(`VisualSmokePlayTests` 컷 02 · 36): 3인칭 플레이어가 양팔을 내린 차렷 자세로 서 있다 (T 자세가 아님). 건설 유령이 빨강인 컷 02 에서 "다른 건물과 너무 가깝습니다" 안내가 새 점유 규칙대로 나온다.
- 갱신한 기존 테스트와 이유 (삭제 · 약화 없음):
  - `PlayerPlayTests.PressingV_SwitchesBetweenFirstAndThirdPerson`: "1인칭에서 몸체 오브젝트가 꺼진다 / 3인칭에서 켜진다" -> "몸체 오브젝트는 계속 켜져 있고(그림자 유지) 몸체 메시가 1인칭에서 안 보이고 3인칭에서 보인다"로 (요구가 바뀌었다: 1인칭에서도 그림자 유지).
  - `ArtPrefabTests.ThePlayerPrefab_HasTheHumanoidModelAndThePistol_WithTheMuzzleSocket`: 카메라 장치가 `bodyModel` 이 아니라 `PlayerAvatar` 를 안다 + 아바타의 뼈 · 소켓 참조(Hips / 팔 / 손 / 가운뎃손가락 / Socket_Grip / Socket_Muzzle)가 이름대로 이어져 있다.
  - `GameConfigMigrationTests`: 13단계 항목 수 · 버전별 블록 · YAML(`avatar` 그룹) · 코드 기본값 · 사용자 값 보존 (버전 12 블록 추가).
  - 새 테스트: PlayMode `PlayerAvatarPlayTests` 7개.
- 막힘 / 미해결:
  - 아트 쪽이 스킨 변형을 검사한 범위는 팔 35도 굽힘이다. 여기서는 T 자세에서 팔을 약 80도 내리므로 어깨 · 겨드랑이 변형이 거슬리는지는 사람이 3인칭에서 봐야 한다 (스크린샷에서는 자연스럽다).
  - 성능 (2단계 기록 그대로): 6단계에서 재측정과 완화를 본다.
- 모델 문제 (코덱스에 넘길 것): 새로 발견한 것 없음 (참고: Player 는 렌더러 하나로 된 연속 스킨 메시다 - 몸체 보이기는 이 렌더러의 그림자 모드로 한다).

## 단계 6: 분홍색 · 렌더러 점검 / 성능(건물 부품 합치기) / 스크린샷 일괄 촬영

- 상태: 완료 (컴파일 error CS 0 / warning CS 0, EditMode 315/315, PlayMode 516/516 통과 - 마지막 전체 실행 `a6f`)
- 커밋: `[에셋연결-6단계] 건물 모델 부품 합치기 (성능) + 분홍색 · 렌더러 점검 + 스크린샷 일괄 촬영` (해시는 `git log --oneline --grep "에셋연결-6단계"` 로 확인)
- 구현 요약:
  - **분홍색 · 렌더러 점검**: ① 정적 (EditMode `ArtPrefabTests.EveryGamePrefab_HasRenderers_AndNoRendererHasAMissingMaterialOrAnErrorShader`): 카탈로그의 프리팹 23종(플레이어 · 건물 14종 · 미사일 · 충격 표시 · 로켓 · 파편 · 소행성 · 운석 3종)이 모두 켜진 렌더러를 1개 이상 가지고, 모든 렌더러의 재질 슬롯이 비어 있지 않으며 셰이더가 오류 셰이더(`Hidden/InternalErrorShader`)도 미지원 셰이더도 아님을 단정한다 (카탈로그의 재질 10종도 같다). ② 화면 (PlayMode `ArtShowcasePlayTests`): 아래 스크린샷 22장 모두에서 분홍색(마젠타) 화소를 센다.
  - **성능 문제의 발견**: 모델 한 개가 렌더러 100~500개(건물 프리팹 14종의 원래 부품 합계 2,890개)라서, 2차 P단계의 부하 세계(건물 40 + 운석 60, 시점 A)에서 드로우콜이 프레임당 15,229개 · 그림자 캐스터 7,665개가 되어 프레임 시간이 평균 37.2ms / 중앙값 30.1ms 였다 (`a5b`; 2차 P단계 기록은 부하 2.73ms). 건물 렌더러를 숨기는 실험에서 시간이 드로우콜 수에 거의 비례해 줄었다 (드로우콜 하나에 약 1.6µs, 이 PC 의 Intel Iris Xe).
  - **완화 - 건물 모델 부품 합치기 (`ModelCombiner`, `Assets/Scripts/Editor/ModelCombiner.cs`)**: `-Mode build` 가 건물 프리팹을 만들 때 부품 렌더러를 (움직이는 덩어리 x 재질)마다 메시 하나로 합친다. 덩어리 = 회전 · 왕복하지 않는 부분 전체(건물 루트) 하나 + 움직이는 노드(Yaw / Pitch / 드릴 / 기어 / 보조 드릴 / 피스톤 슬라이더 / 레이더 · 송수신기 접시) 하나하나. 합친 메시는 그 덩어리의 자식(`Combined_<재질>`)이라 노드와 함께 움직이므로 조준 · 드릴 · 피스톤 · 접시 동작은 그대로다. 원래 부품 렌더러는 지우지 않고 꺼 둔다 (노드 구조 · 소켓 · FBX 프리팹 인스턴스와의 연결 유지). 합친 메시는 `Assets/Art/Combined/<프리팹>__<노드 이름|Static>__<재질>.asset` 153개(약 23MB)이고 같은 이름이면 GUID 를 유지하며 내용만 갱신한다. 삼각형 수 · 경계는 그대로다. 합치려면 원본 메시를 읽어야 해서 모델 가져오기 설정에 `isReadable = true` 를 더했다 (`ArtModels.ApplyImporterSettings`).
  - **건설 유령**: `BuildPreview.Rebuild` 는 꺼진 렌더러의 메시를 건너뛴다 (그러지 않으면 유령이 원래 부품 수백 개 + 합친 메시로 겹쳐 만들어진다).
  - **스크린샷 일괄 촬영 (`ArtShowcasePlayTests`, 1280x720)**: 기지 전경 2장(S1, S1b) + 건물 14종 가까이(S2) + 추출기 Lv1~5 나란히 + 서 있는 플레이어(S3) + 3인칭 플레이어 앞 · 뒤 · 옆 · 권총 가까이(S4a~d) + 1인칭 권총(S4e) = 22장. 성능 측정이 첫 회차마다 찍는 `P6_A_0~2` 가 같은 폴더에 같이 남는다. 저장 위치 `TestResults\shots_art\` (환경변수 `METEOR_SHOT_DIR`).
  - **성능 비교 테스트 (`FinalPerformancePlayTests.ViewA_FiftyBuildingsAndHundredMeteors_ComparedWithThePStageLoad`)**: 시점 A 에서 기본 세계 -> P단계 부하(건물 40 + 운석 60) -> 이번 부하(건물 50 + 운석 100)를 회차마다 월드를 다시 만들어 번갈아 3회씩 잰다 (워밍업 + 측정 프레임 수는 P단계 테스트와 같다). 건물 50개 = 5줄 x 10칸 (`PerfCluster.Rows50`), 운석 100개 = 탐지되는 70 + 안 되는 30 (`PerfMeteors.Spawn(gm, 70, 30)`).
  - **합친 메시 화소 비교 (`ArtCombinedMeshPlayTests`, 640x480)**: 같은 건물을 같은 카메라 · 같은 조명(Game 씬의 항성광 + 그림자)에서 (가) 원래 부품만 켜고 (나) 합친 메시만 켜서 찍어 화소 차이를 센다. 움직이는 노드를 돌려 둔 자세로도 비교한다 (건물 11종, 정지 자세 11컷 + 돌려 둔 자세 8컷 = 19컷).
- 정한 방식:
  - **완화 방법 = 재질별 메시 합치기**: 모델을 고치거나 줄이지 않는다는 규칙대로 **모양 · 삼각형 수 · 경계는 그대로 두고 그리는 횟수만** 줄인다. LOD · 컬링 거리 · 인스턴싱은 쓰지 않았다 (모양이 바뀌거나 설정이 늘어난다 - 가장 단순한 방법).
  - 합치는 시점은 `-Mode build` (결과는 에셋 + 프리팹으로 저장). **FBX 를 새 것으로 덮어쓰면 합친 메시는 `-Mode build` 를 다시 돌려야 갱신된다** (자동이 아님 - DevNotes 10장).
  - 합친 메시 이름 = `<프리팹>__<덩어리>__<재질>` 이라 다시 만들어도 같은 에셋(GUID)이다. 움직이는 노드를 추가하려면 `ArtPrefabs` 의 해당 `ModelCombiner.Bake(...)` 호출에 그 노드를 넘겨야 한다 (안 넘기면 움직이는 부품이 정적 덩어리에 구워져 안 움직인다 - 테스트 `TheCombinedMeshes_OfTheMovingNodes_...` 가 막는다).
  - 합치지 않는 것: 보호막 돔(`Dome`, 효과 범위를 보이는 구 - 건물 모양이 아니다), 선 · 궤적 렌더러, 스킨 렌더러(플레이어), 운석 · 파편 · 로켓(건물이 아니고 모델이 작다).
  - **플레이어 · 미사일 · 운석 · 파편은 그대로 둔다**: 렌더러가 건물보다 훨씬 적다 (미사일 11개, 플레이어는 스킨 렌더러 1개 + 권총; 수치는 `[METRIC] 프리팹 렌더러/삼각형`).
  - 성능 비교의 건물 배치는 P단계와 같은 방식(9m 격자에 건설 규칙을 거치지 않고 직접 세움)이라 큰 모델끼리 겹쳐 있다: **P단계와 같은 조건의 비교**가 목적이라 일부러 같게 두었다 (현실적인 점유 배치는 건물이 덜 몰려서 더 가볍다).
  - 기본 세계 · P단계 부하 · 이번 부하를 **같은 실행 안에서 번갈아** 재서 PC 상태 차이를 같이 본다 (2차 P단계 기록 1.194 / 2.726ms 는 다른 날의 다른 PC 상태에서 잰 값이라 절대값을 그대로 비교하지 않는다).
  - 스크린샷의 기지 배치는 건물 점유 반경 규칙(두 반경의 합 + 여백)대로 겹치지 않게 늘어 세웠고(앞줄 35m: 포탑 · 미사일 발사대 · 레이저 · 보호막 · 송전탑 · 레이더 · 송신기 · 수신기 / 뒷줄 80m: 추출기 Lv1~5 / 오른쪽 끝: 발사대), 건물 로직은 꺼서 자세를 고정하고 HUD 는 숨기며 보호막 돔은 끈다 (화면을 덮는다).
- 검증 수치 (로그 [METRIC] 값 그대로):
  - `[METRIC] 건물 프리팹 렌더러 합치기 (원래 부품 -> 그려지는 렌더러, 삼각형 수 · 경계 그대로): Extractor_L1 189 -> 14, Extractor_L2 245 -> 14, Extractor_L3 362 -> 14, Extractor_L4 449 -> 18, Extractor_L5 535 -> 24, Turret 105 -> 11, MissileLauncher 113 -> 11, Laser 101 -> 11, ShieldGenerator 80 -> 4, Radar 153 -> 8, Pylon 158 -> 4, LaunchPad 168 -> 4, Transmitter 113 -> 8, Receiver 119 -> 8 / 합계 2890 -> 153`
  - `[METRIC] 분홍색 정적 검사: 프리팹 23종의 렌더러 3142개 / 재질 슬롯 3194개 모두 재질이 있고 셰이더 오류 · 미지원 셰이더 0, 카탈로그 재질 10종도 같다 (프리팹마다 렌더러 1개 이상)`
  - `[METRIC] 움직이는 노드의 합친 메시: 포탑 Yaw/Pitch, 미사일 발사대 Pitch, 레이저 Pitch, 레이더 접시, 송수신기 접시, 추출기 Lv1~5 드릴 · 기어 · 피스톤 슬라이더 · (Lv5) 보조 드릴 아래에 각각 있다`
  - `[METRIC] 합친 메시 화소 비교 (...): 다른 화소는 건물 화소의 최대 0.55%` (가장 큰 값은 Pylon 정지 자세: 건물 화소 14,049 중 77, 평균 차이 0.016/255. 다른 18컷은 0.15~0.44%, 평균 차이 0.008~0.028/255 - 겹친 같은 면의 깊이 순서 때문에 가장자리 화소가 몇 개 다르다. 허용 기준은 2% / 평균 0.6)
  - `[METRIC] 스크린샷 일괄 촬영: 22장 모두 분홍색 화소 0 (합계 0), 흰색으로 날아간 화소 최대 0.00%` (장별 평균 밝기 0.12~0.26)
  - 성능 A (P단계와 같은 시점 A 부하 세계 = 건물 40 + 운석 60 + 소행성 5개 켬, 600프레임 x 3회, 이 PC 의 에디터 PlayMode): 합치기 전(`a5b`) 평균 37.204ms (26.9fps) / 중앙값 30.133ms, 드로우콜 15,229 · 그림자 캐스터 7,665 · 삼각형 995,423 -> 합친 뒤(최종 게이트 `a6f`) **평균 8.599ms (116.3fps) / 중앙값 8.165ms, 드로우콜 1,281 · 그림자 캐스터 538 · 삼각형 1,023,513** (같은 시점의 기본 세계는 평균 3.473ms / 중앙값 3.240ms, 드로우콜 213). 같은 코드의 다른 실행(`a6d`)은 평균 13.369ms / 중앙값 8.338ms 였다 - 평균은 느린 프레임 몇 개에 끌려 실행마다 편차가 크다. 합치기 전 측정은 3회 모두 `경고: 부하가 달라져 측정 무효인 회차`(프레임이 길어 월드 시간이 더 흘러 운석이 지표에 닿음)가 있었고 합친 뒤(`a6f`)는 경고가 없다 (회차 끝 살아 있는 운석 60개).
  - 성능 B (건물 50 + 운석 100, `ViewA_FiftyBuildingsAndHundredMeteors_ComparedWithThePStageLoad`, 같은 실행 안에서 번갈아 3회, 회차 끝 살아 있는 운석 수 60 / 100 이 유지되어 부하는 유효): 최종 게이트(`a6f`)
    - `[METRIC] 건물 50 + 운석 100 측정 요약 [기본 세계(건물 0 · 운석 0)]: 프레임 시간 3회 평균 3.210ms (311.5 fps), 중앙값 평균 3.016ms (331.5 fps), 드로우콜 평균 213개`
    - `[METRIC] 건물 50 + 운석 100 측정 요약 [P단계 부하(건물 40 · 운석 60)]: 프레임 시간 3회 평균 7.244ms (138.0 fps), 중앙값 평균 6.834ms (146.3 fps), 드로우콜 평균 910개`
    - `[METRIC] 건물 50 + 운석 100 측정 요약 [이번 부하(건물 50 · 운석 100)]: 프레임 시간 3회 평균 7.870ms (127.1 fps), 중앙값 평균 7.595ms (131.7 fps), 드로우콜 평균 1082개`
    - `[METRIC] 건물 50 + 운석 100 비교 (시점 A, 이 PC 의 에디터 PlayMode): 부하가 더하는 프레임 시간(중앙값 기준) P단계 부하 +3.82ms / 이번 부하 +4.58ms.` -> 이번 부하(50 + 100)는 P단계 부하(40 + 60)보다 중앙값으로 약 +0.8ms (약 11%) 더 든다.
    - 앞선 실행(`a6e`)의 같은 테스트: 기본 세계 2.541 / 2.317ms (평균 / 중앙값), P단계 부하 6.514 / 5.539ms (드로우콜 964), 이번 부하 7.400 / 6.472ms (드로우콜 1081), 더하는 시간 +3.22 / +4.16ms (이번 부하가 P단계 부하보다 +0.93ms). 실행마다 절대값은 30% 가량 달라도 세 조건의 순서와 차이(+0.8~0.9ms)는 같다.
- 갱신한 기존 테스트와 이유 (삭제 · 약화 없음):
  - 건설 유령의 도형 수 단정 (`BuildPlayTests` · `DefenseBuildPlayTests` · `LaunchPadBuildPlayTests` · `PylonBuildPlayTests` · `RadarBuildPlayTests` · `TransmissionBuildPlayTests` · `ArtPrefabPlayTests`): "프리팹의 MeshFilter 수 = 유령 도형 수" -> "프리팹의 **그려지는(켜진 렌더러가 있는)** MeshFilter 수 = 유령 도형 수" (`ModelPrefabChecks.DrawnMeshCount`). 프리팹에 꺼진 원래 부품이 같이 들어 있게 되어서다 (유령이 그리는 것은 합친 메시뿐이다).
  - `ModelPrefabChecks.Shape` (프리팹을 구분하는 렌더러 수 · 삼각형 수 · 콜라이더 크기): 켜진 부품만 센다 (꺼진 원래 부품이 섞이면 모양이 안 달라진다).
  - `ArtPrefabTests.TheModelBasedPrefabs_StayWithinASaneSize_RendererAndTriangleCounts` (이전 이름 그대로): 그려지는 렌더러 수와 원래 부품 수를 따로 보고한다 (삼각형 상한은 그대로).
  - 새 테스트: EditMode `ArtPrefabTests` 3개 (`TheBuildingPrefabs_DrawCombinedMeshes_InsteadOfHundredsOfParts_WithTheSameTriangles`, `TheCombinedMeshes_OfTheMovingNodes_AreChildrenOfThoseNodes_SoTheyMoveTogether`, `EveryGamePrefab_HasRenderers_AndNoRendererHasAMissingMaterialOrAnErrorShader`), PlayMode `ArtCombinedMeshPlayTests` 1개, `ArtShowcasePlayTests` 1개, `FinalPerformancePlayTests` 1개 (`ViewA_FiftyBuildingsAndHundredMeteors_...`).
- 막힘 / 미해결:
  - **2차 P단계(모델 도입 전 코드)와 같은 PC 상태에서의 비교는 하지 못했다**: P단계 기록(기본 1.194ms / 부하 2.726ms)은 다른 날 · 다른 PC 상태에서 잰 값이다. 같은 실행에서 비교하려면 P단계 커밋을 다른 폴더에 가져와 이 PC 에서 다시 돌려야 해서(프로젝트를 새로 가져와야 한다) 하지 않았다. 지금의 비교는 같은 실행 안의 기본 세계 / P단계 부하 / 이번 부하의 상대 차이다. 이 실행의 기본 세계가 이미 P단계 기록의 2~2.5배(2.3~3.0ms, 실행마다 다름)라서 절대값을 그대로 비교할 수 없다 (플레이어 스킨 모델 · 모델 운석 · PC 상태의 몫을 가르지 못했다).
  - 합치고도 남는 비용: 일회성 실험(코드에는 남기지 않았다, 로그 `a6d`, 이 실행은 프레임이 평균 13.9ms 로 느렸던 때다)에서 건물 렌더러를 전부 숨기면 부하 세계 평균이 13.927ms -> 8.198ms (중앙값 9.199 -> 5.348ms), 드로우콜 1,304 -> 408개, 그림자 캐스터 541 -> 97개였다 - 건물이 아직 평균 약 5.7ms (중앙값 약 3.9ms) 와 드로우콜 약 900개를 쓴다. 더 줄이려면 같은 종류 건물끼리의 GPU 인스턴싱 · LOD 가 필요하다 (이 단계 범위가 아니다 - 목표 30fps(33.3ms) 안에 충분히 든다).
  - 실제 게임 화면의 색 · 밝기 · 발광 판단과 키보드/마우스 흐름은 사람이 봐야 한다 (사용자 확인 항목은 최종 보고서 끝에).
- 모델 문제 (코덱스에 넘길 것): 새로 발견한 모양 문제는 없다. 4단계의 "송신기 / 수신기 모델에 방위(Yaw) 노드가 없다"는 그대로 남아 있다. 참고 (급하지 않음): 건물 모델이 부품 수백 개 단위(추출기 Lv5 497개, 건물 14종 합계 2,890개)라서 이 쪽에서 재질별로 합쳐 그린다 - 아트 쪽이 부품 수를 줄이거나 재질별로 합친 메시를 같이 내보내 주면 이 쪽 합치기가 필요 없어진다.

## 3차 2단계: 우주선 모델 연결

- 범위: 로켓을 대신하는 우주선 모델(`Spaceship.fbx` + PBR 텍스처 6장)을 게임에 들여왔다 (위 1~6단계는 Rocket · Spaceship 을 연결하지 않았다). 우주선의 동작(비행 · 착륙 · 조종 · HUD)과 상태 · 커밋 · 전체 테스트 수치는 `Docs/Phase3Log.md` 의 단계 2 와 `Docs/DevNotes.md` 12장에 있고, 이 절은 아트 연결(복사 · 가져오기 규칙 · 재질 · 프리팹 · 건조소 콜라이더)만 적는다. 아래 수치는 EditMode 실행 `e2b` · PlayMode 실행 `p2c` 의 로그 값 그대로다.
- 구현 요약:
  - **복사 (31번째 모델)**: `Spaceship.fbx`(아트 저장소 `models\stage5`, 1,427,372바이트)를 `Assets/Art/Models/` 로, 텍스처 6장(`Spaceship_BaseColor` · `Emission` · `Metallic` · `MetallicSmoothness` · `Normal` · `Roughness`, 모두 2048x2048 RGBA PNG)을 `Assets/Art/Textures/Spaceship/` 로 복사했다. 아트 저장소(HEAD `9b67216`, 작업 트리 깨끗)는 읽기만 했다. `Docs/ArtModelSources.txt` 에 FBX 줄과 텍스처 6줄(크기 + SHA-256)을 더했고, 이 문서를 쓰며 목록의 37개 파일(FBX 31 + PNG 6)이 복사본과 모두 같고 새 7개가 아트 저장소 원본과도 같음을 다시 확인했다. 연결하는 모델은 **31종**이 됐다 (`ArtModels.All`: 위 단계의 30종 + Spaceship). Rocket 은 복사하지 않는다 (로켓이 우주선으로 교체돼 없어졌다).
  - **텍스처 가져오기 규칙** (`Assets/Scripts/Editor/ArtTextures.cs`): `ArtTexturePostprocessor`(`OnPreprocessTexture`)가 이 폴더의 PNG 를 가져올 때마다 규칙을 적용하므로 아트 쪽이 같은 이름으로 덮어써도 설정이 이어진다 (파일 이름의 마지막 밑줄 뒤가 맵 이름). `-Mode build` 의 `ArtTextures.EnsureSpaceshipImported` 는 6장이 모두 있는지(없으면 예외 - 텍스처 없는 우주선이 하얗게 나오지 않게) · 설정이 규칙과 같은지 보고 다르면 다시 가져온다. 규칙: BaseColor · Emission = sRGB / Normal = Normal Map / MetallicSmoothness = **sRGB 끔 + 알파 유지**(R 금속성 · A 매끄러움) / Roughness · Metallic = 선형 + 밉맵 없음 (DCC 용이라 재질은 쓰지 않는다). 공통: 최대 2048 · 보통 품질 압축 · Clamp · 알파는 투명도가 아니다.
  - **재질 4종** (`ArtMaterials` 의 "Ship" 세트, `MaterialFactory.PbrLitAt`, URP Lit, `Assets/Art/Materials/`): `Art_Ship_Body` / `Mech` / `Accent` / `Emissive`. 모델의 슬롯 이름(Body / Mech / Accent / Emissive)으로 다른 30종과 같은 방식으로 자동 재매핑된다. **네 재질이 모두 같은 UV 아틀라스**(기본 색 · 노멀 · 금속성+매끄러움, 스무스니스 배율 1)를 쓰고 **기본 색은 흰색**이다. **발광 맵은 `Art_Ship_Emissive` 에만** 연결하고(흰색 x 1.45 = `ArtMaterials.ShipEmissionPeak`) 나머지 셋은 발광이 꺼져 있다. 스페큘러 하이라이트 · 환경 반사는 켠다 (`ShipSpecularHighlights` / `ShipEnvironmentReflections`). 공유 15종(`AllPaths`)은 그대로 무광이라 우주선 4종은 `ShipPaths()` 가 따로 가진다. 키워드는 URP Lit 인스펙터가 텍스처 유무에서 정하는 상태와 같게 직접 써서, 그래픽 모드에서 Unity 가 재질을 다시 검증해도 바뀌지 않는다.
  - **탄젠트는 Spaceship 만 계산**한다 (노멀 맵을 쓰는 모델이 이것 하나다: `ArtModels.UsesNormalMap` / `ExpectedTangents`): MikkTSpace(Blender 가 노멀 맵을 구운 탄젠트 공간과 같다). 나머지 30종은 텍스처가 없어 탄젠트 `None` 그대로다. 가져오기 규칙 · 점검(`ApplyImporterSettings` / `CheckImporterSettings`)에 이 구분이 들어 있다.
  - **프리팹** (`ArtPrefabs.BuildSpaceship`, `PrefabFactory` 가 `catalog.spaceshipPrefab` 로 저장): 루트(`Spaceship` 컴포넌트, **콜라이더 · 리지드바디 없음**) > `Visual`(회전 0) > `Spaceship.fbx` 인스턴스 (모델 루트의 X -90° 는 그대로). 모델 안의 노드를 이름으로 찾아 컴포넌트에 잇는다: 착륙 다리 `Spaceship_Gear_01~03` · `Socket_Board` · `Socket_Cockpit` · `Socket_Exhaust_01/02` · `Socket_Weapon_01/02`. 배기 소켓마다 자식 `Exhaust` 에 `ParticleSystem` 을 하나씩 만든다 (재질 `ShipExhaust` = URP 파티클 Unlit 더하기, 부드러운 점 `Assets/Textures/SoftDot.png` 는 코드가 만든다).
  - **착륙 다리 세 개는 움직이는 노드**라 `ModelCombiner.Bake(root, 다리 3개)` 에 넘긴다: 선체(정적 덩어리, 재질별 4개)와 따로 다리마다 독립 덩어리(재질별 3개씩)로 합친다 (안 넘기면 다리 부품이 선체에 구워져 다리가 접히지 않는다 - 6단계 규칙). 합친 메시는 `Assets/Art/Combined/Spaceship__<덩어리>__<재질>.asset` 13개.
  - **건조소 콜라이더가 갑판만 감싼다** (`ArtPrefabs.AddDeckBox`, `BuildLaunchPad(deckHeight)`): 모델 전체(15m x 3m x 15m)를 감싸던 박스를 **15 x 1.1 x 15**(center y 0.55)로 낮췄다. 높이는 우주선이 앉는 갑판 높이 `spaceship.shipyardDeckHeight` 와 같은 값이고 프리팹을 만들 때 설정에서 받는다 (콜라이더가 설정과 어긋나지 않게 - 값을 바꾸면 `-Mode build`). 플레이어가 갑판에 올라서 앉은 우주선 옆에 설 수 있다. 모서리의 방출 탑 네 개(높이 3m)는 갑판보다 높아 **더는 단단하지 않다** (걸어서 지나가고 조준 · 사격 광선도 통과한다). 점유 반경(10.7m)은 가로 · 세로가 그대로라 바뀌지 않는다.
  - **로켓 정리**: `Rocket.prefab`, `Assets/Materials/RocketBody.mat` · `RocketGlow.mat` · `LaunchPadBase.mat` · `LaunchPadGlow.mat`(각 .meta 포함)를 지웠다 (지우기 전에 GUID 로 참조를 확인했다: `Rocket.prefab` 은 `PrefabCatalog` 의 옛 `rocketPrefab` 필드만, `RocketBody` · `RocketGlow` 는 `Rocket.prefab` 만 참조했고 `LaunchPad*` 재질 둘은 아무도 쓰지 않았다). `PrefabCatalog.rocketPrefab` 은 `spaceshipPrefab` 이 됐다.
- 정한 방식:
  - **재질**: 아트가 PBR 텍스처 6장을 내보냈으므로 이 모델만 다른 30종의 '슬롯 색 + 노출 배율'(1단계) 방식을 쓰지 않고 텍스처를 그대로 쓴다. 기본 색을 흰색으로 둔 것은 아틀라스에 슬롯 색을 다시 곱하면 의도보다 어두워지기 때문이다. 발광 맵의 배율 1.45 는 프로젝트 규칙(발광 피크 1.8 이하, 블룸이 색을 흰색 쪽으로 끌어서 1.4~1.5)을 따랐다. 스페큘러 · 환경 반사는 금속성 맵이 있어 켰다 (이 장면은 하늘이 검어 환경 반사가 거의 없으므로 금속부가 어둡게 보이면 화면에서 보고 조정한다 - 아래 '화면 확인').
  - **탄젠트는 Spaceship 만**: 노멀 맵이 있는 모델이 이것 하나뿐이고 나머지 30종은 텍스처가 없어 탄젠트가 필요 없다 (메시 크기만 늘어난다).
  - **건조소 콜라이더 = 갑판만, 우주선 프리팹 = 콜라이더 없음**: 우주선은 조준 · 사격 · 건설 판정에 걸리지 않고, 땅은 코드가 천체의 해석 구와 건조소 갑판으로 본다 (DevNotes 12장).
  - **배기 불꽃의 수치**는 명세대로다: 수명 약 0.35초 · 시작 속도 약 22 · 시작 크기 약 0.9(수명 동안 줄어든다) · 최대 입자 200개, 방출률은 0 이고 우주선 코드가 추력에 맞춰 올린다. 좁은 원뿔(반각 4도) · 노즐 반지름 0.3m · 색(뜨거운 주황빛 흰색 -> 투명한 주황)은 구현이 정했다.
- 검증 수치 (로그 [METRIC] 값 그대로):
  - `[METRIC] 아트 모델 31종 연결: 폴더 안 FBX 31개, Spaceship 있음 / Rocket 없음`
  - `[METRIC] 가져오기 설정: 31종 모두 Scale Factor 1 / Bake Axis Conversion OFF / 애니메이션 OFF, Humanoid 1종(Player) + Rig None 30종, 탄젠트는 Spaceship 만 MikkTSpace 계산(나머지 30종 없음)`
  - `[METRIC] 우주선 텍스처 6장 (2048x2048, 최대 크기 2048, 보통 품질 압축): BaseColor Default sRGB 밉맵 / Normal NormalMap 선형 밉맵 / MetallicSmoothness Default 선형 밉맵 / Emission Default sRGB 밉맵 / Roughness Default 선형 밉맵없음 / Metallic Default 선형 밉맵없음`
  - `[METRIC] 우주선 재질: Art_Ship_Body / Mech / Accent / Emissive 4종 모두 URP Lit, 흰색 기본 색 + 같은 아틀라스(기본 색 · 노멀 · 금속성+매끄러움 스무스니스 배율 1), 발광 맵은 Emissive 에만 (흰색 x 1.45), 스페큘러 켬 / 환경 반사 켬`
  - `[METRIC] Spaceship 메시: 379개 모두 법선 · 탄젠트 · UV0 가 있다 (노멀 맵용 MikkTSpace). 텍스처가 없는 포탑 · 레이더 · 건조소는 탄젠트 없음`
  - `[METRIC] Spaceship 노드 축: 착륙 다리 셋의 힌지 = 로컬 X(기체 좌우 축), 배기 소켓 forward = 뒤 -Z, 무장 · 조종석 소켓 forward = 앞 +Z, 탑승 소켓 forward = 동체 쪽 -X (기체 오른쪽 +2.8m, 지면 위 0.2m), 소켓 · 다리 위치가 manifest 와 2cm 안에서 같다`
  - `[METRIC] 우주선 프리팹 렌더러 합치기 (원래 부품 -> 그려지는 렌더러, 삼각형 수 · 경계 그대로): 379 -> 13 / 19708삼각형 / 크기 10.0 x 4.5 x 14.0m` / `[METRIC] 우주선 재질 연결: 프리팹 렌더러 슬롯 394개 모두 Art_Ship_* (Art_Ship_Accent, Art_Ship_Body, Art_Ship_Emissive, Art_Ship_Mech), 공유 무광 재질 슬롯 0`
  - `[METRIC] 건조소 콜라이더: 갑판만 Box 15.0 x 1.1 x 15.0 (center y 0.55), 모델은 15.0 x 3.0 x 15.0 - 방출 탑 네 개는 단단하지 않다` / `[METRIC] 앉은 우주선과 건조소: 점유 반경 8.7m (모델 모서리 8.60m) <= 건조소 점유 반경 10.7m, 모델 10.0 x 14.0m 는 갑판 15.0 x 15.0m 안, 탑승 소켓은 갑판 가장자리에서 4.70m 안쪽`
  - `[METRIC] 배기 파티클 2개: 배기 소켓의 자식(위치 0 · 회전 0, 소켓 forward = 배기 방향 = 뒤), 반복 · 월드 공간 · 방출률 0 · 좁은 원뿔 · 수명 0.35초 · 속도 22 · 크기 0.9(줄어든다) · 최대 200개 · 주황빛 흰색 -> 투명한 주황 · 그림자 없음`
  - `[METRIC] 분홍색 정적 검사: 프리팹 23종(우주선 포함, 로켓은 없다)의 렌더러 3612개 / 재질 슬롯 3666개 모두 재질이 있고 셰이더 오류 · 미지원 셰이더 0, 카탈로그 재질 10종도 같다 (프리팹마다 렌더러 1개 이상)`
  - 합친 메시 화소 비교 (`ArtCombinedMeshPlayTests`, `p2c`): `Spaceship 정지 자세 건물 화소 27973 중 다른 화소 54 (0.19%, 평균 차이 0.010/255) / Spaceship 돌려 둔 자세 건물 화소 27974 중 다른 화소 51 (0.18%, 평균 차이 0.009/255)` (돌려 둔 자세 = 다리 3개를 각자의 로컬 X 둘레로 82도 돌린 자세; 같은 로그 한 줄의 건물 전체 최대는 0.64%)
  - 스크린샷 `ArtModelLineupPlayTests` 새 컷 (`p2c`): `A7_spaceship (평균 밝기 0.248, 최대 1.00, 분홍색 픽셀 0, 흰색으로 날아간 픽셀 9 = 0.00%)` / `A7b_spaceship_rear (평균 밝기 0.192, 최대 1.00, 분홍색 픽셀 0, 흰색으로 날아간 픽셀 20 = 0.00%)` (저장 위치 `TestResults\shots_p2c\`)
- 갱신한 기존 테스트와 이유 (로켓이 없어지고 건조소 콜라이더가 낮아진 데 따른 것):
  - `ArtModelImportTests`: 31종 (Rocket.fbx 없음 단정은 그대로), Spaceship 의 크기 · 필수 노드 · 탄젠트 규칙을 단정에 더하고 새 테스트 5개 (메시 탄젠트 · UV, 노드 축 · 위치, 텍스처 가져오기 규칙, 텍스처 후처리기 복원 probe, 전용 재질 4종).
  - `ArtPrefabTests`: 로켓 임시 도형 단정은 로켓과 함께 없앴고, 콜라이더 테스트에 건조소 갑판 높이를 더했고, 카탈로그 프리팹 목록의 `rocketPrefab` 을 `spaceshipPrefab` 으로 바꿨다. 새 테스트 8개 (건조소 갑판 콜라이더 · 우주선 프리팹 구조와 콜라이더 없음 · 노드 연결 · 재질 슬롯 · 렌더러 수와 삼각형 · 다리 3개 분리 · 배기 파티클 설정 · `ShipExhaust` 재질).
  - `FootprintTests`: 로켓 착륙 거리 단정을 `TheParkedShip_FitsInsideTheShipyardDeckAndFootprint_AndTheBoardSocketLiesOnTheDeck` 로 바꿨다 (착륙한 우주선이 갑판 · 건조소 점유 안에 든다).
  - `LaunchPadBuildPlayTests`: 로켓 프리팹 단정을 우주선 프리팹(콜라이더 없음) + 건조소 갑판 콜라이더(높이 1.1m) 단정으로 바꿨고, 건조소 조준 테스트는 **갑판 윗면을 겨눈다** (눈높이 수평 광선은 갑판 위로 지나가 아무것도 못 맞힌다).
  - `ModelPrefabChecks.AssertSpaceshipPrefab`(콜라이더 · 리지드바디 · 건물 컴포넌트 · 기본 도형 없음 + 발광 · 파티클 밝기 피크 1.8 이하), `ArtPrefabPlayTests` 의 배기 파티클 테스트 (방출률 0 이면 입자 0개, 올리면 입자가 소켓 forward 쪽 8도 안으로 난다), `ArtCombinedMeshPlayTests` 의 Spaceship 사례, `ArtModelLineupPlayTests` 의 새 컷 A7 · A7b (화면 최대 밝기 기준만 0.12 로 낮췄다 - 다른 컷은 0.25 그대로, 분홍색 0 단정은 같다).
- 화면 확인 / 사람이 판단할 것 (색 · 밝기 · 모양은 사람이 눈으로 본다):
  - **발광이 사실상 안 보인다**: `Spaceship_Emission.png` 는 발광 화소가 아틀라스의 0.8% 뿐이고 가장 밝은 채널이 sRGB 33/255(선형 0.015)라서 흰색 x 1.45 로 곱해도 실제 발광은 최대 약 0.02 이고 블룸(임계값 0.9)도 걸리지 않는다. 눈에 띄게 하려면 `ArtMaterials.ShipEmissionPeak` 를 키워야 하는데 프로젝트 규칙(피크 1.8 이하)과 부딪히므로 사람이 정한다 (테스트는 상수와 비교하므로 값을 바꿔도 따라간다).
  - **금속부가 하늘이 검은 장면에서 어둡게 보인다**: 텍스처를 직접 읽어 잰 값 - 기본 색은 어두운 올리브(쓰는 화소의 선형 평균 0.035, 최대 0.08), 금속성은 쓰는 화소의 평균 0.65 (아틀라스의 21%가 0.5 초과), 매끄러움 평균 0.58. 환경 반사가 없으면 금속부는 항성광이 닿는 하이라이트 말고는 거의 검게 보인다. 완화책 후보: 장면에 반사 소스(반사 프로브 등) 추가 · 앰비언트 상향 · 금속성 맵 대신 상수 금속성. 스위치는 `ArtMaterials.ShipSpecularHighlights` / `ShipEnvironmentReflections` 이고 바꾸면 `-Mode build` 가 재질을 다시 쓴다.
  - 배기 불꽃: 재질 `ShipExhaust` 의 `_BaseColor`(흰색 x 1.45)는 HDR 표시가 없는 속성이라 선형 색 공간에서는 셰이더에서 더 밝을 수 있다. 불꽃이 너무 하얗게 번지면 `MaterialFactory.ShipExhaustPeak` 를 낮춘다.
  - 볼 곳: `ArtModelLineupPlayTests` 컷 A7(앞) · A7b(뒤), `VisualSmokePlayTests.Capture_Spaceship_Screenshots` 컷 39~43 (건조소 갑판 위 · 탑승 안내 · 이륙 · 추력 중 배기 · 조종석 1인칭).
- 막힘 / 미해결: 모델 연결 쪽은 없다. FBX 나 PNG 를 같은 이름으로 덮어쓰면 `-Mode build` 를 다시 돌려야 합친 메시 · 재질이 갱신된다 (6단계와 같은 규칙).
- 모델 문제 (코덱스에 넘길 것): **막는 문제는 없다.** 참고 둘: (1) 발광 텍스처(`Spaceship_Emission.png`)가 매우 어둡다 - 사람이 보기에 발광이 없어 보이면 아트 쪽에서 더 밝게 내보내는 것이 맞다 (이 쪽에서 배율만 올리면 프로젝트 규칙 1.8 과 부딪힌다). (2) `Socket_Board` 의 forward(로컬 +Z)는 **동체 쪽(-X)을 향한다** - 다른 소켓(무장 · 조종석은 앞, 배기는 뒤)은 기체 바깥 방향을 가리키는데 이 소켓은 동체 쪽을 가리킨다. 코드는 하차할 때 `-socket.forward`(동체 반대쪽)를 보게 한다 (아트 보고서에 적힌 방향이고 `ArtModelImportTests.TheSpaceshipNodes_...` 가 이 방향을 단정한다).
