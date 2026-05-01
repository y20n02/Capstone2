using UnityEngine;
using Leap;

namespace Hanok.Interaction
{
    /// <summary>
    /// 보간/필터링된 손 데이터 스냅샷.
    /// 컨트롤러는 raw <see cref="Hand"/> 대신 이 구조체를 읽으면 떨림이 제거된 값을 얻는다.
    /// </summary>
    public struct SmoothedHand
    {
        /// <summary>이 프레임의 손 데이터가 신뢰 임계값을 넘었는가. 기존 (hand != null) 체크 자리에 사용.</summary>
        public bool    IsValid;
        public bool    IsLeft;
        public float   Confidence;

        public Vector3 PalmPosition;
        public Vector3 PalmNormal;
        /// <summary>필터링된 위치의 차분으로 계산된 속도 (raw <c>hand.PalmVelocity</c>보다 깨끗함).</summary>
        public Vector3 PalmVelocity;

        public float   PinchStrength;
        public float   GrabStrength;

        public Vector3 ThumbTipPosition;
        public Vector3 IndexTipPosition;
    }

    /// <summary>
    /// Leap Motion 손 데이터에 One Euro Filter를 적용하는 매니저.
    ///
    /// <para><b>사용:</b> 씬에 빈 오브젝트 + 이 컴포넌트 부착. 컨트롤러에서
    /// <c>HandSmoother.Instance.Smooth(rawHand)</c> 호출 → <see cref="SmoothedHand"/> 반환.</para>
    ///
    /// <para><b>특징:</b></para>
    /// <list type="bullet">
    ///   <item>왼손/오른손 각각 독립적인 필터 뱅크 유지</item>
    ///   <item>Position, PalmNormal, ThumbTip, IndexTip 각각 Vector3 필터</item>
    ///   <item>PinchStrength, GrabStrength 스칼라 필터</item>
    ///   <item>Confidence &lt; <see cref="minConfidence"/>면 IsValid=false (controllers can treat as missing)</item>
    /// </list>
    /// </summary>
    public class HandSmoother : MonoBehaviour
    {
        public static HandSmoother Instance { get; private set; }

        // ──────────────────────────────────────────────
        // Inspector
        // ──────────────────────────────────────────────

        [Header("위치/방향 필터 (Vector3)")]
        [Tooltip("작을수록 정지 시 더 강하게 스무딩 (단위: Hz)")]
        public float positionMinCutoff = 1f;
        [Tooltip("클수록 빠른 움직임에 빠르게 반응 (지연 ↓, 떨림 보존 ↑)")]
        public float positionBeta      = 0.5f;
        [Tooltip("미분 신호의 저역통과. 보통 1.0")]
        public float positionDCutoff   = 1f;

        [Header("스칼라 필터 (Pinch / Grab)")]
        [Tooltip("Pinch/Grab 값은 0~1 범위 — 더 부드럽게 줘도 됨")]
        public float scalarMinCutoff = 1f;
        public float scalarBeta      = 0.3f;

        [Header("신뢰도 임계값")]
        [Tooltip("hand.Confidence가 이 값 미만이면 SmoothedHand.IsValid=false. " +
                 "컨트롤러는 이걸 '손 못 봄'과 동일하게 취급하면 된다.")]
        [Range(0f, 1f)] public float minConfidence = 0.2f;

        [Header("디버그")]
        [Tooltip("필터 전/후 위치를 Scene에 그림")]
        public bool drawDebug = false;

        // ──────────────────────────────────────────────
        // Runtime
        // ──────────────────────────────────────────────

        private readonly HandFilters _leftF  = new HandFilters();
        private readonly HandFilters _rightF = new HandFilters();
        private Vector3 _leftPrevPos, _rightPrevPos;
        private bool    _leftHasPrev, _rightHasPrev;

        // ──────────────────────────────────────────────
        // Lifecycle
        // ──────────────────────────────────────────────

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            ApplyParams();
        }

        private void OnValidate() => ApplyParams();

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void ApplyParams()
        {
            _leftF.SetParams(positionMinCutoff, positionBeta, positionDCutoff,
                             scalarMinCutoff,   scalarBeta);
            _rightF.SetParams(positionMinCutoff, positionBeta, positionDCutoff,
                              scalarMinCutoff,   scalarBeta);
        }

        // ──────────────────────────────────────────────
        // Public API
        // ──────────────────────────────────────────────

