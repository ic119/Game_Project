namespace GameServer.Skills
{
    public enum SkillShape
    {
        // 시전자 앞쪽으로 Length만큼 뻗는 폭 Width의 직선 범위.
        Line,

        // 시전자 앞 ForwardOffset 지점(0이면 시전자 자신)을 중심으로 한 반지름 Radius의 원.
        Circle,

        // 시전자 앞쪽 부채꼴: 반지름 Length, 전체 각도 Angle(도).
        Cone
    }

    // 스킬 트리 노드의 종류.
    public enum SkillKind
    {
        // 핫바(숫자 1~4)에 등록해 시전하는 스킬.
        Active,

        // 습득하면 항상 적용되는 능력치 보정. 시전/마나/쿨다운/판정 형태가 없다.
        Passive,

        // 빌드의 루트(나이트 슬래시, 아케인 볼트). 무기를 든 상태의 기본 공격을 대체하며 핫바에 올리지 않는다.
        Basic
    }

    public enum SkillBuild
    {
        Physical,
        Magic
    }

    // 갈래. 루트 노드와 빌드 공통 패시브는 None이다. 물리 3갈래, 마법 5갈래.
    public enum SkillBranch
    {
        None,
        OneHanded,
        TwoHanded,
        Spear,
        Fire,
        Ice,
        Wind,
        Lightning,
        Dark
    }

    // 액티브 스킬의 역할. 밸런스 기준과 중급 -> 고급 승급 조건이 역할을 따른다(기획서 "조건 수행의 종류").
    public enum SkillRole
    {
        None,
        Poke,       // 견제
        Focus,      // 단일집중
        Combo,      // 연타
        Pierce,     // 관통
        Burst,      // 폭발
        Area,       // 광역
        Channel     // 채널
    }

    // 스킬 등급. 등급마다 Lv1~10이 있다(고급 Lv10이 최대).
    public enum SkillGrade
    {
        Beginner = 1,
        Intermediate = 2,
        Advanced = 3
    }

    // 패시브 숙련도가 쌓이는 사건.
    public enum PassiveProgressEvent
    {
        // 같은 빌드의 스킬로 몬스터를 맞힌 시전.
        BuildHit,

        // 같은 갈래의 스킬로 몬스터를 맞힌 시전.
        BranchHit,

        // 피격.
        Damaged,

        // 마나 소모량 누적.
        ManaSpent
    }

    // 패시브 효과가 바꾸는 값. 모두 서버에 이미 있는 값이다(새 스탯은 만들지 않는다).
    public enum PassiveStat
    {
        MaxHp,
        Defense,
        AttackPower,
        MaxMp,
        ManaRegen,
        SkillDamage,
        SkillCooldown,
        SkillManaCost,
        SkillLength
    }

    // 효과가 걸리는 범위. 캐릭터 능력치는 Character, 스킬 보정은 패시브와 같은 빌드(Build) 또는 같은 갈래(Branch)의 스킬이다.
    public enum PassiveScope
    {
        Character,
        Build,
        Branch
    }

    // 패시브 효과 하나. Percent는 고급 Lv10에서의 최대값(%)이고, 등급/레벨별 비율은 SkillProgression.json의 곡선을 곱한다.
    // 감소 효과(쿨다운, 마나 소모)는 음수로 적는다. UnlockGrade 등급부터 적용된다(Beginner = 주 효과, Intermediate/Advanced = 부 효과).
    public class PassiveEffectDefinition
    {
        public string Stat { get; init; } = string.Empty;
        public string Scope { get; init; } = string.Empty;
        public float Percent { get; init; }
        public string UnlockGrade { get; init; } = string.Empty;

        public PassiveStat StatKind => Enum.Parse<PassiveStat>(Stat, ignoreCase: true);
        public PassiveScope ScopeKind => Enum.Parse<PassiveScope>(Scope, ignoreCase: true);
        public SkillGrade UnlockGradeKind => Enum.Parse<SkillGrade>(UnlockGrade, ignoreCase: true);
    }

    // 스킬 트리 노드 하나의 설계 데이터(Skills/SkillDefinitions.json). 서버가 권위로 판정하므로 클라이언트 값은 연출용일 뿐이다.
    // 클라이언트 스킬 UI/연출 값(아이콘, 이펙트 등)은 클라이언트가 같은 id로 따로 갖는다.
    // 여기 적는 마나/쿨다운/배율은 초급 Lv1 기준값이고, 등급/레벨에 따른 배율은 SkillProgression.json이 모든 스킬에 공통으로 준다.
    public class SkillDefinition
    {
        public string Id { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;

        // --- 트리 노드 ---
        public string Kind { get; init; } = string.Empty;
        public string Build { get; init; } = string.Empty;

        // 루트와 빌드 공통 패시브는 비운다.
        public string Branch { get; init; } = string.Empty;

        // 갈래 안의 단계 1~4. 루트와 패시브는 0.
        public int Tier { get; init; }

        // 액티브 스킬의 역할. 루트와 패시브는 비운다.
        public string Role { get; init; } = string.Empty;

        // 선행 노드 id와 그 노드가 도달해야 하는 단계(1~30, 초급 Lv1 = 1, 고급 Lv10 = 30). 루트는 둘 다 비운다.
        public string Parent { get; init; } = string.Empty;
        public int ParentMinStep { get; init; }

        // --- 시전(액티브) ---
        // WeaponKind 이름("OneHanded" 등). 이 종류의 무기를 들고 있어야 쓸 수 있다. 마법 갈래는 Wand. 루트/패시브는 비운다.
        public string WeaponType { get; init; } = string.Empty;

        // 예전 (무기, 슬롯) 경로용 숫자 키 1~4와 해금 레벨. 기존 16개만 갖고, 스킬 트리 전환이 끝나면(단계 7) 지운다.
        // 값이 있으면 SkillCatalog.UnlockLevelBySlot과 반드시 같아야 한다(로드 시 검증).
        public int Slot { get; init; }
        public int UnlockLevel { get; init; }

        public int ManaCost { get; init; }
        public float CooldownSeconds { get; init; }

        // 시전 모션 동안 다른 스킬을 쓸 수 없는 시간(초). 클라이언트의 이동/공격 잠금 시간과 맞춘다.
        public float CastLockSeconds { get; init; }

        public string Shape { get; init; } = string.Empty;
        public float Length { get; init; }
        public float Width { get; init; }
        public float Radius { get; init; }
        public float Angle { get; init; }
        public float ForwardOffset { get; init; }

        // 한 번의 타격이 주는 피해 = 공격력 x 배율에서 몬스터 방어력을 뺀 값(최소 1). 루트는 기본 공격 한 타의 배율이다.
        public float DamageMultiplier { get; init; }

        // 연타 수와 연타 간격. 첫 타격은 HitDelaySeconds 뒤에 일어난다.
        public int Hits { get; init; } = 1;
        public float HitIntervalSeconds { get; init; }
        public float HitDelaySeconds { get; init; }

        // 한 번의 타격에 맞는 최대 몬스터 수(가까운 순).
        public int MaxTargets { get; init; } = 8;

        // --- 패시브 ---
        public string ProgressEvent { get; init; } = string.Empty;
        public List<PassiveEffectDefinition> Effects { get; init; } = new();

        public SkillShape ShapeKind => Enum.Parse<SkillShape>(Shape, ignoreCase: true);
        public SkillKind KindValue => Enum.Parse<SkillKind>(Kind, ignoreCase: true);
        public SkillBuild BuildValue => Enum.Parse<SkillBuild>(Build, ignoreCase: true);
        public SkillBranch BranchValue => string.IsNullOrEmpty(Branch) ? SkillBranch.None : Enum.Parse<SkillBranch>(Branch, ignoreCase: true);
        public SkillRole RoleValue => string.IsNullOrEmpty(Role) ? SkillRole.None : Enum.Parse<SkillRole>(Role, ignoreCase: true);
        public PassiveProgressEvent ProgressEventValue => Enum.Parse<PassiveProgressEvent>(ProgressEvent, ignoreCase: true);

        // 숙련도 요구량 곡선에 쓰는 티어. 루트(0)는 1티어 곡선을 쓴다.
        public int ProgressTier => Math.Max(1, Tier);

        // 한 시전이 한 대상에게 주는 총 배율(배율 x 타수).
        public float TotalMultiplier => DamageMultiplier * Hits;

        // 마지막 타격이 시전 시작 후 몇 초에 일어나는지.
        public float LastHitSeconds => HitDelaySeconds + (Hits - 1) * HitIntervalSeconds;
    }
}
