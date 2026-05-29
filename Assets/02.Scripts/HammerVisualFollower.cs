using Leap;
using UnityEngine;

/// <summary>
/// Keeps a hammer model attached to the tracked hand during hammer interactions.
/// Assign any hammer prefab/model as hammerVisual, then tune positionOffset and rotationOffset.
/// </summary>
public class HammerVisualFollower : MonoBehaviour
{
    public enum HandSide
    {
        Left,
        Right,
        Either
    }

    [Header("Leap")]
    public LeapProvider leapProvider;
    public HandSide targetHand = HandSide.Right;
    public bool requireGrab = true;
    [Range(0f, 1f)] public float grabThreshold = 0.45f;
    public bool hideWhenNoHand = true;

    [Header("Visual")]
    [Tooltip("The hammer model/prefab root. If empty, this transform is used.")]
    public Transform hammerVisual;

    [Tooltip("Local offset from the hand pose. Tune this in Play Mode until the handle sits in the palm.")]
    public Vector3 positionOffset = new Vector3(0.02f, -0.02f, 0.04f);

    [Tooltip("Extra local rotation for the hammer model. Tune this to align your model handle/head.")]
    public Vector3 rotationOffset = new Vector3(80f, 0f, 0f);

    [Header("Rotation Stability")]
    [Tooltip("ON: 망치 회전을 손에 완전히 맞춤 (기존 동작). OFF: 아래 축별 잠금 옵션 사용.")]
    public bool lockToWorldOrientation = true;
    [Tooltip("lockToWorldOrientation이 ON이고 아래 axis 잠금이 모두 OFF일 때 사용할 기본 자세.")]
    public Vector3 lockedEulerAngles = new Vector3(0f, 0f, 0f);
    [Tooltip("ON: 손의 yaw(좌우)만 추적. (lockToWorldOrientation이 ON일 때만 의미 있음)")]
    public bool followHandYaw = true;
    [Tooltip("Z축(roll, 손목 비틀림) 잠금. 망치가 손잡이 축 중심으로 빙글 돌지 않게.")]
    public bool lockZAxis = false;
    [Tooltip("X축(pitch, 상하) 잠금.")]
    public bool lockXAxis = false;
    [Tooltip("Y축(yaw, 좌우) 잠금.")]
    public bool lockYAxis = false;

    [Header("Smoothing")]
    public float positionLerpSpeed = 24f;
    public float rotationLerpSpeed = 24f;

    [Header("Strike Visibility")]
    [Tooltip("If true, the hammer only appears briefly when the hand swings down like a hammer strike.")]
    public bool showOnlyOnStrike = false;
    public float strikeVelocity = 0.6f;
    public float strikeVisibleTime = 0.35f;

    [Header("No-Leap Debug")]
    [Tooltip("Optional transform to follow when Leap is unavailable, useful for scene setup without the device.")]
    public Transform debugFollowTarget;
    public bool showWithDebugTarget = true;

    private Quaternion RotationOffset => Quaternion.Euler(rotationOffset);
    private bool _wasStriking;
    private float _visibleUntil;

    private void Awake()
    {
        if (hammerVisual == null)
            hammerVisual = transform;

        if (leapProvider == null)
            leapProvider = FindAnyObjectByType<LeapProvider>();
    }

    private void OnEnable()
    {
        SetVisualVisible(!(hideWhenNoHand || showOnlyOnStrike));
    }

    private void Update()
    {
        if (TryGetHandPose(out Vector3 position, out Quaternion rotation))
        {
            Follow(position, rotation);
            SetVisualVisible(true);
            return;
        }

        if (debugFollowTarget != null)
        {
            Follow(debugFollowTarget.position, debugFollowTarget.rotation);
            SetVisualVisible(showWithDebugTarget);
            return;
        }

        if (hideWhenNoHand)
            SetVisualVisible(false);
    }

    private bool TryGetHandPose(out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = default;

        if (leapProvider == null) return false;

        Frame frame = leapProvider.CurrentFrame;
        if (frame == null || frame.Hands == null || frame.Hands.Count == 0) return false;

        Hand bestHand = null;
        for (int i = 0; i < frame.Hands.Count; i++)
        {
            Hand hand = frame.Hands[i];
            if (!MatchesTargetHand(hand)) continue;
            if (requireGrab && hand.GrabStrength < grabThreshold) continue;

            bestHand = hand;
            break;
        }

        if (bestHand == null) return false;

        bool striking = bestHand.PalmVelocity.y < -strikeVelocity;
        if (striking && !_wasStriking)
            _visibleUntil = Time.time + strikeVisibleTime;
        _wasStriking = striking;

        if (showOnlyOnStrike && Time.time > _visibleUntil)
            return false;

        Vector3 palm = bestHand.PalmPosition;
        Vector3 forward = bestHand.Direction.normalized;
        Vector3 up = (-bestHand.PalmNormal).normalized;

        if (forward.sqrMagnitude < 0.0001f || up.sqrMagnitude < 0.0001f)
            return false;

        Quaternion handRotation = Quaternion.LookRotation(forward, up);
        position = palm + handRotation * positionOffset;

        // 기본: 손 회전 + 모델 오프셋 그대로 적용.
        Quaternion baseRotation = handRotation * RotationOffset;

        // 축별 잠금 — 잠긴 축은 lockedEulerAngles 값으로 강제.
        if (lockXAxis || lockYAxis || lockZAxis)
        {
            Vector3 eul = baseRotation.eulerAngles;
            if (lockXAxis) eul.x = lockedEulerAngles.x;
            if (lockYAxis) eul.y = lockedEulerAngles.y;
            if (lockZAxis) eul.z = lockedEulerAngles.z;
            rotation = Quaternion.Euler(eul);
        }
        else if (lockToWorldOrientation)
        {
            // 모든 축 잠금 (기존 옵션).
            float handYaw = followHandYaw ? handRotation.eulerAngles.y : 0f;
            rotation = Quaternion.Euler(lockedEulerAngles.x, lockedEulerAngles.y + handYaw, lockedEulerAngles.z);
        }
        else
        {
            // 손 회전 완전 추종.
            rotation = baseRotation;
        }
        return true;
    }

    private bool MatchesTargetHand(Hand hand)
    {
        return targetHand switch
        {
            HandSide.Left => hand.IsLeft,
            HandSide.Right => !hand.IsLeft,
            HandSide.Either => true,
            _ => true
        };
    }

    private void Follow(Vector3 position, Quaternion rotation)
    {
        float posT = 1f - Mathf.Exp(-positionLerpSpeed * Time.deltaTime);
        float rotT = 1f - Mathf.Exp(-rotationLerpSpeed * Time.deltaTime);

        hammerVisual.position = Vector3.Lerp(hammerVisual.position, position, posT);
        hammerVisual.rotation = Quaternion.Slerp(hammerVisual.rotation, rotation, rotT);
    }

    private void SetVisualVisible(bool visible)
    {
        if (hammerVisual != null && hammerVisual.gameObject.activeSelf != visible)
            hammerVisual.gameObject.SetActive(visible);
    }
}
