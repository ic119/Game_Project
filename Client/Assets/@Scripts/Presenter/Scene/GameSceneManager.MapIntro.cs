using Incheol.Controller.Interaction;
using UnityEngine;

namespace Incheol.Presenter.Scene
{
    // 맵 입장 연출(MapIntro). 로딩 화면이 걷힌 뒤 맵마다 한 번 재생한다. 필드는 GameSceneManager.cs에 있다.
    public partial class GameSceneManager
    {
        private GameObject introducedMapInstance;

        #region Method
        // 최초 로딩의 끝. 맵 이동 중이면 로딩바를 SwapMapAsync가 걷으므로 입장 연출도 그쪽에서 재생한다.
        private async Awaitable CompleteLoadingAsync()
        {
            await loadingTracker.CompleteAsync();

            if (this != null && !isSwappingMap)
            {
                PlayMapIntro();
            }
        }

        // 재접속처럼 같은 맵에 다시 입장하는 경우에는 재생하지 않는다.
        private void PlayMapIntro()
        {
            if (bossHudView == null || currentMapInstance == null || currentMapInstance == introducedMapInstance)
            {
                return;
            }

            introducedMapInstance = currentMapInstance;

            if (currentMapInstance.TryGetComponent(out MapIntro intro))
            {
                bossHudView.PlayMapIntro(intro.Title, intro.Subtitle);
            }
        }
        #endregion
    }
}
