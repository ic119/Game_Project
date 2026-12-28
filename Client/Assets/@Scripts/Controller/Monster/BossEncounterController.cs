using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using Incheol.Modules;
using Incheol.Utils;
using UnityEngine;

namespace Incheol.Controller
{
    /// <summary>
    /// 보스 몬스터에 붙는 보스전 연출. 내 캐릭터와의 거리로 보스전 시작/이탈을 정하고, 체력이 구간을 넘으면 전환 연출을 낸다.
    /// 화면 UI는 RemoteMonsterManager의 이벤트를 받는 쪽이 그린다.
    /// </summary>
    [RequireComponent(typeof(RemoteMonsterController))]
    public class BossEncounterController : MonoBehaviour
    {
        private const float AuraHeight = 1.5f;
        private const float AuraRange = 7f;
        private const float AuraFadeSeconds = 0.6f;

        private RemoteMonsterController monster;
        private RemoteMonsterManager owner;
        private BossPresentationData data;
        private List<int> thresholds;
        private Light aura;
        private int phase;
        private bool engaged;

        public RemoteMonsterController Monster => monster;
        public IReadOnlyList<int> PhaseThresholds => thresholds;
        public BossPresentationData Presentation => data;

        public void Initialize(RemoteMonsterManager manager, BossPresentationData presentation)
        {
            owner = manager;
            data = presentation;
            monster = GetComponent<RemoteMonsterController>();
            thresholds = data.phases.Select(style => style.hpPercent).ToList();

            // 이미 체력이 깎인 보스를 만났으면 지난 구간은 조용히 적용한다.
            phase = BossPhase.IndexFor(monster.CurrentHp, monster.MaxHp, thresholds);
            ApplyAura();

            monster.OnHpChanged += HandleHpChanged;
        }

        private void Update()
        {
            if (monster == null || data == null)
            {
                return;
            }

            if (monster.IsDead)
            {
                End(defeated: true);
                FadeAura(0f);
                enabled = false;
                return;
            }

            Transform player = CameraOrbitController.Instance != null ? CameraOrbitController.Instance.FollowTarget : null;
            if (player == null)
            {
                return;
            }

            Vector3 offset = player.position - transform.position;
            offset.y = 0f;
            float distance = offset.magnitude;

            if (!engaged && distance <= data.engageRadius)
            {
                engaged = true;
                if (owner != null)
                {
                    owner.StartBossEncounter(this, data);
                }
            }
            else if (engaged && distance > data.leaveRadius)
            {
                End(defeated: false);
            }
        }

        private void OnDestroy()
        {
            if (monster != null)
            {
                monster.OnHpChanged -= HandleHpChanged;
            }

            End(defeated: false);
        }

        private void End(bool defeated)
        {
            if (!engaged)
            {
                return;
            }

            engaged = false;
            if (owner != null)
            {
                owner.EndBossEncounter(this, defeated);
            }
        }

        private void HandleHpChanged(int currentHp, int maxHp)
        {
            int next = BossPhase.IndexFor(currentHp, maxHp, thresholds);
            if (next == phase)
            {
                return;
            }

            bool advanced = next > phase;
            phase = next;
            ApplyAura();

            if (advanced && currentHp > 0 && owner != null)
            {
                owner.StartBossPhase(this, data.phases[phase - 1]);
            }
        }

        private void ApplyAura()
        {
            if (phase <= 0)
            {
                FadeAura(0f);
                return;
            }

            BossPhaseStyle style = data.phases[phase - 1];
            if (aura == null)
            {
                var child = new GameObject("BossAura");
                child.transform.SetParent(transform, false);
                child.transform.localPosition = Vector3.up * AuraHeight;
                aura = child.AddComponent<Light>();
                aura.type = LightType.Point;
                aura.range = AuraRange;
                aura.intensity = 0f;
            }

            aura.color = style.auraColor;
            FadeAura(style.auraIntensity);
        }

        private void FadeAura(float intensity)
        {
            if (aura == null)
            {
                return;
            }

            aura.DOKill();
            aura.DOIntensity(intensity, AuraFadeSeconds).SetLink(aura.gameObject);
        }
    }
}
