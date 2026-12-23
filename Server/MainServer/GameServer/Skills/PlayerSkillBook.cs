using Shared;
using Shared.Networking.Packets;

namespace GameServer.Skills
{
    // 습득한 노드 하나의 진행도. 숙련도(Proficiency)는 현재 레벨에서 쌓은 양이고, 승급 조건 카운터(PromotionProgress)는
    // 지금 등급에서 승급 조건(마무리 처치 등)을 채운 횟수다(액티브만 쓴다). 적립과 레벨업/승급은 PlayerSkillBook.RecordCast/RecordDamaged가 한다.
    public sealed class SkillProgress
    {
        public SkillProgress(SkillGrade grade, int level, int proficiency = 0, int promotionProgress = 0)
        {
            Grade = grade;
            Level = level;
            Proficiency = proficiency;
            PromotionProgress = promotionProgress;
        }

        public SkillGrade Grade { get; }
        public int Level { get; }
        public int Proficiency { get; }
        public int PromotionProgress { get; }

        public int Step => SkillProgressionConfig.ToStep(Grade, Level);
    }

    // DB(MainServer character_skills)와 주고받는 스킬 상태 전체. Revision은 저장 버전으로, MainServer는 이 값 이하의 저장을 무시한다.
    // Revision이 0이면 한 번도 저장하지 않은 캐릭터다(기존 캐릭터 이전 대상).
    public sealed record SkillSaveData(long Revision, IReadOnlyList<SkillSaveEntry> Skills);

    // Grade는 1 초급, 2 중급, 3 고급. HotbarSlot은 숫자 키 1~4 또는 null.
    public sealed record SkillSaveEntry(string SkillId, int Grade, int Level, int Proficiency, int PromotionProgress, int? HotbarSlot);

    // 시전 하나에 적용하는 최종 배율(등급/레벨 x 패시브). 기준값은 SkillDefinitions.json의 초급 Lv1 값이다.
    public readonly record struct SkillModifiers(float DamageScale, float CooldownScale, float ManaCostScale, float LengthScale)
    {
        public static readonly SkillModifiers None = new(1f, 1f, 1f, 1f);

        public int ApplyManaCost(int baseManaCost) => Math.Max(1, (int)MathF.Round(baseManaCost * ManaCostScale));

        public float ApplyCooldown(float baseCooldownSeconds) => baseCooldownSeconds * CooldownScale;
    }

    // 패시브가 주는 캐릭터 능력치 보정(%). 최대 체력/방어력/최대 마나/마나 회복은 스킬이 아니라 캐릭터 값에 곱해진다.
    public readonly record struct CharacterBonuses(float MaxHpPercent, float DefensePercent, float MaxMpPercent, float ManaRegenPercent)
    {
        public static readonly CharacterBonuses None = new(0f, 0f, 0f, 0f);
    }

    // 숙련 적립 결과: 진행도(등급/레벨/숙련도/승급 카운터)가 바뀐 노드와, 등급이 오른 노드(오른 뒤의 등급).
    // 세션/방은 바뀐 노드만 본인에게 알리고(Game_SkillProgressNotify), 승급은 주변에도 알린다(Game_SkillGradeUpBroadcast).
    public sealed class SkillProgressReport
    {
        public static readonly SkillProgressReport Empty = new();

        public List<string> ChangedSkillIds { get; } = new();
        public List<(string SkillId, SkillGrade Grade)> GradeUps { get; } = new();

        public bool HasChanges => ChangedSkillIds.Count > 0;
    }

