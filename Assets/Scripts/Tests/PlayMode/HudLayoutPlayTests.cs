using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 실제로 화면에 놓인 HUD 패널의 배치 (2차 10단계): 해상도 1280x720 · 1920x1080 · 2560x1440 · 4:3 1024x768 의 렌더 텍스처를 카메라에 걸고 HUD 캔버스를 붙여
    /// (1) 캔버스 크기가 CanvasScaler 계산(<see cref="HudLayout.CanvasSize"/>)과 같은지, (2) 가장 많은 것이 한꺼번에 떠 있을 때(상태 패널 최대 줄 · 조준 패널 · 건설 메뉴 · 안내 · 알림)
    /// 모든 패널 사각형이 화면 안에 있고 서로 겹치지 않는지, (3) 순수 계산의 사각형과 같은지, (4) 글자가 패널 안에 들어가는지, (5) 목적지 선택 화면(모달)이 열렸을 때 같은 검사를 보고 숨는 패널이 숨는지 본다.
    /// 순수 계산 쪽은 EditMode <c>HudLayoutTests</c>.
    /// </summary>
    public class HudLayoutPlayTests
    {
        static readonly Vector2Int[] Resolutions =
        {
            new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440), new Vector2Int(1024, 768),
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

        [UnityTest]
        public IEnumerator AtTheFourResolutions_EveryPanelIsInsideTheScreen_AndNoTwoPanelsOverlap_EvenWithTheMostContentShown()
        {
            yield return MostContentAtTheFourResolutions(new HudConfig().shieldListMaxLines);
        }

        [UnityTest]
        public IEnumerator AtTheFourResolutions_EveryPanelIsInsideTheScreen_AndNoTwoPanelsOverlap_EvenWithTheLongestAllowedShieldList()
        {
            // 2차 10단계 수정 라운드 11: 보호막 목록 줄 수의 허용 한계(5)에서도 같다 (기본 4줄에서만 보면 에셋에서 줄 수를 늘렸을 때 겹침을 못 잡는다)
            yield return MostContentAtTheFourResolutions(HudConfig.ShieldListLimit);
        }

        IEnumerator MostContentAtTheFourResolutions(int listLines)
        {
            yield return Setup(c => c.hud.shieldListMaxLines = listLines);
            GameManager gm = Gm;
            HudConfig cfg = gm.Config.hud;
            Assert.AreEqual(listLines, cfg.ShieldListLines, "구성: 목록 줄 수");

            // ── 가장 많은 것이 떠 있는 상태 만들기 ──
            // 보호막: 가동 1 (체력 35%) + 재가동 (목록 N줄 + 외 2기) + 무전력 1 -> 상태 패널 최대 줄(고정 3 + 요약 + 목록 N + 외 k기)
            int restartingCount = listLines + 2;
            Extractor plantA = world.SpawnExtractor(TestWorld.Dir(20f, 70f), 5), plantB = world.SpawnExtractor(TestWorld.Dir(200f, 70f), 5);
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
                string[] names = { "TopLeft", "TopCenter", "TopRight", "Status", "BottomLeft", "Crosshair", "Target", "Prompt", "Toast", "BuildMenu" };
                var rects = new List<NamedRect>();
                foreach (string name in names)
                {
                    RectTransform p = Panel(name);
                    Assert.IsTrue(p.gameObject.activeInHierarchy, res + " " + name + " 켜짐");
                    rects.Add(new NamedRect(name, CanvasRect(p, canvasRt)));
                }
                Assert.AreEqual(HudLayout.StatusMaxRows(cfg), hud.Status.VisibleRowCount, "상태 패널은 최대 줄(고정 3 + 요약 + 목록 " + listLines + " + 외 k기)");
                StringAssert.Contains("외 2기", hud.Status.ShieldContent);

                // 순수 계산과 같은 사각형 (고정 크기 패널은 그대로, 조준 패널은 큰 것). 상태 패널은 가로가 글자에 맞춰지므로 실제 가로로 계산한 사각형과 비교한다
                List<NamedRect> expected = HudLayout.Panels(expectedCanvas, cfg, false, Vector2.zero);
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
                Assert.LessOrEqual(10f + targetText.preferredHeight, Panel("Target").rect.height, res + " 조준 패널 글자 세로");

                report.Append(res.x).Append('x').Append(res.y).Append(": 캔버스 ").Append(canvas.x.ToString("F1")).Append('x').Append(canvas.y.ToString("F1"))
                      .Append(", 패널 ").Append(rects.Count).Append("개 화면 안·겹침 0, 상태 패널 ").Append(rects[3].Rect.width.ToString("F0")).Append('x').Append(rects[3].Rect.height.ToString("F0"))
                      .Append(" 가장 긴 줄 ").Append(widest.ToString("F1")).Append(" / 패널 가로 ").Append(hud.Status.PanelWidth.ToString("F0")).Append("(최대 ").Append(cfg.statusPanelMaxWidth.ToString("F0")).Append("); ");
                cam.targetTexture = null;
                rt.Release();
                Object.Destroy(rt);
                rt = null;
            }
            Metric.Log("HUD 배치(실제 화면, 최대 상태, 보호막 목록 " + listLines + "줄): " + report);
        }

        [UnityTest]
        public IEnumerator WhenTheRocketPanelIsOpen_TheOtherPanelsHide_AndItFitsAtTheFourResolutions()
        {
            yield return Setup();
            GameManager gm = Gm;
            HudConfig cfg = gm.Config.hud;
            gm.Wallet.Add(500);
            Extractor plant = world.SpawnExtractor(TestWorld.Dir(20f, 70f), 5);
            ShieldGenerator shield = world.SpawnShield(TestWorld.Dir(0f, 55f));
            gm.Power.Connect(plant, shield);
            shield.SetHealth(0f);
            LaunchPad pad = world.SpawnLaunchPad(TestWorld.Dir(100f, 60f));
            PlayerController player = gm.Player;
            var build = player.GetComponent<BuildController>();
            build.OpenMenu();
            yield return null;
            Assert.IsTrue(gm.Rockets.OpenPanel(pad, player), "목적지 선택 패널 열기 (건설 메뉴는 닫힌다)");
            Assert.IsFalse(build.MenuOpen, "패널이 열리면 열려 있던 건설 메뉴는 닫힌다");

            var report = new StringBuilder();
            foreach (Vector2Int res in Resolutions)
            {
                rt = new RenderTexture(res.x, res.y, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                rt.Create();
                cam.targetTexture = rt;
                hud.AttachToCamera(cam);
                gm.Toast("알림 줄 자리 확인");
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

                Assert.IsTrue(hud.RocketPanelShown, "모달이 열려 있다");
                foreach (string hidden in new[] { "Status", "Crosshair", "Target", "BuildMenu" })
                {
                    Assert.IsFalse(Panel(hidden).gameObject.activeInHierarchy, res + " 모달이 열려 있는 동안 " + hidden + " 는 숨는다");
                }
                var rects = new List<NamedRect>();
                foreach (string name in new[] { "TopLeft", "TopCenter", "TopRight", "BottomLeft", "Prompt", "Toast", "RocketPanel" })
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
                // 실제 모달 크기로 계산한 순수 사각형과 같다
                RectTransform rocket = Panel("RocketPanel");
                Rect expectedRocket = HudLayout.Rocket(Gm.Config.hud, rocket.rect.size).ToRect(expectedCanvas);
                AssertSameRect(expectedRocket, rects[rects.Count - 1].Rect, res + " RocketPanel");
                // 글자가 모달 안에 들어간다
                foreach (Text t in rocket.GetComponentsInChildren<Text>())
                {
                    if (!t.gameObject.activeInHierarchy || string.IsNullOrEmpty(t.text)) continue;
                    Rect tr = CanvasRect((RectTransform)t.transform, canvasRt);
                    Rect panelRect = rects[rects.Count - 1].Rect;
                    float textLeft, textRight;
                    if (t.alignment == TextAnchor.UpperCenter) { textLeft = tr.center.x - t.preferredWidth / 2f; textRight = tr.center.x + t.preferredWidth / 2f; }
                    else { textLeft = tr.xMin; textRight = tr.xMin + t.preferredWidth; }
                    Assert.GreaterOrEqual(textLeft, panelRect.xMin - 0.6f, res + " " + t.name + " '" + t.text + "' 왼쪽이 패널 안");
                    Assert.LessOrEqual(textRight, panelRect.xMax + 0.6f, res + " " + t.name + " '" + t.text + "' 오른쪽이 패널 안");
                    Assert.LessOrEqual(tr.yMax, panelRect.yMax + 0.6f, res + " " + t.name + " 아래가 패널 안");
                }
                report.Append(res.x).Append('x').Append(res.y).Append(": 모달 ").Append(rocket.rect.width.ToString("F0")).Append('x').Append(rocket.rect.height.ToString("F0"))
                      .Append(" 화면 안·겹침 0 (캔버스 ").Append(canvas.x.ToString("F0")).Append('x').Append(canvas.y.ToString("F0")).Append("); ");
                cam.targetTexture = null;
                rt.Release();
                Object.Destroy(rt);
                rt = null;
            }
            gm.Rockets.ClosePanel();
            yield return null;
            hud.RefreshNow();
            Assert.IsTrue(Panel("Status").gameObject.activeInHierarchy, "모달을 닫으면 상태 패널이 다시 켜진다");
            Assert.IsTrue(Panel("Crosshair").gameObject.activeInHierarchy, "십자선도 다시 켜진다");
            Assert.AreEqual(hud.Status.PanelWidth, Panel("Status").rect.width, 1e-3f);
            Metric.Log("HUD 배치(목적지 선택 화면 열림, 실제 화면): " + report + "닫으면 상태 패널 · 십자선이 다시 켜짐");
        }
    }
}
