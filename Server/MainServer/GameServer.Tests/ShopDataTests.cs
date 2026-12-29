using GameServer.Items;
using GameServer.Shops;
using System.Text.Json;

namespace GameServer.Tests;

// 서버가 실제로 쓰는 Shops.json과 ItemDefinitions.json이 서로 맞는지 확인한다.
public class ShopDataTests
{
    private static ShopTable LoadRealTable()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "RealData");
        var items = JsonSerializer.Deserialize<Dictionary<string, ItemDefinition>>(
            File.ReadAllText(Path.Combine(directory, "ItemDefinitions.json")),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

        return ShopTable.Parse(File.ReadAllText(Path.Combine(directory, "Shops.json")), items);
    }

    [Fact]
    public void Three_merchants_exist_with_their_stock()
    {
        ShopTable table = LoadRealTable();

        Assert.Equal(new[] { "BlackSmith", "GoodsMerchant", "PotionMerchant" }, table.ShopIds.Order());
        Assert.NotEmpty(table.GetStock("BlackSmith"));
        Assert.Equal(3, table.GetStock("PotionMerchant").Count);
        Assert.Empty(table.GetStock("GoodsMerchant"));
    }

    // 잡화 상인이 나중에 재료를 팔 때 사서 바로 팔아 골드를 늘릴 수 없어야 한다.
    [Fact]
    public void Selling_back_never_earns_gold()
    {
        ShopTable table = LoadRealTable();

        foreach (string itemId in table.ShopIds.SelectMany(table.GetStock))
        {
            Assert.True(table.TryGetBuyPrice(itemId, out int buy));
            Assert.True(table.TryGetSellPrice(itemId, out int sell));
            Assert.True(sell < buy, itemId);
        }
    }
}
