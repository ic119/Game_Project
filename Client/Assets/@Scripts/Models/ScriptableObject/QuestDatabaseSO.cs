using System.Collections.Generic;
using Incheol.Models.Data;
using Incheol.View.UI;
using UnityEngine;

namespace Incheol.Models.SO
{
    /// <summary>
    /// 전체 퀘스트 목록의 원본. 고친 뒤에는 "Tools/퀘스트 정의 서버 JSON 생성"으로 GameServer에 내보낸다.
    /// </summary>
    [CreateAssetMenu(fileName = "QuestDatabaseSO", menuName = "ScriptableObjectAssets/QuestDatabase")]
    public class QuestDatabaseSO : ScriptableObject
    {
        [Tooltip("화면 오른쪽의 진행 중 퀘스트 목록 프리팹")]
        public UI_QuestTrackerView trackerViewPrefab;

        [Tooltip("Q키 퀘스트 창 프리팹")]
        public UI_QuestJournalView journalViewPrefab;

        public List<QuestData> quests = new();
    }
}
