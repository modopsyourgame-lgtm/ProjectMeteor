# 효과음 라이선스 기록

## 출처

게임의 효과음 파일(`Assets/Audio` 의 외부 소리)은 **Sonniss GDC 2026 Game Audio Bundle**(번들 1~5, 소니스 `#GameAudioGDC Bundle`, https://sonniss.com)에서 사용자가 골라 가공한 것이다. 원본은 모노 · 44.1kHz · 16비트로 변환하고 길이 · 음량 · 반복 이음매를 가공했다(`C:\Unity\SoundWork\processed`, 편집 내용은 소리-1단계 가공 단계에서 이미 끝났다). 외부 음원은 이 번들뿐이고, 나머지 소리(미선택 자리)는 코드로 합성한 임시 소리라 별도 출처가 없다.

## 사용 조건 (사용자가 제공한 요약)

- 상업적 사용 가능
- 출처 표기 불필요
- **소리 파일 단독 판매 · 재배포 금지** (게임의 일부로 쓰는 것은 허용, 소리 파일만 따로 파는 것은 안 됨)

**이 요약은 사용자가 알려 준 내용이고 이 작업에서 라이선스 PDF 에서 직접 확인하지 못했다**(PDF 에서 글자를 뽑는 도구가 없었다). 정확한 조건은 같은 폴더의 `License_bundle1~5.pdf` 로 확인할 것. 저장소에 올리거나 공개하기 전에 "단독 재배포 금지" 조항이 이 저장소(소리 파일이 그대로 들어 있다)에 해당하는지 PDF 로 확인하길 권한다. 현재 저장소는 원격이 없는 로컬 저장소다.

## 라이선스 문서

`Docs/AudioLicenses/` 에 `C:\Unity\SoundPick\LICENSE` 의 문서를 그대로 복사했다: `License_bundle1~5.pdf`, `Readme_bundle1~5.txt`. 다섯 개씩 바이트가 모두 같은 문서다(번들마다 같은 라이선스).

## 사용한 파일 목록과 원본 파일명

원본은 `C:\Unity\SoundWork` 아래의 번들 폴더 경로다. 같은 원본을 서로 다른 구간으로 쓴 것이 있다(LaserHit · ShieldHit, NukeBlastLayer · MeteorShotDown).

| 프로젝트 파일 (`Assets/Audio/`) | 소리 자리 | 원본 파일명 | 번들 내 경로 |
|---|---|---|---|
| `LaserBeamLoop.wav` | LaserBeamLoop (레이저 빔 루프) | `DSGNSynth_Scifi Loop Ship Reactor Synth Layer Layered Saw Buzz_ESM_SGA3.wav` | `bundle2/Epic Stock Media - Strange Game Ambient Loops 3/DSGNSynth_Scifi Loop Ship Reactor Synth Layer Layered Saw Buzz_ESM_SGA3.wav` |
| `LaserHit.wav` | LaserHit (레이저 명중) | `ELECMisc_Impact Electric Tonal Deep Movement Motion Hiss Glitch 01_ESM_EMWI.wav` | `bundle2/Epic Stock Media - Elemental Mutation Whooshes and Impacts/ELECMisc_Impact Electric Tonal Deep Movement Motion Hiss Glitch 01_ESM_EMWI.wav` |
| `LaserHitB.wav` | LaserHitB (레이저 명중 둘째) | `Interface Sci-Fi Ping Down.wav` | `bundle2/Cinematic Sound Design - System & UI Feedback Elements/Interface Sci-Fi Ping Down.wav` |
| `MissileFlightLoop.wav` | MissileFlightLoop (미사일 비행 루프) | `AEROJet_Unidentified Encounter_344 Audio_Air Designed.wav` | `bundle1/344 Audio - Air Designed/AEROJet_Unidentified Encounter_344 Audio_Air Designed.wav` |
| `BulletWhiz.wav` | BulletWhiz (스쳐 가는 탄) | `WINDDsgn_Wind, Rush, Whoosh, Long x5 01_344 Audio_Elemental Palette Designed Vol 1.wav` | `bundle1/344 Audio - Elemental Palette Designed Vol. 1/WINDDsgn_Wind, Rush, Whoosh, Long x5 01_344 Audio_Elemental Palette Designed Vol 1.wav` |
| `NukeExplosion.wav` | NukeExplosion (핵 폭발 본 소리) | `DSGNBass_Bass Drop & Downer Slow 10_344 Audio_Bass Drops & Downers.wav` | `bundle1/344 Audio - Bass Drops & Downers Vol. 1/DSGNBass_Bass Drop & Downer Slow 10_344 Audio_Bass Drops & Downers.wav` |
| `NukeBlastLayer.wav` | NukeBlastLayer (핵 폭발 낮은 울림 층) | `DSGNBass_Bass Drop & Downer Medium 15_344 Audio_Bass Drops & Downers Vol 2.wav` | `bundle1/344 Audio - Bass Drops & Downers Vol. 2/DSGNBass_Bass Drop & Downer Medium 15_344 Audio_Bass Drops & Downers Vol 2.wav` |
| `NukeSiren.wav` | NukeSiren (핵 경보) | `EffectiveTrailer_Alarms_Vol2_HalfNotes_003.wav` | `bundle2/Federico Soler - Effective Trailer Alarms Vol. 2/EffectiveTrailer_Alarms_Vol2_HalfNotes_003.wav` |
| `PistolKill.wav` | PistolKill (권총 처치) | `GORESplt_Gore Designed Transient Heavy Impact Smash 01_ESM_HALG.wav` | `bundle2/Epic Stock Media - Halloween Game - Haunted House and Horror Audio Scare Kit/GORESplt_Gore Designed Transient Heavy Impact Smash 01_ESM_HALG.wav` |
| `PlayerHurt.wav` | PlayerHurt (플레이어 피격) | `WOODImpt_Hit Blood Spill Splat Wood Impact Light Hit Squelch Small Thump 03_ESM_TDG.wav` | `bundle2/Epic Stock Media - Tower Defense Game/WOODImpt_Hit Blood Spill Splat Wood Impact Light Hit Squelch Small Thump 03_ESM_TDG.wav` |
| `ShieldHit.wav` | ShieldHit (보호막 접촉) | `ELECMisc_Impact Electric Tonal Deep Movement Motion Hiss Glitch 01_ESM_EMWI.wav` | `bundle2/Epic Stock Media - Elemental Mutation Whooshes and Impacts/ELECMisc_Impact Electric Tonal Deep Movement Motion Hiss Glitch 01_ESM_EMWI.wav` |
| `MeteorShotDown.wav` | MeteorShotDown (운석 격추) | `DSGNBass_Bass Drop & Downer Medium 15_344 Audio_Bass Drops & Downers Vol 2.wav` | `bundle1/344 Audio - Bass Drops & Downers Vol. 2/DSGNBass_Bass Drop & Downer Medium 15_344 Audio_Bass Drops & Downers Vol 2.wav` |
| `Demolish.wav` | Demolish (철거) | `ice, block of ice crushed, heavy-015.wav` | `bundle2/Alexander Kopeikin - 100 kHz Designed Ice/ice, block of ice crushed, heavy-015.wav` |
| `UiDeny.wav` | UiDeny (UI 거부) | `Deny Muted.wav` | `bundle2/Cinematic Sound Design - UI Interaction Elements/Deny Muted.wav` |
| `Pickup.wav` | Pickup (자원 획득) | `UIAlert_Collect Scifi Futuristic Electronic Bass Burst Sweep Heavy 04_ESM_FG2.wav` | `bundle2/Epic Stock Media - Fantasy Game 2 - Sound Kit for Enchanted Realms/UIAlert_Collect Scifi Futuristic Electronic Bass Burst Sweep Heavy 04_ESM_FG2.wav` |
| `MeteorWarning.wav` | MeteorWarning (운석 경보) | `EffectiveTrailer_Alarms_Vol2_QuarterNotes_013.wav` | `bundle2/Federico Soler - Effective Trailer Alarms Vol. 2/EffectiveTrailer_Alarms_Vol2_QuarterNotes_013.wav` |
| `ExtractorHumLoop.wav` | ExtractorHumLoop (추출기 가동 루프) | `AMBRoom_Factory Loop Heavy Machinery Tonal Roomtone Dark Wind Vent_ESM_SGA3.wav` | `bundle2/Epic Stock Media - Strange Game Ambient Loops 3/AMBRoom_Factory Loop Heavy Machinery Tonal Roomtone Dark Wind Vent_ESM_SGA3.wav` |
| `LaserFireStart.wav` | LaserFireStart (레이저 발사 시작) | `DSGNBass_Bass Drop & Downer Medium 04_344 Audio_Bass Drops & Downers.wav` | `bundle1/344 Audio - Bass Drops & Downers Vol. 1/DSGNBass_Bass Drop & Downer Medium 04_344 Audio_Bass Drops & Downers.wav` |

## 사용하지 않은 파일

- `C:\Unity\SoundPick\Reserve\텔레포트용_운석경보_3.wav`: 텔레포트 소리용으로 보관만 했다(게임에 연결하지 않았고 이 프로젝트에 복사하지 않았다). 원본은 Epic Stock Media - Halloween Game 의 `UIAlert_Alert Designed Transition Swell Creature Strange Alien Layered` 이다.
- `Assets/Audio` 의 기존 임시 소리(TurretBurstLoop · BulletHit · MissileLaunch · MissileExplosion · PistolShot · EnemyShot · PistolHit)는 코드로 합성한 파일이라 외부 출처가 없다. 이 소리들은 나중에 고른 외부 소리로 같은 경로에 덮어쓰면 교체되고, 그때 이 표에 줄을 더한다.
