using System;
using System.Collections;
using System.Collections.Generic;
using Incheol.Controller;
using UnityEngine;

namespace Incheol.Modules
{
    // 보스전 시작/페이즈 전환/종료. 판단은 BossEncounterController가 하고, 여기서는 월드 연출을 재생하고 UI에 알린다.
    public partial class RemoteMonsterManager
    {
        // 등장 연출을 이미 본 보스. 시야를 벗어났다 돌아오면 체력바만 다시 띄운다.
        private readonly HashSet<long> introducedBossIds = new();
        private Coroutine slowMotion;

        public event Action<BossEncounterController> BossEncounterStarted;
        public event Action<BossEncounterController, bool> BossEncounterEnded;

        /// <summary>배너를 띄울 때 발생한다. 인자는 (제목, 부제).</summary>
        public event Action<string, string> BossAnnounced;

        #region Method
        private void AttachBossEncounter(RemoteMonsterController controller, MonsterData monsterData)
        {
            BossPresentationData presentation = monsterData.bossPresentation;
            if (presentation == null || !presentation.enabled)
            {
                return;
            }

            if (ObjectPoolManager.Instance != null)
            {
                Preload(presentation.intro);
                presentation.phases.ForEach(style => Preload(style.effect));
            }

            controller.gameObject.AddComponent<BossEncounterController>().Initialize(this, presentation);
        }

        public void StartBossEncounter(BossEncounterController encounter, BossPresentationData presentation)
        {
            BossEncounterStarted?.Invoke(encounter);

            RemoteMonsterController monster = encounter.Monster;
            if (!introducedBossIds.Add(monster.MonsterId))
            {
                return;
            }

            PlayBossShout(monster, presentation.intro);
            BossAnnounced?.Invoke(monster.DisplayName, presentation.introSubtitle);
        }

        public void StartBossPhase(BossEncounterController encounter, BossPhaseStyle style)
        {
            RemoteMonsterController monster = encounter.Monster;
            PlayBossShout(monster, style.effect);
            BossAnnounced?.Invoke(monster.DisplayName, style.banner);
        }

        public void EndBossEncounter(BossEncounterController encounter, bool defeated)
        {
            BossEncounterEnded?.Invoke(encounter, defeated);

            if (defeated)
            {
                CelebrateClear(encounter);
            }
        }

        private void CelebrateClear(BossEncounterController encounter)
        {
            BossPresentationData presentation = encounter.Presentation;
            RemoteMonsterController monster = encounter.Monster;
            if (presentation == null || monster == null || string.IsNullOrEmpty(presentation.clearTitle))
            {
                return;
            }

            PlayEffect(presentation.clear, monster.transform.position, monster.transform.rotation, 0f);
            BossAnnounced?.Invoke(presentation.clearTitle, string.Format(presentation.clearSubtitle, monster.DisplayName));
            StartSlowMotion(presentation.slowMotionScale, presentation.slowMotionSeconds);
        }

        // 서버 시각(ServerClock)은 실시간 기준이라 timeScale을 낮춰도 보간과 동기화에는 영향이 없다.
        private void StartSlowMotion(float scale, float seconds)
        {
            if (scale >= 1f || seconds <= 0f || !isActiveAndEnabled)
            {
                return;
            }

            RestoreTimeScale();
            slowMotion = StartCoroutine(SlowMotion(scale, seconds));
        }

        private IEnumerator SlowMotion(float scale, float seconds)
        {
            Time.timeScale = scale;
            yield return new WaitForSecondsRealtime(seconds);
            Time.timeScale = 1f;
            slowMotion = null;
        }

        // 슬로모션 도중 씬을 떠나도 게임이 느린 채로 남지 않게 한다.
        private void RestoreTimeScale()
        {
            if (slowMotion == null)
            {
                return;
            }

            StopCoroutine(slowMotion);
            slowMotion = null;
            Time.timeScale = 1f;
        }


        private void PlayBossShout(RemoteMonsterController monster, BossImpactEffect effect)
        {
            // 스킬 예고 중에는 포효 모션이 공격 모션을 밀어내지 않게 이펙트만 낸다.
            if (!bossIndicators.ContainsKey(monster.MonsterId))
            {
                monster.PlayTaunt();
            }

            PlayEffect(effect, monster.transform.position, monster.transform.rotation, 0f);
        }
        #endregion
    }
}
