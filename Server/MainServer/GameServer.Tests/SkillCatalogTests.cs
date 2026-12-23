using GameServer.Items;
using GameServer.Skills;
using Shared;

namespace GameServer.Tests;

// 실제 Skills/SkillDefinitions.json(서버가 쓰는 파일 그대로)과 로드 검증 규칙(노드 필드, 트리 구조, 밸런스)을 확인한다.
public class SkillCatalogTests
{
    private static SkillDefinition Root(string build = "Physical", string id = "root") => new()
    {
        Id = id,
        Name = id,
        Kind = "Basic",
        Build = build,
        DamageMultiplier = 1f
    };

    // 한손검 갈래의 유효한 액티브(쿨다운당 총 배율 1.5 / 5 = 0.3).
    private static SkillDefinition Active(string id = "s1", int tier = 1, string parent = "root", int slot = 0, int unlockLevel = 0, string shape = "Line") => new()
    {
        Id = id,
        Name = id,
        Kind = "Active",
        Build = "Physical",
        Branch = "OneHanded",
        Tier = tier,
        Role = "Poke",
        Parent = parent,
        ParentMinStep = 3,
        WeaponType = "OneHanded",
        Slot = slot,
        UnlockLevel = unlockLevel,
        ManaCost = 10,
        CooldownSeconds = 5,
        CastLockSeconds = 0.5f,
        Shape = shape,
        Length = 3,
        Width = 1,
        Radius = 2,
        Angle = 90,
        DamageMultiplier = 1.5f,
        HitDelaySeconds = 0.2f
    };

    private static SkillDefinition Passive(string id = "p1", string parent = "root", string branch = "", string progressEvent = "BuildHit", params PassiveEffectDefinition[] effects) => new()
    {
        Id = id,
        Name = id,
        Kind = "Passive",
        Build = "Physical",
        Branch = branch,
        Parent = parent,
        ParentMinStep = 3,
        ProgressEvent = progressEvent,
        Effects = effects.Length > 0 ? effects.ToList() : new List<PassiveEffectDefinition> { Effect("MaxHp", "Character", 20, "Beginner") }
    };

    private static PassiveEffectDefinition Effect(string stat, string scope, float percent, string unlockGrade) => new()
    {
        Stat = stat,
        Scope = scope,
        Percent = percent,
        UnlockGrade = unlockGrade
    };

