using UnityEngine;
using UnityEngine.EventSystems;

namespace ProjectMeteor
{
    /// <summary>Input/modal adapter. Item contents and selection always come from the current wallet backing.</summary>
    [DefaultExecutionOrder(25)]
    public sealed class InventoryController : MonoBehaviour
    {
        GameManager gm;
        InventoryView view;
        bool releaseRequired, dragging;
        int dragVersion;
        SlotRef dragSource;
        InventoryState dragInventory;
        CursorLockMode previousLock;
        bool previousVisible;
        public bool IsOpen { get; private set; }
        public bool BlocksToolAction => IsOpen || releaseRequired && GameInput.FireHeld;
        public Canvas Canvas => view != null && view.IsAlive ? view.Canvas : null;
        public RectTransform HotbarRect => view != null && view.IsAlive ? view.HotbarRect : null;
        public RectTransform StorageRect => view != null && view.IsAlive ? view.StorageRect : null;
        public InventoryView View => view;
        public bool IsDragging => dragging;
        public int ConfiguredStorageSlots => gm != null && gm.Config.inventory != null ? gm.Config.inventory.storageSlots : HudLayout.StorageViewSlots;
        public void Init(GameManager manager) { gm = manager; }
        bool AliveAndOnFoot => isActiveAndEnabled && gm != null && gm.State == GameState.Playing && gm.Player != null && !gm.Player.IsRiding
            && (gm.PlayerHealth == null || !gm.PlayerHealth.IsDead);
        public bool HandleInput()
        {
            if (!GameInput.FireHeld) releaseRequired = false;
            if (!AliveAndOnFoot) { Close(); return false; }
            if (gm.Settings != null && gm.Settings.IsOpen) return false;
            if (IsOpen)
            {
                if (GameInput.FireHeld) releaseRequired = true;
                if (GameInput.InventoryPressed || GameInput.UnlockCursorPressed || GameInput.SettingsPressed) Close();
                return true;
            }
            if (GameInput.InventoryPressed) { Open(); return IsOpen; }
            if (gm.ModalOpen) return false;
            if (!gm.PlayerControlActive) return false;
            BuildController build = gm.Player.GetComponent<BuildController>();
            if (GameInput.BuildMenuPressed || build != null && build.MenuOpen) return false;
            int key = GameInput.NumberPressed;
            if (key >= 1 && key <= HudLayout.HotbarViewSlots)
                SelectHotbar(gm.Inventory.SelectedIndex / HudLayout.HotbarViewSlots * HudLayout.HotbarViewSlots + key - 1);
            else if (GameInput.Scroll > 0) gm.Inventory.CycleHotbar(-1);
            else if (GameInput.Scroll < 0) gm.Inventory.CycleHotbar(1);
            return false;
        }
        public void Open()
        {
            if (IsOpen || !AliveAndOnFoot || gm.Settings != null && gm.Settings.IsOpen) return;
            gm.MapUi?.Close();
            if(gm.ModalOpen) return;
            previousLock = gm.CursorControl.LockState; previousVisible = gm.CursorControl.Visible;
            IsOpen = true; gm.ModalOpen = true; gm.UnlockCursor(); gm.ConsumeUiInput();
            releaseRequired |= GameInput.FireHeld;
            gm.Player.GetComponent<BuildController>()?.CloseMenu();
            gm.Player.GetComponent<GatheringController>()?.CancelForUi();
            gm.EnsureUiEventSystem();
            if (view != null) view.SetOpen(true);
            RefreshNow();
        }
        public void Close()
        {
            if (!IsOpen) { CancelDrag(); return; }
            releaseRequired |= GameInput.FireHeld;
            IsOpen = false; CancelDrag();
            if (view != null) view.SetOpen(false);
            if (gm == null) return;
            gm.ModalOpen = false; gm.ConsumeUiInput();
            if (AliveAndOnFoot && previousLock == CursorLockMode.Locked) gm.LockCursor();
            else if (AliveAndOnFoot) { gm.CursorControl.LockState = previousLock; gm.CursorControl.Visible = previousVisible; }
            else gm.UnlockCursor();
        }
        public void AttachToHud(Canvas canvas)
        {
            ReleaseDestroyedView();
            if (canvas == null || gm == null || gm.Inventory == null || view != null && view.Canvas == canvas) return;
            view?.Destroy(); view = new InventoryView(this, canvas, gm.Inventory);
            view.SetOpen(IsOpen); RefreshNow();
        }
        void LateUpdate() => RefreshNow();
        public void RefreshNow()
        {
            ReleaseDestroyedView();
            if (gm == null || gm.Inventory == null) return;
            if (IsOpen && !AliveAndOnFoot) Close();
            if (dragging && (gm.Inventory != dragInventory || gm.Inventory.Version != dragVersion)) CancelDrag();
            if (view != null)
            {
                bool shown = gm.State == GameState.Playing;
                if (view.HotbarRect.gameObject.activeSelf != shown) view.HotbarRect.gameObject.SetActive(shown);
                view.Refresh(gm.Inventory, IsOpen, AliveAndOnFoot);
            }
        }
        public bool SelectHotbar(int index)
        {
            if (gm == null || gm.Inventory == null) return false;
            bool result = gm.Inventory.SelectHotbar(index); RefreshNow(); return result;
        }
        public bool TrySelectTool(HeldTool tool)
        {
            if (gm == null || gm.Inventory == null) return false;
            ItemUseKind use = tool == HeldTool.Pistol ? ItemUseKind.Pistol : tool == HeldTool.Gather ? ItemUseKind.Gather : ItemUseKind.None;
            for (int i = 0; i < gm.Inventory.HotbarCount; i++)
            {
                ItemStack stack = gm.Inventory.GetSlot(new SlotRef(InventoryArea.Hotbar, i));
                ItemDefinition definition = stack.IsEmpty ? null : gm.Inventory.GetDefinition(stack.Id);
                if ((definition != null ? definition.useKind : ItemUseKind.None) == use) return SelectHotbar(i);
            }
            return false;
        }
        public bool BeginDrag(SlotRef source)
        {
            if (!IsOpen || !AliveAndOnFoot || !Valid(source) || gm.Inventory.GetSlot(source).IsEmpty) return false;
            dragSource = source; dragInventory = gm.Inventory; dragVersion = gm.Inventory.Version; dragging = true;
            releaseRequired = true; gm.ConsumeUiInput();
            ItemStack item = gm.Inventory.GetSlot(source); view?.ShowGhost(gm.Inventory.GetDefinition(item.Id)); return true;
        }
        public void DragTo(Vector2 position) { if (dragging) view?.DragTo(position); }
        public bool DropOn(SlotRef destination)
        {
            if (!dragging || !IsOpen || !AliveAndOnFoot) { CancelDrag(); return false; }
            bool valid = gm.Inventory == dragInventory && gm.Inventory.Version == dragVersion;
            bool result = valid && gm.Inventory.TryMoveOrMergeOrSwap(dragSource, destination);
            gm.ConsumeUiInput(); CancelDrag(); RefreshNow(); return result;
        }
        public bool QuickMove(SlotRef source)
        {
            if (!IsOpen || !AliveAndOnFoot || !Valid(source)) return false;
            gm.ConsumeUiInput(); releaseRequired |= GameInput.FireHeld;
            bool result = gm.Inventory.TryQuickMove(source); CancelDrag(); RefreshNow(); return result;
        }
        public void CancelDrag() { dragging = false; dragInventory = null; ReleaseDestroyedView(); view?.HideGhost(); }
        void ReleaseDestroyedView()
        {
            if (view == null || view.IsAlive) return;
            view.Destroy(); view = null;
        }
        bool Valid(SlotRef slot) => gm != null && gm.Inventory != null && slot.Index >= 0
            && (slot.Area == InventoryArea.Storage ? slot.Index < gm.Inventory.StorageCount
                : slot.Area == InventoryArea.Hotbar && slot.Index < gm.Inventory.HotbarCount);
        void OnDisable() => Close();
        void OnDestroy() { Close(); view?.Destroy(); view = null; }
    }
}