    // 한 캐릭터의 스킬 상태: 습득한 노드와 등급/레벨/숙련도, 핫바(숫자 1~4), 스킬별 쿨다운.
    // 세션(ClientSession)이 갖고 다니며 맵을 옮겨도 같은 객체가 새 방에 넘어가고, 재접속하면 PlayerStateSnapshot으로 넘겨받는다 -
    // 쿨다운이 방에 있으면 맵 이동/재접속으로 쿨다운을 지울 수 있다. 세션 스레드와 방(레벨업) 양쪽에서 부르므로 모든 접근을 lock한다.
    // 저장할 값(습득/등급/레벨/숙련도/핫바)이 바뀔 때마다 Revision을 올린다 - 세션이 마지막으로 저장한 Revision과 비교해 저장 여부를 정하고,
    // MainServer는 저장된 Revision 이하의 요청을 무시한다. 쿨다운은 저장하지 않는다(서버 재시작 시 초기화).
    public sealed class PlayerSkillBook
    {
        // 핫바(숫자키 1~4) 칸 수.
        public const int HotbarSize = 4;

        // 스킬 트리 전환 전에 캐릭터 레벨(3/6/9/12)로 열리던 스킬 16개. 한 번도 저장하지 않은 캐릭터를 처음 접속시킬 때 한 번만 쓰는 이전 표다
        // (CreateFromLegacyLevel). 이후 습득은 스킬 트리로만 한다.
        private static readonly (WeaponKind Weapon, int Slot, int RequiredLevel, string SkillId)[] LegacySlotSkills =
        {
            (WeaponKind.OneHanded, 1, 3, "ohs_pierce"),
            (WeaponKind.OneHanded, 2, 6, "ohs_whirlwind"),
            (WeaponKind.OneHanded, 3, 9, "ohs_leap_slam"),
            (WeaponKind.OneHanded, 4, 12, "ohs_sword_wave"),
            (WeaponKind.TwoHanded, 1, 3, "ths_smash"),
            (WeaponKind.TwoHanded, 2, 6, "ths_great_spin"),
            (WeaponKind.TwoHanded, 3, 9, "ths_earth_cleave"),
            (WeaponKind.TwoHanded, 4, 12, "ths_fury_strike"),
            (WeaponKind.Wand, 1, 3, "wand_fireball"),
            (WeaponKind.Wand, 2, 6, "wand_frost_nova"),
            (WeaponKind.Wand, 3, 9, "wand_lightning"),
            (WeaponKind.Wand, 4, 12, "wand_meteor"),
            (WeaponKind.Spear, 1, 3, "spear_flurry"),
            (WeaponKind.Spear, 2, 6, "spear_charge"),
            (WeaponKind.Spear, 3, 9, "spear_throw"),
            (WeaponKind.Spear, 4, 12, "spear_ascension"),
        };

        private readonly object _lock = new();
        private readonly Dictionary<string, SkillProgress> _learned = new();
        private readonly string?[] _hotbar = new string?[HotbarSize];
        private readonly Dictionary<string, long> _cooldownUntilUtcTicks = new();
        private long _revision;

        // 숙련 인정 상태(저장하지 않는다 - 재접속/재시작하면 처음부터 다시 센다):
        // 스킬별 마지막으로 숙련을 인정한 시전 시각, 저레벨 몬스터만 맞혀 절반(2회당 1)으로 쌓는 중인 스킬, 피격 적립의 몬스터별 마지막 인정 시각.
        private readonly Dictionary<string, long> _lastRecognizedUtcTicks = new();
        private readonly HashSet<string> _lowLevelHalfPending = new();
        private readonly Dictionary<long, long> _lastDamagedUtcTicks = new();
        private const int DamagedHistoryPruneThreshold = 64;

        // 빌드 루트(나이트 슬래시, 아케인 볼트)는 무기를 들고 하는 기본 공격이라 처음부터 습득한 상태다.
        public PlayerSkillBook()
        {
            foreach (SkillDefinition root in SkillCatalog.All().Where(s => s.KindValue == SkillKind.Basic))
            {
                _learned[root.Id] = new SkillProgress(SkillGrade.Beginner, 1);
            }
        }

        public long Revision
        {
            get
            {
                lock (_lock)
                {
                    return _revision;
                }
            }
        }

