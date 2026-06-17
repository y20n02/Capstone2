using System.Collections;
using Hanok.Managers;
using Leap;
using UnityEngine;

/// <summary>
/// Starts the bracket step as a hand-press insertion instead of hammer hits.
/// It uses the current AutoAssemblySequencer part list until the bracket assets
/// are split out into their own dedicated interaction objects.
/// </summary>
public class BracketHammerStartController : MonoBehaviour
{
    public AutoAssemblySequencer sequencer;
    public LeapProvider leapProvider;
    public ScenarioManager.ScenarioPhase targetPhase = ScenarioManager.ScenarioPhase.Bracket;

    [Header("Hand Insert")]
    [Tooltip("The first bracket part the user presses into place.")]
    public int leadPartIndex = 0;
    [Tooltip("How far above the fitted position the first bracket starts.")]
    public Vector3 insertStartOffset = new Vector3(0f, 0.9f, 0f);
    [Tooltip("Optional root for placed pillars. If empty, a child named '기둥' is searched.")]
    public Transform pillarRoot;
    [Tooltip("OFF keeps the scene-authored final boaji position. ON snaps the lead part bottom to the nearest pillar top.")]
    public bool alignFinalYToPillarTop = false;
    [Tooltip("Extra offset applied after optional pillar-top alignment. Use this to fine tune boaji seating without moving scene assets.")]
    public Vector3 finalPositionOffset = Vector3.zero;
    public float pillarSearchRadius = 1.2f;
    public float pillarContactGap = 0.02f;
    public float pushVelocity = 0.55f;
    public float resetUpVelocity = 0.12f;
    public int requiredTaps = 4;
    public float tapProgressStep = 0.28f;
    public float tapCooldown = 0.55f;
    public float tapInsertDuration = 0.18f;
    public float tapBounceAmount = 0.12f;
    [Tooltip("타격 진행도(0~1) → 삽입 깊이(0~1) 매핑. Linear(직선)이면 매 타격 같은 양으로 들어감(기본·권장). " +
             "비어 있어도 Linear로 처리. EaseOut 곡선을 넣으면 처음 푹/나중 찔끔(기존 동작), " +
             "EaseIn으로 넣으면 처음 찔끔/끝에 쾅 박히는 느낌.")]
    public AnimationCurve tapInsertCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
    [Range(0f, 1f)] public float activePinchThreshold = 0.65f;
    [Range(0f, 1f)] public float activeGrabThreshold = 0.55f;
    [Tooltip("OFF면 손이 어떤 상태든 swing만 감지하면 tap 인정. ON이면 pinch/grab 잡고 swing해야 함.")]
    public bool requireActiveHand = false;
    public float partStagger = 0.12f;
    public float cascadeDuration = 0.45f;
    public float finalSnapDuration = 0.25f;

    [Header("Debug")]
    public bool logTransitions = true;

    private bool _armed;
    private bool _completed;
    private bool _tapReady = true;
    private int _tapCount;
    private float _progress;
    private float _lastLoggedProgress;
    private float _nextTapTime;
    private Transform[] _targets;
    private Vector3[] _finalPositions;
    private Quaternion[] _finalRotations;
    private Vector3[] _baseScales;
    private Coroutine _leadInsertRoutine;
    private Coroutine _finishRoutine;

    private void Awake()
    {
        if (sequencer == null) sequencer = GetComponent<AutoAssemblySequencer>();
        if (leapProvider == null) leapProvider = FindAnyObjectByType<LeapProvider>();
    }

    private void OnEnable()
    {
        if (sequencer != null) sequencer.useAutoStart = false;
        ScenarioManager.OnPhaseChanged += OnPhaseChanged;

        if (ScenarioManager.Instance != null &&
            ScenarioManager.Instance.CurrentPhase == targetPhase)
            Arm();
    }

    private void OnDisable()
    {
        ScenarioManager.OnPhaseChanged -= OnPhaseChanged;
        if (_finishRoutine != null) StopCoroutine(_finishRoutine);
        _finishRoutine = null;
        _armed = false;
    }

    private void Update()
    {
        if (GuideInputGate.IsLocked) return;

        if (!_armed || _completed || sequencer == null || leapProvider == null) return;

        Frame frame = leapProvider.CurrentFrame;
        if (frame == null) return;

        UpdateTapReady(frame);
        if (!TryDetectTap(frame)) return;

        _nextTapTime = Time.time + tapCooldown;
        _tapReady = false;
        float fromProgress = _progress;
        _tapCount++;
        int safeRequiredTaps = Mathf.Max(1, requiredTaps);
        _progress = Mathf.Clamp01(_tapCount / (float)safeRequiredTaps);

        if (_leadInsertRoutine != null) StopCoroutine(_leadInsertRoutine);
        _leadInsertRoutine = StartCoroutine(AnimateLeadTap(fromProgress, _progress));

        if (logTransitions && _progress - _lastLoggedProgress >= 0.2f)
        {
            _lastLoggedProgress = _progress;
            Debug.Log($"[BracketInsert] tap insert {_progress:P0}");
        }

        if (_progress >= 1f)
            _finishRoutine = StartCoroutine(FinishInsert());
    }

