using System.Collections.Concurrent;
using GameServer.Combat;
using GameServer.Items;
using GameServer.Skills;
using Shared;
using Shared.Networking;
using Shared.Networking.Packets;

namespace GameServer.Networking
{
    // 액티브 스킬: 시전 승인(습득/핫바/무기/시전 잠금/쿨다운/마나), 범위 안 대상 찾기, 시전 모션 중계, 기본 공격(루트 노드) 피해.
    // 피해 적용(ApplyMonsterAttack)과 킬 보상 처리는 타격 시점에 ClientSession이 한다 - 보상 저장(KillRewardSaver)이 세션 쪽에 있기 때문이다.
    public partial class GameRoom
    {
        #region Method - Skills
        // 시전 모션이 끝나기 전에 다음 스킬 요청이 도착해도 정상 입력으로 보도록 시전 잠금에서 빼 주는 여유(초) - 패킷 지연/시계 오차 흡수용.
        private const double SkillCastLockToleranceSeconds = 0.1;

        public readonly record struct SkillCastResult(
            SkillCastStatus Status,
            SkillDefinition? Skill,
            float CooldownSeconds,
            WeaponKind Weapon,
            float X,
            float Y,
            float Z,
            float RotationY,
            long CastSerial = 0,
            long CancelSerial = 0,
            SkillModifiers Modifiers = default,
            long CastUtcTicks = 0,
            int ManaCost = 0)
        {
            public bool Accepted => Status == SkillCastStatus.Accepted;
        }

        private sealed class SkillState
        {
            public long CastLockUntilUtcTicks;

            // 시전마다 늘어나는 번호(시전 식별용).
            public long CastSerial;

            // 대쉬로 시전을 취소할 때마다 늘어난다. 시전은 승인될 때의 값을 기억하고, 값이 바뀌었으면 아직 일어나지 않은 타격을 하지 않는다
            // (ClientSession.RunSkillHitsAsync). 새 시전은 이 값을 바꾸지 않는다 - 시전 잠금 여유(0.1초) 때문에 다음 시전이 앞 시전의 마지막
            // 타격보다 먼저 승인될 수 있는데, 그때 앞 시전의 남은 타격이 사라지면 안 되기 때문이다.
            public long CancelSerial;
        }

        // 플레이어 id -> 시전 잠금/취소 상태. 시전 요청(세션 스레드)이 항목 단위로 lock한다. 방을 떠나면 지운다.
        private readonly ConcurrentDictionary<long, SkillState> _skillStates = new();

        // 플레이어 id -> 스킬 상태(습득/핫바/쿨다운). 세션이 갖고 다니는 객체를 입장(Join) 때 받아 둔다 - 쿨다운이 방이 아니라
        // 캐릭터에 붙어 있어 맵을 옮겨도 이어진다.
        private readonly ConcurrentDictionary<long, PlayerSkillBook> _skillBooks = new();

