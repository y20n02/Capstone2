using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 차경(借景) 인터랙션 오케스트레이터.
/// PaintingFrame과 SceneryRevealSequence를 조율한다.
///
/// 흐름:
///   StartScene() → PaintingFrame.BeginFadeIn() → 잡기/스냅까지 PaintingFrame이 자체 처리
///   → onSnapped 콜백 → 오버랩 코루틴 시작
///   → PaintingFrame.BeginFadeOut() + (firstDelay 후) SceneryRevealSequence.TriggerReveal()
///   → 둘 다 완료 → onComplete UnityEvent 발생
///
/// ScenarioManager.Instance.AdvancePhase()를 onComplete에 연결하면 다음 페이즈로 진행.
/// </summary>
public class BorrowedSceneryController : MonoBehaviour
{
    public enum Phase
    {
        Idle,
        PaintingShown,
        Transitioning,
        Done
    }

    [Header("참조")]
    [Tooltip("그림 액자 (PaintingFrame.cs 부착)")]
    public PaintingFrame painting;

    [Tooltip("풍경 시퀀스 (SceneryRevealSequence.cs 부착)")]
    public SceneryRevealSequence sceneryReveal;

    [Header("자동 시작")]
    [Tooltip("씬 Play 시 자동으로 StartScene() 호출. ScenarioManager로 Phase 진입을 관리한다면 false로 끄세요.")]
    public bool autoStartOnPlay = true;
    [Tooltip("자동 시작 시 대기 시간 (초). 카메라/씬 셋업 완료 대기용.")]
    public float autoStartDelay = 0.3f;

    [Header("오버랩 타이밍")]
    [Tooltip("스냅 확정 후 풍경 등장 시작까지의 추가 지연. 그림이 잠깐 정착감을 주는 구간 (초)")]
    public float postSnapHold = 0.5f;

    [Header("카메라 줌인 피드백")]
    [Tooltip("스냅 확정 시 카메라가 창틀로 빨려들어가는 듯한 강한 줌인")]
    public bool enableCameraZoom = true;
    [Tooltip("줌인 적용 카메라. 비워두면 Camera.main")]
    public Camera feedbackCamera;
    [Tooltip("줌인 후 목표 FOV (도). 작을수록 강한 줌인. 25~30 권장")]
    public float zoomTargetFov = 28f;
    [Tooltip("줌인 시간 (초)")]
    public float zoomDuration = 1.4f;
    [Tooltip("줌인 후 원래 FOV로 복귀하는 시간 (초). 0이면 줌 유지")]
    public float zoomReturnDuration = 0f;
    [Tooltip("줌인 시작까지 추가 지연 (초). postSnapHold 이후")]
    public float zoomDelay = 0f;

    [Header("화면 플래시 (스냅 임팩트)")]
    [Tooltip("스냅 직후 짧은 흰색 플래시")]
    public bool enableSnapFlash = true;
    [Tooltip("플래시 최대 알파")]
    [Range(0f, 1f)] public float flashAlpha = 0.5f;
    [Tooltip("플래시 길이 (초)")]
    public float flashDuration = 0.35f;

    [Header("이벤트")]
    public UnityEvent onSceneStarted;
    public UnityEvent onPaintingGrabbed;
    public UnityEvent onSnapped;
    public UnityEvent onSceneryRevealed;
    public UnityEvent onComplete;

    public Phase CurrentPhase { get; private set; } = Phase.Idle;

    Coroutine _transitionRoutine;
    bool _paintingFadeOutDone;
    bool _sceneryRevealDone;