    private void OnPhaseChanged(ScenarioManager.ScenarioPhase phase)
    {
        if (phase == targetPhase) Arm();
        else Disarm();
    }

    private void Arm()
    {
        if (sequencer == null) return;

        CacheSequencerParts();
        _armed = true;
        _completed = false;
        _tapReady = true;
        _tapCount = 0;
        _progress = 0f;
        _lastLoggedProgress = 0f;
        _nextTapTime = 0f;
        ApplyLeadProgress(0f);

        if (logTransitions)
            Debug.Log("[BracketInsert] armed - tap the first bracket down into place");
    }

    private void Disarm()
    {
        _armed = false;
        if (!_completed) HideSequencerParts();
    }

    private void HideSequencerParts()
    {
        if (sequencer == null || sequencer.parts == null) return;

        foreach (var part in sequencer.parts)
        {
            if (part != null && part.target != null)
                part.target.gameObject.SetActive(false);
        }
    }

    private void CacheSequencerParts()
    {
        int count = sequencer.parts != null ? sequencer.parts.Count : 0;
        _targets = new Transform[count];
        _finalPositions = new Vector3[count];
        _finalRotations = new Quaternion[count];
        _baseScales = new Vector3[count];

        for (int i = 0; i < count; i++)
        {
            Transform target = sequencer.parts[i]?.target;
            _targets[i] = target;
            if (target == null) continue;

            _finalPositions[i] = target.position;
            _finalRotations[i] = target.rotation;
            _baseScales[i] = target.localScale;
            target.gameObject.SetActive(i == LeadIndex);
        }

        AlignFinalPositions();
    }

    private int LeadIndex
    {
        get
        {
            if (_targets == null || _targets.Length == 0) return 0;
            return Mathf.Clamp(leadPartIndex, 0, _targets.Length - 1);
        }
    }

    private void UpdateTapReady(Frame frame)
    {
        bool hasActiveHand = false;
        bool resetMotion = false;

        foreach (Hand hand in frame.Hands)
        {
            if (!IsActiveHand(hand)) continue;
            hasActiveHand = true;
            if (hand.PalmVelocity.y > resetUpVelocity)
                resetMotion = true;
        }

        if (!hasActiveHand || resetMotion)
            _tapReady = true;
    }

    private bool TryDetectTap(Frame frame)
    {
        if (!_tapReady || Time.time < _nextTapTime) return false;

        foreach (Hand hand in frame.Hands)
        {
            if (!IsActiveHand(hand)) continue;
            if (-hand.PalmVelocity.y >= pushVelocity)
                return true;
        }

        return false;
    }

    private bool IsActiveHand(Hand hand)
    {
        if (hand == null) return false;
        if (!requireActiveHand) return true; // pinch/grab 안 잡아도 swing만으로 인정
        return hand.PinchStrength >= activePinchThreshold ||
               hand.GrabStrength >= activeGrabThreshold;
    }

    private void ApplyLeadProgress(float progress)
    {
        if (_targets == null || _targets.Length == 0) return;

        int index = LeadIndex;
        Transform target = _targets[index];
        if (target == null) return;

        float eased = EvalInsert(progress);
        target.position = GetLeadPosition(index, eased, 0f);
        target.rotation = _finalRotations[index];
        target.localScale = _baseScales[index];
        target.gameObject.SetActive(true);
    }

    private Vector3 GetLeadPosition(int index, float easedProgress, float bounceDown)
    {
        Vector3 start = _finalPositions[index] + insertStartOffset;
        Vector3 basePosition = Vector3.LerpUnclamped(start, _finalPositions[index], easedProgress);
        return basePosition + Vector3.down * bounceDown;
    }

    /// <summary>타격 진행도(0~1)를 삽입 깊이(0~1)로 변환. tapInsertCurve가 비면 Linear(매 타격 동일).</summary>
    private float EvalInsert(float progress)
    {
        progress = Mathf.Clamp01(progress);
        return (tapInsertCurve != null && tapInsertCurve.length > 1)
            ? tapInsertCurve.Evaluate(progress)
            : progress;
    }

    private IEnumerator AnimateLeadTap(float fromProgress, float toProgress)
    {
        if (_targets == null || _targets.Length == 0) yield break;

        int index = LeadIndex;
        Transform target = _targets[index];
        if (target == null) yield break;

        float elapsed = 0f;
        float duration = Mathf.Max(0.01f, tapInsertDuration);
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float smooth = Mathf.SmoothStep(0f, 1f, t);
            float p = Mathf.Lerp(fromProgress, toProgress, smooth);
            float eased = EvalInsert(p);
            float bounce = Mathf.Sin(t * Mathf.PI) * tapBounceAmount;

            target.position = GetLeadPosition(index, eased, bounce);
            target.rotation = _finalRotations[index];
            target.localScale = _baseScales[index];
            target.gameObject.SetActive(true);
            yield return null;
        }

