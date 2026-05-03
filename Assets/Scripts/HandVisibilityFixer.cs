using UnityEngine;
using Leap;

/// <summary>
/// GhostHands??Generic Hand_Left / Right媛 ??踰덉㎏ Play遺????蹂댁씠??
/// Ultraleap SDK 珥덇린??踰꾧렇瑜??닿껐?⑸땲??
///
/// [?ъ슜踰?
/// GhostHands GameObject?????ㅽ겕由쏀듃瑜?Add Component?섏꽭??
/// Leap Provider ?꾨뱶??Physical Hands Manager瑜??쒕옒洹명븯?몄슂.
/// (Hand_Left/Right???먮룞 ?먯깋?⑸땲??
/// </summary>
public class HandVisibilityFixer : MonoBehaviour
{
    [Header("??紐⑤뜽 ?ㅻ툕?앺듃 (鍮꾩썙?먮㈃ ?먮룞 ?먯깋)")]
    public GameObject handLeft;
    public GameObject handRight;

    [Header("Leap Provider")]
    [Tooltip("Physical Hands Manager瑜??쒕옒洹명븯?몄슂.")]
    public LeapProvider leapProvider;

    void Awake()
    {
        if (leapProvider == null)
            leapProvider = FindAnyObjectByType<LeapServiceProvider>();

        if (handLeft == null || handRight == null)
            AutoFindHandModels();

        // Step 1: 鍮꾪솢?깊솕 ?곹깭濡??쒖옉?섎뒗 臾몄젣 ?닿껐
        ForceActivateHands();

        // Step 2: HandModelBase??leapProvider ?ы븷?????대? ?대깽???먮룞 ?ш뎄??
        ForceReconnectProvider();
    }

    private void AutoFindHandModels()
    {
        foreach (Transform child in GetComponentsInChildren<Transform>(includeInactive: true))
        {
            if (handLeft == null && child.name.Contains("Left"))
                handLeft = child.gameObject;
            else if (handRight == null && child.name.Contains("Right"))
                handRight = child.gameObject;
        }
    }

    private void ForceActivateHands()
    {
        if (handLeft != null && !handLeft.activeSelf)
        {
            handLeft.SetActive(true);
            Debug.Log("[HandVisibilityFixer] Forced Generic Hand_Left active.");
        }
        if (handRight != null && !handRight.activeSelf)
        {
            handRight.SetActive(true);
            Debug.Log("[HandVisibilityFixer] Forced Generic Hand_Right active.");
        }
    }

    private void ForceReconnectProvider()
    {
        if (leapProvider == null) return;

        // HandModelBase.leapProvider ?꾨줈?쇳떚 setter媛 ?대깽???ш뎄?낆쓣 泥섎━??
        var handModels = GetComponentsInChildren<HandModelBase>(includeInactive: true);
        foreach (var model in handModels)
        {
            model.leapProvider = leapProvider;
            Debug.Log($"[HandVisibilityFixer] {model.name} ??{leapProvider.name} ?ъ뿰寃??꾨즺");
        }
    }
}
