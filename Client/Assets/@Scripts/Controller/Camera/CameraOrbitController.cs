using Incheol.Utils;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Incheol.Controller
{
    /// <summary>
    /// 플레이어 추적 카메라의 시점을 관리한다. 카메라는 월드 기준 오프셋(CinemachineFollow)으로 캐릭터를 따라가고
    /// CinemachineRotationComposer가 캐릭터를 바라보므로, 오프셋의 방향/거리만으로 시점이 정해진다.
    ///
    /// [쿼터뷰] useQuarterView가 켜져 있으면 메이플스토리2 같은 고정 쿼터뷰를 쓴다 - 수평 45도 대각선 방향에서,
    /// 위에서 내려다보는 각도(pitch)로, 멀리 떨어져 좁은 화각(FOV)으로 보는 방식이라 원근 왜곡이 적은 아이소메트릭에 가까운 화면이 된다.
    /// 이때 맵별 MapCameraProfile의 followOffset은 무시하고 아래 쿼터뷰 값으로 오프셋을 계산한다.
    ///
    /// [휠 줌] 마우스 휠로 카메라 거리를 배율(minZoomScale~maxZoomScale)만큼 당기거나 민다. 각도는 유지된다.
    ///
    /// [마우스 회전 - 현재 주석 처리] 이전에는 마우스 우클릭 드래그로 카메라를 캐릭터 둘레로 수평 회전시켰다.
    /// 쿼터뷰 테스트를 위해 코드는 지우지 않고 주석으로 남겨 두었다(아래 "MOUSE ROTATION (disabled)" 표시 부분).
    /// 캐릭터 이동 입력은 PlayerMoveController가 실제 카메라 방향(Camera.main)을 읽어 해석하므로 시점에 맞춰 자동으로 따라간다.
    /// </summary>
    [RequireComponent(typeof(CinemachineFollow))]
    public class CameraOrbitController : MonoBehaviour
    {
        #region Variable
        [Header("Quarter View (메이플스토리2 스타일 고정 시점)")]
        [Tooltip("켜면 아래 값으로 계산한 고정 쿼터뷰를 쓴다. 끄면 씬/맵 프로필의 followOffset을 그대로 쓴다.")]
        [SerializeField] private bool useQuarterView = true;

        [Tooltip("수평 방향(도). 45면 카메라가 캐릭터의 남서쪽(-X,-Z)에서 북동쪽을 바라보는 대각선 시점.")]
        [SerializeField] private float quarterYaw = 45f;

        [Tooltip("위에서 내려다보는 각도(도). 0 = 수평, 90 = 바로 위(탑뷰). 쿼터뷰는 보통 40~55.")]
        [SerializeField, Range(10f, 89f)] private float quarterPitch = 50f;

        [Tooltip("캐릭터(바라보는 지점)에서 카메라까지의 거리(m). 화각이 좁을수록 멀리 둬야 같은 범위가 보인다.")]
        [SerializeField, Min(1f)] private float quarterDistance = 22f;

        [Tooltip("카메라 화각(도). 작을수록 원근 왜곡이 줄어 아이소메트릭에 가까워진다.")]
        [SerializeField, Range(10f, 60f)] private float quarterFieldOfView = 30f;

        [Tooltip("쿼터뷰에서 벽 등에 가릴 때 카메라를 당길지(CinemachineDeoccluder). 거리가 멀어 당기면 갑작스러운 줌이 되므로 기본은 끈다.")]
        [SerializeField] private bool quarterAvoidObstacles = false;

        [Header("Wheel Zoom")]
        [Tooltip("끄면 마우스 휠로 확대/축소하지 않는다.")]
        [SerializeField] private bool enableWheelZoom = true;

        [Tooltip("휠 한 칸당 거리 배율 변화량. 0.1이면 한 칸에 기본 거리의 10%씩 가까워지거나 멀어진다.")]
        [SerializeField, Min(0.01f)] private float zoomStep = 0.1f;

        [Tooltip("최대 확대(가장 가까울 때) 거리 배율. 0.5면 기본 거리의 절반까지 다가간다.")]
        [SerializeField, Range(0.1f, 1f)] private float minZoomScale = 0.5f;

        [Tooltip("최대 축소(가장 멀 때) 거리 배율. 1.5면 기본 거리의 1.5배까지 멀어진다.")]
        [SerializeField, Range(1f, 3f)] private float maxZoomScale = 1.5f;

        [Tooltip("줌이 목표 배율까지 따라가는 시간(초). 0이면 즉시 바뀐다.")]
        [SerializeField, Min(0f)] private float zoomSmoothTime = 0.12f;

        // ===== MOUSE ROTATION (disabled) - 쿼터뷰 테스트 후 방향 결정 시 복구 =====
        // [Header("Input")]
        // [Tooltip("끄면 마우스 드래그로 카메라가 돌지 않는다(탑다운 고정 시점). 피격 흔들림은 이 값과 상관없이 동작한다. 맵 프리팹의 MapCameraProfile이 맵마다 덮어쓴다.")]
        // [SerializeField] private bool enableRotation = true;
        //
        // [Tooltip("드래그로 카메라를 돌리는 마우스 버튼(0 = 좌클릭, 1 = 우클릭, 2 = 휠 클릭).")]
        // [SerializeField, Range(0, 2)] private int dragMouseButton = 1;
        //
        // [Tooltip("마우스를 좌우로 움직일 때 카메라가 도는 속도. Input Manager의 Mouse X 값 1당 도는 각도(도)다.")]
        // [SerializeField, Min(0f)] private float rotateSensitivity = 4f;
        //
        // [Tooltip("켜면 마우스를 오른쪽으로 움직일 때 카메라가 반대 방향으로 돈다.")]
        // [SerializeField] private bool invertHorizontal;
        //
        // [Tooltip("드래그하는 동안 커서를 화면 중앙에 고정하고 숨긴다(창 밖으로 커서가 나가 드래그가 끊기는 것을 막는다).")]
        // [SerializeField] private bool lockCursorWhileDragging = true;
        //
        // private bool isDragging;
        // ===== END MOUSE ROTATION (disabled) =====

        private CinemachineFollow follow;
        private CinemachineDeoccluder deoccluder;
        private CinemachineCamera cinemachineCamera;

        // 씬에 설정된 기본 오프셋. 쿼터뷰가 꺼져 있을 때 이 값을 yawOffset만큼 돌려 쓴다.
        private Vector3 baseOffset;
        private float yawOffset;

        // 휠 줌 상태. 오프셋 길이에 곱하는 배율이라 쿼터뷰/기존 오프셋 어느 쪽에도 똑같이 적용된다. 맵이 바뀌어도 유지한다.
        private float targetZoomScale = 1f;
        private float currentZoomScale = 1f;
        private float zoomVelocity;

        // 흔들림 상태. 오프셋을 쓰는 곳이 이 컴포넌트 하나뿐이라 시점과 흔들림을 여기서 합쳐 적용한다(따로 두면 서로 덮어쓴다).
        private bool isShaking;
        private float shakeStartTime;
        private float shakeDuration;
        private float shakeAmplitude;
        private Vector3 shakeOffset;

        // 맵(MapCameraProfile)이 지정한 쿼터뷰 각도. 0이면 quarterPitch를 쓴다. 지정한 쪽만 해제할 수 있게 주인을 기억한다.
        private float pitchOverride;
        private Object pitchOwner;

        /// <summary>카메라가 따라가는 대상(로컬 플레이어). 없으면 null.</summary>
        public Transform FollowTarget => cinemachineCamera != null ? cinemachineCamera.Follow : null;

        /// <summary>씬에 이 컴포넌트가 활성화돼 있는 동안만 값이 있다. 호출부는 ?.로 부른다.</summary>
        public static CameraOrbitController Instance { get; private set; }
        #endregion

        #region LifeCycle
        private void Awake()
        {
            follow = GetComponent<CinemachineFollow>();
            deoccluder = GetComponent<CinemachineDeoccluder>();
            cinemachineCamera = GetComponent<CinemachineCamera>();
            baseOffset = follow.FollowOffset;

            // 맵은 생성 직후 Map 레이어로 옮겨지므로(MapLayer) 가림 처리 대상에도 넣는다.
            if (deoccluder != null)
            {
                deoccluder.CollideAgainst |= MapLayer.Mask;
            }

            ApplyQuarterViewLens();
            ApplyOffset();
        }

        private void OnEnable()
        {
            Instance = this;
        }

        private void Update()
        {
            UpdateShake();
            UpdateZoom();

            // ===== MOUSE ROTATION (disabled) =====
            // // 채팅 입력 중에는 마우스 입력으로 카메라가 돌지 않게 한다(다른 게임플레이 입력과 같은 InputBlocker).
            // if (!enableRotation || InputBlocker.IsBlocked)
            // {
            //     StopDragging();
            //     return;
            // }
            //
            // if (!isDragging && Input.GetMouseButtonDown(dragMouseButton) && !IsPointerOverUI())
            // {
            //     StartDragging();
            // }
            //
            // if (!isDragging)
            // {
            //     return;
            // }
            //
            // if (!Input.GetMouseButton(dragMouseButton))
            // {
            //     StopDragging();
            //     return;
            // }
            //
            // float mouseX = Input.GetAxis("Mouse X");
            // if (mouseX != 0f)
            // {
            //     yawOffset += (invertHorizontal ? -mouseX : mouseX) * rotateSensitivity;
            //     ApplyOffset();
            // }
            // ===== END MOUSE ROTATION (disabled) =====
        }

        // ===== MOUSE ROTATION (disabled) =====
        // // 드래그 도중 창 포커스를 잃거나 오브젝트가 꺼져도 커서가 잠긴 채 남지 않게 한다.
        // private void OnApplicationFocus(bool hasFocus)
        // {
        //     if (!hasFocus)
        //     {
        //         StopDragging();
        //     }
        // }
        // ===== END MOUSE ROTATION (disabled) =====

        private void OnDisable()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            isShaking = false;
            // StopDragging(); // MOUSE ROTATION (disabled)
        }

#if UNITY_EDITOR
        // 플레이 중 인스펙터에서 쿼터뷰 값을 바꾸면 바로 반영해 각도/거리를 맞춰 보기 쉽게 한다.
        private void OnValidate()
        {
            if (!Application.isPlaying || follow == null)
            {
                return;
            }

            ApplyQuarterViewLens();
            ApplyOffset();
        }
#endif
        #endregion

        #region Method
        /// <summary>
        /// 맵이 바뀔 때(MapCameraProfile) 호출된다. 기준 오프셋을 새 값으로 바꾸고 회전을 초기화한다.
        /// 쿼터뷰가 켜져 있으면 offset은 저장만 하고 쿼터뷰 값으로 시점을 계산한다.
        /// 오프셋이 바뀌면 CinemachineFollow의 PositionDamping에 따라 카메라가 새 시점으로 부드럽게 이동한다.
        /// </summary>
        public void ApplyProfile(Vector3 offset, bool allowRotation, bool avoidObstacles = true)
        {
            baseOffset = offset;
            yawOffset = 0f;

            // ===== MOUSE ROTATION (disabled) =====
            // enableRotation = allowRotation;
            //
            // if (!enableRotation)
            // {
            //     StopDragging();
            // }
            // ===== END MOUSE ROTATION (disabled) =====

            if (deoccluder != null)
            {
                deoccluder.enabled = useQuarterView ? quarterAvoidObstacles : avoidObstacles;
            }

            ApplyQuarterViewLens();
            ApplyOffset();
        }

        /// <summary>맵별 쿼터뷰 각도를 지정한다. 0이면 기본 각도로 되돌린다.</summary>
        public void SetPitchOverride(Object owner, float pitch)
        {
            pitchOwner = owner;
            pitchOverride = pitch;
            ApplyOffset();
        }

        /// <summary>
        /// owner가 지정한 각도가 아직 적용 중이면 해제한다. 맵 교체 때는 새 맵이 먼저 지정한 뒤 이전 맵이 파괴되므로
        /// 새 맵의 값을 지우지 않는다.
        /// </summary>
        public void ClearPitchOverride(Object owner)
        {
            if (pitchOwner == owner)
            {
                SetPitchOverride(null, 0f);
            }
        }

        /// <summary>회전을 기본 시점으로 되돌린다.</summary>
        public void ResetRotation()
        {
            yawOffset = 0f;
            ApplyOffset();
        }

        /// <summary>
        /// 카메라를 짧게 흔든다(피격 연출 등). amplitude는 흔들림 크기(m), duration은 지속 시간(초)이며 끝으로 갈수록 잦아든다.
        /// 이미 흔들리는 중이면 더 큰 쪽으로 이어받는다 - 연속 피격에 흔들림이 계속 이어진다.
        /// </summary>
        public void Shake(float amplitude, float duration)
        {
            if (amplitude <= 0f || duration <= 0f)
            {
                return;
            }

            shakeAmplitude = isShaking ? Mathf.Max(amplitude, shakeAmplitude * RemainingShakeRatio()) : amplitude;
            shakeDuration = duration;
            shakeStartTime = Time.time;
            isShaking = true;
        }

        // ShakeAt: 추적 대상(내 캐릭터)이 이 거리 안이면 그대로 흔들고, 바깥 거리까지 선형으로 약해진다.
        private const float FullShakeDistance = 6f;
        private const float NoShakeDistance = 18f;

        /// <summary>월드의 한 지점에서 일어난 충격으로 흔든다(보스 타격 등). 내 캐릭터에서 멀수록 약해진다.</summary>
        public void ShakeAt(Vector3 source, float amplitude, float duration)
        {
            float falloff = 1f;
            if (follow != null && follow.FollowTarget != null)
            {
                float distance = Vector3.Distance(source, follow.FollowTarget.position);
                falloff = Mathf.InverseLerp(NoShakeDistance, FullShakeDistance, distance);
            }

            Shake(amplitude * falloff, duration);
        }

        private float RemainingShakeRatio()
        {
            return shakeDuration > 0f ? Mathf.Clamp01(1f - (Time.time - shakeStartTime) / shakeDuration) : 0f;
        }

        private void UpdateShake()
        {
            if (!isShaking)
            {
                return;
            }

            float elapsed = Time.time - shakeStartTime;
            if (elapsed >= shakeDuration)
            {
                isShaking = false;
                shakeOffset = Vector3.zero;
                ApplyOffset();
                return;
            }

            shakeOffset = Random.insideUnitSphere * (shakeAmplitude * (1f - elapsed / shakeDuration));
            ApplyOffset();
        }

        private void ApplyOffset()
        {
            Vector3 viewOffset = useQuarterView
                ? GetQuarterViewOffset()
                : Quaternion.Euler(0f, yawOffset, 0f) * baseOffset;

            follow.FollowOffset = viewOffset * currentZoomScale + (isShaking ? shakeOffset : Vector3.zero);
        }

        /// <summary>줌을 기본 거리(배율 1)로 되돌린다.</summary>
        public void ResetZoom()
        {
            targetZoomScale = 1f;
        }

        // 휠을 위로 굴리면 확대(가까이), 아래로 굴리면 축소(멀리). 채팅 입력 중이거나 UI(인벤토리 스크롤 등) 위에서는 무시한다.
        private void UpdateZoom()
        {
            if (enableWheelZoom && !InputBlocker.IsBlocked && !IsPointerOverUIForZoom())
            {
                float scroll = Input.mouseScrollDelta.y;
                if (scroll != 0f)
                {
                    targetZoomScale = Mathf.Clamp(targetZoomScale - scroll * zoomStep, minZoomScale, maxZoomScale);
                }
            }

            if (Mathf.Approximately(currentZoomScale, targetZoomScale))
            {
                return;
            }

            currentZoomScale = zoomSmoothTime > 0f
                ? Mathf.SmoothDamp(currentZoomScale, targetZoomScale, ref zoomVelocity, zoomSmoothTime)
                : targetZoomScale;

            if (Mathf.Abs(currentZoomScale - targetZoomScale) < 0.0005f)
            {
                currentZoomScale = targetZoomScale;
                zoomVelocity = 0f;
            }

            ApplyOffset();
        }

        private static bool IsPointerOverUIForZoom()
        {
            return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        }

        // pitch만큼 위로, yaw만큼 수평으로 돌린 "뒤쪽" 방향으로 distance만큼 떨어진 오프셋.
        // yaw 45 / pitch 50이면 (-x, +y, -z) 방향 - 남서쪽 위에서 북동쪽을 내려다보는 쿼터뷰.
        private Vector3 GetQuarterViewOffset()
        {
            return Quaternion.Euler(pitchOverride > 0f ? pitchOverride : quarterPitch, quarterYaw + yawOffset, 0f) * Vector3.back * quarterDistance;
        }

        private void ApplyQuarterViewLens()
        {
            if (!useQuarterView || cinemachineCamera == null)
            {
                return;
            }

            LensSettings lens = cinemachineCamera.Lens;
            lens.FieldOfView = quarterFieldOfView;
            cinemachineCamera.Lens = lens;
        }

        // ===== MOUSE ROTATION (disabled) =====
        // private void StartDragging()
        // {
        //     isDragging = true;
        //
        //     if (lockCursorWhileDragging)
        //     {
        //         Cursor.lockState = CursorLockMode.Locked;
        //     }
        // }
        //
        // private void StopDragging()
        // {
        //     if (!isDragging)
        //     {
        //         return;
        //     }
        //
        //     isDragging = false;
        //
        //     if (lockCursorWhileDragging)
        //     {
        //         Cursor.lockState = CursorLockMode.None;
        //     }
        // }
        //
        // // 인벤토리 같은 UI 위에서 시작한 우클릭은 카메라를 돌리지 않는다.
        // private static bool IsPointerOverUI()
        // {
        //     return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        // }
        // ===== END MOUSE ROTATION (disabled) =====
        #endregion
    }
}
