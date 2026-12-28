using System.Collections.Generic;
using DG.Tweening;
using Incheol.Controller;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Incheol.View.UI
{
    /// <summary>
    /// 연출 HUD - 상단의 보스 전용 체력바(페이즈 눈금 포함), 화면 중앙 배너, 맵 입장 암전. 언제 보일지는 Presenter(GameSceneManager)가 정한다.
    /// </summary>
    public class UI_BossHudView : MonoBehaviour
    {
        private const float BannerFadeInSeconds = 0.3f;
        private const float BannerHoldSeconds = 1.6f;
        private const float BannerFadeOutSeconds = 0.5f;
        private const float FadeInHoldSeconds = 0.3f;
        private const float FadeInSeconds = 1f;

        [Header("체력바")]
        [SerializeField] private GameObject barContainer;
        [SerializeField] private TextMeshProUGUI nameLabel;
        [SerializeField] private Slider hpSlider;
        [SerializeField] private TextMeshProUGUI hpValueLabel;
        [SerializeField] private RectTransform[] phaseMarks;

        [Tooltip("보스 체력바가 보이는 동안 아래로 밀어 둘 UI(일반 대상 정보창).")]
        [SerializeField] private RectTransform pushedDown;
        [SerializeField] private float pushedDownDistance = 140f;

        [Header("배너")]
        [SerializeField] private CanvasGroup banner;
        [SerializeField] private TextMeshProUGUI bannerTitle;
        [SerializeField] private TextMeshProUGUI bannerSubtitle;

        [Header("맵 입장")]
        [SerializeField] private CanvasGroup fadeCover;

        private RemoteMonsterController boss;
        private UI_HpBarHitEffect hpHitEffect;
        private Sequence bannerSequence;
        private Tween fadeTween;
        private bool isPushedDown;

        public bool IsShowingBoss(RemoteMonsterController monster) => monster != null && boss == monster;

        private void Awake()
        {
            if (barContainer != null)
            {
                barContainer.SetActive(false);
            }

            if (banner != null)
            {
                banner.alpha = 0f;
                banner.gameObject.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            bannerSequence?.Kill();
            fadeTween?.Kill();
            Unsubscribe();
        }

        public void Show(RemoteMonsterController target, IReadOnlyList<int> phaseThresholds)
        {
            Unsubscribe();
            boss = target;

            if (boss == null || barContainer == null)
            {
                return;
            }

            barContainer.SetActive(true);
            SetPushedDown(true);
            nameLabel.text = boss.DisplayName;
            PlacePhaseMarks(phaseThresholds);

            if (hpHitEffect == null)
            {
                hpSlider.TryGetComponent(out hpHitEffect);
            }

            // 처음 값을 채울 때는 피격 연출을 재생하지 않는다.
            if (hpHitEffect != null)
            {
                hpHitEffect.SkipNextChange();
            }

            boss.OnHpChanged += RefreshHp;
            RefreshHp(boss.CurrentHp, boss.MaxHp);
        }

        /// <summary>target이 지금 표시 중인 보스일 때만 체력바를 숨긴다.</summary>
        public void Hide(RemoteMonsterController target)
        {
            if (!ReferenceEquals(boss, target))
            {
                return;
            }

            Unsubscribe();
            boss = null;
            SetPushedDown(false);

            if (barContainer != null)
            {
                barContainer.SetActive(false);
            }
        }

        public void ShowBanner(string title, string subtitle)
        {
            if (banner == null)
            {
                return;
            }

            bannerTitle.text = title;
            bannerSubtitle.text = subtitle;

            bannerSequence?.Kill();
            banner.gameObject.SetActive(true);
            banner.alpha = 0f;
            banner.transform.localScale = Vector3.one * 1.15f;

            // DOTween의 UI 확장(CanvasGroup.DOFade)은 이 어셈블리에서 참조하지 않으므로 DOTween.To를 쓴다.
            bannerSequence = DOTween.Sequence()
                .Append(DOTween.To(() => banner.alpha, value => banner.alpha = value, 1f, BannerFadeInSeconds))
                .Join(banner.transform.DOScale(1f, BannerFadeInSeconds).SetEase(Ease.OutCubic))
                .AppendInterval(BannerHoldSeconds)
                .Append(DOTween.To(() => banner.alpha, value => banner.alpha = value, 0f, BannerFadeOutSeconds))
                .OnComplete(() => banner.gameObject.SetActive(false))
                .SetUpdate(true)
                .SetLink(banner.gameObject, LinkBehaviour.KillOnDestroy);
        }

        /// <summary>검은 화면에서 밝아지면서 맵 이름을 띄운다. 슬로모션 등 게임 속도와 무관하게 실시간으로 재생한다.</summary>
        public void PlayMapIntro(string title, string subtitle)
        {
            if (fadeCover != null)
            {
                fadeTween?.Kill();
                fadeCover.gameObject.SetActive(true);
                fadeCover.alpha = 1f;
                fadeTween = DOTween.To(() => fadeCover.alpha, value => fadeCover.alpha = value, 0f, FadeInSeconds)
                    .SetDelay(FadeInHoldSeconds)
                    .SetUpdate(true)
                    .OnComplete(() => fadeCover.gameObject.SetActive(false))
                    .SetLink(fadeCover.gameObject, LinkBehaviour.KillOnDestroy);
            }

            ShowBanner(title, subtitle);
        }

        private void SetPushedDown(bool pushed)
        {
            if (pushedDown == null || isPushedDown == pushed)
            {
                return;
            }

            isPushedDown = pushed;
            pushedDown.anchoredPosition += Vector2.up * (pushed ? -pushedDownDistance : pushedDownDistance);
        }

        private void PlacePhaseMarks(IReadOnlyList<int> thresholds)
        {
            for (int i = 0; i < phaseMarks.Length; i++)
            {
                bool used = thresholds != null && i < thresholds.Count;
                phaseMarks[i].gameObject.SetActive(used);
                if (!used)
                {
                    continue;
                }

                float ratio = thresholds[i] / 100f;
                phaseMarks[i].anchorMin = new Vector2(ratio, phaseMarks[i].anchorMin.y);
                phaseMarks[i].anchorMax = new Vector2(ratio, phaseMarks[i].anchorMax.y);
                phaseMarks[i].anchoredPosition = Vector2.zero;
            }
        }

        private void RefreshHp(int currentHp, int maxHp)
        {
            hpSlider.maxValue = Mathf.Max(1, maxHp);
            hpSlider.value = currentHp;
            hpValueLabel.text = $"{currentHp}/{maxHp}";
        }

        private void Unsubscribe()
        {
            if (boss is not null)
            {
                boss.OnHpChanged -= RefreshHp;
            }
        }
    }
}
