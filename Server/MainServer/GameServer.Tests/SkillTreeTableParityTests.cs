using GameServer.Skills;
using Incheol.Utils;
using Shared;

namespace GameServer.Tests;

// 클라이언트 스킬 트리 노드 표(SkillTreeTable.Generated.cs, Tools/Generate-SkillTreeTable.ps1로 생성)가 서버 SkillDefinitions.json과 같은지 검사한다.
// 어긋나면 스크립트를 다시 실행해 파일을 새로 만든다.
public class SkillTreeTableParityTests
{
    private const string Hint = " (Tools/Generate-SkillTreeTable.ps1를 다시 실행하세요)";

    [Fact]
    public void EveryServerNode_IsInClientTreeTable_WithSameValues()
    {
        List<SkillDefinition> server = SkillCatalog.All().ToList();
        Assert.Equal(server.Count, SkillTreeTable.All.Count);

        foreach (SkillDefinition definition in server)
        {
            Assert.True(SkillTreeTable.TryGet(definition.Id, out SkillTreeTable.Node node), $"클라이언트 트리 표에 {definition.Id}이 없음{Hint}");

            Assert.Equal(definition.Name, node.Name);
            Assert.Equal(definition.Kind, node.Kind);
            Assert.Equal(definition.Build, node.Build);
            Assert.Equal(definition.Branch, node.Branch);
            Assert.Equal(definition.Tier, node.Tier);
            Assert.Equal(definition.Role, node.Role);
            Assert.Equal(definition.Parent, node.Parent);
            Assert.Equal(definition.ParentMinStep, node.ParentMinStep);
            Assert.Equal(definition.ManaCost, node.ManaCost);
            Assert.Equal(definition.CooldownSeconds, node.CooldownSeconds, 3);
            Assert.Equal(definition.DamageMultiplier, node.DamageMultiplier, 3);
            Assert.Equal(definition.Hits, node.Hits);
            Assert.Equal(definition.MaxTargets, node.MaxTargets);
            Assert.Equal(definition.Shape, node.Shape);

            int weapon = string.IsNullOrEmpty(definition.WeaponType) ? 0 : (int)Enum.Parse<WeaponKind>(definition.WeaponType, ignoreCase: true);
            Assert.Equal(weapon, node.WeaponIndex);

            Assert.Equal(definition.Effects.Count, node.Effects.Count);
            for (int i = 0; i < definition.Effects.Count; i++)
            {
                Assert.Equal(definition.Effects[i].Stat, node.Effects[i].Stat);
                Assert.Equal(definition.Effects[i].Scope, node.Effects[i].Scope);
                Assert.Equal(definition.Effects[i].Percent, node.Effects[i].Percent, 3);
                Assert.Equal((int)definition.Effects[i].UnlockGradeKind, node.Effects[i].UnlockGrade);
            }
        }
    }

    [Fact]
    public void DamageScale_MatchesProgressionConfig()
    {
        SkillProgressionConfig config = SkillProgression.Current;

        foreach (SkillGrade grade in Enum.GetValues<SkillGrade>())
        {
            for (int level = 1; level <= 10; level++)
            {
                Assert.Equal(config.DamageScale(grade, level), PlayerSkillState.DamageScale((int)grade, level), 4);
            }
        }
    }

    [Fact]
    public void IsUnlocked_FollowsParentStep()
    {
        var state = new PlayerSkillState();
        SkillTreeTable.TryGet("ohs_pierce", out SkillTreeTable.Node pierce);
        SkillTreeTable.TryGet("knight_slash", out SkillTreeTable.Node root);

        Assert.True(SkillTreeTable.IsUnlocked(root, state));
        Assert.False(SkillTreeTable.IsUnlocked(pierce, state));

        state.ReplaceAll(new[] { new PlayerSkillState.Progress("knight_slash", 1, 2, 0, 0) });
        Assert.False(SkillTreeTable.IsUnlocked(pierce, state));

        state.ReplaceAll(new[] { new PlayerSkillState.Progress("knight_slash", 1, 3, 0, 0) });
        Assert.True(SkillTreeTable.IsUnlocked(pierce, state));
    }

    [Fact]
    public void TreeShape_RootsBranchesAndChildren()
    {
        Assert.True(SkillTreeTable.TryGetRoot(SkillTreeTable.BuildPhysical, out SkillTreeTable.Node knight));
        Assert.Equal("knight_slash", knight.Id);
        Assert.Equal(new[] { "OneHanded", "TwoHanded", "Spear" }, SkillTreeTable.BranchesOf(SkillTreeTable.BuildPhysical));
        Assert.Contains(SkillTreeTable.ChildrenOf("knight_slash"), c => c.Id == "ohs_twin_slash");
    }
}
