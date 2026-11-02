using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 전역 HUD 상태 패널 (2차 10단계) 통합 검증: 낙하 허용 구역 반경 = DropZone 값(PlayTime 0/30/60/90분) · 정수 m 이 바뀔 때만 갱신 /
    /// 탐지 운석 수 = 탐지 시스템의 수 / 보호막 요약 · 재가동 목록(0기 · 가동 · 재가동 · 혼합 · 무전력 · N 초과) · 재가동 600초 카운트다운이 HUD 에서 매초 줄어듦 /
    /// 현재 있는 천체 이름(EnterBody · 우주선 조종 중에는 우주선에서 가장 가까운 천체) / 송수신기 짝짓기 안내와 미리보기.
    /// 3차 3단계 (전선 개편): 건설 메뉴 도구 14개(전선 기둥 키 [=] [[] []]) · 전선 도구 안내(새 규칙) · 전선 미리보기 정보 줄(길이 · 최대 · 비용 / 못 이을 때 이유, 건물과 빈 땅 모두, 송전탑끼리 최대 300m) ·
    /// 조준 건물 정보 패널의 '전선 연결 n/m' 줄(모든 건물 종류, 패널 크기). 미리보기 값은 <see cref="BuildController"/> 의 <c>WirePreview*</c> 를 HUD 가 읽는다.
    /// 실제 플레이어가 있는 세계(withPlayer)에 HUD 를 붙여 실제 Update 루프와 같은 순서로 읽는다. 같은 프레임에 상태를 읽어야 하는 곳은 <c>hud.RefreshNow()</c> 를 직접 부른다.
    /// </summary>
    public class HudStatusPlayTests
    {
        TestWorld world;
        HudView hud;

        GameManager Gm => world.Gm;

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            GameInput.ResetToDevice();
            HudShipTestUtil.DestroyShip(world);
            world?.Dispose();
        }

        IEnumerator Setup(bool asteroids = true, Action<GameConfig> tweak = null)
        {
            world = TestWorld.Create(tweak, withPlayer: true, asteroids: asteroids);
            world.Planet.RotationSpeedDeg = 0f;
            var go = new GameObject("HUD (Test)");
            world.Track(go);
            hud = go.AddComponent<HudView>();
            yield return null;
            yield return null;
            Assert.IsNotNull(hud.Status, "상태 패널이 만들어졌다");
            Assert.IsNotNull(Gm.Player, "withPlayer: 실제 플레이어가 있다");
        }

        /// <summary>전력 효율 100% 의 보호막: 추출기 2단 Lv1(생산 90)를 이어 소비 15</summary>
        ShieldGenerator Shield(Vector3 direction, Extractor power)
        {
            ShieldGenerator shield = world.SpawnShield(direction);
            Gm.Power.Connect(power, shield);
            return shield;
        }

        Extractor PowerPlant(float lon) => world.SpawnExtractor(TestWorld.Dir(lon, 70f), 2, 1);

        RectTransform Panel(string name) => (RectTransform)hud.Canvas.transform.Find(name);

        static double ExpectedRadius(double seconds)
        {
            double max = Math.PI * 6000.0;
            return 300.0 + (max - 300.0) * Math.Pow(Math.Min(1.0, seconds / 5400.0), 2.0);
        }

        // ── (a) 낙하 허용 구역 현재 반경 ─────────────────────────

        [UnityTest]
        public IEnumerator TheZoneLine_FollowsTheDropZoneRadius_At0_30_60_And90Minutes()
        {
            yield return Setup();
            var log = new List<string>();
            foreach (int minutes in new[] { 0, 30, 60, 90 })
            {
                double t = minutes * 60.0;
                Gm.SetPlayTime(t);
                hud.RefreshNow();
                float radius = Gm.DropZone.RadiusAt(t);
                int meters = (int)Math.Floor(radius + 0.5);
                int maxMeters = (int)Math.Floor(Gm.DropZone.MaxRadius + 0.5);
                string line = hud.Status.ZoneContent;
                Assert.AreEqual(Math.Floor(ExpectedRadius(t) + 0.5), meters, minutes + "분: DropZone.RadiusAt 은 독립 계산(시작 300m, 지수 2 -> π x 6000m)과 같다");
                Assert.AreEqual(18850, maxMeters, "행성 전체 = π x 6000 = 18849.556 -> 18,850 m");
                if (minutes < 90)
                {
                    Assert.AreEqual("낙하 구역 반경 " + meters.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " m / 행성 전체 18,850 m (" + (meters * 100.0 / 18850).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "%)", line, minutes + "분");
                }
                else
                {
                    Assert.AreEqual("낙하 구역 반경 행성 전체 (18,850 m)", line, "90분: 최대에 이르면 '행성 전체'");
                    Assert.AreEqual(Gm.DropZone.MaxRadius, radius, "90분 반경은 π x 6000m 와 같다");
                }
                log.Add($"{minutes}분 DropZone.RadiusAt={radius}m -> HUD '{line}'");
            }
            Metric.Log("HUD 낙하 구역 줄 (PlayTime 0/30/60/90분): " + string.Join(" / ", log));
        }

        [UnityTest]
        public IEnumerator TheZoneLine_IsRewritten_OnlyWhenTheWholeMeterChanges()
        {
            yield return Setup();
            Gm.SetPlayTime(2700.0);
            hud.RefreshNow();
            int writesBefore = hud.Status.ZoneWriteCount;
            string firstLine = hud.Status.ZoneContent;

            // p=2 곡선의 45분부터 0.01초씩 6초 (약 3.4351m/초). 같은 밀도의 정수 경계를 검사한다.
            int expectedChanges = 0;
            int previous = (int)Math.Floor(Gm.DropZone.RadiusAt(2700.0) + 0.5);   // 기대값은 같은 float 반경을 정수 m 로 반올림한 것 (정수 m 경계에서 float/double 반올림이 갈리지 않게)
            for (int i = 1; i <= 600; i++)
            {
                double t = 2700.0 + i * 0.01;
                Gm.SetPlayTime(t);
                hud.RefreshNow();
                int meters = (int)Math.Floor(Gm.DropZone.RadiusAt(t) + 0.5);
                if (meters != previous) expectedChanges++;
                previous = meters;
                Assert.AreEqual("낙하 구역 반경 " + meters.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " m", hud.Status.ZoneContent.Substring(0, hud.Status.ZoneContent.IndexOf(" /", StringComparison.Ordinal)), "t=" + t);
            }
            int writes = hud.Status.ZoneWriteCount - writesBefore;
            Assert.AreEqual(expectedChanges, writes, "문자열을 새로 만든 횟수 = 정수 m 이 바뀐 횟수 (600번 갱신 중)");
            Assert.Greater(expectedChanges, 15);
            Assert.Less(expectedChanges, 25);
            Assert.AreNotEqual(firstLine, hud.Status.ZoneContent);
            Metric.Log($"HUD 낙하 구역 줄 갱신: 0.01초 간격 600번(6초) 갱신 중 문자열을 새로 만든 횟수 {writes} (정수 m 이 바뀐 횟수 {expectedChanges}), 반경 {firstLine} -> {hud.Status.ZoneContent}");
        }

        // ── (c) 탐지 운석 수 ────────────────────────────────────

        [UnityTest]
        public IEnumerator TheDetectionLine_MatchesTheDetectionSystemCounts()
        {
            yield return Setup(asteroids: false, tweak: c =>
            {
                foreach (MeteorConfig m in c.meteors) m.fallSpeed = 0.001f; // 거의 제자리: 프레임이 지나도 고도가 변하지 않는다
            });
            Gm.Detection.Refresh();
            hud.RefreshNow();
            Assert.AreEqual("탐지 운석 0 / 전체 0", hud.Status.DetectionContent, "비행 중 운석이 없을 때");

            // 기본 탐지 고도 500m: 400m 에 있는 운석 3개는 탐지, 3000m 에 있는 운석 2개는 미탐지
            var detected = new List<Meteor>();
            for (int i = 0; i < 3; i++) detected.Add(SpawnAt(400f, 30f + i * 40f));
            for (int i = 0; i < 2; i++) SpawnAt(3000f, 30f + i * 40f);
            Gm.Detection.Refresh();
            hud.RefreshNow();
            Assert.AreEqual(3, Gm.Detection.DetectedCount);
            Assert.AreEqual(5, Meteor.Active.Count);
            Assert.AreEqual("탐지 운석 3 / 전체 5", hud.Status.DetectionContent);

            // 탐지된 운석 하나가 사라지면 둘 다 줄어든다 (탐지 목록은 마지막 Refresh 기준이라 아직 죽은 운석이 남아 있어도 살아 있는 것만 센다)
            detected[0].TakeDamage(1e7f);
            Assert.IsFalse(detected[0].IsAlive);
            hud.RefreshNow();
            Assert.AreEqual("탐지 운석 2 / 전체 4", hud.Status.DetectionContent, "Refresh 전이라도 죽은 운석은 세지 않는다 (탐지 수가 전체 수를 넘지 않는다)");
            Assert.AreEqual(3, Gm.Detection.DetectedCount, "탐지 시스템의 목록에는 아직 죽은 운석이 남아 있다 (마지막 Refresh 기준)");
            Gm.Detection.Refresh();
            hud.RefreshNow();
            Assert.AreEqual("탐지 운석 2 / 전체 4", hud.Status.DetectionContent);
            Assert.AreEqual(2, Gm.Detection.DetectedCount);

            // 미탐지 운석이 탐지 고도 안으로 들어오면 늘어난다 (운석을 아래로 옮기고 탐지 갱신)
            Meteor high = null;
            foreach (Meteor m in Meteor.Active) if (m.AltitudeMeters > 1000.0) { high = m; break; }
            Assert.IsNotNull(high);
            high.transform.position = world.Planet.Center + (high.transform.position - world.Planet.Center).normalized * (world.Planet.Radius + 450f);
            Gm.Detection.Invalidate();
            Gm.Detection.Refresh();
            hud.RefreshNow();
            Assert.AreEqual("탐지 운석 3 / 전체 4", hud.Status.DetectionContent);

            Metric.Log($"HUD 탐지 운석 줄: 없음 -> 400m x3 + 3000m x2 = '탐지 운석 3 / 전체 5' -> 탐지된 하나 격추 '탐지 운석 2 / 전체 4' -> 미탐지 하나가 450m 로 내려옴 '{hud.Status.DetectionContent}' (탐지 시스템 DetectedCount {Gm.Detection.DetectedCount}, 살아 있는 운석 {Meteor.Active.Count})");
        }

        Meteor SpawnAt(float altitude, float lateralMeters)
        {
            Vector3 dir = world.Offset(Vector3.up, lateralMeters, Vector3.right);
            return world.SpawnMeteor(MeteorSize.Small, world.Planet.Center + dir * (world.Planet.Radius + altitude));
        }

        // ── (b) 보호막 ──────────────────────────────────────────

        [UnityTest]
        public IEnumerator WithoutAnyShield_TheShieldRowsAreHidden_AndThePanelHasOnlyTheThreeFixedRows()
        {
            yield return Setup();
            hud.RefreshNow();
            Assert.AreEqual(string.Empty, hud.Status.ShieldContent, "보호막 0기: 보호막 줄 숨김");
            Assert.AreEqual(0, hud.Status.ShieldRowCount);
            Assert.AreEqual(HudLayout.StatusFixedRows, hud.Status.VisibleRowCount);
            for (int i = HudLayout.StatusFixedRows; i < hud.Status.RowCapacity; i++) Assert.IsFalse(hud.Status.RowLabel(i).gameObject.activeSelf, "줄 " + i + " 숨김");
            Assert.AreEqual(HudLayout.StatusHeight(Gm.Config.hud, 3), hud.Status.Rect.sizeDelta.y, 1e-3f, "패널 세로는 고정 3줄만큼");
            Assert.AreEqual(Gm.Config.hud.statusPanelWidth, hud.Status.PanelWidth, 1e-3f, "보호막이 없으면 가장 긴 줄(낙하 구역 줄)이 최소 가로 안에 들어가 패널은 최소 가로");
            Assert.AreEqual(Gm.Config.hud.statusPanelWidth, hud.Status.Rect.sizeDelta.x, 1e-3f);
            float zoneWidth = hud.Status.RowLabel(1).preferredWidth;
            Assert.LessOrEqual(zoneWidth + Gm.Config.hud.statusSidePadding + Gm.Config.hud.statusWidthSlack, Gm.Config.hud.statusPanelWidth, "낙하 구역 줄 " + zoneWidth + "px + 여백 36 이 최소 가로 안");
            Metric.Log($"HUD 보호막 0기: 보호막 줄 없음, 패널 {hud.Status.Rect.sizeDelta.x}x{hud.Status.Rect.sizeDelta.y} (고정 3줄), 낙하 구역 줄 글자 너비 {zoneWidth:F1}px"); 
        }

        [UnityTest]
        public IEnumerator TheShieldSummary_CoversActiveRestartingAndPowerlessShields_WithNamesAndNumbers()
        {
            yield return Setup();
            Extractor plant = PowerPlant(40f);
            ShieldGenerator a = Shield(TestWorld.Dir(0f, 80f), plant);     // 행성 #1: 가동, 체력 140/400 = 35%
            ShieldGenerator b = Shield(TestWorld.Dir(30f, 80f), plant);    // 행성 #2: 체력 0 으로 꺼짐, 재가동 582초 남음
            ShieldGenerator c = world.SpawnShield(TestWorld.Dir(60f, 80f)); // 행성 #3: 전력 없음
            a.SetHealth(140f);
            b.SetHealth(0f);
            b.Tick(18f);
            Assert.AreEqual(582f, b.RestartRemaining, 1e-3f);
            Assert.AreEqual(1f, a.Efficiency, 1e-6f);
            Assert.AreEqual(0f, c.Efficiency, 1e-6f);
            hud.RefreshNow();

            string expected = "보호막 3기: 가동 1 · 재가동 1 (가장 빠른 9:42) · 무전력 1 · 가장 낮은 체력 35%";
            Assert.AreEqual(expected, hud.Status.RowText(3), "요약 한 줄");
            Assert.AreEqual("  · 행성 #2  재가동 9:42", hud.Status.RowText(4), "재가동 중인 보호막: 이름(천체 이름 + 번호)과 남은 시간");
            Assert.AreEqual(2, hud.Status.ShieldRowCount, "요약 1 + 재가동 1 (무전력 보호막은 목록에 없다)");
            Assert.AreEqual(expected + "\n  · 행성 #2  재가동 9:42", hud.Status.ShieldContent);
            Assert.AreEqual(HudLayout.StatusFixedRows + 2, hud.Status.VisibleRowCount);
            Assert.AreEqual(HudLayout.StatusHeight(Gm.Config.hud, 5), hud.Status.Rect.sizeDelta.y, 1e-3f, "보호막 줄이 생기면 패널이 아래로 자란다");

            // 가동만: 모두 켜져 있고 체력이 가장 낮은 것만 보여 준다
            b.SetHealth(400f);
            c.SetHealth(400f);
            Gm.Power.Connect(plant, c);
            a.SetHealth(260f);   // 65%
            b.SetHealth(300f);   // 75%
            hud.RefreshNow();
            Assert.AreEqual("보호막 3기: 가동 3 · 가장 낮은 체력 65%", hud.Status.RowText(3), "가동만: 가장 낮은 체력 비율");
            Assert.AreEqual(1, hud.Status.ShieldRowCount, "재가동이 없으면 목록 없이 요약 한 줄");

            // 재가동만: 가동 보호막이 없으면 체력 문구가 없다
            foreach (ShieldGenerator s in new[] { a, b, c }) s.SetHealth(0f);
            b.Tick(100f); c.Tick(540f);
            hud.RefreshNow();
            Assert.AreEqual("보호막 3기: 재가동 3 (가장 빠른 1:00)", hud.Status.RowText(3), "재가동만 (가장 빠른 = c: 600 - 540 = 60초)");
            Assert.AreEqual("  · 행성 #3  재가동 1:00", hud.Status.RowText(4), "남은 시간이 짧은 순서");
            Assert.AreEqual("  · 행성 #2  재가동 8:20", hud.Status.RowText(5));
            Assert.AreEqual("  · 행성 #1  재가동 10:00", hud.Status.RowText(6));
            Metric.Log($"HUD 보호막 요약(실제 보호막 3기): 혼합 '{expected}' / 가동만 '보호막 3기: 가동 3 · 가장 낮은 체력 65%' / 재가동만 '{hud.Status.RowText(3)}' + 목록 '{hud.Status.RowText(4)}' '{hud.Status.RowText(5)}' '{hud.Status.RowText(6)}'");
        }

        [UnityTest]
        public IEnumerator MoreRestartingShieldsThanTheListLimit_AreFoldedIntoOneOutsideLine()
        {
            yield return Setup();
            Extractor plantA = PowerPlant(20f), plantB = PowerPlant(200f);
            var shields = new List<ShieldGenerator>();
            for (int i = 0; i < 6; i++)
            {
                ShieldGenerator s = Shield(TestWorld.Dir(i * 25f, 60f), i < 3 ? plantA : plantB);
                s.SetHealth(0f);
                s.Tick(10f + i * 7f * 10f);  // 남은 시간 590 / 520 / 450 / 380 / 310 / 240 (i=0..5)
                shields.Add(s);
            }
            hud.RefreshNow();
            int limit = Gm.Config.hud.shieldListMaxLines;
            Assert.AreEqual(4, limit);
            Assert.AreEqual("보호막 6기: 재가동 6 (가장 빠른 4:00)", hud.Status.RowText(3));
            // 남은 시간이 짧은 4개: i=5(240), i=4(310), i=3(380), i=2(450); 나머지 둘(520, 590)은 '외 2기'
            Assert.AreEqual("  · 행성 #6  재가동 4:00", hud.Status.RowText(4));
            Assert.AreEqual("  · 행성 #5  재가동 5:10", hud.Status.RowText(5));
            Assert.AreEqual("  · 행성 #4  재가동 6:20", hud.Status.RowText(6));
            Assert.AreEqual("  · 행성 #3  재가동 7:30", hud.Status.RowText(7));
            Assert.AreEqual("  · 외 2기", hud.Status.RowText(8));
            Assert.AreEqual(1 + limit + 1, hud.Status.ShieldRowCount);
            Assert.AreEqual(HudLayout.StatusMaxRows(Gm.Config.hud), hud.Status.VisibleRowCount, "보호막 줄이 가장 많은 상태 = 패널 최대 줄 수");
            Assert.AreEqual(HudLayout.StatusHeight(Gm.Config.hud, 9), hud.Status.Rect.sizeDelta.y, 1e-3f);
            Assert.GreaterOrEqual(hud.Status.PanelWidth, hud.Status.RowLabel(3).preferredWidth + Gm.Config.hud.statusSidePadding, "요약 줄이 패널 가로 안에 들어간다");
            Assert.LessOrEqual(hud.Status.PanelWidth, Gm.Config.hud.statusPanelMaxWidth);

            // 정확히 한계 개수(4기)이면 '외 k기' 줄이 없다
            shields[0].SetHealth(400f);
            shields[1].SetHealth(400f);
            hud.RefreshNow();
            StringAssert.DoesNotContain("외", hud.Status.ShieldContent, "재가동 4기 = 한계: 외 k기 줄이 없다");
            Assert.AreEqual("보호막 6기: 가동 2 · 재가동 4 (가장 빠른 4:00) · 가장 낮은 체력 100%", hud.Status.RowText(3));
            Assert.AreEqual(1 + 4, hud.Status.ShieldRowCount);

            // 한계를 설정으로 바꾸면 따라간다: 줄 상자는 만들 때의 값이라 더 줄이는 것만 된다
            Gm.Config.hud.shieldListMaxLines = 2;
            hud.RefreshNow();
            Assert.AreEqual("  · 외 2기", hud.Status.RowText(6), "한계 2 -> 목록 2줄 + 외 2기");
            Assert.AreEqual(1 + 2 + 1, hud.Status.ShieldRowCount);
            float wideWidth = hud.Status.PanelWidth;

            // 보호막이 모두 사라지면 보호막 줄이 숨고 패널 가로도 최소 가로로 돌아온다
            foreach (ShieldGenerator s in shields) s.Break();
            hud.RefreshNow();
            Assert.AreEqual(0, hud.Status.ShieldRowCount);
            Assert.AreEqual(string.Empty, hud.Status.ShieldContent);
            Assert.AreEqual(Gm.Config.hud.statusPanelWidth, hud.Status.PanelWidth, 1e-3f, "보호막 줄이 사라지면 가로도 최소로");
            Metric.Log($"HUD 보호막 재가동 목록(6기 재가동, 한계 4줄): 목록 4줄 + '  · 외 2기', 패널 줄 {HudLayout.StatusMaxRows(Gm.Config.hud)}개 -> 재가동 4기면 외 k기 없음 -> 한계 설정 2 면 목록 2줄 + 외 2기; 패널 가로 {wideWidth} (요약 줄이 긴 동안) -> 보호막 전부 파괴 뒤 {hud.Status.PanelWidth}");
        }

        [UnityTest]
        public IEnumerator AShieldWithoutPower_IsShownAsPowerless_EvenWhenItIsAlsoOffline()
        {
            yield return Setup();
            ShieldGenerator lone = world.SpawnShield(TestWorld.Dir(10f, 80f));
            hud.RefreshNow();
            Assert.AreEqual("보호막 1기: 무전력 1", hud.Status.RowText(3), "전력이 없어 돔이 꺼진 보호막");
            Assert.AreEqual(1, hud.Status.ShieldRowCount);

            lone.SetHealth(0f);   // 체력 0 으로 꺼졌지만 전력이 없어 카운트다운이 멈춰 있다
            hud.RefreshNow();
            Assert.AreEqual("보호막 1기: 무전력 1", hud.Status.RowText(3), "오프라인 + 무전력: 카운트다운이 멈춘 상태이므로 무전력으로 센다");
            Assert.AreEqual(1, hud.Status.ShieldRowCount, "무전력 보호막은 재가동 목록에 없다");

            Extractor plant = PowerPlant(150f);
            Gm.Power.Connect(plant, lone);   // 전력이 들어오면 재가동 카운트다운이 돈다
            hud.RefreshNow();
            Assert.AreEqual("보호막 1기: 재가동 1 (가장 빠른 10:00)", hud.Status.RowText(3));
            Assert.AreEqual("  · 행성 #1  재가동 10:00", hud.Status.RowText(4));
            Metric.Log($"HUD 무전력 구분: 전력 없음 '보호막 1기: 무전력 1' -> 오프라인 + 전력 없음 '보호막 1기: 무전력 1' (목록 없음) -> 전력 연결 '{hud.Status.RowText(3)}' + '{hud.Status.RowText(4)}'");
        }

        [UnityTest]
        public IEnumerator ShieldsOnAnAsteroid_AreNamedAfterTheAsteroid_AndNumberedPerBody()
        {
            yield return Setup();
            Asteroid l2 = world.AsteroidNamed("L2");
            Extractor planetPlant = PowerPlant(40f);
            ShieldGenerator planetShield = Shield(TestWorld.Dir(0f, 80f), planetPlant);
            Extractor asteroidPlant = (Extractor)world.SpawnBuildingLocal(l2, BuildingKind.ExtractorTier2, Vector3.up);
            ShieldGenerator first = (ShieldGenerator)world.SpawnBuildingLocal(l2, BuildingKind.ShieldGenerator, new Vector3(1f, 1f, 0f).normalized);
            ShieldGenerator second = (ShieldGenerator)world.SpawnBuildingLocal(l2, BuildingKind.ShieldGenerator, new Vector3(-1f, 1f, 0f).normalized);
            Gm.Power.Connect(asteroidPlant, first);
            Gm.Power.Connect(asteroidPlant, second);
            planetShield.SetHealth(0f);
            planetShield.Tick(30f);   // 570
            first.SetHealth(0f);
            first.Tick(90f * 2f);     // 소행성 추출기 2단 Lv1은 출력 45 -> 소비 30(2기) 이라 충족률 1: 남은 420
            second.SetHealth(0f);
            second.Tick(300f);        // 300
            Assert.AreEqual(1f, first.Efficiency, 1e-6f);
            hud.RefreshNow();
            Assert.AreEqual("보호막 3기: 재가동 3 (가장 빠른 5:00)", hud.Status.RowText(3));
            Assert.AreEqual("  · 소행성 L2 #2  재가동 5:00", hud.Status.RowText(4), "소행성 L2 에서 두 번째로 지은 보호막");
            Assert.AreEqual("  · 소행성 L2 #1  재가동 7:00", hud.Status.RowText(5));
            Assert.AreEqual("  · 행성 #1  재가동 9:30", hud.Status.RowText(6), "번호는 천체마다 따로 센다");
            Metric.Log($"HUD 보호막 이름: '{hud.Status.RowText(4)}' / '{hud.Status.RowText(5)}' / '{hud.Status.RowText(6)}'");
        }

        [UnityTest]
        public IEnumerator TheRestartCountdown_ShrinksOnTheHud_EverySecond_For600Seconds()
        {
            yield return Setup(asteroids: false);
            ShieldGenerator shield = Shield(TestWorld.Dir(0f, 80f), PowerPlant(40f));
            shield.SetHealth(0f);
            Assert.AreEqual(600f, shield.RestartRemaining);
            Time.captureDeltaTime = 0.5f;   // 프레임을 0.5초로 고정: 600초 = 1200프레임을 빠르게 (배치 모드)
            yield return null;
            string previousLine = hud.Status.RowText(4);
            string firstLine = previousLine;
            int previousWrites = hud.Status.ShieldWriteCount;
            int frames = 0, mismatches = 0, increases = 0, writeMismatches = 0, textChanges = 0;
            int lastSeconds = int.MaxValue;
            string lastLine = previousLine;
            var seen = new HashSet<string> { previousLine };
            int finalWrites = 0;
            while (shield.IsOffline && frames < 1300)
            {
                yield return null;
                frames++;
                int writes = hud.Status.ShieldWriteCount - previousWrites;
                previousWrites = hud.Status.ShieldWriteCount;
                if (!shield.IsOffline) { finalWrites = writes; break; }
                float remaining = shield.RestartRemaining;
                int seconds = Mathf.Max(0, Mathf.CeilToInt(remaining - 1e-4f));
                string line = hud.Status.RowText(4);
                if (line != "  · 행성 #1  재가동 " + HudText.MinutesSeconds(seconds)) mismatches++;
                bool changed = line != previousLine;
                if (changed) textChanges++;
                if (writes != (changed ? 1 : 0)) writeMismatches++;   // 문자열은 글자가 바뀐 프레임에만 새로 만든다
                if (seconds > lastSeconds) increases++;
                lastSeconds = seconds;
                previousLine = line;
                lastLine = line;
                seen.Add(line);
            }
            Time.captureDeltaTime = 0f;
            Assert.AreEqual(0, mismatches, "HUD 의 남은 시간은 매 프레임 보호막의 실제 남은 시간(올림)과 같다");
            Assert.AreEqual(0, increases, "남은 시간은 줄기만 한다");
            Assert.AreEqual(0, writeMismatches, "글자가 바뀐 프레임에만 문자열을 새로 만든다 (바뀌지 않은 프레임은 0번)");
            Assert.AreEqual(599, textChanges, "처음 문구(10:00) 뒤로 1초에 한 번씩 599번 바뀐다 (9:59 ... 0:01)");
            Assert.AreEqual(600, seen.Count, "10:00 부터 0:01 까지 600가지 문구");
            Assert.IsFalse(shield.IsOffline, "600초 뒤 재가동");
            Assert.GreaterOrEqual(finalWrites, 1, "재가동이 끝난 프레임에 요약이 가동으로 바뀐다");
            Assert.AreEqual("  · 행성 #1  재가동 10:00", firstLine);
            Assert.AreEqual("  · 행성 #1  재가동 0:01", lastLine);
            hud.RefreshNow();
            Assert.AreEqual("보호막 1기: 가동 1 · 가장 낮은 체력 100%", hud.Status.RowText(3), "재가동이 끝나면 요약이 가동으로 바뀌고 목록이 사라진다");
            Assert.AreEqual(1, hud.Status.ShieldRowCount);
            Metric.Log($"HUD 재가동 카운트다운(0.5초 고정 프레임 {frames}개): '{firstLine}' -> '{lastLine}', 서로 다른 문구 {seen.Count}가지, 글자가 바뀐 프레임 {textChanges}번(문자열을 새로 만든 프레임과 일치, 불일치 {writeMismatches}), 남은 시간 불일치 {mismatches}, 증가 {increases} -> 재가동 뒤 '{hud.Status.RowText(3)}'");
        }

        // ── (d) 현재 있는 천체 이름 / 우주선 조종 중 ────────────────

        [UnityTest]
        public IEnumerator TheLocationLine_FollowsThePlayersBody_AfterEnterBody()
        {
            yield return Setup();
            PlayerController player = Gm.Player;
            hud.RefreshNow();
            Assert.AreEqual("현재 천체  행성", hud.Status.LocationContent, "처음에는 행성 위");
            var names = new List<string>();
            foreach (Asteroid a in Gm.Asteroids)
            {
                player.EnterBody(a, Vector3.up);
                hud.RefreshNow();   // 같은 프레임에 바로 갱신된다
                Assert.AreSame(a, player.CurrentBody);
                Assert.AreEqual("현재 천체  " + a.DisplayName, hud.Status.LocationContent);
                names.Add(hud.Status.LocationContent);
            }
            Assert.AreEqual(new[] { "현재 천체  소행성 L1", "현재 천체  소행성 L2", "현재 천체  소행성 L3", "현재 천체  소행성 H1", "현재 천체  소행성 H2" }, names.ToArray());
            player.EnterBody(Gm.Planet, Vector3.up);
            yield return null;   // 실제 프레임에서도 같다
            Assert.AreEqual("현재 천체  행성", hud.Status.LocationContent);
            Metric.Log("HUD 현재 천체 줄(EnterBody): " + string.Join(" / ", names) + " -> 행성");
        }

        [UnityTest]
        public IEnumerator WhilePiloting_TheLocationLineShowsTheBodyNearestToTheShip_AndWalkingAgainShowsTheBodyUnderTheFeet()
        {
            // 3차 2단계: 로켓 비행 중 줄('비행 중 → 목적지 (남은 시간)')은 없어졌다. 우주선을 조종하는 동안에는 플레이어가 어느 천체에도 서 있지 않아(CurrentBody == null)
            // 현재 천체 줄이 우주선에서 가장 가까운 천체를 보여 준다.
            yield return Setup();
            PlayerController player = Gm.Player;
            hud.RefreshNow();
            Assert.AreEqual("현재 천체  행성", hud.Status.LocationContent, "걷는 동안: 서 있는 천체");

            // 소행성 L1 위에 건조소를 세우고 우주선을 건조해 탑승한다
            Asteroid l1 = world.AsteroidNamed("L1");
            LaunchPad pad = world.SpawnLaunchPad(l1, Vector3.up);
            Spaceship ship = HudShipTestUtil.BuildShip(world, pad);
            HudShipTestUtil.WalkToBoardSocket(world, ship);
            Assert.IsTrue(Gm.Ships.Board(player), "탑승");
            Assert.IsTrue(player.IsRiding);
            Assert.IsNull(player.CurrentBody, "탑승 중에는 플레이어가 어느 천체에도 서 있지 않다");
            Assert.AreSame(l1, ship.NearestBody, "구성: 소행성 L1 건조소 갑판 위에 앉은 우주선에서 가장 가까운 천체는 L1");
            int writesBefore = hud.Status.LocationWriteCount;
            hud.RefreshNow();   // 같은 프레임에 바로 갱신된다
            Assert.AreEqual("현재 천체  소행성 L1", hud.Status.LocationContent, "조종 중: 우주선에서 가장 가까운 천체");
            Assert.AreEqual(writesBefore + 1, hud.Status.LocationWriteCount, "천체가 바뀐 한 번만 문자열을 만든다");
            hud.RefreshNow();
            hud.RefreshNow();
            Assert.AreEqual(writesBefore + 1, hud.Status.LocationWriteCount, "같은 천체이면 다시 만들지 않는다");
            Assert.AreEqual(string.Empty, hud.PromptContent, "하단 안내 줄에는 조종 중 문구가 없다 (조종 안내는 우주선 계기 패널)");
            StringAssert.DoesNotContain("비행 중", hud.Status.LocationContent, "예전 비행 중 줄은 없다");

            // 하차하면 플레이어가 선 천체(소행성 L1)로 돌아온다
            Assert.IsTrue(Gm.Ships.Disembark(), "착륙한 우주선에서 하차");
            hud.RefreshNow();
            Assert.IsFalse(player.IsRiding);
            Assert.AreSame(l1, player.CurrentBody, "내린 천체");
            Assert.AreEqual("현재 천체  소행성 L1", hud.Status.LocationContent, "하차 뒤: 서 있는 천체");
            player.EnterBody(Gm.Planet, Vector3.up);
            yield return null;   // 실제 프레임에서도 같다
            Assert.AreEqual("현재 천체  행성", hud.Status.LocationContent, "행성으로 돌아오면 행성");
            string asteroidLine = HudText.Location(l1.DisplayName);
            Metric.Log($"HUD 조종 중 현재 천체 줄: 걷는 동안 '현재 천체  행성' -> 소행성 L1 건조소에서 탑승 '{asteroidLine}' (플레이어 CurrentBody 는 null) -> 하차 '현재 천체  소행성 L1' -> 행성 '현재 천체  행성'");
        }

        // ── 전선 도구 안내 · 송수신기 짝짓기 안내 (9단계 리뷰 지적, 3차 3단계에서 새 전선 규칙으로) ──────────────────

        /// <summary>BuildController 가 지금 그리는 전선 미리보기에서 HUD 가 메뉴 맨 아래에 보여 줘야 하는 정보 줄 (순수 함수로 만든 기대값)</summary>
        static string ExpectedWireInfo(BuildController build, float maxLength)
        {
            WireCheck check = build.WirePreviewCheck;
            HudText.WireMeters(build.WirePreviewLength, maxLength, check == WireCheck.TooLong, out int length, out int max);
            return HudView.WirePreviewInfoText(check, length, max, build.WirePreviewCost, build.WirePreviewToGround);
        }

        /// <summary>건설 메뉴 글자가 패널 안에 들어간다 (가로 여백 18, 세로 여백 14 - 실제 글자 크기를 잰다)</summary>
        void AssertTheMenuTextFits(string label)
        {
            var menuLabel = Panel("BuildMenu").Find("MenuText").GetComponent<UnityEngine.UI.Text>();
            Assert.LessOrEqual(18f + menuLabel.preferredWidth, Panel("BuildMenu").rect.width, label + ": 건설 메뉴 글자가 패널 가로 안에 들어간다");
            Assert.LessOrEqual(14f + menuLabel.preferredHeight, Panel("BuildMenu").rect.height, label + ": 건설 메뉴 글자가 패널 세로 안에 들어간다");
        }

        [UnityTest]
        public IEnumerator ClickingARelayFirst_ShowsPairingOnlyWithShiftAndTheOtherKindAimed_ElseTheWireText()
        {
            yield return Setup(asteroids: false);
            var input = new FakeInput();
            GameInput.Source = input;   // 월드를 만들면 입력이 장치로 되돌려지므로 그 뒤에 꽂는다
            world.CreateCamera();
            PlayerController player = Gm.Player;
            var build = player.GetComponent<BuildController>();
            var interactor = player.GetComponent<PlayerInteractor>();
            Vector3 playerDir = (player.transform.position - world.Planet.Center).normalized;
            Vector3 forward = player.transform.forward;
            Vector3 ahead = world.Offset(playerDir, 8f, forward);
            Receiver receiver = world.SpawnReceiver(ahead);                                 // 정면 8m: 십자선이 가리킨다
            Transmitter transmitter = world.SpawnTransmitter(world.Offset(playerDir, 14f, -forward));   // 등 뒤 14m
            Transmitter otherTransmitter = world.SpawnTransmitter(world.Offset(playerDir, 20f, -forward + player.transform.right));
            Turret turret = world.SpawnTurret(world.Offset(playerDir, 14f, player.transform.right));
            yield return null;
            yield return null;
            Assert.AreSame(receiver, interactor.AimedBuilding, "구성: 십자선이 정면 8m 의 수신기를 가리킨다");
            float maxLength = Gm.Config.wire.maxLength;

            build.SelectTool(BuildTool.Wire);
            yield return null;
            hud.RefreshNow();
            StringAssert.Contains(HudText.WireHintStartWrapped, hud.MenuContent, "첫 건물을 고르기 전: 시작 건물 선택 · 우클릭 전선 철거");
            StringAssert.Contains("좌클릭: 시작 건물 선택\n우클릭: 전선 철거", hud.MenuContent);
            StringAssert.DoesNotContain(HudView.MenuFooter, hud.MenuContent, "전선 도구는 안내 문구가 우클릭을 말하므로 우클릭 안내 줄이 따로 없다");
            StringAssert.DoesNotContain("길이", hud.MenuContent, "고른 건물이 없으니 미리보기 정보 줄이 없다");
            AssertTheMenuTextFits("전선 도구 (선택 전)");

            // 일반 건물(포탑)을 첫 클릭: 전선 안내 + 전선 미리보기 + 정면 수신기까지의 미리보기 정보 (송수신기도 일반 건물과는 전선으로 이을 수 있다: 연결 수 1)
            build.HandleWireClick(turret);
            yield return null;
            yield return null;
            hud.RefreshNow();
            StringAssert.Contains(HudText.WireHintNextWrapped, hud.MenuContent, "일반 건물을 첫 클릭하면 다른 건물 또는 빈 땅 안내");
            StringAssert.Contains("좌클릭: 다른 건물 또는 빈 땅\n(기둥 자동 설치) · 우클릭: 선택 취소", hud.MenuContent);
            StringAssert.DoesNotContain("짝짓기", hud.MenuContent);
            StringAssert.DoesNotContain("끊김", hud.MenuContent, "같은 쌍을 다시 클릭해도 끊기지 않는다 (끊는 것은 우클릭 철거)");
            Assert.IsNotNull(Gm.Wires.PreviewLine, "전선 미리보기가 그려진다");
            Assert.IsTrue(Gm.Wires.PreviewLine.gameObject.activeSelf, "일반 건물 첫 클릭: 전선 미리보기 켜짐");
            Assert.IsTrue(Gm.Wires.PairingPreviewLine == null || !Gm.Wires.PairingPreviewLine.gameObject.activeSelf, "짝짓기 미리보기는 꺼져 있다");
            Assert.IsTrue(build.WirePreviewActive, "정면 수신기까지 전선 미리보기 정보가 있다");
            Assert.IsFalse(build.WirePreviewToGround, "건물을 가리키는 중");
            Assert.AreEqual(WireCheck.Ok, build.WirePreviewCheck, "포탑 - 수신기: 이을 수 있다");
            string wireInfo = ExpectedWireInfo(build, maxLength);
            StringAssert.EndsWith(wireInfo, hud.MenuContent, "메뉴 맨 아래가 전선 미리보기 정보 줄");
            StringAssert.Contains("최대 100m\n비용 나무 11 · 광석 0", wireInfo);   // 약 16m = 25m 이하 = 나무 11
            AssertTheMenuTextFits("포탑 첫 클릭");

            // 클릭을 취소하고 송신기를 첫 클릭: 수신기를 조준해도 Shift 를 누르지 않으면 일반 전선 미리보기다.
            build.HandleWireClick(turret);
            Assert.IsNull(build.WireFirst);
            build.HandleWireClick(transmitter);
            Assert.AreSame(transmitter, build.WireFirst);
            yield return null;
            yield return null;
            hud.RefreshNow();
            StringAssert.Contains(HudText.WireHintNextWrapped, hud.MenuContent);
            StringAssert.DoesNotContain("짝짓기", hud.MenuContent, "Shift 없는 송수신기 조합은 전선 안내");
            Assert.IsTrue(build.WirePreviewActive);
            Assert.AreEqual(WireCheck.Ok, build.WirePreviewCheck);
            Assert.IsTrue(Gm.Wires.PreviewLine.gameObject.activeSelf);
            Assert.IsTrue(Gm.Wires.PairingPreviewLine == null || !Gm.Wires.PairingPreviewLine.gameObject.activeSelf);
            AssertTheMenuTextFits("송신기 첫 클릭 (수신기 조준, Shift 없음)");

            input.BoostHeld = true;
            yield return null;
            yield return null;
            hud.RefreshNow();
            string expectedHint = "송수신기 짝짓기:\nShift+클릭으로 수신기 선택";
            StringAssert.Contains(expectedHint, hud.MenuContent, "Shift + 반대 종류 조준: 무선 짝짓기 안내");
            AssertTheMenuTextFits("송신기 첫 클릭 (수신기 조준)");
            var menuLabel = Panel("BuildMenu").Find("MenuText").GetComponent<UnityEngine.UI.Text>();
            StringAssert.DoesNotContain("다른 건물 또는 빈 땅", hud.MenuContent, "전선용 안내는 사라진다");
            StringAssert.DoesNotContain("길이", hud.MenuContent, "짝짓기 중에는 전선 미리보기 정보 줄이 없다");
            StringAssert.EndsWith(HudView.MenuFooter, hud.MenuContent, "짝짓기 안내에는 예전처럼 우클릭 안내 줄이 붙는다");
            Assert.AreSame(receiver, interactor.AimedBuilding);
            Assert.IsFalse(Gm.Wires.PreviewLine.gameObject.activeSelf, "송수신기 첫 클릭 + 반대 종류 조준: 전선(청록) 미리보기는 꺼진다");
            LineRenderer pairing = Gm.Wires.PairingPreviewLine;
            Assert.IsNotNull(pairing, "수신기를 가리키는 동안 짝짓기 미리보기가 켜진다");
            Assert.IsTrue(pairing.gameObject.activeSelf);
            Assert.AreEqual(2, pairing.positionCount);
            Assert.AreEqual(0f, Vector3.Distance(transmitter.AntennaPosition, pairing.GetPosition(0)), 1e-3f, "시작 = 첫 번째 송신기의 안테나");
            Assert.AreEqual(0f, Vector3.Distance(receiver.AntennaPosition, pairing.GetPosition(1)), 1e-3f, "끝 = 가리키는 수신기의 안테나");
            Assert.AreSame(Gm.Catalog.transmissionLinkMaterial, pairing.sharedMaterial, "연결된 뒤의 선과 같은 금빛 재질");
            Assert.AreEqual(Gm.Config.transmission.linkWidth, pairing.widthMultiplier, 1e-6f);

            // Shift 를 놓으면 같은 두 건물 사이에도 청록 전선 미리보기로 돌아간다.
            input.BoostHeld = false;
            yield return null;
            yield return null;
            hud.RefreshNow();
            StringAssert.Contains(HudText.WireHintNextWrapped, hud.MenuContent);
            Assert.IsTrue(Gm.Wires.PreviewLine.gameObject.activeSelf);
            Assert.IsFalse(pairing.gameObject.activeSelf);

            // 다시 Shift+클릭하면 짝지어지고 안내가 첫 건물 선택 문구로 돌아간다.
            input.BoostHeld = true;
            input.FirePressed = true;
            yield return null;
            input.FirePressed = false;
            Assert.AreSame(receiver, transmitter.Partner);
            Assert.IsNull(build.WireFirst);
            yield return null;
            yield return null;
            hud.RefreshNow();
            StringAssert.Contains(HudText.WireHintStartWrapped, hud.MenuContent);
            Assert.IsFalse(Gm.Wires.PairingPreviewLine.gameObject.activeSelf, "짝지은 뒤에는 미리보기가 꺼진다");

            // 수신기를 첫 클릭하고 자기 자신(같은 건물)을 가리키는 동안은 반대 종류를 조준하는 것이 아니다: 짝짓기 미리보기도 안내도 없고 전선 안내다
            build.HandleWireClick(receiver);
            Assert.AreSame(receiver, build.WireFirst);
            yield return null;
            yield return null;
            hud.RefreshNow();
            Assert.AreSame(receiver, interactor.AimedBuilding);
            Assert.IsFalse(Gm.Wires.PairingPreviewLine.gameObject.activeSelf, "자기 자신(같은 건물)을 가리키는 동안은 미리보기 없음");
            StringAssert.Contains(HudText.WireHintNextWrapped, hud.MenuContent, "송수신기도 전선으로 이을 수 있으니, 반대 종류를 조준하지 않는 동안은 전선 안내");
            StringAssert.DoesNotContain("짝짓기", hud.MenuContent);
            AssertTheMenuTextFits("수신기 첫 클릭 (자기 자신 조준)");

            // Shift 를 누른 상태로 반대 종류를 가리키면 짝짓기 안내로 바뀐다 (정면 5m 의 송신기가 수신기보다 가까워 십자선에 걸린다).
            Transmitter nearTransmitter = world.SpawnTransmitter(world.Offset(playerDir, 5f, forward));
            yield return null;
            yield return null;
            hud.RefreshNow();
            Assert.AreSame(nearTransmitter, interactor.AimedBuilding, "구성: 십자선이 정면 5m 의 송신기를 가리킨다");
            StringAssert.Contains("송수신기 짝짓기:\nShift+클릭으로 송신기 선택", hud.MenuContent, "수신기를 첫 클릭 + Shift + 송신기 조준: 반대 종류는 송신기");
            StringAssert.DoesNotContain("다른 건물 또는 빈 땅", hud.MenuContent);
            Assert.IsTrue(Gm.Wires.PairingPreviewLine.gameObject.activeSelf, "반대 종류를 가리키는 동안 금빛 짝짓기 미리보기");
            AssertTheMenuTextFits("수신기 첫 클릭 (송신기 조준)");
            build.HandleWireClick(receiver);   // 선택 취소
            input.BoostHeld = false;
            Assert.IsNull(build.WireFirst);
            Assert.IsNotNull(otherTransmitter);
            Metric.Log($"전선 도구 안내(3차 3단계): 선택 전 '{HudText.WireHintStartWrapped.Replace("\n", " / ")}', 포탑 첫 클릭 '{HudText.WireHintNextWrapped.Replace("\n", " / ")}' + 정보 줄 '{wireInfo}', 송신기 첫 클릭 + 수신기 조준 → '{expectedHint.Replace("\n", " / ")}' (메뉴 글자 가로 {18f + menuLabel.preferredWidth:F1} <= {Panel("BuildMenu").rect.width:F0}) + 금빛 짝짓기 미리보기(안테나 {Vector3.Distance(pairing.GetPosition(0), pairing.GetPosition(1)):F2}m), 수신기 첫 클릭 + 자기 자신 조준 → 전선 안내, + 송신기 조준 → 반대 종류(송신기) 짝짓기 안내");
        }

        [UnityTest]
        public IEnumerator TheWireToolInfoLine_ShowsLengthMaxAndCostToABuilding_AndTheReasonWhenTheWireCannotBeMade()
        {
            yield return Setup(asteroids: false);
            GameInput.Source = new FakeInput();
            world.CreateCamera();
            PlayerController player = Gm.Player;
            var build = player.GetComponent<BuildController>();
            var interactor = player.GetComponent<PlayerInteractor>();
            Vector3 playerDir = (player.transform.position - world.Planet.Center).normalized;
            Vector3 forward = player.transform.forward;
            Turret target = world.SpawnTurret(world.Offset(playerDir, 8f, forward));                  // 정면 8m: 십자선이 가리킨다
            Turret near = world.SpawnTurret(world.Offset(playerDir, 14f, player.transform.right));    // 오른쪽 14m: 가까운 시작 건물
            Turret far = world.SpawnTurret(world.Offset(playerDir, 130f, -forward));                  // 등 뒤 130m: 너무 먼 시작 건물
            Extractor helper = world.SpawnExtractor(world.Offset(playerDir, 60f, -player.transform.right));
            yield return null;
            yield return null;
            Assert.AreSame(target, interactor.AimedBuilding, "구성: 십자선이 정면 8m 의 포탑을 가리킨다");
            float maxLength = Gm.Config.wire.maxLength;
            string warnTag = "<color=#" + UiKit.Hex(UiKit.Warn) + ">";

            build.OpenMenu();
            build.SelectTool(BuildTool.Wire);

            // ① 이을 수 있다: 길이 · 최대 · 비용 (경고색 없음)
            build.HandleWireClick(near);
            yield return null;
            yield return null;
            hud.RefreshNow();
            Assert.IsTrue(build.WirePreviewActive);
            Assert.IsFalse(build.WirePreviewToGround);
            Assert.AreEqual(WireCheck.Ok, build.WirePreviewCheck);
            string ok = ExpectedWireInfo(build, maxLength);
            StringAssert.EndsWith(ok, hud.MenuContent);
            StringAssert.DoesNotContain(warnTag, ok, "이을 수 있으면 경고색이 아니다");
            StringAssert.Contains("최대 100m\n비용 나무 11 · 광석 0", ok, "약 16m = 25m 이하 = 나무 11");
            AssertTheMenuTextFits("정보 줄: 이을 수 있음");
            int writesOk = hud.MenuWriteCount;
            hud.RefreshNow();
            hud.RefreshNow();
            Assert.AreEqual(writesOk, hud.MenuWriteCount, "같은 상태로 다시 갱신해도 글자를 다시 만들지 않는다");

            // ② 너무 길다: 시작 건물이 130m 뒤 (고정점 사이 약 138m) -> 이유를 경고색으로
            build.HandleWireClick(near);   // 선택 취소
            Assert.IsNull(build.WireFirst);
            build.HandleWireClick(far);
            Assert.AreSame(far, build.WireFirst);
            yield return null;
            yield return null;
            hud.RefreshNow();
            Assert.AreEqual(WireCheck.TooLong, build.WirePreviewCheck, "130m 뒤의 건물은 너무 멀다");
            Assert.Greater(build.WirePreviewLength, maxLength);
            string tooLong = ExpectedWireInfo(build, maxLength);
            StringAssert.EndsWith(tooLong, hud.MenuContent);
            StringAssert.Contains(warnTag + "너무 김 (", tooLong, "이유가 경고색");
            StringAssert.Contains("m / 최대 100m)", tooLong);
            AssertTheMenuTextFits("정보 줄: 너무 김");

            // ③ 조준한 건물의 전선 연결이 가득 찼다 (포탑은 전선 1개): 다른 건물과 이미 이어 두었다
            build.HandleWireClick(far);    // 선택 취소
            Assert.IsTrue(Gm.Power.Connect(target, helper), "구성: 정면 포탑을 다른 건물과 이어 둔다");
            build.HandleWireClick(near);
            yield return null;
            yield return null;
            hud.RefreshNow();
            Assert.AreEqual(WireCheck.CapacityB, build.WirePreviewCheck, "조준한 건물의 연결이 가득 찼다");
            StringAssert.EndsWith(ExpectedWireInfo(build, maxLength), hud.MenuContent);
            StringAssert.Contains(warnTag + "대상 건물 연결 가득", hud.MenuContent);

            // ④ 자원이 모자란다 (비용 1): 지갑을 비운다
            Assert.IsTrue(Gm.Power.Disconnect(target, helper));
            world.Drain();
            yield return null;
            yield return null;
            hud.RefreshNow();
            Assert.AreEqual(WireCheck.Funds, build.WirePreviewCheck, "지갑이 비었다");
            StringAssert.EndsWith(ExpectedWireInfo(build, maxLength), hud.MenuContent);
            StringAssert.Contains(warnTag + "자원 부족 (필요 나무 11 · 광석 0)", hud.MenuContent);

            // ⑤ 이미 전선으로 이어진 쌍을 다시 가리킨다
            world.Fund(100, 0);
            Assert.IsTrue(Gm.Wiring.TryConnect(near, target, out WireCheck connected), "구성: 시작 건물과 정면 포탑을 이어 둔다 (" + connected + ")");
            yield return null;
            yield return null;
            hud.RefreshNow();
            Assert.AreEqual(WireCheck.Duplicate, build.WirePreviewCheck);
            StringAssert.EndsWith(ExpectedWireInfo(build, maxLength), hud.MenuContent);
            StringAssert.Contains(warnTag + "이미 이어짐", hud.MenuContent);
            Metric.Log($"전선 미리보기 정보 줄(건물): 이을 수 있음 '{ok}' / 너무 김 '{tooLong}' / 대상 연결 가득 · 자원 부족 · 이미 이어짐 (경고색 {warnTag})");
        }

        [UnityTest]
        public IEnumerator TheWireToolInfoLine_AimedAtTheGround_ShowsTheCostWithThePole_AndTheReasonWhenItCannotBeMade()
        {
            yield return Setup(asteroids: false);
            GameInput.Source = new FakeInput();
            world.CreateCamera();
            PlayerController player = Gm.Player;
            var build = player.GetComponent<BuildController>();
            var rig = player.GetComponent<PlayerCameraRig>();
            Vector3 playerDir = (player.transform.position - world.Planet.Center).normalized;
            Vector3 forward = player.transform.forward;
            Turret first = world.SpawnTurret(world.Offset(playerDir, 12f, -forward));     // 등 뒤 12m: 시작 건물
            Turret far = world.SpawnTurret(world.Offset(playerDir, 130f, -forward));      // 등 뒤 130m: 너무 먼 시작 건물
            Extractor helper = world.SpawnExtractor(world.Offset(playerDir, 90f, player.transform.right));
            float maxLength = Gm.Config.wire.maxLength;
            ResourceCost poleCost = Gm.Buildings.CostOf(BuildingKind.WirePoleMk1);
            string warnTag = "<color=#" + UiKit.Hex(UiKit.Warn) + ">";
            world.Drain();
            world.Fund(500, 500);

            build.OpenMenu();
            build.SelectTool(BuildTool.Wire);
            build.HandleWireClick(first);
            rig.SetPitch(-30f);   // 발밑 앞의 땅을 본다 (약 2.8m 앞): 빈 땅 클릭 = 전선 기둥 Mk1 자동 설치
            yield return null;
            yield return null;
            yield return null;
            hud.RefreshNow();

            // ① 빈 땅까지 이을 수 있다: 비용은 기둥 + 전선
            Assert.IsTrue(build.WirePreviewActive, "빈 땅을 가리키는 동안 전선 미리보기 정보가 있다");
            Assert.IsTrue(build.WirePreviewToGround);
            Assert.AreEqual(WireCheck.Ok, build.WirePreviewCheck, "기둥 자리가 유효하고 자원이 충분하다");
            Assert.AreEqual(poleCost + new ResourceCost(11, 0), build.WirePreviewCost, "기둥 Mk1 값 + 전선(25m 이하 = 11)");
            string ok = ExpectedWireInfo(build, maxLength);
            StringAssert.EndsWith(ok, hud.MenuContent);
            StringAssert.Contains("기둥 포함 비용 " + (poleCost + new ResourceCost(11, 0)), ok);
            StringAssert.Contains("최대 100m", ok, "자동으로 세우는 기둥 Mk1 은 송전탑이 아니라 최대 100m");
            AssertTheMenuTextFits("정보 줄: 빈 땅까지");

            // ② 자원 부족: 기둥 + 전선 합계가 필요한 값으로 보인다
            world.Drain();
            world.Fund(5, 5);
            yield return null;
            yield return null;
            hud.RefreshNow();
            Assert.AreEqual(WireCheck.Funds, build.WirePreviewCheck);
            StringAssert.EndsWith(ExpectedWireInfo(build, maxLength), hud.MenuContent);
            StringAssert.Contains(warnTag + "자원 부족 (필요 " + (poleCost + new ResourceCost(11, 0)) + ")", hud.MenuContent);
            world.Fund(500, 500);

            // ③ 너무 길다: 시작 건물이 130m 뒤
            build.HandleWireClick(first);   // 선택 취소
            build.HandleWireClick(far);
            yield return null;
            yield return null;
            hud.RefreshNow();
            Assert.AreEqual(WireCheck.TooLong, build.WirePreviewCheck);
            StringAssert.EndsWith(ExpectedWireInfo(build, maxLength), hud.MenuContent);
            StringAssert.Contains(warnTag + "너무 김 (", hud.MenuContent);

            // ④ 시작 건물의 연결이 가득 찼다 (포탑은 전선 1개)
            build.HandleWireClick(far);     // 선택 취소
            Assert.IsTrue(Gm.Power.Connect(first, helper), "구성: 시작 건물을 다른 건물과 이어 둔다");
            build.HandleWireClick(first);
            yield return null;
            yield return null;
            hud.RefreshNow();
            Assert.AreEqual(WireCheck.CapacityA, build.WirePreviewCheck);
            StringAssert.Contains(warnTag + "시작 건물 연결 가득", hud.MenuContent);
            Assert.IsTrue(Gm.Power.Disconnect(first, helper));

            // ⑤ 기둥 자리가 막혔다: 가리킨 땅 곁(약 2m)에 건물이 있다
            Turret blocker = world.SpawnTurret(world.Offset(playerDir, 5f, forward));
            yield return null;
            yield return null;
            hud.RefreshNow();
            Assert.IsTrue(build.WirePreviewActive);
            Assert.IsTrue(build.WirePreviewToGround, "구성: 건물이 아니라 땅을 가리키고 있다");
            Assert.AreEqual(WireCheck.NoPlacement, build.WirePreviewCheck, "다른 건물과 너무 가까워 기둥을 세울 수 없다");
            StringAssert.Contains(warnTag + "자리 없음", hud.MenuContent);
            Assert.IsNotNull(blocker);
            Metric.Log($"전선 미리보기 정보 줄(빈 땅): 이을 수 있음 '{ok}' / 자원 부족 · 너무 김 · 시작 건물 연결 가득 · 자리 없음 (경고색), 기둥 Mk1 {poleCost} + 전선 11 = {poleCost + new ResourceCost(11, 0)}");
        }

        [UnityTest]
        public IEnumerator ThePylonPair_ShowsTheLongerMaximum_ButAPylonToAnOrdinaryBuildingDoesNot()
        {
            yield return Setup(asteroids: false);
            GameInput.Source = new FakeInput();
            world.CreateCamera();
            PlayerController player = Gm.Player;
            var build = player.GetComponent<BuildController>();
            var interactor = player.GetComponent<PlayerInteractor>();
            WireConfig wire = Gm.Config.wire;
            Vector3 playerDir = (player.transform.position - world.Planet.Center).normalized;
            Vector3 forward = player.transform.forward;
            Pylon first = world.SpawnPylon(world.Offset(playerDir, 10f, -forward));      // 등 뒤 10m: 시작 송전탑
            Pylon second = world.SpawnPylon(world.Offset(playerDir, 22f, forward));      // 정면 22m: 조준 정보 사거리(interactRange 14m) 밖, 전선 도구 조준 사거리(aimRange 30m) 안
            yield return null;
            yield return null;
            Assert.IsNull(interactor.AimedBuilding, "구성: 22m 는 interactRange(" + Gm.Config.player.interactRange + "m) 밖이라 조준 건물 정보 대상이 아니다");
            Assert.Less(22f, wire.aimRange, "구성: 22m 는 전선 도구 조준 사거리 안");

            build.OpenMenu();
            build.SelectTool(BuildTool.Wire);
            build.HandleWireClick(first);
            yield return null;
            yield return null;
            hud.RefreshNow();
            Assert.IsTrue(build.WirePreviewActive, "정면 22m 의 송전탑까지 전선 미리보기 정보가 있다");
            Assert.AreEqual(WireCheck.Ok, build.WirePreviewCheck, "송전탑 - 송전탑 약 32m");
            StringAssert.Contains("/ 최대 " + Mathf.RoundToInt(wire.pylonMaxLength) + "m", hud.MenuContent, "양 끝이 송전탑이면 최대는 pylonMaxLength");
            StringAssert.DoesNotContain("/ 최대 " + Mathf.RoundToInt(wire.maxLength) + "m", hud.MenuContent);
            string pylonPair = hud.MenuContent.Substring(hud.MenuContent.LastIndexOf("길이", StringComparison.Ordinal));

            // 같은 자리에 일반 건물(포탑)을 세우면 최대가 100m 로 돌아온다
            second.Dismantle();
            yield return null;
            yield return null;
            Turret turret = world.SpawnTurret(world.Offset(playerDir, 22f, forward));
            yield return null;
            yield return null;
            hud.RefreshNow();
            Assert.IsTrue(build.WirePreviewActive);
            Assert.AreEqual(WireCheck.Ok, build.WirePreviewCheck, "송전탑 - 포탑 약 34m");
            StringAssert.Contains("/ 최대 " + Mathf.RoundToInt(wire.maxLength) + "m", hud.MenuContent, "송전탑 - 일반 건물은 최대 maxLength");
            StringAssert.DoesNotContain("/ 최대 " + Mathf.RoundToInt(wire.pylonMaxLength) + "m", hud.MenuContent);
            Assert.IsNotNull(turret);
            Metric.Log($"송전탑 전선 최대 길이 표시: 송전탑 - 송전탑 '{pylonPair.Replace("</size>", string.Empty)}' (최대 {wire.pylonMaxLength}m), 송전탑 - 포탑은 최대 {wire.maxLength}m");
        }

        [UnityTest]
        public IEnumerator TheAimedBuildingPanel_ShowsTheWireUsage_ForEveryKindOfBuilding_AndIsBigEnoughForIt()
        {
            yield return Setup(asteroids: false);
            GameInput.Source = new FakeInput();
            world.CreateCamera();
            PlayerController player = Gm.Player;
            var interactor = player.GetComponent<PlayerInteractor>();
            var rig = player.GetComponent<PlayerCameraRig>();
            WireConfig wire = Gm.Config.wire;
            Vector3 playerDir = (player.transform.position - world.Planet.Center).normalized;
            Vector3 forward = player.transform.forward;
            Extractor helper = world.SpawnExtractor(world.Offset(playerDir, 90f, -forward));   // 전선 한 줄을 이어 줄 먼 건물
            var targetLabel = Panel("Target").Find("TargetText").GetComponent<UnityEngine.UI.Text>();

            // 건물 종류, 이을 수 있는 전선 수 (설정), 큰 패널(540x188)을 쓰는가 (줄이 많고 긴 시설)
            var cases = new (BuildingKind kind, int capacity, bool large)[]
            {
                (BuildingKind.Extractor, wire.extractorCapacity, false),
                (BuildingKind.ExtractorTier2, wire.extractorCapacity, false),
                (BuildingKind.ExtractorTier3, wire.extractorCapacity, false),
                (BuildingKind.Turret, wire.buildingCapacity, true),
                (BuildingKind.MissileLauncher, wire.buildingCapacity, true),
                (BuildingKind.Laser, wire.buildingCapacity, true),
                (BuildingKind.ShieldGenerator, wire.buildingCapacity, true),
                (BuildingKind.Radar, wire.buildingCapacity, true),
                (BuildingKind.Pylon, wire.pylonCapacity, true),
                (BuildingKind.Transmitter, wire.buildingCapacity, true),
                (BuildingKind.Receiver, wire.buildingCapacity, true),
                (BuildingKind.WirePoleMk1, wire.poleCapacityMk1, false),
                (BuildingKind.WirePoleMk2, wire.poleCapacityMk2, false),
                (BuildingKind.WirePoleMk3, wire.poleCapacityMk3, false),
            };
            var report = new System.Text.StringBuilder();
            foreach (var c in cases)
            {
                // 큰 추출기 모델도 플레이어와 겹치지 않게 둔다. 앞면은 조준 사거리 안에 있다.
                float distance = c.kind == BuildingKind.ExtractorTier2 || c.kind == BuildingKind.ExtractorTier3 ? 17f : 7f;
                Building b = world.SpawnBuilding(c.kind, world.Offset(playerDir, distance, forward));
                yield return null;
                yield return null;
                Assert.AreSame(b, interactor.AimedBuilding, c.kind + ": 구성: 십자선이 정면 " + distance + "m 의 건물을 가리킨다");
                hud.RefreshNow();
                Assert.IsTrue(Panel("Target").gameObject.activeSelf, c.kind + ": 조준 패널이 보인다");
                StringAssert.Contains(b.DisplayName, targetLabel.text, c.kind + ": 이름");
                StringAssert.Contains(HudText.WireUsage(0, c.capacity), targetLabel.text, c.kind + ": 이은 전선이 없다 -> 0/" + c.capacity);
                Vector2 expected = c.large ? HudLayout.TargetSizeLarge : HudLayout.TargetSize;
                Vector2 size = Panel("Target").sizeDelta;
                Assert.AreEqual(expected.x, size.x, 1e-3f, c.kind + ": 패널 가로");
                Assert.AreEqual(expected.y, size.y, 1e-3f, c.kind + ": 패널 세로 (전선 줄이 들어가는 크기)");
                Assert.LessOrEqual(16f + targetLabel.preferredWidth, size.x, c.kind + ": 가장 긴 줄이 패널 가로 안에 들어간다");
                Assert.LessOrEqual(10f + targetLabel.preferredHeight, size.y, c.kind + ": 모든 줄(전선 줄 포함)이 패널 세로 안에 들어간다");

                Assert.IsTrue(Gm.Power.Connect(b, helper), c.kind + ": 구성: 먼 건물과 전선 한 줄을 잇는다");
                hud.RefreshNow();
                StringAssert.Contains(HudText.WireUsage(1, c.capacity), targetLabel.text, c.kind + ": 전선 한 줄을 이으면 1/" + c.capacity);
                report.Append(c.kind).Append(" ").Append(HudText.WireUsage(1, c.capacity).Substring("전선 연결 ".Length)).Append(" (패널 ").Append(size.x.ToString("F0")).Append('x').Append(size.y.ToString("F0"))
                      .Append(" 글자 ").Append((16f + targetLabel.preferredWidth).ToString("F0")).Append('x').Append((10f + targetLabel.preferredHeight).ToString("F0")).Append("); ");
                b.Dismantle();
                yield return null;
                yield return null;
            }

            // 우주선 건조소: 충돌체가 낮아 시선을 아래로 숙여 가며 찾는다
            LaunchPad pad = world.SpawnLaunchPad(world.Offset(playerDir, 14f, forward));
            yield return AimAtBuilding(pad, rig, interactor);
            hud.RefreshNow();
            Assert.AreEqual("<size=18><b>우주선 건조소</b>  /  소비전력 없음  <size=15>HP 400/400</size></size>\n전선 연결 0/" + wire.buildingCapacity, targetLabel.text, "건조소: 이름과 HP 한 줄 + 전선 줄");
            Assert.AreEqual(HudLayout.TargetSize.y, Panel("Target").sizeDelta.y, 1e-3f);
            Metric.Log($"조준 건물 정보 패널의 전선 줄(전선 1개를 이은 뒤 n/m): {report}건조소 '{targetLabel.text.Replace("\n", " | ")}'; 한도: 일반 {wire.buildingCapacity} / 송전탑 {wire.pylonCapacity} / 기둥 Mk1~3 {wire.poleCapacityMk1}·{wire.poleCapacityMk2}·{wire.poleCapacityMk3}");
        }

        /// <summary>십자선이 target 을 가리킬 때까지 시선을 위아래로 바꿔 본다 (건조소 충돌체가 낮아 수평으로는 위를 지나칠 수 있다). 못 가리키면 시험 구성 실패</summary>
        IEnumerator AimAtBuilding(Building target, PlayerCameraRig rig, PlayerInteractor interactor)
        {
            foreach (float pitch in new[] { 0f, -2f, -4f, -6f, -8f, -10f, -12f })
            {
                rig.SetPitch(pitch);
                yield return null;
                yield return null;
                if (interactor.AimedBuilding == target) yield break;
            }
            Assert.Fail("구성: 십자선이 " + target.DisplayName + " 를 가리키지 못했다 (조준 대상 " + (interactor.AimedBuilding != null ? interactor.AimedBuilding.DisplayName : "없음") + ")");
        }

        [UnityTest]
        public IEnumerator TheBuildMenu_ListsSeventeenTools_WithThreeExtractorTiersAndTheNewSemicolonQuoteKeys()
        {
            yield return Setup(asteroids: false);
            world.SetFunds(868, 1736); // same affordability fixture: all poles and T2, but not T3
            GameInput.Source = new FakeInput();
            world.CreateCamera();
            var build = Gm.Player.GetComponent<BuildController>();
            BuildConfig cost = Gm.Config.build;
            string warnTag = "<color=#" + UiKit.Hex(UiKit.Warn) + ">";
            build.OpenMenu();
            yield return null;
            yield return null;
            hud.RefreshNow();

            // 머리 1 + 도구 17 + 빈 줄 1 + 안내 1 + 우클릭 안내 1
            string[] lines = hud.MenuContent.Split('\n');
            Assert.AreEqual(1 + HudLayout.BuildMenuToolCount + 1 + 1 + 1, lines.Length, "건설 메뉴 줄 수: " + lines.Length);
            StringAssert.Contains("건설 메뉴", lines[0]);
            string[] keys = { "[1]", "[2]", "[3]", "[4]", "[5]", "[6]", "[7]", "[8]", "[9]", "[0]", "[-]", "[=]", "[[]", "[]]", "[N]", "[;]", "[']" };
            string[] names = { "추출기 1단", "기관총 포탑", "전선", "미사일 발사대", "레이저", "보호막 발생기", "레이더", "송전탑", "우주선 건조소", "송신기", "수신기", "전선 기둥 Mk1", "전선 기둥 Mk2", "전선 기둥 Mk3", "핵 사일로", "추출기 2단", "추출기 3단" };
            Assert.AreEqual(HudLayout.BuildMenuToolCount, keys.Length);
            for (int i = 0; i < keys.Length; i++)
            {
                StringAssert.Contains(keys[i], lines[1 + i], (i + 1) + "번째 도구 줄의 키");
                StringAssert.Contains(names[i], lines[1 + i], (i + 1) + "번째 도구 줄의 이름");
            }
            Assert.AreEqual("  [3]  전선 연결 / 철거 (우클릭)", lines[3], "전선 줄: 좌클릭으로 잇고 우클릭으로 철거한다 (예전의 '끊기'가 아니다)");
            // 전선 기둥 세 줄: 비용은 BuildingService.CostOf (설정 build.wirePoleMk1~3Cost), Mk1 < Mk2 < Mk3
            Assert.AreEqual("  [=]  전선 기둥 Mk1  <size=18>" + Gm.Buildings.CostOf(BuildingKind.WirePoleMk1) + "</size>", lines[12]);
            Assert.AreEqual("  [[]  전선 기둥 Mk2  <size=18>" + Gm.Buildings.CostOf(BuildingKind.WirePoleMk2) + "</size>", lines[13]);
            Assert.AreEqual("  []]  전선 기둥 Mk3  <size=18>" + Gm.Buildings.CostOf(BuildingKind.WirePoleMk3) + "</size>", lines[14]);
            Assert.AreEqual(cost.wirePoleMk1Cost, Gm.Buildings.CostOf(BuildingKind.WirePoleMk1).Total);
            Assert.AreEqual(new ResourceCost(163, 54), Gm.Buildings.CostOf(BuildingKind.WirePoleMk1));
            Assert.Less(cost.wirePoleMk1Cost, cost.wirePoleMk2Cost, "Mk1 < Mk2");
            Assert.Less(cost.wirePoleMk2Cost, cost.wirePoleMk3Cost, "Mk2 < Mk3");
            StringAssert.EndsWith(Gm.Buildings.CostOf(BuildingKind.Extractor) + "</size>", lines[1]);
            StringAssert.EndsWith(Gm.Buildings.CostOf(BuildingKind.ExtractorTier2) + "</size>", lines[16]);
            StringAssert.Contains(warnTag + Gm.Buildings.CostOf(BuildingKind.ExtractorTier3) + "</color>", lines[17]);
            Assert.AreEqual(string.Empty, lines[18], "도구 줄과 안내 사이의 빈 줄");
            Assert.AreEqual(HudView.MenuSelectHint, lines[19], "도구를 안 든 상태의 안내");
            Assert.AreEqual(HudView.MenuFooter, lines[20], "마지막 줄: 우클릭 안내");
            AssertTheMenuTextFits("도구 17개 (선택 없음)");

            // 선택 표시: 전선 기둥 도구를 들면 그 줄에 '>' 가 붙는다
            foreach (var pair in new[] { (BuildTool.WirePoleMk1, 12), (BuildTool.WirePoleMk2, 13), (BuildTool.WirePoleMk3, 14), (BuildTool.Wire, 3), (BuildTool.Extractor, 1), (BuildTool.ExtractorTier2, 16), (BuildTool.ExtractorTier3, 17) })
            {
                build.SelectTool(pair.Item1);
                hud.RefreshNow();
                string[] selected = hud.MenuContent.Split('\n');
                Assert.IsTrue(selected[pair.Item2].StartsWith(">"), pair.Item1 + " 를 들면 " + pair.Item2 + "번째 줄에 선택 표시: '" + selected[pair.Item2] + "'");
                for (int i = 1; i <= HudLayout.BuildMenuToolCount; i++)
                {
                    if (i != pair.Item2) Assert.IsFalse(selected[i].StartsWith(">"), pair.Item1 + " 를 들었을 때 " + i + "번째 줄에는 선택 표시가 없다");
                }
            }

            // 살 수 있는 도구 비트 마스크가 17비트까지 간다: 기둥 Mk1 값만 있으면 Mk1 만 살 수 있고 Mk2 · Mk3 · 상위 추출기 비용은 경고색이다
            build.SelectTool(BuildTool.None);
            world.Drain();
            TestWorld.Fund(Gm.Wallet, Gm.Buildings.CostOf(BuildingKind.WirePoleMk1).Wood, Gm.Buildings.CostOf(BuildingKind.WirePoleMk1).Ore);
            hud.RefreshNow();
            lines = hud.MenuContent.Split('\n');
            StringAssert.DoesNotContain(warnTag, lines[12], "Mk1 은 살 수 있다");
            StringAssert.Contains(warnTag, lines[13], "Mk2 는 살 수 없다");
            StringAssert.Contains(warnTag, lines[14], "Mk3 는 살 수 없다");
            StringAssert.Contains(warnTag + Gm.Buildings.CostOf(BuildingKind.WirePoleMk3) + "</color>", lines[14], "경고색은 두 성분의 비용에만 쓴다");
            StringAssert.DoesNotContain(warnTag, lines[3], "전선 줄은 고정 비용이 없어 언제나 살 수 있다");
            StringAssert.Contains(warnTag + Gm.Buildings.CostOf(BuildingKind.ExtractorTier2) + "</color>", lines[16]);
            StringAssert.Contains(warnTag + Gm.Buildings.CostOf(BuildingKind.ExtractorTier3) + "</color>", lines[17]);
            world.Drain();
            TestWorld.Fund(Gm.Wallet, Gm.Buildings.CostOf(BuildingKind.ExtractorTier2).Wood, Gm.Buildings.CostOf(BuildingKind.ExtractorTier2).Ore);
            hud.RefreshNow();
            lines = hud.MenuContent.Split('\n');
            StringAssert.DoesNotContain(warnTag, lines[16], "2단 값으로 2단을 살 수 있다");
            StringAssert.Contains(warnTag, lines[17], "3단은 아직 살 수 없다");
            ResourceCost tierThreeDifference = Gm.Buildings.CostOf(BuildingKind.ExtractorTier3) - Gm.Buildings.CostOf(BuildingKind.ExtractorTier2);
            TestWorld.Fund(Gm.Wallet, tierThreeDifference.Wood, tierThreeDifference.Ore);
            hud.RefreshNow();
            lines = hud.MenuContent.Split('\n');
            StringAssert.DoesNotContain(warnTag, lines[17], "3단 값에 이르면 17번째 비용 경고도 사라진다");
            ResourceCost turretCost = Gm.Buildings.CostOf(BuildingKind.Turret);
            foreach (ResourceCost funds in new[] { new ResourceCost(turretCost.Wood - 1, turretCost.Ore + 1000), new ResourceCost(turretCost.Wood + 1000, turretCost.Ore - 1) })
            {
                world.SetFunds(funds.Wood, funds.Ore);
                hud.RefreshNow();
                Assert.Greater(Gm.Wallet.Amount, turretCost.Total, "합계는 충분한 구성이다");
                Assert.IsFalse(Gm.Wallet.CanAfford(turretCost));
                StringAssert.Contains(warnTag + turretCost + "</color>", hud.MenuContent.Split('\n')[2], "어느 성분이든 하나가 부족하면 경고색이다");
            }
            world.SetFunds(turretCost.Wood, turretCost.Ore);
            hud.RefreshNow();
            StringAssert.DoesNotContain(warnTag, hud.MenuContent.Split('\n')[2], "두 성분이 정확히 충분하면 경고가 사라진다");
            AssertTheMenuTextFits("나무/광석 두 가격");
            lines = hud.MenuContent.Split('\n');
            Metric.Log($"건설 메뉴 17줄: '{string.Join(" | ", lines)}' (선택 없음, 자원 {Gm.Wallet.Amount})");
        }

        [UnityTest]
        public IEnumerator TheStatusPanelValues_ComeFromTheConfig_NotFromCodeConstants()
        {
            // 2차 10단계 수정 라운드 11: 여백 · 간격 · 바탕 불투명도 · 가로 오차 여유는 GameConfig.hud 의 값이다 - 설정을 바꾸면 실제 화면이 따라 바뀐다.
            yield return Setup(tweak: c =>
            {
                c.hud.statusBackgroundAlpha = 0.5f;
                c.hud.statusPadding = 12f;
                c.hud.statusSidePadding = 40f;
                c.hud.statusGap = 20f;
                c.hud.statusRowHeight = 34f;
                c.hud.statusWidthSlack = 10f;
                c.hud.statusPanelWidth = 300f;     // 최소 가로를 낮춰 '글자 너비 + 여백 + 오차 여유' 식이 그대로 보이게 한다
            });
            hud.RefreshNow();
            RectTransform panel = hud.Status.Rect;
            Assert.AreEqual(0.5f, panel.GetComponent<UnityEngine.UI.Image>().color.a, 1e-6f, "바탕 불투명도는 설정 값");
            Assert.AreEqual(-24f, panel.anchoredPosition.x, 1e-4f, "웨이브 패널과 오른쪽 끝을 맞춘다");
            Assert.AreEqual(-(24f + 92f + 20f), panel.anchoredPosition.y, 1e-4f, "웨이브 패널 바로 아래 설정 간격(20)");
            Assert.AreEqual(2f * 12f + 3f * 34f, panel.sizeDelta.y, 1e-3f, "높이 = 위아래 여백 12 x 2 + 3줄 x 34");
            var row0 = (RectTransform)hud.Status.RowLabel(0).transform;
            var row2 = (RectTransform)hud.Status.RowLabel(2).transform;
            Assert.AreEqual(20f, row0.anchoredPosition.x, 1e-4f, "글자는 좌우 여백 합 40 의 절반 안쪽에서 시작");
            Assert.AreEqual(-12f, row0.anchoredPosition.y, 1e-4f, "위 여백 12");
            Assert.AreEqual(-(12f + 2f * 34f), row2.anchoredPosition.y, 1e-4f, "줄 높이 34");
            float widest = 0f;
            for (int i = 0; i < hud.Status.VisibleRowCount; i++) widest = Mathf.Max(widest, hud.Status.RowLabel(i).preferredWidth);
            Assert.AreEqual(Mathf.Ceil(widest + 40f + 10f), hud.Status.PanelWidth, 0.51f, "패널 가로 = 가장 긴 줄 + 좌우 여백 40 + 오차 여유 10");
            Assert.AreEqual(hud.Status.PanelWidth - 40f, row0.sizeDelta.x, 1e-3f, "글자 상자 가로 = 패널 가로 - 좌우 여백 합");
            Metric.Log($"HUD 상태 패널 배치 값(설정 연동): 바탕 불투명도 {panel.GetComponent<UnityEngine.UI.Image>().color.a}, 웨이브 아래 간격 20 -> y {panel.anchoredPosition.y}, 위아래 여백 12 + 줄 높이 34 -> 높이 {panel.sizeDelta.y}, 좌우 여백 합 40 -> 글자 x {row0.anchoredPosition.x}, 가장 긴 줄 {widest:F1} + 40 + 10 -> 패널 가로 {hud.Status.PanelWidth}");
        }
    }
}
