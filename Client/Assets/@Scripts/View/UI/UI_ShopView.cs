using System;
using System.Collections.Generic;
using Incheol.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Incheol.View.UI
{
    /// <summary>상점 목록 한 항목의 표시 정보. Data는 ItemDatabaseSO에 없으면 null이다.</summary>
    public readonly struct ShopItemView
    {
        public readonly string ItemId;
        public readonly int Price;
        public readonly ItemData Data;

        public ShopItemView(string itemId, int price, ItemData data)
        {
            ItemId = itemId;
            Price = price;
            Data = data;
        }
    }

    /// <summary>
    /// 상점 창(구입/판매 겸용). 왼쪽 목록에서 고르고 오른쪽에서 수량을 정해 거래한다. Esc나 닫기 버튼으로 닫는다.
    /// 열려 있는 동안 InputBlocker로 이동/공격/단축키를 잠근다. 가격/골드/보유 수량은 받은 값을 그리기만 한다.
    /// </summary>
    public class UI_ShopView : MonoBehaviour
    {
        private static readonly Color RowColor = new Color(0.18f, 0.24f, 0.35f, 0.95f);
        private static readonly Color SelectedRowColor = new Color(0.12f, 0.38f, 0.62f, 0.95f);
        private static readonly Color NormalMessageColor = new Color(0.35f, 0.85f, 1f, 1f);
        private static readonly Color WarningMessageColor = new Color(1f, 0.45f, 0.4f, 1f);

        [Tooltip("켜고 끌 시각 요소의 루트. 이 컴포넌트가 붙은 오브젝트와 달라야 한다.")]
        [SerializeField] private GameObject root;
        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private Button closeButton;

        [Header("List")]
        [SerializeField] private RectTransform listContent;
        [SerializeField] private UI_ShopRow rowTemplate;

        [Header("Detail")]
        [SerializeField] private GameObject detailRoot;
        [SerializeField] private Image detailIcon;
        [SerializeField] private TextMeshProUGUI detailName;
        [SerializeField] private TextMeshProUGUI detailType;
        [SerializeField] private TextMeshProUGUI detailEffect;
        [SerializeField] private TextMeshProUGUI detailDescription;
        [SerializeField] private TextMeshProUGUI ownedText;
        [SerializeField] private GameObject quantityRoot;
        [SerializeField] private Button minusButton;
        [SerializeField] private Button plusButton;
        [SerializeField] private TextMeshProUGUI quantityText;
        [SerializeField] private TextMeshProUGUI totalText;
        [SerializeField] private Button tradeButton;
        [SerializeField] private TextMeshProUGUI tradeButtonText;

        [Header("Footer")]
        [SerializeField] private TextMeshProUGUI goldText;
        [SerializeField] private TextMeshProUGUI messageText;

        private readonly List<ShopItemView> items = new();
        private readonly List<UI_ShopRow> rows = new();

        private Func<string, int> ownedCount;
        private Func<ItemData, string> effectLine;
        private long gold;
        private int selected = -1;
        private int quantity = 1;
        private int openedFrame;
        private bool pending;
        private bool closeRequested;
        private bool selling;

        /// <summary>구입/판매 버튼을 눌렀다(itemId, 수량).</summary>
        public event Action<string, int> TradeRequested;

        /// <summary>창이 닫혔다.</summary>
        public event Action Closed;

        public bool IsOpen { get; private set; }

        private void Awake()
        {
            closeButton.onClick.AddListener(() => closeRequested = true);
            minusButton.onClick.AddListener(() => ChangeQuantity(-1));
            plusButton.onClick.AddListener(() => ChangeQuantity(1));
            tradeButton.onClick.AddListener(RequestTrade);
            rowTemplate.gameObject.SetActive(false);
            root.SetActive(false);
        }

        private void OnDisable()
        {
            InputBlocker.SetBlocked(this, false);
        }

        /// <summary>목록을 받기 전의 빈 상점 창을 연다.</summary>
        public void Open(string shopName, bool isSelling)
        {
            selling = isSelling;
            titleText.text = $"{shopName} · {(selling ? "판매" : "구입")}";
            tradeButtonText.text = selling ? "판매" : "구입";
            ClearRows();
            pending = false;
            closeRequested = false;
            openedFrame = Time.frameCount;
            IsOpen = true;
            root.SetActive(true);
            detailRoot.SetActive(false);
            goldText.text = string.Empty;
            ShowMessage("목록을 불러오는 중...");
            InputBlocker.SetBlocked(this, true);
        }

        /// <summary>목록을 다시 채운다. 고르고 있던 물건이 남아 있으면 그대로 두고, 없어졌으면 같은 자리를 고른다.</summary>
        public void SetItems(IReadOnlyList<ShopItemView> newItems, Func<string, int> ownedCountLookup, Func<ItemData, string> effectLineBuilder)
        {
            int previousIndex = selected;
            string previousId = selected >= 0 && selected < items.Count ? items[selected].ItemId : null;
            ClearRows();
            ownedCount = ownedCountLookup;
            effectLine = effectLineBuilder;
            items.AddRange(newItems);

            for (int i = 0; i < items.Count; i++)
            {
                ShopItemView item = items[i];
                UI_ShopRow row = Instantiate(rowTemplate, listContent);
                row.gameObject.SetActive(true);
                row.icon.sprite = item.Data != null ? item.Data.icon : null;
                row.icon.enabled = row.icon.sprite != null;
                row.nameText.text = ItemDetailTextBuilder.BuildTitle(item.Data, item.ItemId);
                row.priceText.text = $"{item.Price:N0} G";

                int index = i;
                row.button.onClick.AddListener(() => Select(index));
                rows.Add(row);
            }

            int keep = items.FindIndex(item => item.ItemId == previousId);
            if (keep < 0 && items.Count > 0)
            {
                keep = Mathf.Clamp(previousIndex, 0, items.Count - 1);
            }

            Select(keep);
        }

        public bool HasItems => items.Count > 0;

        /// <summary>보유 골드가 바뀌었거나 구매가 반영됐을 때 다시 그린다.</summary>
        public void SetGold(long newGold)
        {
            gold = newGold;
            goldText.text = $"보유 골드  {gold:N0} G";
            RefreshDetail();
        }

        /// <summary>구매 응답을 기다리는 동안 버튼을 잠근다.</summary>
        public void SetPending(bool isPending)
        {
            pending = isPending;
            RefreshDetail();
        }

        public void ShowMessage(string message, bool isWarning = false)
        {
            messageText.text = message;
            messageText.color = isWarning ? WarningMessageColor : NormalMessageColor;
        }

        public void Close()
        {
            if (!IsOpen)
            {
                return;
            }

            IsOpen = false;
            closeRequested = false;
            root.SetActive(false);
            InputBlocker.SetBlocked(this, false);
            Closed?.Invoke();
        }

        private void Update()
        {
            if (IsOpen && Time.frameCount != openedFrame && Input.GetKeyDown(KeyCode.Escape))
            {
                closeRequested = true;
            }
        }

        // 닫는 프레임의 입력이 게임으로 새지 않도록 모든 Update가 끝난 뒤에 잠금을 푼다.
        private void LateUpdate()
        {
            if (closeRequested)
            {
                Close();
            }
        }

        private void ClearRows()
        {
            foreach (UI_ShopRow row in rows)
            {
                Destroy(row.gameObject);
            }

            rows.Clear();
            items.Clear();
            selected = -1;
        }

        private void Select(int index)
        {
            selected = index;
            quantity = 1;

            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].background.color = i == selected ? SelectedRowColor : RowColor;
            }

            RefreshDetail();
        }

        private void ChangeQuantity(int delta)
        {
            quantity += delta;
            RefreshDetail();
        }

        private void RefreshDetail()
        {
            bool hasSelection = selected >= 0 && selected < items.Count;
            detailRoot.SetActive(hasSelection);
            if (!hasSelection)
            {
                return;
            }

            ShopItemView item = items[selected];
            ItemData data = item.Data;
            int owned = ownedCount(item.ItemId);
            int maxStack = data != null ? data.maxStackCount : 1;
            int max = selling ? ShopPurchaseRules.MaxSellable(owned) : ShopPurchaseRules.MaxBuyable(gold, item.Price, owned, maxStack);
            quantity = Mathf.Clamp(quantity, 1, Mathf.Max(1, max));

            detailIcon.sprite = data != null ? data.icon : null;
            detailIcon.enabled = detailIcon.sprite != null;
            detailName.text = ItemDetailTextBuilder.BuildTitle(data, item.ItemId);
            detailType.text = data != null ? ItemDetailTextBuilder.BuildTypeLabel(data) : string.Empty;
            detailEffect.text = data != null ? effectLine(data) : string.Empty;
            detailDescription.text = data != null ? data.description : string.Empty;
            ownedText.text = $"보유 {owned}";

            // 하나만 가질 수 있는 물건(장비)은 수량 조절이 필요 없다.
            quantityRoot.SetActive(maxStack > 1);
            quantityText.text = quantity.ToString();
            minusButton.interactable = quantity > 1;
            plusButton.interactable = quantity < max;

            string total = $"합계  {(long)item.Price * quantity:N0} G";
            if (!selling && max == 0)
            {
                total = owned >= maxStack ? "이미 가지고 있습니다" : "골드가 부족합니다";
            }

            totalText.text = total;
            tradeButton.interactable = !pending && max > 0;
        }

        private void RequestTrade()
        {
            if (!pending && selected >= 0 && selected < items.Count)
            {
                TradeRequested?.Invoke(items[selected].ItemId, quantity);
            }
        }
    }
}
