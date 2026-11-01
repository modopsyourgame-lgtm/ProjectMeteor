# 6차 2단계 독립 검토 메모

상태: **진단 시험 coherent 소스의 읽기 전용 검토**. 원인 확정/제품 수정/진단·전체 시험 통과를 뜻하지 않는다. Unity는 실행하지 않았고 이 문서 외 제품·시험 파일은 수정하지 않았다. 아래 소스/파일 확인과 향후 시험 계획을 실제 캡처 결과와 구분한다.

## 현재 독립 확인한 사실

- `PistolConfig.range`는400m, `Assets/Settings/GameConfig.asset`의 `pistol.range`도400이다. `PistolWeapon.Fire`는 실제 `Hitscan.Cast(ray,cfg.range,...)`와 미명중 끝점에 같은 cfg.range를 사용한다. 사거리 변경이 이 문제 해결에 필요하다는 증거는 없고 변경 대상도 아니다.
- 원본 `Assets/Textures/PlanetFaceGrid.png`와 fixture `Assets/Scripts/Tests/Fixtures/P6PlanetFaceGridLegacy.png`의 SHA256은 둘 다 `38C6825E8233FDF02F7CA3A1B04A5CD94BB9C73B04E42AB0FD0B4FB482829253`다.
- 두 importer meta는 GUID 줄을 제외한 모든 줄이 동일하다. 원본 GUID는 `8d62d6dca4617704f902bf8abb440300`, fixture GUID는 `30f46f7993f248a5bd82f6d34d6f0090`이다. 고유 GUID는 복제 에셋 충돌을 막기 위해 달라야 하며 "meta byte 전체 SHA 동일"이라고 적으면 안 된다. sRGB/mipmap/bilinear/aniso8/wrap 설정은 보존됐다.
- PNG를 직접 decode하면512×512, 중앙행의 비영점 열은0..8과503..511의18열, 최대 밝기 열은0..2와509..511의6열, 최대 RGB는57/195/230이다. 제품·fixture의 원본 비트가 같다는 확인이며 실제 화면 RGB를 뜻하지 않는다.
- 현재 `PlanetSurface.ApplyTiling`은 `round((πR/2)/spacing)`를 `_BaseMap` scale에 쓴다. R6000/spacing1000이면9타일, 실제 명목 주기는1047.197551m,18열의 양쪽 합산 명목 폭은36.815539m다. 기존 `MaterialFactory`의 "전체 약18m" 주석은 한쪽 폭과 전체 폭을 혼동한다. 실제 지표 위치/필터/원근 폭은 별도 측정해야 한다.
- 기존 `CombatPlayTests`는25m 명중/빗나감/행성 차폐를 확인하지만400m 경계를 직접 검증하지 않는다. 기존 `PlanetSurfacePlayTests`는 청크 지오메트리·LOD·법선·연속성 중심이며 새로운 격자 폭/발광 설정의 직접 회귀를 대신하지 않는다.

## 진단 촬영 시험에서 확인할 항목

`Phase6GroundStripePlayTests.cs`의 coherent 소스를 실제로 읽고 아래 항목과 대조했다. 현재 확정된 API/fixture/oracle 결함은 찾지 못했다. 시험 실행/캡처 수치/원인 판정은 아직 확인하지 않았다.

