# 소리 적용 작업 보고서

사용자가 C:\Unity\SoundPick 에서 고른 효과음을 게임의 소리 자리(9차의 교체 가능 소리 파일 구조)에 연결하는 작업이다. 커밋은 `[소리-N단계]` 형식이다. 작업 전 마지막 커밋은 `72dfa70`(12차-1단계)이고 스키마는 47이었다.

## 소리-1단계 · 기존 자리 연결

가공본(C:\Unity\SoundWork\processed, 모노 44.1kHz 16bit, 최대 -1dBFS 이하, 반복용 크로스페이드 완료)을 `Assets/Audio` 에 같은 이름으로 복사해 기존 자리를 교체하고 새 자리 3개를 만들었다. 미선택 자리(TurretBurstLoop · BulletHit · MissileLaunch · PistolShot · EnemyShot · PistolHit · MissileExplosion)는 파일도 설정도 건드리지 않았다.

### 구현

- **LaserHit**: `LaserHit.wav` 와 `LaserHitB.wav` 를 명중마다 무작위로 번갈아 재생한다. 무작위는 재생기 안의 xorshift32 라서 게임 난수(`UnityEngine.Random`)를 당기지 않는다. 둘째 소리가 비면 첫 소리만 난다.
- **NukeExplosion**: 폭발 소리가 닿는 순간 본 소리(`NukeExplosion.wav`)와 낮은 울림 층(`NukeBlastLayer.wav`)이 같은 폭심에서 동시에 난다. 층은 본 소리와 같은 규칙(게임이 끝나도 난다 · 3,200m 밖은 만들지 않음 · 효과음 음량 곱)을 따르고, 기존 카운터(`ExplosionSounds` · `LastSoundAge`)는 폭발 한 번을 1로 센다. 재생기가 없는 환경의 예전 2D 경로에도 층을 더했다.
- **LaserFireStart**(신설): 레이저 빔 루프가 새로 시작될 때 한 번 난다. 같은 빔이 계속 켜져 있는 동안과 루프 보이스가 다시 붙는 경우에는 나지 않는다. 시간 배속 중 마지막 하위 스텝이 아니면 내지 않는다(다른 순간음과 같은 규칙).
- **음높이 ±5%**: 순간음은 종류별 `pitchJitter`(0.03~0.05)로 흔든다. 새 LaserHit · BulletWhiz 는 기본 0.05, LaserFireStart 는 0.03이다. 2D 로 재생하는 권총 처치음은 재생기 밖이라 `CombatAudio.JitteredPitch(0.05)` 로 따로 흔든다(권총 명중음은 그대로).
- **F10 효과음 음량**: LaserFireStart · NukeBlastLayer · 처치음 모두 `UserVolume` 을 곱한다. 0% 면 새 소리를 만들지 않는다.
- **임포트 설정**(`SoundImportPolicy`): 모노 강제, 2초 미만은 무압축 PCM 으로 메모리에 풀어서 로드, 2초 이상은 Vorbis(품질 0.7) 압축 상태로 로드, 첫 재생 지연 방지용 미리 읽기. **정규화는 끈다**: 모노 강제를 켜면 Unity 가 기본으로 최대치까지 키워서 가공 단계에서 맞춘 소리별 음량 균형이 사라지기 때문이다(API 에 속성이 없어 `.meta` 의 `normalize` 줄을 직접 0으로 고친다). 파일마다 한 번만 적용하고 `userData` 표시를 남겨, 이후 사용자가 임포트 선택을 바꾸면 그대로 둔다.
- **스키마 48**: `combatAudio.sounds` 칸이 11개에서 13개로 늘었다. 모자란 칸만 코드 기본값으로 채우고 사용자가 고친 칸은 보존한다.

### 자리별 연결 (1단계 시점)

