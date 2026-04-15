# 06.Animations

한옥 조립 애니메이션 및 모션 컨트롤러 저장 폴더.

| 파일 유형 | 내용 |
|---|---|
| `*.anim` | 각 부재 적층(레이어드 빌드) 클립, 망치질 모션 클립 |
| `*.controller` | Animator Controller — 조립 단계별 상태 전이 그래프 |
| `*.overrideController` | 부재별 모션 재정의용 Override Controller |

- 조립 애니메이션은 단계(Step)별로 클립을 분리하고 GameManager 가 순차 재생
- Leap Motion 망치질 제스처 인식 시 `Hammer_Strike.anim` 트리거
