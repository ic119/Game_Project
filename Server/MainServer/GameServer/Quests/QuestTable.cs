using GameServer.Items;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameServer.Quests
{
    // 검증을 마친 퀘스트 목록. 잘못된 참조는 플레이 중이 아니라 읽을 때 바로 실패시킨다.
    public sealed class QuestTable
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) }
        };

        private readonly Dictionary<string, QuestDefinition> _questById = new();

        private QuestTable(IEnumerable<QuestDefinition> quests)
        {
            foreach (QuestDefinition quest in quests)
            {
                if (string.IsNullOrWhiteSpace(quest.QuestId) || !_questById.TryAdd(quest.QuestId, quest))
                    throw new InvalidOperationException($"questId가 비었거나 겹칩니다: '{quest.QuestId}'");
            }
        }

        public IReadOnlyCollection<QuestDefinition> All => _questById.Values;

        public bool TryGet(string questId, out QuestDefinition quest) => _questById.TryGetValue(questId, out quest!);

        public static QuestTable Parse(string json, IReadOnlyDictionary<string, ItemDefinition> items,
            Func<string, bool> monsterExists, IReadOnlySet<string> npcTypes)
        {
            QuestFile file = JsonSerializer.Deserialize<QuestFile>(json, JsonOptions)
                ?? throw new InvalidOperationException("퀘스트 정의가 비어 있습니다.");
            var table = new QuestTable(file.Quests);

            foreach (QuestDefinition quest in table.All)
            {
                string id = quest.QuestId;
                Require(npcTypes.Contains(quest.GiverNpc), id, $"맵에 없는 NPC: {quest.GiverNpc}");
                Require(npcTypes.Contains(quest.TurnInNpc), id, $"맵에 없는 NPC: {quest.TurnInNpc}");
                Require(quest.RequiredLevel >= 1, id, "필요 레벨은 1 이상이어야 합니다.");
                Require(quest.Objectives.Count > 0, id, "목표가 없습니다.");
                Require(quest.PrerequisiteQuestIds.All(table._questById.ContainsKey), id, "없는 선행 퀘스트가 있습니다.");
                Require(quest.Rewards.Gold >= 0 && quest.Rewards.Exp >= 0, id, "보상 골드/경험치는 0 이상이어야 합니다.");

                foreach (QuestObjectiveDefinition objective in quest.Objectives)
                {
                    bool targetExists = objective.Type switch
                    {
                        QuestObjectiveType.Kill => monsterExists(objective.TargetId),
                        QuestObjectiveType.Collect => IsGivableItem(objective.TargetId),
                        QuestObjectiveType.Talk => npcTypes.Contains(objective.TargetId),
                        _ => false
                    };
                    Require(targetExists, id, $"{objective.Type} 목표의 대상이 없습니다: {objective.TargetId}");
                    Require(objective.Count >= 1, id, "목표 수량은 1 이상이어야 합니다.");
                }

                foreach (QuestRewardItemDefinition reward in quest.Rewards.Items)
                {
                    Require(IsGivableItem(reward.ItemId) && reward.Count >= 1, id, $"보상 아이템이 잘못됐습니다: {reward.ItemId}");
                }

                Require(!table.HasCycle(quest, new HashSet<string>()), id, "선행 퀘스트가 순환합니다.");
            }

            return table;

            bool IsGivableItem(string itemId) => items.ContainsKey(itemId) && !ItemCatalog.IsKeyItemId(itemId);
        }

        private bool HasCycle(QuestDefinition quest, HashSet<string> path)
        {
            if (!path.Add(quest.QuestId))
                return true;

            foreach (string prerequisite in quest.PrerequisiteQuestIds)
            {
                if (_questById.TryGetValue(prerequisite, out QuestDefinition? previous) && HasCycle(previous, path))
                    return true;
            }

            path.Remove(quest.QuestId);
            return false;
        }

        private static void Require(bool condition, string questId, string message)
        {
            if (!condition)
                throw new InvalidOperationException($"퀘스트 '{questId}': {message}");
        }

        private sealed class QuestFile
        {
            public List<QuestDefinition> Quests { get; init; } = new();
        }
    }
}
