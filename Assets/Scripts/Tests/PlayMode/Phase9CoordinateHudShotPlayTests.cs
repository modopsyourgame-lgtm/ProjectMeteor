using System.Collections;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectMeteor.Tests
{
    /// <summary>9차 3단계: HUD 위도 · 경도 상자가 현재 천체 줄 옆에 겹치지 않고 패널 안에 들어가는지 필수 5개 해상도에서 보고 PNG 로 남긴다.</summary>
    public sealed partial class Phase6MapUiPlayTests
    {
        [UnityTest]
        public IEnumerator P9Hud_CoordinatesBoxSitsNextToTheBodyName_InsideThePanel_AtTheFiveRequiredResolutions()
        {
            yield return Setup();
            gm.MapUi.Close();
            Vector3 north = gm.Planet.transform.InverseTransformDirection(gm.Planet.Axis);
            // 가장 넓은 글자: 위도 -88.88, 경도 -178.88
            gm.Player.EnterBody(gm.Planet, CoordinateMath.DirectionFromLatitudeLongitude(-88.88f, -178.88f, north));
            foreach (Vector2Int resolution in new[] { new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440), new Vector2Int(2560, 1080), new Vector2Int(3440, 1440) })
            {
                SetTargets(resolution.x, resolution.y); yield return null; yield return null;
                hud.RefreshNow(); yield return null; yield return null;
                HudStatusPanel status = hud.Status;
                Assert.IsTrue(status.CoordinatesShown, resolution.ToString());
                StringAssert.StartsWith("위도 ", status.CoordinatesContent);
                RectTransform canvas = (RectTransform)hud.Canvas.transform;
                Rect panel = CanvasRect(status.Rect, canvas);
                Text location = status.RowLabel(0), box = status.CoordinatesLabel;
                Rect locationRect = CanvasRect(location.rectTransform, canvas), boxRect = CanvasRect(box.rectTransform, canvas);
                float locationRight = locationRect.xMin + location.preferredWidth;      // 왼쪽 정렬: 글자는 상자 왼쪽에서 시작
                float boxLeft = boxRect.xMax - box.preferredWidth;                      // 오른쪽 정렬: 글자는 상자 오른쪽 끝에서 끝남
                Assert.Less(locationRight + 4f, boxLeft, "두 글자가 겹치지 않는다 " + resolution + ": 왼쪽 글자 끝 " + locationRight + " < 오른쪽 글자 시작 " + boxLeft);
                Assert.GreaterOrEqual(boxLeft, panel.xMin, "상자 글자가 패널 안 " + resolution);
                Assert.LessOrEqual(boxRect.xMax, panel.xMax + .01f, "상자가 패널 안 " + resolution);
                Assert.AreEqual(locationRect.yMin, boxRect.yMin, .01f, "같은 줄 " + resolution);
                Assert.LessOrEqual(box.preferredHeight, boxRect.height + .5f, "한 줄에 들어간다 " + resolution);
                Color32[] shot = ReadAndSave("p9s3_hud_coordinates_" + resolution.x.ToString(CultureInfo.InvariantCulture) + "x" + resolution.y.ToString(CultureInfo.InvariantCulture));
                // 상자 영역에 글자(밝은 화소)가 실제로 그려졌다: 상자를 끈 화면과 견준다
                Rect pixels = PixelRect(box.rectTransform, resolution);
                box.enabled = false; yield return null; yield return null;
                Color32[] without = ReadPixels();
                box.enabled = true;
                Assert.Greater(Different(shot, without, pixels, resolution.x, resolution.y), 200, "위도 · 경도 글자가 실제 화소를 그린다 " + resolution);
            }
        }
    }
}
