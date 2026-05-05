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

    [Header("Smoothing")]
    public float positionLerpSpeed = 24f;
    public float rotationLerpSpeed = 24f;

    [Header("No-Leap Debug")]
    [Tooltip("Optional transform to follow when Leap is unavailable, useful for scene setup without the device.")]
    public Transform debugFollowTarget;
    public bool showWithDebugTarget = true;

    private Quaternion RotationOffset => Quaternion.Euler(rotationOffset);

    private void Awake()
    {
        if (hammerVisual == null)
            hammerVisual = transform;

        if (leapProvider == null)
            leapProvider = FindAnyObjectByType<LeapProvider>();
    }

    private void OnEnable()
    {
        SetVisualVisible(!hideWhenNoHand);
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

        Vector3 palm = bestHand.PalmPosition;
        Vector3 forward = bestHand.Direction.normalized;
        Vector3 up = (-bestHand.PalmNormal).normalized;

        if (forward.sqrMagnitude < 0.0001f || up.sqrMagnitude < 0.0001f)
            return false;

        Quaternion handRotation = Quaternion.LookRotation(forward, up);
        rotation = handRotation * RotationOffset;
        position = palm + handRotation * positionOffset;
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
