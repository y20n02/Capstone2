using UnityEngine;
using UnityEngine.Events;
using Leap;

/// <summary>
/// Ultraleap ??異붿쟻 湲곕컲 留앹튂吏?Overhead Strike) 紐⑥뀡 媛먯?湲?
/// ?먮컮?μ쓽 ?섍컯 ?띾룄媛 ?꾧퀎媛믪쓣 珥덇낵?섎㈃ OnHammerStrike ?대깽?몃? 諛쒖깮?쒗궢?덈떎.
/// </summary>
public class HammerStrikeDetector : MonoBehaviour
{
    [Header("Leap Motion")]
    public LeapServiceProvider leapProvider;

    [Header("Strike 媛먯? ?ㅼ젙")]
    [Tooltip("留앹튂吏덈줈 ?몄떇?????섍컯 ?띾룄 ?꾧퀎媛?(m/s). 湲곕낯媛?1.5")]
    public float strikeVelocityThreshold = 1.5f;

    [Tooltip("?곗냽 ?ㅼ옉??諛⑹? 荑⑤떎???쒓컙 (珥?")]
    public float cooldownSeconds = 0.8f;

    [Header("Inspector")]
    [Tooltip("留앹튂吏?媛먯? ??諛쒖깮. ?寃??쒓컙???먮컮???꾩튂(Vector3)瑜??꾨떖?⑸땲??")]
    public UnityEvent<Vector3> OnHammerStrike;

    private float _cooldownTimer;

    void Awake()
    {
        if (leapProvider == null)
            leapProvider = FindAnyObjectByType<LeapServiceProvider>();
    }

    void Update()
    {
        if (GuideInputGate.IsLocked) return;

        if (_cooldownTimer > 0f)
        {
            _cooldownTimer -= Time.deltaTime;
            return;
        }

        if (leapProvider == null) return;

        Frame frame = leapProvider.CurrentFrame;
        if (frame == null || frame.Hands.Count == 0) return;

        foreach (Hand hand in frame.Hands)
        {
            // ?섍컯 ?띾룄 泥댄겕 (Y異??뚯닔 = ?꾨옒濡?
            if (hand.PalmVelocity.y < -strikeVelocityThreshold)
            {
                _cooldownTimer = cooldownSeconds;
                OnHammerStrike?.Invoke(hand.PalmPosition);
                break; // ???꾨젅?꾩뿉 ??踰덈쭔 泥섎━
            }
        }
    }
}
