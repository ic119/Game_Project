using GameServer.Monsters;
using GameServer.Networking;
using GameServer.Skills;
using Shared;
using Shared.Networking;
using Shared.Networking.Packets;

namespace GameServer.Tests;

// 스킬 시전 승인(습득/핫바/무기/시전 잠금/쿨다운/마나), 등급/패시브 보정, 범위 안 대상 찾기, 시전 모션 중계, 기본 공격(루트) 피해.
// 타격 시점 적용은 ClientSession이 맡아 여기서는 다루지 않는다.
// 픽스처 Items/ItemDefinitions.json의 test_weapon_ohs는 한손검, test_weapon_wand는 완드, test_weapon_common은 종류 미지정 무기다.
public class GameRoomSkillTests : IDisposable
{
    private sealed class FakeSender : ISessionSender
    {
        private readonly List<(OpCode OpCode, byte[] Body)> _sent = new();

        public IReadOnlyList<OpCode> OpCodes
        {
            get { lock (_sent) { return _sent.Select(f => f.OpCode).ToList(); } }
        }

        public void Send(OpCode opCode, byte[] body)
        {
            lock (_sent)
            {
                _sent.Add((opCode, body));
            }
        }
    }

    private const string Pierce = "ohs_pierce";           // 한손검 1단계: 마나 8, 쿨다운 5초, 잠금 0.6초, 배율 2.5
    private const string Whirlwind = "ohs_whirlwind";     // 한손검 2단계: 마나 13, 쿨다운 8초
    private const string Fireball = "wand_fireball";      // 불꽃 1단계(완드)

    private readonly CancellationTokenSource _lifetime = new();

    public void Dispose() => _lifetime.Cancel();

    private GameRoom CreateRoom() => new("test-map", new List<MonsterSpawnPointDefinition>(), _lifetime.Token);

    private static PlayerInfo Caster(long id, int level = 12, int mana = 100, string weapon = "test_weapon_ohs", float x = 0f, float z = 0f)
        => new()
        {
            PlayerId = id,
            Nickname = $"p{id}",
            MapId = "test-map",
            X = x,
            Z = z,
            MaxHp = 100,
            CurrentHp = 100,
            MaxMp = 100,
            CurrentMp = mana,
            Level = level,
            AttackPower = 10,
            WeaponItemId = weapon
        };

    // 주어진 스킬을 초급 Lv1로 습득하고 핫바 앞칸부터 올린 상태.
    private static PlayerSkillBook Book(params string[] hotbar)
    {
        var book = new PlayerSkillBook();
        foreach (string id in hotbar)
        {
            book.Learn(id);
        }

        Assert.True(book.TrySetHotbar(hotbar.Concat(Enumerable.Repeat(string.Empty, PlayerSkillBook.HotbarSize - hotbar.Length)).ToList()));
        return book;
    }

    private static SkillDefinition Skill(string id)
    {
        Assert.True(SkillCatalog.TryGet(id, out SkillDefinition skill));
        return skill;
    }

    [Fact]
    public void Accepted_SpendsManaAndStartsCooldown()
    {
        var room = CreateRoom();
        var sender = new FakeSender();
        PlayerInfo info = Caster(1);
        room.Join(info, sender, Book(Pierce));

        GameRoom.SkillCastResult result = room.TryBeginSkillCast(1, Pierce, rotationY: 30f);

        Assert.Equal(SkillCastStatus.Accepted, result.Status);
        Assert.Equal(Pierce, result.Skill!.Id);
        Assert.Equal(WeaponKind.OneHanded, result.Weapon);
        Assert.Equal(30f, result.RotationY);
        Assert.Equal(5f, result.CooldownSeconds, 3);
        Assert.Equal(100 - Skill(Pierce).ManaCost, info.CurrentMp);
        Assert.Contains(OpCode.Game_PlayerMpUpdate, sender.OpCodes);
    }

