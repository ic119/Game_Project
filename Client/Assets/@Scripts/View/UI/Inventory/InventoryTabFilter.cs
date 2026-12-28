using System;
using System.Collections.Generic;

namespace Incheol.View.UI
{
    /// <summary>
    /// 선택한 카테고리 탭에 보여 줄 아이템 스택만 골라낸다. 화면 요소를 모르는 순수 함수라 UI 없이 결과를 확인할 수 있다.
    /// 장비 탭 = ItemType.Eqiupment, 소비 탭 = ItemType.Potion, 기타 탭 = ItemType.General.
    /// 정의를 찾을 수 없는 아이템(ItemDatabaseSO에 아직 없음)은 사라져 보이지 않도록 전체와 기타 탭에 보여 준다.
    /// </summary>
    public static class InventoryTabFilter
    {
        public static List<InventoryItemStack> Filter(IReadOnlyList<InventoryItemStack> items,
                                                      InventoryTabType tab,
                                                      Func<string, ItemData> itemLookup)
        {
            var filtered = new List<InventoryItemStack>();

            if (items == null)
            {
                return filtered;
            }

            foreach (InventoryItemStack stack in items)
            {
                if (tab == InventoryTabType.All || TabOf(itemLookup?.Invoke(stack.itemId)) == tab)
                {
                    filtered.Add(stack);
                }
            }

            return filtered;
        }

        private static InventoryTabType TabOf(ItemData itemData)
        {
            if (itemData == null)
            {
                return InventoryTabType.Etc;
            }

            switch (itemData.itemType)
            {
                case ItemType.Eqiupment:
                    return InventoryTabType.Equipment;
                case ItemType.Potion:
                    return InventoryTabType.Consumable;
                default:
                    return InventoryTabType.Etc;
            }
        }
    }
}