        // 예전 레벨 해금(3/6/9/12)으로 쓰던 스킬을 습득한 것으로 만들고, 장착 무기의 스킬을 원래 슬롯 순서대로 핫바에 놓는다.
        // 한 번도 저장하지 않은 캐릭터(Revision 0)가 처음 접속할 때 한 번만 쓰는 이전이다 - 기존 캐릭터가 진행을 잃지 않게 한다.
        // 새 캐릭터(Lv1)는 아무것도 습득하지 않지만 Revision을 올려 바로 저장되게 한다. 그래서 다음 접속부터는 DB 상태를 쓰고 이전은 다시 일어나지 않는다
        // (레벨업으로 스킬을 얻는 일은 없다).
        public static PlayerSkillBook CreateFromLegacyLevel(int level, WeaponKind equippedWeapon)
        {
            var book = new PlayerSkillBook();

            lock (book._lock)
            {
                foreach (var legacy in LegacySlotSkills.Where(s => s.RequiredLevel <= level))
                {
                    if (book._learned.TryAdd(legacy.SkillId, new SkillProgress(SkillGrade.Beginner, 1)))
                    {
                        book._revision++;
                    }

                    if (legacy.Weapon == equippedWeapon)
                    {
                        book._hotbar[legacy.Slot - 1] = legacy.SkillId;
                    }
                }

                if (book._revision == 0)
                {
                    book._revision = 1;
                }
            }

            return book;
        }

        // DB에서 읽은 상태로 만든다. 카탈로그에 없는 노드(데이터에서 지워진 스킬)는 버리고 droppedSkillIds로 알린다 - 다음 저장 때 DB에서도 빠진다.
        // 핫바는 액티브 스킬이고 칸이 비어 있을 때만 놓는다. 값 범위를 벗어난 등급/레벨은 가장 가까운 유효 값으로 맞춘다.
        public static PlayerSkillBook FromSaveData(SkillSaveData data, out List<string> droppedSkillIds)
        {
            var book = new PlayerSkillBook();
            droppedSkillIds = new List<string>();

            lock (book._lock)
            {
                foreach (SkillSaveEntry entry in data.Skills)
                {
                    if (!SkillCatalog.TryGet(entry.SkillId, out SkillDefinition skill))
                    {
                        droppedSkillIds.Add(entry.SkillId);
                        continue;
                    }

                    var grade = (SkillGrade)Math.Clamp(entry.Grade, (int)SkillGrade.Beginner, (int)SkillGrade.Advanced);
                    int level = Math.Clamp(entry.Level, 1, SkillProgressionConfig.LevelsPerGrade);
                    book._learned[skill.Id] = new SkillProgress(grade, level, Math.Max(0, entry.Proficiency), Math.Max(0, entry.PromotionProgress));

                    if (entry.HotbarSlot is { } slot && slot is >= 1 and <= HotbarSize && book._hotbar[slot - 1] is null
                        && skill.KindValue == SkillKind.Active)
                    {
                        book._hotbar[slot - 1] = skill.Id;
                    }
                }

                book._revision = data.Revision;
            }

            return book;
        }

        // 저장할 상태 전체(Revision 포함). 루트도 함께 저장한다 - 루트도 등급/레벨이 오르는 노드다.
        public SkillSaveData CreateSaveData()
        {
            lock (_lock)
            {
                var entries = _learned.Select(pair =>
                {
                    int index = Array.IndexOf(_hotbar, pair.Key);
                    return new SkillSaveEntry(pair.Key, (int)pair.Value.Grade, pair.Value.Level, pair.Value.Proficiency, pair.Value.PromotionProgress,
                        index >= 0 ? index + 1 : null);
                }).ToList();

                return new SkillSaveData(_revision, entries);
            }
        }

        // 선행 조건을 검사하지 않고 습득시킨다(이전 규칙/테스트용). 이미 습득했으면 false. 플레이어 요청은 TryLearn을 쓴다.
        public bool Learn(string skillId, SkillGrade grade = SkillGrade.Beginner, int level = 1)
        {
            lock (_lock)
            {
                if (!_learned.TryAdd(skillId, new SkillProgress(grade, level)))
                {
                    return false;
                }

                _revision++;
                return true;
            }
        }

