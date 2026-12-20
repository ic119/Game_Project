using GameServer.Logging;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace GameServer.Skills
{
    // 티어 하나의 액티브 숙련 요구 횟수(그 레벨에서 다음 레벨로 오르는 데 필요한 "몬스터를 맞힌 시전" 수)와 승급 조건 횟수.
    // 초급/중급은 Lv1~Lv10의 10칸(Lv10 칸을 채우면 승급 조건을 확인), 고급은 Lv10이 최대라 Lv1~Lv9의 9칸이다.
    public class ActiveTierCurve
    {
        public int Tier { get; init; }
        public List<int> Beginner { get; init; } = new();
        public List<int> Intermediate { get; init; } = new();
        public List<int> Advanced { get; init; } = new();

        // 초급 -> 중급: 그 스킬로 마무리 처치한 횟수.
        public int PromotionToIntermediate { get; init; }

        // 중급 -> 고급: 역할별 조건(기획서 "조건 수행의 종류")을 채운 횟수.
        public int PromotionToAdvanced { get; init; }
    }

    // 등급별 액티브 성능 배율(기준값 = SkillDefinitions.json의 초급 Lv1 값). 피해는 Lv1 -> Lv10 선형 보간, 쿨다운/마나는 등급 안에서 고정이다.
    public class ActiveGradeScale
    {
        public string Grade { get; init; } = string.Empty;
        public float DamageLv1 { get; init; }
        public float DamageLv10 { get; init; }
        public float CooldownScale { get; init; }
        public float ManaCostScale { get; init; }
    }

    // 등급별 패시브 효과 비율(효과의 최대값에 곱한다). Main = 주 효과(초급부터), Sub1 = 부 효과 1(중급부터), Sub2 = 부 효과 2(고급부터).
    // 아직 열리지 않은 부 효과는 0이다.
    public class PassiveGradeCurve
    {
        public string Grade { get; init; } = string.Empty;
        public float MainLv1 { get; init; }
        public float MainLv10 { get; init; }
        public float Sub1Lv1 { get; init; }
        public float Sub1Lv10 { get; init; }
        public float Sub2Lv1 { get; init; }
        public float Sub2Lv10 { get; init; }
    }

    // 패시브 레벨별 요구량 비율(%). 등급 합계(PassiveEventTotals)에 곱한다. 초급/중급 10칸, 고급 9칸이며 각각 합이 100이다.
    public class PassiveLevelShares
    {
        public List<float> Beginner { get; init; } = new();
        public List<float> Intermediate { get; init; } = new();
        public List<float> Advanced { get; init; } = new();
    }

    // 적립 사건별 패시브 등급 합계 요구량.
    public class PassiveEventTotals
    {
        public string Event { get; init; } = string.Empty;
        public int Beginner { get; init; }
        public int Intermediate { get; init; }
        public int Advanced { get; init; }
    }

    // Skills/SkillProgression.json. 숙련 요구량과 등급 배율은 밸런싱 대상이라 코드가 아니라 이 파일로 조정한다(기획서 가안 값으로 시작).
    public class SkillProgressionConfig
    {
        public const int LevelsPerGrade = 10;

        public List<ActiveTierCurve> ActiveTiers { get; init; } = new();
        public List<ActiveGradeScale> ActiveGrades { get; init; } = new();
        public List<PassiveGradeCurve> PassiveGrades { get; init; } = new();
        public PassiveLevelShares PassiveLevelShares { get; init; } = new();
        public List<PassiveEventTotals> PassiveEventTotals { get; init; } = new();

        // 같은 스킬의 숙련을 다시 인정하는 최소 간격 = 기본 쿨다운 x 이 비율. 쿨다운 감소 효과로 숙련 속도가 빨라지지 않게 한다.
        public float RecognitionIntervalRatio { get; init; }

        // 한 시전에 맞힌 몬스터가 모두 캐릭터보다 이 레벨 이상 낮으면 숙련을 절반(2회당 +1)만 인정한다.
        public int LowLevelGap { get; init; }

        // 견제(Poke) 스킬의 중급 -> 고급 조건: 공격 직전 체력 비율이 이 값 이하인 몬스터를 그 스킬로 처치.
        public float PokeKillHpRatio { get; init; }

        // 피격(Damaged) 패시브 적립: 같은 몬스터에게 이 시간(초) 안에 다시 맞으면 한 번으로 친다.
        public float DamagedDedupSeconds { get; init; }

        // 패시브/등급 보정을 모두 곱한 최종 쿨다운/마나 소모 배율의 하한.
        public float MinCooldownScale { get; init; }
        public float MinManaCostScale { get; init; }

        // 이 레벨에서 다음 레벨(또는 승급)로 가는 데 필요한 적중 시전 수. 고급 Lv10(최대)은 0.
        public int RequiredActiveUses(int tier, SkillGrade grade, int level)
        {
            List<int> cells = GradeCells(ActiveTiers.First(t => t.Tier == tier), grade);
            return level <= cells.Count ? cells[level - 1] : 0;
        }

        // 승급 조건 횟수. from은 승급 전 등급(Beginner 또는 Intermediate). 고급은 0.
        public int PromotionCount(int tier, SkillGrade from)
        {
            ActiveTierCurve curve = ActiveTiers.First(t => t.Tier == tier);
            return from switch
            {
                SkillGrade.Beginner => curve.PromotionToIntermediate,
                SkillGrade.Intermediate => curve.PromotionToAdvanced,
                _ => 0
            };
        }

        public float DamageScale(SkillGrade grade, int level)
        {
            ActiveGradeScale scale = ActiveGrade(grade);
            return Lerp(scale.DamageLv1, scale.DamageLv10, level);
        }

        public float CooldownScale(SkillGrade grade) => ActiveGrade(grade).CooldownScale;

        public float ManaCostScale(SkillGrade grade) => ActiveGrade(grade).ManaCostScale;

        // 이 패시브 레벨에서 다음 레벨로 가는 데 필요한 적립량(최소 1). 고급 Lv10(최대)은 0.
        public int RequiredPassiveProgress(PassiveProgressEvent progressEvent, SkillGrade grade, int level)
        {
            PassiveEventTotals totals = PassiveEventTotals.First(t => string.Equals(t.Event, progressEvent.ToString(), StringComparison.OrdinalIgnoreCase));
            List<float> shares = grade switch
            {
                SkillGrade.Beginner => PassiveLevelShares.Beginner,
                SkillGrade.Intermediate => PassiveLevelShares.Intermediate,
                _ => PassiveLevelShares.Advanced
            };
            if (level > shares.Count)
            {
                return 0;
            }

            int total = grade switch
            {
                SkillGrade.Beginner => totals.Beginner,
                SkillGrade.Intermediate => totals.Intermediate,
                _ => totals.Advanced
            };
            return Math.Max(1, (int)MathF.Round(total * shares[level - 1] / 100f));
        }

        // 효과의 최대값에 곱할 비율(0~1). unlockGrade 등급에 아직 오르지 않았으면 0.
        public float PassiveEffectRatio(SkillGrade unlockGrade, SkillGrade grade, int level)
        {
            if (grade < unlockGrade)
            {
                return 0f;
            }

            PassiveGradeCurve curve = PassiveGrades.First(c => GradeOf(c.Grade) == grade);
            return unlockGrade switch
            {
                SkillGrade.Beginner => Lerp(curve.MainLv1, curve.MainLv10, level),
                SkillGrade.Intermediate => Lerp(curve.Sub1Lv1, curve.Sub1Lv10, level),
                _ => Lerp(curve.Sub2Lv1, curve.Sub2Lv10, level)
            };
        }

        // 등급/레벨 <-> 단계(초급 Lv1 = 1, 고급 Lv10 = 30). 선행 조건(ParentMinStep) 비교에 쓴다.
        public static int ToStep(SkillGrade grade, int level) => ((int)grade - 1) * LevelsPerGrade + level;

        public static (SkillGrade Grade, int Level) FromStep(int step)
            => ((SkillGrade)((step - 1) / LevelsPerGrade + 1), (step - 1) % LevelsPerGrade + 1);

        private ActiveGradeScale ActiveGrade(SkillGrade grade) => ActiveGrades.First(g => GradeOf(g.Grade) == grade);

        private static List<int> GradeCells(ActiveTierCurve curve, SkillGrade grade) => grade switch
        {
            SkillGrade.Beginner => curve.Beginner,
            SkillGrade.Intermediate => curve.Intermediate,
            _ => curve.Advanced
        };

        // Lv1 -> Lv10 선형 보간.
        private static float Lerp(float lv1, float lv10, int level)
            => lv1 + (lv10 - lv1) * (Math.Clamp(level, 1, LevelsPerGrade) - 1) / (LevelsPerGrade - 1);

        internal static SkillGrade GradeOf(string value) => Enum.Parse<SkillGrade>(value, ignoreCase: true);
    }

    // Skills/SkillProgression.json을 부팅 시 한 번 로드하고 검증한다(SkillCatalog와 같은 방식). 값이 빠졌거나 범위를 벗어나면 시작을 거부한다.
    public static class SkillProgression
    {
        private static readonly ILogger Log = GameLog.For("GameServer.Skills.SkillProgression");

        private const string FileName = "SkillProgression.json";
        private const int AdvancedCells = SkillProgressionConfig.LevelsPerGrade - 1;

        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
        private static readonly object InitLock = new();

        private static SkillProgressionConfig? _current;

        public static SkillProgressionConfig Current
        {
            get
            {
                EnsureLoaded();
                return _current!;
            }
        }

        public static void EnsureLoaded()
        {
            if (_current != null)
            {
                return;
            }

            lock (InitLock)
            {
                if (_current != null)
                {
                    return;
                }

                // 스킬 정의와 달리 기본값으로 대신할 수 없다(요구량 없이는 숙련/승급을 판정할 수 없다).
                string path = Path.Combine(AppContext.BaseDirectory, "Skills", FileName);
                SkillProgressionConfig config;
                try
                {
                    config = JsonSerializer.Deserialize<SkillProgressionConfig>(File.ReadAllText(path), JsonOptions)
                        ?? throw new InvalidOperationException("내용이 비어 있습니다.");
                }
                catch (Exception exception) when (exception is not InvalidOperationException)
                {
                    throw new InvalidOperationException($"스킬 성장 설정 파일 로드 실패 : {path}", exception);
                }

                Validate(config);
                _current = config;
                Log.LogInformation("스킬 성장 설정 로드 완료");
            }
        }

        // 테스트에서 따로 부를 수 있게 공개한다. 잘못된 값이 있으면 InvalidOperationException.
        public static void Validate(SkillProgressionConfig config)
        {
            for (int tier = 1; tier <= SkillCatalog.MaxTier; tier++)
            {
                List<ActiveTierCurve> matches = config.ActiveTiers.Where(t => t.Tier == tier).ToList();
                Require(matches.Count == 1, $"ActiveTiers에 {tier}티어가 정확히 하나 있어야 합니다.");
                ActiveTierCurve curve = matches[0];
                RequireCells(curve.Beginner, SkillProgressionConfig.LevelsPerGrade, $"{tier}티어 초급");
                RequireCells(curve.Intermediate, SkillProgressionConfig.LevelsPerGrade, $"{tier}티어 중급");
                RequireCells(curve.Advanced, AdvancedCells, $"{tier}티어 고급");
                Require(curve.PromotionToIntermediate > 0 && curve.PromotionToAdvanced > 0, $"{tier}티어 승급 조건 횟수는 0보다 커야 합니다.");
            }
            Require(config.ActiveTiers.Count == SkillCatalog.MaxTier, $"ActiveTiers는 1~{SkillCatalog.MaxTier}티어만 가져야 합니다.");

            foreach (SkillGrade grade in Enum.GetValues<SkillGrade>())
            {
                List<ActiveGradeScale> scales = config.ActiveGrades.Where(g => TryGrade(g.Grade) == grade).ToList();
                Require(scales.Count == 1, $"ActiveGrades에 {grade}이(가) 정확히 하나 있어야 합니다.");
                ActiveGradeScale scale = scales[0];
                Require(scale.DamageLv1 > 0f && scale.DamageLv10 >= scale.DamageLv1, $"{grade} 피해 배율은 0보다 크고 Lv10이 Lv1 이상이어야 합니다.");
                Require(scale.CooldownScale > 0f && scale.ManaCostScale > 0f, $"{grade} 쿨다운/마나 배율은 0보다 커야 합니다.");

                List<PassiveGradeCurve> curves = config.PassiveGrades.Where(g => TryGrade(g.Grade) == grade).ToList();
                Require(curves.Count == 1, $"PassiveGrades에 {grade}이(가) 정확히 하나 있어야 합니다.");
                PassiveGradeCurve curve = curves[0];
                RequireRatio(curve.MainLv1, curve.MainLv10, true, $"{grade} 주 효과");
                RequireRatio(curve.Sub1Lv1, curve.Sub1Lv10, grade >= SkillGrade.Intermediate, $"{grade} 부 효과 1");
                RequireRatio(curve.Sub2Lv1, curve.Sub2Lv10, grade >= SkillGrade.Advanced, $"{grade} 부 효과 2");
            }
            Require(config.ActiveGrades.Count == 3 && config.PassiveGrades.Count == 3, "ActiveGrades/PassiveGrades는 초급/중급/고급 3개만 가져야 합니다.");

            RequireShares(config.PassiveLevelShares.Beginner, SkillProgressionConfig.LevelsPerGrade, "초급");
            RequireShares(config.PassiveLevelShares.Intermediate, SkillProgressionConfig.LevelsPerGrade, "중급");
            RequireShares(config.PassiveLevelShares.Advanced, AdvancedCells, "고급");

            foreach (PassiveProgressEvent progressEvent in Enum.GetValues<PassiveProgressEvent>())
            {
                List<PassiveEventTotals> totals = config.PassiveEventTotals
                    .Where(t => string.Equals(t.Event, progressEvent.ToString(), StringComparison.OrdinalIgnoreCase)).ToList();
                Require(totals.Count == 1, $"PassiveEventTotals에 {progressEvent}이(가) 정확히 하나 있어야 합니다.");
                Require(totals[0].Beginner > 0 && totals[0].Intermediate > 0 && totals[0].Advanced > 0, $"{progressEvent} 등급 합계는 0보다 커야 합니다.");
            }
            Require(config.PassiveEventTotals.Count == Enum.GetValues<PassiveProgressEvent>().Length, "PassiveEventTotals에 알 수 없는 사건이 있습니다.");

            Require(config.RecognitionIntervalRatio is > 0f and <= 1f, "RecognitionIntervalRatio는 0 초과 1 이하여야 합니다.");
            Require(config.LowLevelGap >= 1, "LowLevelGap은 1 이상이어야 합니다.");
            Require(config.PokeKillHpRatio is > 0f and < 1f, "PokeKillHpRatio는 0 초과 1 미만이어야 합니다.");
            Require(config.DamagedDedupSeconds >= 0f, "DamagedDedupSeconds는 0 이상이어야 합니다.");
            Require(config.MinCooldownScale is > 0f and <= 1f && config.MinManaCostScale is > 0f and <= 1f, "MinCooldownScale/MinManaCostScale은 0 초과 1 이하여야 합니다.");
        }

        private static SkillGrade? TryGrade(string value)
            => Enum.TryParse(value, ignoreCase: true, out SkillGrade grade) && Enum.IsDefined(grade) && !int.TryParse(value, out _) ? grade : null;

        private static void RequireCells(List<int> cells, int count, string label)
        {
            Require(cells.Count == count, $"{label} 요구 횟수는 {count}칸이어야 합니다(현재 {cells.Count}칸).");
            Require(cells.All(c => c > 0), $"{label} 요구 횟수는 모두 0보다 커야 합니다.");
        }

        private static void RequireShares(List<float> shares, int count, string label)
        {
            Require(shares.Count == count && shares.All(s => s > 0f), $"패시브 {label} 레벨 비율은 0보다 큰 값 {count}개여야 합니다.");
            Require(MathF.Abs(shares.Sum() - 100f) <= 0.5f, $"패시브 {label} 레벨 비율의 합이 100이 아닙니다({shares.Sum():0.##}).");
        }

        // 열린 효과는 0 < Lv1 <= Lv10 <= 1, 아직 열리지 않은 효과는 둘 다 0.
        private static void RequireRatio(float lv1, float lv10, bool unlocked, string label)
        {
            Require(unlocked ? lv1 > 0f && lv1 <= lv10 && lv10 <= 1f : lv1 == 0f && lv10 == 0f,
                unlocked ? $"{label} 비율은 0 < Lv1 <= Lv10 <= 1이어야 합니다." : $"{label}는 이 등급에서 열리지 않으므로 0이어야 합니다.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException($"스킬 성장 설정 오류: {message}");
            }
        }
    }
}
