namespace MainServer.CharacterServer.DTOs
{
    // GameServer가 가격/판매 목록/거리를 판정한 상점 거래 한 건. _tradeId는 GameServer가 거래마다 발급하며,
    // 같은 id를 다시 보내도 한 번만 반영한다. _quantityDelta/_goldDelta는 캐릭터 기준 증감이다.
    public record ShopTradeRequest(Guid _tradeId, string _itemId, int _quantityDelta, long _goldDelta, int _maxStack);

    // 반영 후의 골드와 해당 아이템 보유 수량. 거부되면 _reason에 사유가 담기고 값은 현재 상태 그대로다.
    public record ShopTradeResponse(string _reason, long _gold, int _quantity);
}
