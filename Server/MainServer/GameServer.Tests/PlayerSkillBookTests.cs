using GameServer.Skills;
using Shared;
using Shared.Networking.Packets;

namespace GameServer.Tests;

// 캐릭터 스킬 상태: 예전 레벨 해금 이전 규칙(진행 손실 없음), 핫바 검증, 쿨다운.
public class PlayerSkillBookTests
{
    private static readonly string[] LegacySkillIds =
    {
        "ohs_pierce", "ohs_whirlwind", "ohs_leap_slam", "ohs_sword_wave",
        "ths_smash", "ths_great_spin", "ths_earth_cleave", "ths_fury_strike",
        "wand_fireball", "wand_frost_nova", "wand_lightning", "wand_meteor",
        "spear_flurry", "spear_charge", "spear_throw", "spear_ascension"
    };

    [Fact]
    public void NewBook_HasBothRootsLearned_AndEmptyHotbar()
    {
        var book = new PlayerSkillBook();

        Assert.True(book.IsLearned("knight_slash"));
        Assert.True(book.IsLearned("arcane_bolt"));
        Assert.False(book.IsLearned("ohs_pierce"));
        Assert.All(book.GetHotbar(), id => Assert.Equal(string.Empty, id));
    }

    // 기존 캐릭터: 레벨로 열리던 스킬(모든 무기)을 습득하고, 장착 무기의 스킬을 원래 슬롯 순서대로 핫바에 놓는다.
    [Fact]
    public void LegacySeed_LearnsLevelUnlockedSkillsOfEveryWeapon_AndFillsHotbarWithEquippedWeaponInSlotOrder()
    {
        PlayerSkillBook book = PlayerSkillBook.CreateFromLegacyLevel(level: 7, WeaponKind.Spear);

        // Lv7: 슬롯 1(Lv3), 2(Lv6)가 열려 있었다.
        foreach (string id in new[] { "ohs_pierce", "ohs_whirlwind", "ths_smash", "ths_great_spin", "spear_flurry", "spear_charge", "wand_fireball", "wand_frost_nova" })
        {
            Assert.True(book.IsLearned(id), id);
        }

        Assert.False(book.IsLearned("ohs_leap_slam"));
        Assert.False(book.IsLearned("wand_frost_dagger")); // 예전 슬롯이 아닌 새 노드는 습득하지 않는다
        Assert.Equal(new[] { "spear_flurry", "spear_charge", "", "" }, book.GetHotbar());

        Assert.True(book.TryGetProgress("spear_charge", out SkillProgress progress));
        Assert.Equal(SkillGrade.Beginner, progress.Grade);
        Assert.Equal(1, progress.Level);
    }

    [Fact]
    public void LegacySeed_Level12_LearnsAllSixteen_AndUnarmedGetsEmptyHotbar()
    {
        PlayerSkillBook book = PlayerSkillBook.CreateFromLegacyLevel(level: 12, WeaponKind.None);

        Assert.All(LegacySkillIds, id => Assert.True(book.IsLearned(id), id));
        Assert.All(book.GetHotbar(), id => Assert.Equal(string.Empty, id));
    }

    [Fact]
    public void TrySetHotbar_AcceptsLearnedActives_AndRejectsEverythingElseWithoutChanges()
    {
        PlayerSkillBook book = PlayerSkillBook.CreateFromLegacyLevel(level: 12, WeaponKind.OneHanded);
        book.Learn("passive_blade_mastery");
        string[] before = book.GetHotbar().ToArray();

        Assert.False(book.TrySetHotbar(new[] { "wand_frost_dagger", "", "", "" }));     // 습득하지 않음
        Assert.False(book.TrySetHotbar(new[] { "ohs_pierce", "ohs_pierce", "", "" }));  // 중복
        Assert.False(book.TrySetHotbar(new[] { "passive_blade_mastery", "", "", "" })); // 패시브
        Assert.False(book.TrySetHotbar(new[] { "knight_slash", "", "", "" }));          // 루트(기본 공격)
        Assert.False(book.TrySetHotbar(new[] { "ohs_pierce", "", "" }));                // 칸 수
        Assert.False(book.TrySetHotbar(new[] { "no_such_skill", "", "", "" }));
        Assert.Equal(before, book.GetHotbar());

        // 무기가 섞여도 된다(시전할 때 무기 조건을 따로 본다).
        Assert.True(book.TrySetHotbar(new[] { "wand_meteor", "", "ohs_pierce", "spear_flurry" }));
        Assert.Equal(new[] { "wand_meteor", "", "ohs_pierce", "spear_flurry" }, book.GetHotbar());
        Assert.True(book.IsOnHotbar("ohs_pierce"));
        Assert.False(book.IsOnHotbar("ohs_whirlwind"));
    }

