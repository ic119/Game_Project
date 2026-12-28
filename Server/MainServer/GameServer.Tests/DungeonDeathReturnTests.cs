using GameServer.Monsters;
using GameServer.Networking;
using Shared.Networking;
using Shared.Networking.Packets;

namespace GameServer.Tests;

// 던전(deathReturn이 있는 맵)에서 죽으면 그 자리에서는 되살아나지 못하고, 귀환할 때 가득 찬 상태가 되는지 확인한다.
public class DungeonDeathReturnTests : IDisposable
{
    private sealed class SilentSender : ISessionSender
    {
        public void Send(OpCode opCode, byte[] body) { }
    }

    private readonly CancellationTokenSource _lifetime = new();

    public void Dispose() => _lifetime.Cancel();

    private GameRoom CreateRoom(DeathReturnDefinition? deathReturn) =>
        new("death-test-map", new List<MonsterSpawnPointDefinition>(), _lifetime.Token, deathReturn: deathReturn);

    private static PlayerInfo JoinDead(GameRoom room)
    {
        var info = new PlayerInfo { PlayerId = 1, Nickname = "p1", MapId = "death-test-map", MaxHp = 100, CurrentHp = 0, MaxMp = 50, CurrentMp = 0 };
        room.Join(info, new SilentSender());
        return info;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DeadPlayerInDungeon_CannotChooseRevive(bool inPlace)
    {
        GameRoom room = CreateRoom(new DeathReturnDefinition { TargetMapId = "Floor001", Destination = new() });
        JoinDead(room);

        Assert.False(room.TryReviveByRequest(1, inPlace));
    }

    [Fact]
    public void DeadPlayerElsewhere_CanStillChooseRevive()
    {
        GameRoom room = CreateRoom(null);
        JoinDead(room);

        Assert.True(room.TryReviveByRequest(1, inPlace: false));
    }

    [Fact]
    public void RestoreForDeathReturn_FillsHpAndMp()
    {
        PlayerInfo info = JoinDead(CreateRoom(null));

        GameRoom.RestoreForDeathReturn(info);

        Assert.Equal(100, info.CurrentHp);
        Assert.Equal(50, info.CurrentMp);
    }

    [Fact]
    public void DungeonData_ReturnsToFloor001()
    {
        static DeathReturnDefinition? Read(string mapId) =>
            EncounterCatalog.ParseDeathReturn(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Encounters", mapId + ".json")));

        DeathReturnDefinition? deathReturn = Read("Dungeon");

        Assert.Equal("Floor001", deathReturn?.TargetMapId);
        Assert.NotNull(deathReturn?.Destination);
    }
}
