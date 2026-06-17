using Leap;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Leap Motion 손바닥의 수평 스와이프(좌→우 또는 우→좌)를 감지하여 UnityEvent 발사.
/// 예: 서까래 적층 애니메이션 트리거.
/// </summary>
public class LeapHandSwipeDetector : MonoBehaviour
{
    public enum HandSide { Left, Right, Either }
    public enum SwipeDirection { LeftToRight, RightToLeft, Either }

    [Header("Leap")]
    public LeapProvider leapProvider;
    public HandSide targetHand = HandSide.Either;

    [Header("Swipe")]
    [Tooltip("어떤 방향 스와이프를 감지할지.")]
    public SwipeDirection direction = SwipeDirection.LeftToRight;

    [Tooltip("스와이프로 인정할 최소 수평 속도 (m/s).")]
    public float minHorizontalSpeed = 0.8f;

    [Tooltip("수평 속도가 수직/깊이 속도의 몇 배 이상이어야 하는지 (잘못된 트리거 방지).")]
    public float horizontalDominanceRatio = 1.5f;

    [Tooltip("최소 누적 수평 이동량 (m). 너무 짧은 흔들림 무시.")]
    public float minTotalDistance = 0.15f;

    [Tooltip("연속 트리거 방지 쿨다운 (초).")]
    public float cooldown = 1.5f;

    [Header("Events")]
    public UnityEvent OnSwipeDetected;

    [Header("Debug")]
    [SerializeField] private bool logDebug = false;

    private float _swipeStartTime = -1f;
    private float _accumulatedDistance;
    private float _lastTriggerTime = -999f;
    private int _swipeSign; // +1 = L→R, -1 = R→L

    private void Awake()
    {
        if (leapProvider == null) leapProvider = FindAnyObjectByType<LeapProvider>();
    }

    private void Update()
    {
        if (Hanok.UI.PhaseIntroController.IsIntroActive) return; // 인트로 타이틀 동안 입력 차단
        if (GuideInputGate.IsLocked)
        {
            ResetSwipe();
            return;
        }

        if (Time.time - _lastTriggerTime < cooldown) return;
        if (leapProvider == null) return;
        Frame frame = leapProvider.CurrentFrame;
        if (frame == null || frame.Hands == null || frame.Hands.Count == 0)
        {
            ResetSwipe();
            return;
        }

        Hand best = null;
        for (int i = 0; i < frame.Hands.Count; i++)
        {
            if (!MatchesHand(frame.Hands[i])) continue;
            best = frame.Hands[i];
            break;
        }
        if (best == null) { ResetSwipe(); return; }

        Vector3 vel = best.PalmVelocity;
        float speedX = Mathf.Abs(vel.x);
        float speedYZ = Mathf.Max(Mathf.Abs(vel.y), Mathf.Abs(vel.z));

        bool horizontalDominant = speedYZ < 0.01f || speedX / speedYZ >= horizontalDominanceRatio;
        bool fastEnough = speedX >= minHorizontalSpeed;

        if (!fastEnough || !horizontalDominant)
        {
            // 충분히 빠르지 않으면 누적 리셋 (단, 잠깐 멈춤 정도는 너그럽게)
            if (Time.time - _swipeStartTime > 0.3f) ResetSwipe();
            return;
        }

        int sign = vel.x > 0 ? +1 : -1;

        if (_swipeStartTime < 0f || sign != _swipeSign)
        {
            // 새 스와이프 시작
            _swipeStartTime = Time.time;
            _swipeSign = sign;
            _accumulatedDistance = 0f;
        }

        _accumulatedDistance += speedX * Time.deltaTime;

        if (_accumulatedDistance >= minTotalDistance && DirectionMatches(_swipeSign))
        {
            if (logDebug) Debug.Log($"[LeapHandSwipeDetector] Swipe {(_swipeSign > 0 ? "L→R" : "R→L")} detected (dist={_accumulatedDistance:F2}m).");
            _lastTriggerTime = Time.time;
            ResetSwipe();
            OnSwipeDetected?.Invoke();
        }
    }

    private bool DirectionMatches(int sign)
    {
        return direction switch
        {
            SwipeDirection.LeftToRight => sign > 0,
            SwipeDirection.RightToLeft => sign < 0,
            SwipeDirection.Either => true,
            _ => false
        };
    }

    private bool MatchesHand(Hand hand) => targetHand switch
    {
        HandSide.Left => hand.IsLeft,
        HandSide.Right => !hand.IsLeft,
        HandSide.Either => true,
        _ => true
    };

    private void ResetSwipe()
    {
        _swipeStartTime = -1f;
        _accumulatedDistance = 0f;
        _swipeSign = 0;
    }

#if UNITY_EDITOR
    [ContextMenu("Test Trigger (Editor)")]
    private void TestTrigger() => OnSwipeDetected?.Invoke();
#endif
}
