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
    [Tooltip("[카메라만의 지연] 그림 페이드아웃/풍경 등장이 시작된 후, 카메라 줌인이 시작될 때까지의 추가 지연 (초). 0이면 풍경과 함께 시작.")]
    public float cameraZoomStartDelay = 0f;
    [Tooltip("[전체 지연] postSnapHold 이후 풍경 등장 전체 시작 추가 지연 (보통 0)")]
    public float zoomDelay = 0f;

    [Header("화면 플래시 (스냅 임팩트)")]
    [Tooltip("스냅 직후 짧은 흰색 플래시")]
    public bool enableSnapFlash = true;
    [Tooltip("플래시 최대 알파")]
    [Range(0f, 1f)] public float flashAlpha = 0.5f;
    [Tooltip("플래시 길이 (초)")]
    public float flashDuration = 0.35f;

    [Header("Genesis Burst (그림→풍경 빛 폭발)")]
    [Tooltip("그림 위치에서 큰 빛이 사방으로 폭발 — 그림이 풍경의 모체가 되는 효과")]
    public bool enableGenesisBurst = true;
    [Tooltip("스냅 확정 직후 기존 코드 생성 버스트 대신 재생할 파티클 프리팹")]
    public GameObject genesisParticlePrefab;
    [Tooltip("스냅된 그림 정면으로 파티클을 살짝 띄워 생성할 거리")]
    public float genesisParticleForwardOffset = 0.05f;
    [Tooltip("생성한 스냅 파티클 자동 제거 시간. 0 이하이면 제거하지 않음")]
    public float genesisParticleLifetime = 4f;
    [Tooltip("생성한 스냅 파티클 크기 배율")]
    [Range(0.1f, 2f)] public float genesisParticleScale = 1f;

    [Header("카메라 호흡 (생명감)")]
    [Tooltip("풍경 등장 후 카메라가 미세하게 호흡 (FOV 미세 sin)")]
    public bool enableCameraBreathing = true;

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

    /// <summary>
    /// 외부(SeasonSwitcher)에서 임의의 그림 + reveal 대상으로 차경 연출을 시작한다.
    /// 그림은 이미 Snapped 상태라고 가정 — 파티클 → 그림 페이드아웃 → 배경 순차 등장 연출만 재생.
    /// </summary>
    public void PlayRevealSequence(PaintingFrame snappedPainting, GameObject[] revealTargets)
        => PlayRevealSequence(snappedPainting, revealTargets, null, null);

    /// <summary>
    /// reveal 대상에 더해, 풍경 등장이 끝난 뒤 plane_tree/mountain/sky를
    /// nothing(planeSwapOut)→계절(planeSwapIn) 것으로 교체한다.
    /// </summary>
    public void PlayRevealSequence(PaintingFrame snappedPainting, GameObject[] revealTargets, GameObject[] planeSwapOut, GameObject[] planeSwapIn)
    {
        if (_transitionRoutine != null) { StopCoroutine(_transitionRoutine); _transitionRoutine = null; }

        painting = snappedPainting;
        if (painting != null)
        {
            painting.onFadeOutComplete.RemoveListener(HandlePaintingFadeOutComplete);
            painting.onFadeOutComplete.AddListener(HandlePaintingFadeOutComplete);
        }
        if (sceneryReveal != null && revealTargets != null)
        {
            sceneryReveal.sceneryObjects = revealTargets;
            sceneryReveal.onAllRevealed.RemoveListener(HandleSceneryRevealed);
            sceneryReveal.onAllRevealed.AddListener(HandleSceneryRevealed);
            sceneryReveal.DeactivateAll();   // reveal 대상은 꺼두고 시작 → 순차 등장
            sceneryReveal.SetPlaneSwap(planeSwapOut, planeSwapIn);   // 계절 plane은 꺼두고, reveal 마지막에 교체
        }

        _paintingFadeOutDone = false;
        _sceneryRevealDone = false;
        CurrentPhase = Phase.PaintingShown;
        onSnapped?.Invoke();

        if (enableSnapFlash) StartCoroutine(SnapFlashRoutine());
        _transitionRoutine = StartCoroutine(TransitionRoutine());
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

        // 🌟 Genesis Burst — 그림 위치에서 큰 빛 폭발 (그림이 풍경의 씨앗)
        if (painting != null && enableGenesisBurst)
            StartCoroutine(GenesisBurstAdvanced(painting.transform.position));

        // 카메라 줌인 시작
        if (enableCameraZoom) StartCoroutine(CameraZoomRoutine());

        if (zoomDelay > 0f) yield return new WaitForSeconds(zoomDelay);

        // 그림 페이드아웃 시작
        if (painting != null) painting.BeginFadeOut();

        // 풍경 reveal — Genesis burst가 완전히 퍼진 후 등장
        if (sceneryReveal != null) sceneryReveal.TriggerReveal();

        _transitionRoutine = null;

        // 풍경 reveal 완료까지 대기 후 카메라 호흡 시작
        while (!_sceneryRevealDone && CurrentPhase == Phase.Transitioning)
            yield return null;

        if (enableCameraBreathing) StartCoroutine(CameraBreathingRoutine());
    }

    /// <summary>
    /// 그림 위치에서 따뜻한 빛이 사방으로 폭발 — 그림이 풍경의 모체가 됨.
    /// ParticleSystem 기반 고급 효과 (HDR + Bloom 호환).
    /// </summary>
    IEnumerator GenesisBurstAdvanced(Vector3 worldPos)
    {
        if (genesisParticlePrefab == null)
        {
            // 메인 폭발 (큰 입자)
            ParticleEffects.CreateBurst(worldPos, new ParticleEffects.BurstParams
            {
                name = "GenesisCore",
                count = 45,
                duration = 0.15f,
                particleLifetime = 2.2f,
                speedMin = 1.5f, speedMax = 3.5f,
                sizeMin = 0.08f, sizeMax = 0.18f,
                shapeRadius = 0.05f,
                gravity = -0.3f,
                color = new Color(2f, 1.5f, 0.7f, 1f),
                shape = ParticleSystemShapeType.Sphere,
                useTrail = false
            });
            // 부드러운 광휘 (느리고 큰 입자)
            ParticleEffects.CreateBurst(worldPos, new ParticleEffects.BurstParams
            {
                name = "GenesisGlow",
                count = 20,
                duration = 0.2f,
                particleLifetime = 3f,
                speedMin = 0.3f, speedMax = 0.9f,
                sizeMin = 0.15f, sizeMax = 0.35f,
                shapeRadius = 0.1f,
                gravity = -0.1f,
                color = new Color(1.8f, 1.5f, 1.0f, 0.7f),
                shape = ParticleSystemShapeType.Sphere,
                useTrail = false
            });
            yield return null;
            yield break;
        }

        Transform source = painting != null ? painting.transform : null;
        Camera cam = feedbackCamera != null ? feedbackCamera : Camera.main;
        Quaternion rotation = source != null
            ? source.rotation
            : (cam != null ? Quaternion.LookRotation(cam.transform.forward, cam.transform.up) : Quaternion.identity);
        Vector3 spawnPos = worldPos;

        if (source != null)
            spawnPos -= source.forward * genesisParticleForwardOffset;

        var fx = Instantiate(genesisParticlePrefab, spawnPos, rotation);
        fx.name = genesisParticlePrefab.name + "_SnapBurst";
        fx.transform.localScale *= genesisParticleScale;

        foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true))
        {
            var main = ps.main;
            main.loop = false;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.Play(true);
        }

        if (genesisParticleLifetime > 0f)
            Destroy(fx, genesisParticleLifetime);

        yield return null;
    }

    IEnumerator GenesisBurstRoutine(Vector3 worldPos)
    {
        const int sphereCount = 24;
        const float maxRadius = 2.5f;
        const float duration = 1.8f;
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");

        var spheres = new GameObject[sphereCount];
        var directions = new Vector3[sphereCount];
        for (int i = 0; i < sphereCount; i++)
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            s.name = "GenesisLight";
            var col = s.GetComponent<Collider>();
            if (col != null) Destroy(col);
            s.transform.position = worldPos;
            s.transform.localScale = Vector3.one * 0.12f;
            var r = s.GetComponent<Renderer>();
            var m = new Material(shader);
            Color c = new Color(1f, 0.92f, 0.65f, 0.9f);
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_SrcBlend")) m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One); // additive 빛
            if (m.HasProperty("_ZWrite")) m.SetInt("_ZWrite", 0);
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            r.sharedMaterial = m;
            spheres[i] = s;
            // 풍경 오브젝트 방향들로 (있으면) 또는 무작위
            directions[i] = Random.onUnitSphere;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float ease = 1f - Mathf.Pow(1f - t, 4f); // EaseOutQuart
            float radius = maxRadius * ease;
            float alpha = Mathf.Pow(1f - t, 1.3f);
            float scaleF = 1f + ease * 2.5f;
            for (int i = 0; i < sphereCount; i++)
            {
                if (spheres[i] == null) continue;
                spheres[i].transform.position = worldPos + directions[i] * radius;
                spheres[i].transform.localScale = Vector3.one * 0.12f * scaleF;
                var r = spheres[i].GetComponent<Renderer>();
                Color c = new Color(1f, 0.92f, 0.65f, alpha * 0.9f);
                var mpb = new MaterialPropertyBlock();
                r.GetPropertyBlock(mpb);
                mpb.SetColor("_BaseColor", c);
                r.SetPropertyBlock(mpb);
            }
            yield return null;
        }
        for (int i = 0; i < sphereCount; i++)
            if (spheres[i] != null) Destroy(spheres[i]);
    }

    /// <summary>
    /// 풍경 등장 후 카메라 호흡 — FOV 미세 sin + yaw 살짝 좌우 panning (정적이지 않은 풍경).
    /// </summary>
    IEnumerator CameraBreathingRoutine()
    {
        Camera cam = feedbackCamera != null ? feedbackCamera : Camera.main;
        if (cam == null) yield break;

        float baseFov = cam.fieldOfView;
        Quaternion baseRot = cam.transform.rotation;
        float startTime = Time.time;

        while (CurrentPhase == Phase.Done || CurrentPhase == Phase.Transitioning)
        {
            float t = Time.time - startTime;
            // FOV 호흡: 6초 주기, ±0.5°
            float fovOffset = Mathf.Sin(t * (Mathf.PI * 2f / 6f)) * 0.5f;
            cam.fieldOfView = baseFov + fovOffset;
            // Yaw panning: 10초 주기, ±0.8° (천천히 좌우)
            float yawOffset = Mathf.Sin(t * (Mathf.PI * 2f / 10f)) * 0.8f;
            // Pitch micro: 7초 주기, ±0.3°
            float pitchOffset = Mathf.Sin(t * (Mathf.PI * 2f / 7f)) * 0.3f;
            cam.transform.rotation = baseRot * Quaternion.Euler(pitchOffset, yawOffset, 0f);
            yield return null;
        }
        cam.fieldOfView = baseFov;
        cam.transform.rotation = baseRot;
    }

    IEnumerator CameraZoomRoutine()
    {
        Camera cam = feedbackCamera != null ? feedbackCamera : Camera.main;
        if (cam == null) yield break;

        // 카메라만의 추가 지연 (풍경 등장은 이미 시작됐을 수도)
        if (cameraZoomStartDelay > 0f)
            yield return new WaitForSeconds(cameraZoomStartDelay);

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
