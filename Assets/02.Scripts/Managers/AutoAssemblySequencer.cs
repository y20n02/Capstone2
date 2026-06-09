using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Plays an ordered fly-in assembly sequence for scene parts.
/// Supports multiple "start direction" modes so different parts can come from
/// different directions for a transformer-like assembly (지붕 캐스케이드).
/// </summary>
public class AutoAssemblySequencer : MonoBehaviour
{
    public enum StartMode
    {
        [Tooltip("All parts fall from above. (창방·보아지·주두 결구용)")]
        FromAbove,
        [Tooltip("All parts rise from below. (기와 쌓이는 효과)")]
        FromBelow,
        [Tooltip("Parts fly in horizontally toward the center from outside. (서까래·합각지붕 트랜스포머)")]
        FromOutsideHorizontal,
        [Tooltip("Parts fly in radially from the assembly center (sphere). (전방위)")]
        FromOutsideRadial,
        [Tooltip("Alternate left/right per part. (용마루 좌우 뻗기)")]
        AlternateSides,
        [Tooltip("Use only per-part offset overrides; default offset ignored.")]
        PerPartOnly
    }

    [Serializable]
    public class AssemblyPart
    {
        [Tooltip("Part transform to animate.")]
        public Transform target;

        [Tooltip("Use this part's custom start offset instead of the StartMode default.")]
        public bool useOffsetOverride;

        [Tooltip("Start offset relative to the final position. Used when useOffsetOverride is true.")]
        public Vector3 startOffsetOverride = new Vector3(0f, 3f, 0f);

        [Tooltip("Custom delay before this part starts. Use -1 for the default delay.")]
        public float delayOverride = -1f;
    }

    [Header("Parts")]
    [Tooltip("Assembly order. Drag final-position scene parts here.")]
    public List<AssemblyPart> parts = new List<AssemblyPart>();

    [Header("Start Direction")]
    [Tooltip("어디서 부재가 날아오는지. 부재 종류에 따라 다른 모드 추천.\n" +
             "결구·상부: FromAbove / 기와 캐스케이드: FromBelow / 서까래·합각: FromOutsideHorizontal / 용마루: AlternateSides")]
    public StartMode startMode = StartMode.FromAbove;

    [Tooltip("FromOutside* / AlternateSides 모드에서 사용할 거리(m). 클수록 멀리서 날아옴.")]
    public float startDistance = 5f;

    [Tooltip("FromOutside 모드의 중심점. 비우면 모든 부재의 평균 위치를 자동 사용.")]
    public Transform outsideCenter;

    [Header("Animation")]
    [Tooltip("FromAbove 모드의 기본 offset. 다른 모드에서는 무시됨.")]
    public Vector3 defaultStartOffset = new Vector3(0f, 4f, 0f);

    [Tooltip("Delay between parts in seconds.")]
    public float defaultPartDelay = 0.3f;

    [Tooltip("Single part fly-in duration in seconds.")]
    public float dropDuration = 0.5f;

    [Tooltip("Optional easing curve. Empty uses EaseOutCubic.")]
    public AnimationCurve dropCurve;

    [Header("Animation — Rotation (transformer feel)")]
    [Tooltip("등장 시 무작위 회전 후 정자세로 보간 (트랜스포머 느낌). 0이면 회전 없음.")]
    [Range(0f, 180f)] public float startRotationJitter = 0f;

    [Header("Impact")]
    [Tooltip("Small landing bounce distance. Set to 0 to disable.")]
    [Range(0f, 0.3f)] public float impactBounceAmount = 0.05f;
    public float impactBounceDuration = 0.12f;

    [Header("Feedback")]
    [Tooltip("Optional effect prefab spawned at the landing position.")]
    public GameObject jointFlashFX;

    [Tooltip("Optional landing sounds. If fewer than parts, the last clips are reused.")]
    public AudioClip[] partLandSounds;
    [Range(0f, 1f)] public float soundVolume = 0.7f;

