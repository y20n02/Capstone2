using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

using TMPro;

/// <summary>
/// Phase 전환 시 시각/음향/UI 피드백을 한 곳에서 관리하는 매니저.
///
/// <para><b>동작</b>: <see cref="ScenarioManager.OnPhaseChanged"/> 이벤트를 듣고
/// "이전 Phase 완성" + "새 Phase 진입"의 두 가지 피드백을 자동 재생.</para>
///
/// <para><b>사용</b>: 빈 GameObject에 부착 → Inspector에서 Phase별 설정 등록 →
/// Phase 전환 시 자동 발동.</para>
///
/// <para><b>필요한 외부 참조</b>:</para>
/// <list type="bullet">
///   <item>(선택) CanvasGroup + TMP_Text — 타이틀 표시용</item>
///   <item>(선택) AudioSource — 사운드 재생용</item>
///   <item>(선택) Transform — 파티클 생성 위치 (없으면 본 transform)</item>
/// </list>
/// </summary>
public class PhaseTransitionFX : MonoBehaviour
{
    // ─────────────────────────────────────────────────
    // Per-Phase Settings
    // ─────────────────────────────────────────────────

    [Serializable]
    public class PhaseFX
    {
        [Tooltip("이 설정이 적용될 Phase")]
        public ScenarioManager.ScenarioPhase phase;

        [Header("이 Phase가 끝나고 다음 Phase로 넘어갈 때 (Stage Clear)")]
        [Tooltip("완성 직후 화면에 표시할 큰 텍스트. 예: \"결구 완성!\"")]
        public string completionTitle;

        [Tooltip("완성 사운드 (가야금 sting, 종소리 등)")]
        public AudioClip completionSound;
        [Range(0f, 1f)] public float completionVolume = 0.8f;

        [Tooltip("완성 시 생성할 파티클 프리팹 (금빛 폭발 등). 비우면 미사용.")]
        public GameObject completionFXPrefab;
        [Tooltip("파티클 생성 위치 오버라이드. 비우면 기본 fxSpawnPoint 사용.")]
        public Transform completionFXPositionOverride;

        [Header("이 Phase 진입 시 (선택)")]
        [Tooltip("진입 시 화면에 표시할 텍스트. 예: \"Phase 6 — 결구\"")]
        public string introTitle;
        public AudioClip introSound;
        [Range(0f, 1f)] public float introVolume = 0.6f;
        [Tooltip("진입 시 텍스트 색상 (단청 오방색 추천)")]
        public Color introTitleColor = Color.white;
    }

    // ─────────────────────────────────────────────────
    // Inspector
    // ─────────────────────────────────────────────────

    [Header("Phase별 설정")]
    [Tooltip("Phase 전환 시 발동할 피드백을 Phase별로 등록")]
    public List<PhaseFX> phaseSettings = new List<PhaseFX>();

    [Header("외부 참조 (UI)")]
    [Tooltip("타이틀 텍스트 페이드용 CanvasGroup")]
    public CanvasGroup titleCanvasGroup;
    [Tooltip("타이틀 표시할 TMP_Text. 비우면 텍스트 미사용.")]
    public TMP_Text titleText;
    [Tooltip("타이틀 페이드인 시간(초)")]
    public float titleFadeInTime = 0.3f;
    [Tooltip("타이틀 표시 유지 시간(초)")]
    public float titleHoldTime = 1.8f;
    [Tooltip("타이틀 페이드아웃 시간(초)")]
    public float titleFadeOutTime = 0.5f;
    [Tooltip("완성 텍스트 색상 (금빛 추천)")]
    public Color completionTitleColor = new Color(1f, 0.84f, 0.2f, 1f);

    [Header("외부 참조 (사운드/이펙트)")]
    [Tooltip("사운드 재생용 AudioSource")]
    public AudioSource audioSource;
    [Tooltip("파티클 기본 생성 위치 (한옥 중심 추천)")]
    public Transform defaultFXSpawnPoint;

    [Header("진입 피드백 동작")]
    [Tooltip("Phase 진입 시 텍스트도 표시 (Stage 안내용)")]
    public bool showIntroTitle = true;
    [Tooltip("이전 Phase 완료 → 새 Phase 진입 사이의 간격 (Stage Clear 후 잠깐 정지)")]
    public float clearToIntroDelay = 0.4f;

    [Header("디버그")]
    public bool logTransitions = true;

    // ─────────────────────────────────────────────────
    // Runtime
    // ─────────────────────────────────────────────────

    private ScenarioManager.ScenarioPhase _previousPhase;
    private bool _hasPreviousPhase;
    private Coroutine _titleRoutine;

    // ─────────────────────────────────────────────────
    // Lifecycle
    // ─────────────────────────────────────────────────

    private void Reset()
    {
        // Inspector에서 Add Component 시 자동으로 Audio Source 한 번 시도
        audioSource = GetComponent<AudioSource>();
    }

    private void Awake()
    {
        if (audioSource == null) audioSource = GetComponent<AudioSource>();
        if (titleCanvasGroup != null) titleCanvasGroup.alpha = 0f;
    }

