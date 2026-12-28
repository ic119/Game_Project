using System;
using Incheol.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Incheol.View.UI
{
    /// <summary>
    /// 유저 캐릭터가 사망했을 때 부활 방식(마을/제자리)을 고르는 팝업 담당
    /// </summary>
    public class UI_PlayerRespawnPopupView : MonoBehaviour
    {
        #region Variable
        [Header("UI 변수")]
        [SerializeField] private GameObject container;
        [SerializeField] private GameObject buttonRoots;
        [SerializeField] private TextMeshProUGUI contentsText;
        [SerializeField] private Button townReviveButton;
        [SerializeField] private Button inPlaceReviveButton;

        /// <summary>
        /// 부활 방식을 골랐을 때 발생 (매개변수 - 제자리 부활 여부(true면 제자리, false면 마을))
        /// </summary>
        public event Action<bool> ReviveSelected;

        /// <summary>
        /// 던전 공략 실패 팝업(ShowDungeonFailed)에서 확인을 눌렀을 때 발생
        /// </summary>
        public event Action DungeonFailureConfirmed;

        // 던전 공략 실패 팝업으로 떠 있으면 true. 마을 부활 버튼이 "확인" 버튼 역할을 한다.
        private bool isDungeonFailure;

        // 확인 버튼으로 바꾸기 전 마을 부활 버튼의 문구
        private TextMeshProUGUI townButtonLabel;
        private string townButtonText;
        private Vector2 townButtonPosition;

        // 카운트다운 중일 경우 true
        private bool isCountingDown;

        // 카운트다운 중인 부활 방식 true면 제자리, false면 마을.
        private bool countdownInPlace;

        // 부활까지 남은 시간(초).
        private float remainingSeconds;

        // 마지막으로 표시한 초. 초가 바뀔 때만 텍스트 갱신
        private int displayedSeconds = -1;
        #endregion

        #region LifeCycle
        private void Awake()
        {
            if (townReviveButton != null)
            {
                townButtonPosition = ((RectTransform)townReviveButton.transform).anchoredPosition;
                townButtonLabel = townReviveButton.GetComponentInChildren<TextMeshProUGUI>(true);
                townButtonText = townButtonLabel != null ? townButtonLabel.text : null;
            }

            Hide();

            if (townReviveButton != null)
            {
                townReviveButton.onClick.AddListener(HandleTownReviveClicked);
            }

            if (inPlaceReviveButton != null)
            {
                inPlaceReviveButton.onClick.AddListener(HandleInPlaceReviveClicked);
            }
        }

        private void OnDestroy()
        {
            if (townReviveButton != null)
            {
                townReviveButton.onClick.RemoveListener(HandleTownReviveClicked);
            }

            if (inPlaceReviveButton != null)
            {
                inPlaceReviveButton.onClick.RemoveListener(HandleInPlaceReviveClicked);
            }
        }

        private void Update()
        {
            if (!isCountingDown)
            {
                return;
            }

            // 일시정지/시간 배율과 무관하게 실제 시간으로 줄인다(서버의 부활 타이머도 실제 시간이다).
            remainingSeconds = Mathf.Max(0f, remainingSeconds - Time.unscaledDeltaTime);
            RefreshText();
        }
        #endregion

        #region Method
        /// <summary>
        /// 컨테이너와 버튼을 켜고 "부활방식을 골라주세요"를 보여 준다. 카운트다운은 버튼을 눌렀을 때 시작한다.
        /// </summary>
        public void Show()
        {
            SetDungeonFailureMode(false);
            isCountingDown = false;
            remainingSeconds = 0f;
            displayedSeconds = -1;

            if (container != null)
            {
                container.SetActive(true);
            }

            if (buttonRoots != null)
            {
                buttonRoots.SetActive(true);
            }

            SetButtonsInteractable(true);

            if (contentsText != null)
            {
                contentsText.text = "부활방식을 골라주세요";
            }
        }

        /// <summary>
        /// 던전 공략 실패를 알리고 확인 버튼 하나만 보여 준다. 부활은 확인 뒤 마을로 이동하면서 일어난다.
        /// 이동이 실패하면 다시 누를 수 있도록 버튼은 잠그지 않는다(중복 이동은 GameSceneManager가 막는다).
        /// </summary>
        public void ShowDungeonFailed()
        {
            Show();
            SetDungeonFailureMode(true);

            if (contentsText != null)
            {
                contentsText.text = "던전 공략에 실패했습니다";
            }
        }

        private void SetDungeonFailureMode(bool _enabled)
        {
            isDungeonFailure = _enabled;

            if (inPlaceReviveButton != null)
            {
                inPlaceReviveButton.gameObject.SetActive(!_enabled);
            }

            if (townReviveButton != null)
            {
                // 버튼이 하나뿐이면 가운데에 둔다.
                ((RectTransform)townReviveButton.transform).anchoredPosition =
                    _enabled ? new Vector2(0f, townButtonPosition.y) : townButtonPosition;
            }

            if (townButtonLabel != null)
            {
                townButtonLabel.text = _enabled ? "확인" : townButtonText;
            }
        }

        // 부활 방식을 고른 뒤 _seconds초 카운트다운을 시작한다. 서버도 같은 시간 뒤 선택한 방식으로 부활시킨다.
        // 선택은 한 번만 할 수 있어 버튼 영역(buttonRoots)을 통째로 숨긴다. 다음 사망 때 Show가 다시 켠다.
        private void StartCountdown(bool _inPlace, float _seconds)
        {
            countdownInPlace = _inPlace;
            remainingSeconds = Mathf.Max(0f, _seconds);
            displayedSeconds = -1;
            isCountingDown = true;

            if (buttonRoots != null)
            {
                buttonRoots.SetActive(false);
            }

            SetButtonsInteractable(false);
            RefreshText();
        }

        private void SetButtonsInteractable(bool _interactable)
        {
            if (townReviveButton != null)
            {
                townReviveButton.interactable = _interactable;
            }

            if (inPlaceReviveButton != null)
            {
                inPlaceReviveButton.interactable = _interactable;
            }
        }

        /// <summary>
        /// 카운트다운을 멈추고 컨테이너를 끈 뒤 텍스트를 비운다.
        /// </summary>
        public void Hide()
        {
            isCountingDown = false;
            remainingSeconds = 0f;
            displayedSeconds = -1;

            if (container != null)
            {
                container.SetActive(false);
            }

            if (buttonRoots != null)
            {
                buttonRoots.SetActive(false);
            }

            if (contentsText != null)
            {
                contentsText.text = string.Empty;
            }
        }

        // 버튼을 눌러도 팝업 비활성화 미실행 - 서버가 부활을 승인해 Game_PlayerRevived가 오면 GameSceneManager가 Hide처리
        private void HandleTownReviveClicked()
        {
            if (isCountingDown)
            { 
                return;
            }

            if (isDungeonFailure)
            {
                DungeonFailureConfirmed?.Invoke();
                return;
            }

            ReviveSelected?.Invoke(false);
            StartCountdown(false, CombatTimings.TownReviveDelaySeconds);
        }

        private void HandleInPlaceReviveClicked()
        {
            if (isCountingDown)
            {
                return;
            }

            ReviveSelected?.Invoke(true);
            StartCountdown(true, CombatTimings.InPlaceReviveDelaySeconds);
        }

        // 남은 시간을 올림한 초로 표시(4.2초 남음 -> "5초 후 마을로 돌아갑니다" / "5초 후 제자리에서 부활합니다").
        // 0이 되면 서버의 부활 알림을 기다리는 동안 "곧 부활합니다"를 보여준다.
        private void RefreshText()
        {
            int seconds = Mathf.CeilToInt(remainingSeconds);
            if (seconds == displayedSeconds || contentsText == null)
            {
                return;
            }

            displayedSeconds = seconds;
            if (seconds <= 0)
            {
                contentsText.text = "곧 부활합니다";
                return;
            }

            contentsText.text = countdownInPlace ? $"{seconds}초 후 제자리에서 부활합니다" : $"{seconds}초 후 마을로 돌아갑니다";
        }
        #endregion
    }
}
