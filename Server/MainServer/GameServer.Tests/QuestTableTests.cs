using GameServer.Items;
using GameServer.Quests;

namespace GameServer.Tests;

public class QuestTableTests
{
    private static readonly Dictionary<string, ItemDefinition> Items = new()
    {
        ["spore"] = new ItemDefinition { MaxStack = 999 },
        ["key_door"] = new ItemDefinition { MaxStack = 1 },
    };

    private static readonly HashSet<string> Npcs = new() { "Chief", "Smith" };

    private static QuestTable Parse(string json) => QuestTable.Parse(json, Items, monster => monster == "Orc", Npcs);

    private static string Quest(string id = "q1", string giver = "Chief", string type = "Kill", string target = "Orc",
        int count = 1, string prerequisites = "", string rewardItem = "spore")
        => $$"""
           { "questId": "{{id}}", "giverNpc": "{{giver}}", "turnInNpc": "Chief", "requiredLevel": 1,
             "prerequisiteQuestIds": [{{prerequisites}}],
             "objectives": [ { "type": "{{type}}", "targetId": "{{target}}", "count": {{count}} } ],
             "rewards": { "gold": 10, "exp": 5, "items": [ { "itemId": "{{rewardItem}}", "count": 1 } ] } }
           """;

    private static string File(params string[] quests) => $$"""{ "quests": [ {{string.Join(",", quests)}} ] }""";

    [Theory]
    [InlineData("Kill", "Orc", QuestObjectiveType.Kill)]
    [InlineData("Collect", "spore", QuestObjectiveType.Collect)]
    [InlineData("Talk", "Smith", QuestObjectiveType.Talk)]
    public void Reads_each_objective_type(string type, string target, QuestObjectiveType expected)
    {
        Assert.True(Parse(File(Quest(type: type, target: target))).TryGet("q1", out QuestDefinition quest));
        Assert.Equal(expected, quest.Objectives[0].Type);
        Assert.Equal(10, quest.Rewards.Gold);
    }

    public static TheoryData<string> BadFiles() => new()
    {
        File(Quest(), Quest()),                                                   // ID 중복
        File(Quest(giver: "Nobody")),
        File(Quest(target: "Dragon")),
        File(Quest(type: "Collect", target: "missing")),
        File(Quest(type: "Collect", target: "key_door")),                         // 열쇠
        File(Quest(rewardItem: "key_door")),
        File(Quest(count: 0)),
        File(Quest(prerequisites: "\"missing\"")),
        File(Quest("q1", prerequisites: "\"q2\""), Quest("q2", prerequisites: "\"q1\"")), // 순환
    };

    [Theory]
    [MemberData(nameof(BadFiles))]
    public void Refuses_bad_definitions(string json)
    {
        Assert.Throws<InvalidOperationException>(() => Parse(json));
    }

    // 실제 배포 데이터가 서버 부팅 검증을 통과하는지 확인한다.
    [Fact]
    public void Real_quest_data_loads()
    {
        string Read(string name) => System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "RealData", name));

        var options = new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var items = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, ItemDefinition>>(Read("ItemDefinitions.json"), options)!;
        using var monsters = System.Text.Json.JsonDocument.Parse(Read("MonsterDefinitions.json"));
        using var map = System.Text.Json.JsonDocument.Parse(Read("Floor001.map.json"));
        var npcs = map.RootElement.GetProperty("npcs").EnumerateArray().Select(npc => npc.GetProperty("type").GetString()!).ToHashSet();

        QuestTable table = QuestTable.Parse(Read("Quests.json"), items,
            monster => monsters.RootElement.TryGetProperty(monster, out _), npcs);

        Assert.NotEmpty(table.All);
    }
}
