using System;
using UnityEngine;

namespace ProjectMeteor
{
    public enum MapStrikeMode { Off, Pick, Preview, FriendlyWarning }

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
        public MapStrikeMode StrikeMode { get; private set; }
        public NukeSilo SelectedSilo { get; private set; }
        public CelestialBody StrikeBody { get; private set; }
        public Vector3 StrikeDirection { get; private set; }
        public string StrikeInfo { get; private set; }

        // 9차 2단계: 샌드박스(F7)가 소환 위치를 고르게 하는 한 점 선택 모드. 핵 선택 모드(StrikeMode)와 서로 배타다(시작할 때 끄고, 선택 중에는 켜지 못한다).
        Action<CelestialBody, Vector3> pickCallback;
        Action pickCancelled;
        public const string PickHelp = "소환 위치를 클릭하세요 · 우클릭 / Esc / M: 취소";
        public bool IsPicking => pickCallback != null;

        /// <summary>
        /// 지도를 열고 한 점을 고르게 한다. 지도 위를 클릭하면 onPicked(천체, 천체 로컬 방향)를 부르고 지도를 닫는다.
        /// 우클릭 · Esc · M · F10 · 게임 오버로 지도가 닫히면 onCancelled 를 부른다. 지도를 열 수 없거나 이미 열려 있으면 false (아무것도 부르지 않는다).
        /// </summary>
        public bool BeginPick(Action<CelestialBody, Vector3> onPicked, Action onCancelled)
        {
            if (onPicked == null || pickCallback != null || IsOpen) return false;
            Open();
            if (!IsOpen) return false;
            ResetStrike(MapStrikeMode.Off);
            pickCallback = onPicked; pickCancelled = onCancelled;
            view?.ShowNotice(PickHelp, 3600f);
            RefreshNow();
            return true;
        }

        /// <summary>선택 모드에서 고른 점을 처리한다(지도 클릭이 부르고 시험도 부른다): 지도를 닫은 뒤 선택 콜백을 부른다.</summary>
        public bool ChoosePoint(CelestialBody body, Vector3 local)
        {
            if (pickCallback == null || body == null) return false;
            Action<CelestialBody, Vector3> callback = pickCallback;
            ClearPick();
            Close();
            callback(body, local.normalized);
            return true;
        }

        void ClearPick()
        {
            pickCallback = null; pickCancelled = null;
            view?.ShowNotice(string.Empty, 0f);
        }

        void CancelPick()
        {
            if (pickCallback == null) return;
            Action cancelled = pickCancelled;
            ClearPick();
            cancelled?.Invoke();
        }

