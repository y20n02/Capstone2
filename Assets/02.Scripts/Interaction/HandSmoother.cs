using UnityEngine;
using Leap;

namespace Hanok.Interaction
{
    /// <summary>
    /// 蹂닿컙/?꾪꽣留곷맂 ???곗씠???ㅻ깄??
    /// 而⑦듃濡ㅻ윭??raw <see cref="Hand"/> ?????援ъ“泥대? ?쎌쑝硫??⑤┝???쒓굅??媛믪쓣 ?삳뒗??
    /// </summary>
    public struct SmoothedHand
    {
        /// <summary>???꾨젅?꾩쓽 ???곗씠?곌? ?좊ː ?꾧퀎媛믪쓣 ?섏뿀?붽?. 湲곗〈 (hand != null) 泥댄겕 ?먮━???ъ슜.</summary>
        public bool    IsValid;
        public bool    IsLeft;
        public float   Confidence;

        public Vector3 PalmPosition;
        public Vector3 PalmNormal;
        /// <summary>?꾪꽣留곷맂 ?꾩튂??李⑤텇?쇰줈 怨꾩궛???띾룄 (raw <c>hand.PalmVelocity</c>蹂대떎 源⑤걮??.</summary>
        public Vector3 PalmVelocity;

        public float   PinchStrength;
        public float   GrabStrength;

        public Vector3 ThumbTipPosition;
        public Vector3 IndexTipPosition;
    }

    /// <summary>
    /// Leap Motion ???곗씠?곗뿉 One Euro Filter瑜??곸슜?섎뒗 留ㅻ땲?.
    ///
    /// <para><b>?ъ슜:</b> ?ъ뿉 鍮??ㅻ툕?앺듃 + ??而댄룷?뚰듃 遺李? 而⑦듃濡ㅻ윭?먯꽌
    /// <c>HandSmoother.Instance.Smooth(rawHand)</c> ?몄텧 ??<see cref="SmoothedHand"/> 諛섑솚.</para>
    ///
    /// <para><b>?뱀쭠:</b></para>
    /// <list type="bullet">
    ///   <item>?쇱넀/?ㅻⅨ??媛곴컖 ?낅┰?곸씤 ?꾪꽣 諭낇겕 ?좎?</item>
    ///   <item>Position, PalmNormal, ThumbTip, IndexTip 媛곴컖 Vector3 ?꾪꽣</item>
    ///   <item>PinchStrength, GrabStrength ?ㅼ뭡???꾪꽣</item>
    ///   <item>Confidence &lt; <see cref="minConfidence"/>硫?IsValid=false (controllers can treat as missing)</item>
    /// </list>
    /// </summary>
    public class HandSmoother : MonoBehaviour
    {
        public static HandSmoother Instance { get; private set; }

        // ??????????????????????????????????????????????
        // Inspector
        // ??????????????????????????????????????????????

        [Header("?꾩튂/諛⑺뼢 ?꾪꽣 (Vector3)")]
        [Tooltip("?묒쓣?섎줉 ?뺤? ????媛뺥븯寃??ㅻТ??(?⑥쐞: Hz)")]
        public float positionMinCutoff = 1f;
        [Tooltip("?댁닔濡?鍮좊Ⅸ ?吏곸엫??鍮좊Ⅴ寃?諛섏쓳 (吏???? ?⑤┝ 蹂댁〈 ??")]
        public float positionBeta      = 0.5f;
        [Tooltip("誘몃텇 ?좏샇?????넻怨? 蹂댄넻 1.0")]
        public float positionDCutoff   = 1f;

        [Header("?ㅼ뭡???꾪꽣 (Pinch / Grab)")]
        [Tooltip("Inspector field.")]
        public float scalarMinCutoff = 1f;
        public float scalarBeta      = 0.3f;

        [Header("Inspector")]
        [Tooltip("hand.Confidence媛 ??媛?誘몃쭔?대㈃ SmoothedHand.IsValid=false. " +
                 "而⑦듃濡ㅻ윭???닿구 '??紐?遊?怨??숈씪?섍쾶 痍④툒?섎㈃ ?쒕떎.")]
        [Range(0f, 1f)] public float minConfidence = 0.2f;

        [Header("Inspector")]
        [Tooltip("?꾪꽣 ?????꾩튂瑜?Scene??洹몃┝")]
        public bool drawDebug = false;

        // ??????????????????????????????????????????????
        // Runtime
        // ??????????????????????????????????????????????

        private readonly HandFilters _leftF  = new HandFilters();
        private readonly HandFilters _rightF = new HandFilters();
        private Vector3 _leftPrevPos, _rightPrevPos;
        private bool    _leftHasPrev, _rightHasPrev;
        private int _leftCacheFrame = -1;
        private int _rightCacheFrame = -1;
        private SmoothedHand _leftCached;
        private SmoothedHand _rightCached;

        // ??????????????????????????????????????????????
        // Lifecycle
        // ??????????????????????????????????????????????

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

        // ??????????????????????????????????????????????
        // Public API
        // ??????????????????????????????????????????????

        /// <summary>
        /// ?ъ뿉 HandSmoother媛 ?대? ?덉쑝硫?洹멸구 諛섑솚, ?놁쑝硫???GameObject瑜?留뚮뱾??而댄룷?뚰듃 遺李???諛섑솚.
        ///
        /// <para>??먯씠 git pull濡?肄붾뱶瑜?諛쏆븯?????ъ뿉 誘몃━ 留뚮뱾?대몢吏 ?딆븘???먮룞?쇰줈 ?숈옉?섎룄濡??섍린 ?꾪븳 ?⑺넗由?</para>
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
        /// raw <see cref="Hand"/>??One Euro ?꾪꽣瑜??곸슜???ㅻ깄?룹쓣 諛섑솚?쒕떎.
        /// hand媛 null?대㈃ 紐⑤뱺 ?꾨뱶媛 default(0)?닿퀬 IsValid=false??援ъ“泥대? 諛섑솚.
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

            // ?꾪꽣留곷맂 position??李⑤텇?쇰줈 velocity 怨꾩궛 (raw PalmVelocity蹂대떎 源⑤걮)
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

        public SmoothedHand SmoothCached(Hand hand)
        {
            if (hand == null) return default;

            int frame = Time.frameCount;
            if (hand.IsLeft)
            {
                if (_leftCacheFrame == frame) return _leftCached;
                _leftCached = Smooth(hand);
                _leftCacheFrame = frame;
                return _leftCached;
            }

            if (_rightCacheFrame == frame) return _rightCached;
            _rightCached = Smooth(hand);
            _rightCacheFrame = frame;
            return _rightCached;
        }

        /// <summary>?먯씠 ?щ씪議뚮떎媛 ?뚯븘?붿쓣 ???꾪꽣 ?곹깭瑜?由ъ뀑?댁꽌 ?먰봽(snap-in) 諛⑹?.</summary>
        public void ResetFilter(bool left)
        {
            if (left)
            {
                _leftF.Reset();
                _leftHasPrev = false;
                _leftCacheFrame = -1;
            }
            else
            {
                _rightF.Reset();
                _rightHasPrev = false;
                _rightCacheFrame = -1;
            }
        }

        // ??????????????????????????????????????????????
        // Internal
        // ??????????????????????????????????????????????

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
