using System.Collections;
using Incheol.Models.Define;
using Incheol.Modules;
using Incheol.Modules.Networking;
using Incheol.Utils;
using TMPro;
using UnityEngine;

namespace Incheol.Controller.Interaction
{
    /// <summary>
    /// 방 봉쇄 전투의 화면 쪽. 진행(웨이브/몬스터/종료)은 서버가 정하고, 여기서는 받은 상태에 맞춰 장벽/문 잠금/소환 예고/
    /// 웨이브 표시만 한다. 장벽과 문 잠금은 "방 안에 있는" 로컬 플레이어에게만 걸린다 - 밖에 있는 사람은 들어올 수 있고,
    /// 들어온 뒤에는 똑같이 나갈 수 없다(서버 GameRoom.BlocksLeaving과 같은 규칙).
    /// </summary>
    public class RoomEncounterView : MonoBehaviour
    {
        [Header("서버 Encounters/{mapId}.json과 같은 값")]
        [SerializeField] private string encounterId;
        [Tooltip("방 중심(월드 X, Z).")]
        [SerializeField] private Vector2 areaCenter;
        [Tooltip("방 크기(X, Z).")]
        [SerializeField] private Vector2 areaSize;
        [SerializeField] private float floorY;

        [Header("봉쇄")]
        [Tooltip("방 테두리의 충돌벽. 로컬 플레이어가 방 안에 갇힌 동안만 켠다.")]
        [SerializeField] private Collider[] barriers;
        [Tooltip("문이 없는 통로에 보여줄 장벽. 봉쇄 중에는 누구에게나 보인다.")]
        [SerializeField] private GameObject[] barrierVisuals;
        [SerializeField] private DoorInteractionController[] doors;

        [Header("표시")]
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField, Min(0.1f)] private float spawnMarkerRadius = 0.8f;
        [SerializeField, Min(0f)] private float clearMessageSeconds = 2.5f;

        // 플레이어 캡슐 반지름보다 살짝 크게 - 충돌벽이 캡슐과 겹친 채 켜지지 않게 한다.
        private const float TrapMargin = 0.45f;

        // 방에서 이만큼 벗어나면(마을 부활 등 순간이동) 갇힌 상태를 푼다.
        private const float ReleaseDistance = 1f;

        private GameEncounterStatePacket state;
        private PlayerMoveController player;
        private bool isTrapped;
        private float clearMessageUntil;

        private bool IsLocked => state != null
            && (state.Phase == GameEncounterPhase.WaveIncoming || state.Phase == GameEncounterPhase.Fighting);

        private void OnEnable()
        {
            SetBarriers(false);
            SetVisuals(false);

            GameServerConnectManager network = GameServerConnectManager.Instance;
            if (network == null)
            {
                return;
            }

            network.OnEncounterState += HandleState;
            if (network.TryGetEncounterState(encounterId, out GameEncounterStatePacket latest))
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

        private void HandleState(GameEncounterStatePacket next)
        {
            if (next.EncounterId != encounterId)
            {
                return;
            }

            // 마지막 웨이브를 잡고 끝난 경우만 클리어다(시간 초과는 웨이브 번호가 처음으로 돌아간다).
            if (state != null && state.Phase == GameEncounterPhase.Fighting && next.Phase == GameEncounterPhase.Cooldown
                && next.Wave == next.TotalWaves && isTrapped)
            {
                clearMessageUntil = Time.time + clearMessageSeconds;
            }

            state = next;
            SetVisuals(IsLocked);

            if (state.Phase == GameEncounterPhase.WaveIncoming)
            {
                ShowSpawnMarkers(state);
            }
        }

        private void Update()
        {
            UpdateTrap();
            UpdateLabel();
        }

        private void UpdateTrap()
        {
            bool trapped = IsLocked && (isTrapped ? IsPlayerWithin(-ReleaseDistance) : IsPlayerWithin(TrapMargin));
            if (trapped == isTrapped)
            {
                return;
            }

            isTrapped = trapped;
            SetBarriers(trapped);
            foreach (DoorInteractionController door in doors)
            {
                if (door != null)
                {
                    door.SetLocked(trapped);
                }
            }
        }

        // 로컬 플레이어가 방 가장자리에서 inset(m) 안쪽에 있는지. 음수면 그만큼 바깥까지 허용한다.
        private bool IsPlayerWithin(float inset)
        {
            if (player == null)
            {
                player = FindAnyObjectByType<PlayerMoveController>();
                if (player == null)
                {
                    return false;
                }
            }

            Vector3 position = player.transform.position;
            return Mathf.Abs(position.x - areaCenter.x) <= areaSize.x * 0.5f - inset
                && Mathf.Abs(position.z - areaCenter.y) <= areaSize.y * 0.5f - inset;
        }

        private void UpdateLabel()
        {
            if (statusLabel == null)
            {
                return;
            }

            string text = string.Empty;
            if (Time.time < clearMessageUntil)
            {
                text = "방 클리어!";
            }
            else if (state != null && state.Phase == GameEncounterPhase.Warning && IsPlayerWithin(0f))
            {
                text = "곧 방이 봉쇄됩니다";
            }
            else if (isTrapped)
            {
                text = $"웨이브 {state.Wave} / {state.TotalWaves}";
            }

            if (statusLabel.text != text)
            {
                statusLabel.text = text;
            }
        }

        private void SetBarriers(bool active)
        {
            foreach (Collider barrier in barriers)
            {
                if (barrier != null)
                {
                    barrier.enabled = active;
                }
            }
        }

        private void SetVisuals(bool active)
        {
            foreach (GameObject visual in barrierVisuals)
            {
                if (visual != null)
                {
                    visual.SetActive(active);
                }
            }
        }

        // 소환 위치에 예고 원을 띄운다. 보스 스킬의 위험 범위 표시를 색만 바꿔 쓴다.
        private void ShowSpawnMarkers(GameEncounterStatePacket incoming)
        {
            if (ObjectPoolManager.Instance == null)
            {
                return;
            }

            float seconds = incoming.DurationMs / 1000f;
            foreach ((float x, float z) in incoming.SpawnPoints)
            {
                var center = new Vector3(x, floorY, z);
                ObjectPoolManager.Instance.GetAsync(AddressableAssetKey.BossTelegraph01.ToString(), spawned =>
                {
                    if (spawned == null)
                    {
                        return;
                    }

                    if (this == null || !spawned.TryGetComponent(out BossTelegraphIndicator indicator))
                    {
                        ObjectPoolManager.Instance?.Release(spawned);
                        return;
                    }

                    indicator.SetColors(new Color(0.55f, 0.2f, 0.9f, 0.25f), new Color(0.65f, 0.25f, 1f, 0.5f),
                        new Color(0.8f, 0.55f, 1f, 0.95f), new Color(1f, 0.9f, 1f, 0.9f));
                    indicator.SetupMarker(center, spawnMarkerRadius, seconds);
                    StartCoroutine(CompleteAfter(indicator, seconds));
                });
            }
        }

        private static IEnumerator CompleteAfter(BossTelegraphIndicator indicator, float seconds)
        {
            yield return new WaitForSeconds(seconds);

            if (indicator != null)
            {
                indicator.Complete(true);
            }
        }
    }
}
