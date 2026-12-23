using GameServer.Monsters;
using GameServer.Networking;
using GameServer.Skills;
using Shared.Networking;
using Shared.Networking.Packets;

namespace GameServer.Tests;

// 스킬 숙련과 승급(단계 4): 적립 규칙(시전당 +1, 인정 간격, 저레벨 절반, 소환수/보상 0 제외), 레벨업, 승급 대기와 승급,
// 역할별 중급 -> 고급 조건, 연동 패시브 적립/승급, 저장 왕복(재접속 후 유지), 몬스터 적중 정보와 알림 패킷.
// 요구량은 실제 설정(Skills/SkillProgression.json)이다: 1티어 초급 Lv1 칸 7, 초급 -> 중급 마무리 처치 30회.
public class SkillProficiencyTests : IDisposable
{
    private const string Pierce = "ohs_pierce";          // 한손검 1티어, 견제, 쿨다운 5초
    private const string Flurry = "spear_flurry";        // 창 1티어, 연타 3타
    private const string KnightSlash = "knight_slash";   // 물리 루트(기본 공격)
    private const string Fireball = "wand_fireball";     // 불꽃 1티어
    private const string BladeMastery = "passive_blade_mastery";         // 한손검 갈래 적중
    private const string BattleTempering = "passive_battle_tempering";   // 물리 빌드 적중
    private const string SteelSkin = "passive_steel_skin";               // 피격
    private const string Moonlight = "passive_moonlight_meditation";     // 마나 소모

    private static readonly SkillProgressionConfig Config = SkillProgression.Current;
    private static readonly long Hour = TimeSpan.FromHours(1).Ticks;

    private readonly CancellationTokenSource _lifetime = new();

    public void Dispose() => _lifetime.Cancel();

    private static SkillDefinition Skill(string id)
    {
        Assert.True(SkillCatalog.TryGet(id, out SkillDefinition skill));
        return skill;
    }

    private static SkillProgress Progress(PlayerSkillBook book, string id)
    {
        Assert.True(book.TryGetProgress(id, out SkillProgress progress));
        return progress;
    }

    // 저장 데이터로 원하는 진행도를 만든다(재접속 복원과 같은 경로).
    private static PlayerSkillBook BookWith(params (string Id, SkillGrade Grade, int Level, int Proficiency, int Promotion)[] skills)
        => PlayerSkillBook.FromSaveData(
            new SkillSaveData(1, skills.Select(s => new SkillSaveEntry(s.Id, (int)s.Grade, s.Level, s.Proficiency, s.Promotion, null)).ToList()),
            out _);

    // 캐릭터 10레벨이 몬스터(레벨 monsterLevel)들을 한 타격씩 맞힌 시전. kills개는 마지막 타격으로 처치했다.
    private static SkillCastOutcome Hits(int monsters = 1, int kills = 0, int monsterLevel = 10, int casterLevel = 10, float hpRatio = 1f, bool counts = true)
    {
        var outcome = new SkillCastOutcome(casterLevel) { Completed = true };
        for (int i = 0; i < monsters; i++)
        {
            outcome.RecordHit(i + 1, counts, monsterLevel, hpRatio, killed: i < kills, isLastHit: true, Config.PokeKillHpRatio);
        }

        return outcome;
    }

    // ---------------- 적립 ----------------

    [Fact]
    public void Cast_AddsOnePerCast_RegardlessOfTargetCount()
    {
        var book = BookWith((Pierce, SkillGrade.Beginner, 1, 0, 0));

        SkillProgressReport report = book.RecordCast(Skill(Pierce), Hits(monsters: 3), manaSpent: 8, castUtcTicks: Hour, Config);

        Assert.Contains(Pierce, report.ChangedSkillIds);
        Assert.Equal(1, Progress(book, Pierce).Proficiency);
    }

