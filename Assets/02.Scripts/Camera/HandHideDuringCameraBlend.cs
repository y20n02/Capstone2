using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace Hanok.Camera
{
    /// <summary>
    /// 카메라 전환(Cinemachine 블렌드) 동안 지정한 손/메뉴 루트를 숨긴다.
    /// 전환 중 손이 화면에서 날뛰어 지저분해 보이는 것 방지. 블렌드가 끝나면 자동 복구.
    ///
    /// 동작: 매 LateUpdate에서 CinemachineBrain.IsBlending 확인 →
    ///   블렌드 시작 시 hideRoots를 SetActive(false), 블렌드 종료 시 끈 것만 다시 SetActive(true).
    /// hideRoots에 손 루트(GhostHands)를 넣으면 하위 손 전체가 한 번에 사라진다(부모가 꺼지면
    /// 자식의 HandEnableDisable이 되살리지 못하므로 전환 내내 안정적으로 숨김).
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public class HandHideDuringCameraBlend : MonoBehaviour
    {
        [Tooltip("CinemachineBrain. 비우면 Camera.main / 씬에서 자동 탐색.")]
        public CinemachineBrain brain;

        [Tooltip("전환 중 숨길 루트들 (예: GhostHands, Attachment Hand Menu).")]
        public GameObject[] hideRoots;

        [Tooltip("이 시간(초) 미만의 아주 짧은 블렌드는 숨기지 않음. 0이면 모든 블렌드에 적용.")]
        public float minBlendDurationToHide = 0f;

        [Tooltip("로그 출력.")]
        public bool logTransitions = false;

        [Tooltip("손동작 가이드(모션 데모 영상)가 표시되는 동안 손을 숨긴다. GuideInputGate 잠금에 연동 — 가이드가 끝나면 손/입력이 함께 복구된다.")]
        public bool hideHandsDuringGuide = true;

        private readonly List<GameObject> _hidden = new List<GameObject>();
        private bool _isHidden;

        /// <summary>
        /// 현재 손이 숨겨진 상태인지 (인트로 타이틀 표시 / 카메라 전환 / 강제 숨김 / 손동작 가이드 표시 중 하나라도 활성).
        /// 런타임 생성 마커처럼 hideRoots로 못 끄는 부가 손 시각화(LeapHandMarker)가 이 값을 참조해 함께 숨는다.
        /// </summary>
        public bool HandsCurrentlyHidden => _isHidden;

        // 외부(자동 연출 페이즈 등)에서 카메라 블렌드와 무관하게 손을 계속 숨기고 싶을 때.
        private bool _forceHide;

        // 페이즈 인트로 타이틀 UI가 떠 있는 동안만 숨김. forceHide·카메라 블렌드와 독립적으로 OR 합성된다.
        private bool _introHide;

        private void Awake()
        {
            if (brain == null)
            {
                var cam = UnityEngine.Camera.main;
                if (cam != null) brain = cam.GetComponent<CinemachineBrain>();
                if (brain == null) brain = FindAnyObjectByType<CinemachineBrain>();
            }
        }

        private void LateUpdate()
        {
            // brain이 없어도(이 씬처럼 Cinemachine 미사용) ForceHide/IntroHide는 계속 강제해야 한다.
            bool blending = brain != null && brain.IsBlending;

            // 아주 짧은 컷(블렌드 시간 < 임계값)은 무시.
            if (blending && minBlendDurationToHide > 0f)
            {
                var active = brain.ActiveBlend;
                if (active != null && active.Duration < minBlendDurationToHide)
                    blending = false;
            }

            // 손동작 가이드(모션 데모 영상)가 떠 있는 동안엔 GuideInputGate가 잠겨 입력이 막힌다.
            // 그 동안 손도 함께 숨겨 체험자가 가이드에만 집중하게 하고, 가이드가 끝나면(잠금 해제) 손/입력이 같이 복구된다.
            bool guideHide = hideHandsDuringGuide && GuideInputGate.IsLocked;

            // 카메라 블렌드 중이거나, 외부 강제 숨김(자동 연출 구간), 인트로 타이틀 표시 중, 또는 가이드 표시 중일 때 숨김.
            bool shouldHide = blending || _forceHide || _introHide || guideHide;

            if (shouldHide)
            {
                // 한 번만 끄는 게 아니라 숨김 구간 동안 매 프레임 강제 —
                // HandVisibilityFixer 등 다른 스크립트가 손을 다시 켜도 계속 꺼지도록.
                EnforceHidden();
            }
            else if (_isHidden)
            {
                EndHide();
            }
        }

        // ─────────────────────────────────────────────
        // 외부 제어 (자동 연출 페이즈 onEnter/onExit에서 호출)
        // ─────────────────────────────────────────────

        /// <summary>손 인터랙션이 없는 자동 연출 구간 동안 손을 계속 숨긴다.</summary>
        public void SetForceHide(bool hide)
        {
            _forceHide = hide;
            if (logTransitions) Debug.Log($"[HandHide] ForceHide={hide}");
            // 즉시 반영 (다음 LateUpdate 기다리지 않고)
            if (hide)
            {
                EnforceHidden();
            }
            // 인트로 숨김이 아직 살아있으면 복구하지 않음 (다른 숨김 소스 존중).
            else if (_isHidden && !_introHide && (brain == null || !brain.IsBlending))
            {
                EndHide();
            }
        }

        /// <summary>UnityEvent용 — 손 숨김 ON (자동 연출 페이즈 onEnter에 연결).</summary>
        public void HideHands() => SetForceHide(true);

        /// <summary>UnityEvent용 — 손 숨김 OFF (자동 연출 페이즈 onExit에 연결).</summary>
        public void ShowHands() => SetForceHide(false);

        /// <summary>
        /// 페이즈 인트로 타이틀 UI가 떠 있는 동안 손을 숨긴다(PhaseIntroController가 호출).
        /// 연출용 ForceHide·카메라 블렌드와 독립적으로 합성되므로, 자동 연출 페이즈(예: 나비장)에서
        /// 인트로가 끝나도 ForceHide가 살아있으면 손은 계속 숨겨진 채로 유지된다.
        /// </summary>
        public void SetIntroHide(bool hide)
        {
            _introHide = hide;
            if (logTransitions) Debug.Log($"[HandHide] IntroHide={hide}");
            // 즉시 반영 (다음 LateUpdate 기다리지 않고)
            if (hide)
            {
                EnforceHidden();
            }
            // ForceHide/카메라 블렌드가 아직 손을 숨기려 하면 복구하지 않음.
            else if (_isHidden && !_forceHide && (brain == null || !brain.IsBlending))
            {
                EndHide();
            }
        }

        // 숨김 대상을 매 프레임 강제로 끈다(이미 꺼졌으면 그대로 둠). 누가 다시 켜도 다음 LateUpdate에서 재차 끈다.
        private void EnforceHidden()
        {
            bool firstTime = !_isHidden;
            _isHidden = true;

            if (hideRoots != null)
            {
                foreach (var go in hideRoots)
                {
                    if (go == null || !go.activeSelf) continue;
                    go.SetActive(false);
                    if (!_hidden.Contains(go)) _hidden.Add(go);
                }
            }

            if (firstTime && logTransitions) Debug.Log($"[HandHide] 손 숨김 시작 ({_hidden.Count}개)");
        }

        private void EndHide()
        {
            _isHidden = false;
            for (int i = 0; i < _hidden.Count; i++)
                if (_hidden[i] != null) _hidden[i].SetActive(true);

            if (logTransitions) Debug.Log($"[HandHide] 전환 완료 — 손 복구 ({_hidden.Count}개)");
            _hidden.Clear();
        }

        private void OnDisable()
        {
            // 컴포넌트/씬 종료 시 숨긴 것 복구 — 영구히 꺼진 채 남지 않게.
            _forceHide = false;
            _introHide = false;
            if (_isHidden) EndHide();
        }
    }
}
