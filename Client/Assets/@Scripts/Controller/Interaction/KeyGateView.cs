using System;
using Incheol.Modules;
using Incheol.Modules.Networking;
using UnityEngine;

namespace Incheol.Controller.Interaction
{
    /// <summary>
    /// 열쇠가 있어야 열리는 문 묶음의 화면 쪽. 열었는지는 서버가 정한다(GameRoom.KeyGates) - 여기서는 잠긴 문을 누르면
    /// 열쇠 사용을 요청하고, 서버가 열렸다고 알리면 잠금을 풀고 누른 문을 연다. 열쇠가 없을 때의 안내는 GameSceneManager가 한다.
    /// </summary>
    public class KeyGateView : MonoBehaviour
    {
        // 응답을 받기 전에 연타로 같은 요청을 다시 보내지 않는 시간.
        private const float RequestIntervalSeconds = 1f;

        [Header("서버 Encounters/{mapId}.json의 keyGates와 같은 값")]
        [SerializeField] private string gateId;
        [SerializeField] private string keyItemId;

        [SerializeField] private DoorInteractionController[] doors;

        private Action[] requestHandlers;
        private DoorInteractionController requestedDoor;
        private float nextRequestTime;

        private void OnEnable()
        {
            requestHandlers = new Action[doors.Length];
            for (int i = 0; i < doors.Length; i++)
            {
                DoorInteractionController door = doors[i];
                if (door == null)
                {
                    continue;
                }

                requestHandlers[i] = () => RequestOpen(door);
                door.KeyRequested += requestHandlers[i];
            }

            SetLocked(true);

            GameServerConnectManager network = GameServerConnectManager.Instance;
            if (network == null)
            {
                return;
            }

            network.OnEncounterState += HandleState;
            if (network.TryGetEncounterState(gateId, out GameEncounterStatePacket latest))
            {
                HandleState(latest);
            }
        }

        private void OnDisable()
        {
            for (int i = 0; i < doors.Length; i++)
            {
                if (doors[i] != null)
                {
                    doors[i].KeyRequested -= requestHandlers[i];
                }
            }

            if (GameServerConnectManager.Instance != null)
            {
                GameServerConnectManager.Instance.OnEncounterState -= HandleState;
            }
        }

        private void RequestOpen(DoorInteractionController door)
        {
            if (GameServerConnectManager.Instance == null || Time.unscaledTime < nextRequestTime)
            {
                return;
            }

            requestedDoor = door;
            nextRequestTime = Time.unscaledTime + RequestIntervalSeconds;
            GameServerConnectManager.Instance.SendUseItem(keyItemId);
        }

        private void HandleState(GameEncounterStatePacket state)
        {
            if (state.EncounterId != gateId)
            {
                return;
            }

            bool opened = state.Phase == GameEncounterPhase.Cooldown;
            SetLocked(!opened);

            if (opened && requestedDoor != null)
            {
                requestedDoor.Open();
                requestedDoor = null;
            }
        }

        private void SetLocked(bool locked)
        {
            foreach (DoorInteractionController door in doors)
            {
                if (door != null)
                {
                    door.SetKeyLocked(locked);
                }
            }
        }
    }
}
