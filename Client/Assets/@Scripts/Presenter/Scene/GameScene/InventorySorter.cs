using System;

namespace Incheol.Presenter.Scene
{
    /// <summary>
    /// 인벤토리 정렬 버튼의 기준. 앞 기준이 같을 때만 다음 기준을 본다:
    /// 종류(장비 → 물약 → 기타) → 장착 부위(무기 → 갑옷 → 투구 → 장신구) → 무기 종류 → 등급(높은 것 먼저)
    /// → 성능(공격력+방어력 보너스, 물약은 회복량이 큰 것 먼저) → 이름 → itemId.
    /// 정의를 찾을 수 없는 아이템은 맨 뒤에 둔다. 화면을 모르는 순수 함수다.
    /// </summary>
    public static class InventorySorter
    {
        public static int Compare(InventoryItemStack left, InventoryItemStack right, Func<string, ItemData> itemLookup)
        {
            ItemData a = itemLookup?.Invoke(left.itemId);
            ItemData b = itemLookup?.Invoke(right.itemId);

            int result = (a == null).CompareTo(b == null);

            if (result == 0 && a != null)
            {
                result = a.itemType.CompareTo(b.itemType);
                if (result == 0) result = a.equipSlotType.CompareTo(b.equipSlotType);
                if (result == 0) result = a.weaponType.CompareTo(b.weaponType);
                if (result == 0) result = b.itemGrade.CompareTo(a.itemGrade);
                if (result == 0) result = Power(b).CompareTo(Power(a));
                if (result == 0) result = string.CompareOrdinal(a.itemName, b.itemName);
            }

            return result != 0 ? result : string.CompareOrdinal(left.itemId, right.itemId);
        }

        // 같은 종류 안에서만 비교하므로 장비 보너스와 회복량을 더해도 섞이지 않는다.
        private static int Power(ItemData item) => item.bonusAttackPower + item.bonusDefense + item.healPercent;
    }
}
