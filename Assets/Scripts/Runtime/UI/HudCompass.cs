using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectMeteor
{
    /// <summary>최신 시점의 방위띠. 실제 방위 아이콘과 겹침을 정리하는 거리 라벨은 별개로 배치한다.</summary>
    public sealed class HudCompass : IDisposable
    {
        sealed class Tick
        {
            public Text Label;
            public RectTransform Mark;
            public int Degrees;
            public float Width, X;
            public bool InRange;
        }
        sealed class Target
        {
            public int Id;
            public string Prefix;
            public RectTransform Icon;
            public Text Label, Badge;
            public double Meters, RoundedMeters = double.NaN, BadgeMeters = double.NaN;
            public int BadgeCount = -1;
            public int Seconds = int.MinValue;
            public int Represented;
            public float X, Width, BadgeWidth;
            public bool Visible, WantLabel, WantBadge, WidthDirty = true, BadgeWidthDirty = true;
        }

        readonly GameManager gm;
        readonly Canvas canvas;
        readonly RectTransform root;
        readonly RectTransform[] headquartersBorders = new RectTransform[4];
        readonly Text headingLabel;
        readonly Target headquarters;
        readonly List<Target> markers = new List<Target>();
        readonly List<Target> nestTargets = new List<Target>();
        readonly List<Target> meteorTargets = new List<Target>();
        readonly List<Meteor> meteorWarnings = new List<Meteor>();
        readonly List<Target> visible = new List<Target>();
        readonly List<Tick> ticks = new List<Tick>();
        readonly List<Rect> occupied = new List<Rect>();
        readonly MapConfig defaults = new MapConfig();
        bool disposed, hasHeading;
        int markerCount, headingKey = -1, tickStep = -1, tickCount, fontKey = -1, markerFontKey = -1;
        int targetWrites, tickWrites;
        float width, height, iconSize, dotSize, gap, fov, headingWidth, scaleKey = -1f;
        float tickHeight, iconHeight, distanceHeight;

        public RectTransform Rect => root;
        public RectTransform TickRow { get; }
        public RectTransform IconRow { get; }
        public RectTransform DistanceRow { get; }
        public RectTransform NestRow { get; }
        public RectTransform MeteorRow { get; }
        public string HeadingText => headingLabel != null ? headingLabel.text : string.Empty;
        public Text HeadingLabel => headingLabel;
        public float HeadingDegrees { get; private set; }
        public int HeadingWriteCount { get; private set; }
        public int TextWriteCount => HeadingWriteCount + targetWrites + tickWrites;
        public RectTransform HeadquartersIcon => Alive ? headquarters.Icon : null;
        public Text HeadquartersLabel => Alive ? headquarters.Label : null;
        bool Alive => !disposed && root != null;
        MapConfig Config => gm != null && gm.Config.map != null ? gm.Config.map : defaults;

        public HudCompass(GameManager manager, Transform canvasRoot)
        {
            if (manager == null) throw new ArgumentNullException(nameof(manager));
            if (canvasRoot == null) throw new ArgumentNullException(nameof(canvasRoot));
            gm = manager; canvas = canvasRoot.GetComponent<Canvas>();
            root = UiKit.Panel(canvasRoot, "Compass", HudLayout.Compass(Config), UiKit.PanelColor);
            root.gameObject.AddComponent<RectMask2D>();
            TickRow=Row("Numbers"); IconRow=Row("Icons"); DistanceRow=Row("Distances"); NestRow=Row("Nests");
            MeteorRow = Row("MeteorWarnings");
            headingLabel = Label("Heading", Config.compassFontSize, UiKit.Accent,TickRow);
            headquarters = MakeTarget("Headquarters", "HQ", UiKit.Good);
            SetActive(root, false);
        }

        RectTransform Row(string name) => UiKit.Rect(root,name,new Vector2(.5f,1),new Vector2(.5f,1),Vector2.zero,Vector2.zero);
        Text Label(string name, int fontSize, Color color,Transform parent)
        {
            Text result = UiKit.Label(parent, name, Mathf.Max(1, fontSize), TextAnchor.MiddleCenter, color, 0, 0, 0, 0);
            RectTransform rect = result.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.anchoredPosition = Vector2.zero;
            return result;
        }
        Target MakeTarget(string name, string prefix, Color color, RectTransform iconParent = null, RectTransform labelParent = null)
        {
            var target = new Target { Prefix = prefix };
            if(name=="Headquarters")
            {
                target.Icon=UiKit.Rect(IconRow,name+"Icon",Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,Vector2.zero);
                for(int i=0;i<headquartersBorders.Length;i++) headquartersBorders[i]=UiKit.Panel(target.Icon,"Border"+i,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,Vector2.zero,color);
            }
            else target.Icon = UiKit.Panel(iconParent != null ? iconParent : IconRow, name + "Icon", Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, Vector2.zero, color);
            target.Label = Label(name + "Distance", Config.compassMarkerFontSize, color, labelParent ?? DistanceRow);
            target.Badge = Label(name + "Group", Config.compassMarkerFontSize, color, labelParent ?? DistanceRow);
            SetActive(target.Icon, false); SetActive(target.Label.rectTransform, false); SetActive(target.Badge.rectTransform, false);
            return target;
        }
        static void SetActive(RectTransform rect, bool active)
        {
            if (rect != null && rect.gameObject.activeSelf != active) rect.gameObject.SetActive(active);
        }
        static float Positive(float value, float fallback) => CompassMath.Finite(value) && value > 0f ? value : fallback;
        static float Nonnegative(float value, float fallback) => CompassMath.Finite(value) && value >= 0f ? value : fallback;

        bool Layout(bool showNests, bool showMeteors)
        {
            MapConfig config = Config;
            float nextWidth = Positive(config.compassWidth, defaults.compassWidth);
            float nextIconSize = Positive(config.iconSize, defaults.iconSize);
            float nextGap = Nonnegative(config.compassRowGap, defaults.compassRowGap);
            int nextFont = Mathf.Max(1, config.compassFontSize), nextMarkerFont = Mathf.Max(1, config.compassMarkerFontSize);
            if(headingLabel.fontSize!=nextFont) headingLabel.fontSize=nextFont;
            if(headquarters.Label.fontSize!=nextMarkerFont) headquarters.Label.fontSize=nextMarkerFont;
            float nextTickHeight=Mathf.Max(Positive(config.compassTickRowHeight,defaults.compassTickRowHeight),headingLabel.preferredHeight);
            float nextIconHeight=Mathf.Max(Positive(config.compassIconRowHeight,defaults.compassIconRowHeight),nextIconSize);
            float nextDistanceHeight=Mathf.Max(Positive(config.compassDistanceRowHeight,defaults.compassDistanceRowHeight),headquarters.Label.preferredHeight);
            float nextBorder = Mathf.Min(nextIconSize * .5f, Positive(config.compassHqBorderPixels, defaults.compassHqBorderPixels));
            float nextDot = Mathf.Max(.001f, nextIconSize - nextBorder * 2);
            float nestHeight = showNests ? nextDot + nextGap : 0;
            float nextHeight=Mathf.Max(Nonnegative(config.compassHeight,defaults.compassHeight),nextTickHeight+nextIconHeight+nextDistanceHeight+nextGap*2+nestHeight
                + (showMeteors ? nextGap + nextDistanceHeight : 0f));
            float scale = canvas != null ? canvas.scaleFactor : 1f;
            bool changed = nextWidth != width || nextHeight != height || nextIconSize != iconSize || nextGap != gap
                || nextFont != fontKey || nextMarkerFont != markerFontKey || scale != scaleKey
                || nextTickHeight!=tickHeight||nextIconHeight!=iconHeight||nextDistanceHeight!=distanceHeight;
            width = nextWidth; height = nextHeight; fontKey = nextFont; markerFontKey = nextMarkerFont; scaleKey = scale;
            iconSize = nextIconSize; gap = nextGap;
            tickHeight=nextTickHeight; iconHeight=nextIconHeight; distanceHeight=nextDistanceHeight;
            float border=nextBorder;
            dotSize=nextDot;
            fov = Mathf.Min(360f, Positive(config.compassFovDegrees, defaults.compassFovDegrees));
            root.anchoredPosition = new Vector2(0, -Nonnegative(config.compassTop, defaults.compassTop));
            root.sizeDelta = new Vector2(width, height);
            TickRow.anchoredPosition=Vector2.zero; TickRow.sizeDelta=new Vector2(width,tickHeight);
            IconRow.anchoredPosition=new Vector2(0,-tickHeight-gap); IconRow.sizeDelta=new Vector2(width,iconHeight);
            NestRow.anchoredPosition = new Vector2(0, -tickHeight-iconHeight-gap*2);
            NestRow.sizeDelta = new Vector2(width, dotSize);
            SetActive(NestRow, showNests);
            DistanceRow.anchoredPosition=new Vector2(0,-tickHeight-iconHeight-gap*2-nestHeight); DistanceRow.sizeDelta=new Vector2(width,distanceHeight);
            MeteorRow.anchoredPosition = DistanceRow.anchoredPosition - Vector2.up * (distanceHeight + gap);
            MeteorRow.sizeDelta = new Vector2(width, distanceHeight);
            SetActive(MeteorRow, showMeteors);
            headquartersBorders[0].sizeDelta=headquartersBorders[1].sizeDelta=new Vector2(iconSize,border);
            headquartersBorders[0].anchoredPosition=new Vector2(0,(iconSize-border)*.5f);
            headquartersBorders[1].anchoredPosition=new Vector2(0,-(iconSize-border)*.5f);
            headquartersBorders[2].sizeDelta=headquartersBorders[3].sizeDelta=new Vector2(border,iconSize-border*2);
            headquartersBorders[2].anchoredPosition=new Vector2((iconSize-border)*.5f,0);
            headquartersBorders[3].anchoredPosition=new Vector2(-(iconSize-border)*.5f,0);
            if (headingLabel.fontSize != fontKey) headingLabel.fontSize = fontKey;
            if (changed)
            {
                headquarters.WidthDirty = headquarters.BadgeWidthDirty = true;
                for (int i = 0; i < markers.Count; i++) markers[i].WidthDirty = markers[i].BadgeWidthDirty = true;
            }
            return changed;
        }

        void RefreshTicks(bool dirty)
        {
            int step = Mathf.Max(1, Config.compassTickDegrees), count = 1 + 359 / step;
            while (ticks.Count < count) ticks.Add(new Tick { Label = Label("Tick" + ticks.Count, fontKey, UiKit.Dim,TickRow),
                Mark=UiKit.Panel(IconRow,"TickMark"+ticks.Count,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,Vector2.zero,UiKit.Dim) });
            for (int i = 0; i < ticks.Count; i++)
            {
                Tick tick = ticks[i];
                if (i >= count) { tick.InRange = false; SetActive(tick.Label.rectTransform, false); SetActive(tick.Mark,false); continue; }
                if (tickStep != step)
                {
                    tick.Degrees = i * step; tick.Label.text = tick.Degrees.ToString(CultureInfo.InvariantCulture); tickWrites++;
                }
                if (tick.Label.fontSize != fontKey) { tick.Label.fontSize = fontKey; dirty = true; }
                if (dirty || tickStep != step) tick.Width = Mathf.Min(width, tick.Label.preferredWidth + gap);
                float delta = CompassMath.DeltaDegrees(HeadingDegrees, tick.Degrees);
                tick.X = delta / fov * width;
                tick.InRange = Mathf.Abs(delta) <= fov * .5f;
                tick.Label.rectTransform.sizeDelta = new Vector2(tick.Width, tickHeight);
                tick.Label.rectTransform.anchoredPosition = new Vector2(tick.X, 0);
                tick.Mark.sizeDelta=new Vector2(Mathf.Max(.001f,Config.orbitLinePixels),Mathf.Min(iconHeight,iconSize)*.5f);
                tick.Mark.anchoredPosition=new Vector2(Mathf.Clamp(tick.X,-width*.5f,width*.5f),0); SetActive(tick.Mark,tick.InRange);
            }
            tickStep = step; tickCount = count;
        }

        void Hide(Target target)
        {
            target.Visible = target.WantLabel = target.WantBadge = false; target.Represented=0;
            SetActive(target.Icon, false); SetActive(target.Label.rectTransform, false); SetActive(target.Badge.rectTransform, false);
        }
        void UpdateTarget(Target target, MapObserver observer, Vector3 up, Vector3 axis, CelestialBody body, Vector3 local, bool dirty, Meteor meteor = null)
        {
            if (body == null || !body.isActiveAndEnabled) { Hide(target); return; }
            double meters = meteor != null ? HudView.MeteorWarningDistance(meteor, observer.Position) : MapController.DistanceTo(observer, body, local);
            if (!CompassMath.Finite(meters)) { Hide(target); return; }
            float bearing = HeadingDegrees;
            bool directionValid;
            if (observer.SurfaceBody == body)
                directionValid = CompassMath.TrySurfaceBearing(up, body.transform.TransformDirection(local), axis, out _, out bearing);
            else
            {
                DVec3 line = MapMath.SurfacePoint(body.CenterExact, body.transform.rotation, body.Radius, local) - observer.Position;
                directionValid = CompassMath.TryUnit(line, out DVec3 direction)
                    && CompassMath.TryHeading(up, direction.ToVector3(), axis, out bearing);
                if (!directionValid) bearing = HeadingDegrees;
            }
            if (!directionValid) bearing = HeadingDegrees;
            float delta = CompassMath.DeltaDegrees(HeadingDegrees, bearing);
            float rearSeam = Mathf.Min(MapConfig.MaxCompassRearSeamDegrees,
                Nonnegative(Config.compassRearSeamDegrees, defaults.compassRearSeamDegrees));
            if (rearSeam > 0f && Mathf.Abs(delta) > fov * .5f && 180f - Mathf.Abs(delta) <= rearSeam)
                delta = -180f;
            float limit = Mathf.Max(0, (width - iconSize) * .5f);
            target.X = Mathf.Clamp(delta / fov * width, -limit, limit);
            target.Meters = meters; target.Visible = true;
            target.Icon.sizeDelta = Vector2.one * (target==headquarters?iconSize:dotSize);
            target.Icon.anchoredPosition = new Vector2(target.X, 0);
            if (target.Icon.parent != NestRow) SetActive(target.Icon, true);
            double rounded = Math.Round(meters);
            int seconds = meteor != null ? HudView.MeteorWarningSeconds(meteor) : -1;
            if (rounded != target.RoundedMeters || seconds != target.Seconds)
            {
                target.RoundedMeters = rounded;
                target.Seconds = seconds;
                target.Label.text = meteor != null ? HudView.MeteorWarningLabel((int)rounded, seconds)
                    : target.Prefix + " " + rounded.ToString("0", CultureInfo.InvariantCulture) + " m";
                target.WidthDirty = true; targetWrites++;
            }
            if (target.Label.fontSize != markerFontKey) { target.Label.fontSize = markerFontKey; target.WidthDirty = true; }
            if (target.Badge.fontSize != markerFontKey) { target.Badge.fontSize = markerFontKey; target.BadgeWidthDirty = true; }
            if (dirty || target.WidthDirty)
            {
                target.Width = Mathf.Min(width, target.Label.preferredWidth + gap);
                target.WidthDirty = false;
            }
            if (dirty) target.BadgeWidthDirty = true;
            target.WantLabel = target.WantBadge = false; target.Represented=0;
        }

        float DesiredCenter(Target target, float labelWidth)
        {
            float min = (labelWidth - width) * .5f, max = (width - labelWidth) * .5f;
            float right = target.X + (iconSize + labelWidth) * .5f;
            if (right <= max) return Mathf.Max(min, right);
            float left = target.X - (iconSize + labelWidth) * .5f;
            return left >= min ? left : Mathf.Clamp(right, min, max);
        }
        bool Clear(float center, float labelWidth)
        {
            float left = center - labelWidth * .5f, right = center + labelWidth * .5f;
            for (int i = 0; i < occupied.Count; i++)
                if (left < occupied[i].xMax + gap && right > occupied[i].xMin - gap) return false;
            return true;
        }
        bool Place(Text label, float labelWidth, float desired)
        {
            float min = (labelWidth - width) * .5f, max = (width - labelWidth) * .5f;
            float best = 0, bestDistance = float.PositiveInfinity;
            for (int candidate = 0; candidate <= occupied.Count * 2; candidate++)
            {
                float center = desired;
                if (candidate > 0)
                {
                    Rect obstacle = occupied[(candidate - 1) / 2];
                    center = (candidate & 1) != 0 ? obstacle.xMin - gap - labelWidth * .5f : obstacle.xMax + gap + labelWidth * .5f;
                }
                center = Mathf.Clamp(center, min, max);
                float distance = Mathf.Abs(center - desired);
                if (distance >= bestDistance || !Clear(center, labelWidth)) continue;
                best = center; bestDistance = distance;
            }
            if (float.IsPositiveInfinity(bestDistance)) return false;
            label.rectTransform.sizeDelta = new Vector2(labelWidth,label.transform.parent==TickRow?tickHeight:distanceHeight);
            label.rectTransform.anchoredPosition = new Vector2(best, 0);
            occupied.Add(new Rect(best - labelWidth * .5f, 0, labelWidth, height));
            return true;
        }
        void PrepareBadge(Target nearest, int count)
        {
            if (nearest.BadgeCount != count || nearest.BadgeMeters != nearest.RoundedMeters)
            {
                nearest.BadgeCount = count; nearest.BadgeMeters = nearest.RoundedMeters;
                nearest.Badge.text = nearest.Label.text + " ×" + count.ToString(CultureInfo.InvariantCulture);
                nearest.BadgeWidthDirty = true; targetWrites++;
            }
            if (!nearest.BadgeWidthDirty) return;
            nearest.BadgeWidth = Mathf.Min(width, nearest.Badge.preferredWidth + gap);
            nearest.BadgeWidthDirty = false;
        }
        void ReservePriorityLabels()
        {
            occupied.Clear();
            if (headquarters.Visible)
            {
                // HQ는 가장 먼저 자리를 잡는다. 극단적으로 좁은 사용자 설정에서도 라벨을 유지한다.
                headquarters.WantLabel = true;
                if (!Place(headquarters.Label, headquarters.Width, DesiredCenter(headquarters, headquarters.Width)))
                {
                    headquarters.Label.rectTransform.sizeDelta = new Vector2(headquarters.Width, distanceHeight);
                    headquarters.Label.rectTransform.anchoredPosition = new Vector2((width - headquarters.Width) * .5f, 0);
                }
            }
        }
        void ArrangeLabels()
        {
            ReservePriorityLabels();
            // 삽입 정렬은 리스트 저장소와 비교 delegate를 새로 만들지 않는다.
            for (int i = 1; i < visible.Count; i++)
            {
                Target target = visible[i]; int j = i;
                while (j > 0 && visible[j - 1].X > target.X) { visible[j] = visible[j - 1]; j--; }
                visible[j] = target;
            }
            bool fits = true;
            for (int i = 0; i < visible.Count;)
            {
                Target nearest = visible[i]; int end = i + 1;
                float right = DesiredCenter(nearest, nearest.Width) + nearest.Width * .5f;
                while (end < visible.Count)
                {
                    Target next = visible[end]; float center = DesiredCenter(next, next.Width);
                    if (center - next.Width * .5f > right + gap) break;
                    right = Mathf.Max(right, center + next.Width * .5f);
                    if (next.Meters < nearest.Meters) nearest = next;
                    end++;
                }
                int count = end - i;
                if (count > 1) PrepareBadge(nearest, count);
                Text label = count > 1 ? nearest.Badge : nearest.Label;
                float labelWidth = count > 1 ? nearest.BadgeWidth : nearest.Width;
                if (!Place(label, labelWidth, DesiredCenter(nearest, labelWidth))) { fits = false; break; }
                if (count > 1) nearest.WantBadge = true; else nearest.WantLabel = true;
                nearest.Represented=count;
                i = end;
            }
            if (!fits && visible.Count > 0)
            {
                Target nearest = visible[0];
                for (int i = 0; i < visible.Count; i++)
                {
                    Target target = visible[i];
                    target.WantLabel = target.WantBadge = false;
                    target.Represented=0;
                    if (target.Meters < nearest.Meters) nearest = target;
                }
                ReservePriorityLabels(); PrepareBadge(nearest, visible.Count);
                nearest.WantBadge = Place(nearest.Badge, nearest.BadgeWidth, DesiredCenter(nearest, nearest.BadgeWidth));
                if(nearest.WantBadge) nearest.Represented=visible.Count;
            }
            SetActive(headquarters.Label.rectTransform, headquarters.Visible && headquarters.WantLabel);
            SetActive(headquarters.Badge.rectTransform, headquarters.Visible && headquarters.WantBadge);
            for (int i = 0; i < visible.Count; i++)
            {
                Target target = visible[i];
                SetActive(target.Label.rectTransform, target.Visible && target.WantLabel);
                SetActive(target.Badge.rectTransform, target.Visible && target.WantBadge);
            }
            // 한 방위에 겹친 둥지 점은 하나만 그린다. 원래 개수는 거리 줄의 묶음에 포함된다.
            float lastNestX = float.NegativeInfinity;
            for (int i = 0; i < visible.Count; i++)
            {
                Target item = visible[i];
                if (item.Icon.parent != NestRow) continue;
                bool separate = item.X >= lastNestX + dotSize + gap;
                SetActive(item.Icon, separate);
                if (separate) lastNestX = item.X;
            }
            occupied.Clear();
            headingLabel.rectTransform.sizeDelta=new Vector2(headingWidth,tickHeight);
            headingLabel.rectTransform.anchoredPosition=new Vector2((headingWidth-width)*.5f,0);
            occupied.Add(new Rect(-width*.5f,0,headingWidth,tickHeight));
            for (int i = 0; i < tickCount; i++)
            {
                Tick tick = ticks[i];
                float center=Mathf.Clamp(tick.X,(tick.Width-width)*.5f,(width-tick.Width)*.5f);
                bool clear=tick.InRange&&Clear(center,tick.Width);
                // A number describes its actual tick, not a displaced callout. Only the endpoint
                // number covered by the current-heading cell is omitted; icons occupy another row.
                tick.Label.rectTransform.anchoredPosition=new Vector2(center,0);
                if(clear) occupied.Add(new Rect(center-tick.Width*.5f,0,tick.Width,tickHeight));
                SetActive(tick.Label.rectTransform, clear);
            }
        }

        void RefreshMeteorWarnings(MapObserver observer, Vector3 up, Vector3 axis, bool dirty)
        {
            occupied.Clear();
            for (int i = 0; i < meteorWarnings.Count; i++)
            {
                if (i == meteorTargets.Count)
                {
                    Target created = MakeTarget("Meteor" + i, "운석", HudView.MeteorWarningColor, MeteorRow, MeteorRow);
                    created.Icon.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    meteorTargets.Add(created);
                }
                Meteor meteor = meteorWarnings[i];
                Target target = meteorTargets[i];
                UpdateTarget(target, observer, up, axis, gm.Planet, meteor.ImpactLocalDirection, dirty, meteor);
                bool separate = target.Visible && Clear(target.X, dotSize * 1.42f);
                SetActive(target.Icon, separate);
                if (separate)
                {
                    occupied.Add(new Rect(target.X - dotSize * .71f, 0f, dotSize * 1.42f, distanceHeight));
                    if (gm.State == GameState.Playing) meteor.AnnounceRadarWarning();
                }
            }
            for (int i = 0; i < meteorWarnings.Count; i++)
            {
                Target target = meteorTargets[i];
                SetActive(target.Label.rectTransform, target.Visible && Place(target.Label, target.Width, DesiredCenter(target, target.Width)));
            }
            for (int i = meteorWarnings.Count; i < meteorTargets.Count; i++) Hide(meteorTargets[i]);
        }

        public void Refresh()
        {
            if (!Alive) return;
            if (gm == null || gm.Planet == null || !gm.TryGetMapObserver(out MapObserver observer) || observer.FrameBody == null)
            { SetActive(root, false); return; }
            if (!CompassMath.TryUnit(observer.Position - observer.FrameBody.CenterExact, out DVec3 radial)) { SetActive(root, false); return; }
            SetActive(root, true);
            if (gm.Detection != null) gm.Detection.CopyRadarWarnings(meteorWarnings); else meteorWarnings.Clear();
            bool dirty = Layout(Nest.Discovered.Count > 0, meteorWarnings.Count > 0);
            Vector3 up = radial.ToVector3(), axis = gm.Planet.Axis;
            if (CompassMath.TryHeading(up, observer.Forward, axis, out float heading)) { HeadingDegrees = heading; hasHeading = true; }
            else if (!hasHeading && gm.Player != null && CompassMath.TryHeading(up, gm.Player.transform.forward, axis, out heading))
            { HeadingDegrees = heading; hasHeading = true; }
            int nextHeading = (int)Math.Round(HeadingDegrees) % 360;
            if (headingKey != nextHeading)
            {
                headingKey = nextHeading; headingLabel.text = nextHeading.ToString("000", CultureInfo.InvariantCulture) + "°";
                headingWidth = Mathf.Min(width,Mathf.Max(Config.compassHeadingWidth,headingLabel.preferredWidth + gap)); HeadingWriteCount++;
            }
            else if (dirty) headingWidth = Mathf.Min(width,Mathf.Max(Config.compassHeadingWidth,headingLabel.preferredWidth + gap));
            RefreshTicks(dirty);
            Headquarters hq = gm.Headquarters;
            if (hq != null && hq.IsAlive && hq.Body != null)
            {
                Vector3 local = hq.Body.transform.InverseTransformDirection((DVec3.From(hq.transform.position) - hq.Body.CenterExact).ToVector3());
                UpdateTarget(headquarters, observer, up, axis, hq.Body, local, dirty);
            }
            else Hide(headquarters);
            visible.Clear();
            IReadOnlyList<MapMarker> entries = gm.MapMarkers.Entries;
            markerCount = entries.Count;
            while (markers.Count < markerCount) markers.Add(MakeTarget("Marker" + markers.Count, string.Empty, UiKit.Accent));
            if (visible.Capacity < markers.Count) visible.Capacity = markers.Count;
            if (occupied.Capacity < markers.Count + 2) occupied.Capacity = markers.Count + 2;
            for (int i = 0; i < markers.Count; i++)
            {
                Target target = markers[i];
                if (i >= markerCount) { target.Id = 0; Hide(target); continue; }
                MapMarker marker = entries[i];
                if (target.Id != marker.Id)
                {
                    target.Id = marker.Id; target.Prefix = "#" + marker.Id.ToString(CultureInfo.InvariantCulture);
                    target.RoundedMeters = target.BadgeMeters = double.NaN; target.BadgeCount = -1;
                }
                UpdateTarget(target, observer, up, axis, marker.Body, marker.LocalDirection, dirty);
                if (target.Visible) visible.Add(target);
            }
            int used = 0;
            for (int i = 0; i < Nest.Discovered.Count; i++)
            {
                Nest nest = Nest.Discovered[i];
                if (nest.Body != gm.Planet) continue;
                if (used == nestTargets.Count) nestTargets.Add(MakeTarget("Nest" + used, "둥지", UiKit.Warn, NestRow));
                Target target = nestTargets[used++];
                UpdateTarget(target, observer, up, axis, nest.Body, nest.LocalDirection, dirty);
                if (target.Visible) visible.Add(target);
            }
            for (int i = used; i < nestTargets.Count; i++) Hide(nestTargets[i]);
            ArrangeLabels();
            RefreshMeteorWarnings(observer, up, axis, dirty);
            // 새 tick/marker가 생겨도 본부의 실제 아이콘·라벨은 항상 위에 그린다.
            if(headquarters.Icon.GetSiblingIndex()!=IconRow.childCount-1) headquarters.Icon.SetAsLastSibling();
        }

        public RectTransform MarkerIcon(int id)
        {
            if (!Alive) return null;
            for (int i = 0; i < markerCount; i++) if (markers[i].Id == id) return markers[i].Icon;
            return null;
        }
        public Text MarkerLabel(int id)
        {
            if (!Alive) return null;
            for (int i = 0; i < markerCount; i++) if (markers[i].Id == id) return markers[i].Label;
            return null;
        }
        public Text MarkerBadge(int id) { if(!Alive) return null; for(int i=0;i<markerCount;i++) if(markers[i].Id==id) return markers[i].Badge; return null; }
        public int MarkerRepresentedCount(int id) { if(!Alive) return 0; for(int i=0;i<markerCount;i++) if(markers[i].Id==id) return markers[i].Represented; return 0; }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (root != null) UnityEngine.Object.Destroy(root.gameObject);
        }
    }
}
