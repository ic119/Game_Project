using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Incheol.View.UI
{
    /// <summary>
    /// 스킬 등급 상승 팝업. 화면 위쪽 가운데에 "스킬 승급! {스킬 이름} 중급" 한 줄을 잠깐 띄웠다 사라지게 한다(기본안).
    /// 여러 개가 연달아 오면 줄을 세워 하나씩 보여 준다. 화면은 코드가 직접 만든다(UI_SkillTreeView와 같은 색/폰트).
    /// </summary>
    public class UI_SkillGradeUpPopupView : MonoBehaviour
    {
        private static readonly Color PanelColor = new Color(0.06f, 0.1f, 0.18f, 0.92f);
        private static readonly Color BorderColor = new Color(1f, 0.85f, 0.3f, 0.9f);   // #FFD94C
        private static readonly Color Gold = new Color(1f, 0.85f, 0.3f, 1f);
        private static readonly string[] GradeNames = { string.Empty, "초급", "중급", "고급" };

        private const float FadeInSeconds = 0.25f;
        private const float HoldSeconds = 2.2f;
        private const float FadeOutSeconds = 0.5f;
        private const float SlideDistance = 24f;

        private readonly Queue<(string SkillName, int Grade)> queue = new Queue<(string, int)>();
        private bool built;
        private bool playing;
        private CanvasGroup group;
        private RectTransform panel;
        private TextMeshProUGUI titleLabel;
        private TextMeshProUGUI bodyLabel;
        private Sequence sequence;

        /// <summary>스킬이 grade(2 중급, 3 고급)로 올랐음을 알린다.</summary>
        public void Show(string skillName, int grade)
        {
            EnsureBuilt();
            queue.Enqueue((skillName, Mathf.Clamp(grade, 1, 3)));
            if (!playing)
            {
                PlayNext();
            }
        }

        private void OnDestroy()
        {
            sequence?.Kill();
        }

        private void PlayNext()
        {
            if (queue.Count == 0)
            {
                playing = false;
                return;
            }

            playing = true;
            (string skillName, int grade) = queue.Dequeue();
            titleLabel.text = "스킬 승급!";
            bodyLabel.text = $"{skillName}  <color=#FFD94C>{GradeNames[grade]}</color>";

            Vector2 rest = new Vector2(0f, -150f);
            panel.anchoredPosition = rest - new Vector2(0f, SlideDistance);
            group.alpha = 0f;

            sequence?.Kill();
            sequence = DOTween.Sequence().SetUpdate(true);
            sequence.Append(DOTween.To(() => group.alpha, value => group.alpha = value, 1f, FadeInSeconds));
            sequence.Join(DOTween.To(() => panel.anchoredPosition, value => panel.anchoredPosition = value, rest, FadeInSeconds).SetEase(Ease.OutCubic));
            sequence.AppendInterval(HoldSeconds);
            sequence.Append(DOTween.To(() => group.alpha, value => group.alpha = value, 0f, FadeOutSeconds));
            sequence.OnComplete(PlayNext);
        }

        private void EnsureBuilt()
        {
            if (built)
            {
                return;
            }

            built = true;

            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60;

            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            var panelObject = new GameObject("Panel", typeof(RectTransform), typeof(CanvasGroup), typeof(Image), typeof(Outline));
            panel = (RectTransform)panelObject.transform;
            panel.SetParent(transform, false);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 1f);
            panel.pivot = new Vector2(0.5f, 1f);
            panel.sizeDelta = new Vector2(620f, 120f);

            group = panelObject.GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            panelObject.GetComponent<Image>().color = PanelColor;
            Outline outline = panelObject.GetComponent<Outline>();
            outline.effectColor = BorderColor;
            outline.effectDistance = new Vector2(2f, -2f);

            TMP_FontAsset bold = Resources.Load<TMP_FontAsset>("Fonts/Pretendard-Bold SDF");
            titleLabel = CreateLabel("Title", bold, 26, Gold, new Vector2(0f, -14f), 36f);
            bodyLabel = CreateLabel("Body", bold, 34, Color.white, new Vector2(0f, -56f), 48f);
        }

        private TextMeshProUGUI CreateLabel(string objectName, TMP_FontAsset font, float size, Color color, Vector2 position, float height)
        {
            var labelObject = new GameObject(objectName, typeof(RectTransform));
            var rect = (RectTransform)labelObject.transform;
            rect.SetParent(panel, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(-24f, height);

            TextMeshProUGUI label = labelObject.AddComponent<TextMeshProUGUI>();
            if (font != null)
            {
                label.font = font;
            }

            label.fontSize = size;
            label.color = color;
            label.alignment = TextAlignmentOptions.Center;
            label.richText = true;
            label.raycastTarget = false;
            return label;
        }
    }
}
