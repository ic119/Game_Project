using System.Text.Json;
using GameServer.Skills;

namespace GameServer.Tests;

// 실제 Skills/SkillProgression.json(숙련 요구량, 승급 조건 횟수, 등급 배율, 패시브 곡선)과 검증 규칙을 확인한다.
// 값은 기획서(스킬트리_기획안.md)의 "등급·레벨별 요구 횟수", "등급 승급 조건", "효과 성장 연동", "패시브" 표의 가안이다.
public class SkillProgressionTests
{
    private static SkillProgressionConfig Real => SkillProgression.Current;

    // 실제 파일을 다시 읽어 한 값만 바꾼 복사본을 만든다(검증 실패 케이스용).
    private static SkillProgressionConfig LoadRealCopy()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Skills", "SkillProgression.json");
        return JsonSerializer.Deserialize<SkillProgressionConfig>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }

    // 등급 합계가 기획서 표의 합계 행과 같은지 확인한다 - 칸 하나를 잘못 옮기면 여기서 잡힌다.
    [Theory]
    [InlineData(1, 167, 501, 1336)]
    [InlineData(2, 123, 375, 995)]
    [InlineData(3, 96, 287, 762)]
    [InlineData(4, 66, 197, 522)]
    public void RealConfig_ActiveRequiredUsesMatchPlanTotals(int tier, int beginner, int intermediate, int advanced)
    {
        int Sum(SkillGrade grade, int cells) => Enumerable.Range(1, cells).Sum(level => Real.RequiredActiveUses(tier, grade, level));

        Assert.Equal(beginner, Sum(SkillGrade.Beginner, 10));
        Assert.Equal(intermediate, Sum(SkillGrade.Intermediate, 10));
        Assert.Equal(advanced, Sum(SkillGrade.Advanced, 9));
    }

    [Fact]
    public void RealConfig_AdvancedLevel10IsMax()
    {
        Assert.Equal(0, Real.RequiredActiveUses(1, SkillGrade.Advanced, 10));
        Assert.Equal(0, Real.RequiredPassiveProgress(PassiveProgressEvent.BuildHit, SkillGrade.Advanced, 10));
        Assert.Equal(0, Real.PromotionCount(1, SkillGrade.Advanced));
    }

    [Theory]
    [InlineData(1, 30, 50)]
    [InlineData(2, 24, 36)]
    [InlineData(3, 18, 28)]
    [InlineData(4, 12, 20)]
    public void RealConfig_PromotionCountsMatchPlan(int tier, int toIntermediate, int toAdvanced)
    {
        Assert.Equal(toIntermediate, Real.PromotionCount(tier, SkillGrade.Beginner));
        Assert.Equal(toAdvanced, Real.PromotionCount(tier, SkillGrade.Intermediate));
    }

    [Fact]
    public void RealConfig_ActiveScalingInterpolatesWithinGrade()
    {
        Assert.Equal(1.00f, Real.DamageScale(SkillGrade.Beginner, 1), 3);
        Assert.Equal(1.18f, Real.DamageScale(SkillGrade.Beginner, 10), 3);
        Assert.Equal(1.08f, Real.DamageScale(SkillGrade.Beginner, 5), 3); // 1.00 + 0.18 x 4/9
        Assert.Equal(1.62f, Real.DamageScale(SkillGrade.Advanced, 10), 3);

        // 기획서: 레벨마다 +2%, 승급 시 +4%.
        Assert.Equal(0.02f, Real.DamageScale(SkillGrade.Beginner, 2) - Real.DamageScale(SkillGrade.Beginner, 1), 3);
        Assert.Equal(0.04f, Real.DamageScale(SkillGrade.Intermediate, 1) - Real.DamageScale(SkillGrade.Beginner, 10), 3);

        Assert.Equal(0.90f, Real.CooldownScale(SkillGrade.Advanced), 3);
        Assert.Equal(1.10f, Real.ManaCostScale(SkillGrade.Advanced), 3);
    }

    // 기획서 "패시브 효과 밸런스" 표: 배틀 템퍼링(최대 체력 +20%)은 초급 Lv1 1.0, 초급 Lv10 6.0, 중급 Lv1 7.0, 고급 Lv10 20.0.
    [Fact]
    public void RealConfig_PassiveMainEffectFollowsPlanTable()
    {
        Assert.Equal(1.0f, 20f * Real.PassiveEffectRatio(SkillGrade.Beginner, SkillGrade.Beginner, 1), 2);
        Assert.Equal(6.0f, 20f * Real.PassiveEffectRatio(SkillGrade.Beginner, SkillGrade.Beginner, 10), 2);
        Assert.Equal(7.0f, 20f * Real.PassiveEffectRatio(SkillGrade.Beginner, SkillGrade.Intermediate, 1), 2);
        Assert.Equal(13.0f, 20f * Real.PassiveEffectRatio(SkillGrade.Beginner, SkillGrade.Intermediate, 10), 2);
        Assert.Equal(20.0f, 20f * Real.PassiveEffectRatio(SkillGrade.Beginner, SkillGrade.Advanced, 10), 2);
    }

    [Fact]
    public void RealConfig_SubEffectsUnlockAtIntermediateAndAdvanced()
    {
        Assert.Equal(0f, Real.PassiveEffectRatio(SkillGrade.Intermediate, SkillGrade.Beginner, 10));
        Assert.Equal(0.07f, Real.PassiveEffectRatio(SkillGrade.Intermediate, SkillGrade.Intermediate, 1), 3);
        Assert.Equal(1.00f, Real.PassiveEffectRatio(SkillGrade.Intermediate, SkillGrade.Advanced, 10), 3);

        Assert.Equal(0f, Real.PassiveEffectRatio(SkillGrade.Advanced, SkillGrade.Intermediate, 10));
        Assert.Equal(0.14f, Real.PassiveEffectRatio(SkillGrade.Advanced, SkillGrade.Advanced, 1), 3);
    }

    [Fact]
    public void RealConfig_PassiveRequiredProgressUsesGradeTotals()
    {
        // 초급 합계 300 x 4.3% = 12.9 -> 13, 고급 Lv9 = 2400 x 19.7% = 472.8 -> 473.
        Assert.Equal(13, Real.RequiredPassiveProgress(PassiveProgressEvent.BuildHit, SkillGrade.Beginner, 1));
        Assert.Equal(473, Real.RequiredPassiveProgress(PassiveProgressEvent.BuildHit, SkillGrade.Advanced, 9));
        Assert.Equal(155, Real.RequiredPassiveProgress(PassiveProgressEvent.ManaSpent, SkillGrade.Beginner, 1));
    }

    [Theory]
    [InlineData(SkillGrade.Beginner, 1, 1)]
    [InlineData(SkillGrade.Beginner, 3, 3)]
    [InlineData(SkillGrade.Beginner, 10, 10)]
    [InlineData(SkillGrade.Intermediate, 1, 11)]
    [InlineData(SkillGrade.Advanced, 10, 30)]
    public void Step_RoundTripsGradeAndLevel(SkillGrade grade, int level, int step)
    {
        Assert.Equal(step, SkillProgressionConfig.ToStep(grade, level));
        Assert.Equal((grade, level), SkillProgressionConfig.FromStep(step));
    }

    [Fact]
    public void Validate_AcceptsRealConfig()
    {
        SkillProgression.Validate(LoadRealCopy());
    }

    [Fact]
    public void Validate_RejectsMissingCellsTiersGradesAndEvents()
    {
        SkillProgressionConfig config = LoadRealCopy();
        config.ActiveTiers[0].Beginner.RemoveAt(9);
        Assert.Throws<InvalidOperationException>(() => SkillProgression.Validate(config));

        config = LoadRealCopy();
        config.ActiveTiers[1].Advanced.Add(200); // 고급은 9칸
        Assert.Throws<InvalidOperationException>(() => SkillProgression.Validate(config));

        config = LoadRealCopy();
        config.ActiveTiers.RemoveAt(3);
        Assert.Throws<InvalidOperationException>(() => SkillProgression.Validate(config));

        config = LoadRealCopy();
        config.ActiveGrades.RemoveAt(2);
        Assert.Throws<InvalidOperationException>(() => SkillProgression.Validate(config));

        config = LoadRealCopy();
        config.PassiveEventTotals.RemoveAt(0);
        Assert.Throws<InvalidOperationException>(() => SkillProgression.Validate(config));

        config = LoadRealCopy();
        config.PassiveLevelShares.Advanced[0] = 50f; // 합이 100이 아님
        Assert.Throws<InvalidOperationException>(() => SkillProgression.Validate(config));

        config = LoadRealCopy();
        config.ActiveTiers[2].Intermediate[4] = 0;
        Assert.Throws<InvalidOperationException>(() => SkillProgression.Validate(config));
    }
}
