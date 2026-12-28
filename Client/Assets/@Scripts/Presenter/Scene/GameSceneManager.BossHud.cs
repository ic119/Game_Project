using Incheol.Controller;
using Incheol.Modules;

namespace Incheol.Presenter.Scene
{
    // 보스전 이벤트(RemoteMonsterManager)를 보스 HUD에 잇는다. 필드는 GameSceneManager.cs에 있다.
    public partial class GameSceneManager
    {
        // 구독한 매니저를 기억해 둔다 - 해제할 때 Instance에 접근하면 종료 중에 새로 만들어질 수 있다.
        private RemoteMonsterManager boundBossSource;

        #region Method
        private void BindBossHud()
        {
            UnbindBossHud();

            if (bossHudView == null || RemoteMonsterManager.Instance == null)
            {
                return;
            }

            boundBossSource = RemoteMonsterManager.Instance;
            boundBossSource.BossEncounterStarted += HandleBossEncounterStarted;
            boundBossSource.BossEncounterEnded += HandleBossEncounterEnded;
            boundBossSource.BossAnnounced += HandleBossAnnounced;
        }

        private void UnbindBossHud()
        {
            if (boundBossSource is null)
            {
                return;
            }

            boundBossSource.BossEncounterStarted -= HandleBossEncounterStarted;
            boundBossSource.BossEncounterEnded -= HandleBossEncounterEnded;
            boundBossSource.BossAnnounced -= HandleBossAnnounced;
            boundBossSource = null;
        }

        private void HandleBossEncounterStarted(BossEncounterController encounter)
        {
            if (monsterTargetView != null && monsterTargetView.HasTarget)
            {
                monsterTargetView.ClearTarget();
            }

            bossHudView.Show(encounter.Monster, encounter.PhaseThresholds);
        }

        private void HandleBossEncounterEnded(BossEncounterController encounter, bool defeated)
        {
            if (bossHudView != null)
            {
                bossHudView.Hide(encounter.Monster);
            }
        }

        private void HandleBossAnnounced(string title, string subtitle)
        {
            if (bossHudView != null)
            {
                bossHudView.ShowBanner(title, subtitle);
            }
        }
        #endregion
    }
}