    [Fact]
    public void Rejects_NotLearnedAndNotOnHotbar_WithoutSpendingManaOrCooldown()
    {
        var room = CreateRoom();
        PlayerInfo info = Caster(1);
        var book = new PlayerSkillBook();
        book.Learn(Whirlwind); // 습득했지만 핫바에는 없음
        room.Join(info, new FakeSender(), book);

        Assert.Equal(SkillCastStatus.NotLearned, room.TryBeginSkillCast(1, Pierce, 0f).Status);
        Assert.Equal(SkillCastStatus.NotOnHotbar, room.TryBeginSkillCast(1, Whirlwind, 0f).Status);
        Assert.Equal(100, info.CurrentMp);

        // 핫바에 올리면 바로 쓸 수 있다 - 거부가 쿨다운을 남기지 않았다.
        Assert.True(book.TrySetHotbar(new[] { Whirlwind, "", "", "" }));
        Assert.Equal(SkillCastStatus.Accepted, room.TryBeginSkillCast(1, Whirlwind, 0f).Status);
    }

    [Fact]
    public void Rejects_UnknownIdsRootsAndPassives_AsNoSkill()
    {
        var room = CreateRoom();
        var book = Book(Pierce);
        book.Learn("passive_blade_mastery");
        room.Join(Caster(1), new FakeSender(), book);

        Assert.Equal(SkillCastStatus.NoSkill, room.TryBeginSkillCast(1, "no_such_skill", 0f).Status);
        Assert.Equal(SkillCastStatus.NoSkill, room.TryBeginSkillCast(1, "knight_slash", 0f).Status);
        Assert.Equal(SkillCastStatus.NoSkill, room.TryBeginSkillCast(1, "passive_blade_mastery", 0f).Status);
    }

    [Fact]
    public void Rejects_WhenWeaponDoesNotMatch_MagicNeedsWand()
    {
        var room = CreateRoom();
        PlayerInfo common = Caster(1, weapon: "test_weapon_common"); // 종류 미지정 무기
        PlayerInfo bare = Caster(2, weapon: string.Empty);           // 맨손
        PlayerInfo sword = Caster(3);                                // 한손검으로 마법 스킬
        PlayerInfo wand = Caster(4, weapon: "test_weapon_wand");     // 완드로 한손검 스킬/마법 스킬
        room.Join(common, new FakeSender(), Book(Pierce));
        room.Join(bare, new FakeSender(), Book(Pierce));
        room.Join(sword, new FakeSender(), Book(Fireball));
        room.Join(wand, new FakeSender(), Book(Pierce, Fireball));

        Assert.Equal(SkillCastStatus.WrongWeapon, room.TryBeginSkillCast(1, Pierce, 0f).Status);
        Assert.Equal(SkillCastStatus.WrongWeapon, room.TryBeginSkillCast(2, Pierce, 0f).Status);
        Assert.Equal(SkillCastStatus.WrongWeapon, room.TryBeginSkillCast(3, Fireball, 0f).Status);
        Assert.Equal(SkillCastStatus.WrongWeapon, room.TryBeginSkillCast(4, Pierce, 0f).Status);
        Assert.Equal(100, common.CurrentMp);
        Assert.Equal(100, sword.CurrentMp);

        Assert.Equal(SkillCastStatus.Accepted, room.TryBeginSkillCast(4, Fireball, 0f).Status);
    }

    [Fact]
    public void Rejects_InvalidRequests_AndDeadCasters()
    {
        var room = CreateRoom();
        PlayerInfo dead = Caster(1);
        dead.CurrentHp = 0;
        room.Join(dead, new FakeSender(), Book(Pierce));
        room.Join(Caster(2), new FakeSender(), Book(Pierce));

        Assert.Equal(SkillCastStatus.Dead, room.TryBeginSkillCast(1, Pierce, 0f).Status);
        Assert.Equal(SkillCastStatus.InvalidRequest, room.TryBeginSkillCast(999, Pierce, 0f).Status);
        Assert.Equal(SkillCastStatus.InvalidRequest, room.TryBeginSkillCast(2, Pierce, float.NaN).Status);
        Assert.Equal(SkillCastStatus.InvalidRequest, room.TryBeginSkillCast(2, Pierce, float.PositiveInfinity).Status);
        Assert.Equal(SkillCastStatus.InvalidRequest, room.TryBeginSkillCast(2, string.Empty, 0f).Status);
    }

