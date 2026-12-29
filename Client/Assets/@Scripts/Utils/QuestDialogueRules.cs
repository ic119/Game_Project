using System;
using System.Collections.Generic;
using System.Linq;
using Incheol.Models.Data;
using Incheol.Models.Define;

namespace Incheol.Utils
{
    public enum QuestNpcState
    {
        TurnIn,
        Offer,
        InProgress
    }

    /// <summary>NPC 머리 위 표시.</summary>
    public enum QuestMarker
    {
        None,
        Offer,      // 노란 !
        Ready,      // 노란 ? (완료 보고 또는 대화 목표)
        InProgress  // 회색 ?
    }

    /// <summary>
    /// NPC 대화창에 어떤 퀘스트를 보여줄지 정한다. 표시용이며 수락/완료 가능 여부는 GameServer가 다시 판정한다.
    /// </summary>
    public static class QuestDialogueRules
    {
        /// <summary>이 NPC에게 보여줄 퀘스트. 완료 보고, 수락 가능, 진행 중 순서다.</summary>
        /// <param name="active">진행 중인 questId별 목표 진행 수량</param>
        /// <param name="ownedCount">미장착 보유 수량(수집 목표 확인용)</param>
        public static List<(QuestData Quest, QuestNpcState State)> ForNpc(IEnumerable<QuestData> quests, NpcType npc, int level,
            IReadOnlyDictionary<string, IReadOnlyList<int>> active, ICollection<string> completed, Func<string, int> ownedCount)
        {
            var entries = new List<(QuestData Quest, QuestNpcState State)>();

            foreach (QuestData quest in quests)
            {
                if (active.TryGetValue(quest.questId, out IReadOnlyList<int> progress))
                {
                    if (quest.turnInNpc == npc && IsReady(quest, npc, progress, ownedCount))
                    {
                        entries.Add((quest, QuestNpcState.TurnIn));
                    }
                    else if (quest.giverNpc == npc || quest.turnInNpc == npc)
                    {
                        entries.Add((quest, QuestNpcState.InProgress));
                    }
                }
                else if (quest.giverNpc == npc && CanOffer(quest, level, active, completed))
                {
                    entries.Add((quest, QuestNpcState.Offer));
                }
            }

            return entries.OrderBy(entry => entry.State).ToList();
        }

        /// <summary>지금 수락할 수 있는 퀘스트인지(받는 곳은 상관없다).</summary>
        public static bool CanOffer(QuestData quest, int level, IReadOnlyDictionary<string, IReadOnlyList<int>> active,
            ICollection<string> completed)
        {
            return !active.ContainsKey(quest.questId) && !completed.Contains(quest.questId) && level >= quest.requiredLevel
                && quest.prerequisiteQuestIds.All(completed.Contains);
        }

        /// <summary>이 NPC 머리 위에 띄울 표시. 보고할 것 > 수락할 것 > 말을 걸 것 > 진행 중 순서로 하나만 고른다.</summary>
        public static QuestMarker MarkerFor(IReadOnlyCollection<QuestData> quests, NpcType npc, int level,
            IReadOnlyDictionary<string, IReadOnlyList<int>> active, ICollection<string> completed, Func<string, int> ownedCount)
        {
            List<(QuestData Quest, QuestNpcState State)> entries = ForNpc(quests, npc, level, active, completed, ownedCount);

            if (entries.Any(entry => entry.State == QuestNpcState.TurnIn))
            {
                return QuestMarker.Ready;
            }

            if (entries.Any(entry => entry.State == QuestNpcState.Offer))
            {
                return QuestMarker.Offer;
            }

            if (HasPendingTalk(quests, npc, active))
            {
                return QuestMarker.Ready;
            }

            return entries.Any(entry => entry.Quest.turnInNpc == npc) ? QuestMarker.InProgress : QuestMarker.None;
        }

        /// <summary>진행 중인 퀘스트에 이 NPC와 아직 하지 않은 대화 목표가 있는지.</summary>
        public static bool HasPendingTalk(IEnumerable<QuestData> quests, NpcType npc,
            IReadOnlyDictionary<string, IReadOnlyList<int>> active)
        {
            return quests.Any(quest => active.TryGetValue(quest.questId, out IReadOnlyList<int> progress)
                && quest.objectives.Where((objective, i) => objective.type == QuestObjectiveType.Talk && objective.npc == npc
                    && (i >= progress.Count || progress[i] < 1)).Any());
        }

        public static int RequiredCount(QuestObjective objective) =>
            objective.type == QuestObjectiveType.Talk ? 1 : objective.count;

        /// <summary>모든 목표를 채웠는지.</summary>
        /// <param name="talkingTo">지금 말을 건 NPC. 그 NPC가 대상인 대화 목표는 대화 요청이 먼저 서버에 가므로 채운 것으로 본다.</param>
        public static bool IsReady(QuestData quest, NpcType talkingTo, IReadOnlyList<int> progress, Func<string, int> ownedCount)
        {
            for (int i = 0; i < quest.objectives.Count; i++)
            {
                QuestObjective objective = quest.objectives[i];
                bool met = objective.type switch
                {
                    QuestObjectiveType.Collect => ownedCount(objective.itemId) >= quest.objectives
                        .Where(other => other.type == QuestObjectiveType.Collect && other.itemId == objective.itemId)
                        .Sum(other => other.count),
                    QuestObjectiveType.Talk when objective.npc == talkingTo => true,
                    _ => i < progress.Count && progress[i] >= RequiredCount(objective)
                };

                if (!met)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
