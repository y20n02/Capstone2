using System.Collections;
using UnityEngine;
using Hanok.Managers;

namespace Hanok.Interaction
{
    /// <summary>
    /// 한옥 조립 부재(기둥, 보, 기와 등) 프리팹에 부착되는 컴포넌트.
    ///
    /// <para>
    /// <b>동작 흐름:</b><br/>
    /// 1. <see cref="BuildManager"/>가 <c>SetActive(true)</c>를 호출<br/>
    /// 2. <c>OnEnable()</c> → <see cref="PlayPlacementAnimation"/> 코루틴 시작<br/>
    /// 3. 이동/스케일 애니메이션과 동시에 <see cref="MaterialPropertyBlock"/>으로
    ///    디졸브(또는 알파 페이드) 효과를 렌더링<br/>
    /// 4. 애니메이션 완료 → <see cref="placedMaterial"/>로 머티리얼 교체
    ///    → <see cref="EffectManager.PlayHammerEffect"/> 호출
    /// </para>
    ///
    /// <para>
    /// <b>MaterialPropertyBlock 최적화:</b><br/>
    /// <c>renderer.material</c>로 값을 바꾸면 머티리얼 인스턴스가 복제되어 드로우콜이 증가한다.
    /// <see cref="MaterialPropertyBlock"/>은 원본 머티리얼을 공유하면서 GPU 인스턴싱을 유지하므로
    /// 다수의 부재를 동시에 렌더링할 때 성능이 훨씬 우수하다.
    /// </para>
    /// </summary>
    public class BuildModule : MonoBehaviour
    {
        // ──────────────────────────────────────────────
        // Enums
        // ──────────────────────────────────────────────

        public enum AnimationType
        {
            /// <summary>위에서 아래로 낙하. 기둥·보 등 구조 부재에 적합.</summary>
            DropFromAbove,
            /// <summary>작은 크기에서 원래 크기로 확대. 기와·장식 요소에 적합.</summary>
            ScaleUp,
            /// <summary>낙하 + 스케일업 동시 적용.</summary>
            DropAndScale,
        }

        /// <summary>
        /// MaterialPropertyBlock으로 제어할 표면 등장 효과.
        /// 선택한 모드에 맞는 셰이더 프로퍼티가 머티리얼에 반드시 존재해야 한다.
        /// </summary>
        public enum AppearEffect
        {
            /// <summary>추가 표면 효과 없음.</summary>
            None,
            /// <summary>투명 → 불투명. 셰이더에 <c>_Alpha</c> Float 프로퍼티 필요.</summary>
            AlphaFade,
            /// <summary>노이즈 기반 디졸브. 셰이더에 <c>_DissolveAmount</c> Float 프로퍼티 필요.</summary>
            Dissolve,
        }

        // ──────────────────────────────────────────────
        // Shader Property ID 캐시 (문자열 해시 조회 비용 제거)
        // ──────────────────────────────────────────────

        private static readonly int PropAlpha          = Shader.PropertyToID("_Alpha");
        private static readonly int PropDissolveAmount = Shader.PropertyToID("_DissolveAmount");

        // ──────────────────────────────────────────────
        // Inspector — 등장 애니메이션
        // ──────────────────────────────────────────────

        [Header("등장 애니메이션")]
        [SerializeField] private AnimationType animationType = AnimationType.DropFromAbove;

        [Range(0.1f, 3f)]
        [SerializeField] private float duration = 0.6f;

        [Tooltip("최종 배치 위치. (0,0,0)이면 Awake 시점의 transform.position 사용.")]
        [SerializeField] private Vector3 targetPosition;

        [Tooltip("시작 위치 오프셋. (0, 2, 0) → 2m 위에서 낙하.")]
        [SerializeField] private Vector3 startOffset = new Vector3(0f, 2f, 0f);

        [Range(0f, 0.9f)]
        [SerializeField] private float startScaleMultiplier = 0f;

        [SerializeField] private AnimationCurve placementCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        // ──────────────────────────────────────────────
        // Inspector — 디졸브 / 페이드 (MaterialPropertyBlock)
        // ──────────────────────────────────────────────

        [Header("디졸브 / 페이드 효과 (MaterialPropertyBlock)")]
        [Tooltip("None: 효과 없음 / AlphaFade: 투명→불투명 / Dissolve: 노이즈 디졸브")]
        [SerializeField] private AppearEffect appearEffect = AppearEffect.AlphaFade;

        [Tooltip("표면 효과 전용 이징 곡선. 비어있으면 placementCurve 공유.")]
        [SerializeField] private AnimationCurve effectCurve;

        [Tooltip("MPB를 적용할 Renderer. 비워두면 자동 탐색.")]
        [SerializeField] private Renderer targetRenderer;

        // ──────────────────────────────────────────────
        // Inspector — 완성 머티리얼
        // ──────────────────────────────────────────────

        [Header("완성 머티리얼")]
        [Tooltip("애니메이션 완료 후 첫 번째 슬롯에 교체할 머티리얼. null이면 교체 안 함.")]
        [SerializeField] private Material placedMaterial;

        // ──────────────────────────────────────────────
        // Inspector — 완료 피드백
        // ──────────────────────────────────────────────

        [Header("완료 피드백")]
        [Tooltip("true이면 배치 완료 시 EffectManager.PlayHammerEffect()를 호출한다.")]
        [SerializeField] private bool triggerEffectOnPlace = true;

        [SerializeField] private ParticleSystem placedParticle;

        // ──────────────────────────────────────────────
        // Runtime State
        // ──────────────────────────────────────────────

        public bool IsPlaced { get; private set; } = false;

        private Vector3             _originalScale;
        private MaterialPropertyBlock _mpb;
        private Coroutine           _animationCoroutine;

