/// <summary>
/// 한옥 건축 시뮬레이션 전체 진행 단계.
/// HanokBuildManager가 단계를 제어합니다.
/// </summary>
public enum BuildPhase
{
    Intro           = 0,  // 손 인식 대기
    MaterialSelect  = 1,  // 재료 선택 (목재·기와·창틀)
    FoundationSetup = 2,  // 대지 크기 설정
    PillarPlace     = 3,  // 기둥 배치 + Y스케일 조절
    PillarFix       = 4,  // 기둥 망치질 고정
    RoofAssemble    = 5,  // 지붕 조립
    Appreciation    = 6,  // 적층 애니메이션 + 감상
}

/// <summary>기둥 하나의 상태.</summary>
public enum PillarBuildState
{
    Idle    = 0,  // 미선택
    InRange = 1,  // 손이 가까이 있음 (파랑 하이라이트)
    Held    = 2,  // 잡혀서 이동 중 (하늘색)
    Placed  = 3,  // 격자에 놓임 (노랑) — 아직 고정 전
    Fixed   = 4,  // 망치질로 고정 완료 (초록)
}
