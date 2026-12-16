using GameServer.Logging;
using Microsoft.Extensions.Logging;
using Shared;
using System.Text.Json;

namespace GameServer.Skills
{
    // 검증을 통과한 스킬 노드 목록. 키는 스킬 id이고, 예전 (무기 종류, 슬롯) 경로용 색인을 함께 갖는다(단계 7에서 제거).
    public sealed class SkillCatalogData
    {
        public SkillCatalogData(IReadOnlyDictionary<string, SkillDefinition> byId, IReadOnlyDictionary<(WeaponKind Weapon, int Slot), SkillDefinition> bySlot)
        {
            ById = byId;
            BySlot = bySlot;
        }

        public IReadOnlyDictionary<string, SkillDefinition> ById { get; }
        public IReadOnlyDictionary<(WeaponKind Weapon, int Slot), SkillDefinition> BySlot { get; }
    }

    // Skills/SkillDefinitions.json(배열)을 부팅 시 한 번 로드하고 검증한다. 오타/범위를 벗어난 값/트리 구조 오류/밸런스 위반은
    // 서버 시작 시 바로 거부한다(다른 *Catalog와 같은 방식). 키는 스킬 id다.
    public static class SkillCatalog
    {
        private static readonly ILogger Log = GameLog.For("GameServer.Skills.SkillCatalog");

        private const string SkillsDirectoryName = "Skills";
        private const string SkillDefinitionsFileName = "SkillDefinitions.json";

        public const int SlotCount = 4;

        // 갈래 안의 단계 범위와 노드 단계(초급 Lv1 = 1 ~ 고급 Lv10 = 30) 범위.
        public const int MaxTier = 4;
        public const int MaxStep = 30;

        // 쿨다운당 총 배율(배율 x 타수 / 쿨다운)의 허용 범위. 모든 액티브 스킬이 이 안에 들어야 한다(기획서 "밸런스 공식").
        public const float MinTotalMultiplierPerCooldown = 0.25f;
        public const float MaxTotalMultiplierPerCooldown = 0.60f;

        // 부동소수 비교 여유.
        private const float Epsilon = 0.0001f;

        // 슬롯 -> 해금 레벨. 예전 (무기, 슬롯) 경로 전용이며 스킬 트리 전환이 끝나면(단계 7) 지운다. 클라이언트 UI도 같은 값을 쓴다.
        public static readonly IReadOnlyDictionary<int, int> UnlockLevelBySlot = new Dictionary<int, int>
        {
            [1] = 3,
            [2] = 6,
            [3] = 9,
            [4] = 12
        };

        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
        private static readonly object InitLock = new();

        private static SkillCatalogData? _data;

        // 테스트(xUnit)가 병렬로 돌므로 ItemCatalog와 같이 락으로 한 번만 로드한다.
        public static void EnsureLoaded()
        {
            if (_data != null)
            {
                return;
            }

            lock (InitLock)
            {
                if (_data != null)
                {
                    return;
                }

                string path = Path.Combine(AppContext.BaseDirectory, SkillsDirectoryName, SkillDefinitionsFileName);
                if (!File.Exists(path))
                {
                    Log.LogWarning("스킬 정의 파일이 없습니다({Path}) - 액티브 스킬을 쓸 수 없습니다.", path);
                    _data = new SkillCatalogData(new Dictionary<string, SkillDefinition>(), new Dictionary<(WeaponKind Weapon, int Slot), SkillDefinition>());
                    return;
                }

                List<SkillDefinition> definitions;
                try
                {
                    definitions = JsonSerializer.Deserialize<List<SkillDefinition>>(File.ReadAllText(path), JsonOptions) ?? new List<SkillDefinition>();
                }
                catch (Exception exception)
                {
                    throw new InvalidOperationException($"스킬 정의 파일 파싱 실패 : {path}", exception);
                }

                SkillCatalogData data = Build(definitions);
                _data = data;
                Log.LogInformation("스킬 정의 로드 완료 : {Count}종", data.ById.Count);
            }
        }

