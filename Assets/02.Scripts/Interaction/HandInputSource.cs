using UnityEngine;

/// <summary>
/// 손 입력 공통 추상화 — 립모션과 마우스 시뮬레이션 모두에서 동일하게 사용.
/// PaintingFrame 등이 이 데이터만 보면 됨.
/// </summary>
public struct HandInputData
{
    /// <summary>월드 좌표상 손 위치.</summary>
    public Vector3 worldPosition;
    /// <summary>0~1 잡기 강도 (0=펼침, 1=주먹).</summary>
    public float grabStrength;
    /// <summary>이 손이 valid 데이터인지.</summary>
    public bool isValid;
    /// <summary>왼손 여부 (왼손=true).</summary>
    public bool isLeft;
    /// <summary>손의 회전 (회전 추적용).</summary>
    public Quaternion rotation;
}

/// <summary>
/// 손 입력 소스 추상 인터페이스. 립모션, 마우스 시뮬레이션, 키보드 등이 구현.
/// </summary>
public interface IHandInputSource
{
    /// <summary>오른손 데이터 (있으면).</summary>
    HandInputData GetRightHand();
    /// <summary>왼손 데이터 (있으면).</summary>
    HandInputData GetLeftHand();
    /// <summary>이 소스가 활성/사용 가능한지.</summary>
    bool IsActive { get; }
}
