using System;
using UnityEngine;

namespace Hanok.Managers
{
    /// <summary>
    /// 한옥 건축 시뮬레이션의 전체 진행 상태를 관리하는 싱글톤 매니저.
    /// <para>
    /// 상태 변화는 <see cref="OnStateChanged"/> 이벤트로 브로드캐스트되며,
    /// <see cref="CameraManager"/>, <see cref="BuildManager"/>, UI 시스템이
    /// 이 이벤트를 구독하여 각자의 반응을 처리한다.
    /// </para>
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        // ──────────────────────────────────────────────
        // Singleton
        // ──────────────────────────────────────────────

        /// <summary>씬 전역에서 접근 가능한 싱글톤 인스턴스.</summary>
        public static GameManager Instance { get; private set; }

        // ──────────────────────────────────────────────
        // State Definition
        // ──────────────────────────────────────────────

        /// <summary>
        /// 시뮬레이션 진행 단계를 나타내는 열거형.
        /// <list type="bullet">
        ///   <item><term>Intro</term><description>초기 로딩·인트로 연출 단계. 조작 불가.</description></item>
        ///   <item><term>Building</term><description>Leap Motion 망치질로 한옥 부재를 순차 조립하는 단계.</description></item>
        ///   <item><term>Detailing</term><description>기와·단청 등 세부 요소를 추가하는 단계.</description></item>
        ///   <item><term>InteriorView</term><description>완성된 한옥 내부를 자유롭게 둘러보는 단계.</description></item>
        /// </list>
        /// </summary>
        public enum HanokState
        {
            Intro,
            Building,
            Detailing,
            InteriorView
        }

        // ──────────────────────────────────────────────
        // Events
        // ──────────────────────────────────────────────

        /// <summary>
        /// 상태가 변경될 때 발생하는 이벤트.
        /// 인자로 새 <see cref="HanokState"/>를 전달한다.
        /// <example>
        /// <code>
        /// // 구독 예시
        /// GameManager.OnStateChanged += HandleStateChange;
        ///
        /// void HandleStateChange(GameManager.HanokState newState) { ... }
        /// </code>
        /// </example>
        /// </summary>
        public static event Action<HanokState> OnStateChanged;

        // ──────────────────────────────────────────────
        // Properties
        // ──────────────────────────────────────────────

        /// <summary>현재 활성 상태. 읽기 전용이며 변경은 <see cref="ChangeState"/>를 통해서만 가능.</summary>
        public HanokState CurrentState { get; private set; } = HanokState.Intro;

        // ──────────────────────────────────────────────
        // Inspector Fields
        // ──────────────────────────────────────────────

        [Header("시작 설정")]
        [Tooltip("씬 로드 후 자동으로 전환할 초기 상태. Intro 이후 첫 진입 상태를 지정.")]
        [SerializeField] private HanokState initialState = HanokState.Building;

        [Tooltip("씬 시작 시 자동으로 initialState로 전환할지 여부.")]
        [SerializeField] private bool autoStartOnAwake = false;

        // ──────────────────────────────────────────────
        // Unity Lifecycle
        // ──────────────────────────────────────────────

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void Start()
        {
            if (autoStartOnAwake)
                ChangeState(initialState);
        }

        // ──────────────────────────────────────────────
        // Public API
        // ──────────────────────────────────────────────

        /// <summary>
        /// 시뮬레이션 상태를 변경하고 <see cref="OnStateChanged"/> 이벤트를 발생시킨다.
        /// 동일 상태로의 전환은 무시된다.
        /// </summary>
        /// <param name="newState">전환할 목표 상태.</param>
        public void ChangeState(HanokState newState)
        {
            if (CurrentState == newState) return;

            HanokState previous = CurrentState;
            CurrentState = newState;

            Debug.Log($"[GameManager] 상태 전환: {previous} → {newState}");
            OnStateChanged?.Invoke(newState);
        }

        /// <summary>편의 메서드: Building 단계로 시작한다.</summary>
        public void StartBuilding() => ChangeState(HanokState.Building);

        /// <summary>편의 메서드: Detailing 단계로 진입한다.</summary>
        public void EnterDetailing() => ChangeState(HanokState.Detailing);

        /// <summary>편의 메서드: 완성된 한옥 내부 뷰 단계로 진입한다.</summary>
        public void EnterInteriorView() => ChangeState(HanokState.InteriorView);

        private void OnDestroy()
        {
            OnStateChanged = null;
        }
    }
}
