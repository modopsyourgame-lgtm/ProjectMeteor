# ProjectMeteor 8차 작업 보고서

7차 마지막 커밋 `4d34d36`의 전투 기준선을 기록했다. 전력 100%에서 포탑은 초당 60, 레이저는 40, 미사일은 약 33.33 피해를 준다. 보호막은 운석의 현재 HP를 흡수하고, 핵은 폭발 범위에 있는 표적 종류와 수에 따라 피해가 달라진다. [전투 수치표](CombatNumbers.md)

## 1단계 · 전투 기준선

2026-11-04에 시작 조건을 확인했다. 작업 위치는 `C:\Unity\ProjectMeteor`, HEAD는 `4d34d36`, 추적·미추적 변경과 열린 Unity 에디터는 모두 0개였다. Unity 6000.3.14f1과 저장된 GameConfig 스키마 36에서 무기 6종, 전투 개체와 둥지, 운석 3종, 플레이어·행성·건물 17종의 수치를 확인했다.

| 검사 | 결과 | 증거 (TestResults 아래) |
|---|---|---|
| 에디터 스크립트 및 출시·개발 스크립트 컴파일 | C# 오류·경고 0, 두 Win64 구성 분리 검사 1/1 | `p8s1_gate_compile.log`, `p8s1_release_edit_results.xml` |
| 에셋 빌드 | 성공. 프리팹 13개와 씬의 객체 903개·내부 참조 1,758개·외부에서 오는 참조 13개가 일치해 원복 | `p8s1_gate_build.log`, `p8s1_build_first_native_audit.json` |
| 전체 EditMode | 896/896, 37.52초, 실패·건너뜀 0 | `p8s1_gate_edit_results.xml` |
| 전체 PlayMode | 1,271/1,271, 1,336.41초, 실패·건너뜀 0 | `p8s1_gate_play_results.xml`, `shots_p8s1_gate/` |
| 출시·개발 플레이어 스모크 | 각각 70.1초 생존, HUD 정상, 오류·예외 0. 같은 배속 요청에 출시 1배·개발 8배 | `smoke/p8s1_gate_release/report.txt`, `smoke/p8s1_gate_dev/report.txt` |

플레이어 빌드가 직렬화한 설정 4개는 7차에서 확인한 빌드 출력과 필드·참조를 대조한 뒤 원복했다. 비교 결과는 `TestResults/p8s1_smoke_final_native_audit.json`에 있다. 1단계 커밋은 이 기준표와 보고서만 포함한다.