        // 플레이어의 습득 요청(비용 없음). 노드가 있고(루트 제외), 아직 습득하지 않았고, 선행 노드를 습득해 요구 단계(ParentMinStep)에
        // 도달했을 때만 초급 Lv1로 습득한다. 물리/마법 빌드와 여러 갈래에 동시에 투자할 수 있으므로 빌드/갈래 제한은 없다.
        public SkillLearnStatus TryLearn(string skillId)
        {
            if (string.IsNullOrEmpty(skillId))
            {
                return SkillLearnStatus.InvalidRequest;
            }

            if (!SkillCatalog.TryGet(skillId, out SkillDefinition skill) || skill.KindValue == SkillKind.Basic)
            {
                return SkillLearnStatus.NoSkill;
            }

            lock (_lock)
            {
                if (_learned.ContainsKey(skill.Id))
                {
                    return SkillLearnStatus.AlreadyLearned;
                }

                if (!_learned.TryGetValue(skill.Parent, out SkillProgress? parent) || parent.Step < skill.ParentMinStep)
                {
                    return SkillLearnStatus.ParentNotReady;
                }

                _learned[skill.Id] = new SkillProgress(SkillGrade.Beginner, 1);
                _revision++;
                return SkillLearnStatus.Learned;
            }
        }

        public bool TryGetProgress(string skillId, out SkillProgress progress)
        {
            lock (_lock)
            {
                return _learned.TryGetValue(skillId, out progress!);
            }
        }

        // 습득한 노드 전체(진행도 알림용 복사본).
        public List<(string SkillId, SkillProgress Progress)> GetLearned()
        {
            lock (_lock)
            {
                return _learned.Select(pair => (pair.Key, pair.Value)).ToList();
            }
        }

        public bool IsLearned(string skillId)
        {
            lock (_lock)
            {
                return _learned.ContainsKey(skillId);
            }
        }

        public bool IsOnHotbar(string skillId)
        {
            lock (_lock)
            {
                return Array.IndexOf(_hotbar, skillId) >= 0;
            }
        }

        // 핫바 복사본(빈 칸은 빈 문자열).
        public List<string> GetHotbar()
        {
            lock (_lock)
            {
                return _hotbar.Select(id => id ?? string.Empty).ToList();
            }
        }

        // 핫바 4칸을 한 번에 바꾼다. 칸마다 빈 칸이거나, 습득한 액티브 스킬이어야 하고, 같은 스킬을 두 칸에 둘 수 없다.
        // 하나라도 맞지 않으면 아무것도 바꾸지 않고 false(서버 권위: 핫바에 올린 스킬만 시전할 수 있다). 그대로인 배정은 Revision을 올리지 않는다.
        public bool TrySetHotbar(IReadOnlyList<string> skillIds)
        {
            if (skillIds.Count != HotbarSize)
            {
                return false;
            }

            var seen = new HashSet<string>();
            lock (_lock)
            {
                foreach (string id in skillIds)
                {
                    if (string.IsNullOrEmpty(id))
                    {
                        continue;
                    }

                    if (!seen.Add(id) || !_learned.ContainsKey(id)
                        || !SkillCatalog.TryGet(id, out SkillDefinition skill) || skill.KindValue != SkillKind.Active)
                    {
                        return false;
                    }
                }

                bool changed = false;
                for (int i = 0; i < HotbarSize; i++)
                {
                    string? next = string.IsNullOrEmpty(skillIds[i]) ? null : skillIds[i];
                    if (_hotbar[i] != next)
                    {
                        _hotbar[i] = next;
                        changed = true;
                    }
                }

                if (changed)
                {
                    _revision++;
                }
            }

            return true;
        }

