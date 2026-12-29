using MainServer.CharacterServer.Services;

namespace GameServer.Tests;

public class ShopTradeRulesTests
{
    [Theory]
    // 구매
    [InlineData(100, 0, false, 2, -100, 99, TradeRejectReason.None)]
    [InlineData(99, 0, false, 2, -100, 99, TradeRejectReason.NotEnoughGold)]
    [InlineData(100, 98, false, 2, -100, 99, TradeRejectReason.StackFull)]
    [InlineData(1000, 1, true, 1, -500, 1, TradeRejectReason.StackFull)]
    // 매입
    [InlineData(0, 3, false, -3, 30, 99, TradeRejectReason.None)]
    [InlineData(0, 2, false, -3, 30, 99, TradeRejectReason.NotEnoughItems)]
    [InlineData(0, 1, true, -1, 100, 1, TradeRejectReason.ItemEquipped)]
    // 부호가 맞지 않는 요청
    [InlineData(100, 1, false, 1, 100, 99, TradeRejectReason.InvalidRequest)]
    [InlineData(100, 1, false, -1, -100, 99, TradeRejectReason.InvalidRequest)]
    [InlineData(100, 1, false, 0, 0, 99, TradeRejectReason.InvalidRequest)]
    public void Check_returns_reason(long gold, int owned, bool equipped, int quantityDelta, long goldDelta, int maxStack,
        TradeRejectReason expected)
    {
        Assert.Equal(expected, ShopTradeRules.Check(gold, owned, equipped, quantityDelta, goldDelta, maxStack));
    }
}