        // 검증 로직을 테스트에서 따로 부를 수 있게 공개한다. 잘못된 항목이 있으면 InvalidOperationException.
        public static SkillCatalogData Build(IEnumerable<SkillDefinition> definitions)
        {
            var byId = new Dictionary<string, SkillDefinition>();
            var bySlot = new Dictionary<(WeaponKind Weapon, int Slot), SkillDefinition>();

            foreach (SkillDefinition skill in definitions)
            {
                string label = string.IsNullOrEmpty(skill.Id) ? "(id 없음)" : skill.Id;
                void Require(bool condition, string message) => RequireFor(label, condition, message);

                Require(!string.IsNullOrEmpty(skill.Id), "Id가 비어 있습니다.");
                Require(!string.IsNullOrWhiteSpace(skill.Name), "Name이 비어 있습니다.");
                Require(byId.TryAdd(skill.Id, skill), "Id가 중복됩니다.");

                Require(TryParseEnum(skill.Kind, out SkillKind kind), $"Kind '{skill.Kind}'을(를) 알 수 없습니다.");
                Require(TryParseEnum(skill.Build, out SkillBuild build), $"Build '{skill.Build}'을(를) 알 수 없습니다.");
                Require(string.IsNullOrEmpty(skill.Branch) || TryParseEnum(skill.Branch, out SkillBranch _), $"Branch '{skill.Branch}'을(를) 알 수 없습니다.");
                Require(string.IsNullOrEmpty(skill.Role) || TryParseEnum(skill.Role, out SkillRole _), $"Role '{skill.Role}'을(를) 알 수 없습니다.");
                Require(skill.BranchValue == SkillBranch.None || BuildOf(skill.BranchValue) == build, $"갈래 {skill.BranchValue}은(는) {build} 빌드가 아닙니다.");

                bool hasParent = !string.IsNullOrEmpty(skill.Parent);
                Require(hasParent ? skill.ParentMinStep is >= 1 and <= MaxStep : skill.ParentMinStep == 0,
                    $"ParentMinStep은 선행 노드가 있으면 1~{MaxStep}, 없으면 0이어야 합니다.");

                switch (kind)
                {
                    case SkillKind.Basic:
                        ValidateBasic(skill, Require);
                        break;
                    case SkillKind.Active:
                        ValidateActive(skill, Require);
                        if (skill.Slot != 0)
                        {
                            WeaponKind weapon = Enum.Parse<WeaponKind>(skill.WeaponType, ignoreCase: true);
                            Require(bySlot.TryAdd((weapon, skill.Slot), skill), $"{weapon} 슬롯 {skill.Slot}이 중복됩니다.");
                        }
                        break;
                    case SkillKind.Passive:
                        ValidatePassive(skill, Require);
                        break;
                }
            }

            ValidateTree(byId);
            return new SkillCatalogData(byId, bySlot);
        }

        // 루트 노드: 기본 공격을 대체하는 배율만 갖는다(시전/판정 필드 없음).
        private static void ValidateBasic(SkillDefinition skill, Action<bool, string> require)
        {
            require(skill.BranchValue == SkillBranch.None && skill.Tier == 0 && skill.RoleValue == SkillRole.None, "루트는 Branch/Role이 비어 있고 Tier가 0이어야 합니다.");
            require(string.IsNullOrEmpty(skill.Parent), "루트는 선행 노드를 가질 수 없습니다.");
            require(string.IsNullOrEmpty(skill.WeaponType), "루트는 WeaponType을 갖지 않습니다(빌드로 무기를 정한다).");
            require(skill.DamageMultiplier > 0f, "DamageMultiplier는 0보다 커야 합니다.");
            require(skill.Slot == 0 && skill.UnlockLevel == 0 && skill.ManaCost == 0 && skill.CooldownSeconds == 0f && string.IsNullOrEmpty(skill.Shape),
                "루트는 슬롯/해금 레벨/마나/쿨다운/판정 형태를 갖지 않습니다.");
            require(string.IsNullOrEmpty(skill.ProgressEvent) && skill.Effects.Count == 0, "루트는 패시브 필드를 갖지 않습니다.");
        }

