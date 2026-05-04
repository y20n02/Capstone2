# 한옥 체험 프로젝트 — 작업 진행 현황

> 최종 업데이트: 2026-05-03  
> Git 브랜치: `bbangsik` (개인 백업) / `minseo` (팀 공유 — 직접 푸시 금지)  
> 씬 파일: `Assets/01.Scenes/Hanok_Scene.unity`

---

## 1. 프로젝트 개요

립모션(Leap Motion) 손 인식을 활용하여 한옥 건축 과정을 체험하는 XR 인터랙티브 콘텐츠.  
총 **13개 Phase**로 이루어진 시나리오를 순서대로 진행하며, 각 단계마다 고유한 손 제스처 인터랙션과 시각 피드백을 제공한다.

---

## 2. 완성된 시스템

### 2-1. ScenarioManager (13 Phase 흐름 관리)

- `ScenarioPhase` enum: Intro(0) ~ Review(12)
- 키보드 디버그: `1~9`, `0`, `-`, `=`, `\` → Phase 직접 점프 / `Space` → 다음 Phase
- 각 Phase에 `activateOnEnter`, `deactivateOnEnter`, `onEnter`, `onExit` 이벤트 설정 가능
- `autoAdvanceAfterSeconds` — LayerBuild(Phase 8)는 4초 후 자동 전환

### 2-2. CameraManager + VirtualCameras (14개)

- Phase 전환 시 해당 Phase 카메라로 자동 스위칭
- 실제 건물 Bounds 중심 `(-110.24, 30.17, 19.38)` 기준으로 위치/각도 설정
- 에디터 버튼: `Tools > Hanok > Wire Phase Cameras` 로 재연결 가능

| 카메라 이름 | 담당 Phase |
|---|---|
| VC_Intro | Intro, Prologue |
| VC_Material | MaterialSelect, Adaptation |
| VC_Foundation_Top | Floor |
| VC_Pillar_Low | Pillar |
| VC_Assembly_Side | Bracket, SeasonTime |
| VC_Eave_Work | Roof |
| VC_Complete_Wide | LayerBuild |
| VC_ChaGyeong_Path | BorrowedScenery |
| VC_Wind_Dolly | WindView |
| VC_Final_Orbit | Review |
| Cam_Floor_Side | Floor — HeightSizing 단계 |
| Cam_Floor_Top | Floor — WidthSizing 단계 |
| Cam_Floor_Chusok | Floor — ChusokSummon 단계 |

### 2-3. HanokLayerManager (한옥 레이어 순차 공개)

- `hanok_final` 하위 오브젝트를 Phase별로 순차 활성화 (건축 누적 표현)
- Phase 진입 시 해당 레이어 표시, 이전 레이어 유지

| Phase | 공개 레이어 |
|---|---|
| Floor | 기단, 주초 |
| Pillar | 기둥 |
| Bracket | 보아지, 주두, 창방 |
| Roof | 지붕 관련 11개 |
| LayerBuild | 추가 6개 |
| BorrowedScenery | 바닥, 대청마루, 벽, 난간 |

---

## 3. Phase별 인터랙션 계획 및 구현 상태

### ✅ Phase 1 — Intro (손 인식 스캔)

| 항목 | 내용 |
|---|---|
| **인터랙션** | 손을 카메라 앞에 올리면 5초 카운트 후 자동 다음 Phase |
| **피드백** | 스캔 이펙트 On → 완료 시 이펙트 Off + Phase 전환 |
| **스크립트** | `IntroHandDetectTrigger.cs` |
| **구현 상태** | ✅ 코드 완성 |
| **남은 작업** | 씬 오브젝트에 컴포넌트 연결 확인 |

---

### ⬜ Phase 2 — Prologue (소개 UI)

| 항목 | 내용 |
|---|---|
| **인터랙션** | 자동 표시 (손 제스처 없음) |
| **피드백** | 한옥 프로젝트 소개 UI 등장 애니메이션 |
| **구현 상태** | ❌ UI 없음 |
| **남은 작업** | UI 제작 + ScenarioManager activateOnEnter 연결 |

---

### ⬜ Phase 3 — MaterialSelect (부자재/문양 선택)

| 항목 | 내용 |
|---|---|
| **인터랙션** | Pinch 제스처로 재료/문양 선택 |
| **피드백** | 선택 항목 하이라이트 → 확정 시 이펙트 |
| **구현 상태** | ❌ 없음 |
| **남은 작업** | MaterialSelectController 확장 또는 신규 제작 |

---

### ⬜ Phase 4 — Adaptation (조작 적응)

| 항목 | 내용 |
|---|---|
| **인터랙션** | Pinch / Drag / Scale 연습 |
| **피드백** | 성공 판정 시 시각적 피드백 |
| **구현 상태** | ❌ 없음 |
| **남은 작업** | 튜토리얼 인터랙션 설계 및 제작 |

---

### ⚠️ Phase 5 — Floor (기단 생성 + 주춧돌 소환)

**코드 완성, 씬 연결 미완성**

#### 인터랙션 Flow

```
Step 1. HeightSizing
  - 제스처: 양손 손바닥 위/아래 방향 유지 + 상하 이동
  - 효과: 기단 Y 스케일 실시간 조절
  - 피드백: 기단 색상 흰→노랑→초록 (목표 크기 근접도)
            Ghost 기단(반투명) 목표 크기 가이드 흰→초록

