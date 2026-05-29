using UnityEngine;

namespace Hanok.CameraSystem
{
    /// <summary>
    /// Cinemachine VC에 부착. OnEnable 시 startTransform → endTransform 사이를 duration 동안 부드럽게 이동.
    /// 페이즈 진입 시 카메라가 천천히 패닝되는 시네마틱 효과용.
    /// </summary>
    [DisallowMultipleComponent]
    public class CameraPanDuringPhase : MonoBehaviour
    {
        [Header("Pan Range")]
        [Tooltip("시작 위치/회전 (비워두면 OnEnable 시점의 현재 transform).")]
        public Transform startTransform;

        [Tooltip("끝 위치/회전.")]
        public Transform endTransform;

        [Header("Timing")]
        [Tooltip("페이즈 진입 후 카메라가 start 위치에 도달하기를 기다리는 시간 (초). Cinemachine 블렌드가 끝날 때까지.")]
        public float preDelay = 1.5f;

        [Tooltip("실제 패닝 시간 (초). 0이면 즉시 endTransform.")]
        public float duration = 6f;

        [Tooltip("OnEnable 시 자동 시작 (VC GameObject가 페이즈마다 enable/disable되는 경우용).")]
        public bool playOnEnable = false;

        [Tooltip("이즈 곡선. (0,0)~(1,1) 정규화. 기본은 EaseInOut.")]
        public AnimationCurve curve = AnimationCurve.EaseInOut(0, 0, 1, 1);

        [Header("Phase Trigger (Cinemachine Priority 방식 호환)")]
        [Tooltip("이 페이즈 진입 시 패닝 시작. CameraManager가 priority로 카메라 전환하는 경우 사용.")]
        public bool triggerOnPhaseChange = true;

        [Tooltip("어느 페이즈에서 패닝을 시작할지.")]
        public ScenarioManager.ScenarioPhase triggerPhase = ScenarioManager.ScenarioPhase.Intro;

        private Vector3 _startPos;
        private Quaternion _startRot;
        private float _elapsed;
        private bool _running;
        private float _preDelayRemaining;
        private bool _inPreDelay;
        public System.Action OnPanStarted; // preDelay 끝나고 실제 패닝 시작 시 호출

        void OnEnable()
        {
            if (playOnEnable) BeginPan();
            if (triggerOnPhaseChange) ScenarioManager.OnPhaseChanged += HandlePhaseChanged;
        }

        void OnDisable()
        {
            if (triggerOnPhaseChange) ScenarioManager.OnPhaseChanged -= HandlePhaseChanged;
        }

        private void HandlePhaseChanged(ScenarioManager.ScenarioPhase phase)
        {
            if (phase == triggerPhase) BeginPan();
        }

        public void BeginPan()
        {
            if (startTransform != null)
            {
                _startPos = startTransform.position;
                _startRot = startTransform.rotation;
                transform.position = _startPos;
                transform.rotation = _startRot;
            }
            else
            {
                _startPos = transform.position;
                _startRot = transform.rotation;
            }

            _elapsed = 0f;
            _preDelayRemaining = preDelay;
            _inPreDelay = preDelay > 0f;
            _running = true;
        }

        void LateUpdate()
        {
            if (!_running || endTransform == null) return;

            // preDelay 동안은 start 위치 고정 (Cinemachine 블렌드가 따라오게)
            if (_inPreDelay)
            {
                _preDelayRemaining -= Time.deltaTime;
                transform.position = _startPos;
                transform.rotation = _startRot;
                if (_preDelayRemaining <= 0f)
                {
                    _inPreDelay = false;
                    OnPanStarted?.Invoke();
                }
                return;
            }

            _elapsed += Time.deltaTime;
            float u = duration > 0f ? Mathf.Clamp01(_elapsed / duration) : 1f;
            float eased = curve != null ? curve.Evaluate(u) : u;

            transform.position = Vector3.LerpUnclamped(_startPos, endTransform.position, eased);
            transform.rotation = Quaternion.SlerpUnclamped(_startRot, endTransform.rotation, eased);

            if (u >= 1f) _running = false;
        }

#if UNITY_EDITOR
        [ContextMenu("Reset to Start")]
        private void ResetToStart()
        {
            if (startTransform != null)
            {
                transform.position = startTransform.position;
                transform.rotation = startTransform.rotation;
            }
            _elapsed = 0f;
            _running = false;
        }
#endif
    }
}