1. 원래 Game 씬의 HQ/지표/자원/HUD를 유지한다. `PrepareScene`이나 빈 지표 시험으로 기본 씬 증거를 대체하지 않는다.345.647800초/반경376m·웨이브2·생산110/소비14를 실제 시스템에서 검증한다. 통제 직접 배치·시간 설정은 자연 플레이 증거가 아니라고 기록한다.
2. F5/F6를 영구 잠그고 두 flag/다시 켜기 거절을 확인한다. 카메라 눈높이/FOV/near·far/HDR/postprocess/RT와 카메라·행성·플레이어·빛의 world pose, PlayTime/자전/숲의 실제 node·그리기 수/지표 청크를 전후 고정한다. emission OFF가 조명 강도나 기본색 변경과 섞이지 않아야 한다.
3. 자동 카메라 RT와 명시 URP request RT는 서로 다르다. 실제 camera callback/request 완료와 보이는 geometry 양성 대조를 확인하고 PNG를 재decode한 화소를 집계한다. 파일 존재/흑색 아닌 전체 화면만으로 숲·지면의 실제 렌더를 주장하지 않는다.
4. 같은 픽셀 위치의 HUD 없는 지면 ROI를 사전에 고정한다. 하늘/건물/손·도구·전선/범위선을 기본 지표 ROI와 섞지 않는다. 밝은 기준 `G>=100,B>=110,G>=1.4R,B>=1.5R`, 어두운 참고 기준 `G>=45,B>=50,G>=1.3R,B>=1.4R`을 결과에 따라 바꾸지 않는다.
5. legacy emission ON→그 emission만 OFF→원래 값 복원을 같은 장면에서 실행한다. ON/OFF 차이가 양수이고 복원하면 기준 이미지/측정값이 돌아오는지 확인한다. bloom이 OFF 대조에서 줄어드는 것은 emission 영향에 포함되지만 색상 채널의 단순 곱을 측정값이라고 쓰지 않는다.
6. 방어·레이더 범위, 보호막, 전선은 실제 존재 수/renderer enabled/frustum·가시 상태를 먼저 기록한다. 존재하지 않거나 카메라 밖인 후보를 OFF 해서 변화0인 결과는 그 후보 제거 실험의 양성 증거가 아니다. 필요하면 **별도 양성 fixture**에서 해당 후보가 실제 보이고 OFF 조작이 픽셀을 바꿀 수 있음을 보인다. 원래110/14 baseline에 새 소비 시설을 몰래 추가해 조건을 바꾸지 않는다.
7. 원본PNG SHA, fixture SHA, 실제 baseline에 사용한 material/texture path를 저장한다. 제품 수정 전 baseline은 실제 원본 에셋을 쓰고, 이후 회귀에서는 동일 비트의 fixture를 명시 사용해 legacy를 재현한다. 제품 결과를 baseline으로 다시 찍고 before라고 부르지 않는다.
8. 청록 감소만으로 원인·해결을 선언하지 않는다. 나무/geometry·빛·카메라가 유지됐는지, 그림자가 원래처럼 있는지, 기준선을 완전히 꺼도 같은 기준이 통과하는지의 음성 대조를 본다. after는 얇은 선의 위치/밝기 차이 양성도 필요하다.
9. 당시 저장 상태·원래 시점이 없으므로 "제보 수치의 통제 재현"이라고 명시한다. 이 장면에서 원인을 분리한 결과를 당시 화면의 완전 복원이나 모든 청록 표시의 일반적 부재라고 확대하지 않는다.

현재 소스에는 두 RT, 재decode PNG 양성, 실제 숲/HUD 양성, 고정 청록 기준, emission ON/OFF/복원, pose/빛/시간/숲 고정 단정, 후보 부재의 별도 status, Editor 밖 명시 실패가 있다. 원인 분리 결과를 보기 전에는 잠정4m/.10을 이미 올바른 수정값으로 승인하지 않는다.

해석에 필요한 한계는 다음과 같다. 이 두 항목은 측정 문턱 완화나 새 소스 수정 요청이 아니다.

- groundMask는 고정 ROI의 광선이 분석 행성과 교차하는지 계산한다. 화면에서 앞을 가리는 나무 자체의 화소까지 따로 분리한 순수 지표 화소 마스크는 아니다. 전후 같은 위치의 고정 지면 영역이라는 의미로 집계를 보고한다.
- `TreesInView`와 `CountGreen`은 실제 숲이 보인다는 양성 증거다. 나무 그림자 자체를 독립 OFF 대조한 증거는 아니므로 실제 PNG에서 그림자를 사람이 확인해야 한다. 동일 LightState는 조명이 유지됐다는 증거로 구분한다.
- 현재 메서드는 제품 수정 전 실제 production emission map SHA를 요구하는 진단 전용 경로다. 제품 수정 후에도 legacy baseline 회귀가 필요하면 고정 fixture를 명시 적용하는 별도 경로를 다음 묶음에서 구현한다. 지금 제품 결과를 before로 다시 명명하면 안 된다.

## 원인이 격자로 확인된 뒤 필요한 기초 시험

제품 구현 전에 "gridLineWidthMeters가 전체 support 폭인지 적분 면적 폭인지"를 확정한다. 한쪽 폭을4m로 계산해 양쪽8m를 만들거나 bilinear/mipmap의 번짐을 명목 폭과 혼동하지 않도록 한다. 실제 기본 주기는 기존9타일로 유지한다.

