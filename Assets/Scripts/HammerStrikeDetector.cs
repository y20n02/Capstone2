using UnityEngine;
using UnityEngine.Events;
using Leap;

/// <summary>
/// Ultraleap 손 추적 기반 망치질(Overhead Strike) 모션 감지기.
/// 손바닥의 하강 속도가 임계값을 초과하면 OnHammerStrike 이벤트를 발생시킵니다.
/// </summary>
public class HammerStrikeDetector : MonoBehaviour
{
    [Header("Leap Motion")]
    public LeapServiceProvider leapProvider;

    [Header("Strike 감지 설정")]
    [Tooltip("망치질로 인식할 손 하강 속도 임계값 (m/s). 기본값 1.5")]
    public float strikeVelocityThreshold = 1.5f;

    [Tooltip("연속 오작동 방지 쿨다운 시간 (초)")]
    public float cooldownSeconds = 0.8f;

    [Header("이벤트")]
    [Tooltip("망치질 감지 시 발생. 타격 순간의 손바닥 위치(Vector3)를 전달합니다.")]
    public UnityEvent<Vector3> OnHammerStrike;

    private float _cooldownTimer;

    void Awake()
    {
        if (leapProvider == null)
            leapProvider = FindAnyObjectByType<LeapServiceProvider>();
    }

    void Update()
    {
        if (_cooldownTimer > 0f)
        {
            _cooldownTimer -= Time.deltaTime;
            return;
        }

        if (leapProvider == null) return;

        Frame frame = leapProvider.CurrentFrame;
        if (frame == null || frame.Hands.Count == 0) return;

        foreach (Hand hand in frame.Hands)
        {
            // 하강 속도 체크 (Y축 음수 = 아래로)
            if (hand.PalmVelocity.y < -strikeVelocityThreshold)
            {
                _cooldownTimer = cooldownSeconds;
                OnHammerStrike?.Invoke(hand.PalmPosition);
                break; // 한 프레임에 한 번만 처리
            }
        }
    }
}
