using UnityEngine;
using UnityEngine.EventSystems;

namespace ProjectMeteor
{
    public sealed class MapPointerSurface : MonoBehaviour, IPointerDownHandler, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {
        MapController owner;
        Vector2 press;
        bool moved;
        public void Init(MapController controller) => owner = controller;
        public void OnPointerDown(PointerEventData data) { press = data.position; moved = false; }
        public void OnBeginDrag(PointerEventData data) { press = data.pressPosition; }
        public void OnDrag(PointerEventData data)
        {
            if (owner == null || data.button != PointerEventData.InputButton.Left) return;
            if (Vector2.Distance(press, data.position) < owner.DragThreshold && !moved) return;
            moved = true; owner.Rotate(data.delta);
        }
        public void OnEndDrag(PointerEventData data) { }
        public void OnPointerClick(PointerEventData data)
        {
            if (owner == null || moved || Vector2.Distance(press, data.position) > owner.DragThreshold) return;
            if (data.button == PointerEventData.InputButton.Left) owner.AddAt(data.position);
            else if (data.button == PointerEventData.InputButton.Right) owner.DeleteAt(data.position);
        }
        public void OnScroll(PointerEventData data) { if (owner != null) owner.Zoom(data.scrollDelta.y, data.position); }
    }
}