    [Fact]
    public void Rejects_WhenManaIsInsufficient_WithoutStartingCooldown()
    {
        var room = CreateRoom();
        PlayerInfo info = Caster(1, mana: 5);
        room.Join(info, new FakeSender(), Book(Pierce));

        Assert.Equal(SkillCastStatus.NotEnoughMana, room.TryBeginSkillCast(1, Pierce, 0f).Status);
        Assert.Equal(5, info.CurrentMp);

        info.CurrentMp = 100;
        Assert.Equal(SkillCastStatus.Accepted, room.TryBeginSkillCast(1, Pierce, 0f).Status); // 거부는 쿨다운을 남기지 않는다
    }

    [Fact]
    public void Rejects_AnotherSkillDuringCastLock_ThenReportsCooldown()
    {
        var room = CreateRoom();
        room.Join(Caster(1), new FakeSender(), Book(Pierce, Whirlwind));

        Assert.Equal(SkillCastStatus.Accepted, room.TryBeginSkillCast(1, Pierce, 0f).Status);
        Assert.Equal(SkillCastStatus.Casting, room.TryBeginSkillCast(1, Whirlwind, 0f).Status); // 시전 모션 중

        Thread.Sleep(700); // 시전 잠금(0.6초 - 여유 0.1초)이 끝난 뒤

        GameRoom.SkillCastResult again = room.TryBeginSkillCast(1, Pierce, 0f);
        Assert.Equal(SkillCastStatus.OnCooldown, again.Status);
        Assert.InRange(again.CooldownSeconds, 3.5f, 5f);

        Assert.Equal(SkillCastStatus.Accepted, room.TryBeginSkillCast(1, Whirlwind, 0f).Status); // 다른 스킬은 따로 쿨다운
    }

    [Fact]
    public void Cooldown_IsNotBypassed_ByWeaponSwapHotbarMoveOrMapChange()
    {
        var room = CreateRoom();
        PlayerInfo info = Caster(1);
        PlayerSkillBook book = Book(Pierce, Fireball);
        room.Join(info, new FakeSender(), book);

        Assert.Equal(SkillCastStatus.Accepted, room.TryBeginSkillCast(1, Pierce, 0f).Status);
        Thread.Sleep(700);

        // 무기를 바꿨다가 돌아와도 같은 스킬의 쿨다운이다.
        info.WeaponItemId = "test_weapon_wand";
        Assert.Equal(SkillCastStatus.WrongWeapon, room.TryBeginSkillCast(1, Pierce, 0f).Status);
        info.WeaponItemId = "test_weapon_ohs";
        Assert.Equal(SkillCastStatus.OnCooldown, room.TryBeginSkillCast(1, Pierce, 0f).Status);

        // 핫바 칸을 옮겨도 쿨다운은 스킬 id에 붙어 있다.
        Assert.True(book.TrySetHotbar(new[] { "", "", Pierce, "" }));
        Assert.Equal(SkillCastStatus.OnCooldown, room.TryBeginSkillCast(1, Pierce, 0f).Status);

        // 다른 맵(방)으로 옮겨도 같은 스킬 상태를 가져가므로 쿨다운이 이어진다.
        var sender = new FakeSender();
        room.Join(info, sender, book);
        Assert.True(room.Remove(1, sender));
        var other = new GameRoom("other-map", new List<MonsterSpawnPointDefinition>(), _lifetime.Token);
        other.Join(info, sender, book);
        Assert.Equal(SkillCastStatus.OnCooldown, other.TryBeginSkillCast(1, Pierce, 0f).Status);
    }

