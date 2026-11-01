using UnityEngine;
using UnityEngine.UI;

namespace ProjectMeteor
{
    /// <summary>Fixed-size slot views under the real HUD canvas; fixture-only storage expansion never creates extra UI.</summary>
    public sealed class InventoryView
    {
        readonly InventoryController owner;
        readonly CanvasGroup hotbarGroup;
        readonly InventorySlot[] hotbar, storage;
        readonly RectTransform ghost;
        readonly Image ghostIcon;
        readonly Text ghostName;
        readonly GameObject veil;
        readonly Text title;
        readonly Text pageLabel;
        readonly GameObject previousPageButton, nextPageButton;
        InventoryState displayed;
        bool disposed;
        int displayedPage = -1, storagePage, displayedStoragePage = -1, displayedStorageLimit = -1;
        public Canvas Canvas { get; }
        public RectTransform HotbarRect { get; }
        public RectTransform StorageRect { get; }
        public bool IsAlive => !disposed && Canvas != null && HotbarRect != null && StorageRect != null && ghost != null;
        public bool GhostVisible => !disposed && ghost != null && ghost.gameObject.activeSelf;
        public int StoragePage => storagePage;
        public int SlotViewCount => hotbar.Length + storage.Length;
        public int TextWriteCount
        {
            get { int result = 0; foreach (InventorySlot slot in hotbar) if (slot != null) result += slot.TextWriteCount; foreach (InventorySlot slot in storage) if (slot != null) result += slot.TextWriteCount; return result; }
        }
        public InventoryView(InventoryController controller, Canvas canvas, InventoryState inventory)
        {
            owner = controller; Canvas = canvas;
            if (canvas.GetComponent<GraphicRaycaster>() == null) canvas.gameObject.AddComponent<GraphicRaycaster>();
            HotbarRect = UiKit.Panel(canvas.transform, "Hotbar", HudLayout.Hotbar, UiKit.PanelColor);
            hotbarGroup = HotbarRect.gameObject.AddComponent<CanvasGroup>();
            hotbar = new InventorySlot[Mathf.Min(HudLayout.HotbarViewSlots, inventory.HotbarCount)];
            for (int i = 0; i < hotbar.Length; i++) hotbar[i] = MakeSlot(HotbarRect, new SlotRef(InventoryArea.Hotbar, i), i + 1, 12 + i * 72, 12);
            RectTransform shade = UiKit.Panel(canvas.transform, "InventoryVeil", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, new Color(0, 0, 0, .25f));
            shade.anchorMax = Vector2.one; shade.offsetMax = Vector2.zero;
            shade.GetComponent<Image>().raycastTarget = true; veil = shade.gameObject;
            // Keep the hotbar above the blocking veil so it remains a real drag/drop destination.
            HotbarRect.SetAsLastSibling();
            StorageRect = UiKit.Panel(canvas.transform, "Inventory", HudLayout.Inventory, new Color(.02f, .05f, .09f, .98f));
            StorageRect.GetComponent<Image>().raycastTarget = true;
            title = UiKit.Label(StorageRect, "Title", 23, TextAnchor.MiddleLeft, UiKit.Accent, 24, 8, 340, 32);
            title.text = "가방  [I / Esc] 닫기";
            previousPageButton = PageButton("PreviousPage", 368, PreviousPage);
            pageLabel = UiKit.Label(StorageRect, "Page", 14, TextAnchor.MiddleCenter, UiKit.TextMain, 403, 8, 54, 32);
            nextPageButton = PageButton("NextPage", 460, NextPage);
            UiKit.Label(StorageRect, "Hint", 15, TextAnchor.MiddleCenter, UiKit.Dim, 12, 405, 496, 26).text = "드래그: 이동·교환   Shift 클릭: 가방 ↔ 핫바";
            storage = new InventorySlot[Mathf.Min(HudLayout.StorageViewSlots, Mathf.Min(inventory.StorageCount, owner.ConfiguredStorageSlots))];
            for (int i = 0; i < storage.Length; i++) storage[i] = MakeSlot(StorageRect, new SlotRef(InventoryArea.Storage, i), 0, 48 + i % 6 * 72, 48 + i / 6 * 72);
            ghost = UiKit.Panel(canvas.transform, "InventoryDragGhost", Vector2.zero, new Vector2(.5f, .5f), Vector2.zero, new Vector2(64, 64), new Color(.08f, .2f, .25f, .9f));
            ghost.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            RectTransform image = UiKit.Panel(ghost, "Icon", Vector2.one * .5f, Vector2.one * .5f, new Vector2(0, 6), new Vector2(34, 34), Color.white);
            ghostIcon = image.GetComponent<Image>();
            ghostName = UiKit.Label(ghost, "Name", 11, TextAnchor.MiddleCenter, UiKit.TextMain, 0, 46, 64, 17);
            ghost.gameObject.SetActive(false); SetOpen(false);
        }
        InventorySlot MakeSlot(Transform parent, SlotRef address, int key, float x, float y)
        {
            RectTransform rect = UiKit.Panel(parent, address.Area + "Slot" + address.Index, new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, -y), Vector2.one * 64, Color.black);
            InventorySlot slot = rect.gameObject.AddComponent<InventorySlot>(); slot.Init(owner, address, key); return slot;
        }
        public void SetOpen(bool open)
        {
            if (disposed) return;
            if (veil != null) veil.SetActive(open);
            if (StorageRect != null) StorageRect.gameObject.SetActive(open);
            if (!open) HideGhost();
        }
        public void Refresh(InventoryState inventory, bool open, bool enabled)
        {
            if (!IsAlive || inventory == null || owner == null) return;
            int limit = Mathf.Min(inventory.StorageCount, owner.ConfiguredStorageSlots);
            int pageCount = Mathf.Max(1, (limit + HudLayout.StorageViewSlots - 1) / HudLayout.StorageViewSlots);
            storagePage = Mathf.Clamp(storagePage, 0, pageCount - 1);
            if (inventory != displayed || storagePage != displayedStoragePage || limit != displayedStorageLimit)
            {
                for (int i = 0; i < storage.Length; i++)
                {
                    if (storage[i] == null) continue;
                    int index = storagePage * HudLayout.StorageViewSlots + i;
                    bool exists = index < limit; storage[i].gameObject.SetActive(exists);
                    if (exists) storage[i].SetAddress(new SlotRef(InventoryArea.Storage, index));
                }
                if (previousPageButton != null) previousPageButton.SetActive(pageCount > 1);
                if (nextPageButton != null) nextPageButton.SetActive(pageCount > 1);
                if (pageLabel != null) pageLabel.text = pageCount > 1 ? (storagePage + 1) + "/" + pageCount : string.Empty;
                displayedStoragePage = storagePage; displayedStorageLimit = limit;
            }
            int page = inventory.SelectedIndex / HudLayout.HotbarViewSlots;
            if (inventory != displayed || page != displayedPage)
            {
                for (int i = 0; i < hotbar.Length; i++)
                {
                    if (hotbar[i] == null) continue;
                    int index = page * HudLayout.HotbarViewSlots + i;
                    bool exists = index < inventory.HotbarCount;
                    hotbar[i].gameObject.SetActive(exists);
                    if (exists) hotbar[i].SetAddress(new SlotRef(InventoryArea.Hotbar, index));
                }
                displayed = inventory; displayedPage = page;
            }
            if (hotbarGroup != null) hotbarGroup.alpha = enabled ? 1f : .4f;
            foreach (InventorySlot slot in hotbar) if (slot != null && slot.gameObject.activeSelf) slot.Refresh(inventory, slot.Address.Index == inventory.SelectedIndex, open && enabled);
            foreach (InventorySlot slot in storage) if (slot != null && slot.gameObject.activeSelf) slot.Refresh(inventory, false, open && enabled);
        }
        GameObject PageButton(string name, float x, UnityEngine.Events.UnityAction action)
        {
            RectTransform rect = UiKit.Panel(StorageRect, name, new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, -10), new Vector2(32, 28), new Color(.12f, .25f, .3f));
            Image image = rect.GetComponent<Image>(); image.raycastTarget = true;
            Button button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image; button.onClick.AddListener(action);
            UiKit.Label(rect, "Text", 16, TextAnchor.MiddleCenter, UiKit.TextMain, 0, 0, 32, 28).text = name == "PreviousPage" ? "<" : ">";
            return rect.gameObject;
        }
        void PreviousPage() => SetStoragePage(storagePage - 1);
        void NextPage() => SetStoragePage(storagePage + 1);
        public void SetStoragePage(int page) { if (!IsAlive || owner == null) return; owner.CancelDrag(); storagePage = page; owner.RefreshNow(); }
        public InventorySlot SlotAt(SlotRef address)
        {
            if (!IsAlive) return null;
            InventorySlot[] slots = address.Area == InventoryArea.Hotbar ? hotbar : storage;
            foreach (InventorySlot slot in slots) if (slot != null && slot.Address == address && slot.gameObject.activeSelf) return slot;
            return null;
        }
        public void ShowGhost(ItemDefinition definition)
        {
            if (!IsAlive || ghostIcon == null || ghostName == null) return;
            ghostIcon.sprite = definition != null ? definition.icon : null;
            ghostName.text = definition != null ? definition.name : string.Empty;
            ghost.gameObject.SetActive(true); ghost.SetAsLastSibling();
        }
        public void DragTo(Vector2 screenPosition)
        {
            if (!IsAlive) return;
            Camera eventCamera = Canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : Canvas.worldCamera;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)Canvas.transform, screenPosition, eventCamera, out Vector2 local))
                ghost.anchoredPosition = local - ((RectTransform)Canvas.transform).rect.min;
        }
        public void HideGhost() { if (ghost != null) ghost.gameObject.SetActive(false); }
        public void Destroy()
        {
            if (disposed) return;
            HideGhost(); disposed = true;
            if (HotbarRect != null) Object.Destroy(HotbarRect.gameObject);
            if (StorageRect != null) Object.Destroy(StorageRect.gameObject);
            if (veil != null) Object.Destroy(veil);
            if (ghost != null) Object.Destroy(ghost.gameObject);
        }
    }
}
