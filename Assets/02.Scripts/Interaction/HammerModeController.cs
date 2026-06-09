using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Leap;

namespace Hanok.Interaction
{
    /// <summary>
    /// 망치 모드 토글 컨트롤러.
    /// 손 펴고 유지(기본) 또는 버튼 OnClick → 망치 모드 ON → 망치 비주얼/감지기 활성, 다른 인터랙션 비활성.
    /// 손-펴기 홀드(토르 스타일): enableOpenHandHold가 켜져 있으면, 손을 쭉 펴서(open palm)
    /// openHoldDuration초 유지하면 자동으로 망치 모드 ON → 망치가 손으로 날아옴. (버튼 없이 동작.)
    /// 다른 컴포넌트들을 직접 참조하지 않고 인스펙터 리스트로만 다루기 때문에
    /// 페이즈가 늘어나도 ScenarioManager처럼 깔끔하게 확장 가능.
    /// </summary>
    [DisallowMultipleComponent]
    public class HammerModeController : MonoBehaviour
    {
        [Header("Hammer Mode (켤 때 활성화)")]
        [Tooltip("망치 모드 ON일 때 SetActive(true) 시킬 GameObject. 보통 HammerVisualFollower, HammerStrikeDetector가 붙은 GO.")]
        public List<GameObject> activateOnEnter = new List<GameObject>();

        [Tooltip("망치 모드 ON일 때 enabled=true 시킬 컴포넌트. 같은 GameObject에 다른 컴포넌트도 있을 때 사용.")]
        public List<Behaviour> enableOnEnter = new List<Behaviour>();

        [Header("Other Interactions (켤 때 비활성화)")]
        [Tooltip("망치 모드 ON일 때 SetActive(false) 시킬 GameObject. 예: 재료 선택 UI, 스케일 와이어프레임 등.")]
        public List<GameObject> deactivateOnEnter = new List<GameObject>();

        [Tooltip("망치 모드 ON일 때 enabled=false 시킬 컴포넌트. 예: FloorScaleController, MaterialOptionSphere, LeapUIPinchSelector 등.")]
        public List<Behaviour> disableOnEnter = new List<Behaviour>();

        [Header("Toggle Button (선택)")]
        [Tooltip("같은 버튼 이미지로 모드 ON/OFF 시각 차이를 줄 때 사용. 비워도 무방.")]
        public Image toggleButtonImage;
        public Color idleColor = new Color(1f, 1f, 1f, 0.6f);
        public Color activeColor = new Color(1f, 0.86f, 0.3f, 1f);
        [Tooltip("토글 거부될 때 사용할 색상 (예: 와이어가 빨간색일 때).")]
        public Color disabledColor = new Color(1f, 0.4f, 0.4f, 0.4f);

        [Header("Toggle Guard")]
        [Tooltip("ON: canToggle이 false면 클릭 시 모드 켜지 못함.")]
        public bool useToggleGuard = true;
        [Tooltip("외부에서 SetCanToggle(bool)로 set. 와이어 빨간색 = false, 초록색 = true.")]
        public bool canToggle = true;

        [Header("Events")]
        public UnityEvent onEnterHammerMode;
        public UnityEvent onExitHammerMode;

        [Header("Open-Hand Hold Trigger (손 펴고 유지 → 망치, 토르 스타일)")]
        [Tooltip("ON: 버튼 없이, 손을 쭉 펴서(open palm) 일정 시간 유지하면 망치가 손으로 날아옴.")]
        public bool enableOpenHandHold = true;

        [Tooltip("LeapProvider. 비워두면 자동 탐색.")]
        public LeapProvider leapProvider;

        [Tooltip("제스처를 감지할 손.")]
        public HammerMotion.HandSide gestureHand = HammerMotion.HandSide.Both;

        [Tooltip("GrabStrength가 이 값 이하이면 '편 손'으로 인정 (0=완전히 폄, 1=주먹). 작을수록 더 확실히 펴야 함.")]
        [Range(0f, 1f)] public float openGrabMax = 0.15f;

        [Tooltip("PinchStrength가 이 값 미만이어야 '편 손'으로 인정 (핀치=크기조절 제스처와 구분).")]
        [Range(0f, 1f)] public float openPinchMax = 0.4f;

        [Tooltip("손을 편 채로 이 시간(초) 유지하면 망치 모드 ON.")]
        public float openHoldDuration = 2.0f;

        [Tooltip("ON이면 손이 멈춰 있어야(천천히) 홀드로 인정 — 흔들리면 카운트 안 함.")]
        public bool requireSteady = true;

        [Tooltip("requireSteady=ON일 때, 손 속도(m/s)가 이 값 이하라야 '유지'로 인정. 작을수록 더 가만히 있어야 함.")]
        public float steadyMaxSpeed = 0.1f;

        [Tooltip("ON이면 손바닥이 위를 향할 때만 인정 (더 의도적인 '받는' 포즈). 너무 안 잡히면 OFF.")]
        public bool requirePalmUp = false;

