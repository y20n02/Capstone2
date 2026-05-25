# 차경(借景) 인터랙션 가이드 — v2

한옥 창문을 통한 차경 미학. 선비가 옆에 둔 산수화를 발견 → 들고 → 창문에 맞춰 → 그림이 풍경이 됨.

## 스토리텔링 (당위성)

체험자는 한옥 마루에 앉은 선비의 시점. 화면 우하단 **마루 위에 비스듬히 놓인 산수화 한 폭**을 발견한다. 그림에는 산이 그려져 있고, 창 너머에도 비슷한 산이 보인다. 자연스러운 호기심에 그림을 들어 창과 비교해보고 싶어진다. 손을 뻗어 그림을 집어 들고 창문에 정확히 맞추는 순간 — **그림은 더 이상 그림이 아니라 그 자체로 풍경이 된다**. 빛이 그림에서 사방으로 폭발하며, 카메라는 창틀 안으로 빨려들어가고, 풍경의 모든 오브젝트가 햇살이 비치듯 차례차례 깨어난다.

> "한옥의 창은 그림이요, 그림이 곧 풍경이라"

## 빠른 시작

1. Unity에서 `Assets/01.Scenes/custom.unity` 열기
2. **Play 버튼** 클릭
3. (자동, 0.8초) 마음 가다듬는 시간
4. (자동) 그림이 마법 빛 입자와 함께 페이드인 — 마루 위에 비스듬히 놓인 산수화
5. (자동) 손이 가까이 가지 않아도 그림이 살짝 호흡 (잡아주세요 신호)
6. **마우스를 그림 위로 가져가서 좌클릭 누름** → 그림이 깨어나며 빛 펄스 + 손에 들림
7. **마우스 위/창문 쪽으로 이동** → 그림이 부드럽게 들어 올라가며 따라옴
8. 정렬에 가까워질수록:
   - 그림 후광이 푸른빛 → 골드빛
   - 창문에 표시된 가이드 윤곽선이 강해짐
9. **창문에 정확히 맞추고 0.5초 유지** → 화면 플래시 + Genesis Burst (사방으로 빛 폭발)
10. 카메라 줌인 (FOV 60° → 32°) — 창틀이 보일랑말랑
11. 풍경 오브젝트들이 카메라 가까운 순서로 햇살과 함께 등장 (scale-pop + 빛)
12. 카메라가 미세하게 호흡 — 정적이지 않은 살아있는 풍경

## 인터랙션 흐름

```
PaintingShown
  └─ FadingIn (1.2s)
  └─ AwaitingGrab    ← 그림이 작게 떠있음, 사용자 손/마우스 대기
       ↓ 잡기 트리거
  └─ Held            ← 그림이 손 정면 60cm로 점프, 손 따라 이동
       ↓ 화면에서 창 위치에 도달
  └─ SnapAligning    ← 골드 펄스 0.5초 유지
       ↓
  └─ Snapped         ← 화면 플래시 ⚡
       ↓
  └─ Transitioning   ← 카메라 줌인 1.5초 (FOV 60° → 28°)
                     ← 그림 페이드아웃 (살짝 확대되며 흡수)
                     ← 풍경 오브젝트들이 카메라 가까운 순서로 scale-pop 등장
  └─ Done            ← 차경 완성, 줌인 유지
```

## 인터랙션 디테일 (구현된 효과)

### 그림 발견 단계 (AwaitingGrab)
- 그림이 마루 위에 비스듬히(-15°, -12°) 놓인 채로 등장
- 마법 빛 입자 16개가 외곽에서 그림 중심으로 모이며 그림 형성 (1.4초)
- 사용자 손이 없을 땐 미세 호흡 (Sin idleBobAmplitude)
- 손이 가까이 갈수록:
  - 그림이 부드럽게 떠오름 (최대 8cm)
  - 후광이 푸른빛 → 골드빛 lerp
  - 회전이 마루 비스듬 → 정면 향함 lerp
  - 손이 매우 가까우면 (proximity > 0.6) 그림이 손 쪽으로 살짝 끌려옴

### 잡힘 단계 (Held)
- 잡힌 순간 황금빛 펄스 사방으로 (GrabLightPulse, 10 spheres)
- 그림이 탄성 진동 (1.15x → 0.92x → 1.0x, GrabPopFx)
- 잡힘 직후 0.7초 동안 손→카메라 정면 거리가 0.05→0.23m로 증가 (들어 올리는 효과)
- 손 이동에 따라 부드럽게 따라옴 (positionSmoothing 0.18)
- 그림 회전이 카메라 정면을 향해 lerp