    [Fact]
    public void GradeAndPassive_ScaleManaCooldownAndDamage()
    {
        var room = CreateRoom();
        PlayerInfo info = Caster(1);
        var book = new PlayerSkillBook();
        book.Learn(Pierce, SkillGrade.Intermediate, 1);
        Assert.True(book.TrySetHotbar(new[] { Pierce, "", "", "" }));
        room.Join(info, new FakeSender(), book);

        // 중급 Lv1: 쿨다운 x0.95, 마나 x1.05(8.4 -> 8), 피해 x1.22.
        GameRoom.SkillCastResult cast = room.TryBeginSkillCast(1, Pierce, 0f);
        Assert.Equal(SkillCastStatus.Accepted, cast.Status);
        Assert.Equal(4.75f, cast.CooldownSeconds, 3);
        Assert.Equal(92, info.CurrentMp);
        Assert.Equal(1.22f, cast.Modifiers.DamageScale, 3);
        Assert.Equal(61, GameRoom.CalculateSkillAttackPower(20, cast.Skill!, cast.Modifiers.DamageScale)); // 20 x 2.5 x 1.22 = 61

        // 블레이드 마스터리 초급 Lv10(주 효과 30%: 쿨다운 -14% x 0.3 = -4.2%)은 한손검 스킬에만 붙는다.
        book.Learn("passive_blade_mastery", SkillGrade.Beginner, 10);
        SkillModifiers pierce = book.GetModifiers(Skill(Pierce), SkillProgression.Current);
        Assert.Equal(0.95f * (1f - 0.042f), pierce.CooldownScale, 3);
        Assert.Equal(1f, book.GetModifiers(Skill(Fireball), SkillProgression.Current).CooldownScale, 3);
    }

    [Fact]
    public void Modifiers_RespectCooldownAndManaFloors_AndLengthPassive()
    {
        var book = new PlayerSkillBook();
        book.Learn("spear_flurry");
        book.Learn("passive_dragonlance_mastery", SkillGrade.Advanced, 10); // 직선 길이 +40%
        book.Learn("passive_titan_might", SkillGrade.Advanced, 10);         // 양손검 전용이라 창에는 붙지 않는다

        SkillModifiers spear = book.GetModifiers(Skill("spear_flurry"), SkillProgression.Current);
        Assert.Equal(1.4f, spear.LengthScale, 3);
        Assert.Equal(1.04f, spear.DamageScale, 3); // 랜스 마스터리 부 효과 1(창 피해 +4%)만 붙고 소드 마스터리(+16%)는 붙지 않는다

        // 쿨다운 하한 0.6, 마나 하한 0.5 - 감소 패시브를 아무리 쌓아도 그 아래로 내려가지 않는다.
        var floors = new SkillModifiers(1f, 0.6f, 0.5f, 1f);
        Assert.Equal(4, floors.ApplyManaCost(8)); // 8 x 0.5
        Assert.Equal(1, new SkillModifiers(1f, 1f, 0.01f, 1f).ApplyManaCost(5)); // 최소 1
    }

    [Fact]
    public void Dash_CancelsCastInProgress_ReleasesLockButKeepsCooldown()
    {
        var room = CreateRoom();
        room.Join(Caster(1), new FakeSender(), Book(Pierce, Whirlwind));

        GameRoom.SkillCastResult cast = room.TryBeginSkillCast(1, Pierce, 0f);
        Assert.True(room.IsCastActive(1, cast.CancelSerial));
        Assert.Equal(SkillCastStatus.Casting, room.TryBeginSkillCast(1, Whirlwind, 0f).Status);

        Assert.True(room.RegisterDash(1));

        Assert.False(room.IsCastActive(1, cast.CancelSerial));                                // 남은 타격은 무효
        Assert.Equal(SkillCastStatus.OnCooldown, room.TryBeginSkillCast(1, Pierce, 0f).Status);   // 쿨다운은 그대로
        Assert.Equal(SkillCastStatus.Accepted, room.TryBeginSkillCast(1, Whirlwind, 0f).Status);  // 시전 잠금은 풀렸다
    }

