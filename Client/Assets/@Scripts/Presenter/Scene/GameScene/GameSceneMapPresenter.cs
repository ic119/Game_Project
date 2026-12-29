using Incheol.Controller;
using Incheol.View.UI;
using UnityEngine;

namespace Incheol.Presenter.Scene
{
    /// <summary>
    /// 게임 씬의 미니맵(MiniMapController) 연결을 맡는다. UI_GameScene 인스턴스와
    /// 로컬 플레이어가 둘 다 준비된 시점에 한 번만 컨트롤러를 만든다.
    /// 컨트롤러 오브젝트는 parent(GameSceneManager) 밑에 만들어 씬과 함께 파괴된다.
    /// </summary>
    public class GameSceneMapPresenter
    {
        private readonly Transform parent;

        private UI_GameSceneView gameSceneView;
        private MiniMapController miniMapController;

        public GameSceneMapPresenter(Transform parent)
        {
            this.parent = parent;
        }

        /// <summary>UI_GameScene 인스턴스가 만들어진 시점에 연결한다.</summary>
        public void AttachView(UI_GameSceneView gameSceneView)
        {
            this.gameSceneView = gameSceneView;
        }

        /// <summary>
        /// UI와 로컬 플레이어가 모두 준비된 시점에 호출한다. 이미 만들었으면 아무 일도 하지 않는다.
        /// 미니맵 뷰가 인스펙터에 연결돼 있지 않으면 조용히 건너뛴다.
        /// </summary>
        public void SetupForPlayer(Transform playerTransform)
        {
            if (playerTransform == null)
            {
                return;
            }

            SetupMiniMap(playerTransform);
        }

        private void SetupMiniMap(Transform playerTransform)
        {
            if (miniMapController != null || gameSceneView == null || gameSceneView.MiniMapView == null)
            {
                return;
            }

            GameObject miniMapObject = new GameObject(nameof(MiniMapController));
            miniMapObject.transform.SetParent(parent, false);

            miniMapController = miniMapObject.AddComponent<MiniMapController>();
            miniMapController.Initialize(gameSceneView.MiniMapView, gameSceneView.PlayerMiniMapIcon, gameSceneView.RemotePlayerMiniMapIcon, playerTransform);
        }
    }
}
