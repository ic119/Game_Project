using Incheol.Models.Define;
using Incheol.Modules;
using UnityEngine;

namespace Incheol.Controller
{
    /// <summary>
    /// 로컬(PlayerMoveController)/원격(RemoteCharacterController) 캐릭터가 함께 쓰는 대쉬 이펙트 재생.
    /// </summary>
    public static class DashEffect
    {
        /// <summary>
        /// Dash01 이펙트를 localOffset만큼 캐릭터 기준으로 옮긴 위치에, 캐릭터가 바라보는 방향으로 재생한다.
        /// </summary>
        public static void Play(Transform character, Vector3 localOffset, float scale)
        {
            if (ObjectPoolManager.Instance == null)
            {
                return;
            }

            Vector3 effectPosition = character.TransformPoint(localOffset);
            GameObject effectInstance = ObjectPoolManager.Instance.Get(AddressableAssetKey.Dash01.ToString(), effectPosition, character.rotation);

            // 풀에서 돌려받은 인스턴스는 프리팹 원본 크기로 초기화되어 있으므로, scale은 그 위에 곱해지는 배율이다.
            if (effectInstance != null && !Mathf.Approximately(scale, 1f))
            {
                effectInstance.transform.localScale *= scale;
            }
        }
    }
}
