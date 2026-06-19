using Leap;
//using Leap.Unity;
using UnityEngine;
using Hanok.Managers;

namespace Hanok.Interaction
{
    /// <summary>
    /// Leap Motion 손 데이터를 분석하여 '망치질' 제스처를 인식하는 컴포넌트.
    ///
    /// <para>
    /// <b>감지 알고리즘:</b><br/>
    /// 1. 손바닥 법선(PalmNormal)의 Y값이 임계값 이하 → 손바닥이 아래를 향함<br/>
    /// 2. 손바닥 속도(PalmVelocity)의 Y값이 임계값 이하 → 아래로 빠르게 움직임<br/>
    /// <see cref="requireFist"/>를 켜면 주먹(GrabStrength) 조건도 추가 검사한다.
    /// </para>
    /// </summary>
    public class HammerMotion : MonoBehaviour
    {
        // ──────────────────────────────────────────────
        // Enum
        // ──────────────────────────────────────────────

        public enum HandSide { Left, Right, Both }

        // ──────────────────────────────────────────────
        // Inspector — Leap Motion
        // ──────────────────────────────────────────────

        [Header("Leap Motion 연결")]
        [Tooltip("LeapServiceProvider 또는 LeapXRServiceProvider. 비워두면 자동 탐색.")]
        [SerializeField] private LeapProvider leapProvider;

        [Tooltip("망치질을 감지할 손.")]
        [SerializeField] private HandSide targetHand = HandSide.Both;

        // ──────────────────────────────────────────────
        // Inspector — 감지 임계값
        // ──────────────────────────────────────────────

        [Header("망치질 감지 임계값")]
        [Tooltip("망치질로 인정할 최소 하강 속도 (m/s). 클수록 강한 동작이 필요.")]
        [SerializeField] private float downwardVelocityThreshold = 1.5f;

        [Tooltip("손바닥이 아래를 향한다고 판정할 PalmNormal.y 임계값.")]
        [Range(-1f, 0f)]
        [SerializeField] private float palmDownThreshold = -0.4f;

        [Tooltip("true이면 주먹(GrabStrength) 조건도 함께 검사한다.")]
        [SerializeField] private bool requireFist = false;

        [Range(0f, 1f)]
        [SerializeField] private float grabStrengthThreshold = 0.6f;

        // ──────────────────────────────────────────────
        // Inspector — 쿨타임
        // ──────────────────────────────────────────────

        [Header("쿨타임")]
        [Tooltip("망치질 인식 후 다음 인식까지 최소 대기 시간(초).")]
        [SerializeField] private float cooldownDuration = 1.0f;

        // ──────────────────────────────────────────────
        // Inspector — 피드백
        // ──────────────────────────────────────────────

        [Header("피드백 (선택)")]
        [SerializeField] private AudioSource hammerSfx;
        [SerializeField] private ParticleSystem hammerParticle;

        // ──────────────────────────────────────────────
        // Runtime State
        // ──────────────────────────────────────────────

        private float _nextAllowedTime = 0f;
        private bool  _wasMovingDown   = false;

        // ──────────────────────────────────────────────
        // Unity Lifecycle
        // ──────────────────────────────────────────────

        private void Awake()
        {
            if (leapProvider == null)
            {
                leapProvider = FindAnyObjectByType<LeapProvider>();

                if (leapProvider == null)
                    Debug.LogError("[HammerMotion] LeapProvider를 씬에서 찾을 수 없습니다.");
            }
        }

        private void OnEnable()
        {
            if (leapProvider != null)
                leapProvider.OnUpdateFrame += OnUpdateFrame;
        }

        private void OnDisable()
        {
            if (leapProvider != null)
                leapProvider.OnUpdateFrame -= OnUpdateFrame;
        }

        // ──────────────────────────────────────────────
        // Frame Handler
        // ──────────────────────────────────────────────

        private void OnUpdateFrame(Frame frame)
        {
            if (GuideInputGate.IsLocked)
            {
                _wasMovingDown = false;
                return;
            }

            foreach (Hand hand in frame.Hands)
            {
                if (!IsTargetHand(hand)) continue;

                if (DetectHammerStroke(hand))
                {
                    OnHammerDetected(hand);
                    break;
                }
            }
        }

        // ──────────────────────────────────────────────
        // Detection Logic
        // ──────────────────────────────────────────────

        private bool DetectHammerStroke(Hand hand)
        {
            if (Time.time < _nextAllowedTime) return false;

            bool palmFacingDown = hand.PalmNormal.y < palmDownThreshold;
            bool movingDownFast = hand.PalmVelocity.y < -downwardVelocityThreshold;
            bool fistCondition  = !requireFist || hand.GrabStrength >= grabStrengthThreshold;

            bool isHammering = palmFacingDown && movingDownFast && fistCondition;
            bool triggered   = isHammering && !_wasMovingDown;
            _wasMovingDown   = isHammering;

            return triggered;
        }

        private bool IsTargetHand(Hand hand) => targetHand switch
        {
            HandSide.Left  => hand.IsLeft,
            HandSide.Right => !hand.IsLeft,
            HandSide.Both  => true,
            _              => false,
        };

        // ──────────────────────────────────────────────
        // Trigger Handler
        // ──────────────────────────────────────────────

        private void OnHammerDetected(Hand hand)
        {
            Debug.Log($"[HammerMotion] 망치질 감지! 손: {(hand.IsLeft ? "왼쪽" : "오른쪽")}, " +
                      $"속도: {hand.PalmVelocity.y:F2} m/s");

            if (BuildManager.Instance != null)
                BuildManager.Instance.TriggerNextLayer();

            hammerSfx?.Play();

            if (hammerParticle != null)
            {
                hammerParticle.transform.position = hand.PalmPosition;
                hammerParticle.Play();
            }

            _nextAllowedTime = Time.time + cooldownDuration;
            _wasMovingDown   = false;
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            bool onCooldown = Time.time < _nextAllowedTime;
            Gizmos.color = onCooldown ? Color.red : Color.green;
            Gizmos.DrawWireSphere(transform.position, 0.05f);
        }
#endif
    }
}
