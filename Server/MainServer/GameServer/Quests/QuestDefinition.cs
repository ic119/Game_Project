namespace GameServer.Quests
{
    public enum QuestObjectiveType
    {
        Kill,
        Collect,
        Talk
    }

    // Quests/Quests.json의 퀘스트 하나. 원본은 클라이언트 QuestDatabaseSO이며 Unity에서 내보낸다.
    public sealed class QuestDefinition
    {
        public string QuestId { get; init; } = "";
        public string Title { get; init; } = "";
        public string GiverNpc { get; init; } = "";
        public string TurnInNpc { get; init; } = "";
        public int RequiredLevel { get; init; } = 1;
        public List<string> PrerequisiteQuestIds { get; init; } = new();
        public List<QuestObjectiveDefinition> Objectives { get; init; } = new();
        public QuestRewardDefinition Rewards { get; init; } = new();
    }

    // TargetId는 종류에 따라 몬스터 종류 / ItemId / NPC 종류 이름이다.
    public sealed class QuestObjectiveDefinition
    {
        public QuestObjectiveType Type { get; init; }
        public string TargetId { get; init; } = "";
        public int Count { get; init; } = 1;
    }

    public sealed class QuestRewardDefinition
    {
        public int Gold { get; init; }
        public int Exp { get; init; }
        public List<QuestRewardItemDefinition> Items { get; init; } = new();
    }

    public sealed class QuestRewardItemDefinition
    {
        public string ItemId { get; init; } = "";
        public int Count { get; init; } = 1;
    }
}