        // 스킬 시전을 시도한다. 검사 순서: 방에 있음/살아 있음 -> 스킬 id 존재(액티브) -> 습득 -> 핫바 등록 -> 무기 조건 -> 시전 잠금 -> 쿨다운 -> 마나.
        // 모두 통과하면 마나를 차감하고 쿨다운/시전 잠금을 기록한 뒤 Accepted를 돌려준다(거부되면 마나/쿨다운은 그대로).
        // 마나/쿨다운/피해/직선 길이에는 등급/레벨 배율과 습득한 패시브가 반영된다(PlayerSkillBook.GetModifiers).
        // 시전 위치는 서버가 아는 최신 위치이고 방향만 요청값(rotationY)을 쓴다.
        public SkillCastResult TryBeginSkillCast(long playerId, string skillId, float rotationY)
        {
            SkillCastResult Rejected(SkillCastStatus status, SkillDefinition? skill = null, float cooldownSeconds = 0f, WeaponKind weapon = WeaponKind.None)
                => new(status, skill, cooldownSeconds, weapon, 0f, 0f, 0f, 0f);

            if (!float.IsFinite(rotationY) || string.IsNullOrEmpty(skillId) || !_players.TryGetValue(playerId, out var entry))
            {
                return Rejected(SkillCastStatus.InvalidRequest);
            }

            PlayerInfo info = entry.Info;
            if (info.CurrentHp <= 0)
            {
                return Rejected(SkillCastStatus.Dead);
            }

            if (!SkillCatalog.TryGet(skillId, out SkillDefinition skill) || skill.KindValue != SkillKind.Active)
            {
                return Rejected(SkillCastStatus.NoSkill);
            }

            if (!_skillBooks.TryGetValue(playerId, out PlayerSkillBook? book) || !book.IsLearned(skill.Id))
            {
                return Rejected(SkillCastStatus.NotLearned, skill);
            }

            if (!book.IsOnHotbar(skill.Id))
            {
                return Rejected(SkillCastStatus.NotOnHotbar, skill);
            }

            // 물리 스킬은 그 갈래의 무기, 마법 스킬은 완드를 들고 있어야 한다. 무기 종류는 클라이언트 값이 아니라 아이템 정의로 정한다.
            WeaponKind weapon = ItemCatalog.GetWeaponKind(info.WeaponItemId);
            if (weapon != SkillCatalog.WeaponOf(skill.BranchValue))
            {
                return Rejected(SkillCastStatus.WrongWeapon, skill, weapon: weapon);
            }

            SkillModifiers modifiers = book.GetModifiers(skill, SkillProgression.Current);
            int manaCost = modifiers.ApplyManaCost(skill.ManaCost);
            float cooldownSeconds = modifiers.ApplyCooldown(skill.CooldownSeconds);

            SkillState state = _skillStates.GetOrAdd(playerId, _ => new SkillState());
            long castSerial;
            long cancelSerial;
            long now = DateTime.UtcNow.Ticks;

            lock (state)
            {
                if (now < state.CastLockUntilUtcTicks)
                {
                    return Rejected(SkillCastStatus.Casting, skill, weapon: weapon);
                }

                if (book.TryGetCooldownRemaining(skill.Id, now, out TimeSpan remaining))
                {
                    return Rejected(SkillCastStatus.OnCooldown, skill, (float)remaining.TotalSeconds, weapon);
                }

                if (!TrySpendMana(playerId, manaCost))
                {
                    // 마나 부족과 사망(TrySpendMana가 같이 거른다)을 구분해 알린다.
                    return Rejected(info.CurrentHp <= 0 ? SkillCastStatus.Dead : SkillCastStatus.NotEnoughMana, skill, weapon: weapon);
                }

                book.StartCooldown(skill.Id, now, cooldownSeconds);
                double castLock = Math.Max(0.0, skill.CastLockSeconds - SkillCastLockToleranceSeconds);
                state.CastLockUntilUtcTicks = now + TimeSpan.FromSeconds(castLock).Ticks;
                castSerial = ++state.CastSerial;
                cancelSerial = state.CancelSerial;
            }

            return new SkillCastResult(SkillCastStatus.Accepted, skill, cooldownSeconds, weapon, info.X, info.Y, info.Z, rotationY, castSerial, cancelSerial, modifiers,
                now, manaCost);
        }

        // 진행 중인 시전을 취소한다: 시전 잠금을 풀고, 아직 일어나지 않은 타격을 무효로 만든다(이미 일어난 타격은 그대로다).
        // 대쉬 성공 때(RegisterDash) 호출된다 - 회피 중심 전투라 시전 모션을 대쉬로 끊을 수 있어야 한다. 마나/쿨다운은 돌려주지 않는다.
        public void CancelSkillCast(long playerId)
        {
            if (!_skillStates.TryGetValue(playerId, out SkillState? state))
            {
                return;
            }

            lock (state)
            {
                state.CastLockUntilUtcTicks = 0;
                state.CancelSerial++;
            }
        }

        // 시전이 승인된 뒤 대쉬로 취소되지 않았는지(cancelSerial은 SkillCastResult.CancelSerial). 타격 직전에 확인한다.
        // 방을 떠났으면(상태가 지워졌으면) false다.
        public bool IsCastActive(long playerId, long cancelSerial)
        {
            if (!_skillStates.TryGetValue(playerId, out SkillState? state))
            {
                return false;
            }

            lock (state)
            {
                return state.CancelSerial == cancelSerial;
            }
        }

        // 승인된 시전을 이 플레이어를 보고 있는 사람에게 알린다(본인은 이미 로컬에서 재생했으므로 제외).
        public void BroadcastSkillCast(long playerId, SkillCastResult cast)
        {
            var broadcast = new S2CSkillCastBroadcast
            {
                PlayerId = playerId,
                SkillId = cast.Skill?.Id ?? string.Empty,
                WeaponType = (int)cast.Weapon,
                X = cast.X,
                Y = cast.Y,
                Z = cast.Z,
                RotationY = cast.RotationY
            };
            SendToViewersOfPlayer(playerId, OpCode.Game_SkillCastBroadcast, broadcast.Encode(), excludeSelf: true);
        }

