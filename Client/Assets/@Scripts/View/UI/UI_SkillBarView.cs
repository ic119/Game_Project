using Incheol.Controller;
using Incheol.Models.Define;
using Incheol.Models.SO;
using Incheol.Modules;
using Incheol.Modules.Networking;
using Incheol.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Incheol.View.UI
{
    /// <summary>
    /// UI_GameScene/BottomContainer/SkillContainer에 붙는 스킬 바. 슬롯 4개(키 1~4)를 묶어 로컬 플레이어의 레벨/마나/무기/쿨다운을
    /// 매 프레임 폴링해 각 UI_SkillSlotView에 넘긴다(UI_GameSceneView와 같은 폴링 컨벤션). 장착 무기에 스킬이 없으면 슬롯을 모두 숨긴다.
    /// PlayerSkillController.SkillCast로 시전한 슬롯을 깜빡이고, SkillRejected로 서버 거부 사유를 짧게 안내한다.
    /// 이 컴포넌트가 붙은 오브젝트 자체는 끄지 않는다(Update가 멈추므로) - 슬롯 오브젝트만 켜고 끈다.
    /// </summary>
    public class UI_SkillBarView : MonoBehaviour
    {
        #region Variable
        [Tooltip("슬롯 1~4 순서대로 SkillSlot001~004의 UI_SkillSlotView를 연결한다.")]
        [SerializeField] private UI_SkillSlotView[] slots = new UI_SkillSlotView[SkillTable.SlotCount];

        [Tooltip("스킬 id별 아이콘. 비워 두면 슬롯에 아이콘을 표시하지 않는다.")]
        [SerializeField] private SkillIconDatabaseSO skillIcons;

        [Header("거부 안내")]
        [Tooltip("서버가 시전을 거부했을 때 잠깐 띄우는 문구. 비워 두면 안내를 건너뛴다.")]
        [SerializeField] private TextMeshProUGUI messageLabel;

        [SerializeField, Min(0.1f)] private float messageSeconds = 1.5f;

        private PlayerCharacterModel playerModel;
        private PlayerSkillController skillController;
        private bool slotsVisible = true;
        private float messageHideTime;

        // 마우스를 올린 슬롯의 스킬 정보 상자. 처음 올렸을 때 코드로 만든다.
        private UI_SkillSlotView hoveredSlot;
        private RectTransform tooltip;
        private TextMeshProUGUI tooltipLabel;
        #endregion

        #region LifeCycle
        private void Awake()
        {
            if (messageLabel != null)
            {
                messageLabel.gameObject.SetActive(false);
            }

            foreach (UI_SkillSlotView slotView in slots)
            {
                if (slotView != null)
                {
                    slotView.HoverChanged += HandleSlotHover;
                }
            }
        }

        private void OnDestroy()
        {
            foreach (UI_SkillSlotView slotView in slots)
            {
                if (slotView != null)
                {
                    slotView.HoverChanged -= HandleSlotHover;
                }
            }

            Unbind();
        }

        private void Update()
        {
            UpdateMessage();

            if (playerModel == null || skillController == null)
            {
                SetSlotsVisible(false);
                return;
            }

            // 핫바에 등록된 스킬이 하나라도 있을 때만 슬롯을 보인다(핫바는 서버가 알려 준 값, 무기와 무관하게 유지된다).
            PlayerSkillState skills = GameServerConnectManager.Instance != null ? GameServerConnectManager.Instance.Skills : null;
            bool hasSkills = skills != null && skills.HasAnyHotbarSkill();
            SetSlotsVisible(hasSkills);

            if (!hasSkills)
            {
                return;
            }

            int currentMp = playerModel.CurrentMp;

            for (int i = 0; i < slots.Length && i < SkillTable.SlotCount; i++)
            {
                if (slots[i] == null)
                {
                    continue;
                }

                int slot = i + 1;
                SkillTable.Entry? skill = skillController.TryGetSlotSkill(slot, out SkillTable.Entry entry) ? entry : null;
                bool hasEnoughMana = skill == null || currentMp >= skillController.GetManaCost(skill.Value);

                // 무기가 맞지 않는 스킬은 잠금 대신 어둡게만 보인다(핫바 등록은 유지되고 맞는 무기를 들면 다시 쓸 수 있다).
                bool isUsable = skill == null || skillController.CanUseWithCurrentWeapon(skill.Value);

                // 같은 스프라이트를 다시 넣는 것은 Image가 무시하므로 매 프레임 넘겨도 된다.
                slots[i].SetIcon(skill != null && skillIcons != null ? skillIcons.GetIcon(skill.Value.Id) : null);
                slots[i].Refresh(skill,hasEnoughMana, skillController.GetCooldownRemaining(slot), skillController.GetCooldownDuration(slot), isUsable,
                    skill != null ? skillController.GetManaCost(skill.Value) : 0);
            }

            // 올려 둔 채로 핫바나 숙련 단계가 바뀔 수 있어 매 프레임 다시 확인한다.
            RefreshTooltip();
        }
        #endregion

        #region Method
        /// <summary>
        /// 로컬 플레이어를 연결한다. 이미 다른 플레이어가 연결돼 있으면 먼저 해제한다.
        /// </summary>
        public void Bind(PlayerCharacterModel model, PlayerSkillController controller)
        {
            Unbind();

            playerModel = model;
            skillController = controller;

            if (skillController != null)
            {
                skillController.SkillCast += HandleSkillCast;
                skillController.SkillRejected += HandleSkillRejected;
            }
        }

        private void Unbind()
        {
            if (skillController != null)
            {
                skillController.SkillCast -= HandleSkillCast;
                skillController.SkillRejected -= HandleSkillRejected;
            }

            playerModel = null;
            skillController = null;
        }

        private void HandleSkillCast(int slot, SkillTable.Entry skill)
        {
            if (slot >= 1 && slot <= slots.Length && slots[slot - 1] != null)
            {
                slots[slot - 1].Flash();
            }
        }

        private void HandleSkillRejected(int slot, GameSkillCastStatus status)
        {
            // 시전 잠금(Casting)은 연타하면 자연스럽게 생기고, 사망/잘못된 요청은 플레이어가 할 일이 없으므로 안내하지 않는다.
            string message = status switch
            {
                GameSkillCastStatus.NotEnoughMana => "마나가 부족합니다",
                GameSkillCastStatus.LevelTooLow => "아직 사용할 수 없는 스킬입니다",
                GameSkillCastStatus.OnCooldown => "재사용 대기 중입니다",
                GameSkillCastStatus.NoSkill => "사용할 수 없는 스킬입니다",
                GameSkillCastStatus.NotLearned => "아직 배우지 않은 스킬입니다",
                GameSkillCastStatus.NotOnHotbar => "단축키에 등록되지 않은 스킬입니다",
                GameSkillCastStatus.WrongWeapon => "지금 무기로는 쓸 수 없는 스킬입니다",
                _ => null,
            };

            if (message == null || messageLabel == null)
            {
                return;
            }

            messageLabel.text = message;
            messageLabel.gameObject.SetActive(true);
            messageHideTime = Time.unscaledTime + messageSeconds;
        }

        private void UpdateMessage()
        {
            if (messageLabel != null && messageLabel.gameObject.activeSelf && Time.unscaledTime >= messageHideTime)
            {
                messageLabel.gameObject.SetActive(false);
            }
        }

        private void HandleSlotHover(UI_SkillSlotView slotView, bool isHovered)
        {
            if (isHovered)
            {
                hoveredSlot = slotView;
            }
            else if (hoveredSlot == slotView)
            {
                hoveredSlot = null;
            }

            RefreshTooltip();
        }

        /// <summary>마우스를 올린 슬롯의 스킬 이름/등급/레벨을 슬롯 위에 띄운다. 빈 슬롯이면 숨긴다.</summary>
        private void RefreshTooltip()
        {
            int slot = hoveredSlot != null ? System.Array.IndexOf(slots, hoveredSlot) + 1 : 0;
            if (slot == 0 || skillController == null || !skillController.TryGetSlotSkill(slot, out SkillTable.Entry skill))
            {
                if (tooltip != null)
                {
                    tooltip.gameObject.SetActive(false);
                }
                return;
            }

            if (tooltip == null)
            {
                CreateTooltip();
            }

            PlayerSkillState skills = GameServerConnectManager.Instance != null ? GameServerConnectManager.Instance.Skills : null;
            string progressText = skills != null && skills.TryGetProgress(skill.Id, out PlayerSkillState.Progress progress)
                ? $"{UI_SkillTreeView.GradeNames[progress.Grade]} Lv{progress.Level}"
                : "미습득";

            // TMP는 같은 문자열을 다시 넣으면 아무것도 하지 않는다.
            tooltipLabel.text = $"{skill.Name}\n<color=#FFD94C>{progressText}</color>";
            tooltip.gameObject.SetActive(true);

            // 슬롯 위쪽 가운데에 붙인다.
            RectTransform slotRect = (RectTransform)hoveredSlot.transform;
            Vector3 top = slotRect.TransformPoint(new Vector3(slotRect.rect.center.x, slotRect.rect.yMax + 12f, 0f));
            tooltip.position = top;
        }

        private void CreateTooltip()
        {
            GameObject box = new("SkillTooltip", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
            tooltip = (RectTransform)box.transform;
            tooltip.SetParent(transform, false);
            tooltip.pivot = new Vector2(0.5f, 0f);

            // 상자가 마우스를 가로채면 슬롯에서 벗어난 것으로 판정되어 깜빡이므로 레이캐스트를 끈다.
            Image background = box.GetComponent<Image>();
            background.color = new Color(0.08f, 0.11f, 0.16f, 0.95f);
            background.raycastTarget = false;

            HorizontalLayoutGroup layout = box.GetComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(16, 16, 10, 10);
            layout.childControlWidth = true;
            layout.childControlHeight = true;

            ContentSizeFitter fitter = box.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            GameObject labelObject = new("Label", typeof(RectTransform));
            labelObject.transform.SetParent(tooltip, false);
            tooltipLabel = labelObject.AddComponent<TextMeshProUGUI>();
            if (messageLabel != null)
            {
                tooltipLabel.font = messageLabel.font;
            }
            tooltipLabel.fontSize = 24f;
            tooltipLabel.alignment = TextAlignmentOptions.Center;
            tooltipLabel.textWrappingMode = TextWrappingModes.NoWrap;
            tooltipLabel.raycastTarget = false;
        }

        private void SetSlotsVisible(bool visible)
        {
            if (slotsVisible == visible)
            {
                return;
            }

            slotsVisible = visible;

            foreach (UI_SkillSlotView slotView in slots)
            {
                if (slotView != null)
                {
                    slotView.gameObject.SetActive(visible);
                }
            }
        }
        #endregion
    }
}