Step 2. PushDown (HeightSizing 확정)
  - 제스처: 양손 동시 아래로 밀기
  - 조건: 목표 크기 범위 안에 있어야 확정 가능
  - 피드백: Slam 연출 (기단 살짝 꺼졌다 올라옴 + FX)
            카메라 → Cam_Floor_Top 전환

Step 3. WidthSizing
  - 제스처: 양손 주먹(fist) → 벌리면 XZ 확대 / 양손 펼침(open) → 모으면 XZ 축소
  - 피드백: 기단 색상 흰→노랑→초록 (목표 크기 근접도)

Step 4. PushDown (WidthSizing 확정)
  - 제스처: 양손 동시 아래로 밀기
  - 피드백: Slam 연출 + 카메라 → Cam_Floor_Chusok 전환

Step 5. ChusokSummon (주춧돌 소환)
  - 주춧돌들이 배치 위치 위에 두둥실 호버링 (등장)
  - 제스처 ①: 합장 (양손 14cm 이내로 모으기) 0.45초 유지 → 충전 완료
              충전 중 주춧돌 진동 강도 증가, 발광
  - 제스처 ②: 충전 완료 후 양손 좌우로 빠르게 펼치기 → 소환!
  - 피드백: 주춧돌 낙하 캐스케이드 (순차 바운스 착지)
            카메라 자동 Phase 5(Pillar)로 전환
```

#### 남은 작업 (인스펙터 연결)

| 필드 | 필요한 오브젝트 | 상태 |
|---|---|---|
| `ghostAnchor` | 반투명 목표 기단 오브젝트 | ❌ 씬에 없음 |
| `chusokList[]` | 주춧돌 Transform 배열 | ❌ 미연결 |
| `guidePushDown` | "아래로 눌러요" UI | ❌ 없음 |
| `guideSummon` | "합장 후 펼치기" UI | ❌ 없음 |
| `slamFX` | 확정 파티클 이펙트 | ❌ 없음 |
| `floorAnchor` | 기단 오브젝트 Transform | 확인 필요 |
| `cameraManager` | CameraManager | 자동 탐색 |

---

### ⬜ Phase 6 — Pillar (기둥 배치)

| 항목 | 내용 |
|---|---|
| **인터랙션** | 기둥 위치로 손 가져다 놓기 → Pinch Snap |
| **피드백** | 기둥 하이라이트 → 착지 시 쿵 소리 + 진동 이펙트 |
| **구현 상태** | ❌ 없음 |
| **남은 작업** | PillarController 신규 제작 |

---

### ⬜ Phase 7 — Bracket (보아지 끼우기)

| 항목 | 내용 |
|---|---|
| **인터랙션** | 보아지 Pinch → 슬롯에 끼워 넣기 |
| **피드백** | 스냅 시 클릭감 + 색 변화 |
| **구현 상태** | ❌ 없음 |
| **남은 작업** | BracketController 신규 제작 |

---

### ⬜ Phase 8 — Roof (지붕 고정)

| 항목 | 내용 |
|---|---|
| **인터랙션** | 양손으로 지붕 눌러 고정 (PushDown 패턴 재활용) |
| **피드백** | 지붕 안착 Slam 연출 |
| **구현 상태** | ❌ 없음 |
| **남은 작업** | RoofController 신규 제작 (FloorController PushDown 로직 참조) |

---

### 🔶 Phase 9 — LayerBuild (레이어 빌드 자동 애니메이션)

| 항목 | 내용 |
|---|---|
| **인터랙션** | 없음 (자동, 4초) |
| **피드백** | 한옥 레이어 순차 등장 |
| **구현 상태** | 🔶 HanokLayerManager 있음, 연출 강화 가능 |
| **남은 작업** | 애니메이션 타이밍 및 이펙트 보강 (선택) |

---

### ⬜ Phase 10 — BorrowedScenery (차경 연출)

| 항목 | 내용 |
|---|---|
| **인터랙션** | 양손 밀기(Push)로 공간 진입 |
| **피드백** | 카메라 이동 or 페이드 전환 |
| **구현 상태** | ❌ 없음 |
| **남은 작업** | BorrowedSceneryController 신규 제작 |

---

### ⬜ Phase 11 — SeasonTime (사계절/낮밤 선택)

| 항목 | 내용 |
|---|---|
| **인터랙션** | 손 좌우 스와이프로 계절/시간대 선택 |
| **피드백** | 하늘 색상, 조명 실시간 변화 |
| **구현 상태** | ❌ 없음 |
| **남은 작업** | SeasonTimeController 신규 제작 |

---

### ⬜ Phase 12 — WindView (바람 시점)

| 항목 | 내용 |
|---|---|
| **인터랙션** | 자동 or 손 방향으로 바람 제어 |
| **피드백** | 나뭇잎/먼지 파티클 |
| **구현 상태** | ❌ 없음 |
| **남은 작업** | WindViewController 신규 제작 |

---

### ⬜ Phase 13 — Review (마무리)

| 항목 | 내용 |
|---|---|
| **인터랙션** | 자동 (VC_Final_Orbit 카메라로 완성 한옥 오빗) |
| **피드백** | 완성된 한옥 360도 회전 뷰 |
| **구현 상태** | 🔶 카메라만 있음 |
| **남은 작업** | Orbit 자동 회전 스크립트 또는 Cinemachine Path 연결 |

---

## 4. 작업 우선순위

```
1순위 ★★★  Phase 5 (Floor) 씬 연결
            → ghostAnchor 오브젝트 생성
            → chusokList, guidePushDown, guideSummon, slamFX 인스펙터 연결
            → 플레이 테스트로 전체 Flow 검증

