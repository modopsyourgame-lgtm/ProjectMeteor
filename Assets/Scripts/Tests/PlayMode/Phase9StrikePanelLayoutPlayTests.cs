using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectMeteor.Tests
{
    /// <summary>9차 3단계: 핵 조준 패널이 가장 길게 펼쳐졌을 때(좌표 칸 + 위성 버튼 + 지구본으로 + 미리보기 정보 + 발사 확인) 여섯 해상도에서 서로 겹치지 않고 지도 창 안에 들어가는가.</summary>
    public sealed partial class Phase6MapUiPlayTests
    {
        [UnityTest]
        public IEnumerator P9Strike_TheFullyExpandedPanel_FitsWithoutOverlap_AtSixResolutions()
        {
            yield return Setup();
            Satellite satellite = LaunchSatellites(3);
            MapController map = gm.MapUi; MapView view = map.View;
            yield return EnterSatellite(satellite);
            Assert.IsTrue(satellite.TrySubPoint(out Vector3 sub));
            ArmedSilo(-(gm.Planet.transform.rotation * sub));
            Assert.IsTrue(map.AddAt(ScreenOnSatellite(GroundPointAt(satellite, 300.0, view.SatelliteCamera.transform.right, out _))));
            Assert.AreEqual(MapStrikeMode.Preview, map.StrikeMode);
            view.LatitudeField.SetValue("-12.5"); view.LongitudeField.SetValue("123.45");
            foreach (Vector2Int resolution in Resolutions)
            {
                SetTargets(resolution.x, resolution.y); yield return null; yield return null;
                map.RefreshNow(); hud.RefreshNow(); yield return null; yield return null;
                RectTransform canvas = (RectTransform)hud.Canvas.transform;
                Rect window = CanvasRect(view.Rect, canvas), orders = CanvasRect(view.StrikeOrders, canvas), list = CanvasRect((RectTransform)view.Rect.Find("MarkerList"), canvas), viewport = CanvasRect(view.ViewportRect, canvas);
                string at = " @" + resolution.x + "x" + resolution.y;
                Assert.IsTrue(window.Contains(orders.min) && window.Contains(orders.max - Vector2.one * .01f), "핵 조준 패널이 지도 창 안" + at + ": " + orders + " / " + window);
                Assert.IsFalse(orders.Overlaps(list), "패널과 오른쪽 목록이 겹치지 않는다" + at + ": " + orders + " / " + list);
                Assert.IsFalse(orders.Overlaps(viewport), "패널과 지구본 화면이 겹치지 않는다" + at);
                Assert.GreaterOrEqual(list.height, 100f, "목록이 쓸 만한 높이로 남는다" + at + ": " + list.height);
                // 패널 안의 위젯: 모두 패널 안 · 서로 겹치지 않는다
                var widgets = new List<(string name, RectTransform rect)>
                {
                    ("행동 버튼", (RectTransform)view.StrikeModeButton.transform), ("위도 칸", (RectTransform)view.LatitudeField.transform), ("경도 칸", (RectTransform)view.LongitudeField.transform),
                    ("좌표 미리보기", (RectTransform)view.CoordinateButton.transform), ("위성 1", (RectTransform)view.SatelliteButton(0).transform), ("위성 2", (RectTransform)view.SatelliteButton(1).transform),
                    ("위성 3", (RectTransform)view.SatelliteButton(2).transform), ("지구본으로", (RectTransform)view.GlobeButton.transform), ("정보", (RectTransform)view.StrikeOrders.Find("Coordinates")),
                    ("발사 확인", (RectTransform)view.StrikeConfirmButton.transform),
                };
                for (int i = 0; i < widgets.Count; i++)
                {
                    Assert.IsTrue(widgets[i].rect.gameObject.activeInHierarchy, widgets[i].name + " 이 보인다" + at);
                    Rect a = CanvasRect(widgets[i].rect, canvas);
                    Assert.IsTrue(orders.Contains(a.min) && orders.Contains(a.max - Vector2.one * .01f), widgets[i].name + " 이 패널 안" + at + ": " + a + " / " + orders);
                    for (int j = i + 1; j < widgets.Count; j++)
                        Assert.IsFalse(a.Overlaps(CanvasRect(widgets[j].rect, canvas)), widgets[i].name + " 과 " + widgets[j].name + " 이 겹치지 않는다" + at);
                }
                // 글자가 자기 상자 안: 칸의 입력 글자 · 버튼 글자 · 정보 글자
                foreach (Text text in view.StrikeOrders.GetComponentsInChildren<Text>(false))
                {
                    if (string.IsNullOrEmpty(text.text)) continue;
                    RectTransform r = text.rectTransform;
                    Assert.LessOrEqual(text.preferredWidth, r.rect.width + .5f, "글자 가로 넘침 없음: '" + text.text + "'" + at);
                    if (text.horizontalOverflow == HorizontalWrapMode.Wrap) Assert.LessOrEqual(text.preferredHeight, r.rect.height + .5f, "줄바꿈 글자 세로 넘침 없음" + at);
                }
                ReadAndSave("p9s3_strike_panel_" + resolution.x.ToString(CultureInfo.InvariantCulture) + "x" + resolution.y.ToString(CultureInfo.InvariantCulture));
            }
        }
    }
}
