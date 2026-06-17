using Leap;
using UnityEngine;

/// <summary>
/// Keeps a hammer model attached to the tracked hand during hammer interactions.
/// Assign any hammer prefab/model as hammerVisual, then tune positionOffset and rotationOffset.
/// </summary>
public class HammerVisualFollower : MonoBehaviour
{
    public enum HandSide
    {
        Left,
        Right,
        Either
    }

    [Header("Leap")]
    public LeapProvider leapProvider;
    public HandSide targetHand = HandSide.Right;
    public bool requireGrab = true;
    [Range(0f, 1f)] public float grabThreshold = 0.45f;
    public bool hideWhenNoHand = true;

    [Header("Visual")]
    [Tooltip("The hammer model/prefab root. If empty, this transform is used.")]
    public Transform hammerVisual;

    [Tooltip("Local offset from the hand pose. Tune this in Play Mode until the handle sits in the palm.")]
    public Vector3 positionOffset = new Vector3(0.02f, -0.02f, 0.04f);

    [Tooltip("Extra local rotation for the hammer model. Tune this to align your model handle/head.")]
    public Vector3 rotationOffset = new Vector3(80f, 0f, 0f);

    [Header("Rotation Stability")]
    [Tooltip("ON: 망치 회전을 손에 완전히 맞춤 (기존 동작). OFF: 아래 축별 잠금 옵션 사용.")]
    public bool lockToWorldOrientation = true;
    [Tooltip("lockToWorldOrientation이 ON이고 아래 axis 잠금이 모두 OFF일 때 사용할 기본 자세.")]
    public Vector3 lockedEulerAngles = new Vector3(0f, 0f, 0f);
    [Tooltip("ON: 손의 yaw(좌우)만 추적. (lockToWorldOrientation이 ON일 때만 의미 있음)")]
    public bool followHandYaw = true;
    [Tooltip("Z축(roll, 손목 비틀림) 잠금. 망치가 손잡이 축 중심으로 빙글 돌지 않게.")]
    public bool lockZAxis = false;
    [Tooltip("X축(pitch, 상하) 잠금.")]
    public bool lockXAxis = false;
    [Tooltip("Y축(yaw, 좌우) 잠금.")]
    public bool lockYAxis = false;

    [Header("Thumb Align (망치를 엄지 방향으로)")]
    [Tooltip("ON: 손바닥 비틀기(roll)와 무관하게 망치 '위'를 항상 손의 엄지 쪽으로 정렬. 주먹 쥐고 휘두르는 자세에 맞음. lockToWorldOrientation/축잠금보다 우선.")]
    public bool alignUpToThumb = false;
    [Tooltip("엄지 방향이 반대로 나오면(망치 머리가 새끼손가락 쪽이면) 켜서 뒤집기.")]
    public bool flipThumbDir = false;
    [Tooltip("엄지 방향 정렬 시 떨림 흡수 강도. 낮을수록 부드러움(떨림↓)·약간 느림, 높을수록 즉각·떨림↑. 휘두를 때 흔들리면 낮춰라. 8 권장.")]
    public float thumbSmoothSpeed = 8f;

    [Header("Smoothing")]
    public float positionLerpSpeed = 24f;
    public float rotationLerpSpeed = 24f;

    [Header("Fly-In Intro (토르 망치 연출)")]
    [Tooltip("ON: 망치 모드가 켜질 때(OnEnable) 망치가 멀리서 회전하며 손으로 날아와 붙는 연출.")]
    public bool enableFlyIn = true;
    [Tooltip("멀리서 손까지 날아오는 데 걸리는 시간(초).")]
    public float flyInDuration = 0.7f;
    [Tooltip("지정하면 이 Transform 위치에서 출발(카메라/오프셋 무시). 고정 스폰 지점을 쓰고 싶을 때.")]
    public Transform flyInStartPoint;
    [Tooltip("flyInStartPoint가 비어 있을 때 — ON: 카메라 기준으로 사용자 정면 먼 곳에서 출발. OFF: 손 위치 기준 월드 오프셋.")]
    public bool flyInFromCamera = true;
    [Tooltip("flyInFromCamera=ON일 때 카메라 로컬 기준 출발 위치. x=좌우, y=상하, z=정면 거리(m).")]
    public Vector3 flyInCameraOffset = new Vector3(0.4f, 0.5f, 3.5f);
    [Tooltip("flyInFromCamera=OFF일 때 손 위치 기준 월드 오프셋 출발점.")]
    public Vector3 flyInWorldOffset = new Vector3(0f, 2.5f, 0f);
    [Tooltip("날아오는 동안 1초당 회전 각도(도). 토르 망치처럼 빙글빙글 돌며 날아옴.")]
    public float flyInSpinSpeed = 1080f;
    [Tooltip("위치 보간 가속 곡선(0→1). 비어 있으면 SmoothStep으로 대체.")]
    public AnimationCurve flyInPosEase = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [Tooltip("도착 직전 손 자세로 정렬을 시작하는 지점(0~1). 0.65면 마지막 35% 구간서 손에 맞춰 정렬.")]
    [Range(0f, 1f)] public float flyInAlignStart = 0.65f;

