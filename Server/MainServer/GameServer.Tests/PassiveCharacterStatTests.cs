using GameServer.Combat;
using GameServer.Skills;
using Shared;
using Shared.Networking.Packets;
using Xunit;

namespace GameServer.Tests;

// 패시브의 캐릭터 능력치 효과(최대 체력/방어력/최대 마나/마나 회복): 책에서 값을 모으고(GetCharacterBonuses), PlayerInfo의 전투 스탯에 곱한다.
public class PassiveCharacterStatTests
{
    private static PlayerInfo NewPlayer(int level = 10)
    {
        var info = new PlayerInfo { PlayerId = 1, Level = level, BaseStr = 10, BaseAgi = 10, BaseIntel = 10 };
        PlayerCombatStats.ApplyLevelUp(info);
        return info;
    }

    [Fact]
    public void CharacterBonuses_NoPassives_IsNone()
    {
        Assert.Equal(CharacterBonuses.None, new PlayerSkillBook().GetCharacterBonuses(SkillProgression.Current));
    }

    [Fact]
    public void CharacterBonuses_SumsOnlyCharacterScopeEffects_ScaledByGradeAndLevel()
    {
        var book = new PlayerSkillBook();
        book.Learn("passive_arcane_well", SkillGrade.Advanced, 10);        // 최대 마나 +20, 마나 회복 +8, 공격력 +6
        book.Learn("passive_moonlight_meditation", SkillGrade.Advanced, 10); // 마나 회복 +30, 최대 마나 +6

        CharacterBonuses bonuses = book.GetCharacterBonuses(SkillProgression.Current);

        Assert.Equal(26f, bonuses.MaxMpPercent, 2);
        Assert.Equal(38f, bonuses.ManaRegenPercent, 2);
        Assert.Equal(0f, bonuses.MaxHpPercent, 2);
        Assert.Equal(0f, bonuses.DefensePercent, 2);
    }

    [Fact]
    public void CharacterBonuses_BeginnerOnlyGivesMainEffect()
    {
        var book = new PlayerSkillBook();
        book.Learn("passive_arcane_well", SkillGrade.Beginner, 10); // 주 효과(최대 마나 +20)의 30%만, 부 효과(마나 회복)는 아직

        CharacterBonuses bonuses = book.GetCharacterBonuses(SkillProgression.Current);

        Assert.Equal(6f, bonuses.MaxMpPercent, 2);
        Assert.Equal(0f, bonuses.ManaRegenPercent, 2);
    }

    [Fact]
    public void ApplyPassiveBonuses_RaisesMaxHpMpAndDefense_KeepingCurrentRatio()
    {
        PlayerInfo info = NewPlayer();
        int baseMaxHp = info.MaxHp;
        int baseMaxMp = info.MaxMp;
        int baseDefense = info.Defense;
        info.CurrentHp = baseMaxHp / 2;
        info.CurrentMp = baseMaxMp;

        PassiveStatChange change = PlayerCombatStats.ApplyPassiveBonuses(info, new CharacterBonuses(20f, 50f, 20f, 8f));

        Assert.True(change.Changed && change.HpChanged && change.MpChanged);
        Assert.Equal(CombatStatCalculator.ApplyPercent(baseMaxHp, 20f), info.MaxHp);
        Assert.Equal(CombatStatCalculator.ApplyPercent(baseMaxMp, 20f), info.MaxMp);
        Assert.Equal(CombatStatCalculator.ApplyPercent(baseDefense, 50f), info.Defense);
        Assert.Equal(info.MaxHp / 2f, info.CurrentHp, 1.0f);   // 체력 비율 50% 유지
        Assert.Equal(info.MaxMp, info.CurrentMp);              // 가득 찬 마나는 가득 찬 채로
        Assert.Equal(8f, info.PassiveManaRegenPercent);
    }

    [Fact]
    public void ApplyPassiveBonuses_SameValues_ReportsNoChange()
    {
        PlayerInfo info = NewPlayer();
        var bonuses = new CharacterBonuses(6f, 0f, 0f, 0f);
        Assert.True(PlayerCombatStats.ApplyPassiveBonuses(info, bonuses).Changed);
        Assert.False(PlayerCombatStats.ApplyPassiveBonuses(info, bonuses).Changed);
    }

    [Fact]
    public void ApplyPassiveBonuses_DeadPlayerStaysDead()
    {
        PlayerInfo info = NewPlayer();
        info.CurrentHp = 0;

        PlayerCombatStats.ApplyPassiveBonuses(info, new CharacterBonuses(20f, 0f, 0f, 0f));

        Assert.Equal(0, info.CurrentHp);
        Assert.True(info.MaxHp > 0);
    }

    [Fact]
    public void LevelUpAndEquipmentRecalculation_KeepPassiveBonuses()
    {
        PlayerInfo info = NewPlayer(10);
        PlayerCombatStats.ApplyPassiveBonuses(info, new CharacterBonuses(20f, 50f, 20f, 0f));

        info.Level = 11;
        (int currentHp, int maxHp) = PlayerCombatStats.ApplyLevelUp(info);

        Assert.Equal(CombatStatCalculator.ApplyPercent(CombatStatCalculator.CalculateMaxHp(10, 11), 20f), maxHp);
        Assert.Equal(maxHp, currentHp); // 레벨업은 가득 채운다
        Assert.Equal(CombatStatCalculator.ApplyPercent(CombatStatCalculator.CalculateMaxMp(10, 11), 20f), info.MaxMp);

        int expectedDefense = CombatStatCalculator.ApplyPercent(CombatStatCalculator.Calculate(10, 10, 11, 0, 0).Defense, 50f);
        Assert.Equal(expectedDefense, info.Defense);
    }
}
