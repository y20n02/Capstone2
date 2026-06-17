using UnityEngine;
using UnityEngine.Events;
using Leap;

namespace Hanok.Interaction
{
    /// <summary>
    /// 자재선택 Phase에서 사용하는 3D 옵션 오브젝트.
    /// 구체(목재) 또는 실제 메시(수막새, 창호지)에 동일하게 적용 가능.
    ///
    /// <para><b>입력</b>:</para>
    /// <list type="bullet">
    ///   <item>Leap pinch 위치가 이 오브젝트의 collider 근처 + PinchStrength &gt; 임계값 → 선택</item>
    ///   <item>OnMouseDown — 마우스 클릭 (테스트용)</item>
    /// </list>
    ///
    /// <para><b>시각 피드백</b>:</para>
    /// <list type="bullet">
    ///   <item>Hover: 부드럽게 확대</item>
    ///   <item>Selected: 더 크게 + emission 글로우</item>
    /// </list>
    ///
    /// <para><b>설정</b>: <see cref="material3D"/>에 머티리얼만 있으면 자동으로 자기 Renderer에 적용.
    /// 메시 자체가 다른 경우(수막새 등)는 prefab 자식 메시들에 적용.</para>
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class MaterialOptionSphere : MonoBehaviour
    {
        [Header("Option Data")]
        [Tooltip("이 옵션의 이름 (예: 느티나무, 보상화문)")]
        public string optionName;
        [Tooltip("선택 시 가운데 모델에 swap할 머티리얼. 비우면 머티리얼 변경 없음 (메시 자체로 보여줌).")]
        public Material material3D;
        [Tooltip("이 오브젝트 자체에도 material3D를 적용할지. 구체에 머티리얼 보여주는 용도.")]
        public bool applyMaterialToSelf = true;

        [Header("Visual Feedback")]
        [Tooltip("Hover 시 크기 배율")]
        public float hoverScale = 1.15f;
        [Tooltip("Selected 시 크기 배율")]
        public float selectedScale = 1.25f;
        [Tooltip("크기 보간 속도")]
        public float scaleLerpSpeed = 10f;
        [Tooltip("Selected 상태의 emission 색")]
        public Color selectedEmission = new Color(1f, 0.85f, 0.35f, 1f);
        [Tooltip("Selected 상태의 emission 강도")]
        public float selectedEmissionIntensity = 1.5f;

        [Header("Pinch Detection (Leap)")]
        [SerializeField] private LeapProvider leapProvider;
        [Range(0f, 1f), Tooltip("PinchStrength가 이 값 이상이면 pinch 인정")]
        public float pinchStrengthThreshold = 0.8f;
        [Tooltip("pinch 위치가 오브젝트 중심에서 이 거리 이내일 때 선택 가능 (m)")]
        public float pinchSelectRadius = 0.12f;
        [Tooltip("hover 인정 거리 (pinch radius보다 크게)")]
        public float hoverRadius = 0.2f;

        [Header("Cooldown")]
        public float selectCooldown = 0.6f;

        [Header("Events")]
        public UnityEvent onSelected;
        public UnityEvent onHoverEnter;
        public UnityEvent onHoverExit;

        // Runtime
        private Renderer[] _renderers;
        private Material[] _instanceMats;
        private Vector3 _baseScale;
        private bool _isHovered;
        private bool _isSelected;
        private float _cooldownTimer;
        private bool _wasPinching;
        private HandSmoother _handSmoother;

        // ─────────────────────────────────────────────────
        // Lifecycle
        // ─────────────────────────────────────────────────

        private void Awake()
        {
            _baseScale = transform.localScale;

            // 자식 포함 모든 Renderer 수집 (수막새 같은 복합 메시 대응)
            _renderers = GetComponentsInChildren<Renderer>(true);

            // 머티리얼 인스턴스화 + 적용
            if (applyMaterialToSelf && material3D != null && _renderers.Length > 0)
            {
                _instanceMats = new Material[_renderers.Length];
                for (int i = 0; i < _renderers.Length; i++)
                {
                    _instanceMats[i] = new Material(material3D);
                    _renderers[i].material = _instanceMats[i];
                }
            }
            else if (_renderers.Length > 0)
            {
                // 인스턴스로 자동 복제 (원본 보존)
                _instanceMats = new Material[_renderers.Length];
                for (int i = 0; i < _renderers.Length; i++)
                    _instanceMats[i] = _renderers[i].material;
            }

            if (leapProvider == null) leapProvider = FindAnyObjectByType<LeapProvider>();
            _handSmoother = HandSmoother.GetOrCreate();
        }

        private void Update()
        {
            if (GuideInputGate.IsLocked)
            {
                _wasPinching = false;
                SetHover(false);
                return;
            }

            if (_cooldownTimer > 0f) _cooldownTimer -= Time.deltaTime;

            DetectLeap();

            // 부드러운 스케일 보간
            float scale = _isSelected ? selectedScale : (_isHovered ? hoverScale : 1f);
            Vector3 target = _baseScale * scale;
            transform.localScale = Vector3.Lerp(transform.localScale, target, Time.deltaTime * scaleLerpSpeed);
        }

        // ─────────────────────────────────────────────────
        // Leap detection
        // ─────────────────────────────────────────────────

        private void DetectLeap()
        {
            if (leapProvider == null) return;
            Frame frame = leapProvider.CurrentFrame;
            if (frame == null) return;

            bool anyHover = false;
            bool wantSelect = false;

            foreach (var hand in frame.Hands)
            {
                if (hand == null) continue;

                SmoothedHand smoothed = _handSmoother != null ? _handSmoother.SmoothCached(hand) : RawPassthrough(hand);
                if (!smoothed.IsValid) continue;

                Vector3 pinchPos = (smoothed.ThumbTipPosition + smoothed.IndexTipPosition) * 0.5f;
                float dist = Vector3.Distance(pinchPos, transform.position);

                if (dist <= hoverRadius) anyHover = true;

                bool pinching = smoothed.PinchStrength >= pinchStrengthThreshold;
                if (pinching && dist <= pinchSelectRadius && !_wasPinching && _cooldownTimer <= 0f)
                {
                    wantSelect = true;
                    _wasPinching = true;
                }
                if (!pinching) _wasPinching = false;
            }

            SetHover(anyHover);
            if (wantSelect) Select();
        }

        private static SmoothedHand RawPassthrough(Hand hand)
        {
            SmoothedHand result = default;
            if (hand == null) return result;
            result.IsValid = true;
            result.IsLeft = hand.IsLeft;
            result.Confidence = hand.Confidence;
            result.PalmPosition = hand.PalmPosition;
            result.PalmNormal = hand.PalmNormal;
            result.PalmVelocity = hand.PalmVelocity;
            result.PinchStrength = hand.PinchStrength;
            result.GrabStrength = hand.GrabStrength;
            result.ThumbTipPosition = hand.Thumb.TipPosition;
            result.IndexTipPosition = hand.Index.TipPosition;
            return result;
        }

        // ─────────────────────────────────────────────────
        // Mouse fallback (테스트용)
        // ─────────────────────────────────────────────────

        private void OnMouseEnter() => SetHover(true);
        private void OnMouseExit()  => SetHover(false);

        private void OnMouseDown()
        {
            if (_cooldownTimer > 0f) return;
            Select();
        }

        // ─────────────────────────────────────────────────
        // State
        // ─────────────────────────────────────────────────

        private void SetHover(bool hovered)
        {
            if (_isHovered == hovered) return;
            _isHovered = hovered;
            if (hovered) onHoverEnter?.Invoke();
            else         onHoverExit?.Invoke();
        }

        public void Select()
        {
            _cooldownTimer = selectCooldown;
            onSelected?.Invoke();
        }

        /// <summary>외부에서 "이 옵션이 선택됨" 토글 (Selected 시각 강조).</summary>
        public void SetSelected(bool selected)
        {
            if (_isSelected == selected) return;
            _isSelected = selected;
            ApplyEmission();
        }

        private void ApplyEmission()
        {
            if (_instanceMats == null) return;

            Color emission = _isSelected
                ? selectedEmission * selectedEmissionIntensity
                : Color.black;

            foreach (var m in _instanceMats)
            {
                if (m == null) continue;
                if (_isSelected) m.EnableKeyword("_EMISSION");
                else             m.DisableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission);
            }
        }
    }
}
