using UnityEngine;
using UnityEngine.UI;

namespace Incheol.View.UI
{
    /// <summary>
    /// 체력 Slider에 붙여 데미지를 받아 값이 줄어드는 순간 타격감 연출(잔상 바 + 플래시 + 흔들림)을 재생한다.
    /// 슬라이더 값의 감소를 LateUpdate에서 감지하므로, 폴링(플레이어 HUD)과 이벤트(몬스터 타겟 HUD) 어느 쪽이 값을 넣어도 동작하고
    /// 기존 View 코드를 거의 건드리지 않는다. 회복(값 증가)은 연출 없이 잔상 바가 즉시 따라간다.
    /// 타겟이 바뀌는 등 값이 "점프"하는 경우에는 SkipNextChange()를 호출해 연출을 건너뛴다.
    /// Slider.direction이 LeftToRight일 때만 잔상 바를 지원한다.
    /// </summary>
    [RequireComponent(typeof(Slider))]
    public class UI_HpBarHitEffect : MonoBehaviour
    {
        [Header("잔상(Ghost) 바")]
        [SerializeField] private Color ghostColor = new Color(1f, 0.92f, 0.55f, 0.95f);
        [Tooltip("피격 후 잔상 바가 줄어들기 시작하기까지 유지하는 시간(초).")]
        [SerializeField, Min(0f)] private float ghostHoldDuration = 0.3f;
        [Tooltip("잔상 바가 줄어드는 속도(전체 길이 대비 초당 비율).")]
        [SerializeField, Min(0.01f)] private float ghostDrainSpeed = 1f;

        [Header("피격 플래시")]
        [SerializeField] private Color flashColor = Color.white;
        [SerializeField, Min(0f)] private float flashDuration = 0.12f;

        [Header("흔들림")]
        [SerializeField, Min(0f)] private float shakeDuration = 0.2f;
        [Tooltip("작은 데미지일 때의 흔들림 세기(캔버스 단위).")]
        [SerializeField, Min(0f)] private float shakeMinAmplitude = 2f;
        [Tooltip("큰 데미지일 때의 흔들림 세기(캔버스 단위).")]
        [SerializeField, Min(0f)] private float shakeMaxAmplitude = 8f;
        [Tooltip("흔들림이 최대 세기가 되는 한 번의 체력 감소 비율(전체 대비). 이 이상 깎이면 최대 세기로 흔들린다.")]
        [SerializeField, Range(0.01f, 1f)] private float maxShakeDropRatio = 0.2f;

        private const float DropEpsilon = 0.0005f;

        private Slider slider;
        private UnityEngine.UI.Image fillImage;
        private RectTransform ghostRect;
        private RectTransform shakeTarget;
        private Color baseFillColor;

        private float previousRatio;
        private float previousMax;
        private float ghostRatio;
        private float holdTimer;
        private float flashTimer;
        private float shakeTimer;
        private float shakeAmplitude;
        private Vector2 appliedShakeOffset;
        private bool needsSnap = true;

        private void Awake()
        {
            slider = GetComponent<Slider>();
            shakeTarget = (RectTransform)transform;

            if (slider.fillRect != null)
            {
                fillImage = slider.fillRect.GetComponent<UnityEngine.UI.Image>();
            }

            if (fillImage != null)
            {
                baseFillColor = fillImage.color;
                BuildGhost();
            }
        }

        private void OnEnable()
        {
            needsSnap = true;
        }

        private void OnDisable()
        {
            ClearTransient();
            needsSnap = true;
        }

        private void LateUpdate()
        {
            float ratio = slider.maxValue > slider.minValue ? slider.normalizedValue : 0f;

            // 최대 체력이 바뀌면(레벨업 등) 비율이 달라져도 피격이 아니므로 연출 없이 맞춘다.
            if (needsSnap || !Mathf.Approximately(slider.maxValue, previousMax))
            {
                Snap(ratio);
            }
            else
            {
                float drop = previousRatio - ratio;
                if (drop > DropEpsilon)
                {
                    OnDamaged(drop);
                }

                previousRatio = ratio;
            }

            float dt = Time.unscaledDeltaTime;
            UpdateGhost(ratio, dt);
            UpdateFlash(dt);
            UpdateShake(dt);
        }

        /// <summary>
        /// 다음 값 변화를 피격으로 보지 않고 그대로 받아들인다(타겟 교체, 표시 초기화 등 값이 점프하는 경우).
        /// </summary>
        public void SkipNextChange()
        {
            needsSnap = true;
        }