- **독립 폭 기준:** 원본18열/최대6열은 고정 fixture decode로 증명한다. 새4m 마스크는 양쪽 타일 경계를 합산한 횡단면을 조사한다. R6000/9타일의1texel=2.045308m를 독립 계산하고,512px에서4m는 약1.9557texel 전체라는 해상도 한계를 적는다. 임의의 `nonzero<=N` 하나로 실제 미터 폭을 대신하지 않는다.
- **여러 반지름/간격:** 비기본 R/spacing에서 round된 실제 주기로 변환하는지, X/Y 대칭·wrap 경계·면/청크 UV 연속성을 유지하는지 검사한다. 간격 scale을 바꿔 선만 얇아졌다고 주장하는 회귀를 막는다.
- **0·비유한·사용자 값:** 폭0/발광0의 의미를 명시하고 그대로 동작하는지 확인한다. NaN/Infinity/음수의 처리도 계약대로 검사한다. Migration31은 그룹 누락만 채우고 기존 spacing/detail/LOD/custom 폭·발광을 보존하며 반복 적용에 안정적이어야 한다.
- **실제 재질 경계:** source material/PNG를 변조하지 않고 runtime clone에만 적용되는지, BaseColor/detail texture·scale/광원/그림자 설정이 유지되는지 검사한다. 에셋 emission과 runtime multiplier를 양쪽에서 중복 적용하지 않는다.
- **수명·할당:** Configure/설정 변경/Destroy 뒤 clone material·생성 texture가 누적되지 않아야 한다. 정상 warm frame에서 texture/material 생성이나 배열 할당이 없다는 주장은 실제 양성 할당 대조를 통과한 probe로 확인한다. 캡처 PNG encode/readback 할당과 정상 제품 갱신 할당은 구분한다.
- **권총400m:** 코드·실제 에셋 기본값 확인과 함께 실제 `PistolWeapon.Fire`의 안쪽 명중/바깥 미명중을 독립 기하로 검사한다. SphereCollider의 중심 거리를 사거리로 잘못 쓰지 말고 ray 원점에서 collider 첫 교차점까지의 거리를400m 경계로 둔다. 실제 Health/피해 차감 양성 및 미명중 HP불변 대조를 포함한다. 권총 설정값은 바꾸지 않는다.

격자 시험은 원인이 격자로 확정된 경우의 최소 검증 계획이며 아직 구현/실행하지 않았다. 원인 확인 뒤 별도 소유·API 지시를 받아야 한다. 별도로 runtime 소유 `Phase6PistolRangePlayTests.cs`7개는 작성되어 읽기 검토했다. Box/Sphere 전면399.99/400/400.01m, 더 긴 raw401m 광선 양성, 표적 중심은 사거리 밖이라는 대조, 실제 Fire의 DamageCalls/수량 단정이 있으며 확정된 fixture 함정은 찾지 못했다. 이 역시 Unity 통과를 확인했다는 뜻은 아니다.

## 후속 독립 감사 — 초기 전체 결과와 R1 진행 중

이 절은 위의 과거 진단-only/미구현 시점 **이후**에 추가했다. 앞부분의 "아직 구현/실행하지 않았다"는 작성 당시 상태를 보존한 기록이며, 아래 태그의 실행 확인과 구분한다. **현재 2단계 최종 완료는 아니다.** 초기 전체 Play가 통과했지만 실제 non-Development 컴파일 경고가 발견되어 최종 게이트로 채택하지 않았고, 보정1(R1)의 전체 재검증은 진행 중이다. 이 감사자는 Unity를 실행하거나 제품/시험 소스를 수정하지 않았다.

### 직접 XML leaf와 로그로 대조한 초기 결과

| 태그/범위 | total/passed/failed/skipped/inconclusive | XML duration | 독립 확인 |
| --- | --- | ---: | --- |
| p6s2_initial Edit | 727/727/0/0/0 | 16.3244758s | 실제 test-case leaf727, 신규 Phase6PlanetGridEditTests27/27 포함 |
| p6s2_initialcase 집중 Play | 24/24/0/0/0 | 5.4618987s | GridPlay16+PistolRange7+GroundStripe1 모두 실제 실행 |
| p6s2_initial 전체 Play | 1119/1119/0/0/0 | 937.284977s | 실제 test-case leaf1119, 위 신규24개도 다시16/7/1 전부 실행 |

runner 벽시계(루트 실행 기록)의34/27/957초와 위 NUnit XML duration은 서로 다른 값이다. 이 표의727/24/1119를 더해 고유 시험 수라고 부르지 않는다. compile/build는 `p6s2_initial_compile.log`/`p6s2_initial_build.log`에서 C# 오류0·경고0, invalid GUID0을 직접 검색했다. 집중 Play 로그도 C# 오류/경고와 invalid GUID0이다.

초기 Edit 로그의 **실제 non-Development Player 스크립트 컴파일**에는 예외가 있다. `TestResults/p6s2_initial_edit.log:10752`와10765에 같은 `SimulationLoop.cs(75,14): warning CS0414: The field 'SimulationLoop.actorFirstStep' is assigned but its value is never used`가2회 출력됐다. 이는 서로 다른2개 결함이 아니라 **고유 C# 경고1건의 중복 출력**이다. Editor compile0/0·Edit 시험727PASS만으로 모든 빌드 형태의 경고0을 주장하면 안 된다. 이 때문에 초기 전체 Play PASS를 단계 최종 게이트로 채택하지 않았다.

집중/전체 실행에서 실제 수치도 대조했다.

