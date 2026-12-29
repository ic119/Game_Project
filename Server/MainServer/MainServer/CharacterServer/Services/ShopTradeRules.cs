namespace MainServer.CharacterServer.Services
{
    public enum TradeRejectReason
    {
        None,
        InvalidRequest,
        NotEnoughGold,
        NotEnoughItems,
        ItemEquipped,
        StackFull
    }

    // 상점 거래를 캐릭터의 현재 골드/보유 수량에 적용해도 되는지 판정한다. DB를 모르는 순수 함수다
    // (GameServer.Tests가 이 파일을 직접 컴파일해 검증한다). 가격과 판매 목록은 GameServer가 판정해 증감 값으로 넘긴다.
    public static class ShopTradeRules
    {
        public static TradeRejectReason Check(long gold, int ownedQuantity, bool isEquipped, int quantityDelta, long goldDelta, int maxStack)
        {
            bool isBuy = quantityDelta > 0 && goldDelta < 0;
            bool isSell = quantityDelta < 0 && goldDelta > 0;
            if (!isBuy && !isSell)
                return TradeRejectReason.InvalidRequest;

            if (isSell)
            {
                if (isEquipped)
                    return TradeRejectReason.ItemEquipped;

                return (long)ownedQuantity + quantityDelta < 0 ? TradeRejectReason.NotEnoughItems : TradeRejectReason.None;
            }

            if ((long)ownedQuantity + quantityDelta > maxStack)
                return TradeRejectReason.StackFull;

            return gold + goldDelta < 0 ? TradeRejectReason.NotEnoughGold : TradeRejectReason.None;
        }
    }
}
