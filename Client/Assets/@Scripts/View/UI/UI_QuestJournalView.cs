using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Incheol.View.UI
{
    /// <summary>퀘스트 창의 한 항목.</summary>
    public readonly struct QuestJournalEntry
    {
        public readonly string QuestId;
        public readonly string Title;
        public readonly string Detail;

        public QuestJournalEntry(string questId, string title, string detail)
        {
            QuestId = questId;
            Title = title;
            Detail = detail;
        }
    }

    /// <summary>
    /// Q키 퀘스트 창. 왼쪽 목록에서 고른 퀘스트의 내용을 오른쪽에 보여준다. 닫기 버튼이나 Esc로 닫으며,
    /// 열려 있어도 이동은 막지 않는다(인벤토리/스킬 트리와 같다). 내용은 QuestPresenter가 만든다.
    /// </summary>
    public class UI_QuestJournalView : MonoBehaviour
    {
        private static readonly Color SelectedColor = new(0.12f, 0.38f, 0.62f, 0.95f);
        private static readonly Color IdleColor = new(0.18f, 0.24f, 0.35f, 0.95f);

        [Tooltip("켜고 끌 시각 요소의 루트. 이 컴포넌트가 붙은 오브젝트와 달라야 한다.")]
        [SerializeField] private GameObject root;
        [SerializeField] private Button activeTab;
        [SerializeField] private Button availableTab;
        [SerializeField] private Button closeButton;
        [SerializeField] private RectTransform listContent;
        [Tooltip("listContent 안에 두는 꺼진 버튼. 필요한 만큼 복제해 쓴다.")]
        [SerializeField] private Button rowTemplate;
        [SerializeField] private TextMeshProUGUI detailText;

        private readonly List<Button> rows = new();
        private IReadOnlyList<QuestJournalEntry> active = new List<QuestJournalEntry>();
        private IReadOnlyList<QuestJournalEntry> available = new List<QuestJournalEntry>();
        private bool showingAvailable;
        private string selectedId;
        private string shownSignature;

        public bool IsVisible => root.activeSelf;

        private void Awake()
        {
            root.SetActive(false);
            activeTab.onClick.AddListener(() => SelectTab(false));
            availableTab.onClick.AddListener(() => SelectTab(true));
            closeButton.onClick.AddListener(Hide);
        }

        private void Update()
        {
            if (IsVisible && Input.GetKeyDown(KeyCode.Escape))
            {
                Hide();
            }
        }

        public void Show()
        {
            shownSignature = null;
            root.SetActive(true);
        }

        public void Hide()
        {
            root.SetActive(false);
        }

        /// <summary>목록을 바꾼다. 내용이 그대로면 다시 그리지 않는다.</summary>
        public void SetEntries(IReadOnlyList<QuestJournalEntry> activeEntries, IReadOnlyList<QuestJournalEntry> availableEntries)
        {
            active = activeEntries;
            available = availableEntries;
            Redraw();
        }

        private void SelectTab(bool availableSelected)
        {
            showingAvailable = availableSelected;
            ClearUiSelection();
            Redraw();
        }

        private void SelectRow(int index)
        {
            IReadOnlyList<QuestJournalEntry> entries = showingAvailable ? available : active;
            if (index < entries.Count)
            {
                selectedId = entries[index].QuestId;
            }

            ClearUiSelection();
            Redraw();
        }

        // 누른 버튼이 선택된 채로 남으면 Space(대쉬)가 그 버튼을 다시 누른다.
        private static void ClearUiSelection()
        {
            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
        }

        private void Redraw()
        {
            IReadOnlyList<QuestJournalEntry> entries = showingAvailable ? available : active;
            if (entries.All(entry => entry.QuestId != selectedId))
            {
                selectedId = entries.Count > 0 ? entries[0].QuestId : null;
            }

            string signature = $"{showingAvailable}|{selectedId}|{active.Count}|{available.Count}|"
                + string.Join("|", entries.Select(entry => entry.QuestId + entry.Title + entry.Detail));
            if (signature == shownSignature)
            {
                return;
            }

            shownSignature = signature;
            SetTab(activeTab, $"진행 중 ({active.Count})", !showingAvailable);
            SetTab(availableTab, $"수락 가능 ({available.Count})", showingAvailable);

            while (rows.Count < entries.Count)
            {
                int index = rows.Count;
                Button row = Instantiate(rowTemplate, listContent);
                row.onClick.AddListener(() => SelectRow(index));
                rows.Add(row);
            }

            string detail = showingAvailable ? "지금 받을 수 있는 퀘스트가 없습니다." : "진행 중인 퀘스트가 없습니다.";
            for (int i = 0; i < rows.Count; i++)
            {
                bool used = i < entries.Count;
                rows[i].gameObject.SetActive(used);
                if (!used)
                {
                    continue;
                }

                bool selected = entries[i].QuestId == selectedId;
                rows[i].GetComponentInChildren<TextMeshProUGUI>(true).text = entries[i].Title;
                rows[i].image.color = selected ? SelectedColor : IdleColor;
                if (selected)
                {
                    detail = entries[i].Detail;
                }
            }

            detailText.text = detail;
        }

        private static void SetTab(Button tab, string label, bool selected)
        {
            tab.GetComponentInChildren<TextMeshProUGUI>(true).text = label;
            tab.image.color = selected ? SelectedColor : IdleColor;
        }
    }
}
