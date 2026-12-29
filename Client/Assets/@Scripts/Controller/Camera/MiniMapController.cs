using System.Collections.Generic;
using Incheol.Controller.Interaction;
using Incheol.Modules;
using Incheol.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace Incheol.Controller
{
    /// <summary>
    /// GameScene의 미니맵을 담당한다. 플레이어 머리 위에서 수직으로 내려다보는 전용 카메라를 직접 생성해
    /// RenderTexture로 렌더링하고, 그 결과를 UI_GameSceneView.miniMapView(RawImage)에 표시한다.
    /// 카메라는 플레이어의 XZ 위치만 따라가고 회전은 항상 고정(정북이 위)이므로, 플레이어가 방향을
    /// 바꿔도 미니맵 자체는 회전하지 않는다(북쪽 고정 방식 - 플레이어 시점 회전 방식과 반대).
    /// 플레이어 위치 표시는 playerMiniMapIcon 스프라이트로 만든 UI Image를 미니맵 위에 올려두고,
    /// 미니맵 카메라 기준 뷰포트 좌표로 매 프레임 갱신한다. 카메라가 플레이어를 그대로 따라가므로
    /// 결과적으로 항상 중앙 부근에 위치하지만, 실제 월드 좌표를 투영하는 방식이라 이후 카메라를
    /// 맵 전체를 비추는 고정형으로 바꾸더라도 이 위치 계산 로직 자체는 그대로 재사용할 수 있다.
    /// NPC 아이콘은 범위를 벗어나면 숨기지 않고 가장자리에 붙여 방향을 알려준다.
    /// </summary>
    public class MiniMapController : MonoBehaviour
    {
        #region Variable
        [Header("Camera")]
        [SerializeField, Min(1f)] private float cameraHeight = 30f;
        [SerializeField, Min(1f)] private float orthographicSize = 15f;
        [SerializeField, Min(32)] private int renderTextureSize = 256;

        [Header("Player Icon")]
        [SerializeField] private Vector2 playerIconSize = new Vector2(24f, 24f);

        [Header("NPC Icon")]
        [SerializeField] private Vector2 npcIconSize = new Vector2(28f, 28f);

        // 항상 정북(+Z)이 위로 오도록 고정된 회전값. 플레이어의 Y축 회전을 전혀 반영하지 않으므로
        // 플레이어가 회전해도 미니맵은 돌지 않는다.
        private static readonly Quaternion TopDownRotation = Quaternion.Euler(90f, 0f, 0f);

        private Camera miniMapCamera;
        private RenderTexture renderTexture;
        private RawImage miniMapView;
        private RectTransform playerIconRect;
        private Transform playerTransform;
        private Sprite remotePlayerIconSprite;

        // 다른 플레이어별 아이콘. 원격 캐릭터가 파괴되면(퇴장/시야 이탈/맵 이동) 다음 프레임에 함께 지운다.
        private readonly Dictionary<RemoteCharacterController, RectTransform> remoteIcons = new();
        private readonly List<RemoteCharacterController> removedPlayers = new();

        // NPC 아이콘은 전용 레이어에 모아 두어 항상 플레이어 아이콘들보다 아래에 그려지게 한다.
        private RectTransform npcIconLayer;
        private readonly Dictionary<NpcInteractionController, RectTransform> npcIcons = new();
        private readonly List<NpcInteractionController> removedNpcs = new();
        #endregion

        #region LifeCycle
        private void LateUpdate()
        {
            if (playerTransform == null)
            {
                return;
            }

            UpdateCameraTransform();
            UpdatePlayerIconPosition();
            UpdateRemotePlayerIcons();
            UpdateNpcIcons();
        }

        private void OnDestroy()
        {
            if (miniMapView != null && miniMapView.texture == renderTexture)
            {
                miniMapView.texture = null;
            }

            if (renderTexture != null)
            {
                renderTexture.Release();
                Destroy(renderTexture);
            }

            if (miniMapCamera != null)
            {
                Destroy(miniMapCamera.gameObject);
            }

            if (playerIconRect != null)
            {
                Destroy(playerIconRect.gameObject);
            }

            foreach (RectTransform icon in remoteIcons.Values)
            {
                if (icon != null)
                {
                    Destroy(icon.gameObject);
                }
            }

            remoteIcons.Clear();

            if (npcIconLayer != null)
            {
                Destroy(npcIconLayer.gameObject);
            }

            npcIcons.Clear();
        }
        #endregion

        #region Method
        /// <summary>
        /// GameSceneManager가 UI_GameScene과 로컬 플레이어가 모두 준비된 시점에 한 번 호출한다.
        /// </summary>
        public void Initialize(RawImage _miniMapView, Sprite _playerIconSprite, Sprite _remotePlayerIconSprite, Transform _playerTransform)
        {
            if (_miniMapView == null || _playerTransform == null)
            {
                DebugLogManager.GenerateErrorMessage<MiniMapController>("miniMapView 또는 playerTransform이 없어 미니맵을 초기화할 수 없습니다.");
                return;
            }

            miniMapView = _miniMapView;
            playerTransform = _playerTransform;
            remotePlayerIconSprite = _remotePlayerIconSprite;

            CreateMiniMapCamera();
            CreateNpcIconLayer();
            playerIconRect = MapPlayerIcon.Create(miniMapView, "PlayerMiniMapIcon", _playerIconSprite, playerIconSize);
            UpdateCameraTransform();
            UpdatePlayerIconPosition();
        }

        private void CreateMiniMapCamera()
        {
            renderTexture = new RenderTexture(renderTextureSize, renderTextureSize, 16)
            {
                name = "MiniMapRenderTexture"
            };

            GameObject cameraObject = new GameObject("MiniMapCamera");
            cameraObject.transform.SetParent(transform, false);

            miniMapCamera = cameraObject.AddComponent<Camera>();
            miniMapCamera.orthographic = true;
            miniMapCamera.orthographicSize = orthographicSize;
            // 지형만 그린다. 플레이어 위치는 UI 아이콘으로 따로 표시한다.
            miniMapCamera.cullingMask = MapLayer.Mask;
            miniMapCamera.targetTexture = renderTexture;
            miniMapCamera.clearFlags = CameraClearFlags.SolidColor;
            miniMapCamera.backgroundColor = Color.black;

            miniMapView.texture = renderTexture;
        }

        private void CreateNpcIconLayer()
        {
            npcIconLayer = new GameObject("NpcMiniMapIcons", typeof(RectTransform)).GetComponent<RectTransform>();
            npcIconLayer.SetParent(miniMapView.rectTransform, false);
            npcIconLayer.anchorMin = Vector2.zero;
            npcIconLayer.anchorMax = Vector2.one;
            npcIconLayer.offsetMin = npcIconLayer.offsetMax = Vector2.zero;
        }

        /// <summary>
        /// 카메라의 XZ 위치만 플레이어를 따라가고, 회전은 TopDownRotation으로 고정한다.
        /// </summary>
        private void UpdateCameraTransform()
        {
            Vector3 position = playerTransform.position;
            miniMapCamera.transform.SetPositionAndRotation(
                new Vector3(position.x, position.y + cameraHeight, position.z),
                TopDownRotation);
        }

        /// <summary>
        /// 미니맵 카메라 기준 뷰포트 좌표로 플레이어 월드 위치를 투영해 아이콘의 UI 위치를 갱신한다.
        /// </summary>
        private void UpdatePlayerIconPosition()
        {
            if (playerIconRect == null)
            {
                return;
            }

            MapPlayerIcon.Place(playerIconRect, miniMapView, miniMapCamera, playerTransform.position);
        }

        /// <summary>
        /// 원격 플레이어마다 아이콘을 만들어 위치를 맞춘다. 미니맵 범위 밖에 있으면 RawImage 바깥에 그려지지 않도록 숨긴다.
        /// </summary>
        private void UpdateRemotePlayerIcons()
        {
            RemovePlayerIconsOfDespawned();

            RemotePlayerManager manager = RemotePlayerManager.Instance;
            if (manager == null)
            {
                return;
            }

            foreach (RemoteCharacterController player in manager.RemotePlayers)
            {
                if (player == null)
                {
                    continue;
                }

                if (!remoteIcons.TryGetValue(player, out RectTransform icon))
                {
                    icon = MapPlayerIcon.Create(miniMapView, "RemotePlayerMiniMapIcon", remotePlayerIconSprite, playerIconSize);
                    // 겹치면 내 아이콘이 위에 보이게 한다. 맨 아래(0번)는 NPC 레이어다.
                    icon.SetSiblingIndex(1);
                    remoteIcons.Add(player, icon);
                }

                Vector3 position = player.transform.position;
                Vector3 viewportPoint = miniMapCamera.WorldToViewportPoint(position);
                bool inView = viewportPoint.x >= 0f && viewportPoint.x <= 1f && viewportPoint.y >= 0f && viewportPoint.y <= 1f;

                icon.gameObject.SetActive(inView);
                if (inView)
                {
                    MapPlayerIcon.Place(icon, miniMapView, miniMapCamera, position);
                }
            }
        }

        /// <summary>
        /// NPC마다 아이콘을 만들어 위치를 맞춘다. 맵이 바뀌어 사라진 NPC의 아이콘은 지운다.
        /// </summary>
        private void UpdateNpcIcons()
        {
            RemoveNpcIconsOfDespawned();

            foreach (NpcInteractionController npc in NpcInteractionController.Active)
            {
                if (npc.MiniMapIcon == null)
                {
                    continue;
                }

                if (!npcIcons.TryGetValue(npc, out RectTransform icon))
                {
                    icon = MapPlayerIcon.Create(miniMapView, "NpcMiniMapIcon", npc.MiniMapIcon, npcIconSize);
                    icon.SetParent(npcIconLayer, false);
                    npcIcons.Add(npc, icon);
                }

                MapPlayerIcon.PlaceClamped(icon, miniMapView, miniMapCamera, npc.transform.position);
            }
        }

        private void RemoveNpcIconsOfDespawned()
        {
            foreach (KeyValuePair<NpcInteractionController, RectTransform> pair in npcIcons)
            {
                if (pair.Key == null || !pair.Key.isActiveAndEnabled)
                {
                    removedNpcs.Add(pair.Key);
                }
            }

            foreach (NpcInteractionController npc in removedNpcs)
            {
                if (npcIcons[npc] != null)
                {
                    Destroy(npcIcons[npc].gameObject);
                }

                npcIcons.Remove(npc);
            }

            removedNpcs.Clear();
        }

        private void RemovePlayerIconsOfDespawned()
        {
            foreach (KeyValuePair<RemoteCharacterController, RectTransform> pair in remoteIcons)
            {
                if (pair.Key == null)
                {
                    removedPlayers.Add(pair.Key);
                }
            }

            foreach (RemoteCharacterController player in removedPlayers)
            {
                if (remoteIcons[player] != null)
                {
                    Destroy(remoteIcons[player].gameObject);
                }

                remoteIcons.Remove(player);
            }

            removedPlayers.Clear();
        }
        #endregion
    }
}
