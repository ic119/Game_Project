using GameServer.Combat;
using GameServer.Skills;
using GameServer.Networking;
using Shared.Networking;
using Shared.Networking.Packets;

namespace GameServer.Tests;

// GameRoom이 ISessionSender에만 의존하게 된 뒤 가능해진 방 단위 테스트. 소켓/ClientSession 없이 가짜 전송기로 보낸 프레임을 모아 검증한다.
// 몬스터 스폰 포인트를 비워 두면 몬스터 없이 플레이어 흐름만 검증할 수 있다. 방 틱(50ms)은 백그라운드로 돌지만
// 이 테스트들이 검증하는 동작은 틱에 의존하지 않는다.
public class GameRoomTests : IDisposable
{
    private sealed class FakeSender : ISessionSender
    {
        private readonly List<(OpCode OpCode, byte[] Body)> _sent = new();

        public IReadOnlyList<OpCode> OpCodes
        {
            get { lock (_sent) { return _sent.Select(f => f.OpCode).ToList(); } }
        }

        // 특정 OpCode로 받은 프레임의 바디(받은 순서대로). 패킷 내용을 검사하는 테스트용.
        public IReadOnlyList<byte[]> BodiesOf(OpCode opCode)
        {
            lock (_sent) { return _sent.Where(f => f.OpCode == opCode).Select(f => f.Body).ToList(); }
        }

        public void Send(OpCode opCode, byte[] body)
        {
            lock (_sent)
            {
                _sent.Add((opCode, body));
            }
        }
    }

    private readonly CancellationTokenSource _lifetime = new();

    public void Dispose() => _lifetime.Cancel();

    private GameRoom CreateRoom() => new("test-map", new List<GameServer.Monsters.MonsterSpawnPointDefinition>(), _lifetime.Token);

    private static PlayerInfo Player(long id, float x = 0f, float z = 0f, int attack = 10, int defense = 0, int hp = 100)
        => new()
        {
            PlayerId = id,
            Nickname = $"p{id}",
            MapId = "test-map",
            X = x,
            Z = z,
            MaxHp = hp,
            CurrentHp = hp,
            AttackPower = attack,
            Defense = defense,
        };

    [Fact]
    public void Join_ReturnsOnlyPlayersInsideViewRadius()
    {
        var room = CreateRoom();
        room.Join(Player(1, 0, 0), new FakeSender());
        room.Join(Player(2, 10, 0), new FakeSender());
        room.Join(Player(3, 500, 0), new FakeSender());

        var (visible, _) = room.Join(Player(4, 0, 5), new FakeSender());

        Assert.Equal(new long[] { 1, 2 }, visible.Select(p => p.PlayerId).OrderBy(id => id));
    }

    [Fact]
    public void Remove_WithDifferentSession_KeepsEntry()
    {
        // 같은 캐릭터가 새 세션으로 재입장한 뒤, 이전 세션의 늦은 Remove가 새 항목을 지우면 안 된다.
        var room = CreateRoom();
        var oldSession = new FakeSender();
        var newSession = new FakeSender();
        room.Join(Player(1), oldSession);
        room.Join(Player(1), newSession);

        Assert.False(room.Remove(1, oldSession));
        Assert.True(room.TryGetInfo(1, out _));
        Assert.True(room.Remove(1, newSession));
        Assert.False(room.TryGetInfo(1, out _));
    }

    [Fact]
    public void BroadcastToAll_ReachesEverySession()
    {
        var room = CreateRoom();
        var a = new FakeSender();
        var b = new FakeSender();
        room.Join(Player(1), a);
        room.Join(Player(2), b);

        room.BroadcastToAll(OpCode.Game_PlayerLeft, new S2CPlayerLeft { PlayerId = 9 }.Encode());

        Assert.Contains(OpCode.Game_PlayerLeft, a.OpCodes);
        Assert.Contains(OpCode.Game_PlayerLeft, b.OpCodes);
    }

    [Fact]
    public void ApplyPlayerAttack_ReducesTargetHpAndNotifiesAttacker()
    {
        var room = CreateRoom();
        var attackerSession = new FakeSender();
        room.Join(Player(1, attack: 30), attackerSession);
        room.Join(Player(2, hp: 100), new FakeSender());

        room.ApplyPlayerAttack(1, 2, timestamp: 1);

        Assert.True(room.TryGetInfo(2, out PlayerInfo? target));
        Assert.True(target!.CurrentHp < 100);
        Assert.Contains(OpCode.Game_DamageBroadcast, attackerSession.OpCodes);
    }

