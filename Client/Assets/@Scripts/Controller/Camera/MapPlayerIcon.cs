using UnityEngine;
using UnityEngine.UI;

namespace Incheol.Controller
{
    /// <summary>
    /// 미니맵 RawImage 위에 올리는 아이콘(플레이어/NPC)의 생성과 위치 갱신.
    /// </summary>
    public static class MapPlayerIcon
    {
        /// <summary>
        /// mapView의 자식으로 중앙 기준 아이콘을 만든다.
        /// </summary>
        public static RectTransform Create(RawImage mapView, string name, Sprite sprite, Vector2 size)
        {
            GameObject iconObject = new GameObject(name, typeof(RectTransform));
            iconObject.transform.SetParent(mapView.rectTransform, false);

            Image iconImage = iconObject.AddComponent<Image>();
            iconImage.sprite = sprite;
            iconImage.raycastTarget = false;

            RectTransform iconRect = iconObject.GetComponent<RectTransform>();
            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            iconRect.pivot = new Vector2(0.5f, 0.5f);
            iconRect.sizeDelta = size;
            return iconRect;
        }

        /// <summary>
        /// worldPosition을 mapCamera의 뷰포트 좌표로 투영해 mapView 위의 아이콘 위치를 맞춘다.
        /// </summary>
        public static void Place(RectTransform icon, RawImage mapView, Camera mapCamera, Vector3 worldPosition)
        {
            Vector3 viewportPoint = mapCamera.WorldToViewportPoint(worldPosition);
            Rect rect = mapView.rectTransform.rect;

            icon.anchoredPosition = new Vector2(
                (viewportPoint.x - 0.5f) * rect.width,
                (viewportPoint.y - 0.5f) * rect.height);
        }

        /// <summary>
        /// Place와 같되, 지도 범위를 벗어나면 중심에서 대상을 향하는 방향을 유지한 채 가장자리에 붙인다.
        /// 아이콘이 잘리지 않도록 크기의 절반만큼 안쪽에 둔다.
        /// </summary>
        public static void PlaceClamped(RectTransform icon, RawImage mapView, Camera mapCamera, Vector3 worldPosition)
        {
            Place(icon, mapView, mapCamera, worldPosition);

            Vector2 offset = icon.anchoredPosition;
            Vector2 limit = (mapView.rectTransform.rect.size - icon.sizeDelta) * 0.5f;
            float overflow = Mathf.Max(Mathf.Abs(offset.x) / limit.x, Mathf.Abs(offset.y) / limit.y);
            if (overflow > 1f)
            {
                icon.anchoredPosition = offset / overflow;
            }
        }
    }
}