        private static void ValidateActive(SkillDefinition skill, Action<bool, string> require)
        {
            SkillBranch branch = skill.BranchValue;
            require(branch != SkillBranch.None, "액티브 스킬은 Branch가 필요합니다.");
            require(skill.Tier is >= 1 and <= MaxTier, $"Tier는 1~{MaxTier}여야 합니다.");
            require(skill.RoleValue != SkillRole.None, "액티브 스킬은 Role이 필요합니다.");
            require(!string.IsNullOrEmpty(skill.Parent), "액티브 스킬은 선행 노드가 필요합니다.");

            bool weaponOk = TryParseEnum(skill.WeaponType, out WeaponKind weapon) && weapon != WeaponKind.None;
            require(weaponOk, $"WeaponType '{skill.WeaponType}'을(를) 알 수 없습니다.");
            require(weapon == WeaponOf(branch), $"{branch} 갈래 스킬의 WeaponType은 {WeaponOf(branch)}여야 합니다.");

            if (skill.Slot != 0)
            {
                bool slotOk = UnlockLevelBySlot.TryGetValue(skill.Slot, out int unlockLevel);
                require(slotOk, $"Slot은 1~{SlotCount}여야 합니다.");
                require(skill.UnlockLevel == unlockLevel, $"UnlockLevel은 슬롯 {skill.Slot}의 해금 레벨 {unlockLevel}이어야 합니다.");
            }
            else
            {
                require(skill.UnlockLevel == 0, "슬롯이 없는 스킬은 UnlockLevel을 갖지 않습니다.");
            }

            require(skill.ManaCost > 0, "ManaCost는 0보다 커야 합니다.");
            require(skill.CooldownSeconds > 0f, "CooldownSeconds는 0보다 커야 합니다.");
            require(skill.CastLockSeconds >= 0f, "CastLockSeconds는 0 이상이어야 합니다.");
            require(skill.DamageMultiplier > 0f, "DamageMultiplier는 0보다 커야 합니다.");
            require(skill.Hits is >= 1 and <= 10, "Hits는 1~10이어야 합니다.");
            require(skill.HitDelaySeconds >= 0f && skill.HitIntervalSeconds >= 0f, "HitDelaySeconds/HitIntervalSeconds는 0 이상이어야 합니다.");
            require(skill.Hits == 1 || skill.HitIntervalSeconds > 0f, "연타(Hits>1)는 HitIntervalSeconds가 필요합니다.");
            require(skill.MaxTargets >= 1, "MaxTargets는 1 이상이어야 합니다.");
            require(string.IsNullOrEmpty(skill.ProgressEvent) && skill.Effects.Count == 0, "액티브 스킬은 패시브 필드를 갖지 않습니다.");

            bool shapeOk = TryParseEnum(skill.Shape, out SkillShape shape);
            require(shapeOk, $"Shape '{skill.Shape}'을(를) 알 수 없습니다.");

            switch (shape)
            {
                case SkillShape.Line:
                    require(skill.Length > 0f && skill.Width > 0f, "Line은 Length와 Width가 0보다 커야 합니다.");
                    break;
                case SkillShape.Circle:
                    require(skill.Radius > 0f && skill.ForwardOffset >= 0f, "Circle은 Radius가 0보다 크고 ForwardOffset이 0 이상이어야 합니다.");
                    break;
                case SkillShape.Cone:
                    require(skill.Length > 0f && skill.Angle is > 0f and <= 360f, "Cone은 Length가 0보다 크고 Angle이 0~360도여야 합니다.");
                    break;
            }

            // 밸런스: 쿨다운당 총 배율이 허용 범위 안.
            float perCooldown = skill.TotalMultiplier / skill.CooldownSeconds;
            require(perCooldown >= MinTotalMultiplierPerCooldown - Epsilon && perCooldown <= MaxTotalMultiplierPerCooldown + Epsilon,
                $"쿨다운당 총 배율 {perCooldown:0.###}이(가) {MinTotalMultiplierPerCooldown}~{MaxTotalMultiplierPerCooldown} 밖입니다.");

            // 타격 시각: 모든 타격이 시전 잠금 안에 끝나야 한다. 잠금이 풀린 뒤의 새 시전은 이 시전의 남은 타격을 취소하므로
            // (ClientSession.RunSkillHitsAsync, GameRoom.IsCastCurrent) 잠금보다 늦은 타격은 사라질 수 있다.
            require(skill.LastHitSeconds <= skill.CastLockSeconds + Epsilon,
                $"마지막 타격({skill.LastHitSeconds:0.###}s)이 시전 잠금({skill.CastLockSeconds:0.###}s)보다 늦습니다.");
        }