        // 쿨다운은 스킬 id 기준이다. 같은 스킬은 무기를 바꾸거나 핫바 칸을 옮기거나 맵을 옮겨도 같은 쿨다운을 쓴다.
        public bool TryGetCooldownRemaining(string skillId, long nowUtcTicks, out TimeSpan remaining)
        {
            lock (_lock)
            {
                if (_cooldownUntilUtcTicks.TryGetValue(skillId, out long until) && nowUtcTicks < until)
                {
                    remaining = TimeSpan.FromTicks(until - nowUtcTicks);
                    return true;
                }
            }

            remaining = TimeSpan.Zero;
            return false;
        }

        public void StartCooldown(string skillId, long nowUtcTicks, float seconds)
        {
            lock (_lock)
            {
                _cooldownUntilUtcTicks[skillId] = nowUtcTicks + TimeSpan.FromSeconds(seconds).Ticks;
            }
        }

        // 끝난 시전 하나(액티브 시전 또는 기본 공격 한 번)의 숙련을 적립한다. 숙련 인정 대상 몬스터를 하나라도 맞혀야 하고(타수/대상 수와 관계없이 +1),
        // 같은 스킬은 기본 쿨다운 x RecognitionIntervalRatio 간격으로만 인정한다(쿨다운 감소로 숙련이 빨라지지 않게). 맞힌 몬스터가 모두
        // 저레벨(LowLevelGap)이면 2회당 +1이다. 같은 시전으로 승급 조건 카운터(등급별 조건, 시전당 최대 1)와 연동 패시브(BuildHit/BranchHit/ManaSpent)도 쌓는다.
        // castUtcTicks는 시전이 승인된 시각, manaSpent는 그 시전에 실제로 쓴 마나다(기본 공격은 0).
        public SkillProgressReport RecordCast(SkillDefinition skill, SkillCastOutcome outcome, int manaSpent, long castUtcTicks, SkillProgressionConfig config)
        {
            if (outcome.HitMonsterCount == 0)
            {
                return SkillProgressReport.Empty;
            }

            lock (_lock)
            {
                if (!_learned.TryGetValue(skill.Id, out SkillProgress? progress))
                {
                    return SkillProgressReport.Empty;
                }

                long interval = TimeSpan.FromSeconds(skill.CooldownSeconds * config.RecognitionIntervalRatio).Ticks;
                if (_lastRecognizedUtcTicks.TryGetValue(skill.Id, out long last) && castUtcTicks - last < interval)
                {
                    return SkillProgressReport.Empty;
                }

                _lastRecognizedUtcTicks[skill.Id] = castUtcTicks;

                int credit = 1;
                if (outcome.AllTargetsLowLevel(config.LowLevelGap))
                {
                    // 첫 번째는 보류하고 두 번째에 +1.
                    credit = _lowLevelHalfPending.Remove(skill.Id) ? 1 : 0;
                    if (credit == 0)
                    {
                        _lowLevelHalfPending.Add(skill.Id);
                    }
                }

                var report = new SkillProgressReport();
                int tier = skill.ProgressTier;
                int promotion = progress.PromotionProgress;
                if (progress.Grade < SkillGrade.Advanced && MeetsPromotionCondition(skill, progress.Grade, outcome))
                {
                    promotion = Math.Min(promotion + 1, config.PromotionCount(tier, progress.Grade));
                }

                Advance(skill.Id, progress, credit, promotion,
                    (grade, level) => config.RequiredActiveUses(tier, grade, level),
                    (grade, count) => count >= config.PromotionCount(tier, grade),
                    report);

                // 연동 패시브. 기본 공격(루트)은 빌드 적중으로 치지 않는다 - 기획서 가정(분당 10회)이 스킬 시전 기준이다.
                // 적립이 없는 패시브도 지나가며 승급 대기를 다시 확인한다(방금 연동 액티브가 승급했을 수 있다).
                foreach (SkillDefinition passive in LearnedPassives())
                {
                    int gain = credit == 0 ? 0 : passive.ProgressEventValue switch
                    {
                        PassiveProgressEvent.BuildHit when skill.KindValue == SkillKind.Active && passive.BuildValue == skill.BuildValue => 1,
                        PassiveProgressEvent.BranchHit when skill.BranchValue != SkillBranch.None && passive.BranchValue == skill.BranchValue => 1,
                        PassiveProgressEvent.ManaSpent when passive.BuildValue == skill.BuildValue => Math.Max(0, manaSpent),
                        _ => 0
                    };
                    AdvancePassive(passive, gain, config, report);
                }

                return report;
            }
        }

