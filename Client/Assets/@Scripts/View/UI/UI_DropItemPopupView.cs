using System;
using System.Collections.Generic;
using DG.Tweening;
using Incheol.Modules.Networking;
using Incheol.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace Incheol.View.UI
{
    public class UI_DropItemPopupView : MonoBehaviour
    {
        #region Variable
        [Header("UI 변수")]
        [SerializeField] private RectTransform contentRect;
        [SerializeField] private UI_DropListItemView dropListItemViewPrefab;
        [SerializeField] private GameObject dropItemListContainer;
        [SerializeField] private Button closeButton;

        [Header("골드 표시")]
        [SerializeField] private string goldDisplayName = "골드";
        // 아직 골드용 2D 스프라이트가 없으면 비워둬도 된다(아이콘 없이 이름/수량만 표시된다).
        [SerializeField] private Sprite goldIcon;

        [Header("등장 연출")]
        [Tooltip("획득 줄 하나가 튀어나오는 시간(초)")]
        [SerializeField, Min(0.01f)] private float rowRevealDuration = 0.3f;
        [Tooltip("획득 줄 사이의 등장 간격(초)")]
        [SerializeField, Min(0f)] private float rowRevealInterval = 0.12f;

        // contentRect 아래에 Show()가 런타임에 생성한 아이템 줄 목록. 다음 Show() 호출(또는 Close())에서 정리한다.
        private readonly List<UI_DropListItemView> spawnedItemViews = new();

        // spawnedItemViews 중 전설 아이템 줄(등장 연출에서 한 번 더 강조한다).
        private readonly HashSet<UI_DropListItemView> legendaryItemViews = new();
        #endregion

        #region LifeCycle
        private void Awake()
        {
            if (closeButton != null)
            {
                closeButton.onClick.AddListener(Close);
            }

            if (dropItemListContainer != null)
            {
                dropItemListContainer.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            if (closeButton != null)
            {
                closeButton.onClick.RemoveListener(Close);
            }
        }
        #endregion

        #region Method
        /// <summary>
        /// 몬스터 처치로 획득한 골드/아이템을 contentRect 아래에 다시 그려 팝업을 연다.
        /// 골드만 떨어지고 아이템이 하나도 없어도(_items가 비어 있어도) 골드 줄만으로 팝업을 연다.
        /// _itemLookup(보통 ItemDatabaseManager.Instance.FindById)이 null을 반환하는 아이템은
        /// UI_InventoryView.RefreshInventory와 동일하게 아이콘 없이 itemId 텍스트로 최소 표시한다.
        /// </summary>
        public void Show(int _goldGained, IReadOnlyList<GameLootItemEntry> _items, Func<string, ItemData> _itemLookup)
        {
            int itemCount = _items != null ? _items.Count : 0;
            if (contentRect == null || dropListItemViewPrefab == null || (_goldGained <= 0 && itemCount == 0))
            {
                return;
            }

            ClearItems();

            if (_goldGained > 0)
            {
                UI_DropListItemView goldView = Instantiate(dropListItemViewPrefab, contentRect);
                goldView.SetGold(goldDisplayName, goldIcon, _goldGained);
                spawnedItemViews.Add(goldView);
            }

            for (int i = 0; i < itemCount; i++)
            {
                GameLootItemEntry entry = _items[i];
                ItemData itemData = _itemLookup?.Invoke(entry.ItemId);
                UI_DropListItemView itemView = Instantiate(dropListItemViewPrefab, contentRect);
                itemView.SetItem(itemData != null ? itemData.itemName : entry.ItemId, itemData?.icon, entry.Qty);
                if (itemData != null && itemData.itemGrade == ItemGrade.Legendary)
                {
                    itemView.SetNameColor(ItemGrade.Legendary.GetGradeColor());
                    legendaryItemViews.Add(itemView);
                }

                spawnedItemViews.Add(itemView);
            }

            if (dropItemListContainer != null)
            {
                dropItemListContainer.SetActive(true);
                PlayRevealAnimation();
            }
        }

        // 팝업이 톡 튀어나온 뒤 획득 줄이 위에서부터 하나씩 나타난다. 줄의 크기(scale)만 바꾸므로 Layout Group 배치에는 영향이 없다.
        private void PlayRevealAnimation()
        {
            Transform container = dropItemListContainer.transform;
            container.DOKill();
            container.localScale = Vector3.one * 0.85f;
            container.DOScale(1f, 0.25f).SetEase(Ease.OutBack).SetUpdate(true).SetLink(dropItemListContainer);

            for (int i = 0; i < spawnedItemViews.Count; i++)
            {
                Transform row = spawnedItemViews[i].transform;
                row.localScale = Vector3.zero;
                float delay = 0.15f + i * rowRevealInterval;
                Sequence rowSequence = DOTween.Sequence().SetDelay(delay).SetUpdate(true).SetLink(row.gameObject);
                rowSequence.Append(row.DOScale(1f, rowRevealDuration).SetEase(Ease.OutBack));

                // 전설 아이템 줄은 나타난 뒤 한 번 더 크게 튄다.
                if (legendaryItemViews.Contains(spawnedItemViews[i]))
                {
                    rowSequence.Append(row.DOPunchScale(Vector3.one * 0.25f, 0.45f, 6, 0.5f));
                }
            }
        }

        public void Close()
        {
            if (dropItemListContainer != null)
            {
                dropItemListContainer.SetActive(false);
            }
        }

        private void ClearItems()
        {
            foreach (UI_DropListItemView itemView in spawnedItemViews)
            {
                if (itemView != null)
                {
                    Destroy(itemView.gameObject);
                }
            }

            spawnedItemViews.Clear();
            legendaryItemViews.Clear();
        }
        #endregion
    }
}