    void Awake()
    {
        // 참조 누락 시 자동 검색 (Stop/Play 사이클 후 인스펙터 참조 끊김 방지)
        if (painting == null) painting = FindObjectOfType<PaintingFrame>(true);
        if (sceneryReveal == null) sceneryReveal = FindObjectOfType<SceneryRevealSequence>(true);

        // Listener 등록 — 중복 방지 위해 한 번만
        if (painting != null)
        {
            painting.onGrabbed.RemoveListener(HandlePaintingGrabbed);
            painting.onGrabbed.AddListener(HandlePaintingGrabbed);
            painting.onSnapped.RemoveListener(HandlePaintingSnapped);
            painting.onSnapped.AddListener(HandlePaintingSnapped);
            painting.onFadeOutComplete.RemoveListener(HandlePaintingFadeOutComplete);
            painting.onFadeOutComplete.AddListener(HandlePaintingFadeOutComplete);
        }
        if (sceneryReveal != null)
        {
            sceneryReveal.onAllRevealed.RemoveListener(HandleSceneryRevealed);
            sceneryReveal.onAllRevealed.AddListener(HandleSceneryRevealed);
        }
    }

    IEnumerator Start()
    {
        if (!autoStartOnPlay) yield break;
        if (autoStartDelay > 0f) yield return new WaitForSeconds(autoStartDelay);
        // 다른 컴포넌트(ScenarioManager 등)가 이미 시작했으면 무시
        if (CurrentPhase == Phase.Idle) StartScene();
    }

    // ──────────────────────────────────────────
    // 외부 API
    // ──────────────────────────────────────────

    /// <summary>차경 페이즈 시작. ScenarioManager Phase 9 onEnter에서 호출.</summary>
    [ContextMenu("Start Scene")]
    public void StartScene()
    {
        if (CurrentPhase != Phase.Idle)
        {
            Debug.LogWarning($"[BorrowedSceneryController] 이미 진행 중 (CurrentPhase={CurrentPhase}). ResetState() 후 호출하세요.");
            return;
        }
        // 런타임 fallback 한 번 더 시도
        if (painting == null) painting = FindObjectOfType<PaintingFrame>(true);
        if (painting == null)
        {
            Debug.LogError("[BorrowedSceneryController] painting 참조가 없습니다. 씬에 PaintingFrame 컴포넌트 부착된 GameObject가 있는지 확인하세요.", this);
            return;
        }

        CurrentPhase = Phase.PaintingShown;
        onSceneStarted?.Invoke();

        // 그림 활성화 + 페이드인 시작
        if (!painting.gameObject.activeSelf)
            painting.gameObject.SetActive(true);
        painting.BeginFadeIn();
    }

    /// <summary>즉시 풍경 reveal까지 스킵 (디버그용).</summary>
    [ContextMenu("Skip to Reveal")]
    public void Skip()
    {
        if (_transitionRoutine != null) StopCoroutine(_transitionRoutine);
        if (painting != null) painting.gameObject.SetActive(false);
        if (sceneryReveal != null) sceneryReveal.TriggerReveal();
        CurrentPhase = Phase.Transitioning;
    }

    /// <summary>처음 상태로 리셋 (재시작 가능).</summary>
    [ContextMenu("Reset State")]
    public void ResetState()
    {
        if (_transitionRoutine != null)
        {
            StopCoroutine(_transitionRoutine);
            _transitionRoutine = null;
        }
        _paintingFadeOutDone = false;
        _sceneryRevealDone = false;
        CurrentPhase = Phase.Idle;

        if (painting != null) painting.ResetState();
        if (sceneryReveal != null) sceneryReveal.DeactivateAll();
    }

    /// <summary>풍경 reveal만 강제 트리거 (그림 무시, 디버그용).</summary>
    [ContextMenu("Debug: Trigger Reveal Only")]
    public void TriggerRevealOnly()
    {
        if (sceneryReveal != null) sceneryReveal.TriggerReveal();
    }

    // ──────────────────────────────────────────
    // 콜백
    // ──────────────────────────────────────────

    void HandlePaintingGrabbed()
    {
        onPaintingGrabbed?.Invoke();
    }

    void HandlePaintingSnapped()
    {
        if (CurrentPhase != Phase.PaintingShown) return;
        onSnapped?.Invoke();
        if (enableSnapFlash) StartCoroutine(SnapFlashRoutine());
        _transitionRoutine = StartCoroutine(TransitionRoutine());
    }