        /// <summary>
        /// 씬에 HandSmoother가 이미 있으면 그걸 반환, 없으면 새 GameObject를 만들어 컴포넌트 부착 후 반환.
        ///
        /// <para>팀원이 git pull로 코드를 받았을 때 씬에 미리 만들어두지 않아도 자동으로 동작하도록 하기 위한 팩토리.</para>
        /// </summary>
        public static HandSmoother GetOrCreate()
        {
            if (Instance != null) return Instance;

            HandSmoother existing = FindAnyObjectByType<HandSmoother>();
            if (existing != null) return existing;

            var go = new GameObject("HandSmoother (Auto)");
            return go.AddComponent<HandSmoother>();
        }

        /// <summary>
        /// raw <see cref="Hand"/>에 One Euro 필터를 적용한 스냅샷을 반환한다.
        /// hand가 null이면 모든 필드가 default(0)이고 IsValid=false인 구조체를 반환.
        /// </summary>
        public SmoothedHand Smooth(Hand hand)
        {
            SmoothedHand result = default;
            if (hand == null) return result;

            float dt = Time.deltaTime;
            if (dt <= 0f) dt = 1f / 60f;

            HandFilters f = hand.IsLeft ? _leftF : _rightF;

            result.IsLeft     = hand.IsLeft;
            result.Confidence = hand.Confidence;
            result.IsValid    = hand.Confidence >= minConfidence;

            result.PalmPosition     = f.Pos.Filter(hand.PalmPosition, dt);
            result.PalmNormal       = f.Normal.Filter(hand.PalmNormal, dt).normalized;
            result.PinchStrength    = Mathf.Clamp01(f.Pinch.Filter(hand.PinchStrength, dt));
            result.GrabStrength     = Mathf.Clamp01(f.Grab.Filter(hand.GrabStrength, dt));
            result.ThumbTipPosition = f.Thumb.Filter(hand.Thumb.TipPosition, dt);
            result.IndexTipPosition = f.Index.Filter(hand.Index.TipPosition, dt);

            // 필터링된 position의 차분으로 velocity 계산 (raw PalmVelocity보다 깨끗)
            bool hasPrev = hand.IsLeft ? _leftHasPrev : _rightHasPrev;
            Vector3 prevPos = hand.IsLeft ? _leftPrevPos : _rightPrevPos;
            result.PalmVelocity = hasPrev
                ? (result.PalmPosition - prevPos) / dt
                : Vector3.zero;

            if (hand.IsLeft) { _leftPrevPos  = result.PalmPosition; _leftHasPrev  = true; }
            else             { _rightPrevPos = result.PalmPosition; _rightHasPrev = true; }

            if (drawDebug)
            {
                Debug.DrawLine(hand.PalmPosition, result.PalmPosition, Color.red, 0.05f);
                Debug.DrawRay(result.PalmPosition, result.PalmNormal * 0.05f, Color.green, 0.05f);
            }

            return result;
        }

        /// <summary>손이 사라졌다가 돌아왔을 때 필터 상태를 리셋해서 점프(snap-in) 방지.</summary>
        public void ResetFilter(bool left)
        {
            if (left) { _leftF.Reset();  _leftHasPrev  = false; }
            else      { _rightF.Reset(); _rightHasPrev = false; }
        }

        // ──────────────────────────────────────────────
        // Internal
        // ──────────────────────────────────────────────

        private class HandFilters
        {
            public readonly OneEuroFilterVector3 Pos    = new OneEuroFilterVector3();
            public readonly OneEuroFilterVector3 Normal = new OneEuroFilterVector3();
            public readonly OneEuroFilterVector3 Thumb  = new OneEuroFilterVector3();
            public readonly OneEuroFilterVector3 Index  = new OneEuroFilterVector3();
            public readonly OneEuroFilterFloat   Pinch  = new OneEuroFilterFloat();
            public readonly OneEuroFilterFloat   Grab   = new OneEuroFilterFloat();

            public void SetParams(float pmc, float pb, float pdc, float smc, float sb)
            {
                Pos.MinCutoff    = pmc; Pos.Beta    = pb; Pos.DCutoff    = pdc;
                Normal.MinCutoff = pmc; Normal.Beta = pb; Normal.DCutoff = pdc;
                Thumb.MinCutoff  = pmc; Thumb.Beta  = pb; Thumb.DCutoff  = pdc;
                Index.MinCutoff  = pmc; Index.Beta  = pb; Index.DCutoff  = pdc;
                Pinch.MinCutoff  = smc; Pinch.Beta  = sb;
                Grab.MinCutoff   = smc; Grab.Beta   = sb;
            }

            public void Reset()
            {
                Pos.Reset(); Normal.Reset(); Thumb.Reset(); Index.Reset();
                Pinch.Reset(); Grab.Reset();
            }
        }
    }
}