    [Fact]
    public void ApplyPlayerAttack_AgainstDeadTarget_IsIgnored()
    {
        var room = CreateRoom();
        var attackerSession = new FakeSender();
        room.Join(Player(1, attack: 1000), attackerSession);
        room.Join(Player(2, hp: 50), new FakeSender());

        room.ApplyPlayerAttack(1, 2, timestamp: 1);
        int damageFramesAfterKill = attackerSession.OpCodes.Count(o => o == OpCode.Game_DamageBroadcast);
        room.ApplyPlayerAttack(1, 2, timestamp: 2);

        Assert.True(room.TryGetInfo(2, out PlayerInfo? target));
        Assert.Equal(0, target!.CurrentHp);
        Assert.Equal(damageFramesAfterKill, attackerSession.OpCodes.Count(o => o == OpCode.Game_DamageBroadcast));
    }

    [Fact]
    public void ApplyPlayerAttack_ByDeadAttacker_IsIgnored()
    {
        var room = CreateRoom();
        room.Join(Player(1, attack: 30, hp: 100), new FakeSender());
        room.Join(Player(2, hp: 100), new FakeSender());
        room.TryGetInfo(1, out PlayerInfo? attacker);
        attacker!.CurrentHp = 0;

        room.ApplyPlayerAttack(1, 2, timestamp: 1);

        room.TryGetInfo(2, out PlayerInfo? target);
        Assert.Equal(100, target!.CurrentHp);
    }

    [Fact]
    public void RegisterDash_RespectsCooldownAndDeath()
    {
        var room = CreateRoom();
        room.Join(Player(1), new FakeSender());
        room.Join(Player(2, hp: 100), new FakeSender());
        room.TryGetInfo(2, out PlayerInfo? dead);
        dead!.CurrentHp = 0;

        Assert.True(room.RegisterDash(1));
        Assert.False(room.RegisterDash(1)); // 쿨다운 안
        Assert.False(room.RegisterDash(2)); // 사망
        Assert.False(room.RegisterDash(999)); // 방에 없음
    }

    [Fact]
    public void BroadcastDash_ReachesViewersButNotTheDasherOrFarPlayers()
    {
        var room = CreateRoom();
        var dasher = new FakeSender();
        var nearby = new FakeSender();
        var far = new FakeSender();
        room.Join(Player(1, 0, 0), dasher);
        room.Join(Player(2, 5, 0), nearby);
        room.Join(Player(3, 500, 0), far);

        room.BroadcastDash(1, isBackward: true);

        Assert.Single(nearby.OpCodes, OpCode.Game_DashBroadcast);
        Assert.DoesNotContain(OpCode.Game_DashBroadcast, dasher.OpCodes); // 본인은 이미 로컬에서 재생했다
        Assert.DoesNotContain(OpCode.Game_DashBroadcast, far.OpCodes); // 시야 밖
    }

    [Fact]
    public void BroadcastAttackAnimation_RelaysTargetToViewers_AndSkipsAttackerAndFarPlayers()
    {
        var room = CreateRoom();
        var attacker = new FakeSender();
        var nearby = new FakeSender();
        var far = new FakeSender();
        room.Join(Player(1, 0, 0), attacker);
        room.Join(Player(2, 5, 0), nearby);
        room.Join(Player(3, 500, 0), far);

        // 완드(WeaponType 4) 2타가 몬스터 77을 향해 발사됐다.
        room.BroadcastAttackAnimation(1, comboStage: 2, weaponType: 4, targetType: 1, targetId: 77);

        byte[] body = Assert.Single(nearby.BodiesOf(OpCode.Game_AttackAnimationBroadcast));
        S2CAttackAnimationBroadcast received = S2CAttackAnimationBroadcast.Decode(body);
        Assert.Equal(1, received.AttackerId);
        Assert.Equal(2, received.ComboStage);
        Assert.Equal(4, received.WeaponType);
        Assert.Equal(1, received.TargetType);
        Assert.Equal(77, received.TargetId);

        Assert.Empty(attacker.BodiesOf(OpCode.Game_AttackAnimationBroadcast)); // 공격자 본인은 이미 로컬에서 재생했다
        Assert.Empty(far.BodiesOf(OpCode.Game_AttackAnimationBroadcast));      // 시야 밖
    }