    [Header("Sequence Sound / BGM Duck")]
    [Tooltip("자동적층이 시작될 때 1회 재생할 효과음 AudioSource (예: '대들보-나비장 사이 자동적층'). 비우면 재생 안 함.")]
    public AudioSource sequenceAudioSource;
    [Tooltip("자동적층 시작 효과음 클립. sequenceAudioSource로 PlayOneShot.")]
    public AudioClip sequenceStartClip;
    [Range(0f, 3f)]
    [Tooltip("자동적층 시작 효과음 볼륨(1 초과면 증폭). 소리가 안 들리면 키우세요.")]
    public float sequenceStartVolume = 2.5f;
    [Tooltip("ON이면 이 자동적층이 진행되는 동안 배경음(BGMManager)을 살짝 낮췄다가 끝나면 원래대로 복귀한다.")]
    public bool duckBgmWhileRunning = false;

    [Header("Pre-start Visibility")]
    [Tooltip("Hide all registered parts until this sequence starts.")]
    public bool hidePartsUntilStart = false;

    [Header("Dynamic Final Alignment")]
    [Tooltip("Shift all final positions by the current support-top Y delta. Use for roof after pillars were scaled.")]
    public bool alignFinalYToSupportDelta = false;
    public Transform supportRoot;
    public float referenceSupportTopY = 0f;

    [Header("Phase Trigger")]
    [Tooltip("Start automatically when ScenarioManager enters autoStartOnPhase.")]
    public bool useAutoStart = false;
    public ScenarioManager.ScenarioPhase autoStartOnPhase = ScenarioManager.ScenarioPhase.Floor;

    [Header("Completion")]
    [Tooltip("Advance ScenarioManager when the sequence completes.")]
    public bool advancePhaseOnComplete = false;
    [Tooltip("Pause before completion events fire.")]
    public float completionPause = 0.5f;
    public UnityEvent onComplete;

    [Header("Debug")]
    public bool logTransitions = true;

    public bool IsRunning { get; private set; }

    private Coroutine runningRoutine;
    private Coroutine pendingAutoStartRoutine;
    private Vector3[]    finalPositions;
    private Vector3[]    baseScales;
    private Quaternion[] finalRotations;
    private Vector3      cachedAssemblyCenter;
    private bool         hasStarted;
    private bool         pendingAutoStart;
    private void OnEnable()
    {
        hasStarted = false;
        pendingAutoStart = false;
        if (hidePartsUntilStart) SetPartsActive(false);
        if (useAutoStart) ScenarioManager.OnPhaseChanged += OnPhaseChanged;
    }

    private void OnDisable()
    {
        if (useAutoStart) ScenarioManager.OnPhaseChanged -= OnPhaseChanged;
        if (pendingAutoStartRoutine != null) StopCoroutine(pendingAutoStartRoutine);
        pendingAutoStartRoutine = null;
        pendingAutoStart = false;
        StopSequence();
    }

    private void OnPhaseChanged(ScenarioManager.ScenarioPhase phase)
    {
        if (phase != autoStartOnPhase) return;

        pendingAutoStart = true;
        if (hidePartsUntilStart) SetPartsActive(false);
        if (pendingAutoStartRoutine != null) StopCoroutine(pendingAutoStartRoutine);
        pendingAutoStartRoutine = StartCoroutine(StartAfterVisibilitySettles());
    }

    private void LateUpdate()
    {
        if (hidePartsUntilStart && !hasStarted)
            SetPartsActive(false);
    }

    private IEnumerator StartAfterVisibilitySettles()
    {
        yield return null;
        if (hidePartsUntilStart) SetPartsActive(false);
        pendingAutoStart = false;
        pendingAutoStartRoutine = null;
        StartSequence();
    }

    [ContextMenu("Start Sequence")]
    public void StartSequence()
    {
        if (IsRunning)
        {
            if (logTransitions) Debug.Log($"[{name}] Sequence already running.");
            return;
        }

        if (parts == null || parts.Count == 0)
        {
            if (logTransitions) Debug.LogWarning($"[{name}] No parts registered.");
            FireComplete();
            return;
        }

        hasStarted = true;
        pendingAutoStart = false;
        runningRoutine = StartCoroutine(RunSequence());
    }

