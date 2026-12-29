using System.Collections.Generic;
using Incheol.Models.Data;
using Incheol.Models.Define;
using Incheol.View.UI;
using UnityEngine;

namespace Incheol.Models.SO
{
    /// <summary>
    /// NPC 종류별 이름/프리팹/대사 테이블. MonsterDatabaseSO와 같은 패턴이며 Addressable 이름 "NpcDatabaseSO"로 로드한다.
    /// </summary>
    [CreateAssetMenu(fileName = "NpcDatabaseSO", menuName = "ScriptableObjectAssets/NpcDatabase")]
    public class NpcDatabaseSO : ScriptableObject
    {
        [Tooltip("모든 NPC가 함께 쓰는 대화창 프리팹")]
        public UI_NpcDialogueView dialogueViewPrefab;

        [Tooltip("상인(NpcData.opensShop)이 함께 쓰는 상점 창 프리팹")]
        public UI_ShopView shopViewPrefab;

        public List<NpcData> npcs = new();

        /// <summary>npcType의 데이터를 찾는다. 항목이 몇 개 안 되고 맵을 만들 때만 부르므로 차례로 찾는다.</summary>
        public bool TryGetByType(NpcType npcType, out NpcData data)
        {
            data = npcType == NpcType.None ? null : npcs.Find(npc => npc != null && npc.npcType == npcType);
            return data != null;
        }
    }
}
