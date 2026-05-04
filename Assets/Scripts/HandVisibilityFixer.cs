using UnityEngine;
using Leap;

/// <summary>
/// GhostHands의 Generic Hand_Left / Right가 두 번째 Play부터 안 보이는
/// Ultraleap SDK 초기화 버그를 해결합니다.
///
/// [사용법]
/// GhostHands GameObject에 이 스크립트를 Add Component하세요.
/// Leap Provider 필드에 Physical Hands Manager를 드래그하세요.
/// (Hand_Left/Right는 자동 탐색됩니다)
/// </summary>
public class HandVisibilityFixer : MonoBehaviour
{
    [Header("손 모델 오브젝트 (비워두면 자동 탐색)")]
    public GameObject handLeft;
    public GameObject handRight;

    [Header("Leap Provider")]
    [Tooltip("Physical Hands Manager를 드래그하세요.")]
    public LeapProvider leapProvider;

    void Awake()
    {
        if (leapProvider == null)
            leapProvider = FindAnyObjectByType<LeapServiceProvider>();

        if (handLeft == null || handRight == null)
            AutoFindHandModels();

        // Step 1: 비활성화 상태로 시작하는 문제 해결
        ForceActivateHands();

        // Step 2: HandModelBase의 leapProvider 재할당 → 내부 이벤트 자동 재구독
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
            Debug.Log("[HandVisibilityFixer] Generic Hand_Left 강제 활성화");
        }
        if (handRight != null && !handRight.activeSelf)
        {
            handRight.SetActive(true);
            Debug.Log("[HandVisibilityFixer] Generic Hand_Right 강제 활성화");
        }
    }

    private void ForceReconnectProvider()
    {
        if (leapProvider == null) return;

        // HandModelBase.leapProvider 프로퍼티 setter가 이벤트 재구독을 처리함
        var handModels = GetComponentsInChildren<HandModelBase>(includeInactive: true);
        foreach (var model in handModels)
        {
            model.leapProvider = leapProvider;
            Debug.Log($"[HandVisibilityFixer] {model.name} → {leapProvider.name} 재연결 완료");
        }
    }
}
