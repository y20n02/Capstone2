using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using Leap;

namespace Hanok.Interaction
{
    /// <summary>
    /// ⑱ 창호지 시공 — 양손을 펴서 창호지(window3) 정면을 두 손으로 밀면 끼워지는 인터랙션.
    /// 흐름:
    ///   Awake: target 을 startOffset 만큼 카메라 쪽으로 밀어놓음 (끼우기 전 상태)
    ///   Update: 두 손 모두 펴진 상태면 진행도 증가, target 을 끝 위치까지 lerp
    ///           진행도 1.0 도달 시 OnInserted 발사 + (옵션) AdvancePhase
    /// </summary>
    [DisallowMultipleComponent]
    public class ChanghojiInsertController : MonoBehaviour
    {
        [Header("Target")]
        [Tooltip("끼울 창호지 GameObject (window3).")]
        public Transform target;

        [Tooltip("끝 위치 기준 시작 오프셋. (0, 0, -1) = 카메라 쪽으로 1m 띄움. world coords.")]
        public Vector3 startOffsetWorld = new Vector3(0f, 0f, -1.5f);

        [Header("Hand Detection")]
        public LeapProvider leapProvider;

        [Tooltip("grab strength 이 이하면 '펴진 손'으로 간주.")]
        [Range(0f, 1f)] public float openHandThreshold = 0.35f;

        [Tooltip("ON: 손과 target 간 직접 거리(maxHandDistance)로 판정. OFF: 두 손이 그냥 펴졌는지만 보고 진행 (페이즈가 활성일 때만 동작하니까 거리 체크 없어도 안전).")]
        public bool useDistanceCheck = false;
        [Tooltip("두 손 모두 target 부터 이 거리(m) 안에 있어야 인식 (useDistanceCheck=true 일 때).")]
        public float maxHandDistance = 1.5f;

        [Header("Push Timing")]
        [Tooltip("두 손을 펴고 유지해야 하는 총 시간 (초). 이 시간 동안 lerp 진행.")]
        public float requiredPushDuration = 2.5f;

        [Tooltip("손 떼면 진행도 줄어드는 속도 배수 (1 = 같은 속도로 되돌아감).")]
        public float reverseSpeedMultiplier = 1.5f;

        [Header("Snap")]
        [Tooltip("진행도가 이 값 이상이 되면 끝 위치로 자동 스냅 (1.0=끝까지 밀어야 함, 0.7=어느 정도 밀면 자동 끼움).")]
        [Range(0.1f, 1f)] public float snapThreshold = 0.7f;

        [Tooltip("진행도 도달 후 잠깐 정지 후 다음 단계.")]
        public float postInsertHold = 0.8f;

        [Tooltip("ON: 끝나면 ScenarioManager.AdvancePhase() 자동 호출.")]
        public bool autoAdvanceOnInsert = true;

        [Tooltip("스냅 순간 CameraManager.SwitchCameraByName 으로 전환할 카메라 이름. 비워두면 전환 안 함.")]
        public string snapCameraName = "VC_Changho_End";

        [Tooltip("이 진행도 이상이 되면 미리 카메라 전환 (스냅 임계값보다 작아야 함). 카메라가 먼저 전환되고, 그 시점부터 사용자가 창호지가 끼워지는 모습을 봄.")]
        [Range(0f, 1f)] public float cameraSwitchThreshold = 0.3f;

        [Header("Snap SFX")]
        [Tooltip("스냅(끼움 완료) 순간 재생할 효과음.")]
        public AudioClip snapClip;
        [Tooltip("재생용 AudioSource. 비워두면 자기 GameObject 에 자동 추가.")]
        public AudioSource audioSource;
        [Range(0f, 1f)] public float snapVolume = 1f;

        [Header("Events")]
        public UnityEvent OnPushStarted;
        public UnityEvent<float> OnProgressChanged;
        public UnityEvent OnInserted;

        [Header("Debug")]
        public bool logState = false;

        private Vector3 _endPos;
        private float _progress;
        private bool _started;
        private bool _completed;
        private bool _cameraSwitched;

        void Awake()
        {
            if (target == null) { Debug.LogError("[Changhoji] target 미할당"); enabled = false; return; }
            _endPos = target.position;
            target.position = _endPos + startOffsetWorld;
        }

