using GameServer.Skills;
using Incheol.Utils;
using Shared;

namespace GameServer.Tests;

// 클라이언트 SkillTable(Utils/SkillTable.cs)과 PlayerSkillState가 서버 Skills/SkillDefinitions.json, SkillProgression.json과 같은 값을 갖는지 검사한다.
// 클라이언트에 스킬이 있는데 서버에 없거나(서버가 거부할 요청), 값이 다르면(마나 부족 표시/모션 길이 어긋남) 여기서 실패한다.
// 스킬은 id로 비교한다(스킬 트리 노드는 슬롯이 없다). 슬롯/해금 레벨은 예전 (무기, 슬롯) 경로의 16개만 갖고 단계 7에서 지운다.
public class SkillTableParityTests
{
    // 클라이언트 SkillTable에 모든 액티브가 들어 있어야 하는 갈래. 나머지 갈래는 단계 6에서 데이터와 함께 채운다(기존 16개는 슬롯 경로로 이미 있다).
    private static readonly SkillBranch[] ClientCompleteBranches = { SkillBranch.OneHanded };

    [Fact]
    public void EveryClientSkill_MatchesServerDefinition()
    {
        Assert.NotEmpty(SkillTable.All);

        foreach (SkillTable.Entry client in SkillTable.All)
        {
            Assert.True(SkillCatalog.TryGet(client.Id, out SkillDefinition server), $"서버에 스킬 {client.Id}이 없음");
            Assert.Equal(SkillKind.Active, server.KindValue);

            Assert.Equal(server.Name, client.Name);
            Assert.Equal((int)Enum.Parse<WeaponKind>(server.WeaponType, ignoreCase: true), client.WeaponIndex);
            Assert.Equal(server.Slot, client.Slot);
            Assert.Equal(server.UnlockLevel, client.UnlockLevel);
            Assert.Equal(server.ManaCost, client.ManaCost);
            Assert.Equal(server.CooldownSeconds, client.CooldownSeconds, 3);
            Assert.Equal(server.CastLockSeconds, client.CastLockSeconds, 3);

            // 이펙트 배치용 범위/타격 시각. 서버 판정과 어긋나면 이펙트가 실제 맞는 자리와 다른 곳에 터진다.
            SkillTable.Area area = client.Area;
            Assert.Equal(server.ShapeKind.ToString(), area.Shape.ToString());
            Assert.Equal(server.Length, area.Length, 3);
            Assert.Equal(server.Width, area.Width, 3);
            Assert.Equal(server.Radius, area.Radius, 3);
            Assert.Equal(server.Angle, area.Angle, 3);
            Assert.Equal(server.ForwardOffset, area.ForwardOffset, 3);
            Assert.Equal(server.HitDelaySeconds, area.HitDelaySeconds, 3);
            Assert.Equal(server.Hits, area.Hits);
            Assert.Equal(server.HitIntervalSeconds, area.HitIntervalSeconds, 3);
        }
    }

    [Fact]
    public void EveryServerSkill_InClientCompleteBranchesOrSlotPath_HasClientEntry()
    {
        foreach (SkillDefinition server in SkillCatalog.All().Where(s => s.KindValue == SkillKind.Active))
        {
            bool required = server.Slot > 0 || ClientCompleteBranches.Contains(server.BranchValue);
            if (!required)
            {
                continue;
            }

            Assert.True(SkillTable.TryGetById(server.Id, out _), $"클라이언트 SkillTable에 {server.Id}이 없음");
        }
    }

    [Fact]
    public void SlotUnlockLevels_MatchServerCatalog()
    {
        for (int slot = 1; slot <= SkillTable.SlotCount; slot++)
        {
            Assert.Equal(SkillCatalog.UnlockLevelBySlot[slot], SkillTable.SlotUnlockLevels[slot]);
        }
    }

    [Fact]
    public void AnimatorSkillIndices_AreNonZeroAndKnownMotionStates()
    {
        // 한 모션 상태를 여러 스킬이 재사용할 수 있다(애니메이터의 SkillIndex 1~7). 0은 "스킬 없음"이라 쓸 수 없다.
        foreach (SkillTable.Entry entry in SkillTable.All)
        {
            Assert.InRange(entry.AnimatorSkillIndex, 1, 7);
        }

        // 예전 슬롯 경로의 16개는 무기 안에서 모션이 겹치지 않는다.
        foreach (var group in SkillTable.All.Where(e => e.Slot > 0).GroupBy(e => e.WeaponIndex))
        {
            var indices = group.Select(e => e.AnimatorSkillIndex).ToList();
            Assert.Equal(indices.Count, indices.Distinct().Count());
        }
    }

    [Fact]
    public void VfxFallbackIds_PointToExistingSkillsThatHaveTheirOwnEffect()
    {
        foreach (SkillTable.Entry entry in SkillTable.All.Where(e => !string.IsNullOrEmpty(e.VfxFallbackId)))
        {
            Assert.True(SkillTable.TryGetById(entry.VfxFallbackId, out SkillTable.Entry fallback), $"{entry.Id}의 대체 이펙트 {entry.VfxFallbackId}이 SkillTable에 없음");
            Assert.True(string.IsNullOrEmpty(fallback.VfxFallbackId), $"{entry.Id}의 대체 이펙트 {fallback.Id}은 전용 이펙트가 있는 스킬이어야 함");
            Assert.Equal(entry.Area.Shape, fallback.Area.Shape);
        }
    }

    [Fact]
    public void GradeScales_MatchProgressionConfig()
    {
        SkillProgressionConfig config = SkillProgression.Current;

        foreach (SkillGrade grade in Enum.GetValues<SkillGrade>())
        {
            Assert.Equal(config.CooldownScale(grade), PlayerSkillState.CooldownScale((int)grade), 4);
            Assert.Equal(config.ManaCostScale(grade), PlayerSkillState.ManaCostScale((int)grade), 4);
        }
    }

    [Fact]
    public void ManaCostRounding_MatchesServerModifiers()
    {
        var state = new PlayerSkillState();
        state.ReplaceAll(new[]
        {
            new PlayerSkillState.Progress("ohs_pierce", 1, 1, 0, 0),
            new PlayerSkillState.Progress("ohs_whirlwind", 2, 5, 0, 0),
            new PlayerSkillState.Progress("ohs_leap_slam", 3, 10, 0, 0)
        });

        SkillProgressionConfig config = SkillProgression.Current;
        foreach (SkillDefinition skill in new[] { "ohs_pierce", "ohs_whirlwind", "ohs_leap_slam" }.Select(id => { SkillCatalog.TryGet(id, out var s); return s; }))
        {
            state.TryGetProgress(skill.Id, out PlayerSkillState.Progress progress);
            var grade = (SkillGrade)progress.Grade;
            var server = new SkillModifiers(1f, config.CooldownScale(grade), config.ManaCostScale(grade), 1f);

            Assert.Equal(server.ApplyManaCost(skill.ManaCost), state.GetManaCost(skill.Id, skill.ManaCost));
            Assert.Equal(server.ApplyCooldown(skill.CooldownSeconds), state.GetCooldownSeconds(skill.Id, skill.CooldownSeconds), 4);
        }
    }
}
