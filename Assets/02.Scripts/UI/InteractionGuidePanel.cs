using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Hanok.UI
{
    /// <summary>
    /// 페이즈 인트로 후 카메라 전환이 끝난 뒤 화면 모서리에 떠 있는 인터랙션 가이드.
    /// Figma 디자인(272:1265 "기단") 기준:
    ///   - 상단 중앙 타이틀 (ZEN SERIF 36pt, #f2ebdf)
    ///   - 좌상 가이드 박스 458×140 (베이지 반투명 + 헤더 칩 + 본문 + 화살표)
    ///   - 우상 액션 버튼 "(헤더) 모션 설명" (말풍선 배경)
    /// 페이드인 후 페이즈 끝까지 유지. 페이즈 변경 시 자동 페이드아웃.
    /// </summary>
    [DisallowMultipleComponent]
    public class InteractionGuidePanel : MonoBehaviour
    {
        [Header("Refs")]
        public CanvasGroup canvasGroup;
        [Tooltip("상단 중앙 페이즈 타이틀 (예: '제1장: 기단 쌓기').")]
        public TMP_Text titleText;
        [Tooltip("좌상 가이드 박스 헤더 칩 (예: '기단'). guideSprite 있으면 비활성.")]
        public TMP_Text headerChipText;
        [Tooltip("좌상 가이드 박스 본문. guideSprite 있으면 비활성.")]
        public TMP_Text bodyText;
        [Tooltip("우상 액션 버튼 라벨. actionSprite 있으면 비활성.")]
        public TMP_Text actionButtonText;
        [Tooltip("우상 액션 버튼. 클릭 시 모션 가이드(영상/애니메이션) 재생.")]
        public Button actionButton;

        [Header("PNG override (Figma export)")]
        [Tooltip("상단 타이틀 PNG 표시용 Image. 셋되고 titleSprite 넘어오면 titleText 대신 표시.")]
        public Image titleImage;
        [Tooltip("가이드 박스 배경 Image (GuideBox 자체). 페이즈별 guideBoxBgSprite로 교체, 비우면 기본 복구.")]
        public Image guideBoxBackground;
        private Sprite _guideBoxDefaultSprite;
        [Tooltip("가이드 박스→부재 연결 점선 Image (독립 위치). connectorSprite 있는 페이즈에서만 표시.")]
        public Image connectorImage;
        [Tooltip("좌상 가이드 박스 전체 통 PNG. 셋되면 headerChip+bodyText 무시.")]
        public Image guideImage;
        [Tooltip("우상 액션 버튼 라벨 PNG. 셋되면 actionButtonText 무시 (말풍선 배경은 유지).")]
        public Image actionImage;
        [Tooltip("액션 버튼 말풍선 배경 Image (ActionButton 자체). 페이즈별 actionBubbleSprite로 교체, 비우면 기본 복구.")]
        public Image actionBubbleBackground;
        private Sprite _actionBubbleDefault;

        [Header("Per-phase layout")]
        [Tooltip("페이즈별로 위치를 옮길 가이드 박스 루트 (예: GuideBox). Show()의 guideOffset이 이 RectTransform에 적용됨.")]
        public RectTransform guideBoxRoot;
        private Vector2 _guideBoxHome;
        [Tooltip("페이즈별로 위치를 옮길 액션 버튼 루트 (예: ActionButton). Show()의 actionOffset이 적용됨.")]
        public RectTransform actionButtonRoot;
        private Vector2 _actionButtonHome;

        [Header("Timing")]
        public float fadeInDuration = 0.5f;
        public float fadeOutDuration = 0.4f;

        [Header("Events")]
        [Tooltip("우상 액션 버튼이 눌렸을 때 (예: 모션 데모 영상 재생).")]
        public UnityEvent OnActionButtonClicked;

        private Coroutine _routine;

        void Awake()
        {
            if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
            if (canvasGroup != null) canvasGroup.alpha = 0f;
            if (guideBoxRoot != null) _guideBoxHome = guideBoxRoot.anchoredPosition;
            if (actionButtonRoot != null) _actionButtonHome = actionButtonRoot.anchoredPosition;
            if (guideBoxBackground != null) _guideBoxDefaultSprite = guideBoxBackground.sprite;
            if (actionBubbleBackground != null) _actionBubbleDefault = actionBubbleBackground.sprite;
            if (actionButton != null)
            {
                actionButton.onClick.RemoveListener(HandleActionClick);
                actionButton.onClick.AddListener(HandleActionClick);
            }
            gameObject.SetActive(false);
        }

        /// <summary>가이드를 띄움. sprite 있으면 PNG로 대체.</summary>
        public void Show(string title, string headerChip, string body, string actionLabel = null,
                         Sprite guideSprite = null, Sprite actionSprite = null, Vector2 guideOffset = default,
                         Sprite titleSprite = null, bool showGuideBox = true, Vector2 actionOffset = default,
                         Sprite boxBgSprite = null, Sprite bubbleSprite = null, Sprite connectorSprite = null)
        {
            // 페이즈별 액션 말풍선 배경 (없으면 기본 복구)
            if (actionBubbleBackground != null) actionBubbleBackground.sprite = bubbleSprite != null ? bubbleSprite : _actionBubbleDefault;
            // 페이즈별 연결 점선 (connectorSprite 있을 때만 표시)
            if (connectorImage != null)
            {
                if (connectorSprite != null) { connectorImage.sprite = connectorSprite; connectorImage.enabled = true; }
                else connectorImage.enabled = false;
            }
            // 좌상 가이드 박스 표시 여부 (페이즈별로 박스만 끌 수 있음)
            if (guideBoxRoot != null) guideBoxRoot.gameObject.SetActive(showGuideBox);
            // 페이즈별 액션 버튼 위치 (기본 위치 + 오프셋)
            if (actionButtonRoot != null) actionButtonRoot.anchoredPosition = _actionButtonHome + actionOffset;
            // 페이즈별 가이드 박스 배경 (없으면 기본 복구)
            if (guideBoxBackground != null) guideBoxBackground.sprite = boxBgSprite != null ? boxBgSprite : _guideBoxDefaultSprite;

            // 상단 타이틀 — sprite 있으면 PNG로, 없으면 텍스트
            if (titleSprite != null && titleImage != null)
            {
                titleImage.sprite = titleSprite;
                titleImage.enabled = true;
                if (titleText != null) titleText.gameObject.SetActive(false);
            }
            else
            {
                if (titleImage != null) titleImage.enabled = false;
                if (titleText != null) { titleText.gameObject.SetActive(true); titleText.text = title; }
            }

            // 페이즈별 가이드 박스 위치 (기본 위치 + 오프셋)
            if (guideBoxRoot != null) guideBoxRoot.anchoredPosition = _guideBoxHome + guideOffset;

            // 헤더 칩은 항상 텍스트로 유지 (PNG로 안 추출되는 부분)
            if (headerChipText != null) { headerChipText.transform.parent.gameObject.SetActive(true); headerChipText.enabled = true; headerChipText.text = headerChip; }

            // 본문 자리 — sprite 있으면 PNG로 대체, 없으면 텍스트
            if (guideSprite != null && guideImage != null)
            {
                guideImage.sprite = guideSprite;
                guideImage.enabled = true;
                if (bodyText != null) bodyText.gameObject.SetActive(false);
            }
            else
            {
                if (guideImage != null) guideImage.enabled = false;
                if (bodyText != null) { bodyText.gameObject.SetActive(true); bodyText.text = body; }
            }

            // ActionButton 자리
            string fullActionLabel = string.IsNullOrEmpty(actionLabel) ? $"{headerChip} 모션 설명" : actionLabel;
            if (actionSprite != null && actionImage != null)
            {
                actionImage.sprite = actionSprite;
                actionImage.enabled = true;
                if (actionButtonText != null) actionButtonText.gameObject.SetActive(false);
            }
            else
            {
                if (actionImage != null) actionImage.enabled = false;
                if (actionButtonText != null) { actionButtonText.gameObject.SetActive(true); actionButtonText.text = fullActionLabel; }
            }

            // 액션 버튼 자체에 CanvasGroup이 있으면(모션영상 종료 시 MotionDemoVideo.hideWithVideo가 0으로 내리는 케이스 — 예: 목재)
            // 패널을 새로 띄울 때마다 다시 보이게 리셋. 공유 패널이 여러 페이즈에 쓰여도 버튼이 숨은 채 남지 않도록.
            if (actionButtonRoot != null)
            {
                var actionCg = actionButtonRoot.GetComponent<CanvasGroup>();
                if (actionCg != null) { actionCg.alpha = 1f; actionCg.interactable = true; actionCg.blocksRaycasts = true; }
            }

            if (!gameObject.activeSelf) gameObject.SetActive(true);
            if (_routine != null) StopCoroutine(_routine);
            _routine = StartCoroutine(FadeIn());
        }

        /// <summary>가이드 페이드아웃 후 비활성.</summary>
        public void Hide()
        {
            if (!gameObject.activeSelf) return;
            if (_routine != null) StopCoroutine(_routine);
            _routine = StartCoroutine(FadeOut());
        }

        public void HideImmediate()
        {
            if (_routine != null) { StopCoroutine(_routine); _routine = null; }
            if (canvasGroup != null) canvasGroup.alpha = 0f;
            gameObject.SetActive(false);
        }

        private IEnumerator FadeIn()
        {
            if (canvasGroup == null) yield break;
            float t = 0f;
            while (t < fadeInDuration)
            {
                t += Time.deltaTime;
                canvasGroup.alpha = Mathf.Clamp01(t / fadeInDuration);
                yield return null;
            }
            canvasGroup.alpha = 1f;
            _routine = null;
        }

        private IEnumerator FadeOut()
        {
            if (canvasGroup == null) yield break;
            float t = 0f;
            float startA = canvasGroup.alpha;
            while (t < fadeOutDuration)
            {
                t += Time.deltaTime;
                canvasGroup.alpha = Mathf.Lerp(startA, 0f, t / fadeOutDuration);
                yield return null;
            }
            canvasGroup.alpha = 0f;
            gameObject.SetActive(false);
            _routine = null;
        }

        private void HandleActionClick()
        {
            OnActionButtonClicked?.Invoke();
        }
    }
}
