using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 실제로 화면에 놓인 HUD 패널의 배치 (2차 10단계): 해상도 1280x720 · 1920x1080 · 2560x1440 · 4:3 1024x768 · 21:9 2560x1080/3440x1440 의 렌더 텍스처를 카메라에 걸고 HUD 캔버스를 붙여
    /// (1) 캔버스 크기가 CanvasScaler 계산(<see cref="HudLayout.CanvasSize"/>)과 같은지, (2) 가장 많은 것이 한꺼번에 떠 있을 때(상태 패널 최대 줄 · 조준 패널 · 건설 메뉴 · 안내 · 알림)
    /// 모든 패널 사각형이 화면 안에 있고 서로 겹치지 않는지, (3) 순수 계산의 사각형과 같은지, (4) 글자가 패널 안에 들어가는지,
    /// (5) 우주선을 조종하는 동안(3차 2단계) 우주선 계기 패널이 켜지고 십자선 · 조준 정보 · 건설 메뉴가 숨는 상태에서 같은 검사를 하고 계기 패널이 숨은 패널의 자리와도 겹치지 않는지 본다.
    /// 순수 계산 쪽은 EditMode <c>HudLayoutTests</c>.
    /// </summary>
    public class HudLayoutPlayTests
    {
        static readonly Vector2Int[] Resolutions =
        {
            new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440), new Vector2Int(1024, 768),
            new Vector2Int(2560, 1080), new Vector2Int(3440, 1440),
        };

        TestWorld world;
        HudView hud;
        Camera cam;
        RenderTexture rt;

        GameManager Gm => world.Gm;

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            GameInput.ResetToDevice();
            if (cam != null) cam.targetTexture = null;
            if (rt != null)
            {
                rt.Release();
                Object.Destroy(rt);
                rt = null;
            }
            HudShipTestUtil.DestroyShip(world);
            world?.Dispose();
        }

        /// <summary>실제 플레이어 + 카메라 + HUD. 십자선이 정면 6m 앞의 포탑을 가리키게 하고 건설 메뉴를 연다.</summary>
        IEnumerator Setup(Action<GameConfig> tweak = null)
        {
            world = TestWorld.Create(tweak, withPlayer: true, asteroids: true);
            world.Planet.RotationSpeedDeg = 0f;
            GameInput.Source = new FakeInput();
            cam = world.CreateCamera();
            var go = new GameObject("HUD (Test)");
            world.Track(go);
            hud = go.AddComponent<HudView>();
            yield return null;
            yield return null;
        }

        /// <summary>RectTransform 이 캔버스에서 차지하는 영역 (캔버스 좌표, 원점 왼쪽 위, y 아래로)</summary>
        static Rect CanvasRect(RectTransform rect, RectTransform canvas)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            Rect cr = canvas.rect;
            foreach (Vector3 c in corners)
            {
                Vector3 local = canvas.InverseTransformPoint(c);
                float x = local.x - cr.xMin;
                float y = cr.yMax - local.y;
                minX = Mathf.Min(minX, x);
                maxX = Mathf.Max(maxX, x);
                minY = Mathf.Min(minY, y);
                maxY = Mathf.Max(maxY, y);
            }
            return Rect.MinMaxRect(minX, minY, maxX, maxY);
        }

        RectTransform Panel(string name)
        {
            Transform t = hud.Canvas.transform.Find(name);
            Assert.IsNotNull(t, "HUD 패널이 있다: " + name);
            return (RectTransform)t;
        }

        static void AssertSameRect(Rect expected, Rect actual, string label)
        {
            Assert.AreEqual(expected.xMin, actual.xMin, 0.6f, label + " 왼쪽");
            Assert.AreEqual(expected.yMin, actual.yMin, 0.6f, label + " 위");
            Assert.AreEqual(expected.width, actual.width, 0.6f, label + " 가로");
            Assert.AreEqual(expected.height, actual.height, 0.6f, label + " 세로");
        }

        /// <summary>
        /// 상태 패널이 가장 높고 넓어지는 상태 (조종 중에도 상태 패널은 떠 있다): 보호막 가동 1 (체력 35%) + 재가동 (목록 N줄 + 외 2기) + 무전력 1 -> 상태 패널 최대 줄(고정 3 + 요약 + 목록 N + 외 k기),
        /// 탐지 운석 12개(줄의 숫자가 두 자리), 낙하 구역 반경이 다섯 자리 직전 값.
        /// </summary>
        void MakeTheStatusPanelAsTallAsPossible(int listLines)
        {
            GameManager gm = Gm;
            int restartingCount = listLines + 2;
            Extractor plantA = world.SpawnExtractor(TestWorld.Dir(20f, 70f), 2, 1), plantB = world.SpawnExtractor(TestWorld.Dir(200f, 70f), 2, 1);
            var shields = new List<ShieldGenerator>();
            for (int i = 0; i < restartingCount + 1; i++)
            {
                ShieldGenerator s = world.SpawnShield(TestWorld.Dir(i * 20f, 55f));
                gm.Power.Connect(i < 4 ? plantA : plantB, s);
                shields.Add(s);
            }
            world.SpawnShield(TestWorld.Dir(300f, 55f));   // 전력 없음
            shields[0].SetHealth(140f);
            for (int i = 1; i <= restartingCount; i++)
            {
                shields[i].SetHealth(0f);
                shields[i].Tick(30f * i);
            }
            // 탐지 운석 몇 개 (줄의 숫자가 두 자리가 되게)
            for (int i = 0; i < 12; i++) world.SpawnMeteor(MeteorSize.Small, world.Planet.Center + world.Offset(Vector3.up, 20f + i * 25f, Vector3.right) * (world.Planet.Radius + 300f));
            gm.SetPlayTime(1850.0);   // 낙하 구역 반경이 다섯 자리 직전 값이 되게 (6,xxx m)
        }

        [UnityTest]
        public IEnumerator AtTheSixResolutions_EveryPanelIsInsideTheScreen_AndNoTwoPanelsOverlap_EvenWithTheMostContentShown()
        {
            yield return MostContentAtTheSixResolutions(new HudConfig().shieldListMaxLines);
        }

        [UnityTest]
        public IEnumerator AtTheSixResolutions_EveryPanelIsInsideTheScreen_AndNoTwoPanelsOverlap_EvenWithTheLongestAllowedShieldList()
        {
            // 2차 10단계 수정 라운드 11: 보호막 목록 줄 수의 허용 한계(5)에서도 같다 (기본 4줄에서만 보면 에셋에서 줄 수를 늘렸을 때 겹침을 못 잡는다)
            yield return MostContentAtTheSixResolutions(HudConfig.ShieldListLimit);
        }

        IEnumerator MostContentAtTheSixResolutions(int listLines)
        {
            yield return Setup(c => c.hud.shieldListMaxLines = listLines);
            GameManager gm = Gm;
            HudConfig cfg = gm.Config.hud;
            Assert.AreEqual(listLines, cfg.ShieldListLines, "구성: 목록 줄 수");

            // ── 가장 많은 것이 떠 있는 상태 만들기 ──
            MakeTheStatusPanelAsTallAsPossible(listLines);

            // 십자선이 정면의 포탑을 가리키게 (조준 패널 = 큰 패널)
            PlayerController player = gm.Player;
            Vector3 playerDir = (player.transform.position - world.Planet.Center).normalized;
            Turret turret = world.SpawnTurret(world.Offset(playerDir, 6f, player.transform.forward));
            var interactor = player.GetComponent<PlayerInteractor>();
            var build = player.GetComponent<BuildController>();
            build.OpenMenu();
            yield return null;
            yield return null;
            Assert.AreSame(turret, interactor.AimedBuilding, "구성: 정면 6m 앞의 포탑을 바라본다");

            var report = new StringBuilder();
            foreach (Vector2Int res in Resolutions)
            {
                rt = new RenderTexture(res.x, res.y, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                rt.Create();
                cam.targetTexture = rt;
                hud.AttachToCamera(cam);
                gm.SetPlayTime(1850.0);
                gm.Toast("알림 줄 자리 확인");   // 알림은 몇 초만 보이므로 해상도마다 다시 띄운다
                yield return null;
                yield return null;
                yield return null;
                gm.Toast("알림 줄 자리 확인");
                hud.RefreshNow();

                RectTransform canvasRt = (RectTransform)hud.Canvas.transform;
                Vector2 canvas = canvasRt.rect.size;
                Vector2 expectedCanvas = HudLayout.CanvasSize(res.x, res.y);
                Assert.AreEqual(expectedCanvas.x, canvas.x, 0.6f, res + " 캔버스 가로 (CanvasScaler)");
                Assert.AreEqual(expectedCanvas.y, canvas.y, 0.6f, res + " 캔버스 세로 (CanvasScaler)");

                // 켜져 있어야 할 패널이 전부 켜져 있다
                string[] names = { "TopLeft", "TopCenter", "TopRight", "Status", "BottomLeft", "Crosshair", "Target", "Prompt", "Toast", "BuildMenu", "Vitals", "Hotbar", "Compass" };
                var rects = new List<NamedRect>();
                foreach (string name in names)
                {
                    RectTransform p = Panel(name);
                    Assert.IsTrue(p.gameObject.activeInHierarchy, res + " " + name + " 켜짐");
                    rects.Add(new NamedRect(name, CanvasRect(p, canvasRt)));
                }
                Assert.IsFalse(hud.ShipPanelShown, res + " 조종 중이 아니면 우주선 계기 패널은 꺼져 있다 (조종 중일 때의 배치는 아래 WhilePiloting 시험)");
                Assert.IsFalse(Panel("ShipPanel").gameObject.activeInHierarchy, res + " ShipPanel 꺼짐");
                Assert.AreEqual(HudLayout.StatusMaxRows(cfg), hud.Status.VisibleRowCount, "상태 패널은 최대 줄(고정 3 + 요약 + 목록 " + listLines + " + 외 k기)");
                StringAssert.Contains("외 2기", hud.Status.ShieldContent);

                // 순수 계산과 같은 사각형 (고정 크기 패널은 그대로, 조준 패널은 큰 것). 상태 패널은 가로가 글자에 맞춰지므로 실제 가로로 계산한 사각형과 비교한다
                List<NamedRect> expected = HudLayout.Panels(expectedCanvas, cfg);
                foreach (NamedRect e in expected)
                {
                    foreach (NamedRect a in rects)
                    {
                        if (a.Name == e.Name && a.Name != "Status") AssertSameRect(e.Rect, a.Rect, res + " " + e.Name);
                    }
                }
                float statusWidth = hud.Status.PanelWidth;
                Assert.GreaterOrEqual(statusWidth, cfg.statusPanelWidth, res + " 상태 패널 가로는 최소 이상");
                Assert.LessOrEqual(statusWidth, cfg.statusPanelMaxWidth, res + " 상태 패널 가로는 최대 이하");
                Assert.Greater(statusWidth, cfg.statusPanelWidth, res + " 보호막 요약이 가장 길 때는 최소 가로보다 넓어진다");
                AssertSameRect(HudLayout.Status(cfg, hud.Status.VisibleRowCount, statusWidth).ToRect(expectedCanvas), rects[3].Rect, res + " Status");
                Assert.IsTrue(rects[3].Rect.width <= cfg.statusPanelMaxWidth + 0.6f);

                // 화면 안 + 서로 겹치지 않음
                foreach (NamedRect p in rects) Assert.IsTrue(HudLayout.Inside(p.Rect, canvas), res + " " + p.Name + " " + p.Rect + " 이(가) 캔버스 " + canvas + " 밖");
                for (int i = 0; i < rects.Count; i++)
                {
                    for (int j = i + 1; j < rects.Count; j++)
                    {
                        Assert.IsFalse(HudLayout.Overlaps(rects[i].Rect, rects[j].Rect), res + " " + rects[i].Name + " " + rects[i].Rect + " 와(과) " + rects[j].Name + " " + rects[j].Rect + " 가 겹친다");
                    }
                }

                // 상태 패널 글자가 패널 안에 들어간다 (가로 여백 16 + 16)
                float widest = 0f;
                var rowWidths = new StringBuilder();
                for (int i = 0; i < hud.Status.VisibleRowCount; i++)
                {
                    rowWidths.Append(hud.Status.RowLabel(i).preferredWidth.ToString("F1")).Append(i < hud.Status.VisibleRowCount - 1 ? "/" : "");
                    widest = Mathf.Max(widest, hud.Status.RowLabel(i).preferredWidth);
                }
                Metric.Log($"HUD 상태 패널 줄 글자 너비({res.x}x{res.y}, 글자 크기 {cfg.statusFontSize}): {rowWidths} (패널 가로 {hud.Status.PanelWidth}: 최소 {cfg.statusPanelWidth} ~ 최대 {cfg.statusPanelMaxWidth}, 좌우 여백 16+16)");
                for (int i = 0; i < hud.Status.VisibleRowCount; i++)
                {
                    Text label = hud.Status.RowLabel(i);
                    Assert.LessOrEqual(label.preferredWidth + cfg.statusSidePadding, hud.Status.PanelWidth, res + " 상태 패널 줄 " + i + " '" + label.text + "' 의 글자 너비가 패널 가로 안에 들어간다");
                    Assert.LessOrEqual(label.preferredHeight, cfg.statusRowHeight, res + " 상태 패널 줄 " + i + " 글자 높이");
                }

                // 조준 패널과 건설 메뉴의 글자도 패널 안 (이전 단계의 점검이 새 배치에서도 유지)
                var targetText = Panel("Target").Find("TargetText").GetComponent<Text>();
                Assert.LessOrEqual(16f + targetText.preferredWidth, Panel("Target").rect.width, res + " 조준 패널 글자 가로");
                Assert.LessOrEqual(10f + targetText.preferredHeight, Panel("Target").rect.height, res + " 조준 패널 글자 세로 (3차 3단계: 포탑은 전선 줄까지 6줄)");
                var menuText = Panel("BuildMenu").Find("MenuText").GetComponent<Text>();
                Assert.LessOrEqual(18f + menuText.preferredWidth, Panel("BuildMenu").rect.width, res + " 건설 메뉴 글자 가로");
                Assert.LessOrEqual(14f + menuText.preferredHeight, Panel("BuildMenu").rect.height, res + " 건설 메뉴 글자 세로 (5차 2단계: 도구 17개 = 21줄)");

                report.Append(res.x).Append('x').Append(res.y).Append(": 캔버스 ").Append(canvas.x.ToString("F1")).Append('x').Append(canvas.y.ToString("F1"))
                      .Append(", 패널 ").Append(rects.Count).Append("개 화면 안·겹침 0, 상태 패널 ").Append(rects[3].Rect.width.ToString("F0")).Append('x').Append(rects[3].Rect.height.ToString("F0"))
                      .Append(" 가장 긴 줄 ").Append(widest.ToString("F1")).Append(" / 패널 가로 ").Append(hud.Status.PanelWidth.ToString("F0")).Append("(최대 ").Append(cfg.statusPanelMaxWidth.ToString("F0")).Append("); ");
                if (res.x > res.y * 16f / 9f) SaveShot("S4_HUD_ground_" + res.x + "x" + res.y + "_shield" + listLines);
                cam.targetTexture = null;
                rt.Release();
                Object.Destroy(rt);
                rt = null;
            }
            Metric.Log("HUD 배치(실제 화면, 최대 상태, 보호막 목록 " + listLines + "줄): " + report);
        }

        [UnityTest]
        public IEnumerator ExpandedShieldSummaryKeepsMarkersVisibleOutsideThePanelWithAnAccurateLeaderAtBothUltraWideResolutions()
        {
            yield return Setup(c =>
            {
                c.hud.shieldListMaxLines = HudConfig.ShieldListLimit;
                c.GetMeteor(MeteorSize.Small).fallSpeed = 0f;
            });
            MakeTheStatusPanelAsTallAsPossible(HudConfig.ShieldListLimit);
            Gm.Player.GetComponent<PlayerCameraRig>().enabled = false;
            Vector3 up = (Gm.Player.transform.position - world.Planet.Center).normalized;
            cam.transform.SetPositionAndRotation(world.Planet.Center + up * (world.Planet.Radius + 2f), Quaternion.LookRotation(up, Vector3.forward));
            foreach (Vector2Int res in new[] { new Vector2Int(2560, 1080), new Vector2Int(3440, 1440) })
            {
                rt = new RenderTexture(res.x, res.y, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                rt.Create();
                cam.targetTexture = rt;
                hud.AttachToCamera(cam);
                yield return null;
                yield return null;
                hud.RefreshNow();
                Canvas.ForceUpdateCanvases();
                RectTransform canvasRoot = (RectTransform)hud.Canvas.transform;
                Vector2 canvas = canvasRoot.rect.size;
                Rect statusBounds = CanvasRect(hud.Status.Rect, canvasRoot);
                Assert.Greater(statusBounds.width, Gm.Config.hud.statusPanelWidth, "긴 보호막 요약 때문에 패널이 넓어져 있다");
                Vector2 intended = new Vector2(statusBounds.center.x / canvas.x, 1f - statusBounds.center.y / canvas.y);
                Meteor meteor = world.SpawnMeteor(MeteorSize.Small, cam.ViewportToWorldPoint(new Vector3(intended.x, intended.y, 200f)));
                Gm.Detection.Refresh();
                yield return null;
                yield return null;
                hud.RefreshNow();
                hud.RefreshMarkersNow();
                int index = -1;
                for (int i = 0; i < hud.DetectionMarkerCount; i++) if (hud.DetectionMarkerMeteor(i) == meteor) index = i;
                Assert.GreaterOrEqual(index, 0, "패널 뒤 운석도 탐지 마커를 유지한다");
                Assert.IsTrue(hud.DetectionMarkerShown(index));
                Assert.IsTrue(hud.DetectionMarkerLeaderShown(index), "이동한 마커는 원래 투영점에 연결된다");
                Vector3 projected = cam.WorldToViewportPoint(meteor.TargetPosition);
                Assert.IsTrue(statusBounds.Contains(new Vector2(projected.x * canvas.x, (1f - projected.y) * canvas.y)), "원래 투영점은 넓어진 보호막 패널 안");
                Rect markerBounds = hud.DetectionMarkerBounds(index);
                Assert.IsTrue(HudLayout.Inside(markerBounds, canvas), "마름모와 라벨 전체가 화면 안");
                foreach (string name in new[] { "TopLeft", "TopCenter", "TopRight", "Status", "BottomLeft", "Crosshair" })
                    Assert.IsFalse(HudLayout.Overlaps(markerBounds, CanvasRect(Panel(name), canvasRoot)), name + "이 마커 라벨을 가리지 않는다");
                // 저장된 투영값 대신 실제 연결선 RectTransform 끝을 읽어 연결 방향과 길이까지 확인한다.
                Vector2 end = hud.DetectionMarkerLeaderEndViewport(index);
                Assert.AreEqual(projected.x, end.x, 0.0001f);
                Assert.AreEqual(projected.y, end.y, 0.0001f);
                Assert.AreEqual(projected.x, hud.DetectionMarkerProjectedViewport(index).x, 0.0001f);
                Assert.AreEqual(projected.y, hud.DetectionMarkerProjectedViewport(index).y, 0.0001f);
                SaveShot("S4_HUD_marker_" + res.x + "x" + res.y);
                Metric.Log($"HUD 마커 회피 {res.x}x{res.y}: 상태 패널 {statusBounds}, 원투영 {projected}, 표시 {hud.DetectionMarkerViewport(index)}, 연결선 끝 {end}, 마커 전체 {markerBounds}: 패널 겹침 0");
                Object.Destroy(meteor.gameObject);
                cam.targetTexture = null;
                rt.Release();
                Object.Destroy(rt);
                rt = null;
            }
        }

        void SaveShot(string name)
        {
            string directory = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
            if (string.IsNullOrEmpty(directory)) directory = Path.Combine("TestResults", "screenshots");
            Directory.CreateDirectory(directory);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = rt;
            var texture = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false, false);
            texture.ReadPixels(new Rect(0f, 0f, rt.width, rt.height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            string path = Path.Combine(directory, name + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.Destroy(texture);
            Metric.Log("HUD 스크린샷: " + Path.GetFullPath(path));
        }

        [UnityTest]
        public IEnumerator WhilePiloting_TheShipPanelIsShown_TheAimPanelsHide_AndEverythingFitsAtTheSixResolutions()
        {
            yield return Setup(c => c.hud.shieldListMaxLines = HudConfig.ShieldListLimit);
            GameManager gm = Gm;
            HudConfig cfg = gm.Config.hud;
            MakeTheStatusPanelAsTallAsPossible(cfg.ShieldListLines);   // 상태 패널은 조종 중에도 떠 있다 - 가장 높은 상태에서 계기 패널과 만나지 않는지 본다

            // 건조소에서 우주선을 건조하고 탑승 소켓 옆에서 탑승한다 (조종 중)
            Spaceship ship = HudShipTestUtil.BuildAndBoard(world, out LaunchPad pad);
            Assert.IsNotNull(pad, "구성: 건조소");
            Assert.IsTrue(gm.Ships.IsPiloting, "구성: 조종 중");
            var build = gm.Player.GetComponent<BuildController>();
            build.OpenMenu();   // 탑승하면 열려 있던 메뉴가 닫히므로 다시 연다: HUD 는 메뉴 상태가 열려 있어도 조종 중에는 가려야 한다
            yield return null;
            yield return null;
            Assert.IsTrue(gm.Ships.IsPiloting, "구성: 두 프레임이 지나도 조종 중");
            Assert.IsTrue(build.MenuOpen, "구성: 건설 메뉴 상태는 열림");

            var report = new StringBuilder();
            foreach (Vector2Int res in Resolutions)
            {
                rt = new RenderTexture(res.x, res.y, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                rt.Create();
                cam.targetTexture = rt;
                hud.AttachToCamera(cam);
                gm.Toast("알림 줄 자리 확인");   // 알림은 몇 초만 보이므로 해상도마다 다시 띄운다
                yield return null;
                yield return null;
                yield return null;
                gm.Toast("알림 줄 자리 확인");
                hud.RefreshNow();

                RectTransform canvasRt = (RectTransform)hud.Canvas.transform;
                Vector2 canvas = canvasRt.rect.size;
                Vector2 expectedCanvas = HudLayout.CanvasSize(res.x, res.y);
                Assert.AreEqual(expectedCanvas.x, canvas.x, 0.6f, res + " 캔버스 가로");
                Assert.AreEqual(expectedCanvas.y, canvas.y, 0.6f, res + " 캔버스 세로");

                Assert.IsTrue(gm.Ships.IsPiloting, res + " 조종 중");
                Assert.IsTrue(hud.ShipPanelShown, res + " 조종 중에는 계기 패널이 켜진다");
                foreach (string hidden in new[] { "Crosshair", "Target", "BuildMenu" })
                {
                    Assert.IsFalse(Panel(hidden).gameObject.activeInHierarchy, res + " 조종 중에는 " + hidden + " 가 숨는다");
                }
                Assert.AreEqual(string.Empty, hud.PromptContent, res + " 조종 중에는 안내 줄이 비어 있다");

                var rects = new List<NamedRect>();
                foreach (string name in new[] { "TopLeft", "TopCenter", "TopRight", "Status", "BottomLeft", "Prompt", "Toast", "Vitals", "ShipPanel", "Hotbar", "Compass" })
                {
                    RectTransform p = Panel(name);
                    Assert.IsTrue(p.gameObject.activeInHierarchy, res + " " + name + " 켜짐");
                    rects.Add(new NamedRect(name, CanvasRect(p, canvasRt)));
                }
                foreach (NamedRect p in rects) Assert.IsTrue(HudLayout.Inside(p.Rect, canvas), res + " " + p.Name + " " + p.Rect + " 이(가) 캔버스 " + canvas + " 밖");
                for (int i = 0; i < rects.Count; i++)
                {
                    for (int j = i + 1; j < rects.Count; j++)
                    {
                        Assert.IsFalse(HudLayout.Overlaps(rects[i].Rect, rects[j].Rect), res + " " + rects[i].Name + " " + rects[i].Rect + " 와(과) " + rects[j].Name + " " + rects[j].Rect + " 가 겹친다");
                    }
                }

                // 계기 패널: 실제 줄 수 · 가로로 계산한 순수 사각형과 같다 (착륙해 있어 하차 줄까지 5줄)
                HudShipPanel panel = hud.ShipPanel;
                Rect shipRect = CanvasRect(Panel("ShipPanel"), canvasRt);
                Assert.AreEqual(HudLayout.ShipPanelRows, panel.VisibleRowCount, res + " 착륙해 있으면 하차 줄까지");
                Assert.GreaterOrEqual(panel.PanelWidth, HudLayout.ShipPanelWidth, res + " 계기 패널 가로는 최소 이상");
                Assert.LessOrEqual(panel.PanelWidth, HudLayout.ShipPanelMaxWidth, res + " 계기 패널 가로는 최대 이하");
                AssertSameRect(HudLayout.ShipPanel(cfg, panel.VisibleRowCount, panel.PanelWidth).ToRect(expectedCanvas), shipRect, res + " ShipPanel");
                AssertSameRect(HudLayout.Status(cfg, hud.Status.VisibleRowCount, hud.Status.PanelWidth).ToRect(expectedCanvas), rects[3].Rect, res + " Status");

                // 숨어 있는 패널(십자선 · 조준 정보 · 건설 메뉴)의 자리와도 겹치지 않는 자리다 (순수 계산의 가장 큰 상태)
                foreach (NamedRect p in HudLayout.Panels(expectedCanvas, cfg))
                {
                    if (p.Name == "ShipPanel") continue;
                    Assert.IsFalse(HudLayout.Overlaps(shipRect, p.Rect), res + " 계기 패널 " + shipRect + " 이(가) " + p.Name + " 의 자리 " + p.Rect + " 와 겹친다");
                }

                // 글자가 패널 안에 들어간다 (가로 여백 16 + 16)
                for (int i = 0; i < panel.VisibleRowCount; i++)
                {
                    Text label = panel.RowLabel(i);
                    Assert.LessOrEqual(label.preferredWidth + cfg.statusSidePadding, panel.PanelWidth, res + " 계기 패널 줄 " + i + " '" + label.text + "' 의 글자 너비가 패널 가로 안에 들어간다");
                    Assert.LessOrEqual(label.preferredHeight, cfg.statusRowHeight, res + " 계기 패널 줄 " + i + " 글자 높이");
                }

                // 상태 패널의 현재 천체 줄은 우주선에서 가장 가까운 천체다
                Assert.AreEqual("현재 천체  " + ship.NearestBody.DisplayName, hud.Status.LocationContent, res + " 조종 중 현재 천체 줄");

                report.Append(res.x).Append('x').Append(res.y).Append(": 캔버스 ").Append(canvas.x.ToString("F1")).Append('x').Append(canvas.y.ToString("F1"))
                      .Append(", 계기 패널 ").Append(shipRect.width.ToString("F0")).Append('x').Append(shipRect.height.ToString("F0")).Append(" (x ").Append(shipRect.xMin.ToString("F0")).Append('~').Append(shipRect.xMax.ToString("F0"))
                      .Append(" y ").Append(shipRect.yMin.ToString("F0")).Append('~').Append(shipRect.yMax.ToString("F0")).Append(") 화면 안·겹침 0; ");
                if (res.x > res.y * 16f / 9f) SaveShot("S4_HUD_ship_" + res.x + "x" + res.y);
                cam.targetTexture = null;
                rt.Release();
                Object.Destroy(rt);
                rt = null;
            }

            // 착륙해 있으니 하차하면 계기 패널이 꺼지고 십자선 · 건설 메뉴가 돌아온다
            Assert.IsTrue(gm.Ships.Disembark(), "착륙한 우주선에서 하차");
            yield return null;
            hud.RefreshNow();
            Assert.IsFalse(hud.ShipPanelShown, "내리면 계기 패널이 꺼진다");
            Assert.IsTrue(Panel("Crosshair").gameObject.activeInHierarchy, "십자선이 돌아온다");
            Assert.IsTrue(Panel("BuildMenu").gameObject.activeInHierarchy, "열려 있던 건설 메뉴가 돌아온다");
            Metric.Log("HUD 배치(우주선 조종 중, 실제 화면): " + report + "내리면 계기 패널이 꺼지고 십자선 · 건설 메뉴가 돌아옴");
        }
    }
}
