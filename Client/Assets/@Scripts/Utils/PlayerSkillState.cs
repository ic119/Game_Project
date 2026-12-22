using System;
using System.Collections.Generic;

namespace Incheol.Utils
{
    // 본인 캐릭터의 스킬 진행도(습득한 노드와 등급/레벨)와 핫바(숫자 1~4)를 서버가 알려 준 대로 담는다.
    // 서버가 권위이므로 여기 값은 표시와 낙관적 시전 사전 검사에만 쓴다(서버가 같은 조건을 다시 판정한다).
    // 입장 직후에 오는 스킬북/핫바 패킷은 플레이어 오브젝트가 생기기 전에 올 수 있어서, 컨트롤러가 아니라 GameServerConnectManager가 이 상태를 들고 있다.
    // Unity 의존이 없어 서버 테스트 프로젝트가 그대로 링크한다.
    public sealed class PlayerSkillState
    {
        public const int HotbarSize = 4;

        public const int LevelsPerGrade = 10;

        // 서버 SkillProgression.json의 activeGrades 쿨다운/마나 배율(등급 1 초급, 2 중급, 3 고급). SkillTableParityTests가 같은 값인지 검사한다.
        // 패시브 보정은 서버만 알아서 여기엔 없다 - 서버가 승인하면 응답의 쿨다운 값으로 맞춘다.
        private static readonly float[] CooldownScaleByGrade = { 1f, 1f, 0.95f, 0.90f };
        private static readonly float[] ManaCostScaleByGrade = { 1f, 1f, 1.05f, 1.10f };

        // 서버 S2CSkillBookNotify의 SkillProgressInfo 한 건.
        public readonly struct Progress
        {
            public Progress(string skillId, int grade, int level, int proficiency, int promotionProgress)
            {
                SkillId = skillId;
                Grade = grade;
                Level = level;
                Proficiency = proficiency;
                PromotionProgress = promotionProgress;
            }

            public string SkillId { get; }

            // 1 초급, 2 중급, 3 고급.
            public int Grade { get; }

            // 등급 안의 1~10.
            public int Level { get; }

            public int Proficiency { get; }
            public int PromotionProgress { get; }

            // 초급 Lv1 = 1, 고급 Lv10 = 30. 서버 선행 조건(parentMinStep)과 같은 단위.
            public int Step => (Grade - 1) * LevelsPerGrade + Level;
        }

        private readonly Dictionary<string, Progress> skills = new Dictionary<string, Progress>();
        private readonly string[] hotbar = new string[HotbarSize];

        public PlayerSkillState()
        {
            ClearHotbar();
        }

        /// <summary>습득/진행도/핫바가 바뀔 때마다 한 번 발생한다. UI가 다시 그리는 데 쓴다.</summary>
        public event Action Changed;

        public IReadOnlyDictionary<string, Progress> Skills => skills;

        /// <summary>서버가 전체 목록으로 알려 줬을 때(입장/습득 직후) 통째로 바꾼다.</summary>
        public void ReplaceAll(IEnumerable<Progress> entries)
        {
            skills.Clear();
            Merge(entries);
            Changed?.Invoke();
        }

        /// <summary>바뀐 노드만 알려 줬을 때(숙련도 적립/승급) 같은 id의 진행도만 바꾼다.</summary>
        public void Update(IEnumerable<Progress> entries)
        {
            Merge(entries);
            Changed?.Invoke();
        }

        /// <summary>서버 핫바를 그대로 받는다. 4칸보다 짧으면 나머지는 빈 칸이고, 길면 앞 4칸만 쓴다.</summary>
        public void SetHotbar(IReadOnlyList<string> skillIds)
        {
            ClearHotbar();
            for (int i = 0; i < HotbarSize && skillIds != null && i < skillIds.Count; i++)
            {
                hotbar[i] = skillIds[i] ?? string.Empty;
            }

            Changed?.Invoke();
        }

        /// <summary>접속이 끊기거나 캐릭터가 바뀔 때 모두 비운다.</summary>
        public void Clear()
        {
            skills.Clear();
            ClearHotbar();
            Changed?.Invoke();
        }

        public bool IsLearned(string skillId) => !string.IsNullOrEmpty(skillId) && skills.ContainsKey(skillId);

        public bool TryGetProgress(string skillId, out Progress progress)
        {
            if (string.IsNullOrEmpty(skillId))
            {
                progress = default;
                return false;
            }

            return skills.TryGetValue(skillId, out progress);
        }

        /// <summary>핫바 슬롯(1~4)에 등록된 스킬 id. 빈 칸이거나 범위 밖이면 빈 문자열.</summary>
        public string GetHotbarSkill(int slot)
        {
            return slot is >= 1 and <= HotbarSize ? hotbar[slot - 1] : string.Empty;
        }

        /// <summary>스킬이 등록된 핫바 슬롯(1~4). 등록돼 있지 않으면 0.</summary>
        public int GetHotbarSlot(string skillId)
        {
            if (string.IsNullOrEmpty(skillId))
            {
                return 0;
            }

            for (int i = 0; i < HotbarSize; i++)
            {
                if (hotbar[i] == skillId)
                {
                    return i + 1;
                }
            }

            return 0;
        }

        public bool HasAnyHotbarSkill()
        {
            foreach (string id in hotbar)
            {
                if (!string.IsNullOrEmpty(id))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>이 스킬의 현재 등급 기준 쿨다운(초). 습득하지 않았으면 기준값 그대로다.</summary>
        public float GetCooldownSeconds(string skillId, float baseCooldownSeconds)
        {
            return baseCooldownSeconds * CooldownScale(GradeOf(skillId));
        }

        /// <summary>이 스킬의 현재 등급 기준 마나 소모. 서버와 같이 반올림하고 최소 1이다.</summary>
        public int GetManaCost(string skillId, int baseManaCost)
        {
            return Math.Max(1, (int)Math.Round(baseManaCost * ManaCostScale(GradeOf(skillId))));
        }

        // 피해 배율(표시용). 등급 안에서 Lv1 -> Lv10 선형 보간이다. 서버 SkillProgression.json의 damageLv1/damageLv10과 같다.
        private static readonly float[] DamageLv1ByGrade = { 1f, 1.00f, 1.22f, 1.44f };
        private static readonly float[] DamageLv10ByGrade = { 1f, 1.18f, 1.40f, 1.62f };

        public static float DamageScale(int grade, int level)
        {
            int g = ClampGrade(grade);
            float t = (Math.Min(Math.Max(level, 1), LevelsPerGrade) - 1) / (float)(LevelsPerGrade - 1);
            return DamageLv1ByGrade[g] + (DamageLv10ByGrade[g] - DamageLv1ByGrade[g]) * t;
        }

        public static float CooldownScale(int grade) => CooldownScaleByGrade[ClampGrade(grade)];

        public static float ManaCostScale(int grade) => ManaCostScaleByGrade[ClampGrade(grade)];

        private int GradeOf(string skillId)
        {
            return TryGetProgress(skillId, out Progress progress) ? progress.Grade : 1;
        }

        private static int ClampGrade(int grade) => Math.Min(Math.Max(grade, 1), 3);

        private void Merge(IEnumerable<Progress> entries)
        {
            if (entries == null)
            {
                return;
            }

            foreach (Progress progress in entries)
            {
                if (!string.IsNullOrEmpty(progress.SkillId))
                {
                    skills[progress.SkillId] = progress;
                }
            }
        }

        private void ClearHotbar()
        {
            for (int i = 0; i < HotbarSize; i++)
            {
                hotbar[i] = string.Empty;
            }
        }
    }
}