- 고정4m 전체 support의 독립 double 지표 단면은 `p6s2_initial_edit_results.xml`에서3.99999999006572m다. 512px의 중앙행 lit center2개가 차지하는 명목 texel 폭4.09061543436171m와 구분해 로그에 남았다.
- 집중 촬영은 legacy 밝은 청록355885→emission OFF0→복원355885, configured0, 동일 mask 지면영역475600, configured ON−OFF23060화소/RGB차872362다. 실제 UI 캡처/원복·source/카메라·빛·시간·숲 고정 단정이 통과했다.
- 전체 실행의 별도 촬영은 legacy355880→0→355880, configured0, 같은 지면영역475600, configured residual23040화소/RGB차871714다. 서로 다른 실행의 화소 수를 섞지 않는다. 각 실행 내부의 같은 시점 대조와 완전 복원이 기준이며, 원래 제보 시점 복원/자연 플레이의 증거로 쓰지 않는다.
- warm1000 `RefreshGridVisuals+UpdateSurface`는 집중 실행에서 양성204800B/정상0B, 전체 실행에서 양성212992B/정상0B다. mask/material 참조와 build count가 유지되는 단정도 통과했다. PNG encode/readback 할당0이라는 뜻은 아니다.
- 권총7개는 코드/실제 에셋400m와 Box/Sphere 첫 전면399.99/400.00m에서 damage10,400.01m에서 damage0을 실제 Fire로 확인했다. 설정을 바꾸지 않았다.

### 보정1의 원인·현재 소스 가드 검토

출시 구성은 구동기 실행 경로가 `#if UNITY_EDITOR || DEVELOPMENT_BUILD`로 빠지는데, `actorFirstStep=true`와 `actorMouseSeconds` 선언만 바깥에 남아 있었다. 초기 실제 release 재컴파일에서 사용되지 않는 초기화 필드 경고가 드러났다.

루트가 수행한 R1은 이 **두 private 필드 선언**을 같은 `#if UNITY_EDITOR || DEVELOPMENT_BUILD` 안으로 옮긴 것이다. 현재 소스의 선언(75~78행), RunFrame의 쓰기/초기화(204~238행), RunPipeline의 읽기(286~560행 내부)가 동일한 조건에 속함을 직접 읽어 확인했다. 따라서 Editor/Development에서 선언·초기값·사용 코드는 그대로이고 non-Development에서는 선언과 모든 사용처가 함께 제외된다. 경고 억제나 시험/한계값 변경이 아니다. 기존 release compile 시험과 OFF 판정은 유지한다.

보정 횟수는 초기0→이 R1이1이다. 이 절 작성 시 R1 compile/build/전체 Edit/Play의 최종 조합 결과는 아직 독립 확인하지 않았다. 초기 경고를 제외하거나 숨겨 최종 완료라고 표시하지 않으며, 후속 XML/로그가 준비된 뒤 별도 감사를 추가한다.

## 최종 독립 감사 — R1 전체 게이트 확인

후속 `p6s2_r1` XML/로그를 직접 대조했다. Edit는727 leaf/727PASS, failed/skipped/inconclusive0,15.2913283s이며 신규 GridEdit27/27와 실제 non-Development release compile1/1이 포함된다. 전체 Play는1119 leaf/1119PASS, failed/skipped/inconclusive0,932.6420937s이며 GridPlay16/16+PistolRange7/7+Stripe1/1이 모두 다시 실행됐다. runner953초와 XML duration은 구분한다.

`p6s2_r1_compile.log`/`build.log`/`edit.log`/`play.log` **네 로그 모두 C# 오류0·경고0·invalid GUID0**을 직접 검색했다. BuildPrototype OK와 실제 `options=None` StandaloneWindows64 스크립트 컴파일/별도 runtime assembly의 개발 기능 OFF도 확인했다. 이전 CS0414는 경고 억제 없이 R1 가드 수정으로 제거됐다. 독립 플레이어 실행까지 했다는 뜻은 아니다.

R1 전체 촬영 수치는 legacy 밝은 청록355877→OFF0→복원355877, configured 밝은0이다. 어두운 청록은 legacy417442/configured76323, configured ON−OFF residual23057화소/RGB차872458이며 같은 지면영역475600이다. 마스크 양쪽2열의 명목 texel 폭4.09061543436171m, warm1000의 동일 probe 양성204800B/정상0B도 확인했다. 루트의 before/after PNG 직접 시각 확인 기록과 수치·조건이 일치한다. 과거 초기·진단 결과는 남겼으며 서로 다른 태그의 화소 수를 섞지 않았다.

이로써 **2단계 R1 최종 검증 결과를 독립 확인**했다. 보정은1회이며 검토 중 추가 확정 결함은 없다. 이 감사에서 제품/시험 수정·Unity 실행·커밋은 하지 않았다. Stage3 구현/게이트 완료를 뜻하지 않는다.
