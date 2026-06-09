using System.Collections;
using UnityEngine;

/// <summary>
/// 배경음악(BGM) 전담 싱글톤. ScenarioManager.OnPhaseChanged를 구독해 페이즈 전환에 맞춰
/// BGM을 자동으로 재생/페이드/교체한다. (효과음은 EffectManager가 담당 — 역할 분리)
///
/// 기본 동작:
///  · Adaptation(기단) 진입   → Main BGM 페이드인 + 루프
///  · Nabijang(나비장) 진입    → Main BGM 페이드아웃 후 일시정지(Pause)
///  · 나비장에서 빠져나오면     → Main BGM 멈춘 지점부터 페이드인 재개(UnPause)
///  · BorrowedScenery(차경) 진입 → 차경 BGM으로 교체(페이드아웃→페이드인)
///
/// 모든 볼륨 변화는 단일 코루틴(_fade)으로 처리하며, 새 요청이 오면 이전 페이드를 즉시 중단하고
/// 새로 시작하므로 페이드가 서로 겹쳐 꼬이지 않는다.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class BGMManager : MonoBehaviour
{
    public static BGMManager Instance { get; private set; }

    [Header("── BGM 클립 ──")]
    [Tooltip("기단(Adaptation)부터 배경에 깔리는 메인 BGM. 루프.")]
    public AudioClip mainBgm;
    [Tooltip("차경(BorrowedScenery) 페이즈에서 깔리는 BGM. 루프.")]
    public AudioClip borrowedBgm;

    [Header("── 재생 설정 ──")]
    [Range(0f, 1f)]
    [Tooltip("BGM 기본 볼륨(페이드인 도달 목표).")]
    public float bgmVolume = 0.6f;
    [Tooltip("페이드인 시간(초).")]
    public float fadeInDuration = 2f;
    [Tooltip("페이드아웃/교체 시간(초).")]
    public float fadeOutDuration = 1.5f;

    [Header("── 페이즈 매핑 (보통 기본값 그대로) ──")]
    [Tooltip("이 페이즈 진입 시 Main BGM 시작.")]
    public ScenarioManager.ScenarioPhase mainBgmStartPhase = ScenarioManager.ScenarioPhase.Adaptation;
    [Tooltip("이 페이즈에서 Main BGM을 잠시 죽임(페이드아웃+일시정지). 페이즈를 벗어나면 자동 복귀.")]
    public ScenarioManager.ScenarioPhase duckPhase = ScenarioManager.ScenarioPhase.Nabijang;
    [Tooltip("이 페이즈 진입 시 차경 BGM으로 교체.")]
    public ScenarioManager.ScenarioPhase borrowedBgmPhase = ScenarioManager.ScenarioPhase.BorrowedScenery;

    [Header("── 디버그 ──")]
    public bool logTransitions = true;

    private AudioSource _src;
    private Coroutine _fade;
    private bool _mainStarted;
    private bool _ducked;
    private ScenarioManager.ScenarioPhase _prevPhase;
    private bool _hasPrev;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        _src = GetComponent<AudioSource>();
        _src.loop = true;
        _src.playOnAwake = false;
        _src.volume = 0f;
    }

    private void OnEnable()  { ScenarioManager.OnPhaseChanged += HandlePhaseChanged; }
    private void OnDisable() { ScenarioManager.OnPhaseChanged -= HandlePhaseChanged; }

    private void HandlePhaseChanged(ScenarioManager.ScenarioPhase phase)
    {
        // 1) duck 페이즈(나비장)에서 빠져나오면 Main BGM 페이드인 재개.
        if (_hasPrev && _prevPhase == duckPhase && phase != duckPhase && _ducked)
        {
            if (logTransitions) Debug.Log($"[BGMManager] {duckPhase} 종료 → Main BGM 재개(페이드인)");
            ResumeFromDuck();
        }

        // 2) 페이즈별 처리.
        if (phase == mainBgmStartPhase)
        {
            // 기단 진입 — Main BGM 시작(이미 켜져 있고 클립이 같으면 유지).
            if (!_mainStarted || _src.clip != mainBgm)
            {
                if (logTransitions) Debug.Log("[BGMManager] Main BGM 시작(페이드인)");
                PlayBgm(mainBgm, fadeInDuration);
            }
            _mainStarted = true;
        }
        else if (phase == duckPhase)
        {
            if (logTransitions) Debug.Log($"[BGMManager] {duckPhase} 진입 → Main BGM 페이드아웃+일시정지");
            DuckOut(fadeOutDuration);
        }
        else if (phase == borrowedBgmPhase)
        {
            if (logTransitions) Debug.Log("[BGMManager] 차경 BGM으로 교체(페이드)");
            PlayBgm(borrowedBgm, fadeInDuration);
        }

        _prevPhase = phase;
        _hasPrev = true;
    }

    // ───────────── Public API ─────────────

    /// <summary>새 클립으로 교체 재생 — (다른 클립이면) 페이드아웃 후 교체하여 페이드인. 루프.</summary>
    public void PlayBgm(AudioClip clip, float fadeIn)
    {
        if (clip == null) return;
        _ducked = false;
        StartFade(SwapAndFadeIn(clip, fadeIn));
    }

    /// <summary>현재 BGM을 페이드아웃 후 일시정지(클립/재생위치 유지). 나비장용.</summary>
    public void DuckOut(float fadeOut)
    {
        _ducked = true;
        StartFade(FadeOutThenPause(fadeOut));
    }

    /// <summary>일시정지된 BGM을 멈춘 지점부터 재개하며 페이드인. 나비장 종료용.</summary>
    public void ResumeFromDuck()
    {
        _ducked = false;
        StartFade(ResumeAndFadeIn(fadeInDuration));
    }

    // ───────────── Coroutines ─────────────

    private void StartFade(IEnumerator routine)
    {
        if (_fade != null) StopCoroutine(_fade);   // 이전 페이드 중단 → 겹침/꼬임 방지
        _fade = StartCoroutine(routine);
    }

    private IEnumerator SwapAndFadeIn(AudioClip clip, float fadeIn)
    {
        // 다른 클립이 재생 중이면 먼저 페이드아웃.
        if (_src.isPlaying && _src.clip != clip && _src.volume > 0.001f)
            yield return Fade(_src.volume, 0f, fadeOutDuration);

        if (_src.clip != clip) _src.clip = clip;
        _src.loop = true;
        if (!_src.isPlaying) { _src.volume = 0f; _src.Play(); }

        yield return Fade(_src.volume, bgmVolume, fadeIn);
        _fade = null;
    }

    private IEnumerator FadeOutThenPause(float fadeOut)
    {
        if (_src.isPlaying)
        {
            yield return Fade(_src.volume, 0f, fadeOut);
            _src.Pause();
        }
        _fade = null;
    }

    private IEnumerator ResumeAndFadeIn(float fadeIn)
    {
        if (_src.clip != null)
        {
            _src.UnPause();
            if (!_src.isPlaying) _src.Play();
            yield return Fade(_src.volume, bgmVolume, fadeIn);
        }
        _fade = null;
    }

    private IEnumerator Fade(float from, float to, float dur)
    {
        if (dur <= 0.0001f) { _src.volume = to; yield break; }
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            _src.volume = Mathf.Lerp(from, to, t / dur);
            yield return null;
        }
        _src.volume = to;
    }
}
