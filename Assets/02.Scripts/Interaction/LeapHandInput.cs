using UnityEngine;
using Leap;

/// <summary>
/// Ultraleap LeapProvider를 IHandInputSource로 래핑.
/// PaintingFrame 등 차경 인터랙션이 립모션과 마우스 시뮬레이션을 동일하게 다룰 수 있도록.
/// </summary>
public class LeapHandInput : MonoBehaviour, IHandInputSource
{
    [Tooltip("비워두면 자동으로 LeapProvider 검색")]
    public LeapProvider leapProvider;

    public bool IsActive => isActiveAndEnabled && leapProvider != null;

    void Awake()
    {
        if (leapProvider == null) leapProvider = FindObjectOfType<LeapProvider>();
    }

    public HandInputData GetRightHand()
    {
        return GetHand(false);
    }

    public HandInputData GetLeftHand()
    {
        return GetHand(true);
    }

    HandInputData GetHand(bool wantLeft)
    {
        if (GuideInputGate.IsLocked) return new HandInputData { isValid = false };
        if (leapProvider == null) return new HandInputData { isValid = false };
        var frame = leapProvider.CurrentFrame;
        if (frame == null) return new HandInputData { isValid = false };

        for (int i = 0; i < frame.Hands.Count; i++)
        {
            var h = frame.Hands[i];
            if (h.IsLeft != wantLeft) continue;
            return new HandInputData
            {
                worldPosition = h.PalmPosition,
                grabStrength = h.GrabStrength,
                isValid = true,
                isLeft = wantLeft,
                rotation = (Quaternion)h.Rotation
            };
        }
        return new HandInputData { isValid = false };
    }
}
