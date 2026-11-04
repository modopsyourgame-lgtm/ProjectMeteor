using UnityEngine;
using UnityEngine.UI;

namespace ProjectMeteor
{
    /// <summary>플레이어·본부 체력과 사망 중 부활 남은 시간. 표시 정수가 그대로면 문자열을 만들지 않는다.</summary>
    public sealed class HudVitalsPanel
    {
        readonly GameManager gm;
        readonly RectTransform root;
        readonly Text label;
        int lastPlayer = int.MinValue, lastPlayerMax, lastHq = int.MinValue, lastHqMax, lastHqId, lastRemaining;
        bool lastDead;
        int lastRadiationMinute;

        public HudVitalsPanel(GameManager manager, Transform canvasRoot)
        {
            gm = manager;
            root = UiKit.Panel(canvasRoot, "Vitals", HudLayout.Vitals, UiKit.PanelColor);
            label = UiKit.Label(root, "VitalsText", 22, TextAnchor.UpperLeft, UiKit.TextMain, 12, 6, 306, 84);
        }

        public RectTransform Rect => root;
        public string Content => label.text;
        public int WriteCount { get; private set; }

        public void Refresh()
        {
            PlayerHealth player = gm.PlayerHealth;
            Headquarters hq = gm.Headquarters;
            int hp = player != null ? Mathf.CeilToInt(player.HitPoints) : -1;
            int maximum = player != null ? Mathf.CeilToInt(player.MaxHitPoints) : 0;
            int hqHp = hq != null ? Mathf.CeilToInt(hq.HitPoints) : -1;
            int hqMax = hq != null ? Mathf.CeilToInt(hq.MaxHitPoints) : 0;
            int id = hq != null ? hq.NodeId : 0;
            bool dead = player != null && player.IsDead;
            int remaining = dead ? Mathf.CeilToInt(player.RespawnRemaining) : 0;
            int radiationMinute = !dead && gm.Radiation != null
                ? (int)System.Math.Ceiling(gm.Radiation.PlayerRemaining / 60d) : 0;
            if (hp == lastPlayer && maximum == lastPlayerMax && hqHp == lastHq && hqMax == lastHqMax
                && id == lastHqId && dead == lastDead && remaining == lastRemaining && radiationMinute == lastRadiationMinute) return;
            lastPlayer = hp; lastPlayerMax = maximum; lastHq = hqHp; lastHqMax = hqMax; lastHqId = id;
            lastDead = dead; lastRemaining = remaining;
            lastRadiationMinute = radiationMinute;
            label.text = HudText.Vitals(hp, maximum, hqHp, hqMax, dead, remaining);
            if (radiationMinute > 0) label.text += "\n<size=18><color=#ffd066>방사능 경고  " + radiationMinute + "분 남음</color></size>";
            WriteCount++;
        }
    }
}