        private static void ValidatePassive(SkillDefinition skill, Action<bool, string> require)
        {
            require(skill.Tier == 0 && skill.RoleValue == SkillRole.None, "패시브는 Tier가 0이고 Role이 비어 있어야 합니다.");
            require(!string.IsNullOrEmpty(skill.Parent), "패시브는 선행 노드가 필요합니다.");
            require(string.IsNullOrEmpty(skill.WeaponType) && skill.Slot == 0 && skill.UnlockLevel == 0, "패시브는 WeaponType/슬롯/해금 레벨을 갖지 않습니다.");
            require(skill.ManaCost == 0 && skill.CooldownSeconds == 0f && skill.CastLockSeconds == 0f && string.IsNullOrEmpty(skill.Shape) && skill.DamageMultiplier == 0f,
                "패시브는 마나/쿨다운/시전 잠금/판정 형태/배율을 갖지 않습니다.");

            require(TryParseEnum(skill.ProgressEvent, out PassiveProgressEvent progressEvent), $"ProgressEvent '{skill.ProgressEvent}'을(를) 알 수 없습니다.");
            bool hasBranch = skill.BranchValue != SkillBranch.None;
            if (progressEvent == PassiveProgressEvent.BranchHit)
            {
                require(hasBranch, "BranchHit 패시브는 Branch가 필요합니다.");
            }
            else if (progressEvent == PassiveProgressEvent.BuildHit)
            {
                require(!hasBranch, "BuildHit 패시브는 빌드 공통(Branch 없음)이어야 합니다.");
            }

            require(skill.Effects.Count > 0, "패시브는 효과가 하나 이상 필요합니다.");
            var grades = new HashSet<SkillGrade>();
            foreach (PassiveEffectDefinition effect in skill.Effects)
            {
                require(TryParseEnum(effect.Stat, out PassiveStat stat), $"효과 Stat '{effect.Stat}'을(를) 알 수 없습니다.");
                require(TryParseEnum(effect.Scope, out PassiveScope scope), $"효과 Scope '{effect.Scope}'을(를) 알 수 없습니다.");
                require(TryParseEnum(effect.UnlockGrade, out SkillGrade grade), $"효과 UnlockGrade '{effect.UnlockGrade}'을(를) 알 수 없습니다.");
                require(grades.Add(grade), $"{grade} 등급 효과가 중복됩니다(등급마다 효과 하나).");

                bool isSkillStat = stat is PassiveStat.SkillDamage or PassiveStat.SkillCooldown or PassiveStat.SkillManaCost or PassiveStat.SkillLength;
                require(isSkillStat ? scope != PassiveScope.Character : scope == PassiveScope.Character,
                    $"{stat}의 Scope가 맞지 않습니다(스킬 보정은 Build/Branch, 캐릭터 능력치는 Character).");
                require(scope != PassiveScope.Branch || hasBranch, "Branch 범위 효과는 갈래 패시브에만 쓸 수 있습니다.");

                bool isReduction = stat is PassiveStat.SkillCooldown or PassiveStat.SkillManaCost;
                require(isReduction ? effect.Percent is < 0f and > -100f : effect.Percent > 0f,
                    $"{stat} 효과의 Percent 부호가 맞지 않습니다(감소 효과는 음수).");
            }

            require(grades.Contains(SkillGrade.Beginner), "초급부터 적용되는 주 효과(UnlockGrade Beginner)가 필요합니다.");
        }