        void OnEnable()
        {
            if (target != null) target.position = _endPos + startOffsetWorld;
            _progress = 0f;
            _started = false;
            _completed = false;
            _cameraSwitched = false;
        }

        void Update()
        {
            if (Hanok.UI.PhaseIntroController.IsIntroActive) return; // 인트로 타이틀 동안 입력 차단
            if (_completed || target == null) return;
            if (GuideInputGate.IsLocked) return;

            bool bothOpen = HasBothOpenHandsNear(target.position, maxHandDistance);

            float dt = Time.deltaTime;
            float prev = _progress;
            if (bothOpen)
            {
                _progress = Mathf.Min(1f, _progress + dt / Mathf.Max(0.001f, requiredPushDuration));
                if (!_started) { _started = true; OnPushStarted?.Invoke(); }
            }
            else
            {
                _progress = Mathf.Max(0f, _progress - dt * reverseSpeedMultiplier / Mathf.Max(0.001f, requiredPushDuration));
            }

            target.position = Vector3.Lerp(_endPos + startOffsetWorld, _endPos, _progress);

            if (Mathf.Abs(_progress - prev) > 1e-4f) OnProgressChanged?.Invoke(_progress);
            if (logState) Debug.Log($"[Changhoji] bothOpen={bothOpen} progress={_progress:F2}");

            // cameraSwitchThreshold 도달 시 미리 카메라 전환 (스냅보다 일찍)
            if (!_cameraSwitched && _progress >= cameraSwitchThreshold)
            {
                _cameraSwitched = true;
                SwitchCameraOnSnap();
            }

            // snapThreshold 도달 시 자동 스냅 (어느 정도 밀면 딱 끼움)
            if (_progress >= snapThreshold)
            {
                _completed = true;
                _progress = 1f;
                target.position = _endPos;  // 정확히 끝 위치로 스냅
                PlaySnapSFX();
                // 혹시 cameraSwitchThreshold 가 snapThreshold 보다 큰 경우 대비
                if (!_cameraSwitched) { _cameraSwitched = true; SwitchCameraOnSnap(); }
                StartCoroutine(FinishSequence());
            }
        }

        void SwitchCameraOnSnap()
        {
            if (string.IsNullOrEmpty(snapCameraName)) return;
            var cm = UnityEngine.Object.FindAnyObjectByType<Hanok.Camera.CameraManager>();
            if (cm != null) cm.SwitchCameraByName(snapCameraName);
            else Debug.LogWarning("[Changhoji] CameraManager 못 찾음 — 카메라 전환 스킵");
        }

        void PlaySnapSFX()
        {
            if (snapClip == null) return;
            if (audioSource == null)
            {
                audioSource = GetComponent<AudioSource>();
                if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 0f; // 2D
            }
            audioSource.PlayOneShot(snapClip, snapVolume);
        }

        IEnumerator FinishSequence()
        {
            if (postInsertHold > 0f) yield return new WaitForSeconds(postInsertHold);
            OnInserted?.Invoke();
            if (autoAdvanceOnInsert && ScenarioManager.Instance != null)
                ScenarioManager.Instance.AdvancePhase();
        }

        bool HasBothOpenHandsNear(Vector3 center, float radius)
        {
            if (GuideInputGate.IsLocked) return false;
            if (leapProvider == null) return false;
            var frame = leapProvider.CurrentFrame;
            if (frame == null) return false;
            bool left = false, right = false;
            foreach (var h in frame.Hands)
            {
                if (h.GrabStrength > openHandThreshold) continue;
                if (useDistanceCheck && Vector3.Distance((Vector3)h.PalmPosition, center) > radius) continue;
                if (h.IsLeft) left = true; else right = true;
            }
            return left && right;
        }

#if UNITY_EDITOR
        [ContextMenu("Force Complete")]
        private void EditorForceComplete()
        {
            if (!Application.isPlaying) { Debug.LogWarning("Play 모드에서만"); return; }
            _progress = 1f;
            target.position = _endPos;
            if (!_completed) { _completed = true; PlaySnapSFX(); SwitchCameraOnSnap(); StartCoroutine(FinishSequence()); }
        }

        [ContextMenu("Reset To Start")]
        private void EditorReset()
        {
            if (target == null) return;
            _endPos = target.position;
            target.position = _endPos + startOffsetWorld;
            _progress = 0f; _started = false; _completed = false;
        }
#endif
    }
}