        // 몬스터에게 맞은 피해 한 번을 피격(Damaged) 패시브에 적립한다. 같은 몬스터에게 DamagedDedupSeconds 안에 다시 맞으면 한 번으로 친다.
        // 하수인/보상 0 몬스터와 PvP 피해는 호출측(GameRoom)이 거른다.
        public SkillProgressReport RecordDamaged(long monsterId, long nowUtcTicks, SkillProgressionConfig config)
        {
            lock (_lock)
            {
                long dedup = TimeSpan.FromSeconds(config.DamagedDedupSeconds).Ticks;
                if (_lastDamagedUtcTicks.TryGetValue(monsterId, out long last) && nowUtcTicks - last < dedup)
                {
                    return SkillProgressReport.Empty;
                }

                _lastDamagedUtcTicks[monsterId] = nowUtcTicks;
                if (_lastDamagedUtcTicks.Count > DamagedHistoryPruneThreshold)
                {
                    foreach (long stale in _lastDamagedUtcTicks.Where(pair => nowUtcTicks - pair.Value >= dedup).Select(pair => pair.Key).ToList())
                    {
                        _lastDamagedUtcTicks.Remove(stale);
                    }
                }

                var report = new SkillProgressReport();
                foreach (SkillDefinition passive in LearnedPassives())
                {
                    if (passive.ProgressEventValue == PassiveProgressEvent.Damaged)
                    {
                        AdvancePassive(passive, 1, config, report);
                    }
                }

                return report;
            }
        }

        // 이 시전이 지금 등급의 승급 조건을 채웠는지. 초급 -> 중급은 모든 스킬이 마무리 처치(시전의 마지막 타격으로 처치)다.
        // 중급 -> 고급은 역할별 조건이다(기획서 "조건 수행의 종류: 역할별 추천"). 여러 대상이 필요한 역할(관통/광역/폭발/채널)인데 최대 대상이 3 이하이거나,
        // 역할이 없는 노드(루트)는 동급 이상 처치로 대신한다.
        public static bool MeetsPromotionCondition(SkillDefinition skill, SkillGrade grade, SkillCastOutcome outcome)
        {
            if (grade == SkillGrade.Beginner)
            {
                return outcome.FinishingKill;
            }

            if (grade != SkillGrade.Intermediate)
            {
                return false;
            }

            SkillRole role = skill.RoleValue;
            bool needsMultipleTargets = role is SkillRole.Pierce or SkillRole.Area or SkillRole.Burst or SkillRole.Channel;
            if (role == SkillRole.None || (needsMultipleTargets && skill.MaxTargets <= 3))
            {
                return outcome.KilledEqualOrHigher;
            }

            return role switch
            {
                SkillRole.Poke => outcome.KilledLowHp,
                SkillRole.Focus => outcome.KilledEqualOrHigher,
                SkillRole.Combo => outcome.SameTargetTookAllHits(skill.Hits),
                SkillRole.Pierce => outcome.HitMonsterCount >= 2,
                SkillRole.Area => outcome.HitMonsterCount >= 3,
                SkillRole.Burst => outcome.Kills >= 2,
                SkillRole.Channel => outcome.Completed && outcome.HitMonsterCount >= 2,
                _ => false
            };
        }

        // 호출측이 lock(_lock)을 잡고 있어야 한다.
        private List<SkillDefinition> LearnedPassives()
        {
            var passives = new List<SkillDefinition>();
            foreach (string id in _learned.Keys)
            {
                if (SkillCatalog.TryGet(id, out SkillDefinition node) && node.KindValue == SkillKind.Passive)
                {
                    passives.Add(node);
                }
            }

            return passives;
        }

