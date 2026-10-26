# 에셋 연결 작업 기록 (C:\Unity\MeteorArt 3D 모델 -> ProjectMeteor)

임시 기본 도형(구/큐브/실린더)을 아트 쪽이 만든 실제 모델(FBX)로 교체하는 작업의 단계별 기록이다. 2차 작업 기록은 `Docs/Phase2Log.md`, 개발 규칙과 함정은 `Docs/DevNotes.md`.
시작 기준: HEAD `dcbcdae` ([2차-P단계]), 작업 트리 깨끗, 이 프로젝트를 연 Unity 에디터 없음(다른 프로젝트 `ProjectCargo` 의 배치 모드 Unity 가 돌고 있었지만 이 프로젝트와 무관).

## 작업 규칙 (사용자 지시 요약)

- `C:\Unity\MeteorArt` 는 **읽기만** 한다 (수정 · 커밋 금지). 필요한 FBX 는 `Assets/Art/Models/` 로 복사한다. **Rocket**(곧 우주선으로 교체 예정)과 **Spaceship**(다른 작업에서 제작 중)은 복사도 연결도 하지 않는다 (로켓 본체는 기존 임시 모양 유지).
- 모델 형태를 고치거나 새로 만들지 않는다. 모델이 안 맞으면 고치지 말고 이 문서의 "모델 문제"에 기록한다 (아트 수정은 코덱스 담당).
- 단계마다: 컴파일 에러·경고 0 -> EditMode/PlayMode 전체 통과 -> 커밋(`[에셋연결-N단계]`) -> 다음 단계. 2회 연속 수정해도 안 되면 커밋하지 않고 원인을 기록한 뒤 "막힘".
- 새 수치는 전부 GameConfig(마이그레이션 추가, 사용자 수정값 보존). 정해야 하는 동작은 가장 단순하게 정하고 "정한 방식"에 기록.
- 범위 아님: 걷기 등 애니메이션, 로켓 · 우주선, 새 모델 제작 · 수정, 밸런스 조정, 전선 규칙 변경.

아트 쪽 기준 문서: `C:\Unity\MeteorArt\CLAUDE_HANDOFF.md` (4장 Unity 적용 규칙), `assets.md`, `manifests\*.json`. MeteorArt 저장소는 HEAD `5e4e40a` 이고 작업 트리에 이 작업과 무관한 미커밋 변경(Spaceship 모델 · 검증 스크립트 등)이 있었다 - 복사한 30개 FBX 는 모두 HEAD 와 같은 파일이다.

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