| 자리 | 파일 | 원본 선택 | 길이 | 로드 |
|---|---|---|---:|---|
| LaserBeamLoop | `LaserBeamLoop.wav` | 레이저빔_2 | 11.0초 반복 | 압축 |
| LaserHit | `LaserHit.wav` + `LaserHitB.wav`(무작위) | 레이저명중_2 · _3 | 3.52 · 0.58초 | 압축 · 풀어서 |
| MissileFlightLoop | `MissileFlightLoop.wav` | 미사일비행_4 | 11.0초 반복 | 압축 |
| BulletWhiz | `BulletWhiz.wav` | 스침_1 | 1.02초 | 풀어서 |
| NukeExplosion | `NukeExplosion.wav` + `NukeBlastLayer.wav`(동시) | 핵폭발_1 · 미사일폭발_4 | 7.22 · 3.53초 | 압축 |
| NukeSiren | `NukeSiren.wav` | 핵경보_1 | 7.7초 반복 | 압축 |
| PistolKill | `PistolKill.wav` | 권총처치_2 | 1.56초 | 풀어서 |
| LaserFireStart(신설) | `LaserFireStart.wav` | 핵폭발_3 | 3.97초 | 압축 |
| TurretBurstLoop · BulletHit · MissileLaunch · PistolShot · EnemyShot · PistolHit · MissileExplosion | 기존 파일 | 미선택 | - | 임시 소리 유지 |

### 시험

- 신규 EditMode `SoundSlotFilesTests`: 자리마다 파일 존재 · 모노 44.1kHz 16bit · 길이 범위 · 클리핑 없음(한계 표본 0, 최대 -0.9dBFS 이하) · 무음 아님, 반복음 이음매(끝-처음 도약이 안쪽 도약의 99.9% 분위값 이하, 음성 대조 포함), 카탈로그 연결 · 출시 빌드에 실림, 임포트 정책(모노 · 길이별 로드 · 정규화 끔), 짧은 클립의 실제 디코드 진폭이 파일과 같음(정규화 되면 커짐), 정책 재적용 무변화, 마이그레이션 48(사용자 값 보존 · 멱등).
- 신규 PlayMode `SoundStage1PlayTests`(9건): LaserHit 두 소리가 80번 중 모두 나오고 각각 15번 이상 · 음높이 ±5% · 게임 난수 불변, 둘째 소리 없을 때, 핵 폭발 두 소리 동시 · 같은 자리 · 카운터 1, 게임 종료 후 · 먼 폭발 · 효과음 음량 반영, LaserFireStart 한 번 · 계속 켜져 있어도 한 번 · 새 빔에서 다시 한 번 · 음량 반영 · 음량 0 무음, 음높이 흔들림 범위와 게임 난수 불변.
- 기존 시험 변경 3종류(요구 변경 반영, 단언 약화 아님): 스키마 번호 47 → 48(`Phase5GameFlowPlayTests` · `Phase6BalancePlayTests` · 12차 마이그레이션 시험은 최신 번호 기준으로), 레이저 명중 클립 단언은 "두 소리 중 하나", `Phase9CombatAudioAssetsTests` 의 PCM 임포트 시험은 합성 파일 그대로인 자리만 대상(교체한 자리는 새 정책 시험이 맡음). 스모크의 "클립 11개" 고정 검사는 "클립 수 = 슬롯 수"로 바꿨다.
- 에디터에서 압축(긴) 클립은 표본을 읽을 수 없어 실제 디코드 진폭 비교는 짧은 클립만 한다. 긴 소리의 정규화 끔은 `.meta` 값으로 확인한다.

| 검사 | 결과 |
|---|---|
| Unity 6000.3.14f1 컴파일 | 오류 0 · 경고 0 |
| 에셋 빌드 | 통과(빌드 소음은 감사 도구로 확인 후 원복, 의도한 변경만 남김) |
| 전체 EditMode | 1,260/1,260 |
| 전체 PlayMode | 1,660/1,661 → 새 시험 한 건의 시험 준비 결함을 고친 뒤 새 시험 9/9 (나머지 1,652건은 첫 실행 통과) |
| 출시 · 개발 플레이어 스모크 | 각각 PASS(70.1초 · 70.1초, 오류 · 예외 0, 클립 13/13) |
