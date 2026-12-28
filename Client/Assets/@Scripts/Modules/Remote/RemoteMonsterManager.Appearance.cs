using Incheol.Controller;
using UnityEngine;

namespace Incheol.Modules
{
    // 몬스터가 생기고 사라지는 순간의 연출. 이펙트는 MonsterDatabaseSO의 appearEffect/vanishEffect가 정한다.
    public partial class RemoteMonsterManager
    {
        private const float AppearSeconds = 0.35f;
        private const float VanishSeconds = 0.5f;

        #region Method
        // 보스는 다가갔을 때의 등장 연출이 따로 있으므로 여기서는 건너뛴다.
        private void PlayAppearance(RemoteMonsterController controller, MonsterData monsterData)
        {
            if (monsterData.bossPresentation != null && monsterData.bossPresentation.enabled)
            {
                return;
            }

            PlayEffect(database.appearEffect, controller.transform.position, Quaternion.identity, 0f);
            controller.PlayAppear(AppearSeconds);
        }

        // 사망 모션이 끝나 갈 때 줄어들며 사라진다. 실제 제거는 호출부의 Destroy(dieAnimationDuration)가 한다.
        private void PlayVanishing(RemoteMonsterController controller)
        {
            float delay = Mathf.Max(0f, dieAnimationDuration - VanishSeconds);
            controller.PlayVanish(delay, VanishSeconds,
                () => PlayEffect(database.vanishEffect, controller.transform.position, Quaternion.identity, 0f));
        }
        #endregion
    }
}