    [Fact]
    public void RejectedDash_DoesNotCancelCast()
    {
        var room = CreateRoom();
        room.Join(Caster(1), new FakeSender(), Book(Pierce));

        Assert.True(room.RegisterDash(1));
        GameRoom.SkillCastResult cast = room.TryBeginSkillCast(1, Pierce, 0f);

        Assert.False(room.RegisterDash(1)); // 대쉬 쿨다운 중
        Assert.True(room.IsCastActive(1, cast.CancelSerial));
    }

    // 시전 잠금 여유(0.1초) 때문에 다음 시전이 앞 시전의 마지막 타격보다 먼저 승인될 수 있다 - 새 시전은 앞 시전의 남은 타격을 취소하지 않는다.
    [Fact]
    public void NewCast_DoesNotCancelThePreviousCastsRemainingHits()
    {
        var room = CreateRoom();
        room.Join(Caster(1), new FakeSender(), Book(Pierce, Whirlwind));

        GameRoom.SkillCastResult first = room.TryBeginSkillCast(1, Pierce, 0f);
        Thread.Sleep(700);
        GameRoom.SkillCastResult second = room.TryBeginSkillCast(1, Whirlwind, 0f);

        Assert.Equal(SkillCastStatus.Accepted, second.Status);
        Assert.NotEqual(first.CastSerial, second.CastSerial);
        Assert.True(room.IsCastActive(1, first.CancelSerial));
        Assert.True(room.IsCastActive(1, second.CancelSerial));
    }

    [Fact]
    public void LeavingTheRoom_EndsRemainingHits()
    {
        var room = CreateRoom();
        var sender = new FakeSender();
        room.Join(Caster(1), sender, Book(Pierce));

        GameRoom.SkillCastResult cast = room.TryBeginSkillCast(1, Pierce, 0f);
        Assert.True(room.Remove(1, sender));

        Assert.False(room.IsCastActive(1, cast.CancelSerial));
    }

    [Fact]
    public void BroadcastSkillCast_ReachesViewersButNotTheCasterOrFarPlayers()
    {
        var room = CreateRoom();
        var caster = new FakeSender();
        var nearby = new FakeSender();
        var far = new FakeSender();
        room.Join(Caster(1), caster, Book(Pierce));
        room.Join(Caster(2, x: 10f), nearby);
        room.Join(Caster(3, x: 500f), far);

        GameRoom.SkillCastResult cast = room.TryBeginSkillCast(1, Pierce, 45f);
        room.BroadcastSkillCast(1, cast);

        Assert.Single(nearby.OpCodes, OpCode.Game_SkillCastBroadcast);
        Assert.DoesNotContain(OpCode.Game_SkillCastBroadcast, caster.OpCodes);
        Assert.DoesNotContain(OpCode.Game_SkillCastBroadcast, far.OpCodes);
    }

