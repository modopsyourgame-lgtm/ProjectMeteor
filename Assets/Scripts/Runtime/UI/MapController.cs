using System;
using UnityEngine;

namespace ProjectMeteor
{
    [DefaultExecutionOrder(25)]
    public sealed class MapController : MonoBehaviour
    {
        GameManager gm;
        MapView view;
        bool releaseRequired;
        CursorLockMode previousLock;
        bool previousVisible;
        public bool IsOpen { get; private set; }
        public bool BlocksToolAction => IsOpen || releaseRequired && GameInput.FireHeld;
        public Canvas Canvas => view != null && view.IsAlive ? view.Canvas : null;
        public RectTransform MapRect => view != null && view.IsAlive ? view.Rect : null;
        public MapView View => view;
        public void Init(GameManager manager) => gm = manager;
        bool Available => isActiveAndEnabled && gm != null && gm.State == GameState.Playing && gm.Player != null
            && (gm.PlayerHealth == null || !gm.PlayerHealth.IsDead);
        public bool HandleInput()
        {
            if (!GameInput.FireHeld) releaseRequired = false;
            if (!Available) { Close(); return false; }
            if (gm.Settings != null && gm.Settings.IsOpen) return false;
            if (IsOpen)
            {
                releaseRequired |= GameInput.FireHeld;
                if (GameInput.MapPressed || GameInput.UnlockCursorPressed) Close();
                else if(GameInput.InventoryPressed) return false; // Inventory validates on-foot availability before closing this map.
                return true;
            }
            if (GameInput.MapPressed) { Open(); return IsOpen; }
            return false;
        }
        public void Open()
        {
            if (IsOpen || !Available || gm.Settings != null && gm.Settings.IsOpen) return;
            gm.InventoryUi?.Close();
            if(gm.ModalOpen) return;
            previousLock = gm.CursorControl.LockState; previousVisible = gm.CursorControl.Visible;
            IsOpen = true; gm.ModalOpen = true; releaseRequired |= GameInput.FireHeld;
            gm.UnlockCursor(); gm.ConsumeUiInput(); gm.EnsureUiEventSystem();
            gm.Player.GetComponent<BuildController>()?.CloseMenu();
            gm.Player.GetComponent<GatheringController>()?.CancelForUi();
            view?.SetOpen(true); RefreshNow();
        }
        public void Close()
        {
            if (!IsOpen) return;
            releaseRequired |= GameInput.FireHeld;
            IsOpen = false; ReleaseDeadView(); view?.SetOpen(false);
            if (gm == null) return;
            gm.ModalOpen = false; gm.ConsumeUiInput();
            if (Available && previousLock == CursorLockMode.Locked) gm.LockCursor();
            else if (Available) { gm.CursorControl.LockState = previousLock; gm.CursorControl.Visible = previousVisible; }
            else gm.UnlockCursor();
        }
        public void AttachToHud(Canvas canvas)
        {
            ReleaseDeadView();
            if (gm == null || canvas == null || view != null && view.Canvas == canvas) return;
            view?.Dispose(); view = new MapView(gm, this, canvas); view.SetOpen(IsOpen); RefreshNow();
        }
        void LateUpdate() => RefreshNow();
        public void RefreshNow()
        {
            ReleaseDeadView();
            if (gm == null) return;
            if (IsOpen && !Available) Close();
            if (IsOpen && view != null) view.Refresh();
        }
        void ReleaseDeadView()
        {
            if (view == null || view.IsAlive) return;
            view.Dispose(); view = null;
            if (IsOpen) Close();
        }
        public void Rotate(Vector2 delta) { if (IsOpen) view?.Rotate(delta); }
        public void Zoom(float wheel) { if (IsOpen) view?.Zoom(Mathf.Sign(wheel)); }
        public bool AddAt(Vector2 screenPoint)
        {
            if (!IsOpen || view == null || !view.TryPick(screenPoint, out CelestialBody body, out Vector3 local)) return false;
            gm.ConsumeUiInput(); releaseRequired = true;
            bool result = gm.MapMarkers.TryAdd(body, local, out _); RefreshNow(); return result;
        }
        public bool DeleteAt(Vector2 screenPoint)
        {
            if (!IsOpen || view == null) return false;
            gm.ConsumeUiInput(); releaseRequired |= GameInput.FireHeld;
            bool result = view.DeleteNearest(screenPoint); RefreshNow(); return result;
        }
        public float DragThreshold => gm != null ? Mathf.Max(0, gm.Config.map.dragThresholdPixels) : 0;
        public static double DistanceTo(MapObserver observer, CelestialBody body, Vector3 localDirection)
        {
            if (body == null) return double.NaN;
            if (observer.SurfaceBody == body)
                return MapMath.SurfaceDistance((observer.Position - body.CenterExact).ToVector3(), body.transform.TransformDirection(localDirection), body.Radius);
            return (MapMath.SurfacePoint(body.CenterExact, body.transform.rotation, body.Radius, localDirection) - observer.Position).Length;
        }
        void OnDisable() => Close();
        void OnDestroy() { Close(); view?.Dispose(); view = null; }
    }
}