    private static void AssertRejected(string expectedMessagePart, params SkillDefinition[] definitions)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => SkillCatalog.Build(definitions));
        Assert.Contains(expectedMessagePart, exception.Message);
    }

    // --- 실제 데이터 ---

    [Theory]
    [InlineData(WeaponKind.OneHanded)]
    [InlineData(WeaponKind.TwoHanded)]
    [InlineData(WeaponKind.Wand)]
    [InlineData(WeaponKind.Spear)]
    public void RealCatalog_EveryWeaponHasFourSkillsUnlockingAtLevels3_6_9_12(WeaponKind weapon)
    {
        int[] expectedLevels = { 3, 6, 9, 12 };

        for (int slot = 1; slot <= 4; slot++)
        {
            Assert.True(SkillCatalog.TryGet(weapon, slot, out SkillDefinition skill), $"{weapon} 슬롯 {slot} 없음");
            Assert.Equal(expectedLevels[slot - 1], skill.UnlockLevel);
        }
    }

    [Theory]
    [InlineData(WeaponKind.OneHanded)]
    [InlineData(WeaponKind.TwoHanded)]
    [InlineData(WeaponKind.Wand)]
    [InlineData(WeaponKind.Spear)]
    public void RealCatalog_ManaCostAndCooldownGrowWithSlot(WeaponKind weapon)
    {
        var skills = Enumerable.Range(1, 4)
            .Select(slot => { SkillCatalog.TryGet(weapon, slot, out SkillDefinition s); return s; })
            .ToList();

        for (int i = 1; i < skills.Count; i++)
        {
            Assert.True(skills[i].ManaCost > skills[i - 1].ManaCost, $"{weapon} 슬롯 {i + 1} 마나");
            Assert.True(skills[i].CooldownSeconds > skills[i - 1].CooldownSeconds, $"{weapon} 슬롯 {i + 1} 쿨다운");
        }
    }

    [Fact]
    public void RealCatalog_SlotPathKeepsSixteenSkills_AndNoWeaponCanCast()
    {
        Assert.Equal(16, SkillCatalog.SlotSkills().Count());
        Assert.False(SkillCatalog.TryGet(WeaponKind.None, 1, out _));
    }

    [Fact]
    public void RealCatalog_HasBothRoots_AndIdLookupFindsEveryNode()
    {
        Assert.True(SkillCatalog.TryGet("knight_slash", out SkillDefinition knight));
        Assert.Equal(SkillKind.Basic, knight.KindValue);
        Assert.Equal(SkillBuild.Physical, knight.BuildValue);

        Assert.True(SkillCatalog.TryGet("arcane_bolt", out SkillDefinition arcane));
        Assert.Equal(SkillKind.Basic, arcane.KindValue);
        Assert.Equal(SkillBuild.Magic, arcane.BuildValue);

        foreach (SkillDefinition skill in SkillCatalog.All())
        {
            Assert.True(SkillCatalog.TryGet(skill.Id, out SkillDefinition found));
            Assert.Same(skill, found);
        }

        Assert.False(SkillCatalog.TryGet("no_such_skill", out _));
    }

    // 기존 16개의 새 이름(기획서 갈래별 표). id는 바뀌지 않았다.
    [Theory]
    [InlineData("ohs_pierce", "스위프트 피어스")]
    [InlineData("ohs_whirlwind", "블레이드 사이클론")]
    [InlineData("ohs_leap_slam", "스카이폴 스트라이크")]
    [InlineData("ohs_sword_wave", "스텔라 엣지")]
    [InlineData("ths_smash", "타이탄 스매시")]
    [InlineData("ths_great_spin", "워윈드 스핀")]
    [InlineData("ths_earth_cleave", "레이라인 클리브")]
    [InlineData("ths_fury_strike", "버서커 레이지")]
    [InlineData("spear_flurry", "랜서 플러리")]
    [InlineData("spear_charge", "크루세이더 차지")]
    [InlineData("spear_throw", "썬더 재블린")]
    [InlineData("spear_ascension", "드래곤 어센트")]
    [InlineData("wand_fireball", "파이어볼")]
    [InlineData("wand_frost_nova", "프로스트 노바")]
    [InlineData("wand_lightning", "디바인 라이트닝")]
    [InlineData("wand_meteor", "메테오 스트라이크")]
    public void RealCatalog_ExistingSkillsHaveNewNames(string id, string name)
    {
        Assert.True(SkillCatalog.TryGet(id, out SkillDefinition skill));
        Assert.Equal(name, skill.Name);
    }

    [Fact]
    public void RealCatalog_DivineLightningIsLightningTier3()
    {
        Assert.True(SkillCatalog.TryGet("wand_lightning", out SkillDefinition skill));
        Assert.Equal(SkillBranch.Lightning, skill.BranchValue);
        Assert.Equal(3, skill.Tier);
    }

    [Fact]
    public void RealCatalog_MagicActivesNeedWand_PhysicalActivesNeedTheirBranchWeapon()
    {
        foreach (SkillDefinition skill in SkillCatalog.All().Where(s => s.KindValue == SkillKind.Active))
        {
            var weapon = Enum.Parse<WeaponKind>(skill.WeaponType, ignoreCase: true);
            if (skill.BuildValue == SkillBuild.Magic)
            {
                Assert.Equal(WeaponKind.Wand, weapon);
            }
            else
            {
                Assert.NotEqual(WeaponKind.Wand, weapon);
            }
        }
    }

    [Fact]
    public void RealCatalog_SpearFlurryIsThreeHitsTotaling300Percent()
    {
        Assert.True(SkillCatalog.TryGet(WeaponKind.Spear, 1, out SkillDefinition flurry));

        Assert.Equal(3, flurry.Hits);
        Assert.True(flurry.HitIntervalSeconds > 0f);
        Assert.Equal(3.0f, flurry.TotalMultiplier, 2);
    }

    [Fact]
    public void RealCatalog_EveryActiveIsWithinBalanceRules()
    {
        foreach (SkillDefinition skill in SkillCatalog.All().Where(s => s.KindValue == SkillKind.Active))
        {
            float perCooldown = skill.TotalMultiplier / skill.CooldownSeconds;
            Assert.InRange(perCooldown, SkillCatalog.MinTotalMultiplierPerCooldown - 0.0001f, SkillCatalog.MaxTotalMultiplierPerCooldown + 0.0001f);

            // 마지막 타격이 시전 잠금이 풀린 뒤에 일어나면, 그 사이 새 시전(CastSerial 증가)이 남은 타격을 무효로 만들 수 있다.
            Assert.True(skill.LastHitSeconds <= skill.CastLockSeconds + 0.0001f,
                $"{skill.Id}: 마지막 타격({skill.LastHitSeconds}s)이 시전 잠금({skill.CastLockSeconds}s)보다 늦음");
        }
    }

    // 한손검 갈래 14개(기획서 "물리 갈래별 스킬"): id, 이름, 단계, 선행, 총 배율, 쿨다운, 마나, 최대 대상.
    [Theory]
    [InlineData("ohs_pierce", "스위프트 피어스", 1, "knight_slash", 2.5f, 5f, 8, 8)]
    [InlineData("ohs_twin_slash", "트윈 슬래시", 1, "knight_slash", 1.7f, 4f, 6, 4)]
    [InlineData("ohs_crescent_cut", "크레센트 컷", 1, "knight_slash", 1.2f, 4.5f, 7, 6)]
    [InlineData("ohs_whirlwind", "블레이드 사이클론", 2, "ohs_pierce", 2.1f, 8f, 13, 8)]
    [InlineData("ohs_trinity_flurry", "트리니티 플러리", 2, "ohs_twin_slash", 3.15f, 7f, 11, 5)]
    [InlineData("ohs_shadow_ambush", "섀도 앰부시", 2, "ohs_pierce", 3.15f, 7f, 11, 1)]
    [InlineData("ohs_shock_breaker", "쇼크 브레이커", 2, "ohs_crescent_cut", 2.7f, 9f, 14, 4)]
    [InlineData("ohs_leap_slam", "스카이폴 스트라이크", 3, "ohs_whirlwind", 3.5f, 12f, 18, 8)]
    [InlineData("ohs_triple_sting", "트리플 스팅", 3, "ohs_shadow_ambush", 5.1f, 11f, 16, 2)]
    [InlineData("ohs_moonlight_wave", "문라이트 웨이브", 3, "ohs_trinity_flurry", 4.2f, 12f, 18, 8)]
    [InlineData("ohs_petal_storm", "페탈 스톰", 3, "ohs_shock_breaker", 3.85f, 13f, 20, 10)]
    [InlineData("ohs_sword_wave", "스텔라 엣지", 4, "ohs_leap_slam", 5.0f, 20f, 25, 8)]
    [InlineData("ohs_rose_tempest", "로즈 템페스트", 4, "ohs_triple_sting", 5.75f, 18f, 23, 8)]
    [InlineData("ohs_excalibur", "엑스칼리버", 4, "ohs_moonlight_wave", 9.0f, 16f, 20, 1)]
    public void RealCatalog_OneHandedBranchMatchesDesignTable(string id, string name, int tier, string parent, float totalMultiplier, float cooldown, int mana, int maxTargets)
    {
        Assert.True(SkillCatalog.TryGet(id, out SkillDefinition skill), id);
        Assert.Equal(name, skill.Name);
        Assert.Equal(SkillBranch.OneHanded, skill.BranchValue);
        Assert.Equal(tier, skill.Tier);
        Assert.Equal(parent, skill.Parent);
        Assert.Equal(totalMultiplier, skill.TotalMultiplier, 2);
        Assert.Equal(cooldown, skill.CooldownSeconds, 2);
        Assert.Equal(mana, skill.ManaCost);
        Assert.Equal(maxTargets, skill.MaxTargets);
    }

    [Fact]
    public void RealCatalog_OneHandedBranchHasFourteenActivesInTiers3_4_4_3_AndItsPassive()
    {
        List<SkillDefinition> actives = SkillCatalog.All()
            .Where(s => s.KindValue == SkillKind.Active && s.BranchValue == SkillBranch.OneHanded)
            .ToList();

        Assert.Equal(14, actives.Count);
        Assert.Equal(new[] { 3, 4, 4, 3 }, Enumerable.Range(1, 4).Select(t => actives.Count(s => s.Tier == t)).ToArray());

        Assert.True(SkillCatalog.TryGet("passive_blade_mastery", out SkillDefinition passive));
        Assert.Equal("ohs_pierce", passive.Parent);
    }

    // 양손검 갈래 14개(기획서 "물리 갈래별 스킬"): id, 이름, 단계, 선행, 총 배율, 쿨다운, 마나, 최대 대상.
    [Theory]
    [InlineData("ths_smash", "타이탄 스매시", 1, "knight_slash", 2.8f, 6f, 10, 8)]
    [InlineData("ths_earth_shock", "어스 쇼크", 1, "knight_slash", 1.65f, 5.5f, 9, 3)]
    [InlineData("ths_howling_sweep", "하울링 스윕", 1, "knight_slash", 1.2f, 4.5f, 7, 6)]
    [InlineData("ths_great_spin", "워윈드 스핀", 2, "ths_smash", 2.5f, 9f, 14, 8)]
    [InlineData("ths_rock_crusher", "락 크러셔", 2, "ths_earth_shock", 4.0f, 9f, 14, 2)]
    [InlineData("ths_gravity_seal", "그래비티 시일", 2, "ths_earth_shock", 3.0f, 10f, 16, 6)]
    [InlineData("ths_double_crush", "더블 크러시", 2, "ths_smash", 3.4f, 8f, 13, 5)]
    [InlineData("ths_earth_cleave", "레이라인 클리브", 3, "ths_great_spin", 3.9f, 13f, 20, 8)]
    [InlineData("ths_ground_roar", "그라운드 로어", 3, "ths_rock_crusher", 4.6f, 13f, 20, 8)]
    [InlineData("ths_iron_vortex", "아이언 보텍스", 3, "ths_double_crush", 4.0f, 14f, 21, 8)]
    [InlineData("ths_mountain_press", "마운틴 프레스", 3, "ths_gravity_seal", 5.95f, 12f, 18, 2)]
    [InlineData("ths_fury_strike", "버서커 레이지", 4, "ths_earth_cleave", 6.3f, 22f, 27, 8)]
    [InlineData("ths_judgment_guillotine", "저지먼트 기요틴", 4, "ths_mountain_press", 12.4f, 22f, 28, 1)]
    [InlineData("ths_cataclysm", "카타클리즘", 4, "ths_ground_roar", 6.6f, 24f, 30, 12)]
    public void RealCatalog_TwoHandedBranchMatchesDesignTable(string id, string name, int tier, string parent, float totalMultiplier, float cooldown, int mana, int maxTargets)
    {
        Assert.True(SkillCatalog.TryGet(id, out SkillDefinition skill), id);
        Assert.Equal(name, skill.Name);
        Assert.Equal(SkillBranch.TwoHanded, skill.BranchValue);
        Assert.Equal(tier, skill.Tier);
        Assert.Equal(parent, skill.Parent);
        Assert.Equal(totalMultiplier, skill.TotalMultiplier, 2);
        Assert.Equal(cooldown, skill.CooldownSeconds, 2);
        Assert.Equal(mana, skill.ManaCost);
        Assert.Equal(maxTargets, skill.MaxTargets);
    }

    [Fact]
    public void RealCatalog_TwoHandedBranchHasFourteenActivesInTiers3_4_4_3_AndItsPassive()
    {
        List<SkillDefinition> actives = SkillCatalog.All()
            .Where(s => s.KindValue == SkillKind.Active && s.BranchValue == SkillBranch.TwoHanded)
            .ToList();

        Assert.Equal(14, actives.Count);
        Assert.Equal(new[] { 3, 4, 4, 3 }, Enumerable.Range(1, 4).Select(t => actives.Count(s => s.Tier == t)).ToArray());

        Assert.True(SkillCatalog.TryGet("passive_titan_might", out SkillDefinition passive));
        Assert.Equal("ths_smash", passive.Parent);
    }

    // 창 갈래 14개(기획서 "물리 갈래별 스킬"): id, 이름, 단계, 선행, 총 배율, 쿨다운, 마나, 최대 대상.
    [Theory]
    [InlineData("spear_flurry", "랜서 플러리", 1, "knight_slash", 3.0f, 5f, 8, 8)]
    [InlineData("spear_quick_jab", "퀵 재브", 1, "knight_slash", 1.75f, 3.5f, 6, 1)]
    [InlineData("spear_shaft_bash", "섀프트 배시", 1, "knight_slash", 1.35f, 5f, 8, 5)]
    [InlineData("spear_charge", "크루세이더 차지", 2, "spear_flurry", 2.8f, 8f, 13, 8)]
    [InlineData("spear_viper_sting", "바이퍼 스팅", 2, "spear_quick_jab", 3.2f, 7f, 11, 1)]
    [InlineData("spear_trident_fang", "트라이던트 팽", 2, "spear_shaft_bash", 3.4f, 8f, 13, 5)]
    [InlineData("spear_sky_piercer", "스카이피어서", 2, "spear_flurry", 2.9f, 9f, 14, 8)]
    [InlineData("spear_throw", "썬더 재블린", 3, "spear_charge", 4.2f, 12f, 18, 8)]
    [InlineData("spear_wyvern_dive", "와이번 다이브", 3, "spear_viper_sting", 3.95f, 12f, 18, 4)]
    [InlineData("spear_constellation_lance", "컨스텔레이션 랜스", 3, "spear_sky_piercer", 5.55f, 12f, 18, 2)]
    [InlineData("spear_phalanx_wall", "팔랑크스 월", 3, "spear_trident_fang", 3.85f, 13f, 20, 10)]
    [InlineData("spear_ascension", "드래곤 어센트", 4, "spear_throw", 5.9f, 20f, 25, 8)]
    [InlineData("spear_rain", "스피어 레인", 4, "spear_constellation_lance", 6.5f, 20f, 25, 6)]
    [InlineData("spear_holy_lance", "홀리 랜스", 4, "spear_wyvern_dive", 11.25f, 20f, 25, 1)]
    public void RealCatalog_SpearBranchMatchesDesignTable(string id, string name, int tier, string parent, float totalMultiplier, float cooldown, int mana, int maxTargets)
    {
        Assert.True(SkillCatalog.TryGet(id, out SkillDefinition skill), id);
        Assert.Equal(name, skill.Name);
        Assert.Equal(SkillBranch.Spear, skill.BranchValue);
        Assert.Equal(tier, skill.Tier);
        Assert.Equal(parent, skill.Parent);
        Assert.Equal(totalMultiplier, skill.TotalMultiplier, 2);
        Assert.Equal(cooldown, skill.CooldownSeconds, 2);
        Assert.Equal(mana, skill.ManaCost);
        Assert.Equal(maxTargets, skill.MaxTargets);
    }

    [Fact]
    public void RealCatalog_SpearBranchHasFourteenActivesInTiers3_4_4_3_AndItsPassive()
    {
        List<SkillDefinition> actives = SkillCatalog.All()
            .Where(s => s.KindValue == SkillKind.Active && s.BranchValue == SkillBranch.Spear)
            .ToList();

        Assert.Equal(14, actives.Count);
        Assert.Equal(new[] { 3, 4, 4, 3 }, Enumerable.Range(1, 4).Select(t => actives.Count(s => s.Tier == t)).ToArray());
        Assert.All(actives, s => Assert.Equal("Line", s.Shape));

        Assert.True(SkillCatalog.TryGet("passive_dragonlance_mastery", out SkillDefinition passive));
        Assert.Equal("spear_flurry", passive.Parent);
    }

    // 불꽃 갈래 14개(기획서 "마법 갈래별 스킬"): id, 이름, 단계, 선행, 총 배율, 쿨다운, 마나, 최대 대상.
    [Theory]
    [InlineData("wand_fireball", "파이어볼", 1, "arcane_bolt", 2.5f, 5f, 8, 8)]
    [InlineData("wand_flame_arrow", "플레임 애로우", 1, "arcane_bolt", 1.7f, 4f, 6, 1)]
    [InlineData("wand_inferno_burst", "인페르노 버스트", 1, "arcane_bolt", 1.5f, 5f, 8, 5)]
    [InlineData("wand_blazing_bloom", "블레이징 블룸", 2, "wand_fireball", 2.15f, 8f, 13, 8)]
    [InlineData("wand_volcanic_shell", "볼케닉 셸", 2, "wand_inferno_burst", 3.4f, 10f, 16, 6)]
    [InlineData("wand_firebird_swarm", "파이어버드 스웜", 2, "wand_flame_arrow", 2.55f, 8f, 13, 8)]
    [InlineData("wand_flame_wave", "플레임 웨이브", 2, "wand_fireball", 2.15f, 8f, 13, 8)]
    [InlineData("wand_magma_eruption", "마그마 이럽션", 3, "wand_blazing_bloom", 3.95f, 12f, 18, 6)]
    [InlineData("wand_blaze_barrage", "블레이즈 배라지", 3, "wand_firebird_swarm", 5.1f, 11f, 16, 4)]
    [InlineData("wand_hellfire_pillar", "헬파이어 필라", 3, "wand_volcanic_shell", 3.8f, 13f, 20, 6)]
    [InlineData("wand_solar_flare", "솔라 플레어", 3, "wand_flame_wave", 3.85f, 13f, 20, 10)]
    [InlineData("wand_meteor", "메테오 스트라이크", 4, "wand_magma_eruption", 6.3f, 22f, 27, 8)]
    [InlineData("wand_firestorm", "파이어스톰", 4, "wand_hellfire_pillar", 7.2f, 22f, 27, 8)]
    [InlineData("wand_phoenix_rising", "피닉스 라이징", 4, "wand_blaze_barrage", 8.0f, 20f, 25, 8)]
    public void RealCatalog_FireBranchMatchesDesignTable(string id, string name, int tier, string parent, float totalMultiplier, float cooldown, int mana, int maxTargets)
    {
        Assert.True(SkillCatalog.TryGet(id, out SkillDefinition skill), id);
        Assert.Equal(name, skill.Name);
        Assert.Equal(SkillBranch.Fire, skill.BranchValue);
        Assert.Equal(tier, skill.Tier);
        Assert.Equal(parent, skill.Parent);
        Assert.Equal(totalMultiplier, skill.TotalMultiplier, 2);
        Assert.Equal(cooldown, skill.CooldownSeconds, 2);
        Assert.Equal(mana, skill.ManaCost);
        Assert.Equal(maxTargets, skill.MaxTargets);
    }

    [Fact]
    public void RealCatalog_FireBranchHasFourteenActivesInTiers3_4_4_3_AndItsPassive()
    {
        List<SkillDefinition> actives = SkillCatalog.All()
            .Where(s => s.KindValue == SkillKind.Active && s.BranchValue == SkillBranch.Fire)
            .ToList();

        Assert.Equal(14, actives.Count);
        Assert.Equal(new[] { 3, 4, 4, 3 }, Enumerable.Range(1, 4).Select(t => actives.Count(s => s.Tier == t)).ToArray());
        Assert.All(actives, s => Assert.Equal(SkillBuild.Magic, s.BuildValue));

        Assert.True(SkillCatalog.TryGet("passive_flame_contract", out SkillDefinition passive));
        Assert.Equal("wand_fireball", passive.Parent);
    }

    // 얼음 갈래 14개(기획서 "마법 갈래별 스킬"): id, 이름, 단계, 선행, 총 배율, 쿨다운, 마나, 최대 대상.
    [Theory]
    [InlineData("wand_frost_dagger", "프로스트 대거", 1, "arcane_bolt", 2.0f, 4f, 6, 1)]
    [InlineData("wand_frost_flake", "프로스트 플레이크", 1, "arcane_bolt", 1.7f, 4f, 6, 5)]
    [InlineData("wand_chilling_wave", "칠링 웨이브", 1, "arcane_bolt", 1.35f, 5f, 8, 6)]
    [InlineData("wand_frost_nova", "프로스트 노바", 2, "wand_frost_dagger", 2.2f, 8f, 13, 8)]
    [InlineData("wand_winter_breath", "윈터 브레스", 2, "wand_frost_flake", 2.91f, 8f, 13, 6)]
    [InlineData("wand_glacial_lance", "글레이셜 랜스", 2, "wand_frost_dagger", 3.6f, 8f, 13, 1)]
    [InlineData("wand_frost_burst", "프로스트 버스트", 2, "wand_chilling_wave", 2.7f, 9f, 14, 6)]
    [InlineData("wand_eternal_pillar", "이터널 필라", 3, "wand_frost_nova", 3.95f, 12f, 18, 6)]
    [InlineData("wand_icicle_rain", "아이시클 레인", 3, "wand_frost_burst", 4.0f, 14f, 21, 8)]
    [InlineData("wand_glacial_barrage", "글레이셜 배라지", 3, "wand_glacial_lance", 5.1f, 11f, 16, 2)]
    [InlineData("wand_frostorm", "프로스트스톰", 3, "wand_winter_breath", 3.55f, 12f, 18, 10)]
    [InlineData("wand_blizzard", "블리자드", 4, "wand_eternal_pillar", 7.8f, 24f, 30, 10)]
    [InlineData("wand_absolute_zero", "앱솔루트 제로", 4, "wand_frostorm", 6.6f, 24f, 30, 12)]
    [InlineData("wand_frost_dragon_breath", "프로스트 드래곤 브레스", 4, "wand_glacial_barrage", 8.0f, 20f, 25, 8)]
    public void RealCatalog_IceBranchMatchesDesignTable(string id, string name, int tier, string parent, float totalMultiplier, float cooldown, int mana, int maxTargets)
    {
        Assert.True(SkillCatalog.TryGet(id, out SkillDefinition skill), id);
        Assert.Equal(name, skill.Name);
        Assert.Equal(SkillBranch.Ice, skill.BranchValue);
        Assert.Equal(tier, skill.Tier);
        Assert.Equal(parent, skill.Parent);
        Assert.Equal(totalMultiplier, skill.TotalMultiplier, 2);
        Assert.Equal(cooldown, skill.CooldownSeconds, 2);
        Assert.Equal(mana, skill.ManaCost);
        Assert.Equal(maxTargets, skill.MaxTargets);
    }

    [Fact]
    public void RealCatalog_IceBranchHasFourteenActivesInTiers3_4_4_3_AndItsPassive()
    {
        List<SkillDefinition> actives = SkillCatalog.All()
            .Where(s => s.KindValue == SkillKind.Active && s.BranchValue == SkillBranch.Ice)
            .ToList();

        Assert.Equal(14, actives.Count);
        Assert.Equal(new[] { 3, 4, 4, 3 }, Enumerable.Range(1, 4).Select(t => actives.Count(s => s.Tier == t)).ToArray());
        Assert.All(actives, s => Assert.Equal(SkillBuild.Magic, s.BuildValue));

        Assert.True(SkillCatalog.TryGet("passive_frost_oath", out SkillDefinition passive));
        Assert.Equal("wand_frost_dagger", passive.Parent);
    }

    // 바람 갈래 14개(기획서 "마법 갈래별 스킬"): id, 이름, 단계, 선행, 총 배율, 쿨다운, 마나, 최대 대상.
    [Theory]
    [InlineData("wand_wind_blade", "윈드 블레이드", 1, "arcane_bolt", 1.75f, 3.5f, 6, 1)]
    [InlineData("wand_dual_wind_cut", "듀얼 윈드 컷", 1, "arcane_bolt", 1.7f, 4f, 6, 3)]
    [InlineData("wand_sylph_waltz", "실프의 왈츠", 1, "arcane_bolt", 1.1f, 4f, 6, 6)]
    [InlineData("wand_gust", "가스트", 2, "wand_sylph_waltz", 1.9f, 7f, 11, 8)]
    [InlineData("wand_air_piercer", "에어 피어서", 2, "wand_wind_blade", 1.9f, 6f, 10, 8)]
    [InlineData("wand_fairy_veil", "페어리 베일", 2, "wand_dual_wind_cut", 2.9f, 7f, 11, 8)]
    [InlineData("wand_air_burst", "에어 버스트", 2, "wand_sylph_waltz", 2.7f, 9f, 14, 6)]
    [InlineData("wand_tornado", "토네이도", 3, "wand_fairy_veil", 3.75f, 13f, 20, 8)]
    [InlineData("wand_storm_eye", "스톰 아이", 3, "wand_air_piercer", 3.95f, 12f, 18, 6)]
    [InlineData("wand_gale_lash", "게일 래시", 3, "wand_air_piercer", 5.1f, 11f, 16, 3)]
    [InlineData("wand_wind_shear", "윈드 시어", 3, "wand_gust", 3.55f, 12f, 18, 10)]
    [InlineData("wand_great_tempest", "그레이트 템페스트", 4, "wand_tornado", 7.8f, 24f, 30, 10)]
    [InlineData("wand_stratos_cut", "스트라토스 컷", 4, "wand_gale_lash", 8.0f, 20f, 25, 8)]
    [InlineData("wand_hurricane_impact", "허리케인 임팩트", 4, "wand_storm_eye", 6.6f, 24f, 30, 10)]
    public void RealCatalog_WindBranchMatchesDesignTable(string id, string name, int tier, string parent, float totalMultiplier, float cooldown, int mana, int maxTargets)
    {
        Assert.True(SkillCatalog.TryGet(id, out SkillDefinition skill), id);
        Assert.Equal(name, skill.Name);
        Assert.Equal(SkillBranch.Wind, skill.BranchValue);
        Assert.Equal(tier, skill.Tier);
        Assert.Equal(parent, skill.Parent);
        Assert.Equal(totalMultiplier, skill.TotalMultiplier, 2);
        Assert.Equal(cooldown, skill.CooldownSeconds, 2);
        Assert.Equal(mana, skill.ManaCost);
        Assert.Equal(maxTargets, skill.MaxTargets);
    }

    [Fact]
    public void RealCatalog_WindBranchHasFourteenActivesInTiers3_4_4_3_AndItsPassive()
    {
        List<SkillDefinition> actives = SkillCatalog.All()
            .Where(s => s.KindValue == SkillKind.Active && s.BranchValue == SkillBranch.Wind)
            .ToList();

        Assert.Equal(14, actives.Count);
        Assert.Equal(new[] { 3, 4, 4, 3 }, Enumerable.Range(1, 4).Select(t => actives.Count(s => s.Tier == t)).ToArray());
        Assert.All(actives, s => Assert.Equal(SkillBuild.Magic, s.BuildValue));

        Assert.True(SkillCatalog.TryGet("passive_wind_blessing", out SkillDefinition passive));
        Assert.Equal("wand_wind_blade", passive.Parent);
    }

    // 번개 갈래 14개(기획서 "마법 갈래별 스킬"): id, 이름, 단계, 선행, 총 배율, 쿨다운, 마나, 최대 대상.
    [Theory]
    [InlineData("wand_spark_shot", "스파크 샷", 1, "arcane_bolt", 1.75f, 3.5f, 6, 1)]
    [InlineData("wand_twin_spark", "트윈 스파크", 1, "arcane_bolt", 1.7f, 4f, 6, 2)]
    [InlineData("wand_static_field", "스태틱 필드", 1, "arcane_bolt", 1.35f, 5f, 8, 6)]
    [InlineData("wand_lightning_bolt", "라이트닝 볼트", 2, "wand_spark_shot", 2.7f, 6f, 10, 1)]
    [InlineData("wand_thunder_clap", "썬더 클랩", 2, "wand_static_field", 2.7f, 9f, 14, 5)]
    [InlineData("wand_arc_discharge", "아크 디스차지", 2, "wand_twin_spark", 2.55f, 8f, 13, 8)]
    [InlineData("wand_surge_wave", "서지 웨이브", 2, "wand_static_field", 2.15f, 8f, 13, 8)]
    [InlineData("wand_chain_lightning", "체인 라이트닝", 3, "wand_lightning_bolt", 4.6f, 10f, 15, 3)]
    [InlineData("wand_lightning", "디바인 라이트닝", 3, "wand_thunder_clap", 3.6f, 12f, 18, 8)]
    [InlineData("wand_thunder_pillar", "썬더 필라", 3, "wand_surge_wave", 4.0f, 14f, 21, 6)]
    [InlineData("wand_overcharge_shot", "오버차지 샷", 3, "wand_arc_discharge", 5.95f, 12f, 18, 1)]
    [InlineData("wand_thunderstorm", "썬더스톰", 4, "wand_thunder_pillar", 5.8f, 18f, 22, 8)]
    [InlineData("wand_stormlord_hammer", "스톰로드의 해머", 4, "wand_chain_lightning", 9.0f, 16f, 20, 1)]
    [InlineData("wand_lightning_stream", "라이트닝 스트림", 4, "wand_lightning", 8.0f, 20f, 25, 8)]
    public void RealCatalog_LightningBranchMatchesDesignTable(string id, string name, int tier, string parent, float totalMultiplier, float cooldown, int mana, int maxTargets)
    {
        Assert.True(SkillCatalog.TryGet(id, out SkillDefinition skill), id);
        Assert.Equal(name, skill.Name);
        Assert.Equal(SkillBranch.Lightning, skill.BranchValue);
        Assert.Equal(tier, skill.Tier);
        Assert.Equal(parent, skill.Parent);
        Assert.Equal(totalMultiplier, skill.TotalMultiplier, 2);
        Assert.Equal(cooldown, skill.CooldownSeconds, 2);
        Assert.Equal(mana, skill.ManaCost);
        Assert.Equal(maxTargets, skill.MaxTargets);
    }

    [Fact]
    public void RealCatalog_LightningBranchHasFourteenActivesInTiers3_4_4_3_AndItsPassive()
    {
        List<SkillDefinition> actives = SkillCatalog.All()
            .Where(s => s.KindValue == SkillKind.Active && s.BranchValue == SkillBranch.Lightning)
            .ToList();

        Assert.Equal(14, actives.Count);
        Assert.Equal(new[] { 3, 4, 4, 3 }, Enumerable.Range(1, 4).Select(t => actives.Count(s => s.Tier == t)).ToArray());
        Assert.All(actives, s => Assert.Equal(SkillBuild.Magic, s.BuildValue));

        Assert.True(SkillCatalog.TryGet("passive_thunder_contract", out SkillDefinition passive));
        Assert.Equal("wand_spark_shot", passive.Parent);
    }

    // 어둠 갈래 14개(기획서 "마법 갈래별 스킬"): id, 이름, 단계, 선행, 총 배율, 쿨다운, 마나, 최대 대상.
    [Theory]
    [InlineData("wand_shadow_bolt", "섀도 볼트", 1, "arcane_bolt", 2.0f, 4f, 6, 1)]
    [InlineData("wand_shadow_claw", "섀도 클로", 1, "arcane_bolt", 1.7f, 4f, 6, 3)]
    [InlineData("wand_dark_ripple", "다크 리플", 1, "arcane_bolt", 1.35f, 5f, 8, 6)]
    [InlineData("wand_midnight_pulse", "미드나잇 펄스", 2, "wand_dark_ripple", 2.15f, 8f, 13, 8)]
    [InlineData("wand_soul_reap", "리퍼의 수확", 2, "wand_shadow_bolt", 3.8f, 8f, 13, 1)]
    [InlineData("wand_obsidian_spear", "옵시디언 스피어", 2, "wand_shadow_bolt", 2.55f, 8f, 13, 8)]
    [InlineData("wand_cursed_orb", "커스드 오브", 2, "wand_shadow_claw", 3.0f, 10f, 16, 4)]
    [InlineData("wand_shadow_fall", "섀도 폴", 3, "wand_midnight_pulse", 3.95f, 12f, 18, 6)]
    [InlineData("wand_soul_rend", "소울 렌드", 3, "wand_soul_reap", 5.1f, 11f, 16, 2)]
    [InlineData("wand_blackout_veil", "블랙아웃 베일", 3, "wand_cursed_orb", 4.0f, 14f, 21, 8)]
    [InlineData("wand_void_rift", "보이드 리프트", 3, "wand_obsidian_spear", 6.45f, 13f, 20, 2)]
    [InlineData("wand_void_collapse", "보이드 콜랩스", 4, "wand_shadow_fall", 6.6f, 24f, 30, 10)]
    [InlineData("wand_abyssal_tentacle", "어비설 텐타클", 4, "wand_blackout_veil", 11.1f, 22f, 28, 3)]
    [InlineData("wand_soul_oblivion", "소울 오블리비언", 4, "wand_soul_rend", 11.25f, 20f, 25, 1)]
    public void RealCatalog_DarkBranchMatchesDesignTable(string id, string name, int tier, string parent, float totalMultiplier, float cooldown, int mana, int maxTargets)
    {
        Assert.True(SkillCatalog.TryGet(id, out SkillDefinition skill), id);
        Assert.Equal(name, skill.Name);
        Assert.Equal(SkillBranch.Dark, skill.BranchValue);
        Assert.Equal(tier, skill.Tier);
        Assert.Equal(parent, skill.Parent);
        Assert.Equal(totalMultiplier, skill.TotalMultiplier, 2);
        Assert.Equal(cooldown, skill.CooldownSeconds, 2);
        Assert.Equal(mana, skill.ManaCost);
        Assert.Equal(maxTargets, skill.MaxTargets);
    }

    [Fact]
    public void RealCatalog_DarkBranchHasFourteenActivesInTiers3_4_4_3_AndItsPassive()
    {
        List<SkillDefinition> actives = SkillCatalog.All()
            .Where(s => s.KindValue == SkillKind.Active && s.BranchValue == SkillBranch.Dark)
            .ToList();

        Assert.Equal(14, actives.Count);
        Assert.Equal(new[] { 3, 4, 4, 3 }, Enumerable.Range(1, 4).Select(t => actives.Count(s => s.Tier == t)).ToArray());
        Assert.All(actives, s => Assert.Equal(SkillBuild.Magic, s.BuildValue));

        Assert.True(SkillCatalog.TryGet("passive_abyss_contract", out SkillDefinition passive));
        Assert.Equal("wand_shadow_bolt", passive.Parent);
    }

    // 8개 갈래 x 14개 = 액티브 112개, 패시브 12개, 루트 2개(기획서 "전체 규모").
    [Fact]
    public void RealCatalog_HasFullTreeSize_112Actives_12Passives_2Roots()
    {
        List<SkillDefinition> all = SkillCatalog.All().ToList();

        Assert.Equal(112, all.Count(s => s.KindValue == SkillKind.Active));
        Assert.Equal(12, all.Count(s => s.KindValue == SkillKind.Passive));
        Assert.Equal(2, all.Count(s => s.KindValue == SkillKind.Basic));
    }

    // 마나 ÷ 쿨다운: T1/T2 1.6, T3 1.5, T4 1.25. 마나가 정수라서 목표값(비율 x 쿨다운)에서 0.5 이내면 맞는 것으로 본다.
    [Fact]
    public void RealCatalog_ManaPerCooldownFollowsTierRatio()
    {
        float[] ratioByTier = { 0f, 1.6f, 1.6f, 1.5f, 1.25f };

        foreach (SkillDefinition skill in SkillCatalog.All().Where(s => s.KindValue == SkillKind.Active))
        {
            float expected = ratioByTier[skill.Tier] * skill.CooldownSeconds;
            Assert.True(Math.Abs(skill.ManaCost - expected) <= 0.5f + 0.0001f,
                $"{skill.Id}: 마나 {skill.ManaCost}이(가) 목표 {expected:0.##}(T{skill.Tier} 비율 {ratioByTier[skill.Tier]}) 에서 0.5 넘게 벗어남");
        }
    }

    [Fact]
    public void RealCatalog_PassivesHaveMainEffect_AndApplyOnlyServerStats()
    {
        List<SkillDefinition> passives = SkillCatalog.All().Where(s => s.KindValue == SkillKind.Passive).ToList();
        Assert.NotEmpty(passives);

        foreach (SkillDefinition passive in passives)
        {
            Assert.Single(passive.Effects, e => e.UnlockGradeKind == SkillGrade.Beginner);
            Assert.Equal(0, passive.ManaCost);
            Assert.Equal(0f, passive.CooldownSeconds);
        }
    }

    // --- 검증 규칙 ---

    [Fact]
    public void Build_AcceptsValidTree()
    {
        SkillCatalogData result = SkillCatalog.Build(new[]
        {
            Root(),
            Active("a", 1, slot: 1, unlockLevel: 3),
            Active("b", 2, "a", shape: "Circle"),
            Active("c", 3, "b", shape: "Cone"),
            Passive("p", "a", "OneHanded", "BranchHit", Effect("SkillCooldown", "Branch", -14, "Beginner"))
        });

        Assert.Equal(5, result.ById.Count);
        Assert.Single(result.BySlot);
    }

    [Fact]
    public void Build_RejectsWrongUnlockLevelForSlot()
    {
        AssertRejected("UnlockLevel", Root(), Active(slot: 2, unlockLevel: 3));
        AssertRejected("UnlockLevel", Root(), Active(slot: 0, unlockLevel: 3));
    }

    [Fact]
    public void Build_RejectsDuplicateWeaponSlotAndDuplicateId()
    {
        AssertRejected("중복", Root(), Active("a", slot: 1, unlockLevel: 3), Active("b", slot: 1, unlockLevel: 3));
        AssertRejected("중복", Root(), Active("a"), Active("a"));
    }

    [Fact]
    public void Build_RejectsUnknownShapeWeaponAndNonPositiveValues()
    {
        AssertRejected("Shape", Root(), Active(shape: "Triangle"));
        AssertRejected("WeaponType", Root(), Active().with0("WeaponType", "Bow"));
        AssertRejected("ManaCost", Root(), Active().with0("ManaCost", 0));
        AssertRejected("CooldownSeconds", Root(), Active().with0("CooldownSeconds", 0f));
        AssertRejected("DamageMultiplier", Root(), Active().with0("DamageMultiplier", 0f));
        AssertRejected("HitIntervalSeconds", Root(), Active().with0("Hits", 3)); // 연타인데 간격 없음
    }

    [Fact]
    public void Build_RejectsMissingParent()
    {
        AssertRejected("선행 노드 'ghost'", Root(), Active(parent: "ghost"));
        AssertRejected("선행 노드가 필요", Root(), Active(parent: "").with0("ParentMinStep", 0));
    }

    [Fact]
    public void Build_RejectsParentCycle()
    {
        AssertRejected("순환", Root(), Passive("p1", "p2"), Passive("p2", "p1"));
    }

    [Fact]
    public void Build_RejectsMissingOrDuplicateRoot()
    {
        AssertRejected("루트", Active());
        AssertRejected("루트", Root(id: "r1"), Root(id: "r2"), Active(parent: "r1"));
    }

    [Fact]
    public void Build_RejectsBrokenTierChain()
    {
        // 2단계가 루트에 바로 붙음, 3단계가 1단계에 붙음(단계 건너뜀), 같은 단계끼리 연결.
        AssertRejected("2단계 스킬의 선행", Root(), Active("a", 2, "root"));
        AssertRejected("3단계 스킬의 선행", Root(), Active("a", 1), Active("b", 3, "a"));
        AssertRejected("2단계 스킬의 선행", Root(), Active("a", 1), Active("b", 2, "a"), Active("c", 2, "b"));
        AssertRejected("1단계 스킬의 선행 노드는 루트", Root(), Active("a", 1), Active("b", 1, "a"));
    }

    [Fact]
    public void Build_RejectsBranchThatDoesNotMatchBuildOrWeapon()
    {
        AssertRejected("빌드가 아닙니다", Root(), Active().with0("Branch", "Fire"));
        AssertRejected("WeaponType은 OneHanded", Root(), Active().with0("WeaponType", "Wand"));
        AssertRejected("빌드가 다릅니다", Root(), Root("Magic", "magic_root"), Active().with0("Parent", "magic_root"));
    }

    [Fact]
    public void Build_RejectsMissingNodeFields()
    {
        AssertRejected("Kind", Root(), Active().with0("Kind", ""));
        AssertRejected("Build", Root(), Active().with0("Build", "Hybrid"));
        AssertRejected("Role", Root(), Active().with0("Role", ""));
        AssertRejected("Tier", Root(), Active().with0("Tier", 5));
        AssertRejected("ParentMinStep", Root(), Active().with0("ParentMinStep", 0));
        AssertRejected("ParentMinStep", Root(), Active().with0("ParentMinStep", 31));
        AssertRejected("Name", Root(), Active().with0("Name", ""));
    }

    [Fact]
    public void Build_RejectsTotalMultiplierPerCooldownOutsideRange()
    {
        AssertRejected("쿨다운당 총 배율", Root(), Active().with0("DamageMultiplier", 1.2f)); // 0.24
        AssertRejected("쿨다운당 총 배율", Root(), Active().with0("DamageMultiplier", 3.1f)); // 0.62
        SkillCatalog.Build(new[] { Root(), Active().with0("DamageMultiplier", 1.25f) }); // 경계값 0.25는 통과
    }

    [Fact]
    public void Build_RejectsHitAfterCastLock()
    {
        AssertRejected("마지막 타격", Root(), Active().with0("HitDelaySeconds", 0.6f));

        // 연타: 0.2 + 2 x 0.2 = 0.6 > 잠금 0.5. 총 배율은 0.5 x 3 / 5 = 0.3으로 범위 안.
        SkillDefinition combo = Active().with0("Hits", 3).with0("HitIntervalSeconds", 0.2f).with0("DamageMultiplier", 0.5f);
        AssertRejected("마지막 타격", Root(), combo);
    }

    [Fact]
    public void Build_RejectsInvalidRootAndPassiveFields()
    {
        AssertRejected("루트는", Root().with0("ManaCost", 5));
        AssertRejected("루트는", Root().with0("Parent", "x").with0("ParentMinStep", 3));
        AssertRejected("패시브는", Root(), Passive().with0("ManaCost", 5));
        AssertRejected("ProgressEvent", Root(), Passive().with0("ProgressEvent", "Jump"));
        AssertRejected("BranchHit 패시브는 Branch", Root(), Passive(progressEvent: "BranchHit"));
    }

    [Fact]
    public void Build_RejectsInvalidPassiveEffects()
    {
        // 주 효과 없음, 감소 효과인데 양수, 스킬 보정인데 캐릭터 범위, 갈래 없는 패시브의 갈래 범위, 같은 등급 효과 중복.
        AssertRejected("주 효과", Root(), Passive(effects: new[] { Effect("MaxHp", "Character", 5, "Intermediate") }));
        AssertRejected("부호", Root(), Passive(effects: new[] { Effect("SkillCooldown", "Build", 14, "Beginner") }));
        AssertRejected("Scope", Root(), Passive(effects: new[] { Effect("SkillDamage", "Character", 10, "Beginner") }));
        AssertRejected("갈래 패시브에만", Root(), Passive(effects: new[] { Effect("SkillDamage", "Branch", 10, "Beginner") }));
        AssertRejected("중복", Root(), Passive(effects: new[] { Effect("MaxHp", "Character", 5, "Beginner"), Effect("MaxMp", "Character", 5, "Beginner") }));
        AssertRejected("Stat", Root(), Passive(effects: new[] { Effect("CritChance", "Character", 5, "Beginner") }));
    }

    [Fact]
    public void ItemCatalog_GetWeaponKind_ReadsWeaponTypeFromDefinition()
    {
        Assert.Equal(WeaponKind.OneHanded, ItemCatalog.GetWeaponKind("test_weapon_ohs"));
        Assert.Equal(WeaponKind.None, ItemCatalog.GetWeaponKind("test_weapon_common")); // 종류 미지정
        Assert.Equal(WeaponKind.None, ItemCatalog.GetWeaponKind("no_such_item"));
        Assert.Equal(WeaponKind.None, ItemCatalog.GetWeaponKind(string.Empty));
    }
}

// init 전용 속성을 한 개만 바꾼 복사본을 만드는 테스트 도우미(레코드가 아니라 with 식을 쓸 수 없다).
internal static class SkillDefinitionTestExtensions
{
    public static SkillDefinition with0(this SkillDefinition source, string property, object value)
    {
        var copy = new SkillDefinition();
        foreach (var prop in typeof(SkillDefinition).GetProperties().Where(p => p.CanWrite || p.SetMethod != null))
        {
            object? v = prop.Name == property ? value : prop.GetValue(source);
            prop.SetValue(copy, v);
        }

        return copy;
    }
}
