# 02.Scripts / Managers

게임 전반의 흐름 및 입력을 관리하는 매니저 스크립트 폴더.

| 스크립트 예시 | 역할 |
|---|---|
| `GameManager.cs` | 시뮬레이션 상태 머신(대기 → 조립 → 완성) 관리 |
| `InputManager.cs` | Leap Motion 및 키보드/마우스 입력 이벤트 분배 |
| `UIManager.cs` | HUD·패널 표시/숨김 등 UI 상태 제어 |

- 싱글턴 패턴 또는 의존성 주입으로 구현 권장.
