using GameServer.Monsters;
using GameServer.Networking;
using Shared.Networking;
using Shared.Networking.Packets;

namespace GameServer.Tests;

// 방 봉쇄 전투가 실제 방 틱에서 "경고 -> 소환 예고 -> 전투 -> 다음 웨이브 -> 종료" 순서로 진행되는지 확인한다.
public class EncounterRoomTests : IDisposable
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

        public List<S2CEncounterState> States()
        {
            lock (_sent)
            {
                return _sent.Where(f => f.OpCode == OpCode.Game_EncounterStateNotify).Select(f => S2CEncounterState.Decode(f.Body)).ToList();
            }
        }

        public List<long> Died()
        {
            lock (_sent)
            {
                return _sent.Where(f => f.OpCode == OpCode.Game_MonsterDieBroadcast)
                    .Select(f => S2CMonsterDieBroadcast.Decode(f.Body).MonsterId).ToList();
            }
        }

        public List<long> Spawned()
        {
            lock (_sent)
            {
                return _sent.Where(f => f.OpCode == OpCode.Game_MonsterSpawnBroadcast)
                    .Select(f => S2CMonsterSpawnBroadcast.Decode(f.Body).Monster.MonsterId).ToList();
            }
        }
    }

    private readonly CancellationTokenSource _lifetime = new();

    public void Dispose() => _lifetime.Cancel();

    private static EncounterDefinition Definition(float timeout = 60f) => new()
    {
        EncounterId = "test",
        Area = new SpawnArea { CenterX = 0f, CenterZ = 0f, SizeX = 10f, SizeZ = 10f },
        TriggerInset = 1f,
        WarningSeconds = 0.1f,
        SpawnTelegraphSeconds = 0.1f,
        TimeoutSeconds = timeout,
        CooldownSeconds = 60f,
        FailedCooldownSeconds = 60f,
        WaveClearHealPercent = 20,
        Waves = new List<EncounterWave>
        {
            new() { Spawns = new() { new() { MonsterType = "TestMonster", X = 3f, Z = 3f } } },
            new() { Spawns = new() { new() { MonsterType = "TestMonster", X = -3f, Z = 3f } } }
        }
    };

    private (GameRoom Room, RecordingSender Sender, PlayerInfo Player) CreateRoom(float playerX, float timeout = 60f)
    {
        var room = new GameRoom("encounter-test-map", new List<MonsterSpawnPointDefinition>(), _lifetime.Token,
            encounters: new List<EncounterDefinition> { Definition(timeout) });
        var sender = new RecordingSender();
        var player = new PlayerInfo
        {
            PlayerId = 1, Nickname = "p1", MapId = "encounter-test-map", X = playerX,
            MaxHp = 1_000_000, CurrentHp = 1_000_000, AttackPower = 10
        };
        room.Join(player, sender);
        return (room, sender, player);
    }

    private static bool WaitFor(Func<bool> condition, double seconds = 8)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return true;
            }

            Thread.Sleep(10);
        }

        return condition();
    }

    private static bool Reached(RecordingSender sender, EncounterPhase phase, int wave = 1) =>
        sender.States().Any(s => s.Phase == phase && s.Wave == wave);

    private static void KillAll(GameRoom room, IEnumerable<long> monsterIds, long attackerId = 1)
    {
        foreach (long monsterId in monsterIds)
        {
            room.ApplyMonsterAttack(monsterId, attackerId, 1_000_000, 0);
        }
    }

    [Fact]
    public void PlayerNearEdge_DoesNotStartTheFight()
    {
        var (room, sender, _) = CreateRoom(playerX: 4.5f);
        Thread.Sleep(400);

        Assert.Empty(sender.States());
        Assert.False(room.BlocksLeaving(4.5f, 0f, 6f, 0f));
    }

    [Fact]
    public void Fight_LocksTheRoom_RunsWaves_ThenUnlocks()
    {
        var (room, sender, _) = CreateRoom(playerX: 0f);

        Assert.True(WaitFor(() => Reached(sender, EncounterPhase.Warning)));
        Assert.True(WaitFor(() => Reached(sender, EncounterPhase.Fighting)));
        Assert.True(WaitFor(() => sender.Spawned().Count == 1));
        Assert.Single(sender.States().First(s => s.Phase == EncounterPhase.WaveIncoming).SpawnPoints);

        // 나가는 것만 막고, 밖에서 들어오는 것과 안에서 움직이는 것은 허용한다.
        Assert.True(room.BlocksLeaving(4f, 0f, 6f, 0f));
        Assert.False(room.BlocksLeaving(6f, 0f, 4f, 0f));
        Assert.False(room.BlocksLeaving(0f, 0f, 4f, 0f));

        KillAll(room, sender.Spawned());
        Assert.True(WaitFor(() => Reached(sender, EncounterPhase.Fighting, wave: 2)));
        Assert.True(WaitFor(() => sender.Spawned().Count == 2));

        KillAll(room, sender.Spawned());
        Assert.True(WaitFor(() => sender.States().Any(s => s.Phase == EncounterPhase.Cooldown)));
        Assert.False(room.BlocksLeaving(4f, 0f, 6f, 0f));
    }

    [Fact]
    public void EachClearedWave_HealsTwentyPercentOfMaxHp()
    {
        var (room, sender, player) = CreateRoom(playerX: 0f);
        Assert.True(WaitFor(() => sender.Spawned().Count == 1));
        player.CurrentHp = player.MaxHp / 2;

        // 처치 경험치로 레벨업하면 체력이 가득 차므로, 방에 없는 공격자 id로 처치한다. 웨이브 몬스터가 그사이 때릴 수 있으므로, 회복 전후의 차이는 여유를 두고 본다.
        KillAll(room, sender.Spawned(), attackerId: 999);
        Assert.True(WaitFor(() => Reached(sender, EncounterPhase.WaveIncoming, wave: 2)));
        Assert.InRange(player.CurrentHp, player.MaxHp * 69 / 100, player.MaxHp * 70 / 100);

        Assert.True(WaitFor(() => sender.Spawned().Count == 2));
        KillAll(room, sender.Spawned(), attackerId: 999);
        Assert.True(WaitFor(() => sender.States().Any(s => s.Phase == EncounterPhase.Cooldown)));
        Assert.InRange(player.CurrentHp, player.MaxHp * 89 / 100, player.MaxHp * 90 / 100);
    }

    [Fact]
    public void EveryoneDead_ResetsImmediately_AndRemovesMonsters()
    {
        var (room, sender, player) = CreateRoom(playerX: 0f);
        Assert.True(WaitFor(() => sender.Spawned().Count == 1));

        player.CurrentHp = 0;

        Assert.True(WaitFor(() => sender.States().Last().Phase == EncounterPhase.Idle));
        Assert.True(WaitFor(() => sender.Died().Count == 1));
        Assert.False(room.BlocksLeaving(4f, 0f, 6f, 0f));
    }

    [Fact]
    public void Timeout_UnlocksTheRoom()
    {
        var (room, sender, _) = CreateRoom(playerX: 0f, timeout: 0.6f);

        Assert.True(WaitFor(() => sender.States().Any(s => s.Phase == EncounterPhase.Cooldown)));
        Assert.False(room.BlocksLeaving(4f, 0f, 6f, 0f));
    }

    [Fact]
    public void State_HasSameLayoutOnClientAndServer()
    {
        var state = new S2CEncounterState
        {
            EncounterId = "Dungeon_Room5", Phase = EncounterPhase.WaveIncoming, Wave = 2, TotalWaves = 3, DurationMs = 1500,
            SpawnPoints = new() { (-7f, 5f), (-3f, 2f) }
        };

        var client = Incheol.Modules.Networking.GameEncounterStatePacket.Decode(state.Encode());

        Assert.Equal(state.EncounterId, client.EncounterId);
        Assert.Equal((byte)state.Phase, (byte)client.Phase);
        Assert.Equal(state.Wave, client.Wave);
        Assert.Equal(state.TotalWaves, client.TotalWaves);
        Assert.Equal(state.DurationMs, client.DurationMs);
        Assert.Equal(state.SpawnPoints, client.SpawnPoints);
    }
}
