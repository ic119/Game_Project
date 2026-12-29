using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Incheol.Models.Data;
using Incheol.Models.Define;
using Incheol.Models.SO;
using Incheol.Utils;
using UnityEditor;
using UnityEngine;

namespace Incheol.Editor
{
    /// <summary>
    /// QuestDatabaseSO를 GameServer/Quests/Quests.json으로 내보낸다. 서버는 판정에 쓰는 값만 필요하므로 대사는 넣지 않는다.
    /// </summary>
    public static class QuestDefinitionExporter
    {
        private const string ServerQuestsRelativePath = "/../../Server/MainServer/GameServer/Quests/Quests.json";

        [MenuItem("Tools/퀘스트 정의 서버 JSON 생성")]
        public static void Export()
        {
            QuestDatabaseSO quests = Find<QuestDatabaseSO>();
            ItemDatabaseSO items = Find<ItemDatabaseSO>();
            NpcDatabaseSO npcs = Find<NpcDatabaseSO>();
            if (quests == null || items == null || npcs == null)
            {
                Debug.LogError("[QuestDefinitionExporter] QuestDatabaseSO/ItemDatabaseSO/NpcDatabaseSO 에셋이 모두 필요합니다.");
                return;
            }

            List<string> errors = QuestDataRules.Validate(
                quests.quests,
                new HashSet<string>(items.items.Where(item => item != null).Select(item => item.itemId)),
                new HashSet<NpcType>(npcs.npcs.Select(npc => npc.npcType)));
            if (errors.Count > 0)
            {
                Debug.LogError($"[QuestDefinitionExporter] 내보내지 않았습니다. 문제 {errors.Count}건\n{string.Join("\n", errors)}");
                return;
            }

            string path = Path.GetFullPath(Application.dataPath + ServerQuestsRelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, BuildJson(quests.quests));
            Debug.Log($"[QuestDefinitionExporter] 생성 완료 : {path} ({quests.quests.Count}개)");
        }

        private static string BuildJson(IEnumerable<QuestData> quests)
        {
            var file = new QuestFile
            {
                quests = quests.Select(quest => new QuestEntry
                {
                    questId = quest.questId,
                    title = quest.title,
                    giverNpc = quest.giverNpc.ToString(),
                    turnInNpc = quest.turnInNpc.ToString(),
                    requiredLevel = quest.requiredLevel,
                    prerequisiteQuestIds = quest.prerequisiteQuestIds.ToArray(),
                    objectives = quest.objectives.Select(objective => new ObjectiveEntry
                    {
                        type = objective.type.ToString(),
                        targetId = objective.type switch
                        {
                            QuestObjectiveType.Kill => objective.monster.ToString(),
                            QuestObjectiveType.Collect => objective.itemId,
                            _ => objective.npc.ToString()
                        },
                        count = objective.type == QuestObjectiveType.Talk ? 1 : objective.count
                    }).ToArray(),
                    rewards = quest.rewards
                }).ToArray()
            };

            return JsonUtility.ToJson(file, true).Replace("\r\n", "\n") + "\n";
        }

        private static T Find<T>() where T : ScriptableObject
        {
            string[] guids = AssetDatabase.FindAssets($"t:{typeof(T).Name}");
            return guids.Length == 0 ? null : AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        // 아래 필드 이름이 서버 QuestTable이 읽는 JSON 이름이다.
        [Serializable]
        private class QuestFile
        {
            public QuestEntry[] quests;
        }

        [Serializable]
        private class QuestEntry
        {
            public string questId;
            public string title;
            public string giverNpc;
            public string turnInNpc;
            public int requiredLevel;
            public string[] prerequisiteQuestIds;
            public ObjectiveEntry[] objectives;
            public QuestReward rewards;
        }

        [Serializable]
        private class ObjectiveEntry
        {
            public string type;
            public string targetId;
            public int count;
        }
    }
}
