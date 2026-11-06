# 난이도 후보 측정 도구 (9차 7단계)

적 수치(거미 · 곤충 체력 · 공격력, 둥지 생성 간격 · 개체 상한 표, 침공 확률)를 **에셋을 건드리지 않고** 바꿔 가며 5시드 x 3방식 판정을 자동으로 돌리고 표로 묶는다.
9차 7단계는 이 도구로 후보 9개를 쟀지만 5시드 x 3방식을 한꺼번에 넣는 값을 찾지 못해 **적 수치의 기본값은 8차 그대로**다 (`Docs/Phase9Report.md` 7단계).

| 파일 | 하는 일 |
|---|---|
| `run.ps1` | 세 난이도 시험(무방어 `none` · 포탑 1기 `one` · 기본 방어 `basic`)을 `Tools\unity-run.ps1` 로 돌린다. `-TweakFile` 로 후보 값을 환경 변수 `METEOR_TWEAK` 에 실어 보낸다. |
| `candidates\*.txt` | 후보 값 (한 줄: `경로=값;경로=값`). `c1`~`c9` 는 9차 7단계에서 잰 후보, `c10` 은 11차 2단계의 최종 새 기본값(8차 값 위에 덮어 옛 커밋을 새 값으로 재는 용)이다. `c5` 는 실행 전에 취소했고 `c4` · `c6` · `c7` · `c8` 은 기본 방어 일부 시드만 쟀다 (보고서의 실행 표). |
| `summary.py <태그>` | 시험별 결과 · 시간 · 실패 메시지 + `[P7DIFFICULTY]` 줄 |
| `tables.py <태그...>` | 5시드 x 3방식 표(마크다운)와 목표 판정(`통과`/`실패`). 기본 방어가 1800초 전에 본부 파괴로 끝난 판은 흐름 기록(`[P5S8FLOW] -1,...`)에서 읽는다 |
| `judge.py <태그...>` | **11차 판정**: 방어 경우마다 15판(씨앗 15개, `METEOR_SEEDS=0,1,...,14`)을 모아 중앙값 · 최소 · 최대와 통과 여부를 낸다 (기준: 무방어 파괴 중앙값 10~15분·모든 판 8~18분 / 포탑 1기 중앙값 20~28분·모든 판 16~32분·생존 2판까지 / 기본 방어 30분 생존·최저 본부 체력 중앙값 40~80%·모든 판 20~95%·적이 건물을 부순 판 9판 이상) |
| `events.py <UTC 시작>` | 판마다 `building_killed` 이벤트(적이 부순 건물과 시각) |

예: `powershell -NoProfile -File Tools\difficulty\run.ps1 -Tag my_try -Modes none,one,basic -Seeds 0,1,2,3,4 -TweakFile Tools\difficulty\candidates\c3.txt` 다음 `python -I Tools\difficulty\tables.py my_try`.

- `METEOR_TWEAK` 의 경로는 `GameConfig` 아래 공개 필드 (`enemy.archetypes[0].hitPoints`, `nest.populationCaps`, `invasion.initialChance`). 모르는 경로 · 틀린 값은 예외로 시험을 멈춘다 (`Tests/Common/ConfigTweaks.cs`).
- 변수가 없으면 아무것도 걸리지 않는다. 게이트 · 전체 실행에서는 주지 않는다.
- 한 판의 판정은 `DifficultyTargets`(양 끝 포함, `Tests/Common/DifficultyTargets.cs`)가 하고 시험 로그의 `[P11TARGET]` 줄에 남는다. 15판 모음의 중앙값 · 개수 조건은 `judge.py` 와 `DifficultyTargets.*Set` 이 같은 기준으로 본다. 기본값이 목표를 채운 11차 2단계부터 시험은 판마다 이 판정을 단언한다.
- 시험 하나는 약 1~5분(무방어 ~1분, 포탑 1기 ~2분, 기본 방어 ~2~4분)이라 15판은 30~50분이다. 컴퓨터가 절전에 들어가면 시간 제한에 걸리니 긴 실행 전에는 절전을 막는다.
- 한 번에 Unity 한 개만 이 프로젝트를 연다. 에디터가 열려 있으면 실행이 멈춘다.