    private void OnEnable()
    {
        ScenarioManager.OnPhaseChanged += HandlePhaseChanged;
    }

    private void OnDisable()
    {
        ScenarioManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    // ─────────────────────────────────────────────────
    // Core
    // ─────────────────────────────────────────────────

    private void HandlePhaseChanged(ScenarioManager.ScenarioPhase newPhase)
    {
        if (logTransitions)
            Debug.Log($"[PhaseTransitionFX] Phase 전환 감지: " +
                      $"{(_hasPreviousPhase ? _previousPhase.ToString() : "(시작)")} → {newPhase}");

        // 이전 Phase 완성 피드백 (있을 때만)
        if (_hasPreviousPhase)
        {
            PhaseFX prev = FindSettings(_previousPhase);
            if (prev != null) PlayCompletion(prev);
        }

        // 새 Phase 진입 피드백
        PhaseFX next = FindSettings(newPhase);
        if (next != null && showIntroTitle)
        {
            // 완성 후 살짝 대기 후 진입 표시
            if (_titleRoutine != null) StopCoroutine(_titleRoutine);
            _titleRoutine = StartCoroutine(PlayIntroDelayed(next, clearToIntroDelay));
        }

        _previousPhase = newPhase;
        _hasPreviousPhase = true;
    }

    private IEnumerator PlayIntroDelayed(PhaseFX entry, float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        PlayIntro(entry);
    }

    private void PlayCompletion(PhaseFX entry)
    {
        // 사운드
        if (entry.completionSound != null && audioSource != null)
            audioSource.PlayOneShot(entry.completionSound, entry.completionVolume);

        // 파티클
        if (entry.completionFXPrefab != null)
        {
            Transform spawn = entry.completionFXPositionOverride != null
                ? entry.completionFXPositionOverride
                : defaultFXSpawnPoint != null ? defaultFXSpawnPoint : transform;
            Instantiate(entry.completionFXPrefab, spawn.position, spawn.rotation);
        }

        // 타이틀
        if (!string.IsNullOrEmpty(entry.completionTitle))
            ShowTitle(entry.completionTitle, completionTitleColor);
    }

    private void PlayIntro(PhaseFX entry)
    {
        if (entry.introSound != null && audioSource != null)
            audioSource.PlayOneShot(entry.introSound, entry.introVolume);

        if (!string.IsNullOrEmpty(entry.introTitle))
            ShowTitle(entry.introTitle, entry.introTitleColor);
    }

    private void ShowTitle(string text, Color color)
    {
        if (titleText == null || titleCanvasGroup == null) return;

        titleText.text  = text;
        titleText.color = color;

        if (_titleRoutine != null) StopCoroutine(_titleRoutine);
        _titleRoutine = StartCoroutine(FadeTitleRoutine());
    }

    private IEnumerator FadeTitleRoutine()
    {
        // Fade in
        yield return FadeCanvasGroup(titleCanvasGroup, 0f, 1f, titleFadeInTime);
        // Hold
        if (titleHoldTime > 0f) yield return new WaitForSeconds(titleHoldTime);
        // Fade out
        yield return FadeCanvasGroup(titleCanvasGroup, 1f, 0f, titleFadeOutTime);
    }

    private static IEnumerator FadeCanvasGroup(CanvasGroup cg, float from, float to, float duration)
    {
        if (cg == null) yield break;
        if (duration <= 0f) { cg.alpha = to; yield break; }

        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            cg.alpha = Mathf.Lerp(from, to, t / duration);
            yield return null;
        }
        cg.alpha = to;
    }

    private PhaseFX FindSettings(ScenarioManager.ScenarioPhase phase)
    {
        if (phaseSettings == null) return null;
        for (int i = 0; i < phaseSettings.Count; i++)
        {
            if (phaseSettings[i] != null && phaseSettings[i].phase == phase)
                return phaseSettings[i];
        }
        return null;
    }

    // ─────────────────────────────────────────────────
    // Public API (외부에서 직접 호출)
    // ─────────────────────────────────────────────────

    /// <summary>특정 Phase의 완성 피드백을 강제로 재생 (테스트/연출용).</summary>
    public void PlayCompletion(ScenarioManager.ScenarioPhase phase)
    {
        var entry = FindSettings(phase);
        if (entry != null) PlayCompletion(entry);
    }

    /// <summary>특정 Phase의 진입 피드백을 강제로 재생.</summary>
    public void PlayIntro(ScenarioManager.ScenarioPhase phase)
    {
        var entry = FindSettings(phase);
        if (entry != null) PlayIntro(entry);
    }

    /// <summary>커스텀 텍스트를 즉시 띄움 (UnityEvent에서 호출 가능).</summary>
    public void ShowCustomTitle(string text)
    {
        ShowTitle(text, completionTitleColor);
    }

    // ─────────────────────────────────────────────────
    // Editor — 자동 셋업
    // ─────────────────────────────────────────────────

