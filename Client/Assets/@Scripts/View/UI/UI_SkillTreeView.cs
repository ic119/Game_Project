using System;
using System.Collections.Generic;
using System.Text;
using Incheol.Models.SO;
using Incheol.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Incheol.View.UI
{
    /// <summary>
    /// 스킬 트리 창(K키). 상단의 물리/마법 탭과 갈래 탭, 좌측의 노드 트리(연결선 + 잠김/해금/습득/최대 상태와 등급·레벨 뱃지),
    /// 우측의 상세 패널(이름, 등급/단계, 효과, 등급별 수치, 습득 버튼, 핫바 등록), 하단의 핫바 4칸으로 이루어진다.
    /// 화면 배치와 색/폰트는 UI_SkillPopup 프리팹(AddressableAssets/Prefabs/UI/Popup)에 있다. 데이터에 따라 개수가 달라지는
    /// 갈래 탭/노드/연결선/단계 라벨은 프리팹의 Templates 아래 템플릿을 복제해 만든다.
    /// 습득/핫바 배정은 요청 이벤트로만 알리고(LearnRequested, HotbarChangeRequested), 서버가 판정한 결과가 PlayerSkillState로 돌아오면 다시 그린다.
    /// </summary>
    public class UI_SkillTreeView : MonoBehaviour
    {
        #region Variable
        private enum NodeState { Locked, Available, Learned, Max }

        // 상태에 따라 코드가 바꾸는 색(UI_Inventory와 같은 계열).
        private static readonly Color WindowBorderColor = new Color(0.2f, 0.35f, 0.5f, 0.5f);
        private static readonly Color SelectedNodeColor = new Color(0.85f, 0.93f, 1f, 1f);
        private static readonly Color NodeLockedColor = new Color(0.08f, 0.11f, 0.16f, 0.9f);
        private static readonly Color NodeAvailableColor = new Color(0.18f, 0.22f, 0.3f, 0.95f);
        private static readonly Color NodeLearnedColor = new Color(0.18f, 0.24f, 0.35f, 0.95f);
        private static readonly Color Cyan = new Color(0.2f, 0.65f, 1f, 1f);          // #33A6FF
        private static readonly Color LightCyan = new Color(0.35f, 0.85f, 1f, 1f);    // #59D9FF
        private static readonly Color Gold = new Color(1f, 0.85f, 0.3f, 1f);          // #FFD94C
        private static readonly Color LockedLine = new Color(0.2f, 0.35f, 0.5f, 0.5f);
        private static readonly Color MutedText = new Color(0.55f, 0.62f, 0.7f, 1f);
        private static readonly Color WarnText = new Color(1f, 0.6f, 0.3f, 1f);
        private static readonly Color LockedIconColor = new Color(0.45f, 0.45f, 0.45f, 1f);

        // 트리 노드 배치(TreePanel 좌상단 기준).
        private const float RowSpacing = 125f;
        private const float FirstRowY = 75f;
        private const float ActiveCenterX = 480f;
        private const float ActiveColumnSpacing = 170f;
        private const float BranchPassiveX = 890f;
        private const float CommonPassiveX = 1000f;
        private const int MaxStep = PlayerSkillState.LevelsPerGrade * 3;

        internal static readonly string[] GradeNames = { string.Empty, "초급", "중급", "고급" };

        [Header("창")]
        [SerializeField] private GameObject windowRoot;
        [SerializeField] private Button physicalTabButton;
        [SerializeField] private Button magicTabButton;
        [SerializeField] private Button closeButton;

        [Header("트리")]
        [SerializeField] private RectTransform branchTabRoot;
        [SerializeField] private RectTransform linesRoot;
        [SerializeField] private RectTransform nodesRoot;

        [Header("템플릿(비활성으로 두고 복제해서 쓴다)")]
        [SerializeField] private Button branchTabTemplate;
        [SerializeField] private TextMeshProUGUI tierLabelTemplate;
        [SerializeField] private Image lineTemplate;
        [SerializeField] private Button activeNodeTemplate;
        [SerializeField] private Button passiveNodeTemplate;

        [Header("상세 패널")]
        [SerializeField] private TextMeshProUGUI detailTitle;
        [SerializeField] private TextMeshProUGUI detailSubtitle;
        [SerializeField] private TextMeshProUGUI detailState;
        [SerializeField] private TextMeshProUGUI detailBody;
        [SerializeField] private TextMeshProUGUI detailLock;
        [SerializeField] private TextMeshProUGUI detailMessage;
        [SerializeField] private Button learnButton;
        [SerializeField] private TextMeshProUGUI learnButtonLabel;
        [SerializeField] private GameObject hotbarAssignRoot;
        [SerializeField] private Button[] assignButtons = new Button[PlayerSkillState.HotbarSize];
        [SerializeField] private Button unassignButton;

        [Header("하단 핫바")]
        [SerializeField] private Button[] hotbarSlotButtons = new Button[PlayerSkillState.HotbarSize];
        [SerializeField] private TextMeshProUGUI[] hotbarSlotLabels = new TextMeshProUGUI[PlayerSkillState.HotbarSize];
        [SerializeField] private Image[] hotbarSlotIcons = new Image[PlayerSkillState.HotbarSize];

        [Header("아이콘")]
        [SerializeField] private SkillIconDatabaseSO skillIcons;

        private PlayerSkillState skillState;
        private readonly Dictionary<string, Button> buildTabs = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> branchTabs = new Dictionary<string, Button>();
        private readonly Dictionary<string, NodeView> nodeViews = new Dictionary<string, NodeView>();
        private readonly List<GameObject> dynamicObjects = new List<GameObject>();
        private string currentBuild = SkillTreeTable.BuildPhysical;
        private string currentBranch = string.Empty;
        private string selectedId = string.Empty;
        private float messageHideTime;

        private sealed class NodeView
        {
            public Button Button;
            public Image Icon;
            public Image Background;
            public Outline Border;
            public TextMeshProUGUI Name;
            public TextMeshProUGUI Badge;
            public GameObject Selection;
            public Image Line;
            public SkillTreeTable.Node Node;
        }

        /// <summary>노드 습득을 요청한다(서버가 선행 단계/중복/빌드 규칙을 판정한다).</summary>
        public event Action<string> LearnRequested;

        /// <summary>핫바 4칸 전체를 이 내용으로 바꿔 달라고 요청한다(빈 칸은 빈 문자열).</summary>
        public event Action<IReadOnlyList<string>> HotbarChangeRequested;

        /// <summary>창이 닫혔을 때.</summary>
        public event Action Closed;

        public bool IsVisible => windowRoot != null && windowRoot.activeSelf;
        #endregion

        #region LifeCycle
        private void Awake()
        {
            BindButtons();
            windowRoot.SetActive(false);
        }

        private void OnDestroy()
        {
            if (skillState != null)
            {
                skillState.Changed -= HandleStateChanged;
            }
        }

        private void Update()
        {
            if (!IsVisible)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Hide();
                return;
            }

            if (detailMessage != null && detailMessage.gameObject.activeSelf && Time.unscaledTime >= messageHideTime)
            {
                detailMessage.gameObject.SetActive(false);
            }
        }
        #endregion

        #region Method
        /// <summary>서버가 알려 준 스킬 상태를 연결한다. 상태가 바뀌면 열려 있을 때 다시 그린다.</summary>
        public void Bind(PlayerSkillState state)
        {
            if (skillState != null)
            {
                skillState.Changed -= HandleStateChanged;
            }

            skillState = state;

            if (skillState != null)
            {
                skillState.Changed += HandleStateChanged;
            }
        }

        public void Toggle()
        {
            if (IsVisible)
            {
                Hide();
            }
            else
            {
                Show();
            }
        }

        public void Show()
        {
            windowRoot.SetActive(true);

            // 처음 열 때는 습득한 노드가 있는 빌드/갈래를 먼저 보여 준다.
            if (string.IsNullOrEmpty(currentBranch))
            {
                SelectBuild(currentBuild);
            }
            else
            {
                Refresh();
            }
        }

        public void Hide()
        {
            if (!IsVisible)
            {
                return;
            }

            windowRoot.SetActive(false);
            Closed?.Invoke();
        }

        /// <summary>상세 패널 아래에 짧은 안내(습득 결과 등)를 띄운다.</summary>
        public void ShowMessage(string message, bool isWarning = false)
        {
            if (detailMessage == null || string.IsNullOrEmpty(message))
            {
                return;
            }

            detailMessage.text = message;
            detailMessage.color = isWarning ? WarnText : LightCyan;
            detailMessage.gameObject.SetActive(true);
            messageHideTime = Time.unscaledTime + 2.5f;
        }

        private void HandleStateChanged()
        {
            if (IsVisible)
            {
                Refresh();
            }
        }

        private void SelectBuild(string build)
        {
            currentBuild = build;
            List<string> branches = SkillTreeTable.BranchesOf(build);
            currentBranch = branches.Count > 0 ? branches[0] : string.Empty;
            selectedId = SkillTreeTable.TryGetRoot(build, out SkillTreeTable.Node root) ? root.Id : string.Empty;
            RebuildBranchTabs();
            Refresh();
        }

        private void SelectBranch(string branch)
        {
            currentBranch = branch;
            Refresh();
        }

        private void SelectNode(string id)
        {
            selectedId = id;
            RefreshNodes();
            RefreshDetail();
        }

        private void Refresh()
        {
            RefreshTabs();
            RebuildTree();
            RefreshDetail();
            RefreshHotbar();
        }
        #endregion

        #region Buttons
        // 프리팹의 버튼에 동작을 연결한다(프리팹에는 OnClick을 저장하지 않는다).
        private void BindButtons()
        {
            buildTabs[SkillTreeTable.BuildPhysical] = physicalTabButton;
            buildTabs[SkillTreeTable.BuildMagic] = magicTabButton;
            physicalTabButton.onClick.AddListener(() => SelectBuild(SkillTreeTable.BuildPhysical));
            magicTabButton.onClick.AddListener(() => SelectBuild(SkillTreeTable.BuildMagic));
            closeButton.onClick.AddListener(Hide);

            learnButton.onClick.AddListener(() =>
            {
                if (!string.IsNullOrEmpty(selectedId))
                {
                    LearnRequested?.Invoke(selectedId);
                }
            });

            for (int i = 0; i < PlayerSkillState.HotbarSize; i++)
            {
                int slot = i + 1;
                assignButtons[i].onClick.AddListener(() => AssignSelectedToSlot(slot));
                hotbarSlotButtons[i].onClick.AddListener(() => ClearHotbarSlot(slot));
            }

            unassignButton.onClick.AddListener(UnassignSelected);
        }
        #endregion

        #region Refresh
        private void RebuildBranchTabs()
        {
            foreach (Button tab in branchTabs.Values)
            {
                if (tab != null)
                {
                    Destroy(tab.gameObject);
                }
            }

            branchTabs.Clear();

            float x = 0f;
            foreach (string branch in SkillTreeTable.BranchesOf(currentBuild))
            {
                string captured = branch;
                Button tab = Instantiate(branchTabTemplate, branchTabRoot);
                tab.name = $"BranchTab_{branch}";
                ((RectTransform)tab.transform).anchoredPosition = new Vector2(x, 0f);
                tab.GetComponentInChildren<TextMeshProUGUI>().text = BranchName(branch);
                tab.onClick.AddListener(() => SelectBranch(captured));
                branchTabs[branch] = tab;
                x += 138f;
            }
        }

        private void RefreshTabs()
        {
            foreach (KeyValuePair<string, Button> pair in buildTabs)
            {
                SetTabSelected(pair.Value, pair.Key == currentBuild);
            }

            foreach (KeyValuePair<string, Button> pair in branchTabs)
            {
                SetTabSelected(pair.Value, pair.Key == currentBranch);
            }
        }

        private static void SetTabSelected(Button tab, bool selected)
        {
            if (tab == null)
            {
                return;
            }

            tab.targetGraphic.color = selected ? new Color(0.12f, 0.38f, 0.62f, 0.95f) : new Color(0.18f, 0.24f, 0.35f, 0.95f);
            if (tab.targetGraphic is Image image)
            {
                Outline outline = image.GetComponent<Outline>();
                if (outline != null)
                {
                    outline.effectColor = selected ? LightCyan : WindowBorderColor;
                }
            }
        }

        // 노드 위치를 계산해 연결선과 노드를 새로 만든다. 한 갈래의 트리(루트 + 갈래 액티브 4단계 + 패시브)를 그린다.
        private void RebuildTree()
        {
            foreach (GameObject created in dynamicObjects)
            {
                if (created != null)
                {
                    Destroy(created);
                }
            }

            dynamicObjects.Clear();
            nodeViews.Clear();

            var positions = new Dictionary<string, Vector2>();
            var placed = new List<SkillTreeTable.Node>();

            if (SkillTreeTable.TryGetRoot(currentBuild, out SkillTreeTable.Node root))
            {
                positions[root.Id] = new Vector2(ActiveCenterX, RowY(0));
                placed.Add(root);
            }

            for (int tier = 1; tier <= 4; tier++)
            {
                var row = new List<SkillTreeTable.Node>();
                foreach (SkillTreeTable.Node node in SkillTreeTable.All)
                {
                    if (node.IsActive && node.Build == currentBuild && node.Branch == currentBranch && node.Tier == tier)
                    {
                        row.Add(node);
                    }
                }

                // 선행 노드의 가로 위치 순으로 놓아 연결선이 서로 꼬이지 않게 한다(같은 선행이면 패시브의 선행인 노드를 오른쪽 끝에).
                row.Sort((a, b) =>
                {
                    float ax = positions.TryGetValue(a.Parent, out Vector2 pa) ? pa.x : 0f;
                    float bx = positions.TryGetValue(b.Parent, out Vector2 pb) ? pb.x : 0f;
                    int compare = ax.CompareTo(bx);
                    return compare != 0 ? compare : HasPassiveChild(a.Id).CompareTo(HasPassiveChild(b.Id));
                });

                for (int i = 0; i < row.Count; i++)
                {
                    float x = ActiveCenterX + (i - (row.Count - 1) * 0.5f) * ActiveColumnSpacing;
                    positions[row[i].Id] = new Vector2(x, RowY(tier));
                    placed.Add(row[i]);
                }

                CreateRowLabel(tier);
            }

            // 패시브: 빌드 공통은 오른쪽 끝 줄, 갈래 패시브는 그 왼쪽 줄. 선행 노드의 단계 줄에 놓고, 선행이 패시브면 한 줄 아래에 놓는다.
            var passiveRows = new Dictionary<string, int>();
            foreach (SkillTreeTable.Node node in SkillTreeTable.All)
            {
                bool common = node.IsPassive && node.Build == currentBuild && string.IsNullOrEmpty(node.Branch);
                bool branchPassive = node.IsPassive && node.Build == currentBuild && node.Branch == currentBranch;
                if (!common && !branchPassive)
                {
                    continue;
                }

                int parentRow = passiveRows.TryGetValue(node.Parent, out int rowOfPassive) ? rowOfPassive + 1
                    : SkillTreeTable.TryGet(node.Parent, out SkillTreeTable.Node parent) ? (parent.IsRoot ? 0 : parent.Tier) : 0;
                passiveRows[node.Id] = parentRow;
                positions[node.Id] = new Vector2(common ? CommonPassiveX : BranchPassiveX, RowY(parentRow));
                placed.Add(node);
            }

            // 연결선을 먼저(아래층), 그 위에 노드.
            foreach (SkillTreeTable.Node node in placed)
            {
                if (!string.IsNullOrEmpty(node.Parent) && positions.TryGetValue(node.Parent, out Vector2 from))
                {
                    NodeView view = new NodeView { Node = node };
                    view.Line = CreateLine(from, positions[node.Id]);
                    nodeViews[node.Id] = view;
                }
            }

            foreach (SkillTreeTable.Node node in placed)
            {
                if (!nodeViews.TryGetValue(node.Id, out NodeView view))
                {
                    view = new NodeView { Node = node };
                    nodeViews[node.Id] = view;
                }

                CreateNodeButton(view, positions[node.Id]);
            }

            RefreshNodes();
        }

        private static float RowY(int row) => FirstRowY + row * RowSpacing;

        private static bool HasPassiveChild(string id)
        {
            foreach (SkillTreeTable.Node child in SkillTreeTable.ChildrenOf(id))
            {
                if (child.IsPassive)
                {
                    return true;
                }
            }

            return false;
        }

        private void CreateRowLabel(int tier)
        {
            TextMeshProUGUI label = Instantiate(tierLabelTemplate, nodesRoot);
            label.name = $"TierLabel{tier}";
            label.text = $"{tier}단계";
            label.rectTransform.anchoredPosition = new Vector2(label.rectTransform.anchoredPosition.x, -RowY(tier));
            dynamicObjects.Add(label.gameObject);
        }

        private Image CreateLine(Vector2 from, Vector2 to)
        {
            Vector2 delta = new Vector2(to.x - from.x, -(to.y - from.y));
            Image image = Instantiate(lineTemplate, linesRoot);
            RectTransform line = image.rectTransform;
            line.anchoredPosition = new Vector2(from.x, -from.y);
            line.sizeDelta = new Vector2(delta.magnitude, line.sizeDelta.y);
            line.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
            dynamicObjects.Add(line.gameObject);
            return image;
        }

        private void CreateNodeButton(NodeView view, Vector2 center)
        {
            Button button = Instantiate(view.Node.IsPassive ? passiveNodeTemplate : activeNodeTemplate, nodesRoot);
            button.name = $"Node_{view.Node.Id}";
            ((RectTransform)button.transform).anchoredPosition = new Vector2(center.x, -center.y);
            dynamicObjects.Add(button.gameObject);

            view.Button = button;
            view.Background = button.GetComponent<Image>();
            view.Border = button.GetComponent<Outline>();
            view.Selection = button.transform.Find("Selection").gameObject;
            view.Name = button.transform.Find("Name").GetComponent<TextMeshProUGUI>();
            view.Badge = button.transform.Find("Badge").GetComponent<TextMeshProUGUI>();
            view.Name.text = view.Node.Name;
            view.Icon = button.transform.Find("Icon").GetComponent<Image>();
            SetIcon(view.Icon, view.Node.Id);

            string id = view.Node.Id;
            button.onClick.AddListener(() => SelectNode(id));
        }

        private void RefreshNodes()
        {
            foreach (NodeView view in nodeViews.Values)
            {
                NodeState state = StateOf(view.Node);

                if (view.Line != null)
                {
                    view.Line.color = state switch
                    {
                        NodeState.Max => Gold,
                        NodeState.Learned => LightCyan,
                        NodeState.Available => Cyan,
                        _ => LockedLine
                    };
                }

                if (view.Background == null)
                {
                    continue;
                }

                view.Background.color = state switch
                {
                    NodeState.Locked => NodeLockedColor,
                    NodeState.Available => NodeAvailableColor,
                    _ => NodeLearnedColor
                };

                view.Border.effectColor = state switch
                {
                    NodeState.Max => Gold,
                    NodeState.Learned => LightCyan,
                    NodeState.Available => Cyan,
                    _ => LockedLine
                };

                view.Icon.color = state == NodeState.Locked ? LockedIconColor : Color.white;
                view.Name.color = state == NodeState.Locked ? MutedText : Color.white;
                view.Badge.text = BadgeText(view.Node, state);
                view.Badge.color = state == NodeState.Max ? Gold : state == NodeState.Locked ? MutedText : LightCyan;

                bool selected = view.Node.Id == selectedId;
                view.Selection.SetActive(selected);

                // 선택한 노드는 밝은 배경에 검정 글자로 보여 준다. 선택이 풀리면 위에서 다시 칠한 상태별 색이 그대로 남는다.
                if (selected)
                {
                    view.Background.color = SelectedNodeColor;
                    view.Name.color = Color.black;
                    view.Badge.color = Color.black;
                }
            }
        }

        private string BadgeText(SkillTreeTable.Node node, NodeState state)
        {
            if (state == NodeState.Locked)
            {
                return "잠김";
            }

            if (state == NodeState.Available)
            {
                return "습득 가능";
            }

            skillState.TryGetProgress(node.Id, out PlayerSkillState.Progress progress);
            return state == NodeState.Max ? "최대" : $"{GradeNames[progress.Grade]} Lv{progress.Level}";
        }

        private NodeState StateOf(SkillTreeTable.Node node)
        {
            if (skillState != null && skillState.TryGetProgress(node.Id, out PlayerSkillState.Progress progress))
            {
                return progress.Step >= MaxStep ? NodeState.Max : NodeState.Learned;
            }

            return SkillTreeTable.IsUnlocked(node, skillState) ? NodeState.Available : NodeState.Locked;
        }

        private void RefreshDetail()
        {
            if (!SkillTreeTable.TryGet(selectedId, out SkillTreeTable.Node node))
            {
                detailTitle.text = string.Empty;
                detailSubtitle.text = "노드를 선택하세요";
                detailState.text = string.Empty;
                detailBody.text = string.Empty;
                detailLock.text = string.Empty;
                learnButton.gameObject.SetActive(false);
                hotbarAssignRoot.SetActive(false);
                return;
            }

            NodeState state = StateOf(node);
            skillState.TryGetProgress(node.Id, out PlayerSkillState.Progress progress);

            detailTitle.text = node.Name;
            detailSubtitle.text = Subtitle(node);

            if (state == NodeState.Locked || state == NodeState.Available)
            {
                detailState.color = MutedText;
                detailState.text = state == NodeState.Available ? "미습득 · 습득 가능" : "미습득 · 잠김";
            }
            else
            {
                detailState.color = state == NodeState.Max ? Gold : LightCyan;
                string extra = node.IsActive ? $"\n숙련도 {progress.Proficiency} · 승급 조건 {progress.PromotionProgress}" : $"\n숙련도 {progress.Proficiency}";
                detailState.text = $"{GradeNames[progress.Grade]} Lv{progress.Level} ({progress.Step}/{MaxStep}단계){(state == NodeState.Max ? " · 최대" : string.Empty)}{extra}";
            }

            // StringBuilder.AppendLine은 Windows에서 "\r\n"을 넣는다 - TMP에는 "\n"만 쓴다.
            detailBody.text = BuildBody(node, state == NodeState.Locked || state == NodeState.Available ? default : progress, state != NodeState.Locked && state != NodeState.Available).Replace("\r", string.Empty);
            detailLock.text = state == NodeState.Locked ? LockReason(node) : string.Empty;

            learnButton.gameObject.SetActive(state == NodeState.Available || state == NodeState.Locked);
            learnButton.interactable = state == NodeState.Available;
            learnButtonLabel.text = state == NodeState.Available ? "습득" : "습득 불가 (잠김)";

            bool canAssign = node.IsActive && (state == NodeState.Learned || state == NodeState.Max);
            hotbarAssignRoot.SetActive(canAssign);
            if (canAssign)
            {
                int current = skillState.GetHotbarSlot(node.Id);
                for (int i = 0; i < assignButtons.Length; i++)
                {
                    SetTabSelected(assignButtons[i], current == i + 1);
                }

                unassignButton.interactable = current != 0;
            }
        }

        private void RefreshHotbar()
        {
            for (int i = 0; i < hotbarSlotLabels.Length; i++)
            {
                string id = skillState != null ? skillState.GetHotbarSkill(i + 1) : string.Empty;
                string skillName = SkillTreeTable.TryGet(id, out SkillTreeTable.Node node) ? node.Name : "비어 있음 (클릭하면 해제)";
                hotbarSlotLabels[i].text = $"[{i + 1}]  {skillName}";
                hotbarSlotLabels[i].color = string.IsNullOrEmpty(id) ? MutedText : Color.white;
                SetIcon(hotbarSlotIcons[i], id);
            }
        }

        private void SetIcon(Image image, string skillId)
        {
            Sprite sprite = skillIcons != null ? skillIcons.GetIcon(skillId) : null;
            image.sprite = sprite;
            image.enabled = sprite != null;
        }
        #endregion

        #region Text
        private string Subtitle(SkillTreeTable.Node node)
        {
            if (node.IsRoot)
            {
                return node.Build == SkillTreeTable.BuildPhysical ? "물리 빌드 기본 스킬" : "마법 빌드 기본 스킬";
            }

            string kind = node.IsPassive ? "패시브" : "액티브";
            string branch = string.IsNullOrEmpty(node.Branch) ? (node.Build == SkillTreeTable.BuildPhysical ? "물리 공통" : "마법 공통") : BranchName(node.Branch);
            string tier = node.IsActive ? $" · {node.Tier}단계 · {RoleName(node.Role)}" : string.Empty;
            return $"{kind} · {branch}{tier}";
        }

        private string BuildBody(SkillTreeTable.Node node, PlayerSkillState.Progress progress, bool learned)
        {
            var sb = new StringBuilder();
            int grade = learned ? progress.Grade : 1;
            int level = learned ? progress.Level : 1;

            if (node.IsRoot)
            {
                sb.AppendLine(node.Build == SkillTreeTable.BuildPhysical
                    ? "무기를 든 상태의 기본 공격을 대체합니다. 각 갈래의 1단계 스킬이 이 스킬 초급 Lv3에서 열립니다."
                    : "완드를 든 상태의 기본 공격을 대체합니다. 각 갈래의 1단계 스킬이 이 스킬 초급 Lv3에서 열립니다.");
                return sb.ToString();
            }

            if (node.IsActive)
            {
                float damage = node.TotalMultiplier * PlayerSkillState.DamageScale(grade, level) * 100f;
                string hits = node.Hits > 1 ? $" ({node.DamageMultiplier * PlayerSkillState.DamageScale(grade, level) * 100f:0}% x {node.Hits}타)" : string.Empty;
                sb.AppendLine($"피해 <color=#FFD94C>{damage:0}%</color>{hits}");
                sb.AppendLine($"최대 대상 {node.MaxTargets} · 판정 {ShapeName(node.Shape)}");

                float cooldown = node.CooldownSeconds * PlayerSkillState.CooldownScale(grade);
                int mana = Math.Max(1, (int)Math.Round(node.ManaCost * PlayerSkillState.ManaCostScale(grade)));
                sb.AppendLine($"마나 {mana} · 쿨다운 {cooldown:0.##}초");
                sb.AppendLine($"사용 무기: {WeaponName(node.WeaponIndex)}");
                sb.AppendLine();
                sb.AppendLine("<color=#59D9FF>등급별 성장</color>");

                for (int g = 1; g <= 3; g++)
                {
                    string marker = learned && g == grade ? "<color=#FFD94C>> </color>" : "  ";
                    sb.AppendLine($"{marker}{GradeNames[g]}: 피해 {PlayerSkillState.DamageScale(g, 1) * 100f:0}~{PlayerSkillState.DamageScale(g, 10) * 100f:0}% · 쿨 {PlayerSkillState.CooldownScale(g) * 100f:0}% · 마나 {PlayerSkillState.ManaCostScale(g) * 100f:0}%");
                }

                return sb.ToString();
            }

            sb.AppendLine("습득하면 항상 적용되는 능력치입니다. (수치는 고급 Lv10 최대값, 등급/레벨에 따라 비율로 적용)");
            sb.AppendLine();
            foreach (SkillTreeTable.Effect effect in node.Effects)
            {
                string kind = effect.UnlockGrade == 1 ? "주 효과" : $"부 효과({GradeNames[effect.UnlockGrade]} 해금)";
                string active = learned && grade >= effect.UnlockGrade ? "<color=#59D9FF>" : "<color=#8C9DB3>";
                sb.AppendLine($"{active}{kind}</color>  {EffectText(node, effect)}");
            }

            return sb.ToString();
        }

        private static string EffectText(SkillTreeTable.Node node, SkillTreeTable.Effect effect)
        {
            string stat = effect.Stat switch
            {
                "MaxHp" => "최대 체력",
                "Defense" => "방어력",
                "AttackPower" => "공격력",
                "MaxMp" => "최대 마나",
                "ManaRegen" => "마나 회복",
                "SkillDamage" => "피해",
                "SkillCooldown" => "쿨다운",
                "SkillManaCost" => "마나 소모",
                "SkillLength" => "사거리",
                _ => effect.Stat
            };

            string scope = effect.Scope switch
            {
                "Branch" => $"{BranchName(node.Branch)} 스킬 ",
                "Build" => node.Build == SkillTreeTable.BuildPhysical ? "물리 스킬 " : "마법 스킬 ",
                _ => string.Empty
            };

            string sign = effect.Percent >= 0f ? "+" : string.Empty;
            return $"{scope}{stat} {sign}{effect.Percent:0.##}%";
        }

        private string LockReason(SkillTreeTable.Node node)
        {
            if (!SkillTreeTable.TryGet(node.Parent, out SkillTreeTable.Node parent))
            {
                return string.Empty;
            }

            int need = node.ParentMinStep;
            string needText = need <= PlayerSkillState.LevelsPerGrade ? $"초급 Lv{need}" : $"{GradeNames[(need - 1) / PlayerSkillState.LevelsPerGrade + 1]} Lv{(need - 1) % PlayerSkillState.LevelsPerGrade + 1}";
            string have = skillState != null && skillState.TryGetProgress(parent.Id, out PlayerSkillState.Progress progress)
                ? $" (현재 {GradeNames[progress.Grade]} Lv{progress.Level})"
                : " (미습득)";
            return $"선행: {parent.Name} {needText} 필요{have}";
        }

        private static string BranchName(string branch) => branch switch
        {
            "OneHanded" => "한손검",
            "TwoHanded" => "양손검",
            "Spear" => "창",
            "Fire" => "불꽃",
            "Ice" => "얼음",
            "Wind" => "바람",
            "Lightning" => "번개",
            "Dark" => "어둠",
            _ => branch
        };

        private static string RoleName(string role) => role switch
        {
            "Poke" => "견제",
            "Focus" => "단일집중",
            "Combo" => "연타",
            "Pierce" => "관통",
            "Burst" => "폭발",
            "Area" => "광역",
            "Channel" => "채널",
            _ => role
        };

        private static string ShapeName(string shape) => shape switch
        {
            "Line" => "직선",
            "Circle" => "원",
            "Cone" => "부채꼴",
            _ => shape
        };

        private static string WeaponName(int weaponIndex) => weaponIndex switch
        {
            1 => "한손검",
            2 => "양손검",
            4 => "완드",
            5 => "창",
            _ => "-"
        };
        #endregion

        #region Hotbar actions
        private List<string> CurrentHotbar()
        {
            var list = new List<string>(PlayerSkillState.HotbarSize);
            for (int slot = 1; slot <= PlayerSkillState.HotbarSize; slot++)
            {
                list.Add(skillState != null ? skillState.GetHotbarSkill(slot) : string.Empty);
            }

            return list;
        }

        private void AssignSelectedToSlot(int slot)
        {
            if (skillState == null || string.IsNullOrEmpty(selectedId))
            {
                return;
            }

            List<string> hotbar = CurrentHotbar();

            // 같은 스킬이 다른 칸에 있으면 옮긴다(서버는 중복 배정을 거부한다).
            for (int i = 0; i < hotbar.Count; i++)
            {
                if (hotbar[i] == selectedId)
                {
                    hotbar[i] = string.Empty;
                }
            }

            hotbar[slot - 1] = selectedId;
            HotbarChangeRequested?.Invoke(hotbar);
        }

        private void UnassignSelected()
        {
            if (skillState == null || string.IsNullOrEmpty(selectedId))
            {
                return;
            }

            List<string> hotbar = CurrentHotbar();
            for (int i = 0; i < hotbar.Count; i++)
            {
                if (hotbar[i] == selectedId)
                {
                    hotbar[i] = string.Empty;
                }
            }

            HotbarChangeRequested?.Invoke(hotbar);
        }

        private void ClearHotbarSlot(int slot)
        {
            if (skillState == null || string.IsNullOrEmpty(skillState.GetHotbarSkill(slot)))
            {
                return;
            }

            List<string> hotbar = CurrentHotbar();
            hotbar[slot - 1] = string.Empty;
            HotbarChangeRequested?.Invoke(hotbar);
        }
        #endregion
    }
}
