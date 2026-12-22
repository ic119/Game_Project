using System.Collections.Generic;

namespace Incheol.Utils
{
    // 스킬 트리 UI가 그리는 노드(액티브/패시브/루트)의 설계 값. 서버 Skills/SkillDefinitions.json에서 SkillTreeTable.Generated.cs로 생성한다
    // (Tools/Generate-SkillTreeTable.ps1). SkillTable은 시전/이펙트용 값만 갖지만 이 표는 트리 모양(선행, 단계, 갈래)과 설명 값을 모두 갖는다.
    // 습득/등급/레벨 같은 캐릭터별 상태는 서버가 알려 주는 PlayerSkillState에 있다. Unity 의존이 없어 서버 테스트 프로젝트가 그대로 링크한다.
    public static partial class SkillTreeTable
    {
        public const string KindActive = "Active";
        public const string KindPassive = "Passive";
        public const string KindBasic = "Basic";
        public const string BuildPhysical = "Physical";
        public const string BuildMagic = "Magic";

        // 패시브 효과 하나. Percent는 고급 Lv10에서의 최대값(%)이고, UnlockGrade(1 초급, 2 중급, 3 고급)부터 적용된다.
        public readonly struct Effect
        {
            public Effect(string stat, string scope, float percent, int unlockGrade)
            {
                Stat = stat;
                Scope = scope;
                Percent = percent;
                UnlockGrade = unlockGrade;
            }

            public string Stat { get; }
            public string Scope { get; }
            public float Percent { get; }
            public int UnlockGrade { get; }
        }

        public readonly struct Node
        {
            public Node(string id, string name, string kind, string build, string branch, int tier, string role, string parent, int parentMinStep,
                int weaponIndex, int manaCost, float cooldownSeconds, float damageMultiplier, int hits, int maxTargets, string shape, Effect[] effects)
            {
                Id = id;
                Name = name;
                Kind = kind;
                Build = build;
                Branch = branch;
                Tier = tier;
                Role = role;
                Parent = parent;
                ParentMinStep = parentMinStep;
                WeaponIndex = weaponIndex;
                ManaCost = manaCost;
                CooldownSeconds = cooldownSeconds;
                DamageMultiplier = damageMultiplier;
                Hits = hits;
                MaxTargets = maxTargets;
                Shape = shape;
                Effects = effects;
            }

            public string Id { get; }
            public string Name { get; }
            public string Kind { get; }
            public string Build { get; }

            // 루트와 빌드 공통 패시브는 빈 문자열.
            public string Branch { get; }

            // 갈래 안의 단계 1~4. 루트와 패시브는 0.
            public int Tier { get; }
            public string Role { get; }

            // 선행 노드 id와 그 노드가 도달해야 하는 단계(1~30). 루트는 비어 있다.
            public string Parent { get; }
            public int ParentMinStep { get; }

            // WeaponType 정수 값(OneHanded 1, TwoHanded 2, Wand 4, Spear 5). 루트/패시브는 0.
            public int WeaponIndex { get; }

            // 초급 Lv1 기준 값. 한 번의 시전이 한 대상에게 주는 총 배율은 DamageMultiplier x Hits다.
            public int ManaCost { get; }
            public float CooldownSeconds { get; }
            public float DamageMultiplier { get; }
            public int Hits { get; }
            public int MaxTargets { get; }
            public string Shape { get; }
            public IReadOnlyList<Effect> Effects { get; }

            public bool IsActive => Kind == KindActive;
            public bool IsPassive => Kind == KindPassive;
            public bool IsRoot => Kind == KindBasic;
            public float TotalMultiplier => DamageMultiplier * Hits;
        }

        private static readonly Effect[] NoEffects = new Effect[0];
        private static Dictionary<string, int> indexById;

        public static IReadOnlyList<Node> All => Nodes;

        public static bool TryGet(string id, out Node node)
        {
            if (indexById == null)
            {
                var map = new Dictionary<string, int>(Nodes.Length);
                for (int i = 0; i < Nodes.Length; i++)
                {
                    map[Nodes[i].Id] = i;
                }

                indexById = map;
            }

            if (!string.IsNullOrEmpty(id) && indexById.TryGetValue(id, out int index))
            {
                node = Nodes[index];
                return true;
            }

            node = default;
            return false;
        }

        // 한 빌드의 루트 노드.
        public static bool TryGetRoot(string build, out Node root)
        {
            foreach (Node node in Nodes)
            {
                if (node.IsRoot && node.Build == build)
                {
                    root = node;
                    return true;
                }
            }

            root = default;
            return false;
        }

        // 선행 노드가 id인 노드들(트리의 자식).
        public static List<Node> ChildrenOf(string id)
        {
            var children = new List<Node>();
            foreach (Node node in Nodes)
            {
                if (node.Parent == id)
                {
                    children.Add(node);
                }
            }

            return children;
        }

        // 한 빌드의 갈래 이름들(JSON 등장 순서). 빌드 공통 노드(갈래 빈 문자열)는 넣지 않는다.
        public static List<string> BranchesOf(string build)
        {
            var branches = new List<string>();
            foreach (Node node in Nodes)
            {
                if (node.Build == build && !string.IsNullOrEmpty(node.Branch) && !branches.Contains(node.Branch))
                {
                    branches.Add(node.Branch);
                }
            }

            return branches;
        }

        // 이 노드를 습득할 수 있는지(서버 PlayerSkillBook의 선행 조건과 같다): 루트는 항상, 나머지는 선행 노드가 습득돼 있고 요구 단계 이상이어야 한다.
        public static bool IsUnlocked(Node node, PlayerSkillState state)
        {
            if (node.IsRoot)
            {
                return true;
            }

            return state != null
                && state.TryGetProgress(node.Parent, out PlayerSkillState.Progress parent)
                && parent.Step >= node.ParentMinStep;
        }
    }
}