        private void Snap(float ratio)
        {
            needsSnap = false;
            previousRatio = ratio;
            previousMax = slider.maxValue;
            ghostRatio = ratio;
            holdTimer = 0f;
            ClearTransient();
            ApplyGhost();
        }

        private void OnDamaged(float drop)
        {
            // 잔상이 아직 줄어드는 중에 연타를 맞아도 이어서 보이도록, 더 긴 쪽에서 시작한다.
            ghostRatio = Mathf.Max(ghostRatio, previousRatio);
            holdTimer = ghostHoldDuration;
            flashTimer = flashDuration;
            shakeTimer = shakeDuration;
            shakeAmplitude = Mathf.Lerp(shakeMinAmplitude, shakeMaxAmplitude, Mathf.Clamp01(drop / maxShakeDropRatio));
        }

        private void UpdateGhost(float ratio, float dt)
        {
            if (ghostRect == null)
            {
                return;
            }

            if (ratio >= ghostRatio)
            {
                ghostRatio = ratio;
            }
            else if (holdTimer > 0f)
            {
                holdTimer -= dt;
            }
            else
            {
                ghostRatio = Mathf.MoveTowards(ghostRatio, ratio, ghostDrainSpeed * dt);
            }

            ApplyGhost();
        }

        private void UpdateFlash(float dt)
        {
            if (fillImage == null || flashTimer <= 0f)
            {
                return;
            }

            flashTimer -= dt;
            float t = flashDuration > 0f ? Mathf.Clamp01(flashTimer / flashDuration) : 0f;
            fillImage.color = Color.Lerp(baseFillColor, flashColor, t);
        }

        private void UpdateShake(float dt)
        {
            if (shakeTimer <= 0f)
            {
                return;
            }

            shakeTimer -= dt;
            float falloff = shakeDuration > 0f ? Mathf.Clamp01(shakeTimer / shakeDuration) : 0f;
            Vector2 offset = new Vector2(Random.Range(-1f, 1f), Random.Range(-1f, 1f) * 0.5f) * (shakeAmplitude * falloff);
            ApplyShakeOffset(offset);
        }

        // 레이아웃이 위치를 다시 잡아도 어긋나지 않도록, 절대 좌표가 아니라 이전에 더한 오프셋과의 차이만 반영한다.
        private void ApplyShakeOffset(Vector2 offset)
        {
            shakeTarget.anchoredPosition += offset - appliedShakeOffset;
            appliedShakeOffset = offset;
        }

        private void ClearTransient()
        {
            flashTimer = 0f;
            shakeTimer = 0f;

            if (fillImage != null)
            {
                fillImage.color = baseFillColor;
            }

            if (shakeTarget != null)
            {
                ApplyShakeOffset(Vector2.zero);
            }
        }

        // Fill 바로 뒤(형제 중 가장 앞 = 가장 아래 렌더)에 같은 스프라이트의 잔상 Image를 만든다.
        private void BuildGhost()
        {
            if (slider.direction != Slider.Direction.LeftToRight)
            {
                return;
            }

            RectTransform fillArea = slider.fillRect.parent as RectTransform;
            if (fillArea == null)
            {
                return;
            }

            GameObject ghost = new GameObject("HitGhost", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            ghostRect = ghost.GetComponent<RectTransform>();
            ghostRect.SetParent(fillArea, false);
            ghostRect.SetAsFirstSibling();

            UnityEngine.UI.Image ghostImage = ghost.GetComponent<UnityEngine.UI.Image>();
            ghostImage.sprite = fillImage.sprite;
            ghostImage.type = fillImage.type;
            ghostImage.color = ghostColor;
            ghostImage.raycastTarget = false;
        }

        // Slider가 Fill의 anchorMax.x를 바꾸는 것과 똑같이, 잔상은 ghostRatio로 anchorMax.x를 바꾼다(오프셋은 Fill과 동일하게 복사).
        private void ApplyGhost()
        {
            if (ghostRect == null)
            {
                return;
            }

            RectTransform fill = slider.fillRect;
            ghostRect.anchorMin = Vector2.zero;
            ghostRect.anchorMax = new Vector2(ghostRatio, 1f);
            ghostRect.offsetMin = fill.offsetMin;
            ghostRect.offsetMax = fill.offsetMax;
        }
    }
}