    void HandlePaintingFadeOutComplete()
    {
        _paintingFadeOutDone = true;
        CheckTransitionComplete();
    }

    void HandleSceneryRevealed()
    {
        _sceneryRevealDone = true;
        onSceneryRevealed?.Invoke();
        CheckTransitionComplete();
    }

    // ──────────────────────────────────────────
    // 전환 코루틴
    // ──────────────────────────────────────────

    IEnumerator TransitionRoutine()
    {
        CurrentPhase = Phase.Transitioning;
        _paintingFadeOutDone = false;
        _sceneryRevealDone = false;

        if (postSnapHold > 0f)
            yield return new WaitForSeconds(postSnapHold);

        // 카메라 줌인 시작 (병렬 코루틴)
        if (enableCameraZoom) StartCoroutine(CameraZoomRoutine());

        if (zoomDelay > 0f) yield return new WaitForSeconds(zoomDelay);

        // 그림 페이드아웃 시작
        if (painting != null) painting.BeginFadeOut();

        // SceneryRevealSequence는 firstDelay를 자체 보유 — 오버랩은 이미 거기서 제어
        if (sceneryReveal != null) sceneryReveal.TriggerReveal();

        // 두 콜백(_paintingFadeOutDone, _sceneryRevealDone)을 통해 완료 감지
        _transitionRoutine = null;
    }

    IEnumerator CameraZoomRoutine()
    {
        Camera cam = feedbackCamera != null ? feedbackCamera : Camera.main;
        if (cam == null) yield break;

        float startFov = cam.fieldOfView;
        float targetFov = Mathf.Clamp(zoomTargetFov, 10f, startFov - 1f);

        float elapsed = 0f;
        while (elapsed < zoomDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / zoomDuration);
            float eased = 1f - Mathf.Pow(1f - t, 3f); // EaseOutCubic
            cam.fieldOfView = Mathf.Lerp(startFov, targetFov, eased);
            yield return null;
        }
        cam.fieldOfView = targetFov;

        while (!_sceneryRevealDone && CurrentPhase == Phase.Transitioning)
            yield return null;

        if (zoomReturnDuration > 0f)
        {
            elapsed = 0f;
            while (elapsed < zoomReturnDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / zoomReturnDuration);
                float eased = 1f - Mathf.Pow(1f - t, 2f);
                cam.fieldOfView = Mathf.Lerp(targetFov, startFov, eased);
                yield return null;
            }
            cam.fieldOfView = startFov;
        }
    }

    IEnumerator SnapFlashRoutine()
    {
        // 임시 Canvas + Image로 화면 플래시
        var canvasGO = new GameObject("__SnapFlash");
        canvasGO.transform.SetParent(transform);
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32767;
        canvasGO.AddComponent<UnityEngine.UI.CanvasScaler>();

        var imgGO = new GameObject("Flash");
        imgGO.transform.SetParent(canvasGO.transform, false);
        var img = imgGO.AddComponent<UnityEngine.UI.Image>();
        img.color = new Color(1f, 1f, 1f, 0f);
        var rt = img.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        float half = flashDuration * 0.5f;
        float elapsed = 0f;
        while (elapsed < half)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / half;
            img.color = new Color(1f, 1f, 1f, Mathf.Lerp(0f, flashAlpha, t));
            yield return null;
        }
        elapsed = 0f;
        while (elapsed < half)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / half;
            img.color = new Color(1f, 1f, 1f, Mathf.Lerp(flashAlpha, 0f, t));
            yield return null;
        }
        Destroy(canvasGO);
    }

    void CheckTransitionComplete()
    {
        if (CurrentPhase != Phase.Transitioning) return;
        if (!_paintingFadeOutDone) return;
        if (sceneryReveal != null && !_sceneryRevealDone) return;

        CurrentPhase = Phase.Done;
        onComplete?.Invoke();
    }
}
