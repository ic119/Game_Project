using Incheol.Models.Define;
using Incheol.Modules;
using Incheol.Presenter.Scene;
using Incheol.Utils;
using Incheol.View.UI;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace Incheol.Controller.Interaction
{
    // ScriptableObject/프리팹에 정수값으로 직렬화되므로 기존 멤버의 번호는 유지한다(과거 SceneLoad=0은 폐기됨).
    public enum PortalTeleportType
    {
        CoordinateTeleport = 1, // 같은 씬 내의 다른 위치로 순간이동
        MapSwap = 2             // 씬은 유지한 채 맵 프리팹만 교체 (GameSceneManager.SwapMap, GameServer Game_MapChangeRequest 연동)
    }

    /// <summary>
    /// 맵 이동 및 순간이동을 지원하는 포털 컨트롤러 컴포넌트.
    /// 플레이어가 포털 영역에 진입했을 때 같은 씬 내 좌표 이동, 또는 씬은 유지한 채 맵 프리팹만
    /// 교체(GameSceneManager.SwapMap)하는 것 중 하나를 처리하며, 연한 파랑 계열의 빛 펄스,
    /// 룬 링 회전, 파티클 상승 등의 시각 효과를 제어한다.
    /// 다른 Scene(예: LobbyScene)으로의 전환은 맵 프리팹으로 표현할 수 없어 이 컨트롤러의 책임 밖이다.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class MapPortalController : MonoBehaviour
    {
        #region Variable
        [Header("Teleport Settings")]
        [Tooltip("포털 동작 방식: 좌표 텔레포트 또는 맵 스왑")]
        [SerializeField] private PortalTeleportType teleportType = PortalTeleportType.CoordinateTeleport;

        [Tooltip("MapSwap 방식일 때 로드할 맵의 Addressable 키. GameSceneManager.SwapMap으로 전달된다.")]
        [SerializeField] private AddressableAssetKey targetMapKey = AddressableAssetKey.None;

        [Tooltip("MapSwap 방식일 때 새 맵 안에서 플레이어를 배치할 진입 지점 Transform의 이름")]
        [SerializeField] private string targetMapEntryPointName = "RespawnPoint";

        [Tooltip("CoordinateTeleport 방식일 때 이동할 목표 Transform")]
        [SerializeField] private Transform targetDestination;

        [Tooltip("CoordinateTeleport 방식일 때 목표 Transform이 없을 경우 이동할 고정 월드 좌표")]
        [SerializeField] private Vector3 targetCoordinate = Vector3.zero;

        [Tooltip("포털 진입 후 텔레포트 실행까지의 지연 시간(초)")]
        [SerializeField, Min(0f)] private float teleportDelay = 0.5f;

        [Tooltip("포털 재사용 쿨다운 시간(초)")]
        [SerializeField, Min(0.1f)] private float cooldownTime = 2f;

        [Header("Availability")]
        [Tooltip("포털이 열려 있는지. 끄면(닫힌 포털) 들어가도 이동하지 않고 아래 안내 문구만 보여준다. 도착 맵이 아직 준비되지 않았을 때 " +
            "포털을 먼저 배치해 두는 용도다 - 닫힌 포털은 서버 맵 데이터 내보내기(MapDataExporter)에서도 빠지므로, 도착 맵이 없어도 " +
            "이 맵의 데이터(상자 등)를 내보낼 수 있다. 도착 맵이 준비되면 켜고 맵 데이터를 다시 내보낸다.")]
        [SerializeField] private bool isOpen = true;

        [Tooltip("닫힌 포털에 들어갔을 때 보여줄 안내 문구.")]
        [SerializeField] private string closedMessage = "아직 갈 수 없는 지역입니다.";

        [Header("Interaction")]
        [Tooltip("즉시 진입이 아닌 상호작용 키(F 등) 입력이 필요한지 여부")]
        [SerializeField] private bool requireInteractionKey = false;

        [Tooltip("상호작용 키 (requireInteractionKey가 true일 때 사용)")]
        [SerializeField] private KeyCode interactionKey = KeyCode.F;

        [Tooltip("화면 안내에 표시할 행동 설명 (requireInteractionKey가 true일 때 \"[F] 입장\"처럼 보인다)")]
        [SerializeField] private string interactionLabel = "입장";

        [Header("Visual Effects")]
        [Tooltip("포털 중앙의 포인트 라이트 (부드러운 호흡/펄스 효과용)")]
        [SerializeField] private Light portalLight;

        [Tooltip("빛 펄스 속도")]
        [SerializeField] private float lightPulseSpeed = 2f;

        [Tooltip("최소 빛 강도")]
        [SerializeField] private float minLightIntensity = 1.2f;

        [Tooltip("최대 빛 강도")]
        [SerializeField] private float maxLightIntensity = 2.8f;

        [Tooltip("지속적으로 회전시킬 룬/링 Transform 배열")]
        [SerializeField] private Transform[] rotatingRings;

        [Tooltip("각 링의 회전 속도 (Y축 기준, 양수/음수로 시계/반시계 방향)")]
        [SerializeField] private float[] ringRotationSpeeds;

        [Tooltip("플레이어 진입 시 추가로 재생할 버스트/진입 파티클 (선택 사항)")]
        [SerializeField] private ParticleSystem enterBurstEffect;

        [Header("Audio")]
        [Tooltip("포털 진입 시 재생할 오디오 클립")]
        [SerializeField] private AudioClip teleportSound;

        [Header("Events")]
        [Tooltip("텔레포트 시작 시 호출되는 이벤트")]
        public UnityEvent onTeleportStarted;

        [Tooltip("텔레포트 완료 시 호출되는 이벤트")]
        public UnityEvent onTeleportCompleted;

        private bool isTeleporting = false;
        private bool isCoolingDown = false;
        private bool isPlayerInside = false;
        private GameObject currentPlayerObject;
        private AudioSource audioSource;

        /// <summary>포털이 열려 있는지(닫힌 포털은 이동하지 않고 안내만 한다).</summary>
        public bool IsOpen => isOpen;

        /// <summary>런타임에 포털을 열거나 닫는다(보스 처치 때만 열리는 귀환 포털 - BossRewardView).</summary>
        public void SetOpen(bool open) => isOpen = open;
        #endregion

        #region LifeCycle
        private void Awake()
        {
            Collider col = GetComponent<Collider>();
            if (col != null)
            {
                col.isTrigger = true;
            }

            audioSource = GetComponent<AudioSource>();
            if (audioSource == null && teleportSound != null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 0.8f;
            }

        }

        // Awake가 아니라 Start에서 검사한다 - 런타임에 생성하는 포털(던전 게이트)은 Instantiate 직후 SetTargetMap으로 목적지를
        // 채우므로, Awake에서 검사하면 곧 채워질 값을 두고 "도착 맵이 없다"는 거짓 오류를 낸다.
        private void Start()
        {
            ValidateSettings();
        }

        /// <summary>
        /// 잘못된 설정을 시작 시점에 알린다. 프리팹에는 정수값으로 직렬화되므로 enum에서 번호가 폐기되면(과거 SceneLoad=0) 옛 프리팹에
        /// 정의되지 않은 값이 남아, switch에 걸리는 case가 없어 연출만 나오고 이동하지 않는 조용한 실패가 된다.
        /// 닫힌 포털은 이동하지 않으므로 목적지 설정을 검사하지 않는다(도착 맵이 아직 준비되지 않았을 수 있다).
        /// </summary>
        private void ValidateSettings()
        {
            if (!System.Enum.IsDefined(typeof(PortalTeleportType), teleportType))
            {
                DebugLogManager.GenerateErrorMessage<MapPortalController>($"'{name}' 포털의 종류 값({(int)teleportType})이 올바르지 않습니다. 인스펙터에서 Teleport Type을 다시 선택하세요.");
                return;
            }

            if (isOpen && teleportType == PortalTeleportType.MapSwap && targetMapKey == AddressableAssetKey.None)
            {
                DebugLogManager.GenerateErrorMessage<MapPortalController>($"'{name}' 포털은 열려 있는데 도착 맵(Target Map Key)이 지정되지 않았습니다. 도착 맵이 아직 없다면 Is Open을 끄세요.");
            }
        }

        private void Update()
        {
            UpdateVisualEffects();

            if (isPlayerInside && requireInteractionKey && !isTeleporting && !isCoolingDown)
            {
                // 채팅 입력 중에 상호작용 키 글자를 쳐서 맵이 이동되지 않도록 한다(InputBlocker).
                if (!InputBlocker.IsBlocked && Input.GetKeyDown(interactionKey))
                {
                    StartTeleportSequence(currentPlayerObject);
                }
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (isTeleporting || isCoolingDown)
            {
                return;
            }

            // 플레이어 캐릭터(PlayerMoveController 소유)인지 판별
            PlayerMoveController playerMove = other.GetComponentInParent<PlayerMoveController>();
            if (playerMove == null)
            {
                return;
            }

            isPlayerInside = true;
            currentPlayerObject = playerMove.gameObject;

            if (!requireInteractionKey)
            {
                StartTeleportSequence(currentPlayerObject);
            }
            else
            {
                // 키 입력이 필요한 포털만 안내가 의미 있다(즉시 진입 포털은 안내를 볼 틈 없이 이동한다).
                UI_InteractionPromptView.Instance?.Show(this, $"[{interactionKey}] {interactionLabel}");
            }
        }

        private void OnDisable()
        {
            // 지연 중에 이 포털이 파괴/비활성화되면(코루틴이 중단돼 위의 해제 줄이 실행되지 않는다) 입력이 계속 막히므로 푼다.
            InputBlocker.SetBlocked(this, false);

            // 범위 안에서 포털이 사라지면 OnTriggerExit이 호출되지 않아 화면 안내가 남는다.
            UI_InteractionPromptView.Instance?.Hide(this);
        }

        private void OnTriggerExit(Collider other)
        {
            PlayerMoveController playerMove = other.GetComponentInParent<PlayerMoveController>();
            if (playerMove != null && playerMove.gameObject == currentPlayerObject)
            {
                isPlayerInside = false;
                currentPlayerObject = null;
                UI_InteractionPromptView.Instance?.Hide(this);
            }
        }
        #endregion

        #region Method
        /// <summary>
        /// 포털의 빛 호흡 효과와 룬 링들의 부드러운 회전을 매 프레임 업데이트한다.
        /// </summary>
        private void UpdateVisualEffects()
        {
            // 포인트 라이트 펄스 애니메이션
            if (portalLight != null)
            {
                float t = (Mathf.Sin(Time.time * lightPulseSpeed) + 1f) * 0.5f;
                portalLight.intensity = Mathf.Lerp(minLightIntensity, maxLightIntensity, t);
            }

            // 바닥 및 공중 룬 링 회전
            if (rotatingRings != null)
            {
                for (int i = 0; i < rotatingRings.Length; i++)
                {
                    if (rotatingRings[i] == null)
                    {
                        continue;
                    }

                    float speed = (ringRotationSpeeds != null && i < ringRotationSpeeds.Length)
                        ? ringRotationSpeeds[i]
                        : 20f * (i % 2 == 0 ? 1f : -1f);

                    rotatingRings[i].Rotate(Vector3.up, speed * Time.deltaTime, Space.Self);
                }
            }
        }

        /// <summary>
        /// 텔레포트 시퀀스를 시작한다. 지연 시간 후 설정된 목적지로 이동한다.
        /// </summary>
        public void StartTeleportSequence(GameObject player)
        {
            if (isTeleporting || isCoolingDown)
            {
                return;
            }

            // 닫힌 포털은 이동 연출/입력 잠금/서버 요청 없이 안내만 한다. 쿨다운을 걸어 포털 안에 서 있어도 안내가 반복되지 않게 한다.
            if (!isOpen)
            {
                ShowClosedMessage();
                return;
            }

            StartCoroutine(TeleportRoutine(player));
        }

        private void ShowClosedMessage()
        {
            GameManager.Instance?.ShowAlarmPopup("포털", closedMessage);
            StartCoroutine(CooldownRoutine());
        }

        private IEnumerator TeleportRoutine(GameObject player)
        {
            isTeleporting = true;
            UI_InteractionPromptView.Instance?.Hide(this);
            onTeleportStarted?.Invoke();

            // 맵 이동 포털은 진입 순간부터 입력을 잠근다. 서버는 "포털 반경 + 2m 안"에 있을 때만 맵 이동을 승인하는데, 지연
            // (teleportDelay) 동안 계속 걸어 나가면 로딩이 끝날 때 반경 밖이라 거부될 수 있다. 지연이 끝나면
            // GameSceneManager.SwapMap이 자기 잠금을 먼저 걸므로(동기 호출) 아래에서 이 잠금을 풀어도 빈틈이 없다.
            if (teleportType == PortalTeleportType.MapSwap)
            {
                InputBlocker.SetBlocked(this, true);
            }

            // 진입 파티클 및 사운드 재생
            if (enterBurstEffect != null)
            {
                enterBurstEffect.Play();
            }

            if (audioSource != null && teleportSound != null)
            {
                audioSource.PlayOneShot(teleportSound);
            }

            if (teleportDelay > 0f)
            {
                yield return new WaitForSeconds(teleportDelay);
            }

            ExecuteTeleport(player);

            // ExecuteTeleport가 일찍 끝난 경우(사망, 설정 오류)에도 반드시 푼다. 맵 이동이 시작됐다면 SwapMap의 잠금이 이어받는다.
            InputBlocker.SetBlocked(this, false);

            isTeleporting = false;
            StartCoroutine(CooldownRoutine());
        }

        /// <summary>
        /// 실제 좌표 이동 또는 맵 스왑을 수행한다.
        /// </summary>
        private void ExecuteTeleport(GameObject player)
        {
            // 텔레포트 연출 도중 사망했으면 이동하지 않는다 - 서버도 사망 중 맵 이동(Game_MapChangeRequest)을 거부하므로,
            // 클라이언트만 새 맵으로 넘어가 서버와 맵이 어긋나는 것을 막는다.
            if (player != null && player.TryGetComponent(out PlayerCharacterModel playerModel) && playerModel.IsDead)
            {
                return;
            }

            switch (teleportType)
            {
                case PortalTeleportType.CoordinateTeleport:
                    if (player != null)
                    {
                        Vector3 destPos = targetDestination != null ? targetDestination.position : targetCoordinate;
                        Quaternion destRot = targetDestination != null ? targetDestination.rotation : player.transform.rotation;

                        // Rigidbody가 있으면 물리 위치 동기화
                        if (player.TryGetComponent(out Rigidbody rb))
                        {
                            rb.linearVelocity = Vector3.zero;
                            rb.angularVelocity = Vector3.zero;
                            rb.position = destPos;
                            rb.rotation = destRot;
                        }
                        else
                        {
                            player.transform.position = destPos;
                            player.transform.rotation = destRot;
                        }

                        onTeleportCompleted?.Invoke();
                    }
                    break;

                case PortalTeleportType.MapSwap:
                    if (targetMapKey == AddressableAssetKey.None)
                    {
                        DebugLogManager.GenerateErrorMessage<MapPortalController>("목표 맵 키(targetMapKey)가 설정되어 있지 않습니다.");
                        return;
                    }

                    GameSceneManager sceneManager = FindAnyObjectByType<GameSceneManager>();
                    if (sceneManager == null)
                    {
                        DebugLogManager.GenerateErrorMessage<MapPortalController>("GameSceneManager를 찾을 수 없습니다.");
                        return;
                    }

                    sceneManager.SwapMap(targetMapKey, targetMapEntryPointName);
                    onTeleportCompleted?.Invoke();
                    break;
            }
        }

        private IEnumerator CooldownRoutine()
        {
            isCoolingDown = true;
            yield return new WaitForSeconds(cooldownTime);
            isCoolingDown = false;
        }

        /// <summary>
        /// 외부 스크립트에서 맵 스왑 목적지를 동적으로 설정할 수 있는 편의 메서드.
        /// </summary>
        public void SetTargetMap(AddressableAssetKey mapKey, string entryPointName = "RespawnPoint")
        {
            targetMapKey = mapKey;
            targetMapEntryPointName = entryPointName;
            teleportType = PortalTeleportType.MapSwap;
        }

        /// <summary>
        /// 외부 스크립트에서 좌표 이동 목적지를 동적으로 설정할 수 있는 편의 메서드.
        /// </summary>
        public void SetTargetDestination(Transform destination)
        {
            targetDestination = destination;
            teleportType = PortalTeleportType.CoordinateTeleport;
        }
        #endregion
    }
}
