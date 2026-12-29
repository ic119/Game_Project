using System;
using System.Collections.Generic;
using Incheol.Models.Define;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace Incheol.Models.Data
{
    /// <summary>
    /// NPC 한 명의 이름/외형/대사. NpcDatabaseSO의 인스펙터에서 입력한다.
    /// </summary>
    [Serializable]
    public class NpcData
    {
        [Tooltip("맵 프리팹의 NpcSpawnPointMarker가 고르는 NPC 종류")]
        public NpcType npcType = NpcType.None;

        [Tooltip("대화창에 표시할 이름")]
        public string displayName;

        [Tooltip("Addressables에 등록된 NPC 프리팹")]
        public AssetReferenceGameObject prefab;

        [Tooltip("미니맵에 표시할 아이콘. 비우면 미니맵에 표시하지 않는다.")]
        public Sprite miniMapIcon;

        [Tooltip("말을 걸 수 있는 거리(m)")]
        [Min(0.5f)] public float interactRadius = 2f;

        [Tooltip("켜면 대화창에 구입/판매 버튼이 나온다. 파는 목록은 서버 Shops.json에서 NpcType 이름으로 정한다.")]
        public bool opensShop;

        [Tooltip("대사. 한 칸이 대화창 한 쪽이며 위에서부터 차례로 보여준다.")]
        [TextArea(2, 5)] public List<string> dialogueLines = new();
    }
}