        // ──────────────────────────────────────────────
        // Unity Lifecycle
        // ──────────────────────────────────────────────

        private void Awake()
        {
            if (targetRenderer == null)
                targetRenderer = GetComponentInChildren<Renderer>();

            _originalScale = transform.localScale;

            if (targetPosition == Vector3.zero)
                targetPosition = transform.position;

            _mpb = new MaterialPropertyBlock();

            if (effectCurve == null || effectCurve.length == 0)
                effectCurve = placementCurve;
        }

        private void OnEnable()
        {
            IsPlaced = false;
            SetAppearEffectValue(0f);

            if (_animationCoroutine != null)
                StopCoroutine(_animationCoroutine);

            _animationCoroutine = StartCoroutine(PlayPlacementAnimation());
        }

        private void OnDisable()
        {
            if (_animationCoroutine != null)
            {
                StopCoroutine(_animationCoroutine);
                _animationCoroutine = null;
            }
        }

        // ──────────────────────────────────────────────
        // Animation Coroutine
        // ──────────────────────────────────────────────

        /// <summary>
        /// 이동/스케일 애니메이션과 MPB 표면 효과를 동시에 구동하는 코루틴.
        /// </summary>
        private IEnumerator PlayPlacementAnimation()
        {
            Vector3 startPos   = targetPosition + startOffset;
            Vector3 startScale = _originalScale * startScaleMultiplier;
            float   elapsed    = 0f;

            transform.position   = startPos;
            transform.localScale = animationType == AnimationType.DropFromAbove
                                   ? _originalScale : startScale;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t       = Mathf.Clamp01(elapsed / duration);
                float moveT   = placementCurve.Evaluate(t);
                float effectT = effectCurve.Evaluate(t);

                switch (animationType)
                {
                    case AnimationType.DropFromAbove:
                        transform.position = Vector3.LerpUnclamped(startPos, targetPosition, moveT);
                        break;
                    case AnimationType.ScaleUp:
                        transform.position   = targetPosition;
                        transform.localScale = Vector3.LerpUnclamped(startScale, _originalScale, moveT);
                        break;
                    case AnimationType.DropAndScale:
                        transform.position   = Vector3.LerpUnclamped(startPos, targetPosition, moveT);
                        transform.localScale = Vector3.LerpUnclamped(startScale, _originalScale, moveT);
                        break;
                }

                SetAppearEffectValue(effectT);
                yield return null;
            }

            transform.position   = targetPosition;
            transform.localScale = _originalScale;
            SetAppearEffectValue(1f);

            OnPlacementComplete();
        }

        // ──────────────────────────────────────────────
        // MaterialPropertyBlock
        // ──────────────────────────────────────────────

        /// <summary>
        /// AppearEffect 모드에 맞는 셰이더 프로퍼티를 MPB로 설정한다.
        /// </summary>
        /// <param name="progress">0 = 완전 비표시, 1 = 완전 표시.</param>
        private void SetAppearEffectValue(float progress)
        {
            if (appearEffect == AppearEffect.None || targetRenderer == null) return;

            targetRenderer.GetPropertyBlock(_mpb);

            switch (appearEffect)
            {
                case AppearEffect.AlphaFade:
                    _mpb.SetFloat(PropAlpha, progress);
                    break;
                case AppearEffect.Dissolve:
                    _mpb.SetFloat(PropDissolveAmount, 1f - progress);
                    break;
            }

            targetRenderer.SetPropertyBlock(_mpb);
        }

        // ──────────────────────────────────────────────
        // Completion
        // ──────────────────────────────────────────────

        private void OnPlacementComplete()
        {
            IsPlaced = true;
            ApplyPlacedMaterial();

            if (triggerEffectOnPlace && EffectManager.Instance != null)
                EffectManager.Instance.PlayHammerEffect(transform.position, GetDustScale());

            placedParticle?.Play();

            Debug.Log($"[BuildModule] '{gameObject.name}' 배치 완료.");
        }

        // 부재 실제 크기에 비례한 먼지 배율 (작은 부재는 작게, 큰 부재는 크게). 기준 0.5m, 0.6~2.0 클램프. 값은 플레이로 튜닝.
        private float GetDustScale()
        {
            Renderer r = targetRenderer != null ? targetRenderer : GetComponentInChildren<Renderer>();
            if (r == null) return 1f;
            return Mathf.Clamp(r.bounds.size.magnitude / 0.5f, 0.6f, 2.0f);
        }

        private void ApplyPlacedMaterial()
        {
            if (targetRenderer == null) return;

            if (placedMaterial != null)
            {
                Material[] mats = targetRenderer.materials;
                mats[0] = placedMaterial;
                targetRenderer.materials = mats;
            }

            // MPB 제거 → 완성 머티리얼이 온전히 적용되도록
            targetRenderer.SetPropertyBlock(null);
        }

        // ──────────────────────────────────────────────
        // Public Utility
        // ──────────────────────────────────────────────

        /// <summary>배치 목표 위치를 런타임에 재설정한다. SetActive 전에 호출할 것.</summary>
        public void SetTargetPosition(Vector3 worldPosition) => targetPosition = worldPosition;

        // ──────────────────────────────────────────────
        // Editor
        // ──────────────────────────────────────────────

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(targetPosition, 0.1f);
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(targetPosition + startOffset, 0.1f);
            Gizmos.color = Color.white;
            Gizmos.DrawLine(targetPosition + startOffset, targetPosition);
        }

        [ContextMenu("Debug / 배치 애니메이션 미리보기 (Play Mode 전용)")]
        private void Debug_PlayAnimation()
        {
            if (!Application.isPlaying) return;
            gameObject.SetActive(false);
            gameObject.SetActive(true);
        }
#endif
    }
}