        [Tooltip("requirePalmUp=ON일 때, PalmNormal.y가 이 값 이상이라야 인정 (1=완전히 위).")]
        [Range(0f, 1f)] public float palmUpMin = 0.3f;

        [Header("Hammer Fly Sound")]
        [Tooltip("망치 모드 ON(망치가 손으로 날아올 때) 재생할 효과음 AudioSource.")]
        public AudioSource hammerFlySound;
        [Tooltip("망치 날아옴 효과음 클립.")]
        public AudioClip hammerFlyClip;
        [Range(0f, 3f)]
        [Tooltip("망치 날아옴 효과음 볼륨(1 초과면 증폭).")]
        public float hammerFlyVolume = 1.5f;
        [Tooltip("이 페이즈들에서는 '망치 날아옴' 효과음을 재생하지 않는다(예: 마루기와).")]
        public ScenarioManager.ScenarioPhase[] hammerFlyMutePhases;

        [Header("Debug")]
        public bool startInHammerMode = false;
        public bool logTransitions = true;

        public bool IsHammerMode { get; private set; }

        // ── Open-hand hold 런타임 상태 ─────────────────────
        private float _holdTime = 0f;
        private bool  _armed    = true;   // 손을 한 번 쥐었다(닫았다) 펴야 다음 홀드가 카운트됨.

        private void Start()
        {
            if (enableOpenHandHold && leapProvider == null)
                leapProvider = FindAnyObjectByType<LeapProvider>();

            // 시작 시 강제로 한 번 상태 반영 (모드 OFF 기본).
            ApplyState(startInHammerMode, force: true);
        }

        // LateUpdate에서 처리: 페이즈 컨트롤러들이 Update에서 SetCanToggle을 호출한 '뒤'에 판정하기 위함.
        private void LateUpdate()
        {
            if (!enableOpenHandHold) return;   // 트리거 비활성 시 canToggle 관리 안 함(기존 동작 보존).

            // canToggle = "이번 프레임에 현재 페이즈가 망치를 허용했는가".
            // 매 프레임 false로 리셋하므로, 망치가 나와야 하는 페이즈만 매 프레임 SetCanToggle(true)로 단언한다.
            // → Intro/비망치 페이즈에선 자동으로 false라 트리거가 절대 발동하지 않음(망치가 일찍 안 나옴).
            bool allowedThisFrame = canToggle;
            canToggle = false;

            // 이미 망치 모드면 트리거 불필요.
            if (IsHammerMode) { _holdTime = 0f; return; }

            // 이번 프레임에 페이즈가 허용하지 않았으면 카운트 안 함.
            if (!allowedThisFrame) { _holdTime = 0f; return; }

            if (leapProvider == null)
            {
                leapProvider = FindAnyObjectByType<LeapProvider>();
                if (leapProvider == null) return;
            }

            Hand open = FindOpenHand();

            // 손을 폈다고 인정 안 되면(쥐었거나 사라짐) 타이머 리셋 + 재무장.
            if (open == null)
            {
                _holdTime = 0f;
                _armed    = true;
                return;
            }

            // 직전 트리거/모드 OFF 이후 아직 손을 한 번 안 쥐었으면 무시.
            if (!_armed) return;

            // '유지' 판정: 손이 너무 빠르게 움직이면 홀드로 안 침 (타이머만 리셋, 재무장은 유지).
            if (requireSteady && open.PalmVelocity.magnitude > steadyMaxSpeed)
            {
                _holdTime = 0f;
                return;
            }

            _holdTime += Time.deltaTime;
            if (_holdTime >= openHoldDuration)
            {
                _holdTime = 0f;
                _armed    = false;   // 소비 — 한 번 쥐었다 펴야 재발동.
                if (logTransitions)
                    Debug.Log("[HammerModeController] 손 펴고 유지 감지 → 망치 모드 ON (토르)");
                ApplyState(true, force: false);
            }
        }

        /// <summary>현재 프레임에서 gestureHand 조건 + '편 손'(낮은 GrabStrength & 낮은 PinchStrength, 선택적으로 손바닥 위)인 손을 반환. 없으면 null.</summary>
        private Hand FindOpenHand()
        {
            Frame frame = leapProvider.CurrentFrame;
            if (frame == null) return null;

            foreach (Hand hand in frame.Hands)
            {
                bool sideOk = gestureHand switch
                {
                    HammerMotion.HandSide.Left  => hand.IsLeft,
                    HammerMotion.HandSide.Right => !hand.IsLeft,
                    HammerMotion.HandSide.Both  => true,
                    _                           => false,
                };
                if (!sideOk) continue;
                if (hand.GrabStrength > openGrabMax) continue;                  // 충분히 펴지지 않음(주먹 쪽)
                if (hand.PinchStrength >= openPinchMax) continue;               // 핀치 중 → 제외
                if (requirePalmUp && hand.PalmNormal.y < palmUpMin) continue;   // 손바닥이 위를 향해야
                return hand;
            }
            return null;
        }

