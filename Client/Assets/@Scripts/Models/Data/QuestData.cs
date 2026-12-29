using System;
using System.Collections.Generic;
using Incheol.Models.Define;
using UnityEngine;

namespace Incheol.Models.Data
{
    /// <summary>
    /// 퀘스트 하나의 조건/목표/보상/대사. QuestDatabaseSO의 인스펙터에서 입력한다.
    /// NPC가 퀘스트 목록을 갖지 않고 퀘스트가 NPC를 가리키므로, 퀘스트를 추가할 때 NPC 데이터는 건드리지 않는다.
    /// </summary>
    [Serializable]
    public class QuestData
    {
        [Tooltip("겹치지 않는 ID. 캐릭터 진행 상태가 이 값으로 저장되므로 배포한 뒤에는 바꾸지 않는다.")]
        public string questId;

        public string title;

        [Tooltip("퀘스트를 주는 NPC")]
        public NpcType giverNpc = NpcType.None;

        [Tooltip("완료를 보고받는 NPC")]
        public NpcType turnInNpc = NpcType.None;

        [Min(1)] public int requiredLevel = 1;

        [Tooltip("먼저 완료해야 하는 퀘스트의 questId")]
        public List<string> prerequisiteQuestIds = new();

        public List<QuestObjective> objectives = new();

        public QuestReward rewards = new();

        [Header("대사 (한 칸이 대화창 한 쪽)")]
        [Tooltip("수락하기 전")]
        [TextArea(2, 5)] public List<string> offerLines = new();

        [Tooltip("진행 중")]
        [TextArea(2, 5)] public List<string> progressLines = new();

        [Tooltip("완료를 보고할 때")]
        [TextArea(2, 5)] public List<string> completeLines = new();
    }

    /// <summary>목표 하나. type에 해당하는 대상 칸만 쓴다.</summary>
    [Serializable]
    public class QuestObjective
    {
        public QuestObjectiveType type;

        [Tooltip("처치(Kill)일 때 대상 몬스터")]
        public MonsterType monster = MonsterType.None;

        [Tooltip("수집(Collect)일 때 대상 아이템의 itemId")]
        public string itemId;

        [Tooltip("대화(Talk)일 때 말을 걸 NPC")]
        public NpcType npc = NpcType.None;

        [Tooltip("처치/수집 수량. 대화는 항상 1이다.")]
        [Min(1)] public int count = 1;
    }

    [Serializable]
    public class QuestReward
    {
        [Min(0)] public int gold;
        [Min(0)] public int exp;
        public List<QuestRewardItem> items = new();
    }

    [Serializable]
    public class QuestRewardItem
    {
        public string itemId;
        [Min(1)] public int count = 1;
    }
}
