using System;
using UnityEngine;

namespace ProjectMeteor
{
    [DefaultExecutionOrder(25)]
    public sealed class MapController : MonoBehaviour
    {
        GameManager gm;
        MapView view;
        bool releaseRequired, failureLogged;
        CursorLockMode previousLock;
        bool previousVisible;
        public bool IsOpen { get; private set; }
        /// <summary>지도 UI를 만들지 못해 꺼진 상태 (7차 1단계). 오류는 한 번만 남기고 HUD의 나머지는 그대로 만들어진다. 이 상태에서는 지도 키가 아무 일도 하지 않는다 (창 없이 모달 상태에 갇히지 않는다)</summary>
        public bool Failed { get; private set; }
        public bool BlocksToolAction => IsOpen || releaseRequired && GameInput.FireHeld;
        public Canvas Canvas => view != null && view.IsAlive ? view.Canvas : null;
        public RectTransform MapRect => view != null && view.IsAlive ? view.Rect : null;
        public MapView View => view;
        public void Init(GameManager manager) => gm = manager;
        bool Available => !Failed && isActiveAndEnabled && gm != null && gm.State == GameState.Playing && gm.Player != null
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
            view?.Dispose(); view = null;
            try { view = new MapView(gm, this, canvas); }
            catch (Exception e)
            {
                // 지도 하나가 HUD 전체를 깨지 않게 한다 (출시 플레이어에서 지도 재질을 못 찾아 HudView.BuildUi 가 통째로 멈췄던 H1). 지도만 끄고 오류는 한 번만 남긴다.
                Failed = true;
                if (IsOpen) Close();
                if (!failureLogged)
                {
                    failureLogged = true;
                    Debug.LogError("[Map] 지도 UI를 만들지 못해 지도만 끕니다 (HUD의 나머지는 그대로 만듭니다): " + e);
                }
                return;
            }
            Failed = false;
            view.SetOpen(IsOpen); RefreshNow();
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
            bool result = gm.MapMarkers.TryAdd(body, local, out _, out int evicted);
            // 7차 5단계: 상한(기본 50)이면 가장 오래된 표식이 지워졌다고 지도 안내 줄에 알린다 (지도가 열려 있으면 HUD 알림 칸은 숨는다)
            if (result && evicted != 0) view.ShowNotice("표식은 최대 " + gm.MapMarkers.Capacity + "개입니다 - 가장 오래된 #" + evicted + " 표식을 지웠습니다", 4f);
            RefreshNow(); return result;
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