    [Header("Strike Visibility")]
    [Tooltip("If true, the hammer only appears briefly when the hand swings down like a hammer strike.")]
    public bool showOnlyOnStrike = false;
    public float strikeVelocity = 0.6f;
    public float strikeVisibleTime = 0.35f;

    [Header("No-Leap Debug")]
    [Tooltip("Optional transform to follow when Leap is unavailable, useful for scene setup without the device.")]
    public Transform debugFollowTarget;
    public bool showWithDebugTarget = true;

    private Quaternion RotationOffset => Quaternion.Euler(rotationOffset);
    private bool _wasStriking;
    private float _visibleUntil;
    private Vector3 _smoothedThumb;   // 엄지방향 정렬 스무딩 (휘두를 때 떨림 흡수)
    private bool _thumbInit;

    // ── Fly-In 런타임 상태 ──
    private bool _flyingIn;
    private bool _flyStartCaptured;
    private float _flyInStartTime;
    private Vector3 _flyStartPos;
    private Quaternion _flyStartRot = Quaternion.identity;
    private Vector3 _flySpinAxis = Vector3.right;
    private float _flySpinAngle;

    private void Awake()
    {
        if (hammerVisual == null)
            hammerVisual = transform;

        if (leapProvider == null)
            leapProvider = FindAnyObjectByType<LeapProvider>();
    }

    private void OnEnable()
    {
        if (enableFlyIn)
        {
            // 손(또는 디버그 타깃)이 처음 잡히는 프레임에 출발점·타이머 확정 → 그 전까진 숨김.
            _flyingIn = true;
            _flyStartCaptured = false;
            _flySpinAngle = 0f;
        }
        else
        {
            _flyingIn = false;
        }

        SetVisualVisible(!_flyingIn && !(hideWhenNoHand || showOnlyOnStrike));
    }

