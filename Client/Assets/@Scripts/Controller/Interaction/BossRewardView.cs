using Incheol.Modules;
using Incheol.Modules.Networking;
using TMPro;
using UnityEngine;

namespace Incheol.Controller.Interaction
{
    /// <summary>
    /// 보스 처치 보상의 화면 쪽: 서버가 보상이 열렸다고 알리면 귀환 포털을 켜고 안내를 띄운다. 보상 상자는 RemoteChestManager가 만든다.
    /// 상태는 봉쇄 전투와 같은 알림(Game_EncounterStateNotify)으로 온다 - Cooldown이면 열림, 그 밖에는 닫힘.
    /// 포털은 맵 데이터 내보내기에 섞이지 않도록 프리팹에는 닫힌(Is Open 끔) 비활성 상태로 둔다.
    /// </summary>
    public class BossRewardView : MonoBehaviour
    {
        [Tooltip("서버 Encounters/{mapId}.json bossRewards의 rewardId.")]
        [SerializeField] private string rewardId;
        [Tooltip("보상이 열려 있는 동안만 켜는 귀환 포털. 위치는 서버의 portal 좌표와 같아야 한다.")]
        [SerializeField] private MapPortalController portal;
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField, Min(0f)] private float messageSeconds = 4f;
        [Tooltip("남은 시간이 이 값(초) 이하면 곧 닫힌다고 알린다.")]
        [SerializeField, Min(0f)] private float closingWarningSeconds = 15f;

        private bool isActive;
        private float openedAt;
        private float closesAt;

        private void OnEnable()
        {
            Apply(false, 0f);

            GameServerConnectManager network = GameServerConnectManager.Instance;
            if (network == null)
            {
                return;
            }

            network.OnEncounterState += HandleState;
            if (network.TryGetEncounterState(rewardId, out GameEncounterStatePacket latest))
            {
                HandleState(latest);
            }
        }

        private void OnDisable()
        {
            if (GameServerConnectManager.Instance != null)
            {
                GameServerConnectManager.Instance.OnEncounterState -= HandleState;
            }
        }

        private void HandleState(GameEncounterStatePacket state)
        {
            if (state.EncounterId == rewardId)
            {
                Apply(state.Phase == GameEncounterPhase.Cooldown, state.DurationMs / 1000f);
            }
        }

        private void Apply(bool active, float remainingSeconds)
        {
            isActive = active;
            openedAt = Time.time;
            closesAt = Time.time + remainingSeconds;

            if (portal != null)
            {
                portal.SetOpen(active);
                portal.gameObject.SetActive(active);
            }
        }

        private void Update()
        {
            if (statusLabel == null)
            {
                return;
            }

            string text = string.Empty;
            if (isActive)
            {
                float remaining = closesAt - Time.time;
                if (remaining <= closingWarningSeconds)
                {
                    text = $"귀환 포탈이 {Mathf.CeilToInt(Mathf.Max(0f, remaining))}초 뒤 닫힙니다";
                }
                else if (Time.time - openedAt < messageSeconds)
                {
                    text = "보스 처치! 귀환 포탈이 열렸습니다";
                }
            }

            if (statusLabel.text != text)
            {
                statusLabel.text = text;
            }
        }
    }
}