    [Fact]
    public void BroadcastAttackAnimation_WithoutTarget_DefaultsToNone()
    {
        var room = CreateRoom();
        var nearby = new FakeSender();
        room.Join(Player(1, 0, 0), new FakeSender());
        room.Join(Player(2, 5, 0), nearby);

        room.BroadcastAttackAnimation(1, 1, 1); // 근접 무기: 대상 정보 없음

        S2CAttackAnimationBroadcast received = S2CAttackAnimationBroadcast.Decode(Assert.Single(nearby.BodiesOf(OpCode.Game_AttackAnimationBroadcast)));
        Assert.Equal(0, received.TargetType);
        Assert.Equal(0, received.TargetId);
    }

    private static PlayerInfo PassivePlayer(long id)
    {
        PlayerInfo player = Player(id);
        player.Level = 10;
        player.BaseStr = 10;
        player.BaseAgi = 20;
        player.BaseIntel = 10;
        PlayerCombatStats.ApplyLevelUp(player);
        return player;
    }

    [Fact]
    public void RefreshPassiveStats_NotifiesOwnerOfDefenseAndMaxMp_AndViewersOfMaxHp()
    {
        var room = CreateRoom();
        var owner = new FakeSender();
        var other = new FakeSender();
        PlayerInfo ownerInfo = PassivePlayer(1);
        room.Join(ownerInfo, owner);
        room.Join(PassivePlayer(2), other);
        int defenseBefore = ownerInfo.Defense;
        int maxMpBefore = ownerInfo.MaxMp;
        int maxHpBefore = ownerInfo.MaxHp;

        var book = new PlayerSkillBook();
        book.Learn("passive_steel_skin", SkillGrade.Advanced, 10);  // 방어력 +50%, 최대 체력 +6%
        book.Learn("passive_arcane_well", SkillGrade.Advanced, 10); // 최대 마나 +20%
        room.RefreshPassiveStats(1, book);

        Assert.True(ownerInfo.Defense > defenseBefore);
        Assert.True(ownerInfo.MaxMp > maxMpBefore);
        Assert.True(ownerInfo.MaxHp > maxHpBefore);

        S2CPlayerDefenseUpdate defense = S2CPlayerDefenseUpdate.Decode(Assert.Single(owner.BodiesOf(OpCode.Game_PlayerDefenseUpdate)));
        Assert.Equal(1, defense.PlayerId);
        Assert.Equal(ownerInfo.Defense, defense.Defense);
        Assert.Contains(OpCode.Game_PlayerMpUpdate, owner.OpCodes);
        Assert.DoesNotContain(OpCode.Game_PlayerDefenseUpdate, other.OpCodes); // 방어력/마나는 본인에게만 알린다
        Assert.DoesNotContain(OpCode.Game_PlayerMpUpdate, other.OpCodes);
    }

    [Fact]
    public void RefreshPassiveStats_WithNoChange_SendsNothing()
    {
        var room = CreateRoom();
        var owner = new FakeSender();
        room.Join(PassivePlayer(1), owner);

        room.RefreshPassiveStats(1, new PlayerSkillBook());

        Assert.DoesNotContain(OpCode.Game_PlayerDefenseUpdate, owner.OpCodes);
        Assert.DoesNotContain(OpCode.Game_PlayerMpUpdate, owner.OpCodes);
    }

    [Fact]
    public void RegenerateMana_ScalesWithPassiveManaRegenPercent()
    {
        var room = CreateRoom();
        PlayerInfo plain = ManaPlayer(1, 100, 0);
        PlayerInfo boosted = ManaPlayer(2, 100, 0);
        boosted.PassiveManaRegenPercent = 100f; // 회복 +100% = 2배
        room.Join(plain, new FakeSender());
        room.Join(boosted, new FakeSender());

        room.RegenerateMana(2f); // 기본 3.0%/초 -> 6, 패시브 +100% -> 12

        Assert.Equal(6, plain.CurrentMp);
        Assert.Equal(12, boosted.CurrentMp);
    }

    private static PlayerInfo ManaPlayer(long id, int maxMp, int currentMp)
    {
        PlayerInfo player = Player(id);
        player.MaxMp = maxMp;
        player.CurrentMp = currentMp;
        return player;
    }

