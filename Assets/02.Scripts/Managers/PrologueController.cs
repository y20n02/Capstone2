using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

/// <summary>
/// Prologue ?④퀎 而⑦듃濡ㅻ윭 (?대?吏 湲곕컲).
/// 3媛쒖쓽 ?ㅽ봽?쇱씠?몃? ?쒖감?곸쑝濡??섏씠?쒖씤 ????????섏씠?쒖븘??
/// ?앸굹硫?ScenarioManager.AdvancePhase() ?몄텧.
///
/// ?ъ슜踰?
///   1. Canvas ?덉뿉 Panel + Image 援ъ꽦
///   2. Image 媛吏??ㅻ툕?앺듃??CanvasGroup 異붽?
///   3. ???ㅽ겕由쏀듃 遺숈씠怨?canvasGroup, targetImage, pageSprites ?좊떦
///   4. Phase 1(Prologue)??activateOnEnter??猷⑦듃 ?⑤꼸 ?쒕옒洹?
/// </summary>
public class PrologueController : MonoBehaviour
{
    [Header("UI 李몄“")]
    [Tooltip("?섏씠?쒖슜 CanvasGroup (Image ?ㅻ툕?앺듃??遺李?")]
    public CanvasGroup canvasGroup;

    [Tooltip("?ㅽ봽?쇱씠?몃? ?쒖떆??Image 而댄룷?뚰듃")]
    public Image targetImage;

    [Header("?섏씠吏 ?ㅽ봽?쇱씠??(1???? ?쒖꽌)")]
    public Sprite[] pageSprites;

    [Header("??대컢 (珥?")]
    public float fadeInDuration = 0.8f;
    public float holdDuration = 3.5f;
    public float fadeOutDuration = 0.6f;
    public float gapBetweenPages = 0.2f;

    [Header("?꾨즺")]
    public UnityEvent onPrologueComplete;

    [Tooltip("?꾨즺 ???먮룞?쇰줈 ScenarioManager.AdvancePhase() ?몄텧")]
    public bool autoAdvanceOnComplete = true;

    void OnEnable()
    {
        if (canvasGroup == null || targetImage == null)
        {
            Debug.LogWarning("[PrologueController] canvasGroup or targetImage is missing.");
            return;
        }
        if (pageSprites == null || pageSprites.Length == 0)
        {
            Debug.LogWarning("[PrologueController] pageSprites 鍮꾩뼱?덉쓬");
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
            // SetNativeSize ?쒓굅 ??RectTransform??Stretch ?ㅼ젙???곕Ⅴ?꾨줉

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
