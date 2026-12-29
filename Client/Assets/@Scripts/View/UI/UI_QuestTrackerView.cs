using TMPro;
using UnityEngine;

namespace Incheol.View.UI
{
    /// <summary>화면 오른쪽의 진행 중 퀘스트 목록. 내용은 QuestPresenter가 만든다.</summary>
    public class UI_QuestTrackerView : MonoBehaviour
    {
        [Tooltip("켜고 끌 시각 요소의 루트")]
        [SerializeField] private GameObject root;
        [SerializeField] private TextMeshProUGUI listText;

        private string shown;

        public void SetText(string text)
        {
            if (text == shown)
            {
                return;
            }

            shown = text;
            listText.text = text;
            root.SetActive(!string.IsNullOrEmpty(text));
        }
    }
}
