using UnityEngine;
using Leap;
using Hanok.Interaction;

/// <summary>
/// Leap Motion 제스처를 감지해 기둥 인터랙션을 처리합니다.
/// HanokBuildManager와 연동해 단계별로 허용된 제스처만 처리합니다.
///
/// 처리 제스처:
///   Pinch + Drag   → 기둥 선택 및 이동 (PillarPlace 단계)
///   양손 Y 이동    → 기둥 Y스케일 조절 (PillarPlace 단계)
/// </summary>
public class HandInteractionManager : MonoBehaviour
{
    [Header("Leap Motion")]
    public LeapServiceProvider leapProvider;
    [SerializeField] private HandSmoother handSmoother;

    [Header("연동")]
    public SnapGrid snapGrid;

    [Header("Pinch 설정")]
    [Tooltip("집기로 인식할 PinchStrength (0~1)")]
    public float pinchThreshold = 0.85f;

    [Tooltip("기둥 선택 가능 반경 (m)")]
    public float grabRadius = 0.25f;

    [Header("Y 스케일 설정")]
    [Tooltip("양손 동시 이동 감도")]
    public float scaleSpeed = 1.2f;

    [Tooltip("스케일로 인식할 최소 손 속도 (m/s)")]
    public float scaleVelocityMin = 0.25f;

    // ── 내부 상태 ─────────────────────────────────────────────────
    private PillarController _heldPillar    = null;
    private bool             _wasPinching   = false;

    private float _prevLeftY  = 0f;
    private float _prevRightY = 0f;
    private bool  _twoHandTracking = false;

    // 범위 내 기둥 추적 (InRange 피드백)
    private PillarController _inRangePillar = null;
    // ──────────────────────────────────────────────────────────────

    void Awake()
    {
        if (leapProvider == null)
            leapProvider = FindAnyObjectByType<LeapServiceProvider>();
        if (handSmoother == null)
            handSmoother = HandSmoother.GetOrCreate();
        if (snapGrid == null)
            snapGrid = FindAnyObjectByType<SnapGrid>();
    }

    void Update()
    {
        if (GuideInputGate.IsLocked)
        {
            Release();
            _wasPinching = false;
            _twoHandTracking = false;
            return;
        }

        if (leapProvider == null) return;

        Frame frame = leapProvider.CurrentFrame;
        if (frame == null) return;

        Hand leftHand  = null;
        Hand rightHand = null;
        foreach (Hand h in frame.Hands)
        {
            if (h.IsLeft)  leftHand  = h;
            else           rightHand = h;
        }

        UpdateInRangeHighlight(rightHand);

        if (HanokBuildManager.Instance == null || HanokBuildManager.Instance.CanPinchDrag)
            HandlePinchDrag(rightHand);

        if (HanokBuildManager.Instance == null || HanokBuildManager.Instance.CanTwoHandScale)
            HandleTwoHandScale(leftHand, rightHand);
    }

    // ── 범위 하이라이트 (InRange 피드백) ─────────────────────────

    private void UpdateInRangeHighlight(Hand hand)
    {
        if (hand == null)
        {
            _inRangePillar?.OnHandExitRange();
            _inRangePillar = null;
            return;
        }

        SmoothedHand smooth = SmoothHand(hand);
        if (!smooth.IsValid) return;

        PillarController nearest = FindNearestPillar(smooth.IndexTipPosition, grabRadius * 2f);

        if (nearest != _inRangePillar)
        {
            _inRangePillar?.OnHandExitRange();
            _inRangePillar = nearest;
            _inRangePillar?.OnHandEnterRange();
        }
    }

    // ── Pinch + Drag ─────────────────────────────────────────────

    private void HandlePinchDrag(Hand hand)
    {
        if (hand == null) { Release(); _wasPinching = false; return; }

        SmoothedHand smooth = SmoothHand(hand);
        if (!smooth.IsValid) { Release(); _wasPinching = false; return; }

        bool pinching = smooth.PinchStrength >= pinchThreshold;

        if (pinching && !_wasPinching)
        {
            _wasPinching = true;
            TryGrab(smooth.IndexTipPosition);
        }
        else if (!pinching && _wasPinching)
        {
            _wasPinching = false;
            Release();
        }

        if (_heldPillar != null && pinching)
            DragPillar(smooth.PalmPosition);
    }