    [Fact]
    public void Cast_WithoutCountableHit_AddsNothing_SummonsAndZeroRewardAreExcluded()
    {
        var book = BookWith((Pierce, SkillGrade.Beginner, 1, 0, 0));
        long before = book.Revision;

        Assert.False(book.RecordCast(Skill(Pierce), Hits(counts: false), 8, Hour, Config).HasChanges);
        Assert.False(book.RecordCast(Skill(Pierce), new SkillCastOutcome(10), 8, 2 * Hour, Config).HasChanges);

        Assert.Equal(0, Progress(book, Pierce).Proficiency);
        Assert.Equal(before, book.Revision);
    }

    [Fact]
    public void Cast_IsRecognizedOnlyAfterEightyPercentOfBaseCooldown()
    {
        var book = BookWith((Pierce, SkillGrade.Beginner, 1, 0, 0));
        long start = Hour;

        book.RecordCast(Skill(Pierce), Hits(), 8, start, Config);
        book.RecordCast(Skill(Pierce), Hits(), 8, start + TimeSpan.FromSeconds(3.9).Ticks, Config); // 5초 x 0.8 = 4초 전
        Assert.Equal(1, Progress(book, Pierce).Proficiency);

        book.RecordCast(Skill(Pierce), Hits(), 8, start + TimeSpan.FromSeconds(4.0).Ticks, Config);
        Assert.Equal(2, Progress(book, Pierce).Proficiency);
    }

    [Fact]
    public void BasicAttackRoot_HasNoCooldown_SoEveryHitCounts()
    {
        var book = new PlayerSkillBook();

        book.RecordCast(Skill(KnightSlash), Hits(), 0, Hour, Config);
        book.RecordCast(Skill(KnightSlash), Hits(), 0, Hour, Config);

        Assert.Equal(2, Progress(book, KnightSlash).Proficiency);
    }

    [Fact]
    public void LowLevelTargetsOnly_CountHalf()
    {
        var book = BookWith((Pierce, SkillGrade.Beginner, 1, 0, 0));

        // 캐릭터 20레벨, 몬스터 15레벨(5 낮음) -> 2회당 +1.
        for (int i = 1; i <= 4; i++)
        {
            book.RecordCast(Skill(Pierce), Hits(monsterLevel: 15, casterLevel: 20), 8, i * Hour, Config);
        }

        Assert.Equal(2, Progress(book, Pierce).Proficiency);

        // 하나라도 4레벨 차 이내면 온전히 +1.
        var mixed = new SkillCastOutcome(20);
        mixed.RecordHit(1, true, 15, 1f, false, true, Config.PokeKillHpRatio);
        mixed.RecordHit(2, true, 16, 1f, false, true, Config.PokeKillHpRatio);
        book.RecordCast(Skill(Pierce), mixed, 8, 5 * Hour, Config);
        Assert.Equal(3, Progress(book, Pierce).Proficiency);
    }

    // ---------------- 레벨업과 승급 ----------------

    [Fact]
    public void FillingCell_LevelsUp()
    {
        var book = BookWith((Pierce, SkillGrade.Beginner, 1, 6, 0)); // Lv1 칸 7

        book.RecordCast(Skill(Pierce), Hits(), 8, Hour, Config);

        SkillProgress progress = Progress(book, Pierce);
        Assert.Equal((SkillGrade.Beginner, 2, 0), (progress.Grade, progress.Level, progress.Proficiency));
    }