        ApplyLeadProgress(toProgress);
        _leadInsertRoutine = null;
    }

    private void AlignFinalPositions()
    {
        if (alignFinalYToPillarTop)
            AlignFinalPositionsToPillarTop();

        if (finalPositionOffset.sqrMagnitude < 0.000001f) return;

        for (int i = 0; i < _finalPositions.Length; i++)
            _finalPositions[i] += finalPositionOffset;

        if (logTransitions)
            Debug.Log($"[BracketInsert] applied final position offset {finalPositionOffset}");
    }

    private void AlignFinalPositionsToPillarTop()
    {
        if (_targets == null || _targets.Length == 0) return;

        int lead = LeadIndex;
        Transform leadTarget = _targets[lead];
        if (leadTarget == null) return;

        Bounds leadBounds;
        if (!TryGetRendererBounds(leadTarget, out leadBounds)) return;

        Transform root = pillarRoot != null ? pillarRoot : FindTransformByName("기둥");
        if (root == null) return;

        Vector3 leadXZ = new Vector3(leadBounds.center.x, 0f, leadBounds.center.z);
        float bestTop = float.NegativeInfinity;
        float bestDistance = float.PositiveInfinity;

        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            Bounds bounds = renderer.bounds;
            Vector3 pillarXZ = new Vector3(bounds.center.x, 0f, bounds.center.z);
            float distance = Vector3.Distance(leadXZ, pillarXZ);
            if (distance > pillarSearchRadius || distance >= bestDistance) continue;

            bestDistance = distance;
            bestTop = bounds.max.y;
        }

        if (float.IsNegativeInfinity(bestTop)) return;

        float yOffset = bestTop + pillarContactGap - leadBounds.min.y;
        if (Mathf.Abs(yOffset) < 0.001f) return;

        for (int i = 0; i < _finalPositions.Length; i++)
            _finalPositions[i] += Vector3.up * yOffset;

        if (logTransitions)
            Debug.Log($"[BracketInsert] aligned to nearest pillar top, yOffset={yOffset:F3}");
    }

    private static bool TryGetRendererBounds(Transform root, out Bounds bounds)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        bounds = new Bounds(root.position, Vector3.zero);
        bool hasBounds = false;

        foreach (Renderer renderer in renderers)
        {
            if (!hasBounds)
            {
                bounds = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return hasBounds;
    }

    private static Transform FindTransformByName(string objectName)
    {
        foreach (Transform transform in Resources.FindObjectsOfTypeAll<Transform>())
        {
            if (transform.name != objectName) continue;
            if (!transform.gameObject.scene.IsValid()) continue;
            return transform;
        }

        return null;
    }

    private IEnumerator FinishInsert()
    {
        _completed = true;
        _armed = false;

        float fromProgress = _progress;
        float elapsed = 0f;
        float duration = Mathf.Max(0.01f, finalSnapDuration);
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            ApplyLeadProgress(Mathf.Lerp(fromProgress, 1f, t));
            yield return null;
        }

        ApplyLeadProgress(1f);
        yield return StartCoroutine(CascadeRemainingParts());

        if (logTransitions)
            Debug.Log("[BracketInsert] complete -> next phase");

        if (ScenarioManager.Instance != null)
            ScenarioManager.Instance.AdvancePhase();
    }

    private IEnumerator CascadeRemainingParts()
    {
        if (_targets == null || _targets.Length <= 1) yield break;

        int lead = LeadIndex;
        float delay = Mathf.Max(0f, partStagger);
        for (int i = 0; i < _targets.Length; i++)
        {
            if (i == lead) continue;

            Transform target = _targets[i];
            if (target == null) continue;

            StartCoroutine(AnimatePartIntoPlace(i));
            if (delay > 0f) yield return new WaitForSeconds(delay);
        }

        yield return new WaitForSeconds(Mathf.Max(0.01f, cascadeDuration));
    }

    private IEnumerator AnimatePartIntoPlace(int index)
    {
        Transform target = _targets[index];
        if (target == null) yield break;

        Vector3 start = _finalPositions[index] + insertStartOffset;
        target.position = start;
        target.rotation = _finalRotations[index];
        target.localScale = _baseScales[index];
        target.gameObject.SetActive(true);

        float elapsed = 0f;
        float duration = Mathf.Max(0.01f, cascadeDuration);
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            target.position = Vector3.LerpUnclamped(start, _finalPositions[index], eased);
            yield return null;
        }

        target.position = _finalPositions[index];
        target.rotation = _finalRotations[index];
        target.localScale = _baseScales[index];
    }
}
