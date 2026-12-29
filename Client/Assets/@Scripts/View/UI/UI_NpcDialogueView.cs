using System;
using System.Collections.Generic;
using Incheol.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Incheol.View.UI
{
    /// <summary>
    /// NPC 대화창. F/Space/마우스 왼쪽 클릭으로 다음 대사, 마지막 대사에서 한 번 더 누르거나 Esc를 누르면 닫힌다.
    /// 열려 있는 동안 InputBlocker로 이동/공격/단축키를 잠근다.
    /// </summary>
    public class UI_NpcDialogueView : MonoBehaviour
    {
        [Tooltip("켜고 끌 시각 요소의 루트. 이 컴포넌트가 붙은 오브젝트와 달라야 한다.")]
        [SerializeField] private GameObject root;
        [SerializeField] private TextMeshProUGUI nameText;
        [SerializeField] private TextMeshProUGUI lineText;
        [SerializeField] private TextMeshProUGUI hintText;

        private IReadOnlyList<string> lines;
        private Action closed;
        private object owner;
        private int lineIndex;
        private int openedFrame;
        private bool closeRequested;

        public bool IsOpen => owner != null;

        private void Awake()
        {
            root.SetActive(false);
        }

        private void OnDisable()
        {
            Finish(notify: false);
        }

        public void Open(object newOwner, string speakerName, IReadOnlyList<string> dialogueLines, Action onClosed)
        {
            if (IsOpen || newOwner == null || dialogueLines == null || dialogueLines.Count == 0)
            {
                return;
            }

            owner = newOwner;
            lines = dialogueLines;
            closed = onClosed;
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
            else if (Input.GetKeyDown(KeyCode.F) || Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0))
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

        private void ShowLine()
        {
            lineText.text = lines[lineIndex];
            hintText.text = lineIndex + 1 < lines.Count ? "[F] 다음   [Esc] 닫기" : "[F] 닫기";
        }

        private void Finish(bool notify)
        {
            if (!IsOpen)
            {
                return;
            }

            Action callback = closed;
            owner = null;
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
