using Incheol.Utils;

namespace GameServer.Tests;

// 클라이언트가 서버 스킬북/핫바 패킷을 담아 두는 PlayerSkillState(Unity 의존 없음)의 동작을 확인한다.
public class PlayerSkillStateTests
{
    private static PlayerSkillState.Progress P(string id, int grade = 1, int level = 1) => new(id, grade, level, 0, 0);

    [Fact]
    public void ReplaceAll_ReplacesEverything_AndUpdateChangesOnlyListedSkills()
    {
        var state = new PlayerSkillState();
        state.ReplaceAll(new[] { P("a"), P("b", 2, 4) });

        state.Update(new[] { P("b", 2, 5), P("c") });

        Assert.True(state.IsLearned("a"));
        Assert.True(state.TryGetProgress("b", out var b));
        Assert.Equal(5, b.Level);
        Assert.True(state.IsLearned("c"));

        state.ReplaceAll(new[] { P("c") });
        Assert.False(state.IsLearned("a"));
        Assert.True(state.IsLearned("c"));
    }

    [Fact]
    public void Step_IsGradeTimesTenPlusLevel()
    {
        Assert.Equal(1, P("x", 1, 1).Step);
        Assert.Equal(10, P("x", 1, 10).Step);
        Assert.Equal(11, P("x", 2, 1).Step);
        Assert.Equal(30, P("x", 3, 10).Step);
    }

    [Fact]
    public void Hotbar_KeepsFourSlots_AndFindsSlotById()
    {
        var state = new PlayerSkillState();
        Assert.False(state.HasAnyHotbarSkill());

        state.SetHotbar(new[] { "a", "", "c" });

        Assert.True(state.HasAnyHotbarSkill());
        Assert.Equal("a", state.GetHotbarSkill(1));
        Assert.Equal(string.Empty, state.GetHotbarSkill(2));
        Assert.Equal("c", state.GetHotbarSkill(3));
        Assert.Equal(string.Empty, state.GetHotbarSkill(4));
        Assert.Equal(string.Empty, state.GetHotbarSkill(0));
        Assert.Equal(string.Empty, state.GetHotbarSkill(5));
        Assert.Equal(3, state.GetHotbarSlot("c"));
        Assert.Equal(0, state.GetHotbarSlot("zzz"));
        Assert.Equal(0, state.GetHotbarSlot(""));
    }

    [Fact]
    public void Clear_EmptiesSkillsAndHotbar_AndRaisesChanged()
    {
        var state = new PlayerSkillState();
        state.ReplaceAll(new[] { P("a") });
        state.SetHotbar(new[] { "a" });
        int changed = 0;
        state.Changed += () => changed++;

        state.Clear();

        Assert.False(state.IsLearned("a"));
        Assert.False(state.HasAnyHotbarSkill());
        Assert.Equal(1, changed);
    }

    [Fact]
    public void GradeScales_ApplyToManaAndCooldown_AndUnlearnedSkillUsesBaseValues()
    {
        var state = new PlayerSkillState();
        state.ReplaceAll(new[] { P("beginner"), P("inter", 2, 3), P("adv", 3, 1) });

        Assert.Equal(10, state.GetManaCost("beginner", 10));
        Assert.Equal(10, state.GetManaCost("inter", 10));    // 10 x 1.05 = 10.5 -> 서버와 같은 반올림(.5는 짝수 쪽)
        Assert.Equal(11, state.GetManaCost("adv", 10));      // 10 x 1.10
        Assert.Equal(10, state.GetManaCost("unknown", 10));
        Assert.Equal(1, state.GetManaCost("beginner", 0));   // 최소 1
        Assert.Equal(7.2f, state.GetCooldownSeconds("adv", 8f), 3);
        Assert.Equal(8f, state.GetCooldownSeconds("unknown", 8f), 3);
    }
}