    /// <summary>
    /// 우클릭 → "Build Default UI"로 호출. Canvas, PhaseTitlePanel(CanvasGroup),
    /// TMP_Text, AudioSource를 자동 생성하고 모든 필드를 자동 연결.
    /// </summary>
    [ContextMenu("Build Default UI")]
    public void BuildDefaultUI()
    {
        // 1. Canvas 확보 (Screen Space Overlay)
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null) canvas = FindAnyObjectByType<Canvas>();
        if (canvas == null)
        {
            var canvasGO = new GameObject("Canvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(UnityEngine.UI.CanvasScaler),
                typeof(UnityEngine.UI.GraphicRaycaster));
            canvas = canvasGO.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;  // 다른 UI 위에
            var scaler = canvasGO.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
        }

        // 2. PhaseTitlePanel — CanvasGroup 부착, 화면 정중앙
        var panelGO = new GameObject("PhaseTitlePanel",
            typeof(RectTransform), typeof(CanvasGroup));
        panelGO.transform.SetParent(canvas.transform, false);
        var panelRT = panelGO.GetComponent<RectTransform>();
        panelRT.anchorMin = new Vector2(0.5f, 0.5f);
        panelRT.anchorMax = new Vector2(0.5f, 0.5f);
        panelRT.pivot     = new Vector2(0.5f, 0.5f);
        panelRT.anchoredPosition = Vector2.zero;
        panelRT.sizeDelta = new Vector2(1200, 300);

        var cg = panelGO.GetComponent<CanvasGroup>();
        cg.alpha = 0f;
        cg.blocksRaycasts = false;
        cg.interactable = false;
        titleCanvasGroup = cg;

        // 3. TitleText (TMP)
        var textGO = new GameObject("TitleText", typeof(RectTransform));
        textGO.transform.SetParent(panelGO.transform, false);
        var textRT = textGO.GetComponent<RectTransform>();
        textRT.anchorMin = Vector2.zero;
        textRT.anchorMax = Vector2.one;
        textRT.offsetMin = Vector2.zero;
        textRT.offsetMax = Vector2.zero;

        var tmp = textGO.AddComponent<TextMeshProUGUI>();
        tmp.text = "";
        tmp.fontSize = 96;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = completionTitleColor;
        tmp.enableWordWrapping = false;
        titleText = tmp;

        // 4. AudioSource 자동 부착
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 0f;  // 2D
            }
        }

        Debug.Log("[PhaseTransitionFX] Build Default UI 완료. " +
                  "Phase Settings는 'Populate Default Phases' 메뉴로 채워주세요.");

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
    }

    /// <summary>
    /// 우클릭 → "Populate Default Phases"로 호출. 핵심 Phase의 한국어 타이틀을
    /// 기본값으로 일괄 등록 (사운드/파티클은 비워둠 — 나중에 직접 드래그).
    /// </summary>
    [ContextMenu("Populate Default Phases")]
    public void PopulateDefaultPhases()
    {
        if (phaseSettings == null) phaseSettings = new List<PhaseFX>();

        // 기존 비우고 새로 채움 (실수 시 Ctrl+Z)
        phaseSettings.Clear();

        AddDefault(ScenarioManager.ScenarioPhase.MaterialSelect,
            completion: "재료 선정 완료",   intro: "기단을 다집니다");
        AddDefault(ScenarioManager.ScenarioPhase.Floor,
            completion: "기단 완성",        intro: "기둥을 세웁니다");
        AddDefault(ScenarioManager.ScenarioPhase.Pillar,
            completion: "기둥 완성",        intro: "결구 — 창방·보아지·주두");
        AddDefault(ScenarioManager.ScenarioPhase.Bracket,
            completion: "결구 완성",        intro: "대들보를 올립니다");
        AddDefault(ScenarioManager.ScenarioPhase.Roof,
            completion: "대들보 안착",      intro: "지붕을 짓습니다");
        AddDefault(ScenarioManager.ScenarioPhase.Rafter,
            completion: "서까래 적층 완료", intro: "한옥을 완성합니다");
        AddDefault(ScenarioManager.ScenarioPhase.LayerBuild,
            completion: "한옥 완성",        intro: "차경 — 자연을 빌리다");
        AddDefault(ScenarioManager.ScenarioPhase.BorrowedScenery,
            completion: "차경 완성",        intro: "사계절을 그립니다");

        Debug.Log($"[PhaseTransitionFX] {phaseSettings.Count}개 Phase 기본값 등록 완료.");

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
    }

    /// <summary>UI 빌드 + Phase 설정 한 번에.</summary>
    [ContextMenu("Build All (UI + Phases)")]
    public void BuildAll()
    {
        BuildDefaultUI();
        PopulateDefaultPhases();
    }

    private void AddDefault(ScenarioManager.ScenarioPhase phase, string completion, string intro)
    {
        phaseSettings.Add(new PhaseFX
        {
            phase = phase,
            completionTitle = completion,
            introTitle = intro,
            completionVolume = 0.8f,
            introVolume = 0.6f,
            introTitleColor = new Color(0.95f, 0.95f, 0.95f, 1f),
        });
    }
}
