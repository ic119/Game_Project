using GameServer.Skills;
using Incheol.Utils;
using Shared;

namespace GameServer.Tests;

// 클라이언트 SkillTable(Utils/SkillTable.cs)이 서버 Skills/SkillDefinitions.json과 같은 값을 갖는지 검사한다.
// 클라이언트에 슬롯이 있는데 서버에 없거나(서버가 거부할 요청), 값이 다르면(마나 부족 표시/모션 길이 어긋남) 여기서 실패한다.
public class SkillTableParityTests
{
    [Fact]
    public void EveryClientSkill_MatchesServerDefinition()
    {
        Assert.NotEmpty(SkillTable.All);

        foreach (SkillTable.Entry client in SkillTable.All)
        {
            var weapon = (WeaponKind)client.WeaponIndex;
            Assert.True(SkillCatalog.TryGet(weapon, client.Slot, out SkillDefinition server), $"서버에 {weapon} 슬롯 {client.Slot}이 없음");

            Assert.Equal(server.Id, client.Id);
            Assert.Equal(server.Name, client.Name);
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
    public void EveryServerSkill_HasClientEntry()
    {
        // 클라이언트 SkillTable은 아직 예전 (무기, 슬롯) 경로의 16개만 갖는다. 새 노드(루트, 패시브, 슬롯 없는 액티브)는 단계 5에서
        // 서버 JSON으로 생성하는 SkillTable로 옮기면서 id 기준 비교로 바꾼다.
        foreach (SkillDefinition server in SkillCatalog.SlotSkills())
        {
            var weapon = Enum.Parse<WeaponKind>(server.WeaponType, ignoreCase: true);
            Assert.True(SkillTable.TryGet((int)weapon, server.Slot, out _), $"클라이언트 SkillTable에 {weapon} 슬롯 {server.Slot}이 없음");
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
    public void AnimatorSkillIndices_AreUniqueWithinWeaponAndNonZero()
    {
        foreach (var group in SkillTable.All.GroupBy(e => e.WeaponIndex))
        {
            var indices = group.Select(e => e.AnimatorSkillIndex).ToList();

            Assert.DoesNotContain(0, indices);
            Assert.Equal(indices.Count, indices.Distinct().Count());
        }
    }
}
