using GameServer.Monsters;

namespace GameServer.Tests;

// Monsters/MonsterDefinitions.json 픽스처에는 "TestMonster" 하나만 등록해뒀다.
public class MonsterDefinitionCatalogTests
{
    [Fact]
    public void Get_KnownType_ReturnsDefinitionFromFile()
    {
        MonsterDefinition definition = MonsterDefinitionCatalog.Get("TestMonster");

        Assert.Equal(100, definition.MaxHp);
        Assert.Equal(10, definition.AttackPower);
        Assert.Equal(2, definition.Defense);
        Assert.Equal(50, definition.ExpReward);
        Assert.Equal(5f, definition.DetectionRange);
        Assert.Equal(3f, definition.ChaseSpeed);
        Assert.Equal(9f, definition.LeashRange);
    }

    [Fact]
    public void Exists_KnownAndUnknownType()
    {
        Assert.True(MonsterDefinitionCatalog.Exists("TestMonster"));
        Assert.False(MonsterDefinitionCatalog.Exists("NoSuchMonster"));
    }

    [Fact]
    public void Get_UnknownType_Throws()
    {
        Assert.Throws<KeyNotFoundException>(() => MonsterDefinitionCatalog.Get("NoSuchMonster"));
    }

    [Fact]
    public void ParseAndValidate_OmittedFields_UseDefaults()
    {
        var result = MonsterDefinitionCatalog.ParseAndValidate("""{ "Slime": { "maxHp": 10 } }""", "test");

        Assert.Equal(10, result["Slime"].MaxHp);
        Assert.Equal(6f, result["Slime"].DetectionRange);
        Assert.Equal(0.5f, result["Slime"].AgentRadius);
    }

    [Theory]
    [InlineData("""{ "X": { "maxHp": 0 } }""")]
    [InlineData("""{ "X": { "attackPower": -1 } }""")]
    [InlineData("""{ "X": { "defense": -1 } }""")]
    [InlineData("""{ "X": { "expReward": -1 } }""")]
    [InlineData("""{ "X": { "detectionRange": -1 } }""")]
    [InlineData("""{ "X": { "chaseSpeed": 0 } }""")]
    [InlineData("""{ "X": { "leashRange": 0 } }""")]
    [InlineData("""{ "X": { "agentRadius": 0 } }""")]
    [InlineData("""{ "X": { "level": 0 } }""")]
    public void ParseAndValidate_InvalidValue_Throws(string json)
    {
        Assert.Throws<InvalidOperationException>(() => MonsterDefinitionCatalog.ParseAndValidate(json, "test"));
    }

    // 실제 몬스터 데이터는 모두 레벨을 적는다(스킬 숙련의 동급 이상 처치/저레벨 절반 인정이 이 값을 쓴다). 빠지면 기본값 1이 되어 조건이 틀어진다.
    [Fact]
    public void RealData_EveryMonsterDeclaresLevel()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "RealData", "MonsterDefinitions.json");
        using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));

        foreach (var monster in document.RootElement.EnumerateObject())
        {
            Assert.True(monster.Value.TryGetProperty("level", out var level) && level.GetInt32() >= 1, $"{monster.Name}에 level이 없습니다.");
        }
    }

    [Fact]
    public void ParseAndValidate_MalformedJson_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => MonsterDefinitionCatalog.ParseAndValidate("{ not json", "test"));
    }
}
