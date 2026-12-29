using GameServer.Items;
using GameServer.Quests;
using MainServer.CharacterServer.Services;

namespace GameServer.Tests;

public class PlayerQuestLogTests
{
    private static readonly QuestTable Table = QuestTable.Parse(
        """
        { "quests": [
          { "questId": "hunt", "giverNpc": "Chief", "turnInNpc": "Chief",
            "objectives": [ { "type": "Kill", "targetId": "Orc", "count": 2 }, { "type": "Collect", "targetId": "spore", "count": 3 } ] },
          { "questId": "talk", "giverNpc": "Chief", "turnInNpc": "Chief", "requiredLevel": 3, "prerequisiteQuestIds": [ "hunt" ],
            "objectives": [ { "type": "Talk", "targetId": "Smith" } ] }
        ] }
        """,
        new Dictionary<string, ItemDefinition> { ["spore"] = new ItemDefinition { MaxStack = 99 } },
        _ => true, new HashSet<string> { "Chief", "Smith" });

    private static QuestDefinition Quest(string id)
    {
        Assert.True(Table.TryGet(id, out QuestDefinition quest));
        return quest;
    }

    private static PlayerQuestLog Log(params (string, bool, IReadOnlyList<int>)[] saved) => new(Table, saved);

    [Fact]
    public void Accept_needs_prerequisite_level_and_not_already_taken()
    {
        Assert.Equal(QuestCheck.NotAvailable, Log().CheckAccept(Quest("talk"), 10));

        PlayerQuestLog log = Log(("hunt", true, Array.Empty<int>()));
        Assert.Equal(QuestCheck.LevelTooLow, log.CheckAccept(Quest("talk"), 2));
        Assert.Equal(QuestCheck.Ok, log.CheckAccept(Quest("talk"), 3));
        Assert.Equal(QuestCheck.NotAvailable, log.CheckAccept(Quest("hunt"), 3));

        log.Accept(Quest("talk"));
        Assert.Equal(QuestCheck.NotAvailable, log.CheckAccept(Quest("talk"), 3));
    }

    [Fact]
    public void Kill_progress_stops_at_count_and_collect_is_checked_later()
    {
        PlayerQuestLog log = Log();
        Assert.Empty(log.Record(Table, QuestObjectiveType.Kill, "Orc")); // 수락 전에는 세지 않는다.

        log.Accept(Quest("hunt"));
        Assert.Equal(QuestCheck.Incomplete, log.CheckTurnIn(Quest("hunt")));
        Assert.Single(log.Record(Table, QuestObjectiveType.Kill, "Orc"));
        Assert.Single(log.Record(Table, QuestObjectiveType.Kill, "Orc"));
        Assert.Empty(log.Record(Table, QuestObjectiveType.Kill, "Orc"));
        Assert.Equal(QuestCheck.Ok, log.CheckTurnIn(Quest("hunt")));

        log.Complete("hunt");
        Assert.Equal(QuestCheck.NotAccepted, log.CheckTurnIn(Quest("hunt")));
        Assert.Contains("hunt", log.Snapshot().Completed);
    }

    [Fact]
    public void Saved_progress_is_fitted_to_current_objectives_and_unknown_quests_are_ignored()
    {
        PlayerQuestLog log = Log(("hunt", false, new[] { 9 }), ("removed", false, new[] { 1 }));

        var (questId, progress) = Assert.Single(log.Snapshot().Active);
        Assert.Equal("hunt", questId);
        Assert.Equal(new[] { 2, 0 }, progress);
    }

    [Fact]
    public void Completion_rules_check_items_and_single_equipment()
    {
        static QuestRejectReason Check((int, int)[] consume, (int, int, int)[] rewards) => QuestCompletionRules.Check(consume, rewards);

        Assert.Equal(QuestRejectReason.None, Check(new[] { (3, 3) }, new[] { (5, 500, 99) }));
        Assert.Equal(QuestRejectReason.NotEnoughItems, Check(new[] { (3, 2) }, Array.Empty<(int, int, int)>()));
        Assert.Equal(QuestRejectReason.StackFull, Check(Array.Empty<(int, int)>(), new[] { (1, 1, 1) }));
    }
}
