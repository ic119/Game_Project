using System;
using System.Collections.Generic;
using System.Text;
using Incheol.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Incheol.View.UI
{
    /// <summary>
    /// 스킬 트리 창(K키). 상단의 물리/마법 탭과 갈래 탭, 좌측의 노드 트리(연결선 + 잠김/해금/습득/최대 상태와 등급·레벨 뱃지),
    /// 우측의 상세 패널(이름, 등급/단계, 효과, 등급별 수치, 습득 버튼, 핫바 등록), 하단의 핫바 4칸으로 이루어진다.
    /// 화면은 코드가 직접 만든다(1920x1080 기준 CanvasScaler). 색과 폰트는 UI_Inventory와 같다(패널 남색 반투명, 청록 #33A6FF/#59D9FF, 골드 #FFD94C).
    /// 습득/핫바 배정은 요청 이벤트로만 알리고(LearnRequested, HotbarChangeRequested), 서버가 판정한 결과가 PlayerSkillState로 돌아오면 다시 그린다.
    /// </summary>
    public class UI_SkillTreeView : MonoBehaviour
    {
        #region Variable
        private enum NodeState { Locked, Available, Learned, Max }

        // UI_Inventory와 같은 색.
        private static readonly Color DimColor = new Color(0.03f, 0.04f, 0.07f, 0.6f);
        private static readonly Color WindowColor = new Color(0.08f, 0.11f, 0.16f, 0.95f);
        private static readonly Color WindowBorderColor = new Color(0.2f, 0.35f, 0.5f, 0.5f);
        private static readonly Color TreePanelColor = new Color(0.04f, 0.06f, 0.1f, 0.95f);
        private static readonly Color DetailPanelColor = new Color(0.06f, 0.1f, 0.18f, 0.85f);
        private static readonly Color NodeLockedColor = new Color(0.08f, 0.11f, 0.16f, 0.9f);
        private static readonly Color NodeAvailableColor = new Color(0.18f, 0.22f, 0.3f, 0.95f);
        private static readonly Color NodeLearnedColor = new Color(0.18f, 0.24f, 0.35f, 0.95f);
        private static readonly Color Cyan = new Color(0.2f, 0.65f, 1f, 1f);          // #33A6FF
        private static readonly Color LightCyan = new Color(0.35f, 0.85f, 1f, 1f);    // #59D9FF
        private static readonly Color Gold = new Color(1f, 0.85f, 0.3f, 1f);          // #FFD94C
        private static readonly Color LockedLine = new Color(0.2f, 0.35f, 0.5f, 0.5f);
        private static readonly Color MutedText = new Color(0.55f, 0.62f, 0.7f, 1f);
        private static readonly Color WarnText = new Color(1f, 0.6f, 0.3f, 1f);

        private const float ReferenceWidth = 1920f;
        private const float ReferenceHeight = 1080f;
        private const float ActiveNodeSize = 92f;
        private const float PassiveNodeSize = 76f;
        private const float TreeWidth = 1090f;
        private const float TreeHeight = 690f;
        private const float RowSpacing = 125f;
        private const float FirstRowY = 75f;
        private const float ActiveCenterX = 480f;
        private const float ActiveColumnSpacing = 170f;
        private const float BranchPassiveX = 890f;
        private const float CommonPassiveX = 1000f;
        private const int MaxStep = PlayerSkillState.LevelsPerGrade * 3;

        private static readonly string[] GradeNames = { string.Empty, "초급", "중급", "고급" };

        private TMP_FontAsset boldFont;
        private TMP_FontAsset semiBoldFont;

        private PlayerSkillState skillState;
        private bool built;

        private GameObject windowRoot;
        private RectTransform branchTabRoot;
        private RectTransform linesRoot;
        private RectTransform nodesRoot;
        private readonly Dictionary<string, Button> buildTabs = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> branchTabs = new Dictionary<string, Button>();
        private readonly Dictionary<string, NodeView> nodeViews = new Dictionary<string, NodeView>();
        private readonly List<GameObject> dynamicObjects = new List<GameObject>();

        // 상세 패널.
        private TextMeshProUGUI detailTitle;
        private TextMeshProUGUI detailSubtitle;
        private TextMeshProUGUI detailState;
        private TextMeshProUGUI detailBody;
        private TextMeshProUGUI detailLock;
        private TextMeshProUGUI detailMessage;
        private Button learnButton;
        private TextMeshProUGUI learnButtonLabel;
        private GameObject hotbarAssignRoot;
        private readonly Button[] assignButtons = new Button[PlayerSkillState.HotbarSize];
        private Button unassignButton;

        // 하단 핫바.
        private readonly Button[] hotbarSlotButtons = new Button[PlayerSkillState.HotbarSize];
        private readonly TextMeshProUGUI[] hotbarSlotLabels = new TextMeshProUGUI[PlayerSkillState.HotbarSize];

        private string currentBuild = SkillTreeTable.BuildPhysical;
        private string currentBranch = string.Empty;
        private string selectedId = string.Empty;
        private float messageHideTime;

        private sealed class NodeView
        {
            public Button Button;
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
            EnsureBuilt();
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

        #region Build window
        private void EnsureBuilt()
        {
            if (built)
            {
                return;
            }

            built = true;
            boldFont = Resources.Load<TMP_FontAsset>("Fonts/Pretendard-Bold SDF");
            semiBoldFont = Resources.Load<TMP_FontAsset>("Fonts/Pretendard-SemiBold SDF");

            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;

            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            windowRoot = CreateRect("SkillTreeWindow", transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject;

            // 뒤쪽을 어둡게 하고 클릭을 막는 마스크.
            AddImage(windowRoot.transform, "DimMask", DimColor, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            RectTransform window = CreateRect("MainWindow", windowRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1560f, 920f));
            AddImage(window, WindowColor).gameObject.AddComponent<Outline>().effectColor = WindowBorderColor;

            BuildHeader(window);
            branchTabRoot = CreateRect("BranchTabs", window, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -86f), new Vector2(1100f, 44f), new Vector2(0f, 1f));
            BuildTreePanel(window);
            BuildDetailPanel(window);
            BuildHotbarStrip(window);

            windowRoot.SetActive(false);
        }

        private void BuildHeader(RectTransform window)
        {
            CreateText(window, "Title", "스킬 트리", 30, Color.white, TextAlignmentOptions.MidlineLeft, bold: true,
                anchor: new Vector2(0f, 1f), position: new Vector2(40f, -36f), size: new Vector2(240f, 50f), pivot: new Vector2(0f, 0.5f));

            float x = 300f;
            foreach ((string build, string label) in new[] { (SkillTreeTable.BuildPhysical, "물리"), (SkillTreeTable.BuildMagic, "마법") })
            {
                string captured = build;
                Button tab = CreateButton(window, $"BuildTab_{build}", label, new Vector2(150f, 46f), () => SelectBuild(captured), 24,
                    anchor: new Vector2(0f, 1f), position: new Vector2(x, -36f), pivot: new Vector2(0f, 0.5f));
                buildTabs[build] = tab;
                x += 160f;
            }

            CreateButton(window, "CloseButton", "X", new Vector2(46f, 46f), Hide, 24,
                anchor: new Vector2(1f, 1f), position: new Vector2(-30f, -36f), pivot: new Vector2(1f, 0.5f));

            CreateText(window, "Hint", "K 또는 ESC로 닫기", 18, MutedText, TextAlignmentOptions.MidlineRight, bold: false,
                anchor: new Vector2(1f, 1f), position: new Vector2(-96f, -36f), size: new Vector2(260f, 40f), pivot: new Vector2(1f, 0.5f));
        }

        private void BuildTreePanel(RectTransform window)
        {
            RectTransform panel = CreateRect("TreePanel", window, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -140f), new Vector2(TreeWidth, TreeHeight), new Vector2(0f, 1f));
            AddImage(panel, TreePanelColor).gameObject.AddComponent<Outline>().effectColor = WindowBorderColor;

            linesRoot = CreateRect("Lines", panel, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            nodesRoot = CreateRect("Nodes", panel, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        }

        private void BuildDetailPanel(RectTransform window)
        {
            RectTransform panel = CreateRect("DetailPanel", window, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, -140f), new Vector2(380f, TreeHeight), new Vector2(1f, 1f));
            AddImage(panel, DetailPanelColor).gameObject.AddComponent<Outline>().effectColor = WindowBorderColor;

            detailTitle = CreateText(panel, "Name", string.Empty, 28, Color.white, TextAlignmentOptions.TopLeft, bold: true,
                anchor: new Vector2(0f, 1f), position: new Vector2(24f, -20f), size: new Vector2(332f, 40f), pivot: new Vector2(0f, 1f));
            detailSubtitle = CreateText(panel, "Subtitle", string.Empty, 18, LightCyan, TextAlignmentOptions.TopLeft, bold: false,
                anchor: new Vector2(0f, 1f), position: new Vector2(24f, -62f), size: new Vector2(332f, 28f), pivot: new Vector2(0f, 1f));
            detailState = CreateText(panel, "State", string.Empty, 20, Gold, TextAlignmentOptions.TopLeft, bold: true,
                anchor: new Vector2(0f, 1f), position: new Vector2(24f, -98f), size: new Vector2(332f, 52f), pivot: new Vector2(0f, 1f));
            detailBody = CreateText(panel, "Body", string.Empty, 18, Color.white, TextAlignmentOptions.TopLeft, bold: false,
                anchor: new Vector2(0f, 1f), position: new Vector2(24f, -160f), size: new Vector2(332f, 300f), pivot: new Vector2(0f, 1f));
            detailLock = CreateText(panel, "LockReason", string.Empty, 18, WarnText, TextAlignmentOptions.TopLeft, bold: false,
                anchor: new Vector2(0f, 1f), position: new Vector2(24f, -468f), size: new Vector2(332f, 48f), pivot: new Vector2(0f, 1f));

            learnButton = CreateButton(panel, "LearnButton", "습득", new Vector2(332f, 48f), () =>
            {
                if (!string.IsNullOrEmpty(selectedId))
                {
                    LearnRequested?.Invoke(selectedId);
                }
            }, 22, anchor: new Vector2(0f, 0f), position: new Vector2(24f, 150f), pivot: new Vector2(0f, 0f));
            learnButtonLabel = learnButton.GetComponentInChildren<TextMeshProUGUI>();

            hotbarAssignRoot = CreateRect("HotbarAssign", panel, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(24f, 60f), new Vector2(332f, 80f), new Vector2(0f, 0f)).gameObject;
            CreateText(hotbarAssignRoot.transform, "Label", "단축키에 등록", 16, MutedText, TextAlignmentOptions.TopLeft, bold: false,
                anchor: new Vector2(0f, 1f), position: new Vector2(0f, 0f), size: new Vector2(332f, 24f), pivot: new Vector2(0f, 1f));

            for (int i = 0; i < PlayerSkillState.HotbarSize; i++)
            {
                int slot = i + 1;
                assignButtons[i] = CreateButton(hotbarAssignRoot.transform, $"Assign{slot}", slot.ToString(), new Vector2(56f, 44f), () => AssignSelectedToSlot(slot), 22,
                    anchor: new Vector2(0f, 0f), position: new Vector2(i * 62f, 0f), pivot: new Vector2(0f, 0f));
            }

            unassignButton = CreateButton(hotbarAssignRoot.transform, "Unassign", "해제", new Vector2(80f, 44f), UnassignSelected, 20,
                anchor: new Vector2(0f, 0f), position: new Vector2(252f, 0f), pivot: new Vector2(0f, 0f));

            detailMessage = CreateText(panel, "Message", string.Empty, 18, LightCyan, TextAlignmentOptions.Center, bold: true,
                anchor: new Vector2(0f, 0f), position: new Vector2(24f, 14f), size: new Vector2(332f, 36f), pivot: new Vector2(0f, 0f));
            detailMessage.gameObject.SetActive(false);
        }

        private void BuildHotbarStrip(RectTransform window)
        {
            RectTransform strip = CreateRect("HotbarStrip", window, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(40f, 24f), new Vector2(1480f, 70f), new Vector2(0f, 0f));
            AddImage(strip, DetailPanelColor).gameObject.AddComponent<Outline>().effectColor = WindowBorderColor;

            CreateText(strip, "Label", "단축키", 20, LightCyan, TextAlignmentOptions.MidlineLeft, bold: true,
                anchor: new Vector2(0f, 0.5f), position: new Vector2(24f, 0f), size: new Vector2(100f, 40f), pivot: new Vector2(0f, 0.5f));

            for (int i = 0; i < PlayerSkillState.HotbarSize; i++)
            {
                int slot = i + 1;
                Button button = CreateButton(strip, $"HotbarSlot{slot}", string.Empty, new Vector2(320f, 50f), () => ClearHotbarSlot(slot), 18,
                    anchor: new Vector2(0f, 0.5f), position: new Vector2(140f + i * 330f, 0f), pivot: new Vector2(0f, 0.5f));
                hotbarSlotButtons[i] = button;
                hotbarSlotLabels[i] = button.GetComponentInChildren<TextMeshProUGUI>();
            }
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
                Button tab = CreateButton(branchTabRoot, $"BranchTab_{branch}", BranchName(branch), new Vector2(130f, 40f), () => SelectBranch(captured), 20,
                    anchor: new Vector2(0f, 0.5f), position: new Vector2(x, 0f), pivot: new Vector2(0f, 0.5f));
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
            TextMeshProUGUI label = CreateText(nodesRoot, $"TierLabel{tier}", $"{tier}단계", 16, MutedText, TextAlignmentOptions.MidlineLeft, bold: false,
                anchor: new Vector2(0f, 1f), position: new Vector2(18f, -RowY(tier)), size: new Vector2(70f, 30f), pivot: new Vector2(0f, 0.5f));
            dynamicObjects.Add(label.gameObject);
        }

        private Image CreateLine(Vector2 from, Vector2 to)
        {
            Vector2 delta = new Vector2(to.x - from.x, -(to.y - from.y));
            RectTransform line = CreateRect("Line", linesRoot, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(from.x, -from.y), new Vector2(delta.magnitude, 5f), new Vector2(0f, 0.5f));
            line.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
            Image image = line.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            dynamicObjects.Add(line.gameObject);
            return image;
        }

        private void CreateNodeButton(NodeView view, Vector2 center)
        {
            float size = view.Node.IsPassive ? PassiveNodeSize : ActiveNodeSize;
            RectTransform rect = CreateRect($"Node_{view.Node.Id}", nodesRoot, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(center.x, -center.y), new Vector2(size, size), new Vector2(0.5f, 0.5f));
            dynamicObjects.Add(rect.gameObject);

            view.Background = rect.gameObject.AddComponent<Image>();
            view.Border = rect.gameObject.AddComponent<Outline>();
            view.Border.effectDistance = new Vector2(2f, -2f);
            view.Button = rect.gameObject.AddComponent<Button>();
            view.Button.targetGraphic = view.Background;
            string id = view.Node.Id;
            view.Button.onClick.AddListener(() => SelectNode(id));

            // 선택 표시(골드 테두리).
            RectTransform selection = CreateRect("Selection", rect, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(10f, 10f));
            Image selectionImage = selection.gameObject.AddComponent<Image>();
            selectionImage.color = new Color(1f, 1f, 1f, 0f);
            selectionImage.raycastTarget = false;
            Outline selectionOutline = selection.gameObject.AddComponent<Outline>();
            selectionOutline.effectColor = Gold;
            selectionOutline.effectDistance = new Vector2(3f, -3f);

            // 안쪽 이미지는 투명이라, 그래픽 알파를 따르면 테두리도 같이 사라진다.
            selectionOutline.useGraphicAlpha = false;
            view.Selection = selection.gameObject;

            string tag = view.Node.IsPassive ? "패시브" : view.Node.IsRoot ? "기본" : string.Empty;
            view.Name = CreateText(rect, "Name", view.Node.Name, view.Node.IsPassive ? 15 : 17, Color.white, TextAlignmentOptions.Center, bold: true,
                anchor: new Vector2(0.5f, 0.5f), position: new Vector2(0f, 8f), size: new Vector2(size - 8f, size - 30f), pivot: new Vector2(0.5f, 0.5f));
            view.Badge = CreateText(rect, "Badge", tag, 15, LightCyan, TextAlignmentOptions.Center, bold: true,
                anchor: new Vector2(0.5f, 0f), position: new Vector2(0f, 4f), size: new Vector2(size - 6f, 22f), pivot: new Vector2(0.5f, 0f));
            view.Name.raycastTarget = false;
            view.Badge.raycastTarget = false;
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

                view.Name.color = state == NodeState.Locked ? MutedText : Color.white;
                view.Badge.text = BadgeText(view.Node, state);
                view.Badge.color = state == NodeState.Max ? Gold : state == NodeState.Locked ? MutedText : LightCyan;

                Image selectionImage = view.Selection.GetComponent<Image>();
                view.Selection.GetComponent<Outline>().enabled = view.Node.Id == selectedId;
                selectionImage.enabled = view.Node.Id == selectedId;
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
            }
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

        #region UI factory
        private static RectTransform CreateRect(string objectName, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPosition, Vector2 sizeDelta)
            => CreateRect(objectName, parent, anchorMin, anchorMax, anchoredPosition, sizeDelta, new Vector2(0.5f, 0.5f));

        private static RectTransform CreateRect(string objectName, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPosition, Vector2 sizeDelta, Vector2 pivot)
        {
            var go = new GameObject(objectName, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = sizeDelta;
            return rect;
        }

        private static Image AddImage(Transform parent, string objectName, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size)
        {
            RectTransform rect = CreateRect(objectName, parent, anchorMin, anchorMax, position, size);
            return AddImage(rect, color);
        }

        private static Image AddImage(RectTransform rect, Color color)
        {
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            return image;
        }

        private TextMeshProUGUI CreateText(Transform parent, string objectName, string text, float fontSize, Color color, TextAlignmentOptions alignment, bool bold,
            Vector2 anchor, Vector2 position, Vector2 size, Vector2 pivot)
        {
            RectTransform rect = CreateRect(objectName, parent, anchor, anchor, position, size, pivot);
            TextMeshProUGUI label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            TMP_FontAsset font = bold ? boldFont : semiBoldFont;
            if (font != null)
            {
                label.font = font;
            }

            label.text = text;
            label.fontSize = fontSize;
            label.color = color;
            label.alignment = alignment;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.richText = true;
            label.raycastTarget = false;
            return label;
        }

        private Button CreateButton(Transform parent, string objectName, string label, Vector2 size, Action onClick, float fontSize, Vector2 anchor, Vector2 position, Vector2 pivot)
        {
            RectTransform rect = CreateRect(objectName, parent, anchor, anchor, position, size, pivot);
            Image image = AddImage(rect, new Color(0.18f, 0.24f, 0.35f, 0.95f));
            Outline outline = rect.gameObject.AddComponent<Outline>();
            outline.effectColor = WindowBorderColor;

            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => onClick());

            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(0.85f, 0.95f, 1f, 1f);
            colors.pressedColor = new Color(0.65f, 0.8f, 0.95f, 1f);
            colors.disabledColor = new Color(0.55f, 0.55f, 0.6f, 0.7f);
            button.colors = colors;

            CreateText(rect, "Label", label, fontSize, Color.white, TextAlignmentOptions.Center, bold: true,
                anchor: new Vector2(0.5f, 0.5f), position: Vector2.zero, size: new Vector2(size.x - 8f, size.y), pivot: new Vector2(0.5f, 0.5f));
            return button;
        }
        #endregion
    }
}
