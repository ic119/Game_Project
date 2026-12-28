using System.Collections.Generic;

namespace Incheol.Utils
{
    /// <summary>
    /// 보스 체력이 몇 번째 구간인지 계산한다. 서버 BossPatternPlanner.PhaseIndexFor와 같은 규칙(체력 비율 올림, "이하"면 다음 구간).
    /// </summary>
    public static class BossPhase
    {
        /// <summary>0이면 첫 구간(전환 없음), n이면 thresholds[n - 1] 구간.</summary>
        public static int IndexFor(int currentHp, int maxHp, IReadOnlyList<int> thresholds)
        {
            if (maxHp <= 0 || thresholds == null)
            {
                return 0;
            }

            long percent = (currentHp * 100L + maxHp - 1) / maxHp;

            int index = 0;
            for (int i = 0; i < thresholds.Count; i++)
            {
                if (percent <= thresholds[i])
                {
                    index = i + 1;
                }
            }

            return index;
        }
    }
}
