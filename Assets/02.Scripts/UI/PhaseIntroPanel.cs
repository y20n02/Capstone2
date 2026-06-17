using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hanok.UI
{
    /// <summary>
    /// 페이즈 진입 시 화면 중앙에 잠깐 떠서 "제N장: 페이즈명 + 설명"을 보여주는 안내 패널.
    /// Figma 디자인(272:1209) 기준:
    ///   - 1253 × 362 둥근 사각형 (radius 25, 베이지 반투명 배경 + 동양풍 4모서리 프레임)
    ///   - 제목 ZEN SERIF 60px / 본문 32px (line-height 1.4)
    ///   - 화면 페이드인 → hold → 페이드아웃 (자동)
    /// </summary>
    [DisallowMultipleComponent]
    public class PhaseIntroPanel : MonoBehaviour
    {
        [Header("Refs")]
        [Tooltip("페이드인/아웃에 쓸 패널 루트 CanvasGroup.")]
        public CanvasGroup canvasGroup;
        [Tooltip("제목 텍스트 (예: '제1장: 기단 쌓기'). spriteImage 있으면 비활성.")]
        public TMP_Text titleText;
        [Tooltip("본문 설명 텍스트. spriteImage 있으면 비활성.")]
        public TMP_Text bodyText;
        [Tooltip("PNG 통이미지 표시용 Image. Show()에 sprite 넘기면 이걸로 표시되고 텍스트는 숨김.")]
        public UnityEngine.UI.Image spriteImage;

        [Header("Timing")]
        [Tooltip("페이드인 시간 (초).")]
        public float fadeInDuration = 0.5f;
        [Tooltip("완전히 보이는 채로 머무는 시간 (초).")]
        public float holdDuration = 3.5f;
        [Tooltip("페이드아웃 시간 (초).")]
        public float fadeOutDuration = 0.6f;

        [Header("Debug")]
        public bool playOnEnableForTest = false;

        private Coroutine _routine;

        void Awake()
        {
            if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
            if (canvasGroup != null) canvasGroup.alpha = 0f;
            gameObject.SetActive(false);
        }

        void OnEnable()
        {
            if (playOnEnableForTest) Show(titleText != null ? titleText.text : "테스트 제목",
                                          bodyText  != null ? bodyText.text  : "테스트 본문");
        }

        /// <summary>외부에서 페이즈 인트로를 띄울 때 호출. sprite 있으면 PNG로, 없으면 텍스트로 표시.</summary>
        public void Show(string title, string body, Sprite sprite = null, float spriteScale = 1f)
        {
            bool useSprite = sprite != null && spriteImage != null;
            if (useSprite)
            {
                spriteImage.sprite = sprite;
                spriteImage.enabled = true;
                spriteImage.SetNativeSize();
                float scale = spriteScale > 0f ? spriteScale : 1f;
                spriteImage.rectTransform.sizeDelta *= scale;
                if (titleText != null) titleText.gameObject.SetActive(false);
                if (bodyText  != null) bodyText.gameObject.SetActive(false);
            }
            else
            {
                if (spriteImage != null) spriteImage.enabled = false;
                if (titleText != null) { titleText.gameObject.SetActive(true); titleText.text = title; }
                if (bodyText  != null) { bodyText.gameObject.SetActive(true);  bodyText.text  = body; }
            }

            if (!gameObject.activeSelf) gameObject.SetActive(true);
            if (_routine != null) StopCoroutine(_routine);
            _routine = StartCoroutine(ShowRoutine());
        }

        /// <summary>즉시 숨김 (외부에서 강제 종료).</summary>
        public void HideImmediate()
        {
            if (_routine != null) { StopCoroutine(_routine); _routine = null; }
            if (canvasGroup != null) canvasGroup.alpha = 0f;
            gameObject.SetActive(false);
        }

        private IEnumerator ShowRoutine()
        {
            if (canvasGroup == null) yield break;

            // Fade in
            float t = 0f;
            while (t < fadeInDuration)
            {
                t += Time.deltaTime;
                canvasGroup.alpha = Mathf.Clamp01(t / fadeInDuration);
                yield return null;
            }
            canvasGroup.alpha = 1f;

            // Hold
            if (holdDuration > 0f) yield return new WaitForSeconds(holdDuration);

            // Fade out
            t = 0f;
            while (t < fadeOutDuration)
            {
                t += Time.deltaTime;
                canvasGroup.alpha = 1f - Mathf.Clamp01(t / fadeOutDuration);
                yield return null;
            }
            canvasGroup.alpha = 0f;
            gameObject.SetActive(false);
            _routine = null;
        }
    }
}