        void ResetStrike(MapStrikeMode mode)
        {
            StrikeMode = mode;
            SelectedSilo = null;
            StrikeBody = null;
            StrikeDirection = Vector3.zero;
            StrikeInfo = mode == MapStrikeMode.Pick ? "행성 표면을 클릭하세요." : string.Empty;
        }
        public void ToggleStrike()
        {
            if (!IsOpen || IsPicking) return;
            gm.ConsumeUiInput();
            ResetStrike(StrikeMode == MapStrikeMode.Off ? MapStrikeMode.Pick : MapStrikeMode.Off);
            RefreshNow();
        }
        bool PickStrike(CelestialBody body, Vector3 local)
        {
            ResetStrike(MapStrikeMode.Pick);
            if (body != gm.Planet) { StrikeInfo = "행성 표면을 선택하세요."; RefreshNow(); return false; }
            double best = double.PositiveInfinity;
            string unavailable = "발사할 핵 사일로가 없습니다.";
            for (int i = 0; i < Building.All.Count; i++)
            {
                if (!(Building.All[i] is NukeSilo silo) || silo == null || silo.IsDestroyed) continue;
                if (!silo.CanOrderStrike(body, local, out string reason)) { unavailable = reason; continue; }
                double distance = LaunchDistance(silo, body, local);
                if (distance < best || distance == best && (SelectedSilo == null || silo.NodeId < SelectedSilo.NodeId))
                { best = distance; SelectedSilo = silo; }
            }
            if (SelectedSilo == null) { StrikeInfo = unavailable; RefreshNow(); return false; }
            StrikeBody = body; StrikeDirection = local.normalized; StrikeMode = MapStrikeMode.Preview;
            Vector3 localNorth = body.transform.InverseTransformDirection(gm.Planet.Axis);
            Vector2 coords = MapMath.LatitudeLongitude(StrikeDirection, localNorth);
            StrikeInfo = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "위도 {0:F2}°\n경도 {1:F2}°\n사일로 거리 {2:F0} m\n예상 비행 {3:F1}초", coords.x, coords.y, best,
                SelectedSilo.FlightSecondsTo(body, StrikeDirection));
            RefreshNow(); return true;
        }
        static double LaunchDistance(NukeSilo silo, CelestialBody body, Vector3 local)
        {
            if (silo.Body == body)
                return MapMath.SurfaceDistance(body.transform.InverseTransformPoint(silo.transform.position), local, body.Radius);
            return (DVec3.From(silo.transform.position) - MapMath.SurfacePoint(body.CenterExact, body.transform.rotation, body.Radius, local)).Length;
        }
        public bool ConfirmStrike()
        {
            if (!IsOpen || !Available || (StrikeMode != MapStrikeMode.Preview && StrikeMode != MapStrikeMode.FriendlyWarning)) return false;
            gm.ConsumeUiInput();
            string reason = "선택한 사일로가 없어졌습니다. 목표를 다시 선택하세요.";
            if (SelectedSilo != null && SelectedSilo.CanOrderStrike(StrikeBody, StrikeDirection, out reason))
            {
                if (StrikeMode != MapStrikeMode.FriendlyWarning &&
                    NuclearImpact.HasFriendlyBuilding(StrikeBody, StrikeDirection, gm.Config.nuke.blastRadius))
                {
                    StrikeMode = MapStrikeMode.FriendlyWarning;
                    StrikeInfo += "\n아군 건물이 파괴됩니다!";
                    RefreshNow(); return false;
                }
                if (SelectedSilo.TryOrderStrike(StrikeBody, StrikeDirection, out reason))
                { ResetStrike(MapStrikeMode.Off); RefreshNow(); return true; }
            }
            ResetStrike(MapStrikeMode.Pick); StrikeInfo = reason;
            RefreshNow(); return false;
        }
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
            ResetStrike(MapStrikeMode.Off);
            if (gm == null) return;
            gm.ModalOpen = false; gm.ConsumeUiInput();
            if (Available && previousLock == CursorLockMode.Locked) gm.LockCursor();
            else if (Available) { gm.CursorControl.LockState = previousLock; gm.CursorControl.Visible = previousVisible; }
            else gm.UnlockCursor();
            CancelPick(); // 샌드박스 위치 선택 중에 닫혔다면 취소 콜백(패널이 돌아온다). 지도가 완전히 닫힌 뒤에 부른다.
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
            if (!IsOpen || view == null) return false;
            if (!view.TryPick(screenPoint, out CelestialBody body, out Vector3 local))
            {
                if (StrikeMode != MapStrikeMode.Off) { ResetStrike(MapStrikeMode.Pick); RefreshNow(); }
                return false;
            }
            gm.ConsumeUiInput(); releaseRequired = true;
            if (pickCallback != null) return ChoosePoint(body, local);
            if (StrikeMode != MapStrikeMode.Off) return PickStrike(body, local);
            bool result = gm.MapMarkers.TryAdd(body, local, out _, out int evicted);
            // 7차 5단계: 상한(기본 50)이면 가장 오래된 표식이 지워졌다고 지도 안내 줄에 알린다 (지도가 열려 있으면 HUD 알림 칸은 숨는다)
            if (result && evicted != 0) view.ShowNotice("표식은 최대 " + gm.MapMarkers.Capacity + "개입니다 - 가장 오래된 #" + evicted + " 표식을 지웠습니다", 4f);
            RefreshNow(); return result;
        }
        public bool DeleteAt(Vector2 screenPoint)
        {
            if (!IsOpen || view == null) return false;
            gm.ConsumeUiInput(); releaseRequired |= GameInput.FireHeld;
            if (IsPicking) { Close(); return true; } // 샌드박스 위치 선택 중 우클릭: 선택을 취소하고 지도를 닫는다
            if (StrikeMode != MapStrikeMode.Off)
            { ResetStrike(MapStrikeMode.Off); RefreshNow(); return true; }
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