    // 초급 Lv10 칸을 채워도 마무리 처치가 모자라면 승급 대기, 조건이 차는 시전에서 바로 중급 Lv1로 오른다.
    [Fact]
    public void BeginnerLevel10_WaitsForFinishingKills_ThenPromotesToIntermediateLevel1()
    {
        int cell = Config.RequiredActiveUses(1, SkillGrade.Beginner, 10);          // 31
        int needed = Config.PromotionCount(1, SkillGrade.Beginner);               // 30
        var book = BookWith((Pierce, SkillGrade.Beginner, 10, cell - 1, needed - 1));

        SkillProgressReport waiting = book.RecordCast(Skill(Pierce), Hits(), 8, Hour, Config);
        SkillProgress pending = Progress(book, Pierce);
        Assert.Empty(waiting.GradeUps);
        Assert.Equal((SkillGrade.Beginner, 10, cell, needed - 1), (pending.Grade, pending.Level, pending.Proficiency, pending.PromotionProgress));

        // 대기 중에는 숙련도가 칸을 넘어 쌓이지 않는다.
        book.RecordCast(Skill(Pierce), Hits(), 8, 2 * Hour, Config);
        Assert.Equal(cell, Progress(book, Pierce).Proficiency);

        SkillProgressReport promoted = book.RecordCast(Skill(Pierce), Hits(kills: 1), 8, 3 * Hour, Config);
        SkillProgress after = Progress(book, Pierce);
        Assert.Equal((Pierce, SkillGrade.Intermediate), Assert.Single(promoted.GradeUps));
        Assert.Equal((SkillGrade.Intermediate, 1, 0, 0), (after.Grade, after.Level, after.Proficiency, after.PromotionProgress));
    }

    [Fact]
    public void PromotionCounter_CountsOncePerCast_AndStopsAtRequiredCount()
    {
        int needed = Config.PromotionCount(1, SkillGrade.Beginner);
        var book = BookWith((Pierce, SkillGrade.Beginner, 3, 0, needed - 1));

        book.RecordCast(Skill(Pierce), Hits(monsters: 3, kills: 3), 8, Hour, Config);   // 3마리 처치도 시전당 1회
        Assert.Equal(needed, Progress(book, Pierce).PromotionProgress);

        book.RecordCast(Skill(Pierce), Hits(kills: 1), 8, 2 * Hour, Config);
        Assert.Equal(needed, Progress(book, Pierce).PromotionProgress);
    }

    // 마무리 처치는 시전의 마지막 타격으로 처치했을 때만 센다(다단 히트 스킬의 앞 타격 처치는 세지 않는다).
    [Fact]
    public void FinishingKill_CountsOnlyOnTheCastsLastHit()
    {
        var book = BookWith((Flurry, SkillGrade.Beginner, 1, 0, 0));
        Assert.Equal(3, Skill(Flurry).Hits);

        var earlyKill = new SkillCastOutcome(10) { Completed = true };
        earlyKill.RecordHit(1, true, 10, 1f, killed: true, isLastHit: false, Config.PokeKillHpRatio);
        book.RecordCast(Skill(Flurry), earlyKill, 6, Hour, Config);
        Assert.Equal(0, Progress(book, Flurry).PromotionProgress);

        var lastKill = new SkillCastOutcome(10) { Completed = true };
        lastKill.RecordHit(1, true, 10, 1f, killed: false, isLastHit: false, Config.PokeKillHpRatio);
        lastKill.RecordHit(1, true, 10, 0.2f, killed: true, isLastHit: true, Config.PokeKillHpRatio);
        book.RecordCast(Skill(Flurry), lastKill, 6, 2 * Hour, Config);
        Assert.Equal(1, Progress(book, Flurry).PromotionProgress);
    }

    [Fact]
    public void IntermediateLevel10_PromotesToAdvanced_AndAdvancedLevel10IsTheMax()
    {
        int cell = Config.RequiredActiveUses(1, SkillGrade.Intermediate, 10);
        int needed = Config.PromotionCount(1, SkillGrade.Intermediate);
        var book = BookWith((Pierce, SkillGrade.Intermediate, 10, cell - 1, needed));

        SkillProgressReport report = book.RecordCast(Skill(Pierce), Hits(), 8, Hour, Config);
        Assert.Equal((Pierce, SkillGrade.Advanced), Assert.Single(report.GradeUps));

        // 고급은 Lv9 칸을 채우면 Lv10(최대)이고, 그 뒤로는 더 쌓이지 않는다.
        var maxBook = BookWith((Pierce, SkillGrade.Advanced, 9, Config.RequiredActiveUses(1, SkillGrade.Advanced, 9) - 1, 0));
        maxBook.RecordCast(Skill(Pierce), Hits(kills: 1), 8, Hour, Config);
        SkillProgress max = Progress(maxBook, Pierce);
        Assert.Equal((SkillGrade.Advanced, 10, 0), (max.Grade, max.Level, max.Proficiency));

        long revision = maxBook.Revision;
        SkillProgressReport none = maxBook.RecordCast(Skill(Pierce), Hits(kills: 1), 8, 2 * Hour, Config);
        Assert.DoesNotContain(Pierce, none.ChangedSkillIds);
        Assert.Empty(none.GradeUps);
        Assert.Equal(revision, maxBook.Revision);
    }

