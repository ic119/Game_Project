using Incheol.Utils;
using TMPro;
using UnityEngine;

namespace Incheol.View.UI
{
    /// <summary>NPC 머리 위의 !/? 표시. 카메라를 향해 돌아간다(BillboardRotator).</summary>
    public class UI_QuestMarker : MonoBehaviour
    {
        private static readonly Color HighlightColor = new(1f, 0.82f, 0.2f);
        private static readonly Color IdleColor = new(0.7f, 0.7f, 0.7f);

        private TextMeshPro label;
        private QuestMarker shown;

        public static UI_QuestMarker Create(Transform parent, float height)
        {
            var go = new GameObject("QuestMarker");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.up * height;

            var marker = go.AddComponent<UI_QuestMarker>();
            marker.label = go.AddComponent<TextMeshPro>();
            marker.label.alignment = TextAlignmentOptions.Center;
            marker.label.fontSize = 8f;
            marker.label.fontStyle = FontStyles.Bold;
            marker.label.outlineWidth = 0.25f;
            marker.label.outlineColor = Color.black;
            marker.label.rectTransform.sizeDelta = new Vector2(1f, 1f);
            go.AddComponent<BillboardRotator>();
            go.SetActive(false);
            return marker;
        }

        public void Show(QuestMarker marker)
        {
            if (marker == shown)
            {
                return;
            }

            shown = marker;
            gameObject.SetActive(marker != QuestMarker.None);
            label.text = marker == QuestMarker.Offer ? "!" : "?";
            label.color = marker == QuestMarker.InProgress ? IdleColor : HighlightColor;
        }
    }
}
