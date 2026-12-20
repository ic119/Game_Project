namespace GameServer.Skills
{
    // 시전 하나(스킬 시전 또는 기본 공격 한 번)가 숙련 인정 대상 몬스터에게 낸 결과를 모은다. 타격마다 RecordHit을 부르고,
    // 시전이 끝나면 PlayerSkillBook.RecordCast가 이 값으로 숙련 적립과 승급 조건을 판정한다.
    // 소환된 하수인, 보상 경험치 0인 대상은 호출측이 거른다(countsForProgress = false면 아무것도 세지 않는다).
    public sealed class SkillCastOutcome
    {
        private readonly Dictionary<long, int> _hitsByMonster = new();
        private readonly Dictionary<long, int> _levelByMonster = new();

        // casterLevel은 시전 시작 시점의 캐릭터 레벨이다(시전 중 처치 경험치로 레벨이 올라도 비교 기준은 바뀌지 않는다).
        public SkillCastOutcome(int casterLevel)
        {
            CasterLevel = casterLevel;
        }

        public int CasterLevel { get; }

        // 이 시전으로 처치한 몬스터 수.
        public int Kills { get; private set; }

        // 시전의 마지막 타격으로 처치했는지(초급 -> 중급 조건 "마무리 처치"). 단타 스킬과 기본 공격은 그 타격이 마지막 타격이다.
        public bool FinishingKill { get; private set; }

        // 캐릭터 레벨 이상인 몬스터를 처치했는지(동급 이상 처치).
        public bool KilledEqualOrHigher { get; private set; }

        // 공격 직전 체력 비율이 기준 이하인 몬스터를 처치했는지(견제 조건). 기준은 RecordHit의 pokeHpRatio다.
        public bool KilledLowHp { get; private set; }

        // 시전이 대쉬 취소/사망/퇴장 없이 마지막 타격까지 끝났는지(채널 조건).
        public bool Completed { get; set; }

        // 맞힌 서로 다른 몬스터 수.
        public int HitMonsterCount => _hitsByMonster.Count;

        public void RecordHit(long monsterId, bool countsForProgress, int monsterLevel, float hpRatioBeforeHit, bool killed, bool isLastHit, float pokeHpRatio)
        {
            if (!countsForProgress)
            {
                return;
            }

            _hitsByMonster[monsterId] = _hitsByMonster.GetValueOrDefault(monsterId) + 1;
            _levelByMonster[monsterId] = monsterLevel;

            if (!killed)
            {
                return;
            }

            Kills++;
            FinishingKill |= isLastHit;
            KilledEqualOrHigher |= monsterLevel >= CasterLevel;
            KilledLowHp |= hpRatioBeforeHit <= pokeHpRatio;
        }

        // 한 대상이 시전의 모든 타수(hits)를 맞았는지(연타 조건).
        public bool SameTargetTookAllHits(int hits) => _hitsByMonster.Values.Any(count => count >= hits);

        // 맞힌 몬스터가 모두 캐릭터보다 gap 레벨 이상 낮은지(숙련 절반 인정). 맞힌 몬스터가 없으면 false.
        public bool AllTargetsLowLevel(int gap) => _levelByMonster.Count > 0 && _levelByMonster.Values.All(level => level <= CasterLevel - gap);
    }
}