2순위 ★★★  Phase 6 (Pillar) 인터랙션 제작
            → PillarController.cs 신규 작성
            → Pinch Snap 배치 로직

3순위 ★★   Phase 7 (Bracket) / Phase 8 (Roof)
            → BracketController, RoofController 제작
            → Roof는 FloorController PushDown 로직 재활용 가능

4순위 ★★   Phase 9 (LayerBuild) 연출 강화
            → 자동이라 구현 부담 낮음, 임팩트 큰 장면

5순위 ★    Phase 10~12 감성 연출 단계
            → BorrowedScenery, SeasonTime, WindView
```

---

## 5. Git 현황

| 브랜치 | 용도 | 최신 커밋 |
|---|---|---|
| `bbangsik` | 개인 백업 (**여기에만 push**) | `c0b87e7` 카메라 14개 위치/각도 최적화 |
| `minseo` | 팀 공유 (직접 push 금지) | `c88b0ce` 씬 복구 |

### 주요 커밋 히스토리

```
c0b87e7  카메라 14개 위치/각도 페이즈별 최적화
c88b0ce  씬 복구: 텍스처 머지 후 소실된 오브젝트 재건
903be48  Floor 페이즈 인터랙션 고도화 — Ghost + PushDown + Slam + 주춧돌 소환
ec90a32  카메라 시스템 + 레이어 매니저 + 씬 설정 완료
```

### ⚠️ Git 주의사항

- `minseo` 브랜치에 **절대 push 금지** — 팀원 민서 브랜치
- 작업 후에는 항상 `bbangsik` 브랜치에 커밋 + push
- 씬 저장 후 커밋할 것

---

## 6. 스크립트 파일 목록

| 파일 | 역할 | 상태 |
|---|---|---|
| `Managers/ScenarioManager.cs` | 13 Phase 흐름 제어 | ✅ 완성 |
| `Camera/CameraManager.cs` | Phase별 카메라 전환 | ✅ 완성 |
| `Managers/HanokLayerManager.cs` | 한옥 레이어 순차 공개 | ✅ 완성 |
| `Managers/FloorController.cs` | Phase 5 기단 + 주춧돌 인터랙션 | ✅ 코드 완성 / ⚠️ 씬 연결 필요 |
| `Interaction/IntroHandDetectTrigger.cs` | Phase 1 손 감지 스캔 | ✅ 완성 |
| `Editor/CameraAutoWire.cs` | 카메라 자동 연결 에디터 툴 | ✅ 완성 |
| `Interaction/HammerMotion.cs` | 망치질 제스처 (범용) | 🔶 레거시 (FloorController 불사용) |
| `Interaction/HandMenuActivator.cs` | 손목 메뉴 토글 | 🔶 미연결 상태 |
| `Interaction/BuildModule.cs` | 부재 배치 애니메이션 | 🔶 레거시 |

---

## 7. 씬 오브젝트 구조 (주요 항목)

```
Hanok_Scene
├── Main Camera (1)              ← CinemachineBrain 포함
├── ScenarioManager (1)          ← 13 Phase 설정
├── CameraManager (1)            ← phaseCameraMap 설정
├── HanokLayerManager            ← hanokRoot = hanok_final
├── VirtualCameras               ← 14개 VC 그룹
│   ├── VC_Intro
│   ├── VC_Foundation_Top
│   ├── ... (12개 더)
│   └── VC_Final_Orbit
├── Cam_Floor_Side (1)           ← Floor Phase 전용
├── Cam_Floor_Top (1)
├── Cam_Floor_Chusok
├── 4Phase_Floor (1)             ← FloorController 부착 (비활성)
│                                   ⚠️ 인스펙터 연결 미완
├── hanok_controller             ← pivot (-105.40, 0, 24.70)
│   └── hanok_final              ← 27개 레이어 자식
├── 한옥 짓는중_임시              ← 텍스처 입힌 완성 모델 (참조용)
├── Nature                       ← 자연 배경
├── Directional Light
└── Global Volume
```

---

*이 문서는 Claude와의 작업 내용을 바탕으로 자동 생성되었습니다.*