        /// <summary>
        /// 버튼 OnClick에 그대로 연결할 메서드. 인자 없음.
        /// </summary>
        public void ToggleHammerMode()
        {
            // NOTE: 컨트롤러가 비활성(망치 페이즈 아님)이어도 손 버튼 UnityEvent는 이 메서드를 호출함.
            // 의도적으로 막지 않음 → 어느 페이즈서나 버튼을 누르면 망치가 토글됨(테스트/운영 편의).
            // 페이즈 제한이 필요하면 손 버튼(Attachment Hand Menu) 자체를 ScenarioManager로
            // 켜고 끄는 방식으로 분리할 것. (FlashDisabledColor의 Invoke만 아래서 국소 가드)
            if (logTransitions) Debug.Log("[HammerModeController] ToggleHammerMode() 호출됨");

            // 가드 활성 + 조건 미달 + 현재 OFF 상태 → 켤 수 없음. (이미 ON이면 끄는 건 허용)
            if (useToggleGuard && !canToggle && !IsHammerMode)
            {
                if (logTransitions) Debug.Log("[HammerModeController] 토글 거부됨 (canToggle=false)");
                FlashDisabledColor();
                return;
            }
            ApplyState(!IsHammerMode, force: false);
        }

        public void SetHammerMode(bool on)
        {
            ApplyState(on, force: false);
        }

        /// <summary>외부(FloorScaleController, PillarPhaseController 등)에서 매 프레임 호출.</summary>
        public void SetCanToggle(bool allowed)
        {
            canToggle = allowed;
        }

        private void FlashDisabledColor()
        {
            if (toggleButtonImage == null) return;
            toggleButtonImage.color = disabledColor;
            if (!isActiveAndEnabled) return;   // Invoke는 활성 GameObject에서만 가능 — 비활성 시 예외 방지.
            CancelInvoke(nameof(RestoreColor));
            Invoke(nameof(RestoreColor), 0.3f);
        }

        private void RestoreColor()
        {
            if (toggleButtonImage != null)
                toggleButtonImage.color = IsHammerMode ? activeColor : idleColor;
        }

        private void ApplyState(bool on, bool force)
        {
            if (!force && IsHammerMode == on) return;

            IsHammerMode = on;

            // 손-펴기 홀드 상태 리셋: 모드가 바뀌면 타이머 초기화.
            // OFF 전환 시엔 재무장 해제 → 계속 편 손으로 즉시 재발동하지 않도록 한 번 쥐었다 펴게 강제.
            _holdTime = 0f;
            if (!on) _armed = false;

            // ON일 때 활성, OFF일 때 비활성.
            for (int i = 0; i < activateOnEnter.Count; i++)
            {
                var go = activateOnEnter[i];
                if (go != null && go.activeSelf != on) go.SetActive(on);
            }

            for (int i = 0; i < enableOnEnter.Count; i++)
            {
                var b = enableOnEnter[i];
                if (b != null && b.enabled != on) b.enabled = on;
            }

            // ON일 때 비활성, OFF일 때 다시 활성으로 복원.
            for (int i = 0; i < deactivateOnEnter.Count; i++)
            {
                var go = deactivateOnEnter[i];
                if (go != null && go.activeSelf == on) go.SetActive(!on);
            }

            for (int i = 0; i < disableOnEnter.Count; i++)
            {
                var b = disableOnEnter[i];
                if (b != null && b.enabled == on) b.enabled = !on;
            }

            // 버튼 색 반영.
            if (toggleButtonImage != null)
                toggleButtonImage.color = on ? activeColor : idleColor;

            // 망치 모드 ON — 망치가 손으로 날아옴. 효과음. (지정 제외 페이즈에선 음소거)
            if (on && hammerFlyClip != null && hammerFlySound != null && !IsHammerFlyMuted())
                hammerFlySound.PlayOneShot(hammerFlyClip, hammerFlyVolume);

            // 이벤트 발행.
            if (on) onEnterHammerMode?.Invoke();
            else onExitHammerMode?.Invoke();

            if (logTransitions)
                Debug.Log($"[HammerModeController] Hammer mode {(on ? "ON" : "OFF")}");
        }

        /// <summary>현재 페이즈가 hammerFlyMutePhases에 포함되면 망치 날아옴 효과음을 음소거.</summary>
        private bool IsHammerFlyMuted()
        {
            if (hammerFlyMutePhases == null || hammerFlyMutePhases.Length == 0) return false;
            if (ScenarioManager.Instance == null) return false;
            var cur = ScenarioManager.Instance.CurrentPhase;
            for (int i = 0; i < hammerFlyMutePhases.Length; i++)
                if (hammerFlyMutePhases[i] == cur) return true;
            return false;
        }

        private void OnDisable()
        {
            // 컴포넌트 비활성/씬 전환 시 다른 인터랙션 잠금 풀어두기.
            if (IsHammerMode)
            {
                ApplyState(false, force: true);
            }
        }
    }
}