### 정렬 단계 (Held → SnapAligning)
- 손이 창문 위치에 가까울수록:
  - 후광 푸른빛 → 골드빛 lerp + 펄스 빨라짐
  - 창문의 SnapGuide 윤곽선 알파 강해짐
- 정렬 정확히 (viewport 7% 이내) → SnapAligning 상태
  - 후광 빠른 골드 펄스 (haloPulseSpeed × 2.5)
  - SnapGuide 빠른 펄스
  - 0.5초 유지 → 스냅

### 스냅 + 전환 (Snapped → Transitioning)
- 흰색 화면 플래시 (0.5초, alpha 0.45)
- 0.1초 후 카메라 줌인 시작 (FOV 60° → 32°, 1.8초)
- Genesis Burst — 그림 위치에서 24개 황금 sphere 사방 폭발 (1.8초)
- 그림 페이드아웃 (1.0초) — 스케일 1.08x로 확대되며 흡수
- 풍경 오브젝트들이 카메라 가까운 순서로:
  - 각 위치에 18-sphere 빛 burst (햇살)
  - SetActive + transparent material swap
  - Alpha 페이드인 (0.8초, EaseOutQuart)
  - Scale 0.7 → 1.08 → 1.0 bounce (EaseOutBack)
  - 0.18초 간격으로 다음 오브젝트

### 차경 완성 (Done)
- 카메라 호흡 영구 (FOV ±0.5°, 6초 주기)
- 미세 yaw 좌우 panning (±0.8°, 10초 주기)
- 미세 pitch 진동 (±0.3°, 7초 주기)
- 줌인 유지 (창틀 보일랑말랑 정도)

## 입력 방법

### 마우스 (사용자 직접 테스트)
- **마우스 위치** → 카메라 정면 가상 손 위치
- **좌클릭 누름** → 주먹 (grab strength 1.0)
- **좌클릭 뗌** → 손 펼침 (grab strength 0.0)
- **우클릭** → 손 트래킹 활성/비활성 토글

### Claude/스크립트 자동 테스트
- `MouseHandInput.useSimulatedInput = true`
- `MouseHandInput.simulatedWorldPos` 직접 set
- `MouseHandInput.simulatedGrab` 직접 set
- 사용자 마우스 입력 무시됨

### 립모션 (실제 체험)
- **손을 카메라 정면 50cm 이내** 가져가기
- **주먹 쥐기** (grab strength ≥ 0.6) → 그림 잡힘
- 잡힌 후 손을 움직이면 그림이 따라옴
- 손을 위로 천천히 올려 그림을 창문 가운데로
- 정렬되면 0.5초 유지 → 자동 스냅

### 입력 전환
- `HandInputManager` GameObject 선택 → Inspector에서:
  - `MouseHandInput.active = true` → 마우스 모드
  - `MouseHandInput.active = false` → Leap 모드 자동 전환

## 디버그 / 단독 테스트

각 컴포넌트 Inspector 헤더의 **⋮ 메뉴**:

| 컴포넌트 | 메뉴 | 동작 |
|---|---|---|
| `BorrowedSceneryController` | Start Scene | 그림 페이드인 시작 |
| `BorrowedSceneryController` | Skip to Reveal | 그림 무시, 풍경만 즉시 등장 |
| `BorrowedSceneryController` | Reset State | 모든 상태 리셋 |
| `PaintingFrame` | Debug: Force Snap | **즉시 스냅 → 전체 후속 시퀀스** (가장 강력) |
| `SceneryRevealSequence` | Trigger Reveal | 풍경만 강제 등장 |
| `SceneryRevealSequence` | Force All Active | 풍경 다 켜기 (애니메이션 없이) |

### 키보드 디버그 (ScenarioManager 사용 시)
- `0` 키 → Phase 9 (BorrowedScenery)로 직접 점프

## 핵심 파라미터 (Inspector에서 조정)

### PaintingFrame_Summer
| 항목 | 값 | 의미 |
|---|---|---|
| `paintingDistanceFromHand` | 0.6m | 잡힌 그림이 손에서 떨어진 거리 |
| `positionSmoothing` | 0.3 | 손 따라옴 부드러움 (낮을수록 부드러움) |
| `viewportSnapRadius` | 0.08 | 정렬 임계 (화면 8%) — 빡빡하게 하려면 0.05, 헐겁게 하려면 0.12 |
| `snapHoldTime` | 0.5s | 정렬 유지 시간 |
| `grabStrengthThreshold` | 0.6 | 잡기 시작 grab 강도 |
| `cameraSpaceGrabReach` | 0.5m | 카메라 정면 z 거리 이내 손만 잡기 가능 |

