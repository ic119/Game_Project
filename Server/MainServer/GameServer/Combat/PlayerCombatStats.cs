using GameServer.Skills;
using Shared.Networking.Packets;

namespace GameServer.Combat
{
    // 접속 중인 플레이어(PlayerInfo)의 전투 스탯(공격력/방어력/최대 체력)을 갱신하는 규칙. 입장, 장비 변경, 레벨업 세 곳이 모두
    // 같은 계산(CombatStatCalculator)을 "처음부터 다시" 하도록 한 곳에 모았다.
    //
    // 레벨업이나 장비 변경이 증분(+n)으로 값을 고치면, 두 이벤트가 겹칠 때(예: 장비를 바꾸는 비동기 재조회가 끝나는 순간 레벨업)
    // 성장 보너스가 두 번 더해지거나 되돌아간다. 그래서 PlayerInfo에 서버 전용 기준값(BaseStr/BaseAgi/장비 보너스)을 두고,
    // 값이 바뀔 때마다 "현재 레벨 + 기준값"으로 절대값을 다시 계산한다. PlayerInfo.CurrentHp와 같은 이유로 PlayerInfo 인스턴스를
    // lock으로 보호한다(GameRoom.TryDamagePlayer와 같은 규칙) - 몬스터 AI 틱, 여러 세션이 동시에 만진다.
    // ApplyPassiveBonuses 결과: 값이 바뀌었는지, 최대 체력/최대 마나가 바뀌었는지(호출측이 알림을 보낼지 정한다).
    public readonly record struct PassiveStatChange(bool Changed, bool HpChanged, bool MpChanged);

    public static class PlayerCombatStats
    {
        // 입장(Game_EnterRequest)과 장비 변경(Game_StatUpdateRequest 재조회 결과) 때: DB 스냅샷의 기본 str/agi와 장비 보너스를
        // 기준값으로 저장하고, 현재 레벨 기준으로 공격력/방어력을 다시 계산한다.
        // 레벨은 snapshot.Level(DB, 킬 보상 저장이 늦으면 이전 레벨)이 아니라 info.Level(서버 메모리, 접속 중 오른 레벨)을 쓴다 -
        // 입장 시에는 호출측이 info.Level을 snapshot.Level로 먼저 채워 둔다.
        // 최대 체력은 건드리지 않는다. 입장 때는 재접속 시 이어받은 체력과 함께 호출측이 정하고, 장비 변경으로는 바뀌지 않는다
        // (agi가 바뀌는 기능이 생기면 함께 갱신해야 한다).
        public static void ApplySnapshot(PlayerInfo info, CharacterSnapshot snapshot)
        {
            (int equipmentAttack, int equipmentDefense) = CombatStatCalculator.CalculateEquipmentBonus(snapshot);

            lock (info)
            {
                info.BaseStr = snapshot.Str;
                info.BaseAgi = snapshot.Agi;
                info.BaseIntel = snapshot.Intel;
                info.EquipmentAttackBonus = equipmentAttack;
                info.EquipmentDefenseBonus = equipmentDefense;
                Recalculate(info);
            }
        }

        // 레벨업 후: info.Level이 이미 새 레벨로 바뀐 상태에서 호출한다. 공격력/방어력/최대 체력/최대 마나를 새 레벨 기준으로 다시 계산하고
        // 체력과 마나를 가득 채운다(기존 레벨업 동작과 같다). 바뀐 (현재 체력, 최대 체력)을 돌려줘 호출측이 알림을 보낸다 -
        // 마나는 ReadMana로 읽어 본인에게 따로 알린다.
        public static (int CurrentHp, int MaxHp) ApplyLevelUp(PlayerInfo info)
        {
            lock (info)
            {
                Recalculate(info);
                info.MaxHp = CombatStatCalculator.ApplyPercent(CombatStatCalculator.CalculateMaxHp(info.BaseAgi, info.Level), info.PassiveMaxHpPercent);
                info.CurrentHp = info.MaxHp;
                info.MaxMp = CombatStatCalculator.ApplyPercent(CombatStatCalculator.CalculateMaxMp(info.BaseIntel, info.Level), info.PassiveMaxMpPercent);
                info.CurrentMp = info.MaxMp;
                info.ManaRegenRemainder = 0f;
                return (info.CurrentHp, info.MaxHp);
            }
        }

