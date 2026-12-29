using Incheol.Utils;
using NUnit.Framework;

public class ShopPurchaseRulesTests
{
    [TestCase(1000L, 50, 0, 99, 20)]   // 골드가 허용하는 만큼
    [TestCase(100000L, 50, 0, 99, 99)] // 한 번에 99개까지
    [TestCase(100000L, 50, 95, 99, 99)]  // 가진 수량과 상관없이
    [TestCase(100000L, 50, 500, 99, 99)]
    [TestCase(49L, 50, 0, 99, 0)]
    [TestCase(1000L, 500, 1, 1, 0)]    // 이미 가진 장비
    [TestCase(1000L, 500, 2, 1, 0)]
    [TestCase(1000L, 0, 0, 99, 0)]
    public void MaxBuyable_IsLimitedByGoldAndStack(long gold, int price, int owned, int maxStack, int expected)
    {
        Assert.AreEqual(expected, ShopPurchaseRules.MaxBuyable(gold, price, owned, maxStack));
    }

    [TestCase(0, 0)]
    [TestCase(1, 1)]
    [TestCase(150, 99)]
    public void MaxSellable_IsLimitedByOwnedAndTradeLimit(int owned, int expected)
    {
        Assert.AreEqual(expected, ShopPurchaseRules.MaxSellable(owned));
    }
}
