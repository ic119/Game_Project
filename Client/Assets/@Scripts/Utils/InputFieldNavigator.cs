using System;
using TMPro;
using UnityEngine.InputSystem;

namespace Incheol.Utils
{
    /// <summary>
    /// 입력 필드 사이의 포커스 이동(Tab/Enter) 공용 함수. order 순서대로 돌고 마지막 다음은 처음이다.
    /// </summary>
    public static class InputFieldNavigator
    {
        /// <summary>
        /// Update에서 호출한다. 이번 프레임에 Tab을 눌렀고 order 중 하나가 포커스 상태면 다음 필드로 옮긴다.
        /// </summary>
        public static void HandleTabKey(TMP_InputField[] order)
        {
            if (Keyboard.current == null || !Keyboard.current.tabKey.wasPressedThisFrame)
            {
                return;
            }

            for (int i = 0; i < order.Length; i++)
            {
                if (order[i] != null && order[i].isFocused)
                {
                    FocusNext(order, order[i]);
                    return;
                }
            }
        }

        /// <summary>
        /// current 다음 필드를 선택하고 입력 상태로 만든다. current가 order에 없거나 다음 필드가 비어 있으면 아무것도 하지 않는다.
        /// </summary>
        public static void FocusNext(TMP_InputField[] order, TMP_InputField current)
        {
            int currentIndex = Array.IndexOf(order, current);
            if (currentIndex < 0)
            {
                return;
            }

            TMP_InputField next = order[(currentIndex + 1) % order.Length];
            if (next == null)
            {
                return;
            }

            next.Select();
            next.ActivateInputField();
        }
    }
}
