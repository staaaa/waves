using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace OceanFFT
{
    public class OceanUIClickArea : MonoBehaviour, IPointerClickHandler
    {
        public Action<Vector2> Clicked;

        public void OnPointerClick(PointerEventData eventData)
        {
            RectTransform rt = transform as RectTransform;
            if (rt == null)
                return;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, eventData.position, eventData.pressEventCamera, out Vector2 local))
                return;

            Rect r = rt.rect;
            if (r.width <= 0f || r.height <= 0f)
                return;

            Vector2 uv = new Vector2((local.x - r.xMin) / r.width, (local.y - r.yMin) / r.height);
            Clicked?.Invoke(uv);
        }
    }
}
