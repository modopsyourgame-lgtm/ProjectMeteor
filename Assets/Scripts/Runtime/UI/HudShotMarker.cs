using UnityEngine;
using UnityEngine.UI;

namespace ProjectMeteor
{
    internal sealed class HudShotMarker
    {
        readonly GameObject marker, diamond;
        readonly Image[] arms = new Image[4];
        bool kill;

        public HudShotMarker(RectTransform crosshair, ShotFeedbackConfig config)
        {
            Vector2 center = Vector2.one * .5f;
            RectTransform root = UiKit.Rect(crosshair, "ShotMarker", center, center, Vector2.zero, Vector2.zero);
            marker = root.gameObject;
            for (int i = 0; i < arms.Length; i++)
            {
                float angle = 45f + i * 90f;
                Quaternion rotation = Quaternion.Euler(0, 0, angle);
                Vector2 direction = rotation * Vector3.right;
                Vector2 offset = direction * (config.markerGap + config.markerArmLength * .5f);
                Vector2 size = new Vector2(config.markerArmLength, config.markerWidth);
                RectTransform outline = UiKit.Panel(root, "ArmOutline", center, center, offset,
                    size + Vector2.one * (2f * config.markerOutlineWidth), config.markerOutlineColor);
                outline.localRotation = rotation;
                RectTransform arm = UiKit.Panel(root, "Arm", center, center, offset,
                    size, config.hitMarkerColor);
                arm.localRotation = rotation;
                arms[i] = arm.GetComponent<Image>();
            }
            RectTransform centerMark = UiKit.Panel(root, "KillDiamond", center, center, Vector2.zero,
                Vector2.one * config.killDiamondSize, config.killMarkerColor);
            centerMark.localRotation = Quaternion.Euler(0, 0, 45f);
            diamond = centerMark.gameObject;
            diamond.SetActive(false);
            marker.SetActive(false);
        }

        public void Refresh(PistolWeapon gun, ShotFeedbackConfig config)
        {
            bool visible = gun != null && gun.MarkerVisible;
            if (visible && kill != gun.LastHitKilled)
            {
                kill = gun.LastHitKilled;
                foreach (Image arm in arms) arm.color = kill ? config.killMarkerColor : config.hitMarkerColor;
                diamond.SetActive(kill);
            }
            if (visible != marker.activeSelf) marker.SetActive(visible);
        }
    }
}