    // ---------------- 승급 조건 ----------------

    [Fact]
    public void BeginnerCondition_IsFinishingKill()
    {
        Assert.True(PlayerSkillBook.MeetsPromotionCondition(Skill(Pierce), SkillGrade.Beginner, Hits(kills: 1)));
        Assert.False(PlayerSkillBook.MeetsPromotionCondition(Skill(Pierce), SkillGrade.Beginner, Hits(monsters: 3)));
        Assert.False(PlayerSkillBook.MeetsPromotionCondition(Skill(Pierce), SkillGrade.Advanced, Hits(kills: 1)));
    }

    [Fact]
    public void IntermediateCondition_FollowsRole()
    {
        static SkillDefinition Role(string role, int maxTargets = 8, int hits = 1) => new() { Id = "x", Role = role, MaxTargets = maxTargets, Hits = hits };
        const SkillGrade mid = SkillGrade.Intermediate;

        // 견제: 체력 30% 이하 몬스터 처치.
        Assert.True(PlayerSkillBook.MeetsPromotionCondition(Role("Poke"), mid, Hits(kills: 1, hpRatio: 0.3f)));
        Assert.False(PlayerSkillBook.MeetsPromotionCondition(Role("Poke"), mid, Hits(kills: 1, hpRatio: 0.31f)));

        // 단일집중: 동급 이상(몬스터 레벨 >= 캐릭터 레벨) 처치.
        Assert.True(PlayerSkillBook.MeetsPromotionCondition(Role("Focus"), mid, Hits(kills: 1, monsterLevel: 10, casterLevel: 10)));
        Assert.False(PlayerSkillBook.MeetsPromotionCondition(Role("Focus"), mid, Hits(kills: 1, monsterLevel: 9, casterLevel: 10)));

        // 광역 3마리, 관통 2마리, 폭발 2마리 처치.
        Assert.True(PlayerSkillBook.MeetsPromotionCondition(Role("Area"), mid, Hits(monsters: 3)));
        Assert.False(PlayerSkillBook.MeetsPromotionCondition(Role("Area"), mid, Hits(monsters: 2)));
        Assert.True(PlayerSkillBook.MeetsPromotionCondition(Role("Pierce"), mid, Hits(monsters: 2)));
        Assert.True(PlayerSkillBook.MeetsPromotionCondition(Role("Burst"), mid, Hits(monsters: 2, kills: 2)));
        Assert.False(PlayerSkillBook.MeetsPromotionCondition(Role("Burst"), mid, Hits(monsters: 2, kills: 1)));

        // 채널: 끝까지 유지하며 2마리.
        SkillCastOutcome cancelled = Hits(monsters: 2);
        cancelled.Completed = false;
        Assert.True(PlayerSkillBook.MeetsPromotionCondition(Role("Channel"), mid, Hits(monsters: 2)));
        Assert.False(PlayerSkillBook.MeetsPromotionCondition(Role("Channel"), mid, cancelled));

        // 연타: 한 대상이 모든 타수를 맞음.
        var combo = new SkillCastOutcome(10);
        for (int i = 0; i < 3; i++)
        {
            combo.RecordHit(1, true, 10, 1f, false, i == 2, Config.PokeKillHpRatio);
        }
        combo.RecordHit(2, true, 10, 1f, false, true, Config.PokeKillHpRatio);
        Assert.True(PlayerSkillBook.MeetsPromotionCondition(Role("Combo", hits: 3), mid, combo));
        Assert.False(PlayerSkillBook.MeetsPromotionCondition(Role("Combo", hits: 4), mid, combo));

        // 여러 대상이 필요한 역할인데 최대 대상이 3 이하면 동급 이상 처치로 대신한다. 역할이 없는 루트도 같다.
        Assert.False(PlayerSkillBook.MeetsPromotionCondition(Role("Area", maxTargets: 3), mid, Hits(monsters: 3)));
        Assert.True(PlayerSkillBook.MeetsPromotionCondition(Role("Area", maxTargets: 3), mid, Hits(kills: 1)));
        Assert.True(PlayerSkillBook.MeetsPromotionCondition(Skill(KnightSlash), mid, Hits(kills: 1)));
    }

