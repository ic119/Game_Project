using GameServer.Monsters;
using GameServer.Networking;
using Shared.Networking;
using Shared.Networking.Packets;

namespace GameServer.Tests;

// 보스를 잡으면 보상 상자/귀환 포탈이 열리고, 방에 있던 사람이 각자 한 번씩 연 뒤, 시간이 지나면 닫히는지 확인한다.
public class BossRewardRoomTests : IDisposable
{
    private sealed class RecordingSender : ISessionSender
    {
        private readonly List<(OpCode OpCode, byte[] Body)> _sent = new();

        public void Send(OpCode opCode, byte[] body)
        {
            lock (_sent)
            {
                _sent.Add((opCode, body));
            }
        }

        public int Count(OpCode opCode)
        {
            lock (_sent)
            {
                return _sent.Count(f => f.OpCode == opCode);
            }
        }
    }

    private const string ChestId = "Reward_test";
    private readonly CancellationTokenSource _lifetime = new();

    public void Dispose() => _lifetime.Cancel();

    private static BossRewardDefinition Reward(float duration) => new()
    {
        RewardId = "reward",
        BossPointId = "boss",
        DurationSeconds = duration,
        Chest = new BossRewardChest { Id = ChestId, X = 1f, Z = 0f, Radius = 1f, LootTableKey = "TreasureChestRare" },
        Portal = new BossRewardPortal { X = 2f, Z = 0f, Radius = 1f, TargetMapId = "Floor001" }
    };

    private GameRoom CreateRoom(float duration = 60f)
    {
        var point = new MonsterSpawnPointDefinition
        {
            PointId = "boss",
            MaxAlive = 1,
            RespawnSeconds = 600f,
            Area = new SpawnArea { CenterX = 0f, CenterZ = 0f, SizeX = 10f, SizeZ = 10f },
            Entries = new() { new MonsterSpawnEntry { MonsterType = "TestMonster", Weight = 1 } }
        };
        var room = new GameRoom("boss-test-map", new List<MonsterSpawnPointDefinition> { point }, _lifetime.Token,
            bossRewards: new List<BossRewardDefinition> { Reward(duration) });
        return room;
    }

    private static RecordingSender Join(GameRoom room, long playerId, float x, out long bossId)
    {
        var sender = new RecordingSender();
        var (_, monsters) = room.Join(new PlayerInfo
        {
            PlayerId = playerId, Nickname = "p" + playerId, MapId = "boss-test-map", X = x,
            MaxHp = 1_000_000, CurrentHp = 1_000_000, AttackPower = 10
        }, sender);
        bossId = monsters.Count > 0 ? monsters[0].MonsterId : 0;
        return sender;
    }

    [Fact]
    public void KillingTheBoss_OpensChestOncePerPlayerInTheRoom()
    {
        GameRoom room = CreateRoom();
        RecordingSender inside = Join(room, 1, 0f, out long bossId);
        RecordingSender second = Join(room, 2, 1f, out _);
        RecordingSender outside = Join(room, 3, 100f, out _);

        Assert.False(room.TryOpenBossRewardChest(ChestId, 1, out _, out _));
        Assert.Empty(room.ActiveBossRewardPortals);

        room.ApplyMonsterAttack(bossId, 1, 1_000_000, 0);

        Assert.Single(room.ActiveBossRewardPortals);
        Assert.Equal(1, inside.Count(OpCode.Game_ChestSpawnBroadcast));
        Assert.Equal(1, second.Count(OpCode.Game_ChestSpawnBroadcast));
        Assert.Equal(0, outside.Count(OpCode.Game_ChestSpawnBroadcast));

        Assert.True(room.TryOpenBossRewardChest(ChestId, 1, out int gold, out _));
        Assert.True(gold > 0);
        Assert.False(room.TryOpenBossRewardChest(ChestId, 1, out _, out _));
        Assert.True(room.TryOpenBossRewardChest(ChestId, 2, out _, out _));
        Assert.False(room.TryOpenBossRewardChest(ChestId, 3, out _, out _));
    }

    [Fact]
    public void Reward_ClosesAfterDuration()
    {
        GameRoom room = CreateRoom(duration: 0.3f);
        RecordingSender sender = Join(room, 1, 0f, out long bossId);
        room.ApplyMonsterAttack(bossId, 1, 1_000_000, 0);

        DateTime deadline = DateTime.UtcNow.AddSeconds(8);
        while (sender.Count(OpCode.Game_ChestDespawnBroadcast) == 0 && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(20);
        }

        Assert.Equal(1, sender.Count(OpCode.Game_ChestDespawnBroadcast));
        Assert.Empty(room.ActiveBossRewardPortals);
        Assert.False(room.TryOpenBossRewardChest(ChestId, 1, out _, out _));
    }
}