    public void StopSequence()
    {
        if (runningRoutine != null) StopCoroutine(runningRoutine);
        runningRoutine = null;
        // 진행 중이던 적층이 중단돼도 배경음 덕킹이 풀리지 않는 일이 없게 복귀.
        if (IsRunning && duckBgmWhileRunning && BGMManager.Instance != null)
            BGMManager.Instance.DuckExit();
        IsRunning = false;
    }

    [ContextMenu("Skip to Final")]
    public void SkipToFinal()
    {
        if (parts == null) return;

        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            if (part == null || part.target == null) continue;
            part.target.gameObject.SetActive(true);
        }

        if (logTransitions) Debug.Log($"[{name}] Skipped sequence.");
        FireComplete();
    }

    private IEnumerator RunSequence()
    {
        IsRunning = true;
        if (logTransitions) Debug.Log($"[{name}] Sequence started. Parts: {parts.Count}");

        // 자동적층 시작 — 효과음 1회 + (옵션) 배경음 구간 덕킹 시작.
        if (sequenceStartClip != null && sequenceAudioSource != null)
            sequenceAudioSource.PlayOneShot(sequenceStartClip, sequenceStartVolume);
        if (duckBgmWhileRunning && BGMManager.Instance != null)
            BGMManager.Instance.DuckEnter();

        finalPositions = new Vector3[parts.Count];
        baseScales     = new Vector3[parts.Count];
        finalRotations = new Quaternion[parts.Count];

        // Pre-pass: 각 부재의 최종 위치/회전/스케일 캐싱 + 비활성화
        Vector3 sumPos = Vector3.zero;
        int validCount = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            if (part == null || part.target == null) continue;

            finalPositions[i] = part.target.position;
            finalRotations[i] = part.target.rotation;
            baseScales[i]     = part.target.localScale;
            part.target.gameObject.SetActive(false);

            sumPos += finalPositions[i];
            validCount++;
        }

        ApplySupportTopDelta();

        // FromOutside 모드용 중심점: 명시 안 됐으면 부재 평균
        cachedAssemblyCenter = outsideCenter != null
            ? outsideCenter.position
            : (validCount > 0 ? sumPos / validCount : Vector3.zero);

        // 순서대로 fly-in
        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            if (part == null || part.target == null) continue;

            float delay = part.delayOverride >= 0f ? part.delayOverride : defaultPartDelay;
            if (i > 0 && delay > 0f) yield return new WaitForSeconds(delay);

            Vector3 offset = ComputeStartOffset(part, i, finalPositions[i]);
            yield return StartCoroutine(DropPart(
                part.target,
                finalPositions[i] + offset,
                finalPositions[i],
                finalRotations[i],
                baseScales[i]));

            PlayLandFx(finalPositions[i], i);
        }

        if (completionPause > 0f) yield return new WaitForSeconds(completionPause);

        // 자동적층 종료 — 구간 덕킹 복귀(배경음 원래 크기로).
        if (duckBgmWhileRunning && BGMManager.Instance != null)
            BGMManager.Instance.DuckExit();

        if (logTransitions) Debug.Log($"[{name}] Sequence complete.");
        FireComplete();
        runningRoutine = null;
        IsRunning = false;
    }

    private IEnumerator DropPart(Transform target, Vector3 from, Vector3 to, Quaternion finalRotation, Vector3 baseScale)
    {
        // 시작 회전: 최종 회전 + 무작위 jitter (트랜스포머 느낌)
        Quaternion startRotation = finalRotation;
        if (startRotationJitter > 0.001f)
        {
            float j = startRotationJitter;
            startRotation = finalRotation * Quaternion.Euler(
                UnityEngine.Random.Range(-j, j),
                UnityEngine.Random.Range(-j, j),
                UnityEngine.Random.Range(-j, j));
        }

        target.position   = from;
        target.rotation   = startRotation;
        target.localScale = baseScale;
        target.gameObject.SetActive(true);

        float elapsed = 0f;
        float duration = Mathf.Max(0.01f, dropDuration);

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float eased = dropCurve != null && dropCurve.length > 1 ? dropCurve.Evaluate(t) : EaseOutCubic(t);
            target.position = Vector3.LerpUnclamped(from, to, eased);
            if (startRotationJitter > 0.001f)
                target.rotation = Quaternion.SlerpUnclamped(startRotation, finalRotation, eased);
            yield return null;
        }

        target.position = to;
        target.rotation = finalRotation;

        if (impactBounceAmount > 0.001f)
            yield return StartCoroutine(ImpactBounce(target, to, baseScale));
    }

    /// <summary>StartMode에 따라 부재의 등장 시작 offset을 계산.</summary>
    private Vector3 ComputeStartOffset(AssemblyPart part, int index, Vector3 finalPos)
    {
        // 개별 override가 우선
        if (part.useOffsetOverride) return part.startOffsetOverride;

        switch (startMode)
        {
            case StartMode.FromAbove:
                return defaultStartOffset;

            case StartMode.FromBelow:
                return new Vector3(0f, -Mathf.Abs(startDistance), 0f);

            case StartMode.FromOutsideHorizontal:
            {
                // 부재 → 중심으로의 반대 방향(즉 바깥) Y 무시
                Vector3 dir = finalPos - cachedAssemblyCenter;
                dir.y = 0f;
                if (dir.sqrMagnitude < 0.0001f)
                    return new Vector3(0f, startDistance, 0f);
                return dir.normalized * startDistance;
            }

            case StartMode.FromOutsideRadial:
            {
                Vector3 dir = finalPos - cachedAssemblyCenter;
                if (dir.sqrMagnitude < 0.0001f)
                    return new Vector3(0f, startDistance, 0f);
                return dir.normalized * startDistance;
            }

            case StartMode.AlternateSides:
                // 짝수 index = 왼쪽, 홀수 index = 오른쪽
                return (index % 2 == 0 ? Vector3.left : Vector3.right) * startDistance
                       + Vector3.up * 0.5f; // 살짝 위에서 들어오는 살미

            case StartMode.PerPartOnly:
                return Vector3.zero;

            default:
                return defaultStartOffset;
        }
    }

    private IEnumerator ImpactBounce(Transform target, Vector3 anchor, Vector3 baseScale)
    {
        float elapsed = 0f;
        float duration = Mathf.Max(0.01f, impactBounceDuration);

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float dip = Mathf.Sin(t * Mathf.PI) * impactBounceAmount;
            target.position = anchor + Vector3.down * dip;
            target.localScale = baseScale * (1f + dip * 0.5f);
            yield return null;
        }

        target.position = anchor;
        target.localScale = baseScale;
    }

    private void PlayLandFx(Vector3 position, int index)
    {
        if (jointFlashFX != null) Instantiate(jointFlashFX, position, Quaternion.identity);

        if (partLandSounds == null || partLandSounds.Length == 0) return;

        int clipIndex = Mathf.Min(index, partLandSounds.Length - 1);
        AudioClip clip = partLandSounds[clipIndex % partLandSounds.Length];
        if (clip != null) AudioSource.PlayClipAtPoint(clip, position, soundVolume);
    }

    private void FireComplete()
    {
        onComplete?.Invoke();
        if (advancePhaseOnComplete && ScenarioManager.Instance != null)
            ScenarioManager.Instance.AdvancePhase();
    }

    private void SetPartsActive(bool active)
    {
        if (parts == null) return;

        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            if (part == null || part.target == null) continue;
            part.target.gameObject.SetActive(active);
        }
    }

    private void ApplySupportTopDelta()
    {
        if (!alignFinalYToSupportDelta || supportRoot == null || referenceSupportTopY == 0f)
            return;

        if (!TryGetTopY(supportRoot, out float currentTopY))
            return;

        float deltaY = currentTopY - referenceSupportTopY;
        if (Mathf.Abs(deltaY) < 0.001f)
            return;

        for (int i = 0; i < finalPositions.Length; i++)
            finalPositions[i] += Vector3.up * deltaY;

        if (logTransitions)
            Debug.Log($"[{name}] shifted final Y by pillar delta {deltaY:F3}");
    }

    private static bool TryGetTopY(Transform root, out float topY)
    {
        topY = float.NegativeInfinity;
        bool found = false;

        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            topY = found ? Mathf.Max(topY, renderer.bounds.max.y) : renderer.bounds.max.y;
            found = true;
        }

        return found;
    }

    private static float EaseOutCubic(float t) => 1f - Mathf.Pow(1f - t, 3f);
}
