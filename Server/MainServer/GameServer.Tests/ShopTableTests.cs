using MainServer.CharacterServer.Services;
using GameServer.Items;
using GameServer.Shops;

namespace GameServer.Tests;

public class ShopTableTests
{
    private const string Json = """
        {
          "sellPercent": 20,
          "equipmentPriceByGrade": { "Common": 500, "Epic": 15000 },
          "itemPrices": { "potion": 50, "cheap": 1 },
          "shops": {
            "Smith": { "sellsEquipmentGrades": [ "Common" ] },
            "Potion": { "items": [ "potion" ] },
            "Goods": { "items": [] }
          }
        }
        """;

    private static readonly Dictionary<string, ItemDefinition> Items = new()
    {
        ["sword"] = new ItemDefinition { MaxStack = 1, Grade = "Common", EquipSlot = "Weapon" },
        ["epic_sword"] = new ItemDefinition { MaxStack = 1, Grade = "Epic", EquipSlot = "Weapon" },
        ["potion"] = new ItemDefinition { MaxStack = 99, Grade = "Common" },
        ["cheap"] = new ItemDefinition { MaxStack = 99, Grade = "Common" },
        ["key_door"] = new ItemDefinition { MaxStack = 1, Grade = "Rare" },
    };

    private readonly ShopTable _table = ShopTable.Parse(Json, Items);

    [Fact]
    public void Stock_follows_listed_grades_and_items()
    {
        Assert.Equal(new[] { "sword" }, _table.GetStock("Smith"));
        Assert.Equal(new[] { "potion" }, _table.GetStock("Potion"));
        Assert.Empty(_table.GetStock("Goods"));
    }

    [Fact]
    public void Buy_charges_price_times_quantity()
    {
        Assert.True(_table.TryCreateBuy("Potion", "potion", 3, out TradeOrder order));
        Assert.Equal(new TradeOrder("potion", 3, -150, int.MaxValue), order);
    }

    [Fact]
    public void Buy_of_stackable_item_has_no_holding_limit_but_equipment_is_single()
    {
        Assert.True(_table.TryCreateBuy("Potion", "potion", 1, out TradeOrder potion));
        Assert.Equal(TradeRejectReason.None, ShopTradeRules.Check(1000, 500, false, potion.QuantityDelta, potion.GoldDelta, potion.MaxStack));

        Assert.True(_table.TryCreateBuy("Smith", "sword", 1, out TradeOrder sword));
        Assert.Equal(TradeRejectReason.StackFull, ShopTradeRules.Check(100000, 1, false, sword.QuantityDelta, sword.GoldDelta, sword.MaxStack));
    }

    [Theory]
    [InlineData("Smith", "potion", 1)]      // 그 상점이 팔지 않는다
    [InlineData("Smith", "epic_sword", 1)]  // 판매 등급이 아니다
    [InlineData("Smith", "sword", 2)]       // 최대 중첩 초과
    [InlineData("Potion", "potion", 0)]
    [InlineData("Potion", "potion", 100)]
    [InlineData("Nobody", "potion", 1)]
    public void Buy_is_refused(string shopId, string itemId, int quantity)
    {
        Assert.False(_table.TryCreateBuy(shopId, itemId, quantity, out _));
    }

    [Theory]
    [InlineData("Smith")]
    [InlineData("Potion")]
    [InlineData("Goods")]
    public void Every_shop_buys_from_players(string shopId)
    {
        Assert.True(_table.TryCreateSell(shopId, "epic_sword", 1, out TradeOrder order));
        Assert.Equal(new TradeOrder("epic_sword", -1, 3000, 1), order);
    }

    [Fact]
    public void Sell_price_is_at_least_one()
    {
        Assert.True(_table.TryGetSellPrice("cheap", out int price));
        Assert.Equal(1, price);
    }

    [Fact]
    public void Keys_and_unknown_shops_cannot_sell()
    {
        Assert.False(_table.TryCreateSell("Goods", "key_door", 1, out _));
        Assert.False(_table.TryCreateSell("Nobody", "potion", 1, out _));
    }

    [Theory]
    [InlineData("""{ "shops": { "A": { "items": [ "missing" ] } } }""")]
    [InlineData("""{ "itemPrices": { "missing": 10 } }""")]
    [InlineData("""{ "itemPrices": { "key_door": 10 } }""")]
    [InlineData("""{ "itemPrices": { "potion": 0 } }""")]
    [InlineData("""{ "sellPercent": 101 }""")]
    public void Invalid_definitions_are_rejected(string json)
    {
        Assert.Throws<InvalidOperationException>(() => ShopTable.Parse(json, Items));
    }
}