        // 패시브 승급 조건: 연동 액티브 중 하나가 다음 등급 이상이어야 한다(패시브가 액티브보다 앞서지 않게). 공통 패시브는 같은 빌드의 액티브,
        // 갈래 패시브는 그 갈래의 액티브다. 루트는 연동 액티브로 치지 않는다. 호출측이 lock(_lock)을 잡고 있어야 한다.
        private void AdvancePassive(SkillDefinition passive, int gain, SkillProgressionConfig config, SkillProgressReport report)
        {
            SkillProgress progress = _learned[passive.Id];
            PassiveProgressEvent progressEvent = passive.ProgressEventValue;
            Advance(passive.Id, progress, gain, progress.PromotionProgress,
                (grade, level) => config.RequiredPassiveProgress(progressEvent, grade, level),
                (grade, _) => HasLinkedActiveAtLeast(passive, grade + 1),
                report);
        }

        private bool HasLinkedActiveAtLeast(SkillDefinition passive, SkillGrade grade)
        {
            foreach (var (id, progress) in _learned)
            {
                if (progress.Grade >= grade && SkillCatalog.TryGet(id, out SkillDefinition node) && node.KindValue == SkillKind.Active
                    && node.BuildValue == passive.BuildValue
                    && (passive.BranchValue == SkillBranch.None || node.BranchValue == passive.BranchValue))
                {
                    return true;
                }
            }

            return false;
        }

        // 숙련도 gain을 더하고 레벨업/승급을 처리한다. 칸(required)을 채우면 다음 레벨로 가고 넘친 양은 이어진다. Lv10 칸을 채우면 canPromote를 확인해
        // 다음 등급 Lv1(숙련도/승급 카운터 0)로 오르고, 조건이 모자라면 칸이 찬 채로 승급 대기다(다음 호출에서 조건이 차면 바로 오른다).
        // 고급 Lv10이 최대라 더 쌓지 않는다. 값이 바뀌면 저장 버전(Revision)을 올리고 report에 적는다. 호출측이 lock(_lock)을 잡고 있어야 한다.
        private void Advance(string skillId, SkillProgress progress, int gain, int promotion,
            Func<SkillGrade, int, int> required, Func<SkillGrade, int, bool> canPromote, SkillProgressReport report)
        {
            SkillGrade grade = progress.Grade;
            int level = progress.Level;
            int proficiency = progress.Proficiency + gain;

            while (true)
            {
                if (grade == SkillGrade.Advanced && level >= SkillProgressionConfig.LevelsPerGrade)
                {
                    proficiency = 0;
                    break;
                }

                int need = required(grade, level);
                if (proficiency < need)
                {
                    break;
                }

                if (level < SkillProgressionConfig.LevelsPerGrade)
                {
                    proficiency -= need;
                    level++;
                    continue;
                }

                if (!canPromote(grade, promotion))
                {
                    proficiency = need;
                    break;
                }

                grade++;
                level = 1;
                proficiency = 0;
                promotion = 0;
                report.GradeUps.Add((skillId, grade));
            }

            if (grade == progress.Grade && level == progress.Level && proficiency == progress.Proficiency && promotion == progress.PromotionProgress)
            {
                return;
            }

            _learned[skillId] = new SkillProgress(grade, level, proficiency, promotion);
            _revision++;
            report.ChangedSkillIds.Add(skillId);
        }