    [Fact]
    public void TryLearn_RequiresParentAtMinStep_AndRejectsRootsDuplicatesAndUnknown()
    {
        var book = new PlayerSkillBook();

        // 루트(나이트 슬래시) 초급 Lv1 = 1단계. 1단계 노드는 루트가 3단계(초급 Lv3)여야 열린다.
        Assert.Equal(SkillLearnStatus.ParentNotReady, book.TryLearn("ohs_pierce"));
        Assert.Equal(SkillLearnStatus.NoSkill, book.TryLearn("knight_slash"));
        Assert.Equal(SkillLearnStatus.NoSkill, book.TryLearn("no_such_skill"));
        Assert.Equal(SkillLearnStatus.InvalidRequest, book.TryLearn(string.Empty));

        // 선행 노드가 요구 단계에 도달한 상태(기존 진행을 DB에서 읽은 경우)면 습득할 수 있다.
        PlayerSkillBook grown = PlayerSkillBook.FromSaveData(new SkillSaveData(5, new[]
        {
            new SkillSaveEntry("knight_slash", 1, 3, 0, 0, null),
            new SkillSaveEntry("ohs_pierce", 1, 2, 0, 0, null)
        }), out _);

        long before = grown.Revision;
        Assert.Equal(SkillLearnStatus.AlreadyLearned, grown.TryLearn("ohs_pierce"));
        Assert.Equal(SkillLearnStatus.Learned, grown.TryLearn("ths_smash"));               // 같은 루트, 다른 갈래(여러 갈래 동시 투자)
        Assert.Equal(SkillLearnStatus.ParentNotReady, grown.TryLearn("ohs_whirlwind"));    // 스위프트 피어스가 초급 Lv2(2단계)라 아직
        Assert.Equal(SkillLearnStatus.ParentNotReady, grown.TryLearn("wand_fireball"));    // 아케인 볼트는 초급 Lv1
        Assert.Equal(SkillLearnStatus.Learned, grown.TryLearn("passive_battle_tempering")); // 패시브도 습득해야 적용된다
        Assert.Equal(SkillLearnStatus.AlreadyLearned, grown.TryLearn("ths_smash"));
        Assert.Equal(before + 2, grown.Revision);
    }

    [Fact]
    public void Revision_ChangesOnlyWhenSavedStateChanges()
    {
        PlayerSkillBook book = PlayerSkillBook.CreateFromLegacyLevel(level: 12, WeaponKind.OneHanded);
        long revision = book.Revision;

        Assert.True(book.TrySetHotbar(book.GetHotbar()));     // 같은 배정
        book.StartCooldown("ohs_pierce", DateTime.UtcNow.Ticks, 5f); // 쿨다운은 저장하지 않는다
        Assert.Equal(revision, book.Revision);

        Assert.True(book.TrySetHotbar(new[] { "ohs_whirlwind", "", "", "" }));
        Assert.Equal(revision + 1, book.Revision);
    }

