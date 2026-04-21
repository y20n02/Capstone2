using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

/// <summary>
/// Prologue 단계 컨트롤러 (이미지 기반).
/// 3개의 스프라이트를 순차적으로 페이드인 → 홀드 → 페이드아웃.
/// 끝나면 ScenarioManager.AdvancePhase() 호출.
///
/// 사용법:
///   1. Canvas 안에 Panel + Image 구성
///   2. Image 가진 오브젝트에 CanvasGroup 추가
///   3. 이 스크립트 붙이고 canvasGroup, targetImage, pageSprites 할당
///   4. Phase 1(Prologue)의 activateOnEnter에 루트 패널 드래그
/// </summary>
public class PrologueController : MonoBehaviour
{
    [Header("UI 참조")]
    [Tooltip("페이드용 CanvasGroup (Image 오브젝트에 부착)")]
    public CanvasGroup canvasGroup;

    [Tooltip("스프라이트를 표시할 Image 컴포넌트")]
    public Image targetImage;

    [Header("페이지 스프라이트 (1→2→3 순서)")]
    public Sprite[] pageSprites;

    [Header("타이밍 (초)")]
    public float fadeInDuration = 0.8f;
    public float holdDuration = 3.5f;
    public float fadeOutDuration = 0.6f;
    public float gapBetweenPages = 0.2f;

    [Header("완료")]
    public UnityEvent onPrologueComplete;

    [Tooltip("완료 후 자동으로 ScenarioManager.AdvancePhase() 호출")]
    public bool autoAdvanceOnComplete = true;

    void OnEnable()
    {
        if (canvasGroup == null || targetImage == null)
        {
            Debug.LogWarning("[PrologueController] canvasGroup 또는 targetImage 미할당");
            return;
        }
        if (pageSprites == null || pageSprites.Length == 0)
        {
            Debug.LogWarning("[PrologueController] pageSprites 비어있음");
            return;
        }
        canvasGroup.alpha = 0f;
        StartCoroutine(PlaySequence());
    }

    void OnDisable()
    {
        StopAllCoroutines();
    }

    IEnumerator PlaySequence()
    {
        for (int i = 0; i < pageSprites.Length; i++)
        {
            if (pageSprites[i] == null) continue;

            targetImage.sprite = pageSprites[i];
            // SetNativeSize 제거 — RectTransform의 Stretch 설정을 따르도록

            yield return Fade(0f, 1f, fadeInDuration);
            yield return new WaitForSeconds(holdDuration);
            yield return Fade(1f, 0f, fadeOutDuration);

            if (i < pageSprites.Length - 1)
                yield return new WaitForSeconds(gapBetweenPages);
        }

        onPrologueComplete?.Invoke();

        if (autoAdvanceOnComplete && ScenarioManager.Instance != null)
            ScenarioManager.Instance.AdvancePhase();
    }

    IEnumerator Fade(float from, float to, float duration)
    {
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            canvasGroup.alpha = Mathf.Lerp(from, to, t / duration);
            yield return null;
        }
        canvasGroup.alpha = to;
    }
}
