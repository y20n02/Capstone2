using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Physics Trigger 방식 — Leap API 버전 무관
/// 
/// 사용법:
///   1. Button 오브젝트에 Box Collider 추가 → Is Trigger 체크
///   2. 이 스크립트를 Button 오브젝트에 추가
///   3. Target Button 슬롯에 Button 컴포넌트 드래그
/// </summary>
public class FingerTouchButton : MonoBehaviour
{
    [Header("버튼 컴포넌트")]
    public Button targetButton;

    [Tooltip("재터치 방지 쿨다운 (초)")]
    public float cooldown = 1.0f;

    private float lastTouchTime = -999f;

    void OnTriggerEnter(Collider other)
    {
        // 손가락 태그 또는 레이어로 필터링
        // GhostHands / CapsuleHand 손가락 bone 이름에 "finger" 또는 "bone" 포함
        if (Time.time - lastTouchTime < cooldown) return;

        Debug.Log("터치: " + other.gameObject.name);

        targetButton.onClick.Invoke();
        lastTouchTime = Time.time;
    }
}
