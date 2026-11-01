using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectMeteor
{
    /// <summary>One pooled slot view. The inventory owns its contents; pointer events only submit slot addresses.</summary>
    public sealed class InventorySlot : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IDropHandler
    {
        InventoryController owner;
        Image background;
        ItemStack previous;
        ItemDefinition definition;
        string previousName;
        Sprite previousIcon;
        bool hasKey, previousSelected, previousInteractive;
        public SlotRef Address { get; private set; }
        public RectTransform Rect => (RectTransform)transform;
        public Image Icon { get; private set; }
        public Text CountText { get; private set; }
        public Text NameText { get; private set; }
        public Text KeyText { get; private set; }
        public int TextWriteCount { get; private set; }

        public void Init(InventoryController controller, SlotRef address, int key)
        {
            owner = controller; Address = address; background = GetComponent<Image>();
            RectTransform icon = UiKit.Panel(transform, "Icon", new Vector2(.5f, 1f), new Vector2(.5f, 1f), new Vector2(0, -13), new Vector2(32, 32), Color.white);
            Icon = icon.GetComponent<Image>();
            KeyText = UiKit.Label(transform, "Key", 11, TextAnchor.UpperLeft, UiKit.Dim, 4, 2, 20, 15);
            KeyText.text = key > 0 ? key.ToString() : string.Empty;
            CountText = UiKit.Label(transform, "Count", 15, TextAnchor.UpperRight, Color.white, 24, 2, 36, 19);
            NameText = UiKit.Label(transform, "Name", 11, TextAnchor.MiddleCenter, UiKit.TextMain, 2, 47, 60, 15);
        }
        public void SetAddress(SlotRef address) { if (Address == address) return; Address = address; hasKey = false; }
        public void Refresh(InventoryState inventory, bool selected, bool interactive)
        {
            ItemStack stack = inventory.GetSlot(Address);
            ItemDefinition item = stack.IsEmpty ? null : inventory.GetDefinition(stack.Id);
            string name = item != null ? item.name : string.Empty;
            Sprite sprite = item != null ? item.icon : null;
            if (!hasKey || stack != previous || item != definition || name != previousName || sprite != previousIcon)
            {
                CountText.text = !stack.IsEmpty && stack.Count > 1 ? stack.Count.ToString() : string.Empty;
                NameText.text = name;
                Icon.enabled = !stack.IsEmpty; Icon.sprite = sprite;
                Icon.color = sprite != null ? Color.white : FallbackColor(stack.Id);
                previous = stack; definition = item; previousName = name; previousIcon = sprite; TextWriteCount++;
            }
            if (!hasKey || selected != previousSelected)
                background.color = selected ? new Color(.13f, .4f, .46f, .98f) : new Color(.045f, .09f, .13f, .96f);
            if (!hasKey || interactive != previousInteractive) background.raycastTarget = interactive;
            previousSelected = selected; previousInteractive = interactive; hasKey = true;
        }
        static Color FallbackColor(ItemId id)
        {
            switch (id)
            {
                case ItemId.Pistol: return new Color(.65f, .7f, .75f);
                case ItemId.GatherTool: return new Color(.85f, .62f, .3f);
                case ItemId.Wood: return new Color(.45f, .7f, .3f);
                case ItemId.Ore: return new Color(.4f, .7f, .9f);
                default: return Color.clear;
            }
        }
        public void OnPointerClick(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left || !owner.IsOpen) return;
            if (GameInput.ShiftHeld) owner.QuickMove(Address);
            else if (Address.Area == InventoryArea.Hotbar) owner.SelectHotbar(Address.Index);
        }
        public void OnBeginDrag(PointerEventData data)
        { if (data.button == PointerEventData.InputButton.Left && owner.BeginDrag(Address)) owner.DragTo(data.position); }
        public void OnDrag(PointerEventData data) => owner.DragTo(data.position);
        public void OnDrop(PointerEventData data)
        { if (data.button == PointerEventData.InputButton.Left) owner.DropOn(Address); }
        public void OnEndDrag(PointerEventData data) => owner.CancelDrag();
    }
}