        // 노드 사이의 관계: 선행 노드 존재, 빌드/갈래/단계 연속성, 루트 수, 순환 없음.
        private static void ValidateTree(IReadOnlyDictionary<string, SkillDefinition> byId)
        {
            foreach (SkillBuild build in Enum.GetValues<SkillBuild>())
            {
                int roots = byId.Values.Count(s => s.KindValue == SkillKind.Basic && s.BuildValue == build);
                if (byId.Count > 0 && roots != 1 && byId.Values.Any(s => s.BuildValue == build))
                {
                    throw new InvalidOperationException($"스킬 정의 오류: {build} 빌드의 루트(Kind Basic)는 정확히 1개여야 합니다(현재 {roots}개).");
                }
            }

            foreach (SkillDefinition skill in byId.Values)
            {
                if (skill.KindValue == SkillKind.Basic)
                {
                    continue;
                }

                void Require(bool condition, string message) => RequireFor(skill.Id, condition, message);

                Require(byId.TryGetValue(skill.Parent, out SkillDefinition? parent), $"선행 노드 '{skill.Parent}'이(가) 없습니다.");
                Require(parent!.BuildValue == skill.BuildValue, $"선행 노드 '{parent.Id}'의 빌드가 다릅니다.");

                if (skill.KindValue == SkillKind.Active)
                {
                    if (skill.Tier == 1)
                    {
                        Require(parent.KindValue == SkillKind.Basic, "1단계 스킬의 선행 노드는 루트여야 합니다.");
                    }
                    else
                    {
                        Require(parent.KindValue == SkillKind.Active && parent.BranchValue == skill.BranchValue && parent.Tier == skill.Tier - 1,
                            $"{skill.Tier}단계 스킬의 선행 노드는 같은 갈래의 {skill.Tier - 1}단계 액티브여야 합니다('{parent.Id}'는 {parent.BranchValue} {parent.Tier}단계).");
                    }
                }
                else
                {
                    // 갈래 패시브는 같은 갈래의 노드에, 빌드 공통 패시브는 루트나 다른 공통 패시브에 붙는다.
                    Require(parent.BranchValue == skill.BranchValue, $"선행 노드 '{parent.Id}'의 갈래가 다릅니다.");
                }
            }

            // 순환: 선행을 따라 올라가 루트에 닿아야 한다(노드 수보다 많이 올라가면 순환).
            foreach (SkillDefinition skill in byId.Values)
            {
                SkillDefinition current = skill;
                for (int depth = 0; current.KindValue != SkillKind.Basic; depth++)
                {
                    RequireFor(skill.Id, depth <= byId.Count, "선행 노드가 순환합니다.");
                    current = byId[current.Parent];
                }
            }
        }

        // 갈래 -> 빌드. 물리 3갈래 외에는 마법이다.
        public static SkillBuild BuildOf(SkillBranch branch)
            => branch is SkillBranch.OneHanded or SkillBranch.TwoHanded or SkillBranch.Spear ? SkillBuild.Physical : SkillBuild.Magic;

        // 갈래 스킬을 쓰는 데 필요한 무기 종류. 마법 갈래는 모두 완드다.
        public static WeaponKind WeaponOf(SkillBranch branch) => branch switch
        {
            SkillBranch.OneHanded => WeaponKind.OneHanded,
            SkillBranch.TwoHanded => WeaponKind.TwoHanded,
            SkillBranch.Spear => WeaponKind.Spear,
            SkillBranch.None => WeaponKind.None,
            _ => WeaponKind.Wand
        };

        private static bool TryParseEnum<T>(string value, out T result) where T : struct, Enum
            => Enum.TryParse(value, ignoreCase: true, out result) && Enum.IsDefined(result) && !int.TryParse(value, out _);

        private static void RequireFor(string label, bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException($"스킬 정의 오류 '{label}': {message}");
            }
        }

        // 예전 (무기 종류, 슬롯) 경로. 스킬 트리 전환이 끝나면(단계 7) 지운다.
        public static bool TryGet(WeaponKind weapon, int slot, out SkillDefinition skill)
        {
            EnsureLoaded();
            return _data!.BySlot.TryGetValue((weapon, slot), out skill!);
        }

        public static bool TryGet(string id, out SkillDefinition skill)
        {
            EnsureLoaded();
            return _data!.ById.TryGetValue(id, out skill!);
        }

        // 빌드 루트(Kind Basic). 로드 검증이 빌드마다 정확히 하나를 보장한다.
        public static bool TryGetRoot(SkillBuild build, out SkillDefinition root)
        {
            EnsureLoaded();
            root = _data!.ById.Values.FirstOrDefault(s => s.KindValue == SkillKind.Basic && s.BuildValue == build)!;
            return root is not null;
        }

        // 모든 노드(루트, 액티브, 패시브).
        public static IEnumerable<SkillDefinition> All()
        {
            EnsureLoaded();
            return _data!.ById.Values;
        }

        // 예전 (무기, 슬롯) 경로로 시전되는 스킬(기존 16개).
        public static IEnumerable<SkillDefinition> SlotSkills()
        {
            EnsureLoaded();
            return _data!.BySlot.Values;
        }
    }
}
