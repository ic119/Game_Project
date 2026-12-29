using System.Collections.Generic;
using Incheol.Models.Data;
using Incheol.Presenter.Scene;
using Incheol.View.UI;
using UnityEngine;

namespace Incheol.Controller.Interaction
{
    /// <summary>
    /// 생성된 NPC의 대화 상호작용. 근접 감지와 키 입력은 자식 오브젝트의 UI_InteractionPrompt가 맡는다.
    /// </summary>
    public class NpcInteractionController : MonoBehaviour
    {
        private const string TalkActionLabel = "대화하기";

        private static readonly List<NpcInteractionController> active = new();

        private static readonly string[] DefaultMerchantLines = { "무엇을 도와드릴까요?" };

        private NpcData data;
        private UI_NpcDialogueView dialogueView;
        private ShopPresenter shop;
        private UI_InteractionPrompt prompt;

        /// <summary>지금 맵에 켜져 있는 NPC 목록. 미니맵이 아이콘을 배치할 때 읽는다.</summary>
        public static IReadOnlyList<NpcInteractionController> Active => active;

        public Sprite MiniMapIcon => data?.miniMapIcon;

        private void OnEnable()
        {
            active.Add(this);
        }

        public void Initialize(NpcData npcData, UI_NpcDialogueView view, ShopPresenter shopPresenter)
        {
            data = npcData;
            dialogueView = view;
            shop = shopPresenter;

            // UI_InteractionPrompt는 자기 콜라이더를 트리거로 바꾸므로, 몸통 콜라이더가 있는 루트가 아니라 자식에 붙인다.
            var area = new GameObject("InteractionArea");
            area.transform.SetParent(transform, false);
            area.AddComponent<SphereCollider>().radius = data.interactRadius;
            prompt = area.AddComponent<UI_InteractionPrompt>();
            prompt.SetActionLabel(TalkActionLabel);
            prompt.OnInteract += Talk;
        }

        // 맵이 바뀌어 NPC가 사라지면 열려 있던 대화창/상점도 닫는다.
        private void OnDisable()
        {
            active.Remove(this);

            if (dialogueView != null)
            {
                dialogueView.Close(this);
            }

            shop?.Close(this);
        }

        private void Talk()
        {
            bool isMerchant = data.opensShop && shop != null;
            IReadOnlyList<string> lines = data.dialogueLines;
            if (lines.Count == 0 && isMerchant)
            {
                lines = DefaultMerchantLines; // 대사를 비워 둔 상인도 구입/판매 버튼은 눌러야 한다.
            }

            if (dialogueView == null || lines.Count == 0)
            {
                return;
            }

            prompt.Hide();

            // 입력이 잠긴 동안 플레이어는 움직이지 않으므로, 대화가 끝나면 아직 범위 안이다.
            dialogueView.Open(this, data.displayName, lines, prompt.Show,
                isMerchant ? () => OpenShop(selling: false) : null,
                isMerchant ? () => OpenShop(selling: true) : null);
        }

        private void OpenShop(bool selling)
        {
            shop.Open(this, data.npcType.ToString(), data.displayName, selling, prompt.Show);
        }
    }
}
