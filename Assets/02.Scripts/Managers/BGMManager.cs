using System.Collections;
using UnityEngine;

/// <summary>
/// 배경음악(BGM) 전담 싱글톤. ScenarioManager.OnPhaseChanged를 구독해 페이즈 전환에 맞춰
/// BGM을 자동으로 재생/페이드/교체한다. (효과음은 EffectManager·각 컨트롤러가 담당 — 역할 분리)
///
/// 기본 동작:
///  · Adaptation(기단) 진입       → Main BGM 페이드인 + 루프
///  · Nabijang(나비장) 동안        → Main BGM은 계속 재생. 나비가 나비장으로 변신하는 순간에만
///                                   DuckMomentary()로 볼륨을 잠깐 낮췄다가 원래 볼륨으로 복귀.
///  · Marudori(상량식) 동안        → 기존 BGM을 짧게 페이드아웃하고 상량식 BGM을 작게 페이드인.
///                                   페이즈를 벗어나면 메인 BGM을 원래 크기로 페이드인 복귀.
///  · BorrowedScenery(차경) 진입   → 옵션에 따라 차경 BGM으로 교체하거나 현재 BGM을 정지
///
/// 그 밖에 자동적층(대들보·소로 등) 구간 동안 배경음을 살짝 낮추는 DuckEnter()/DuckExit()를 제공한다.
///
/// 모든 볼륨 변화는 단일 코루틴(_fade)으로 처리하며, 새 요청이 오면 이전 페이드를 즉시 중단하고
/// 새로 시작하므로 페이드가 서로 겹쳐 꼬이지 않는다. 덕킹 복귀 기준은 항상 현재 목표 볼륨(_activeVolume)이다.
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

    [Header("── 나비장 변신 순간 덕킹 ──")]
    [Range(0f, 1f)]
    [Tooltip("나비장으로 변신하는 순간 BGM을 잠깐 낮출 볼륨. 이후 다시 현재 볼륨으로 복귀.")]
    public float duckVolume = 0.25f;
    [Tooltip("덕킹: 볼륨을 낮추는 데 걸리는 시간(초).")]
    public float duckFadeDown = 0.3f;
    [Tooltip("덕킹: 낮춘 볼륨을 유지하는 시간(초).")]
    public float duckHold = 1.2f;
    [Tooltip("덕킹: 원래 볼륨으로 되돌리는 시간(초).")]
    public float duckFadeUp = 1f;

    [Header("── 자동적층 구간 덕킹 (대들보·소로 등) ──")]
    [Range(0f, 1f)]
    [Tooltip("자동적층이 진행되는 동안 배경음을 이 볼륨으로 살짝 낮춘다(DuckEnter). 적층이 끝나면 원래 볼륨으로 복귀(DuckExit).")]
    public float sequenceDuckVolume = 0.32f;
    [Tooltip("자동적층 덕킹: 낮추기/되돌리기 페이드 시간(초).")]
    public float sequenceDuckFade = 0.5f;

    [Header("── 상량식 BGM (마루도리 페이즈) ──")]
    [Tooltip("마루도리(상량식) 페이즈 동안 깔리는 BGM. 비우면 교체하지 않음.")]
    public AudioClip ceremonyBgm;
    [Range(0f, 1f)]
    [Tooltip("상량식 BGM 볼륨 (기존 배경음과 비슷하게).")]
    public float ceremonyVolume = 0.6f;
    [Tooltip("상량식 BGM 페이드인 시간(초).")]
    public float ceremonyFadeIn = 1.5f;

    [Header("── 페이즈 매핑 (보통 기본값 그대로) ──")]
    [Tooltip("이 페이즈 진입 시 Main BGM 시작.")]
    public ScenarioManager.ScenarioPhase mainBgmStartPhase = ScenarioManager.ScenarioPhase.Adaptation;
    [Tooltip("이 페이즈 동안 상량식 BGM으로 교체, 벗어나면 메인 BGM 복귀.")]
    public ScenarioManager.ScenarioPhase ceremonyPhase = ScenarioManager.ScenarioPhase.Marudori;
    [Tooltip("이 페이즈 진입 시 차경 BGM으로 교체.")]
    public ScenarioManager.ScenarioPhase borrowedBgmPhase = ScenarioManager.ScenarioPhase.BorrowedScenery;
    [Tooltip("OFF면 차경(BorrowedScenery) 페이즈 진입 시 차경 BGM을 재생하지 않고 현재 BGM을 페이드아웃 후 정지한다.")]
    public bool playBorrowedSceneryBgm = true;

    [Header("── 디버그 ──")]
    public bool logTransitions = true;

    private AudioSource _src;
    private Coroutine _fade;
    private bool _mainStarted;
    private float _activeVolume;          // 현재 목표(기준) 볼륨 — 덕킹 복귀 기준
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
        _activeVolume = bgmVolume;
    }

    private void OnEnable()  { ScenarioManager.OnPhaseChanged += HandlePhaseChanged; }
    private void OnDisable() { ScenarioManager.OnPhaseChanged -= HandlePhaseChanged; }

    private void HandlePhaseChanged(ScenarioManager.ScenarioPhase phase)
    {
        bool enteringBorrowedWithoutBgm = phase == borrowedBgmPhase && !playBorrowedSceneryBgm;

        // 상량식 페이즈에서 빠져나오면 메인 BGM을 원래 크기로 복귀.
        if (_hasPrev && _prevPhase == ceremonyPhase && phase != ceremonyPhase && ceremonyBgm != null && !enteringBorrowedWithoutBgm)
        {
            if (logTransitions) Debug.Log("[BGMManager] 상량식 종료 → 메인 BGM 복귀(페이드인)");
            PlayBgm(mainBgm, fadeInDuration, bgmVolume);
        }

        if (phase == mainBgmStartPhase)
        {
            // 기단 진입 — Main BGM 시작(이미 켜져 있고 클립이 같으면 유지).
            if (!_mainStarted || _src.clip != mainBgm)
            {
                if (logTransitions) Debug.Log("[BGMManager] Main BGM 시작(페이드인)");
                PlayBgm(mainBgm, fadeInDuration, bgmVolume);
            }
            _mainStarted = true;
        }
        else if (phase == ceremonyPhase)
        {
            // 상량식(마루도리) 진입 — 기존 BGM 페이드아웃 → 상량식 BGM 페이드인(작게).
            if (ceremonyBgm != null)
            {
                if (logTransitions) Debug.Log("[BGMManager] 상량식 BGM으로 교체(기존 페이드아웃 → 상량식 페이드인)");
                PlayBgm(ceremonyBgm, ceremonyFadeIn, ceremonyVolume);
            }
        }
        else if (phase == borrowedBgmPhase)
        {
            if (playBorrowedSceneryBgm && borrowedBgm != null)
            {
                if (logTransitions) Debug.Log("[BGMManager] 차경 BGM으로 교체(페이드)");
                PlayBgm(borrowedBgm, fadeInDuration, bgmVolume);
            }
            else
            {
                if (logTransitions) Debug.Log("[BGMManager] 차경 BGM 비활성화 → 현재 BGM 정지(페이드아웃)");
                StopBgm(fadeOutDuration);
            }
        }

        _prevPhase = phase;
        _hasPrev = true;
    }

    // ───────────── Public API ─────────────

    /// <summary>새 클립으로 교체 재생 — (다른 클립이면) 페이드아웃 후 교체하여 기본 볼륨으로 페이드인.</summary>
    public void PlayBgm(AudioClip clip, float fadeIn) => PlayBgm(clip, fadeIn, bgmVolume);

    /// <summary>새 클립으로 교체 재생하되 도달 볼륨을 지정. 루프.</summary>
    public void PlayBgm(AudioClip clip, float fadeIn, float targetVolume)
    {
        if (clip == null) return;
        _activeVolume = Mathf.Clamp01(targetVolume);
        StartFade(SwapAndFadeIn(clip, fadeIn, _activeVolume));
    }

    /// <summary>현재 BGM을 페이드아웃 후 정지한다.</summary>
    public void StopBgm(float fadeOut)
    {
        if (_src == null) return;
        _activeVolume = bgmVolume;
        StartFade(FadeOutAndStop(fadeOut));
    }

    /// <summary>
    /// 나비장 변신 순간 등 — 현재 재생 중인 BGM 볼륨을 잠깐 낮췄다가 현재 목표 볼륨으로
    /// 되돌린다(순간 덕킹). 재생을 멈추지 않으므로 배경음은 계속 흐른다.
    /// </summary>
    public void DuckMomentary()
    {
        if (_src.clip == null || !_src.isPlaying) return;
        if (logTransitions) Debug.Log("[BGMManager] 덕킹(순간) — BGM 잠깐 낮췄다가 복귀");
        StartFade(DuckMomentaryRoutine());
    }

    /// <summary>자동적층 시작 등 — 배경음을 살짝 낮춘다(구간 덕킹 시작). DuckExit로 복귀.</summary>
    public void DuckEnter()
    {
        if (_src.clip == null || !_src.isPlaying) return;
        if (logTransitions) Debug.Log("[BGMManager] 덕킹(구간) 시작 — BGM 낮춤");
        StartFade(FadeToRoutine(Mathf.Min(sequenceDuckVolume, _activeVolume), sequenceDuckFade));
    }

    /// <summary>자동적층 끝 등 — 배경음을 현재 목표 볼륨으로 복귀(구간 덕킹 종료).</summary>
    public void DuckExit()
    {
        if (_src.clip == null) return;
        if (logTransitions) Debug.Log("[BGMManager] 덕킹(구간) 종료 — BGM 복귀");
        StartFade(FadeToRoutine(_activeVolume, sequenceDuckFade));
    }

    // ───────────── Coroutines ─────────────

    private void StartFade(IEnumerator routine)
    {
        if (_fade != null) StopCoroutine(_fade);   // 이전 페이드 중단 → 겹침/꼬임 방지
        _fade = StartCoroutine(routine);
    }

    private IEnumerator SwapAndFadeIn(AudioClip clip, float fadeIn, float targetVolume)
    {
        // 다른 클립이 재생 중이면 먼저 페이드아웃.
        if (_src.isPlaying && _src.clip != clip && _src.volume > 0.001f)
            yield return Fade(_src.volume, 0f, fadeOutDuration);

        if (_src.clip != clip) _src.clip = clip;
        _src.loop = true;
        if (!_src.isPlaying) { _src.volume = 0f; _src.Play(); }

        yield return Fade(_src.volume, targetVolume, fadeIn);
        _fade = null;
    }

    private IEnumerator FadeOutAndStop(float fadeOut)
    {
        if (_src.isPlaying && _src.volume > 0.001f)
            yield return Fade(_src.volume, 0f, fadeOut);

        _src.Stop();
        _src.clip = null;
        _src.volume = 0f;
        _fade = null;
    }

    private IEnumerator DuckMomentaryRoutine()
    {
        float low = Mathf.Min(duckVolume, _activeVolume);
        yield return Fade(_src.volume, low, duckFadeDown);
        if (duckHold > 0f) yield return new WaitForSeconds(duckHold);
        yield return Fade(_src.volume, _activeVolume, duckFadeUp);
        _fade = null;
    }

    private IEnumerator FadeToRoutine(float target, float dur)
    {
        yield return Fade(_src.volume, target, dur);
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