        // 스킬 범위 안에 있는 살아 있는 몬스터 id를 시전 위치에서 가까운 순으로 skill.MaxTargets마리까지 돌려준다.
        // lengthScale은 직선 길이 패시브 보정(SkillModifiers.LengthScale)이다.
        public List<long> FindSkillTargets(SkillDefinition skill, float originX, float originZ, float rotationY, float lengthScale = 1f)
        {
            var hits = new List<(long MonsterId, float DistanceSquared)>();

            foreach (var (monsterId, runtime) in _monsters)
            {
                MonsterInfo info = runtime.Info;
                if (info.CurrentHp > 0 && SkillShapeTester.TryHit(skill, originX, originZ, rotationY, info.X, info.Z, out float distanceSquared, lengthScale))
                {
                    hits.Add((monsterId, distanceSquared));
                }
            }

            hits.Sort((a, b) => a.DistanceSquared.CompareTo(b.DistanceSquared));
            return hits.Take(skill.MaxTargets).Select(h => h.MonsterId).ToList();
        }

        // 한 번의 타격이 쓰는 공격력: 플레이어 공격력 x 스킬 배율 x 등급/패시브 배율(반올림, 최소 1). 방어력 차감은 ApplyMonsterAttack이 한다.
        public static int CalculateSkillAttackPower(int attackPower, SkillDefinition skill, float damageScale = 1f)
        {
            return Math.Max(1, (int)MathF.Round(attackPower * skill.DamageMultiplier * damageScale));
        }

        // 기본 공격 한 타의 공격력. 무기를 들고 있으면 빌드 루트(물리: 나이트 슬래시, 완드: 아케인 볼트)가 기본 공격을 대체하므로
        // 루트의 배율과 등급/레벨, 공격력 패시브를 적용한다. 맨손(종류 없는 무기 포함)은 예전처럼 공격력 그대로다.
        public int CalculateBasicAttackPower(long playerId, PlayerInfo attacker)
        {
            if (!TryGetBasicAttackRoot(attacker, out SkillDefinition root))
            {
                return attacker.AttackPower;
            }

            SkillModifiers modifiers = _skillBooks.TryGetValue(playerId, out PlayerSkillBook? book)
                ? book.GetModifiers(root, SkillProgression.Current)
                : SkillModifiers.None;
            return CalculateSkillAttackPower(attacker.AttackPower, root, modifiers.DamageScale);
        }

        // 들고 있는 무기의 기본 공격을 대체하는 빌드 루트(물리: 나이트 슬래시, 완드: 아케인 볼트). 맨손(종류 없는 무기 포함)이면 false.
        public static bool TryGetBasicAttackRoot(PlayerInfo attacker, out SkillDefinition root)
        {
            WeaponKind weapon = ItemCatalog.GetWeaponKind(attacker.WeaponItemId);
            SkillBuild build = weapon == WeaponKind.Wand ? SkillBuild.Magic : SkillBuild.Physical;
            root = null!;
            return weapon != WeaponKind.None && SkillCatalog.TryGetRoot(build, out root);
        }

        // 나이트 슬래시의 타격 이펙트 색을 정하는 값. 든 무기에 맞는 마스터리 패시브의 등급(1~3)이며, 배우지 않았거나
        // 나이트 슬래시를 쓰지 않는 무기(완드/맨손)면 0이다.
        public byte GetSlashMasteryGrade(long playerId, PlayerInfo attacker)
        {
            string? passiveId = ItemCatalog.GetWeaponKind(attacker.WeaponItemId) switch
            {
                WeaponKind.OneHanded => "passive_blade_mastery",
                WeaponKind.TwoHanded => "passive_titan_might",
                WeaponKind.Spear => "passive_dragonlance_mastery",
                _ => null
            };

            return passiveId != null && _skillBooks.TryGetValue(playerId, out PlayerSkillBook? book)
                && book.TryGetProgress(passiveId, out SkillProgress progress)
                ? (byte)progress.Grade
                : (byte)0;
        }