    // ---------------- 패시브 ----------------

    [Fact]
    public void Passives_AccrueFromLinkedHits_AndBuildHitIgnoresBasicAttacks()
    {
        var book = BookWith((Pierce, SkillGrade.Beginner, 1, 0, 0), (BladeMastery, SkillGrade.Beginner, 1, 0, 0),
            (BattleTempering, SkillGrade.Beginner, 1, 0, 0), (Fireball, SkillGrade.Beginner, 1, 0, 0));

        book.RecordCast(Skill(Pierce), Hits(), 8, Hour, Config);
        Assert.Equal(1, Progress(book, BladeMastery).Proficiency);       // 같은 갈래
        Assert.Equal(1, Progress(book, BattleTempering).Proficiency);    // 같은 빌드

        book.RecordCast(Skill(KnightSlash), Hits(), 0, Hour, Config);    // 루트(기본 공격)는 빌드 적중으로 치지 않는다
        book.RecordCast(Skill(Fireball), Hits(), 8, Hour, Config);       // 다른 빌드/갈래
        Assert.Equal(1, Progress(book, BladeMastery).Proficiency);
        Assert.Equal(1, Progress(book, BattleTempering).Proficiency);
    }

    [Fact]
    public void ManaPassive_AccruesManaSpentByHittingCasts()
    {
        var book = BookWith((Fireball, SkillGrade.Beginner, 1, 0, 0), (Moonlight, SkillGrade.Beginner, 1, 0, 0));

        book.RecordCast(Skill(Fireball), Hits(), manaSpent: 8, Hour, Config);
        book.RecordCast(Skill(Fireball), new SkillCastOutcome(10), manaSpent: 8, 2 * Hour, Config); // 빗나간 시전은 세지 않는다

        Assert.Equal(8, Progress(book, Moonlight).Proficiency);
    }

    [Fact]
    public void DamagedPassive_CountsSameMonsterOncePerSecond()
    {
        var book = BookWith((SteelSkin, SkillGrade.Beginner, 1, 0, 0));
        long now = Hour;

        Assert.True(book.RecordDamaged(1, now, Config).HasChanges);
        Assert.False(book.RecordDamaged(1, now + TimeSpan.FromSeconds(0.5).Ticks, Config).HasChanges);
        Assert.True(book.RecordDamaged(2, now + TimeSpan.FromSeconds(0.5).Ticks, Config).HasChanges);   // 다른 몬스터
        Assert.True(book.RecordDamaged(1, now + TimeSpan.FromSeconds(1.0).Ticks, Config).HasChanges);

        Assert.Equal(3, Progress(book, SteelSkin).Proficiency);
    }