    [Fact]
    public void TrySpendMana_DeductsAndNotifiesOnlyTheOwner()
    {
        var room = CreateRoom();
        var owner = new FakeSender();
        var other = new FakeSender();
        room.Join(ManaPlayer(1, 100, 100), owner);
        room.Join(ManaPlayer(2, 100, 100), other);

        Assert.True(room.TrySpendMana(1, 30));

        room.TryGetInfo(1, out PlayerInfo? info);
        Assert.Equal(70, info!.CurrentMp);
        Assert.Single(owner.OpCodes, OpCode.Game_PlayerMpUpdate);
        Assert.DoesNotContain(OpCode.Game_PlayerMpUpdate, other.OpCodes); // 마나는 본인에게만 알린다
    }

    [Fact]
    public void TrySpendMana_RejectsInsufficientDeadOrInvalidAmounts_AndKeepsMana()
    {
        var room = CreateRoom();
        room.Join(ManaPlayer(1, 100, 20), new FakeSender());
        room.Join(ManaPlayer(2, 100, 100), new FakeSender());
        room.TryGetInfo(2, out PlayerInfo? dead);
        dead!.CurrentHp = 0;

        Assert.False(room.TrySpendMana(1, 21));  // 모자람
        Assert.False(room.TrySpendMana(1, 0));   // 0 이하
        Assert.False(room.TrySpendMana(1, -5));
        Assert.False(room.TrySpendMana(2, 10));  // 사망
        Assert.False(room.TrySpendMana(999, 10)); // 방에 없음

        room.TryGetInfo(1, out PlayerInfo? info);
        Assert.Equal(20, info!.CurrentMp);
        Assert.True(room.TrySpendMana(1, 20)); // 정확히 남은 만큼은 쓸 수 있다
        Assert.Equal(0, info.CurrentMp);
    }

    [Fact]
    public void RegenerateMana_AddsPercentOfMaxPerSecond_AndKeepsFractions()
    {
        var room = CreateRoom();
        var owner = new FakeSender();
        room.Join(ManaPlayer(1, 100, 0), owner);
        room.TryGetInfo(1, out PlayerInfo? info);

        // 기본 설정은 초당 최대 마나의 3.0%(CombatTuning.ManaRegenPercentPerSecond) = 3.0/초.
        room.RegenerateMana(0.5f);
        Assert.Equal(1, info!.CurrentMp);  // 1.5 중 1만 더하고 소수점 0.5는 모아 둔다
        room.RegenerateMana(0.5f);
        Assert.Equal(3, info.CurrentMp);   // 0.5 + 1.5 = 2.0 -> 2가 더해진다

        Assert.Contains(OpCode.Game_PlayerMpUpdate, owner.OpCodes);
    }

    [Fact]
    public void RegenerateMana_StopsAtMax_ClearsRemainder_AndNotifiesWhenFull()
    {
        var room = CreateRoom();
        var owner = new FakeSender();
        room.Join(ManaPlayer(1, 100, 99), owner);
        room.TryGetInfo(1, out PlayerInfo? info);

        room.RegenerateMana(10f); // 25를 회복해야 하지만 최대 마나에서 멈춘다

        Assert.Equal(100, info!.CurrentMp);
        Assert.Equal(0f, info.ManaRegenRemainder);
        Assert.Contains(OpCode.Game_PlayerMpUpdate, owner.OpCodes); // 가득 찬 순간은 알림 간격과 무관하게 바로 알린다
    }

    [Fact]
    public void RegenerateMana_SkipsDeadAndFullPlayers()
    {
        var room = CreateRoom();
        var dead = new FakeSender();
        var full = new FakeSender();
        room.Join(ManaPlayer(1, 100, 10), dead);
        room.Join(ManaPlayer(2, 100, 100), full);
        room.TryGetInfo(1, out PlayerInfo? deadInfo);
        deadInfo!.CurrentHp = 0;

        room.RegenerateMana(5f);

        Assert.Equal(10, deadInfo.CurrentMp);                          // 죽은 동안은 회복하지 않는다
        Assert.DoesNotContain(OpCode.Game_PlayerMpUpdate, dead.OpCodes);
        Assert.DoesNotContain(OpCode.Game_PlayerMpUpdate, full.OpCodes); // 이미 가득 차 있으면 알릴 변화가 없다
    }
}