### BorrowedSceneryController
| 항목 | 값 | 의미 |
|---|---|---|
| `zoomTargetFov` | 28° | 줌인 후 FOV (작을수록 강한 줌) |
| `zoomDuration` | 1.5s | 줌인 시간 |
| `zoomReturnDuration` | 0s | 0=줌 유지, >0=원래 FOV로 복귀 |
| `flashAlpha` | 0.55 | 스냅 플래시 강도 |
| `postSnapHold` | 0.3s | 스냅 후 전환 시작까지 대기 |

### SceneryRevealSequence
| 항목 | 값 | 의미 |
|---|---|---|
| `autoSortByCameraDistance` | true | 카메라 거리 자동 정렬 |
| `revealFarthestFirst` | true | true=원경→근경, false=근경→원경 |
| `fadeDuration` | 0.8s | 각 풍경 페이드 시간 |
| `delayBetween` | 0.18s | 풍경 간 등장 간격 |
| `popOvershoot` | 1.08 | 등장 시 오버슈트 (스프링 강도) |

## 씬 구조

```
custom.unity
├── art_Camera (활성)
│   └── XR Leap Provider Manager
│       ├── GhostHands (활성, 단 mesh 위치 문제)
│       ├── Service Provider (Desktop) (LeapServiceProvider)
│       └── Capsule Hands (비활성)
├── HANOK_INTERIOR (활성, 한옥 인테리어)
├── plane_sky / plane_mountain / plane_tree (활성, 멀리 평면)
├── PaintingFrame_Summer (그림 Quad)
│   └── Halo (자식, 후광)
├── PaintingSnapTarget (창문 정확한 위치/회전)
├── HandInputManager
│   ├── MouseHandInput
│   ├── LeapHandInput
│   └── LeapHandMarker (sphere 손 시각화)
├── BorrowedSceneryManager
│   ├── BorrowedSceneryController
│   └── SceneryRevealSequence (풍경 오브젝트 배열)
└── (풍경 오브젝트들 — OnEnable에서 자동 비활성)
    ├── 옆창 나무들_side
    ├── 창 바로 앞 나무들
    ├── 돌담 앞 나무들
    ├── 돌담 앞 물체들
    ├── 돌담
    └── 돌담 뒤 나무들
```

## 핵심 스크립트

```
Assets/02.Scripts/
├── Interaction/
│   ├── HandInputSource.cs         — IHandInputSource 인터페이스 + HandInputData 구조체
│   ├── MouseHandInput.cs          — 마우스로 손 위치/grab 시뮬레이션
│   ├── LeapHandInput.cs           — Ultraleap LeapProvider 어댑터
│   ├── PaintingFrame.cs           — 그림 자체 (잡기/이동/스냅 감지)
│   └── LeapHandMarker.cs          — 손 위치 sphere 마커 (디버그용)
├── Managers/
│   ├── BorrowedSceneryController.cs  — 오케스트레이터 (페이드인 → 잡기 → 스냅 → 줌인 → 풍경)
│   └── SceneryRevealSequence.cs      — 풍경 순차 등장 (scale-pop + 빛 burst)
└── Editor/
    └── BorrowedScenerySetup.cs    — Tools 메뉴 자동 셋업
```

## 알려진 이슈 / 향후 개선

- **GhostHands prefab 자체의 손 mesh가 broken** (bone 위치 Z=41m 잘못 매핑) — LeapHandMarker의 sphere 마커로 대체 사용 중
- 빛 파티클은 lightParticlePrefab 미설정 시 자체 sphere burst 자동 생성. 시간 되면 Particle System prefab 만들어서 더 화려하게 가능
- 한옥 씬 단위가 큼 (HANOK_INTERIOR scale 3349x4022) — 그림/SnapTarget은 그에 비례 작게 셋업됨
- 풍경 머티리얼이 URP Lit이 아닐 경우 transparent fade가 작동 안 할 수 있음 (그땐 즉시 SetActive(true) fallback)

## 자동 셋업 메뉴 (필요 시)

`Tools > Borrowed Scenery > ...`
- **Setup Scene Objects** — 그림/SnapTarget/Manager GameObject 자동 생성
- **Setup Leap Motion in Scene** — XR Leap Provider Manager prefab 자동 부착 + 데스크탑 모드
- **Configure Leap Motion (Desktop Mode)** — 기존 LeapXRServiceProvider 데스크탑 모드로 재설정
- **Configure For Big-Scale Scene** — 큰 단위 씬용 PaintingFrame 자동 조정