    // 패시브는 연동 액티브(갈래 패시브는 그 갈래의 액티브)가 다음 등급 이상이어야 승급한다. 액티브가 오르면 대기 중이던 패시브도 바로 오른다.
    [Fact]
    public void PassivePromotion_WaitsForLinkedActiveGrade()
    {
        int passiveCell = Config.RequiredPassiveProgress(PassiveProgressEvent.BranchHit, SkillGrade.Beginner, 10);
        int activeCell = Config.RequiredActiveUses(1, SkillGrade.Beginner, 10);
        int needed = Config.PromotionCount(1, SkillGrade.Beginner);
        var book = BookWith((Pierce, SkillGrade.Beginner, 10, activeCell - 2, needed),
            (BladeMastery, SkillGrade.Beginner, 10, passiveCell - 1, 0));

        book.RecordCast(Skill(Pierce), Hits(), 8, Hour, Config);
        SkillProgress waiting = Progress(book, BladeMastery);
        Assert.Equal((SkillGrade.Beginner, 10, passiveCell), (waiting.Grade, waiting.Level, waiting.Proficiency));

        SkillProgressReport report = book.RecordCast(Skill(Pierce), Hits(), 8, 2 * Hour, Config);
        Assert.Equal(SkillGrade.Intermediate, Progress(book, Pierce).Grade);
        Assert.Equal(SkillGrade.Intermediate, Progress(book, BladeMastery).Grade);
        Assert.Equal(new[] { (Pierce, SkillGrade.Intermediate), (BladeMastery, SkillGrade.Intermediate) }, report.GradeUps);
    }

    // ---------------- 저장 ----------------

    [Fact]
    public void Progress_SurvivesSaveAndRestore()
    {
        var book = BookWith((Pierce, SkillGrade.Beginner, 1, 6, 0));
        book.RecordCast(Skill(Pierce), Hits(kills: 1), 8, Hour, Config);
        book.RecordCast(Skill(Pierce), Hits(kills: 1), 8, 2 * Hour, Config);

        PlayerSkillBook restored = PlayerSkillBook.FromSaveData(book.CreateSaveData(), out _);

        SkillProgress progress = Progress(restored, Pierce);
        Assert.Equal((SkillGrade.Beginner, 2, 1, 2), (progress.Grade, progress.Level, progress.Proficiency, progress.PromotionProgress));
        Assert.Equal(book.Revision, restored.Revision);
    }

    // ---------------- 방: 적중 정보와 알림 ----------------

    private GameRoom RoomWith(string monsterType, out long monsterId, params (long Id, float X, ISessionSender Sender, PlayerSkillBook? Book)[] players)
    {
        var point = new MonsterSpawnPointDefinition
        {
            PointId = "proficiency-test-point",
            MaxAlive = 1,
            RespawnSeconds = 999f,
            SpawnJitterRadius = 0f,
            Entries = new List<MonsterSpawnEntry> { new() { MonsterType = monsterType, Weight = 1 } }
        };
        var room = new GameRoom("proficiency-test-map", new List<MonsterSpawnPointDefinition> { point }, _lifetime.Token);
        monsterId = 0;
        foreach (var (id, x, sender, book) in players)
        {
            var info = new PlayerInfo { PlayerId = id, Nickname = $"p{id}", MapId = "proficiency-test-map", X = x, MaxHp = 100, CurrentHp = 100, Level = 10, AttackPower = 10 };
            var (_, monsters) = room.Join(info, sender, book ?? new PlayerSkillBook());
            if (monsters.Count > 0)
            {
                monsterId = monsters.Single().MonsterId;
            }
        }

        return room;
    }

    [Fact]
    public void ApplyMonsterAttack_ReportsLevelAndHpRatio_ForProgress()
    {
        // TestMonster: 체력 100, 방어력 2, 레벨 10, 경험치 50.
        GameRoom room = RoomWith("TestMonster", out long monsterId, (1, 0f, new RecordingSender(), null));

        MonsterAttackResult first = room.ApplyMonsterAttack(monsterId, 1, 52, 0);
        Assert.True(first.Hit && first.CountsForSkillProgress && !first.MonsterDied);
        Assert.Equal(10, first.MonsterLevel);
        Assert.Equal(1f, first.HpRatioBeforeHit, 3);

        MonsterAttackResult second = room.ApplyMonsterAttack(monsterId, 1, 52, 0);
        Assert.True(second.Hit && second.MonsterDied);
        Assert.Equal(0.5f, second.HpRatioBeforeHit, 3);

        Assert.False(room.ApplyMonsterAttack(monsterId, 1, 52, 0).Hit); // 이미 죽은 몬스터
    }

