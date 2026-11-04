using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace ProjectMeteor
{
    internal sealed class MapRadiationLayer
    {
        sealed class Ring
        {
            public LineRenderer Line;
            public Text Label;
            public Vector3 Direction;
            public double Angle;
            public int LastMinute = -1;
        }
        readonly List<Ring> rings = new List<Ring>();
        readonly Vector3[] points;
        readonly MapConfig cfg;
        readonly Transform world;
        readonly RectTransform listContent;
        readonly Material material;
        public MapRadiationLayer(MapConfig config, Transform modelRoot, RectTransform list, Material shared)
        {
            cfg = config; world = modelRoot; listContent = list; material = shared;
            points = new Vector3[Mathf.Max(3, cfg.orbitSegments)];
        }
        Ring AddRing()
        {
            var obj = new GameObject("Radiation boundary", typeof(LineRenderer));
            obj.layer = world.gameObject.layer; obj.transform.SetParent(world, false);
            var line = obj.GetComponent<LineRenderer>();
            line.useWorldSpace = false; line.loop = true; line.positionCount = points.Length;
            line.sharedMaterial = material; line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
            var label = UiKit.Label(listContent, "Radiation time", cfg.compassMarkerFontSize, TextAnchor.MiddleLeft,
                cfg.radiationColor, 0, 0, cfg.listWidth, cfg.padding * 2);
            var ring = new Ring { Line = line, Label = label };
            rings.Add(ring); return ring;
        }
        public void Refresh(GameManager gm, MapView view, int firstRow)
        {
            int count = 0;
            var zones = gm.Radiation?.Zones;
            if (zones != null)
            {
                for (int i = 0; i < zones.Count; i++)
                {
                    var zone = zones[i];
                    Transform body = view.BodyVisual(zone.Body);
                    if (zone.Body == null || body == null || zone.ExpiresAt <= gm.PlayTime) continue;
                    Ring ring = count < rings.Count ? rings[count] : AddRing();
                    var t = ring.Line.transform;
                    t.SetPositionAndRotation(body.position, body.rotation);
                    t.localScale = body.localScale * .5f;
                    double angle = Math.Min(Math.PI, zone.Radius / (double)zone.Body.Radius);
                    if (!ring.Direction.Equals(zone.LocalDirection) || angle != ring.Angle)
                    {
                        ring.Direction = zone.LocalDirection; ring.Angle = angle;
                        Fill(ring);
                    }
                    ring.Line.widthMultiplier = view.Camera.orthographicSize * 2 * cfg.radiationLinePixels /
                        Mathf.Max(1, cfg.renderTextureSize);
                    if (!ring.Line.gameObject.activeSelf) ring.Line.gameObject.SetActive(true);
                    int minutes = (int)Math.Ceiling((zone.ExpiresAt - gm.PlayTime) / 60d);
                    if (minutes != ring.LastMinute)
                    { ring.LastMinute = minutes; ring.Label.text = "방사능 오염  " + minutes + "분 남음"; }
                    ring.Label.rectTransform.anchoredPosition = new Vector2(0, -(firstRow + count) * cfg.padding * 2);
                    if (!ring.Label.gameObject.activeSelf) ring.Label.gameObject.SetActive(true);
                    count++;
                }
            }
            for (int i = count; i < rings.Count; i++)
            {
                if (rings[i].Line.gameObject.activeSelf) rings[i].Line.gameObject.SetActive(false);
                if (rings[i].Label.gameObject.activeSelf) rings[i].Label.gameObject.SetActive(false);
            }
            listContent.sizeDelta = new Vector2(cfg.listWidth, (firstRow + count) * cfg.padding * 2);
        }
        void Fill(Ring ring)
        {
            Vector3 normal = ring.Direction.normalized;
            Vector3 x = OrbitMath.ReferenceDirection(normal).ToVector3(), y = Vector3.Cross(normal, x);
            Vector3 centre = normal * (float)Math.Cos(ring.Angle);
            float radius = (float)Math.Sin(ring.Angle);
            for (int i = 0; i < points.Length; i++)
            {
                float theta = 2 * Mathf.PI * i / points.Length;
                points[i] = centre + radius * (Mathf.Cos(theta)*x + Mathf.Sin(theta)*y);
            }
            ring.Line.SetPositions(points);
        }
    }
}
