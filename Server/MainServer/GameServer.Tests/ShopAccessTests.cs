using GameServer.Maps;

namespace GameServer.Tests;

public class ShopAccessTests
{
    private static readonly MapData Map = new()
    {
        Npcs = new List<MapNpc> { new() { Type = "BlackSmith", X = 10f, Z = 20f, Radius = 2f } }
    };

    [Theory]
    [InlineData("BlackSmith", 10f, 20f, true)]
    [InlineData("BlackSmith", 13.4f, 20f, true)]   // 반경 2 + 여유 1.5
    [InlineData("BlackSmith", 13.6f, 20f, false)]
    [InlineData("PotionMerchant", 10f, 20f, false)] // 그 맵에 없는 상인
    public void IsNearNpc_checks_type_and_distance(string type, float x, float z, bool expected)
    {
        Assert.Equal(expected, Map.IsNearNpc(type, x, z));
    }

    // 상점이 있는 상인은 모두 마을 맵 데이터에 있어야 거래할 수 있다.
    [Fact]
    public void Town_map_data_contains_every_merchant()
    {
        var data = System.Text.Json.JsonSerializer.Deserialize<MapData>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "RealData", "Floor001.map.json")),
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

        foreach (string shopId in new[] { "BlackSmith", "GoodsMerchant", "PotionMerchant" })
        {
            MapNpc npc = Assert.Single(data.Npcs, n => n.Type == shopId);
            Assert.True(npc.Radius > 0f, shopId);
        }
    }
}
