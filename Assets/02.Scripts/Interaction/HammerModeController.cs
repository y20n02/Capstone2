using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Hanok.Interaction
{
    /// <summary>
    /// 망치 모드 토글 컨트롤러.
    /// 버튼 OnClick → ToggleHammerMode() 호출 → 망치 비주얼/감지기 활성, 다른 인터랙션 비활성.
    /// 한 번 더 누르면 원상복구. 다른 컴포넌트들을 직접 참조하지 않고 인스펙터 리스트로만 다루기 때문에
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

        [Header("Debug")]
        public bool startInHammerMode = false;
        public bool logTransitions = true;

        public bool IsHammerMode { get; private set; }

        private void Start()
        {
            // 시작 시 강제로 한 번 상태 반영 (모드 OFF 기본).
            ApplyState(startInHammerMode, force: true);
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

            // 이벤트 발행.
            if (on) onEnterHammerMode?.Invoke();
            else onExitHammerMode?.Invoke();

            if (logTransitions)
                Debug.Log($"[HammerModeController] Hammer mode {(on ? "ON" : "OFF")}");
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
