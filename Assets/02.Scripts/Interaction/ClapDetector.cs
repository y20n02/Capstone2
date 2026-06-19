using UnityEngine;

namespace Hanok.Interaction
{
    /// <summary>
    /// 양손 박수 감지. Leap 손이 빠르게 가까워지면 박수로 판정.
    /// MarudoriMiniGameController가 ConsumeClap()로 체크.
    /// </summary>
    [DisallowMultipleComponent]
    public class ClapDetector : MonoBehaviour
    {
        public Leap.LeapProvider leapProvider;
        [Tooltip("양손 사이 거리가 이 값 이하일 때 박수 후보.")]
        public float clapDistance = 0.1f;
        [Tooltip("양손이 가까워지는 속도가 이 값 이상이어야 박수로 판정 (m/s).")]
        public float clapApproachSpeed = 0.6f;
        [Tooltip("한 번 박수 감지 후 이 시간 동안 추가 감지 차단.")]
        public float cooldown = 0.5f;

        [Tooltip("두 손이 맞닿아 추적이 끊기기 직전 '가까이+빠르게' 상태였으면 이 시간(초) 내 손 소실도 박수로 인정.")]
        public float lostHandGrace = 0.25f;
        [Tooltip("ON이면 매 프레임 손 거리/접근속도를 콘솔에 출력 (튜닝용).")]
        public bool debugLog = false;

        private Vector3 _prevLeft, _prevRight;
        private bool _hasPrev;
        private float _lastClapTime;
        private bool _pendingClap;
        private float _approachingSince = -1f;   // 가까이+빠르게 접근 중이던 마지막 시각
        private float _lastLogTime;

        void Awake()
        {
            // leapProvider 미연결 시 씬에서 자동 탐색 (인스펙터 누락 방지)
            if (leapProvider == null)
            {
                leapProvider = FindObjectOfType<Leap.LeapProvider>();
                if (leapProvider == null)
                    Debug.LogWarning("[ClapDetector] LeapProvider를 찾지 못했습니다. 박수 감지 비활성 (Space 키만 동작).");
            }
        }

        public bool ConsumeClap()
        {
            if (_pendingClap) { _pendingClap = false; return true; }
            return false;
        }

        private void FireClap(string reason)
        {
            if (Time.time - _lastClapTime <= cooldown) return;
            _pendingClap = true;
            _lastClapTime = Time.time;
            _approachingSince = -1f;
            Debug.Log($"[ClapDetector] 박수 감지! ({reason})");
        }

        void Update()
        {
            if (GuideInputGate.IsLocked)
            {
                _hasPrev = false;
                _approachingSince = -1f;
                return;
            }

            if (leapProvider == null) return;
            var frame = leapProvider.CurrentFrame;

            // 두 손이 안 잡힘 — 맞닿는 순간 Leap이 손을 잃는 경우가 많다.
            // 직전에 '가까이+빠르게' 접근 중이었다면 그게 박수다.
            if (frame == null || frame.Hands.Count < 2)
            {
                if (_approachingSince > 0f && Time.time - _approachingSince <= lostHandGrace)
                    FireClap("접근 중 손 소실");
                _hasPrev = false;
                return;
            }

            Vector3 left = Vector3.zero, right = Vector3.zero;
            bool hasL = false, hasR = false;
            foreach (var h in frame.Hands)
            {
                if (h.IsLeft) { left = h.PalmPosition; hasL = true; }
                else { right = h.PalmPosition; hasR = true; }
            }
            if (!hasL || !hasR) { _hasPrev = false; return; }

            float dist = Vector3.Distance(left, right);
            float approachSpeed = 0f;
            if (_hasPrev)
            {
                float prevDist = Vector3.Distance(_prevLeft, _prevRight);
                approachSpeed = (prevDist - dist) / Mathf.Max(Time.deltaTime, 1e-4f);

                // 가까이서 빠르게 접근 중이면 손 소실 폴백을 위해 시각 기록
                if (dist < clapDistance * 2f && approachSpeed > clapApproachSpeed)
                    _approachingSince = Time.time;
                else if (approachSpeed < 0f)
                    _approachingSince = -1f; // 멀어지면 리셋

                // 정상 케이스: 충분히 가깝고 빠르게 접근
                if (dist < clapDistance && approachSpeed > clapApproachSpeed)
                    FireClap($"dist={dist:F3} speed={approachSpeed:F2}");
            }

            if (debugLog && Time.time - _lastLogTime > 0.15f)
            {
                _lastLogTime = Time.time;
                Debug.Log($"[ClapDetector] dist={dist:F3}m speed={approachSpeed:F2}m/s (임계 dist<{clapDistance} speed>{clapApproachSpeed})");
            }

            _prevLeft = left;
            _prevRight = right;
            _hasPrev = true;
        }
    }
}
