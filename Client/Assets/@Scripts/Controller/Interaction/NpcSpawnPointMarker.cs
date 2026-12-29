using Incheol.Models.Define;
using UnityEngine;

namespace Incheol.Controller.Interaction
{
    /// <summary>
    /// NPC가 설 자리를 맵 프리팹 안에 표시하는 마커. 위치와 바라보는 방향은 Transform을 그대로 쓴다.
    /// NPC는 맵이 만들어질 때 NpcSpawner가 이 마커의 자식으로 생성하므로 맵을 옮기면 함께 사라진다.
    /// </summary>
    public class NpcSpawnPointMarker : MonoBehaviour
    {
        public NpcType npcType = NpcType.None;

        // 씬 뷰에서 NPC가 설 자리(노랑)와 바라보는 방향을 보여준다.
        private void OnDrawGizmos()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(transform.position + Vector3.up, new Vector3(0.6f, 2f, 0.6f));
            Gizmos.DrawRay(transform.position + Vector3.up, transform.forward);
        }
    }
}
