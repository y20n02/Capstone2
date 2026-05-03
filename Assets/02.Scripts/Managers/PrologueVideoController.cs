using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// Phase 1 (Prologue) — 오프닝 영상 자동 재생 컨트롤러.
///
/// ● VideoClip이 할당되어 있으면 → 페이드인 → 영상 재생 → 페이드아웃
/// ● VideoClip이 없으면 (placeholder) → 페이드인 → 빈 화면 N초 대기 → 페이드아웃
/// ● 끝나면 ScenarioManager.AdvancePhase() 자동 호출.
///
/// 사용법:
///   1. Prologue_Phase1 오브젝트에 이 스크립트 + VideoPlayer 부착
///   2. 하위 Canvas에 RawImage (영상 표시) + CanvasGroup (페이드) 배치
///   3. 영상이 준비되면 Inspector에서 videoClip 할당
/// </summary>
public class PrologueVideoController : MonoBehaviour
{
    [Header("UI")]
    [Tooltip("페이드용 CanvasGroup (Canvas 또는 패널에 부착)")]
    public CanvasGroup canvasGroup;

    [Tooltip("영상을 표시할 RawImage")]
    public RawImage videoDisplay;

    [Header("Video")]
    [Tooltip("오프닝 영상 클립 — 없으면 placeholder 모드 (빈 화면 대기)")]
    public VideoClip videoClip;

    [Header("타이밍")]
    public float fadeInDuration      = 0.8f;
    public float fadeOutDuration     = 0.8f;

    [Header("완료")]
    public bool autoAdvanceOnComplete = true;

    // ── 내부 ──────────────────────────────────────────────
    private RenderTexture _rt;
    private bool _videoEnded;

    void Awake()
    {
        // VideoPlayer가 활성화 즉시 재생하지 않도록 차단
        var vp = GetComponent<VideoPlayer>();
        if (vp != null)
        {
            vp.playOnAwake = false;
            vp.Stop();
        }
    }

    void OnEnable()
    {
        // VideoPlayer 즉시 재생 방지 (재진입 대비)
        var vp = GetComponent<VideoPlayer>();
        if (vp != null) vp.Stop();

        if (canvasGroup != null) canvasGroup.alpha = 0f;

        // RawImage를 검정으로 초기화 (영상 시작 전 하얀 깜빡임 방지)
        if (videoDisplay != null)
            videoDisplay.color = Color.black;

        Debug.Log("[PrologueVideo] OnEnable — videoClip=" + (videoClip != null ? videoClip.name : "null"));
        StartCoroutine(PlaySequence());
    }

    void OnDisable()
    {
        StopAllCoroutines();
        StopVideo();
    }

    // ── 메인 시퀀스 ───────────────────────────────────────
    IEnumerator PlaySequence()
    {
        // 1. 즉시 표시 (Phase 0 페이드 패널과 자연스럽게 이어짐)
        if (canvasGroup != null) canvasGroup.alpha = 1f;

        // 2. 영상 재생
        yield return PlayVideo();

        // 3. 영상만 페이드 아웃 (BG_Panel 검정 배경은 유지 → 검정 페이드 효과)
        if (videoDisplay != null)
        {
            float t = 0f;
            Color c = videoDisplay.color;
            while (t < fadeOutDuration)
            {
                t += Time.deltaTime;
                c.a = Mathf.Lerp(1f, 0f, t / fadeOutDuration);
                videoDisplay.color = c;
                yield return null;
            }
            c.a = 0f;
            videoDisplay.color = c;
        }

        // 4. 다음 Phase (ScenarioManager에 위임)
        if (autoAdvanceOnComplete && ScenarioManager.Instance != null)
            ScenarioManager.Instance.Invoke("AdvancePhase", 0.05f);
    }

    // ── 영상 재생 ─────────────────────────────────────────
    IEnumerator PlayVideo()
    {
        var vp = GetComponent<VideoPlayer>();
        if (vp == null || videoClip == null)
        {
            Debug.LogWarning("[PrologueVideo] VideoPlayer 또는 VideoClip 미할당 → 스킵");
            yield break;
        }

        // RenderTexture 생성
        int w = (int)videoClip.width;
        int h = (int)videoClip.height;
        if (w == 0 || h == 0) { w = 1920; h = 1080; }
        _rt = new RenderTexture(w, h, 0);

        vp.clip         = videoClip;
        vp.renderMode   = VideoRenderMode.RenderTexture;
        vp.targetTexture = _rt;
        vp.isLooping     = false;
        vp.playOnAwake   = false;

        if (videoDisplay != null)
            videoDisplay.texture = _rt;

        // 재생 종료 콜백
        _videoEnded = false;
        vp.loopPointReached += OnLoopPointReached;

        vp.Prepare();
        while (!vp.isPrepared)
            yield return null;

        // 영상 준비 완료 → RawImage 색상 복원 후 재생
        if (videoDisplay != null)
            videoDisplay.color = Color.white;

        Debug.Log("[PrologueVideo] Playing video: " + videoClip.name);
        vp.Play();

        // 영상 끝날 때까지 대기
        while (!_videoEnded)
            yield return null;

        vp.loopPointReached -= OnLoopPointReached;
    }

    void OnLoopPointReached(VideoPlayer vp)
    {
        _videoEnded = true;
    }

    void StopVideo()
    {
        var vp = GetComponent<VideoPlayer>();
        if (vp != null)
        {
            vp.Stop();
            vp.loopPointReached -= OnLoopPointReached;
        }

        if (_rt != null)
        {
            _rt.Release();
            Destroy(_rt);
            _rt = null;
        }
    }

    // ── 페이드 ────────────────────────────────────────────
    IEnumerator Fade(float from, float to, float duration)
    {
        if (canvasGroup == null) yield break;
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
