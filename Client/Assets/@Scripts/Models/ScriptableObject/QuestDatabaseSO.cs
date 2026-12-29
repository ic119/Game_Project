using System.Collections.Generic;
using Incheol.Models.Data;
using UnityEngine;

namespace Incheol.Models.SO
{
    /// <summary>
    /// 전체 퀘스트 목록의 원본. 고친 뒤에는 "Tools/퀘스트 정의 서버 JSON 생성"으로 GameServer에 내보낸다.
    /// </summary>
    [CreateAssetMenu(fileName = "QuestDatabaseSO", menuName = "ScriptableObjectAssets/QuestDatabase")]
    public class QuestDatabaseSO : ScriptableObject
    {
        public List<QuestData> quests = new();
    }
}
