using System;
using System.Collections.Generic;
using Incheol.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Incheol.View.UI
{
    /// <summary>대화창의 선택 버튼 하나. 누르면 대화창을 닫고 Selected를 부른다.</summary>
    public readonly struct DialogueChoice
    {
        public readonly string Label;
        public readonly Action Selected;
        /// <summary>마지막 대사에서만 보여준다(대사를 읽고 고르는 수락/거절).</summary>
        public readonly bool LastLineOnly;

        public DialogueChoice(string label, Action selected, bool lastLineOnly = false)
        {
            Label = label;
            Selected = selected;
            LastLineOnly = lastLineOnly;
        }
    }

    /// <summary>
    /// NPC 대화창. F/Space/마우스 왼쪽 클릭으로 다음 대사, 마지막 대사에서 한 번 더 누르거나 Esc를 누르면 닫힌다.
    /// 열려 있는 동안 InputBlocker로 이동/공격/단축키를 잠근다. 상인은 구입/판매 버튼도 함께 보여준다.
    /// </summary>
    public class UI_NpcDialogueView : MonoBehaviour
    {
        [Tooltip("켜고 끌 시각 요소의 루트. 이 컴포넌트가 붙은 오브젝트와 달라야 한다.")]
        [SerializeField] private GameObject root;
        [SerializeField] private TextMeshProUGUI nameText;
        [SerializeField] private TextMeshProUGUI lineText;
        [SerializeField] private TextMeshProUGUI hintText;
        [SerializeField] private Button buyButton;
        [SerializeField] private Button sellButton;

        [Tooltip("퀘스트 항목/수락/거절처럼 개수가 바뀌는 버튼을 담는 곳")]
        [SerializeField] private RectTransform choiceContainer;
        [Tooltip("choiceContainer 안에 두는 꺼진 버튼. 필요한 만큼 복제해 쓴다.")]
        [SerializeField] private Button choiceTemplate;

        private readonly List<Button> choiceButtons = new();
        private IReadOnlyList<DialogueChoice> choices = Array.Empty<DialogueChoice>();

        private IReadOnlyList<string> lines;
        private Action closed;
        private Action buy;
        private Action sell;
        private Action chosen;
        private object owner;
        private int lineIndex;
        private int openedFrame;
        private bool closeRequested;

        public bool IsOpen => owner != null;

        private void Awake()
        {
            // 버튼 연결이 실패해도 창이 켜진 채 남지 않도록 먼저 숨긴다.
            root.SetActive(false);

            if (buyButton == null || sellButton == null)
            {
                Debug.LogError("[UI_NpcDialogueView] 프리팹에 구입/판매 버튼이 연결돼 있지 않습니다.", this);
                return;
            }

            buyButton.onClick.AddListener(() => Choose(buy));
            sellButton.onClick.AddListener(() => Choose(sell));
        }

        private void OnDisable()
        {
            Finish(notify: false);
        }

        // 버튼은 한 번 만들면 다시 쓴다.
        private void BuildChoices()
        {
            if (choiceTemplate == null || choiceContainer == null)
            {
                if (choices.Count > 0)
                {
                    Debug.LogError("[UI_NpcDialogueView] 프리팹에 선택 버튼 템플릿이 연결돼 있지 않습니다.", this);
                }

                return;
            }

            while (choiceButtons.Count < choices.Count)
            {
                int index = choiceButtons.Count;
                Button button = Instantiate(choiceTemplate, choiceContainer);
                button.onClick.AddListener(() => Choose(choices[index].Selected));
                choiceButtons.Add(button);
            }

            for (int i = 0; i < choices.Count; i++)
            {
                choiceButtons[i].GetComponentInChildren<TextMeshProUGUI>(true).text = choices[i].Label;
            }
        }

        private void RefreshChoiceVisibility()
        {
            bool lastLine = lineIndex + 1 >= lines.Count;
            for (int i = 0; i < choiceButtons.Count; i++)
            {
                SetVisible(choiceButtons[i], i < choices.Count && (lastLine || !choices[i].LastLineOnly));
            }
        }

        private bool IsPointerOverAnyButton()
        {
            if (IsPointerOver(buyButton) || IsPointerOver(sellButton))
            {
                return true;
            }

            foreach (Button button in choiceButtons)
            {
                if (IsPointerOver(button))
                {
                    return true;
                }
            }

            return false;
        }

        /// <param name="onClosed">대사를 끝까지 넘기거나 Esc로 닫으면 부른다. 구입/판매 버튼으로 닫으면 부르지 않는다.</param>
        /// <param name="onBuy">null이 아니면 구입 버튼을 보여준다.</param>
        /// <param name="onSell">null이 아니면 판매 버튼을 보여준다.</param>
        public void Open(object newOwner, string speakerName, IReadOnlyList<string> dialogueLines, Action onClosed,
            Action onBuy = null, Action onSell = null, IReadOnlyList<DialogueChoice> extraChoices = null)
        {
            if (IsOpen || newOwner == null || dialogueLines == null || dialogueLines.Count == 0)
            {
                return;
            }

            owner = newOwner;
            lines = dialogueLines;
            closed = onClosed;
            buy = onBuy;
            sell = onSell;
            chosen = null;
            SetVisible(buyButton, onBuy != null);
            SetVisible(sellButton, onSell != null);
            choices = extraChoices ?? Array.Empty<DialogueChoice>();
            BuildChoices();
            lineIndex = 0;
            openedFrame = Time.frameCount;
            closeRequested = false;

            nameText.text = speakerName;
            root.SetActive(true);
            ShowLine();
            InputBlocker.SetBlocked(this, true);
        }

        /// <summary>oldOwner가 연 대화창이면 바로 닫는다(대화 상대가 사라질 때).</summary>
        public void Close(object oldOwner)
        {
            if (owner == oldOwner)
            {
                Finish(notify: false);
            }
        }

        private void Update()
        {
            // 연 프레임의 F 입력은 대사를 넘기지 않는다.
            if (!IsOpen || closeRequested || Time.frameCount == openedFrame || IsTypingText())
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                closeRequested = true;
            }
            else if (Input.GetKeyDown(KeyCode.F) || Input.GetKeyDown(KeyCode.Space)
                || (Input.GetMouseButtonDown(0) && !IsPointerOverAnyButton()))
            {
                if (lineIndex + 1 < lines.Count)
                {
                    lineIndex++;
                    ShowLine();
                }
                else
                {
                    closeRequested = true;
                }
            }
        }

        // 같은 프레임의 키가 상호작용(다시 열기)이나 대쉬로 이어지지 않도록, 모든 Update가 끝난 뒤에 입력 잠금을 푼다.
        private void LateUpdate()
        {
            if (closeRequested)
            {
                Finish(notify: true);
            }
        }

        private void Choose(Action action)
        {
            if (IsOpen && action != null)
            {
                chosen = action;
                closeRequested = true;
            }
        }

        // 버튼을 누르는 클릭이 대사 넘기기로 처리되지 않게 한다. 대화창은 Screen Space - Overlay라 카메라가 필요 없다.
        private static bool IsPointerOver(Button button)
        {
            return button != null && button.gameObject.activeInHierarchy
                && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)button.transform, Input.mousePosition);
        }

        private static void SetVisible(Button button, bool visible)
        {
            if (button != null)
            {
                button.gameObject.SetActive(visible);
            }
        }

        private void ShowLine()
        {
            lineText.text = lines[lineIndex];
            RefreshChoiceVisibility();
            hintText.text = lineIndex + 1 < lines.Count ? "[F] 다음   [Esc] 닫기" : "[F] 닫기";
        }

        private void Finish(bool notify)
        {
            if (!IsOpen)
            {
                return;
            }

            Action callback = chosen ?? closed;
            buy = null;
            sell = null;
            chosen = null;
            owner = null;
            choices = Array.Empty<DialogueChoice>();
            lines = null;
            closed = null;
            closeRequested = false;

            if (root != null)
            {
                root.SetActive(false);
            }

            InputBlocker.SetBlocked(this, false);

            if (notify)
            {
                callback?.Invoke();
            }
        }

        // 대화 중에 채팅창을 눌러 글자를 치는 동안에는 대사를 넘기지 않는다.
        private static bool IsTypingText()
        {
            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            return selected != null && selected.TryGetComponent(out TMP_InputField input) && input.isFocused;
        }
    }
}