    // 한 번도 저장하지 않은 캐릭터(Revision 0)의 이전은 항상 저장 대상이 된다(Revision이 0보다 큼). 새 캐릭터(Lv1)도 저장되므로
    // 이전은 첫 접속에서 한 번만 일어나고, 이후 레벨업만으로는 스킬이 지급되지 않는다.
    [Fact]
    public void LegacySeed_IsAlwaysSaved_SoItRunsOnlyOnce()
    {
        Assert.True(PlayerSkillBook.CreateFromLegacyLevel(level: 3, WeaponKind.OneHanded).Revision > 0);

        PlayerSkillBook newCharacter = PlayerSkillBook.CreateFromLegacyLevel(level: 1, WeaponKind.OneHanded);
        Assert.True(newCharacter.Revision > 0);
        Assert.False(newCharacter.IsLearned("ohs_pierce"));
        Assert.All(newCharacter.GetHotbar(), id => Assert.Equal(string.Empty, id));
    }

    [Fact]
    public void SaveData_RoundTripsProgressAndHotbar()
    {
        PlayerSkillBook book = PlayerSkillBook.CreateFromLegacyLevel(level: 9, WeaponKind.Spear);
        book.Learn("passive_steel_skin", SkillGrade.Intermediate, 4);

        SkillSaveData saved = book.CreateSaveData();
        PlayerSkillBook restored = PlayerSkillBook.FromSaveData(saved, out List<string> dropped);

        Assert.Empty(dropped);
        Assert.Equal(book.Revision, restored.Revision);
        Assert.Equal(book.GetHotbar(), restored.GetHotbar());
        Assert.Equal(new[] { "spear_flurry", "spear_charge", "spear_throw", "" }, restored.GetHotbar());
        Assert.True(restored.TryGetProgress("passive_steel_skin", out SkillProgress progress));
        Assert.Equal(SkillGrade.Intermediate, progress.Grade);
        Assert.Equal(4, progress.Level);
        Assert.True(restored.IsLearned("knight_slash"));

        // 루트도 저장 대상이다(루트도 등급/레벨이 오른다).
        Assert.Contains(saved.Skills, entry => entry.SkillId == "arcane_bolt");
        Assert.Contains(saved.Skills, entry => entry.SkillId == "spear_charge" && entry.HotbarSlot == 2);
    }

    [Fact]
    public void FromSaveData_DropsUnknownSkills_AndIgnoresInvalidHotbarAndRanges()
    {
        PlayerSkillBook book = PlayerSkillBook.FromSaveData(new SkillSaveData(7, new[]
        {
            new SkillSaveEntry("removed_skill", 1, 1, 0, 0, 1),
            new SkillSaveEntry("ohs_pierce", 9, 99, -5, -1, 2),
            new SkillSaveEntry("passive_steel_skin", 1, 1, 0, 0, 3), // 패시브는 핫바에 올릴 수 없다
            new SkillSaveEntry("ohs_whirlwind", 1, 1, 0, 0, 2)       // 2번 칸은 이미 찼다
        }), out List<string> dropped);

        Assert.Equal(new[] { "removed_skill" }, dropped);
        Assert.Equal(new[] { "", "ohs_pierce", "", "" }, book.GetHotbar());
        Assert.True(book.TryGetProgress("ohs_pierce", out SkillProgress pierce));
        Assert.Equal(SkillGrade.Advanced, pierce.Grade);
        Assert.Equal(10, pierce.Level);
        Assert.Equal(0, pierce.Proficiency);
        Assert.Equal(7, book.Revision);
    }

    [Fact]
    public void Cooldown_IsPerSkillId_AndExpires()
    {
        var book = new PlayerSkillBook();
        long now = DateTime.UtcNow.Ticks;

        book.StartCooldown("ohs_pierce", now, 5f);

        Assert.True(book.TryGetCooldownRemaining("ohs_pierce", now + TimeSpan.FromSeconds(1).Ticks, out TimeSpan remaining));
        Assert.Equal(4.0, remaining.TotalSeconds, 3);
        Assert.False(book.TryGetCooldownRemaining("ohs_whirlwind", now, out _));
        Assert.False(book.TryGetCooldownRemaining("ohs_pierce", now + TimeSpan.FromSeconds(5).Ticks, out _));
    }
}
