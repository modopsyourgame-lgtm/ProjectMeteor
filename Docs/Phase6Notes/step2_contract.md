# 6차2단계 계약 — 원인 확정 후 격자 조정

선행50f962c(SUL1단계),clean/Unity없음. 1단계compile/build0/0,전체Edit700/700·Play1095/1095。2단계읽기전용계획을기준으로한다。

## 먼저 계측 (제품 수정 전)

- UI 소유: 새Phase6GroundStripePlayTests.cs/meta, legacy격자fixture복제파일/메타, 캡처JSON/PNG는TestResults。실제Game씬의345.647800초/반경376m·Wave2·HQ20+T2 90/미사일14를통제하고비행/F6잠금。격자선근처지표눈높이/실제숲·그림자/실제HUD/두RT방식으로같은시점 emissionON→OFF→원복,사거리·보호막(존재하면)별도OFF대조。
- 고정밝은청록기준G>=100/B>=110/G>=1.4R/B>=1.5R,어두운참고G>=45/B>=50/G>=1.3R/B>=1.4R。HUD없는같은지면ROI,실제나무/geometry·PNGdecode양성,카메라·빛·FOV·시간·숲불변단정。기준을후속결과에맞춰바꾸지않음。
- 기존PlanetFaceGrid.png와메타는Test fixture로정확복사(SHA일치기록)。제품수정전사진은실제기존에셋으로검증하며,이후전체회귀의baseline은그fixture로동일legacy를재현한다。원래사용자위치는없으므로제보수치통제재현이지당시프레임복원이라고쓰지않음。
- root Unity컴파일/집중실행·직접PNG확인。원인이입증되기전제품설정/재질/텍스처수정금지。

## 원인 확정 뒤 (아직 미실행)

- root 소유: GameConfig.planetSurface/Migrations31/MaterialFactory/PlanetSurface중필요파일。잠정gridLineWidthMeters4/gridEmissionMultiplier.10, 사용자값보존。반복간격1000m와기본지면/조명/숲/모델은유지。
- runtime 소유(확정뒤별도지시): 독립격자폭/텍스처/마이그레이션·사용자값보존시험+권총현값400m코드/에셋/실제피격경계확인。권총값변경금지。
- UI 소유: 원래고정장면에새설정을적용한after촬영/동일threshold·ROI 비교/폭감소/남은얇은기준선양성검사。baseline 원복대조유지。
- tests 소유: root/사진·측정독립감사、기존필요시험기준갱신은이유로그。

최종compile0/0→build0/0→전체Edit/Play→독립검토→문서→SUL `[6차-2단계]` 커밋。진단실행과제품보정회수를구분하고、최대2보정。

## 진단 확정과 구현 방식

제품 수정 전 p6s2_diag compile0/0(26초), p6s2_diagcase 집중8/8(4.2901초/실행기25초)。원본/fixture SHA동일, 밝은청록355880→발광OFF0→원복355880이며원복RGB차이0。root는실제before/OFF PNG를열어넓은지표띠가사라지고기존지면/숲이남는것을확인했다。후보표시는이시점에보이지않았으므로그표시의보편적문제없음을주장하지않는다。

제품은기존PNG/Planet.mat를그대로두고 런타임복제재질과공유512마스크만조정한다。새설정은gridLineWidthMeters4(양쪽합산전체지지폭)/gridEmissionMultiplier0.10。반복간격/타일수/기본색/디테일/빛/모델은유지한다。Legacy 마스크는반지지폭9px중core3px,같은1/3core비율로정규화한프로필을사용한다。폭은면중앙단면명목값이며512샘플·bilinear/mip때문에보이는폭과완전히같지는않다。

PlanetSurface.RefreshGridVisuals는설정/원본색을캐시하고변경시에만마스크를생성해청크전체공유、수명종료때해제한다。원본색×배율은한번만적용한다。촬영은Legacy fixture+기존HDR로before/OFF/원복한뒤같은시점에RefreshGridVisuals로after를만든다。후기준은밝은청록baseline10%이하+after발광OFF와다른얇은선양성으로정해완전OFF로통과시키지않는다。이후수치에맞춰문턱을바꾸지않는다。
