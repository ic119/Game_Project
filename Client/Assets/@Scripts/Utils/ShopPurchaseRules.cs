using System;

namespace Incheol.Utils
{
    /// <summary>
    /// 상점 화면에서 사고팔 수 있는 수량을 계산한다. 버튼을 미리 막기 위한 표시용이며 최종 판정은 GameServer가 한다.
    /// </summary>
    public static class ShopPurchaseRules
    {
        // 서버 ShopTable.MaxTradeQuantity와 같은 값.
        public const int MaxTradeQuantity = 99;

        /// <summary>지금 살 수 있는 최대 수량. 골드가 모자라거나 이미 가진 장비면 0.</summary>
        public static int MaxBuyable(long gold, int price, int owned, int maxStack)
        {
            if (price <= 0)
            {
                return 0;
            }

            // 겹쳐 가지는 아이템은 보유 수량 제한이 없다. 하나만 가지는 것(장비)은 이미 있으면 살 수 없다.
            long room = maxStack > 1 ? MaxTradeQuantity : maxStack - (long)owned;
            long max = Math.Min(MaxTradeQuantity, Math.Min(room, gold / price));
            return (int)Math.Max(0L, max);
        }

        /// <summary>지금 팔 수 있는 최대 수량.</summary>
        public static int MaxSellable(int owned)
        {
            return Math.Max(0, Math.Min(owned, MaxTradeQuantity));
        }
    }
}