        // 이 스킬을 쓸 때의 최종 배율: 등급/레벨 배율(SkillProgression.json) x 습득한 패시브 효과.
        // 같은 값에 걸리는 패시브끼리는 더하고 등급 배율과는 곱한다. 공격력 %는 최종 피해 배율에 곱한다.
        // 최종 쿨다운/마나 배율은 하한(MinCooldownScale/MinManaCostScale) 아래로 내려가지 않는다.
        // 최대 체력/방어력/최대 마나/마나 회복 같은 캐릭터 능력치 효과는 여기서 다루지 않는다(GetCharacterBonuses).
        public SkillModifiers GetModifiers(SkillDefinition skill, SkillProgressionConfig config)
        {
            lock (_lock)
            {
                (SkillGrade grade, int level) = _learned.TryGetValue(skill.Id, out SkillProgress? progress)
                    ? (progress.Grade, progress.Level)
                    : (SkillGrade.Beginner, 1);

                float damagePercent = 0f, attackPercent = 0f, cooldownPercent = 0f, manaPercent = 0f, lengthPercent = 0f;

                foreach (var (passiveId, passiveProgress) in _learned)
                {
                    if (!SkillCatalog.TryGet(passiveId, out SkillDefinition passive) || passive.KindValue != SkillKind.Passive)
                    {
                        continue;
                    }

                    foreach (PassiveEffectDefinition effect in passive.Effects)
                    {
                        bool applies = effect.ScopeKind switch
                        {
                            PassiveScope.Character => true,
                            PassiveScope.Build => passive.BuildValue == skill.BuildValue,
                            PassiveScope.Branch => passive.BranchValue == skill.BranchValue,
                            _ => false
                        };
                        if (!applies)
                        {
                            continue;
                        }

                        float percent = effect.Percent * config.PassiveEffectRatio(effect.UnlockGradeKind, passiveProgress.Grade, passiveProgress.Level);
                        switch (effect.StatKind)
                        {
                            case PassiveStat.SkillDamage: damagePercent += percent; break;
                            case PassiveStat.AttackPower: attackPercent += percent; break;
                            case PassiveStat.SkillCooldown: cooldownPercent += percent; break;
                            case PassiveStat.SkillManaCost: manaPercent += percent; break;
                            case PassiveStat.SkillLength: lengthPercent += percent; break;
                        }
                    }
                }

                float damage = config.DamageScale(grade, level) * (1f + damagePercent / 100f) * (1f + attackPercent / 100f);
                float cooldown = MathF.Max(config.MinCooldownScale, config.CooldownScale(grade) * (1f + cooldownPercent / 100f));
                float mana = MathF.Max(config.MinManaCostScale, config.ManaCostScale(grade) * (1f + manaPercent / 100f));
                float length = 1f + lengthPercent / 100f;
                return new SkillModifiers(damage, cooldown, mana, length);
            }
        }

        // 배운 패시브 중 적용 범위가 캐릭터 전체인 능력치 효과(MaxHp/Defense/MaxMp/ManaRegen)를 등급/레벨 비율을 곱해 더한다.
        // 같은 능력치끼리는 더하고, 최대치/회복은 PlayerCombatStats가 곱한다. 범위가 갈래/빌드인 효과는 스킬에만 의미가 있어 무시한다.
        public CharacterBonuses GetCharacterBonuses(SkillProgressionConfig config)
        {
            lock (_lock)
            {
                float maxHp = 0f, defense = 0f, maxMp = 0f, manaRegen = 0f;

                foreach (var (passiveId, passiveProgress) in _learned)
                {
                    if (!SkillCatalog.TryGet(passiveId, out SkillDefinition passive) || passive.KindValue != SkillKind.Passive)
                    {
                        continue;
                    }

                    foreach (PassiveEffectDefinition effect in passive.Effects)
                    {
                        if (effect.ScopeKind != PassiveScope.Character)
                        {
                            continue;
                        }

                        float percent = effect.Percent * config.PassiveEffectRatio(effect.UnlockGradeKind, passiveProgress.Grade, passiveProgress.Level);
                        switch (effect.StatKind)
                        {
                            case PassiveStat.MaxHp: maxHp += percent; break;
                            case PassiveStat.Defense: defense += percent; break;
                            case PassiveStat.MaxMp: maxMp += percent; break;
                            case PassiveStat.ManaRegen: manaRegen += percent; break;
                        }
                    }
                }

                return new CharacterBonuses(maxHp, defense, maxMp, manaRegen);
            }
        }
    }
}
