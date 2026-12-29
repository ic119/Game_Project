using System.Collections.Generic;
using Incheol.Models.Data;
using Incheol.Models.Define;
using Incheol.Utils;
using NUnit.Framework;

public class QuestDataRulesTests
{
    private static readonly HashSet<string> Items = new() { "spore", "key_door" };
    private static readonly HashSet<NpcType> Npcs = new() { NpcType.VillageChief };

    private static QuestData Quest(string id = "q1", params string[] prerequisites) => new()
    {
        questId = id,
        title = "제목",
        giverNpc = NpcType.VillageChief,
        turnInNpc = NpcType.VillageChief,
        prerequisiteQuestIds = new List<string>(prerequisites),
        objectives = new List<QuestObjective> { new() { type = QuestObjectiveType.Kill, monster = MonsterType.Orc } }
    };

    private static List<string> Validate(params QuestData[] quests) => QuestDataRules.Validate(quests, Items, Npcs);

    [Test]
    public void ValidChain_HasNoErrors()
    {
        CollectionAssert.IsEmpty(Validate(Quest("q1"), Quest("q2", "q1")));
    }

    [Test]
    public void DuplicateId_IsReported()
    {
        Assert.AreEqual(1, Validate(Quest("q1"), Quest("q1")).Count);
    }

    [Test]
    public void MissingPrerequisiteAndCycle_AreReported()
    {
        Assert.IsNotEmpty(Validate(Quest("q1", "nothing")));
        Assert.IsNotEmpty(Validate(Quest("q1", "q2"), Quest("q2", "q1")));
    }

    [Test]
    public void BadReferences_AreReported()
    {
        QuestData quest = Quest();
        quest.giverNpc = NpcType.BlackSmith;
        quest.objectives[0].monster = MonsterType.None;
        quest.objectives.Add(new QuestObjective { type = QuestObjectiveType.Collect, itemId = "missing" });
        quest.rewards.items.Add(new QuestRewardItem { itemId = "key_door" });

        Assert.AreEqual(4, Validate(quest).Count);
    }
}