        // 패시브 능력치 보정(PlayerSkillBook.GetCharacterBonuses)을 PlayerInfo에 넣고 방어력/최대 체력/최대 마나를 처음부터 다시 계산한다.
        // 최대치가 바뀌면 현재 체력/마나는 비율을 유지한다(살아 있으면 최소 1) - 입장 직후(가득 찬 상태, 이어받은 상태)에도 같은 규칙이라
        // 다시 접속하거나 패시브를 올려 공짜로 회복할 수 없다. 레벨업은 별도로 가득 채운다(ApplyLevelUp). 바뀐 값이 없으면 Changed=false.
        public static PassiveStatChange ApplyPassiveBonuses(PlayerInfo info, CharacterBonuses bonuses)
        {
            lock (info)
            {
                bool changed = info.PassiveMaxHpPercent != bonuses.MaxHpPercent || info.PassiveDefensePercent != bonuses.DefensePercent
                    || info.PassiveMaxMpPercent != bonuses.MaxMpPercent || info.PassiveManaRegenPercent != bonuses.ManaRegenPercent;
                if (!changed)
                {
                    return default;
                }

                info.PassiveMaxHpPercent = bonuses.MaxHpPercent;
                info.PassiveDefensePercent = bonuses.DefensePercent;
                info.PassiveMaxMpPercent = bonuses.MaxMpPercent;
                info.PassiveManaRegenPercent = bonuses.ManaRegenPercent;

                Recalculate(info);

                int newMaxHp = CombatStatCalculator.ApplyPercent(CombatStatCalculator.CalculateMaxHp(info.BaseAgi, info.Level), info.PassiveMaxHpPercent);
                int newMaxMp = CombatStatCalculator.ApplyPercent(CombatStatCalculator.CalculateMaxMp(info.BaseIntel, info.Level), info.PassiveMaxMpPercent);
                bool hpChanged = newMaxHp != info.MaxHp;
                bool mpChanged = newMaxMp != info.MaxMp;

                if (hpChanged)
                {
                    info.CurrentHp = ScaleCurrent(info.CurrentHp, info.MaxHp, newMaxHp);
                    info.MaxHp = newMaxHp;
                }

                if (mpChanged)
                {
                    info.CurrentMp = ScaleCurrent(info.CurrentMp, info.MaxMp, newMaxMp);
                    info.MaxMp = newMaxMp;
                }

                return new PassiveStatChange(true, hpChanged, mpChanged);
            }
        }

        private static int ScaleCurrent(int current, int oldMax, int newMax)
        {
            if (current <= 0 || oldMax <= 0)
            {
                return Math.Max(0, Math.Min(current, newMax));
            }

            return Math.Clamp((int)MathF.Round((float)current * newMax / oldMax), 1, newMax);
        }

        // 현재 마나와 최대 마나를 한 번에(같은 시점 값으로) 읽는다. 마나는 몬스터 AI 틱/세션 스레드가 함께 만지므로 lock 안에서 읽는다.
        public static (int CurrentMp, int MaxMp) ReadMana(PlayerInfo info)
        {
            lock (info)
            {
                return (info.CurrentMp, info.MaxMp);
            }
        }

        // 호출측이 lock(info)을 잡고 있어야 한다.
        private static void Recalculate(PlayerInfo info)
        {
            (info.AttackPower, info.Defense) = CombatStatCalculator.Calculate(
                info.BaseStr, info.BaseAgi, info.Level, info.EquipmentAttackBonus, info.EquipmentDefenseBonus);
            info.Defense = CombatStatCalculator.ApplyPercent(info.Defense, info.PassiveDefensePercent);
        }
    }
}