        // 패시브 능력치 보정(최대 체력/방어력/최대 마나/마나 회복)이 바뀌었으면 PlayerInfo에 반영하고, 바뀐 최대 체력은 주변에(Game_PlayerHpBroadcast),
        // 최대 마나는 본인에게 알린다. 패시브의 등급/레벨이 오르거나 새로 배울 때 부른다. 바뀐 게 없으면 아무것도 하지 않는다.
        public void RefreshPassiveStats(long playerId, PlayerSkillBook book)
        {
            if (!_players.TryGetValue(playerId, out var entry))
            {
                return;
            }

            PlayerInfo player = entry.Info;
            PassiveStatChange change = PlayerCombatStats.ApplyPassiveBonuses(player, book.GetCharacterBonuses(SkillProgression.Current));
            if (!change.Changed)
            {
                return;
            }

            if (change.HpChanged)
            {
                int currentHp;
                int maxHp;
                lock (player)
                {
                    currentHp = player.CurrentHp;
                    maxHp = player.MaxHp;
                }

                SendPlayerHp(playerId, currentHp, maxHp);
            }

            if (change.MpChanged)
            {
                SendManaUpdate(player, force: true);
            }

            SendDefenseUpdate(player);
        }

        // 서버가 계산한 본인의 방어력을 본인에게만 알린다. 클라이언트는 패시브 방어력 보정을 몰라 자체 계산이 어긋나므로 표시용으로 맞춰 준다.
        // 레벨업, 장비 변경(TryUpdateCombatStats), 패시브 습득/승급(RefreshPassiveStats) 때 부른다. 입장 직후는 Game_EnterAck의 Self.Defense가 대신한다.
        private void SendDefenseUpdate(PlayerInfo player)
        {
            int defense;
            lock (player)
            {
                defense = player.Defense;
            }

            if (!_players.TryGetValue(player.PlayerId, out var entry) || !ReferenceEquals(entry.Info, player))
            {
                return;
            }

            var update = new S2CPlayerDefenseUpdate { PlayerId = player.PlayerId, Defense = defense };
            entry.Session.Send(OpCode.Game_PlayerDefenseUpdate, update.Encode());
        }

        // 숙련 적립 결과를 알린다: 바뀐 노드의 진행도는 본인에게만(Game_SkillProgressNotify), 승급은 본인과 보고 있는 사람에게
        // (Game_SkillGradeUpBroadcast). 시전/기본 공격(ClientSession)과 피격(몬스터 AI 틱)이 같이 쓴다.
        public void NotifySkillProgress(long playerId, PlayerSkillBook book, SkillProgressReport report)
        {
            if (!report.HasChanges || !_players.TryGetValue(playerId, out var entry))
            {
                return;
            }

            RefreshPassiveStats(playerId, book);

            var notify = new S2CSkillProgressNotify();
            foreach (string skillId in report.ChangedSkillIds.Distinct())
            {
                if (book.TryGetProgress(skillId, out SkillProgress progress))
                {
                    notify.Skills.Add(ToProgressInfo(skillId, progress));
                }
            }

            entry.Session.Send(OpCode.Game_SkillProgressNotify, notify.Encode());

            foreach ((string skillId, SkillGrade grade) in report.GradeUps)
            {
                var gradeUp = new S2CSkillGradeUpBroadcast { PlayerId = playerId, SkillId = skillId, Grade = (byte)grade };
                SendToViewersOfPlayer(playerId, OpCode.Game_SkillGradeUpBroadcast, gradeUp.Encode());
            }
        }

        public static SkillProgressInfo ToProgressInfo(string skillId, SkillProgress progress) => new()
        {
            SkillId = skillId,
            Grade = (byte)progress.Grade,
            Level = (byte)progress.Level,
            Proficiency = progress.Proficiency,
            PromotionProgress = progress.PromotionProgress
        };

        // 몬스터에게 맞은 피해를 피격 패시브에 적립한다(AttackPlayer에서 호출). 하수인과 보상 경험치 0인 몬스터는 세지 않는다.
        private void RecordDamagedProgress(MonsterRuntime attacker, PlayerInfo target)
        {
            if (attacker.IsSummon || attacker.ExpReward <= 0 || !_skillBooks.TryGetValue(target.PlayerId, out PlayerSkillBook? book))
            {
                return;
            }

            SkillProgressReport report = book.RecordDamaged(attacker.Info.MonsterId, DateTime.UtcNow.Ticks, SkillProgression.Current);
            NotifySkillProgress(target.PlayerId, book, report);
        }
        #endregion
    }
}