    [Fact]
    public void ApplyMonsterAttack_MultiHitCast_SplitsDefenseAcrossHits()
    {
        // TestMonster: 체력 100, 방어력 2. 2타짜리 시전이면 한 타 방어력 1이라 52 -> 51 피해, 단일이면 50 피해.
        GameRoom multi = RoomWith("TestMonster", out long multiId, (1, 0f, new RecordingSender(), null));
        multi.ApplyMonsterAttack(multiId, 1, 52, 0, hitsInCast: 2);
        MonsterAttackResult afterMulti = multi.ApplyMonsterAttack(multiId, 1, 1, 0, hitsInCast: 2);
        Assert.Equal(0.49f, afterMulti.HpRatioBeforeHit, 3);

        GameRoom single = RoomWith("TestMonster", out long singleId, (1, 0f, new RecordingSender(), null));
        single.ApplyMonsterAttack(singleId, 1, 52, 0);
        MonsterAttackResult afterSingle = single.ApplyMonsterAttack(singleId, 1, 1, 0);
        Assert.Equal(0.5f, afterSingle.HpRatioBeforeHit, 3);
    }

    [Fact]
    public void ApplyMonsterAttack_ZeroRewardMonster_DoesNotCountForProgress()
    {
        GameRoom room = RoomWith("TestBossSlam", out long monsterId, (1, 0f, new RecordingSender(), null));

        MonsterAttackResult result = room.ApplyMonsterAttack(monsterId, 1, 10, 0);

        Assert.True(result.Hit);
        Assert.False(result.CountsForSkillProgress);
    }

    [Fact]
    public void NotifySkillProgress_SendsChangesToSelf_AndGradeUpToViewers()
    {
        int cell = Config.RequiredActiveUses(1, SkillGrade.Beginner, 10);
        var book = BookWith((Pierce, SkillGrade.Beginner, 10, cell - 1, Config.PromotionCount(1, SkillGrade.Beginner)));
        var self = new RecordingSender();
        var nearby = new RecordingSender();
        var far = new RecordingSender();
        GameRoom room = RoomWith("TestMonster", out _, (1, 0f, self, book), (2, 5f, nearby, null), (3, 500f, far, null));

        SkillProgressReport report = book.RecordCast(Skill(Pierce), Hits(), 8, Hour, Config);
        room.NotifySkillProgress(1, book, report);

        SkillProgressInfo info = Assert.Single(S2CSkillProgressNotify.Decode(self.Single(OpCode.Game_SkillProgressNotify)).Skills);
        Assert.Equal((Pierce, (byte)SkillGrade.Intermediate, (byte)1), (info.SkillId, info.Grade, info.Level));

        S2CSkillGradeUpBroadcast toSelf = S2CSkillGradeUpBroadcast.Decode(self.Single(OpCode.Game_SkillGradeUpBroadcast));
        S2CSkillGradeUpBroadcast toNearby = S2CSkillGradeUpBroadcast.Decode(nearby.Single(OpCode.Game_SkillGradeUpBroadcast));
        Assert.Equal((1L, Pierce, (byte)SkillGrade.Intermediate), (toSelf.PlayerId, toSelf.SkillId, toSelf.Grade));
        Assert.Equal(toSelf.PlayerId, toNearby.PlayerId);
        Assert.Empty(nearby.All(OpCode.Game_SkillProgressNotify));   // 진행도는 본인에게만
        Assert.Empty(far.All(OpCode.Game_SkillGradeUpBroadcast));
    }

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

        public List<byte[]> All(OpCode opCode)
        {
            lock (_sent)
            {
                return _sent.Where(s => s.OpCode == opCode).Select(s => s.Body).ToList();
            }
        }

        public byte[] Single(OpCode opCode) => Assert.Single(All(opCode));
    }
}