    [Fact]
    public void FindSkillTargets_ReturnsAliveMonstersInsideShape_NearestFirst_CappedByMaxTargets()
    {
        var point = new MonsterSpawnPointDefinition
        {
            PointId = "skill-test-point",
            X = 0f,
            Z = 0f,
            MaxAlive = 3,
            RespawnSeconds = 999f,
            SpawnJitterRadius = 0f,
            Entries = new List<MonsterSpawnEntry> { new() { MonsterType = "TestMonster", Weight = 1 } }
        };
        var room = new GameRoom("skill-test-map", new List<MonsterSpawnPointDefinition> { point }, _lifetime.Token);

        // 몬스터는 감지 범위(5m) 밖인 (30, 0)의 플레이어에게는 반응하지 않고 스폰 지점(0, 0)에 모여 있다.
        PlayerInfo watcher = Caster(1, x: 30f);
        watcher.MapId = "skill-test-map";
        var (_, monsters) = room.Join(watcher, new FakeSender());
        Assert.Equal(3, monsters.Count);

        SkillDefinition whirlwind = Skill(Whirlwind); // 자신 중심 반지름 2.5m 원

        List<long> nearOrigin = room.FindSkillTargets(whirlwind, 0f, 0f, 0f);
        Assert.Equal(3, nearOrigin.Count);
        Assert.Equal(nearOrigin.Count, nearOrigin.Distinct().Count());

        Assert.Empty(room.FindSkillTargets(whirlwind, 20f, 20f, 0f)); // 범위 밖

        SkillDefinition pierce = Skill(Pierce); // 직선 3.5m
        Assert.Equal(3, room.FindSkillTargets(pierce, 0f, -2f, 0f).Count);  // 앞쪽으로 향하면 맞는다
        Assert.Empty(room.FindSkillTargets(pierce, 0f, -2f, 180f));         // 반대쪽을 보면 맞지 않는다

        // 직선 길이 보정: 4.5m 뒤(3.5 + 몸집 0.5 밖)에서는 닿지 않다가 길이 +40%(4.9m)면 닿는다.
        Assert.Empty(room.FindSkillTargets(pierce, 0f, -4.5f, 0f));
        Assert.Equal(3, room.FindSkillTargets(pierce, 0f, -4.5f, 0f, lengthScale: 1.4f).Count);
    }

    [Theory]
    [InlineData(10, 1.8f, 1f, 18)]
    [InlineData(10, 1.5f, 1f, 15)]
    [InlineData(7, 2.5f, 1f, 18)]   // 17.5 -> 반올림(짝수 쪽 반올림이 아닌 MathF.Round 기본: 18)
    [InlineData(0, 3.5f, 1f, 1)]    // 최소 1
    [InlineData(20, 2.5f, 1.62f, 81)] // 고급 Lv10 배율: 20 x 2.5 x 1.62 = 81
    public void CalculateSkillAttackPower_ScalesAndRoundsWithMinimumOne(int attack, float multiplier, float damageScale, int expected)
    {
        var skill = new SkillDefinition { DamageMultiplier = multiplier };

        Assert.Equal(expected, GameRoom.CalculateSkillAttackPower(attack, skill, damageScale));
    }

    // 무기를 들고 하는 기본 공격은 루트(나이트 슬래시/아케인 볼트, 배율 1.0)가 대체한다 - 초급 Lv1이면 예전 기본 공격과 같은 피해다.
    [Fact]
    public void BasicAttack_UsesBuildRoot_AndMatchesOldDamageAtBeginnerLevel1()
    {
        var room = CreateRoom();
        PlayerInfo sword = Caster(1);
        PlayerInfo wand = Caster(2, weapon: "test_weapon_wand");
        PlayerInfo bare = Caster(3, weapon: string.Empty);
        room.Join(sword, new FakeSender());
        room.Join(wand, new FakeSender());
        room.Join(bare, new FakeSender());

        Assert.Equal(10, room.CalculateBasicAttackPower(1, sword));
        Assert.Equal(10, room.CalculateBasicAttackPower(2, wand));
        Assert.Equal(10, room.CalculateBasicAttackPower(3, bare));

        // 루트는 처음부터 습득한 상태다.
        Assert.False(new PlayerSkillBook().Learn("knight_slash"));

        // 공격력 % 패시브(블레이드 마스터리 고급 부 효과 +5%)는 기본 공격에도 붙는다: 20 x 1.05 = 21.
        PlayerInfo grown = Caster(4);
        grown.AttackPower = 20;
        var book = new PlayerSkillBook();
        book.Learn("passive_blade_mastery", SkillGrade.Advanced, 10);
        room.Join(grown, new FakeSender(), book);
        Assert.Equal(21, room.CalculateBasicAttackPower(4, grown));
    }
}