    private void Update()
    {
        if (GuideInputGate.IsLocked)
        {
            _wasStriking = false;
            SetVisualVisible(false);
            return;
        }

        bool hasPose = TryGetHandPose(out Vector3 position, out Quaternion rotation);

        // 손이 없으면 디버그 타깃으로 폴백 (씬 셋업/디바이스 없을 때).
        bool hasTarget = hasPose;
        if (!hasTarget && debugFollowTarget != null)
        {
            position = debugFollowTarget.position;
            rotation = debugFollowTarget.rotation;
            hasTarget = true;
        }

        // ── 토르 망치 인트로: 멀리서 회전하며 날아와 손에 안착 ──
        if (_flyingIn)
        {
            if (!hasTarget)
            {
                // 아직 손이 안 잡힘 — 출발 전이면 숨김, 출발 후면 그 자리 유지.
                SetVisualVisible(_flyStartCaptured);
                return;
            }

            if (!_flyStartCaptured)
                CaptureFlyStart(position);

            float t = Mathf.Clamp01((Time.time - _flyInStartTime) / Mathf.Max(0.0001f, flyInDuration));
            float pe = (flyInPosEase != null && flyInPosEase.length > 0)
                ? flyInPosEase.Evaluate(t)
                : Mathf.SmoothStep(0f, 1f, t);

            // 위치: 출발점 → (실시간) 손 위치로 호밍.
            hammerVisual.position = Vector3.Lerp(_flyStartPos, position, pe);

            // 회전: 월드축 기준 빙글빙글 → 도착 직전 손 자세로 정렬.
            _flySpinAngle += flyInSpinSpeed * Time.deltaTime;
            Quaternion spin = Quaternion.AngleAxis(_flySpinAngle, _flySpinAxis) * _flyStartRot;
            float align = flyInAlignStart >= 1f
                ? (t >= 1f ? 1f : 0f)
                : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - flyInAlignStart) / (1f - flyInAlignStart)));
            hammerVisual.rotation = Quaternion.Slerp(spin, rotation, align);

            SetVisualVisible(true);

            if (t >= 1f)
                _flyingIn = false;   // 다음 프레임부터 일반 Follow로 인계.
            return;
        }

        if (hasPose)
        {
            Follow(position, rotation);
            SetVisualVisible(true);
            return;
        }

        if (debugFollowTarget != null)
        {
            Follow(debugFollowTarget.position, debugFollowTarget.rotation);
            SetVisualVisible(showWithDebugTarget);
            return;
        }

        if (hideWhenNoHand)
            SetVisualVisible(false);
    }

    /// <summary>Fly-In 출발점·회전축·타이머를 손이 처음 잡힌 프레임에 확정.</summary>
    private void CaptureFlyStart(Vector3 targetPos)
    {
        Vector3 start;
        if (flyInStartPoint != null)
        {
            start = flyInStartPoint.position;
        }
        else
        {
            Camera cam = Camera.main;
            if (flyInFromCamera && cam != null)
                start = cam.transform.TransformPoint(flyInCameraOffset);
            else
                start = targetPos + flyInWorldOffset;
        }

        _flyStartPos = start;
        _flyStartRot = hammerVisual.rotation;

        Vector3 dir = targetPos - start;
        _flySpinAxis = dir.sqrMagnitude > 0.0001f
            ? Vector3.Cross(dir.normalized, Vector3.up).normalized
            : Vector3.right;
        if (_flySpinAxis.sqrMagnitude < 0.0001f)
            _flySpinAxis = Vector3.right;

        _flySpinAngle = 0f;
        _flyInStartTime = Time.time;
        _flyStartCaptured = true;

        hammerVisual.position = start;   // 첫 프레임에 손 위치로 보이는 것 방지.
    }

    private bool TryGetHandPose(out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = default;

        if (GuideInputGate.IsLocked) return false;
        if (leapProvider == null) return false;

        Frame frame = leapProvider.CurrentFrame;
        if (frame == null || frame.Hands == null || frame.Hands.Count == 0) return false;

        Hand bestHand = null;
        for (int i = 0; i < frame.Hands.Count; i++)
        {
            Hand hand = frame.Hands[i];
            if (!MatchesTargetHand(hand)) continue;
            if (requireGrab && hand.GrabStrength < grabThreshold) continue;

            bestHand = hand;
            break;
        }

        if (bestHand == null) return false;

        bool striking = bestHand.PalmVelocity.y < -strikeVelocity;
        if (striking && !_wasStriking)
            _visibleUntil = Time.time + strikeVisibleTime;
        _wasStriking = striking;

        if (showOnlyOnStrike && Time.time > _visibleUntil)
            return false;

        Vector3 palm = bestHand.PalmPosition;
        Vector3 forward = bestHand.Direction.normalized;
        Vector3 up = (-bestHand.PalmNormal).normalized;

        // 엄지 방향 정렬 — 손바닥 roll과 무관하게 망치 '위'를 손의 엄지(radial) 방향으로.
        // 주먹 쥐고 손바닥을 옆으로 향한 채 휘둘러도 망치 머리가 엄지 쪽을 향하게 한다.
        if (alignUpToThumb)
        {
            Vector3 thumb = Vector3.Cross(forward, bestHand.PalmNormal.normalized).normalized;
            if (bestHand.IsLeft) thumb = -thumb;
            if (flipThumbDir) thumb = -thumb;
            if (thumb.sqrMagnitude > 0.0001f)
            {
                // 엄지방향을 시간적으로 스무딩 — 빠른 휘두름 시 손 데이터 노이즈로 인한 떨림(roll) 흡수.
                // forward(스윙)는 그대로 빠르게 따라가므로 휘두름 반응은 유지된다.
                if (_thumbInit)
                    _smoothedThumb = Vector3.Slerp(_smoothedThumb, thumb, 1f - Mathf.Exp(-thumbSmoothSpeed * Time.deltaTime));
                else { _smoothedThumb = thumb; _thumbInit = true; }
                up = _smoothedThumb.normalized;
            }
        }

        if (forward.sqrMagnitude < 0.0001f || up.sqrMagnitude < 0.0001f)
            return false;

        Quaternion handRotation = Quaternion.LookRotation(forward, up);
        position = palm + handRotation * positionOffset;

        // 기본: 손 회전 + 모델 오프셋 그대로 적용.
        Quaternion baseRotation = handRotation * RotationOffset;

        // 축별 잠금 — 잠긴 축은 lockedEulerAngles 값으로 강제.
        if (lockXAxis || lockYAxis || lockZAxis)
        {
            Vector3 eul = baseRotation.eulerAngles;
            if (lockXAxis) eul.x = lockedEulerAngles.x;
            if (lockYAxis) eul.y = lockedEulerAngles.y;
            if (lockZAxis) eul.z = lockedEulerAngles.z;
            rotation = Quaternion.Euler(eul);
        }
        else if (lockToWorldOrientation)
        {
            // 모든 축 잠금 (기존 옵션).
            float handYaw = followHandYaw ? handRotation.eulerAngles.y : 0f;
            rotation = Quaternion.Euler(lockedEulerAngles.x, lockedEulerAngles.y + handYaw, lockedEulerAngles.z);
        }
        else
        {
            // 손 회전 완전 추종.
            rotation = baseRotation;
        }
        return true;
    }

    private bool MatchesTargetHand(Hand hand)
    {
        return targetHand switch
        {
            HandSide.Left => hand.IsLeft,
            HandSide.Right => !hand.IsLeft,
            HandSide.Either => true,
            _ => true
        };
    }

    private void Follow(Vector3 position, Quaternion rotation)
    {
        float posT = 1f - Mathf.Exp(-positionLerpSpeed * Time.deltaTime);
        float rotT = 1f - Mathf.Exp(-rotationLerpSpeed * Time.deltaTime);

        hammerVisual.position = Vector3.Lerp(hammerVisual.position, position, posT);
        hammerVisual.rotation = Quaternion.Slerp(hammerVisual.rotation, rotation, rotT);
    }

    private void SetVisualVisible(bool visible)
    {
        if (hammerVisual != null && hammerVisual.gameObject.activeSelf != visible)
            hammerVisual.gameObject.SetActive(visible);
    }
}
