using System;
using System.Collections.Generic;
using Incheol.Models.Data;
using Incheol.Models.Define;

namespace Incheol.Utils
{
    /// <summary>
    /// 퀘스트 입력 실수를 내보내기 전에 잡는다. 같은 규칙을 GameServer(Quests/QuestTable.cs)도 부팅할 때 확인한다.
    /// </summary>
    public static class QuestDataRules
    {
        /// <summary>문제 목록. 비어 있으면 내보낼 수 있다.</summary>
        public static List<string> Validate(IReadOnlyList<QuestData> quests, ICollection<string> itemIds, ICollection<NpcType> npcTypes)
        {
            var errors = new List<string>();
            var byId = new Dictionary<string, QuestData>();

            foreach (QuestData quest in quests)
            {
                if (string.IsNullOrWhiteSpace(quest.questId) || quest.questId != quest.questId.Trim())
                {
                    errors.Add($"'{quest.title}': questId가 비었거나 앞뒤에 공백이 있습니다.");
                }
                else if (byId.ContainsKey(quest.questId))
                {
                    errors.Add($"{quest.questId}: questId가 겹칩니다.");
                }
                else
                {
                    byId.Add(quest.questId, quest);
                }
            }

            foreach (QuestData quest in quests)
            {
                string id = quest.questId;

                if (string.IsNullOrWhiteSpace(quest.title))
                {
                    errors.Add($"{id}: 제목이 없습니다.");
                }

                CheckNpc(quest.giverNpc, "주는 NPC");
                CheckNpc(quest.turnInNpc, "보고받는 NPC");

                if (quest.requiredLevel < 1)
                {
                    errors.Add($"{id}: 필요 레벨은 1 이상이어야 합니다.");
                }

                foreach (string prerequisite in quest.prerequisiteQuestIds)
                {
                    if (prerequisite == null || !byId.ContainsKey(prerequisite))
                    {
                        errors.Add($"{id}: 선행 퀘스트 '{prerequisite}'가 없습니다.");
                    }
                }

                if (quest.objectives.Count == 0)
                {
                    errors.Add($"{id}: 목표가 하나도 없습니다.");
                }

                foreach (QuestObjective objective in quest.objectives)
                {
                    switch (objective.type)
                    {
                        case QuestObjectiveType.Kill:
                            if (objective.monster == MonsterType.None)
                            {
                                errors.Add($"{id}: 처치할 몬스터를 고르지 않았습니다.");
                            }

                            break;
                        case QuestObjectiveType.Collect:
                            CheckItem(objective.itemId, "수집");
                            break;
                        case QuestObjectiveType.Talk:
                            CheckNpc(objective.npc, "대화 대상");
                            break;
                    }

                    if (objective.type != QuestObjectiveType.Talk && objective.count < 1)
                    {
                        errors.Add($"{id}: 목표 수량은 1 이상이어야 합니다.");
                    }
                }

                if (quest.rewards.gold < 0 || quest.rewards.exp < 0)
                {
                    errors.Add($"{id}: 보상 골드/경험치는 0 이상이어야 합니다.");
                }

                foreach (QuestRewardItem reward in quest.rewards.items)
                {
                    CheckItem(reward.itemId, "보상");
                    if (reward.count < 1)
                    {
                        errors.Add($"{id}: 보상 수량은 1 이상이어야 합니다.");
                    }
                }

                if (HasPrerequisiteCycle(quest, byId, new HashSet<string>()))
                {
                    errors.Add($"{id}: 선행 퀘스트가 서로를 기다려 수락할 수 없습니다.");
                }

                void CheckNpc(NpcType npc, string label)
                {
                    if (!npcTypes.Contains(npc))
                    {
                        errors.Add($"{id}: {label}({npc})가 NpcDatabaseSO에 없습니다.");
                    }
                }

                void CheckItem(string itemId, string label)
                {
                    if (string.IsNullOrEmpty(itemId) || !itemIds.Contains(itemId))
                    {
                        errors.Add($"{id}: {label} 아이템 '{itemId}'가 ItemDatabaseSO에 없습니다.");
                    }
                    else if (itemId.StartsWith("key_", StringComparison.Ordinal))
                    {
                        errors.Add($"{id}: 열쇠는 {label} 아이템으로 쓸 수 없습니다.");
                    }
                }
            }

            return errors;
        }

        // path는 지금 따라가고 있는 선행 사슬이다. 다시 만나면 순환이다.
        private static bool HasPrerequisiteCycle(QuestData quest, Dictionary<string, QuestData> byId, HashSet<string> path)
        {
            if (string.IsNullOrEmpty(quest.questId) || !path.Add(quest.questId))
            {
                return !string.IsNullOrEmpty(quest.questId);
            }

            foreach (string prerequisite in quest.prerequisiteQuestIds)
            {
                if (prerequisite != null && byId.TryGetValue(prerequisite, out QuestData previous)
                    && HasPrerequisiteCycle(previous, byId, path))
                {
                    return true;
                }
            }

            path.Remove(quest.questId);
            return false;
        }
    }
}