    private void TryGrab(Vector3 tipPos)
    {
        var target = FindNearestPillar(tipPos, grabRadius);
        if (target == null)
        {
            FeedbackManager.Instance?.Flash(null, success: false);
            return;
        }

        if (target.GridSlotIndex >= 0)
            snapGrid?.FreeSlot(target.GridSlotIndex);

        _heldPillar = target;
        _heldPillar.SetState(PillarBuildState.Held);
    }

    private void DragPillar(Vector3 palmPos)
    {
        // Y는 기둥 자체 높이 유지, X/Z만 이동
        Vector3 targetPos = new Vector3(palmPos.x, _heldPillar.transform.position.y, palmPos.z);

        if (snapGrid != null &&
            snapGrid.TryGetSnapPosition(targetPos, out Vector3 snapPos, out int slot))
        {
            _heldPillar.transform.position = snapPos;
            _heldPillar.GridSlotIndex = slot;

            // 스냅 가능 시 노란 펄스
            FeedbackManager.Instance?.SetState(
                _heldPillar.GetComponent<Renderer>(), FeedbackState.SnapReady);
        }
        else
        {
            _heldPillar.transform.position = targetPos;
            _heldPillar.GridSlotIndex = -1;

            FeedbackManager.Instance?.SetState(
                _heldPillar.GetComponent<Renderer>(), FeedbackState.Held);
        }
    }

    private void Release()
    {
        if (_heldPillar == null) return;

        if (_heldPillar.GridSlotIndex >= 0)
        {
            snapGrid?.OccupySlot(_heldPillar.GridSlotIndex);
            _heldPillar.SetState(PillarBuildState.Placed);
            // 놓기 성공 → 초록 플래시 후 노랑 유지
            FeedbackManager.Instance?.Flash(
                _heldPillar.GetComponent<Renderer>(), success: true);
        }
        else
        {
            _heldPillar.SetState(PillarBuildState.Idle);
        }

        _heldPillar = null;
    }

    // ── 양손 Y이동 → 스케일 ──────────────────────────────────────

    private void HandleTwoHandScale(Hand left, Hand right)
    {
        if (_heldPillar != null) return; // 잡는 중엔 스케일 비활성

        if (left == null || right == null)
        {
            _twoHandTracking = false;
            return;
        }

        SmoothedHand smoothLeft = SmoothHand(left);
        SmoothedHand smoothRight = SmoothHand(right);
        if (!smoothLeft.IsValid || !smoothRight.IsValid)
        {
            _twoHandTracking = false;
            return;
        }

        float leftY  = smoothLeft.PalmPosition.y;
        float rightY = smoothRight.PalmPosition.y;

        if (!_twoHandTracking)
        {
            _prevLeftY = leftY;
            _prevRightY = rightY;
            _twoHandTracking = true;
            return;
        }

        float leftVel  = (leftY  - _prevLeftY)  / Time.deltaTime;
        float rightVel = (rightY - _prevRightY) / Time.deltaTime;

        bool bothUp   = leftVel  >  scaleVelocityMin && rightVel >  scaleVelocityMin;
        bool bothDown = leftVel  < -scaleVelocityMin && rightVel < -scaleVelocityMin;

        if (bothUp || bothDown)
        {
            float avgVel = (leftVel + rightVel) * 0.5f;
            float delta  = avgVel * scaleSpeed * Time.deltaTime;

            foreach (var p in FindObjectsByType<PillarController>(FindObjectsSortMode.None))
            {
                if (p.State == PillarBuildState.Placed ||
                    p.State == PillarBuildState.Idle)
                    p.AdjustScaleY(delta);
            }
        }

        _prevLeftY  = leftY;
        _prevRightY = rightY;
    }

    // ── 헬퍼 ──────────────────────────────────────────────────────

    private PillarController FindNearestPillar(Vector3 origin, float radius)
    {
        float            best   = radius;
        PillarController found  = null;

        foreach (var p in FindObjectsByType<PillarController>(FindObjectsSortMode.None))
        {
            if (p.State == PillarBuildState.Fixed) continue;
            float d = Vector3.Distance(origin, p.transform.position);
            if (d < best) { best = d; found = p; }
        }
        return found;
    }

    private SmoothedHand SmoothHand(Hand hand)
    {
        return handSmoother != null ? handSmoother.SmoothCached(hand) : RawPassthrough(hand);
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
}
