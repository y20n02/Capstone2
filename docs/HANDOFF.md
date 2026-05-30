# Capstone2 한옥 빌딩 체험 — 작업 인계 문서

> 이 문서는 새 Claude Code 세션에서 작업을 이어갈 때 빠르게 컨텍스트를 잡기 위함.
> 최신 상태 확인: `git status`, `git log -20 --oneline`

---

## 🎯 프로젝트 개요

- **목적**: 박물관 전시용 한옥 빌딩 체험 (관람자가 한옥 한 채를 단계별로 완성)
- **운영 모드**: 단축 3~4분 / 풀 10분
- **23단계 시나리오** 정의: `~/.claude/projects/C--Users-User-Capstone2/memory/project_overview.md`
- **핵심 컨트롤러**: `ScenarioManager` (페이즈 순차 진행)

---

## 📊 현재 진행 상태 (마지막 작업 기준)

### ✅ 완료된 페이즈 (씬에서 동작 확인됨)

| 단계 | enum | 핵심 |
|---|---|---|
| ① Prologue | `Prologue` | 시네마틱 |
| ② Intro | `Intro` | 손 인식·로딩 |
| ③ Adaptation | `Adaptation` | 기단 |
| ④ MaterialSelect (목재) | `MaterialSelect` | VC_Pillar_Select + 목재 필터 + 37 receiver 실시간 적용 |
| ⑤ Floor | `Floor` | 기둥 망치질 |
| ⑥ Pillar | `Pillar` | 보아지 |
| ⑦ Bracket | `Bracket` | 창방 |
| ⑧ Roof | `Roof` | 주두 |
| ⑩ Soro | `Soro` | 소로 38 자동 + 장여+도리 32 지정순서 + VC_Soro 패닝 |
| ⑨/⑩ UpperFrame | `UpperFrame` | 동자주+종보+중도리 45개 + VC_UpperFrame 위→아래 패닝 |
| ⑫ Marudori | `Marudori` | 마루대공 8 적층 + 마루도리_4 진동 + 박수 판정 + 실패 시 자동망치 보정 |
| ⑬ Rafter | `Rafter` | 서까래 170 |
| ⑬ 보조 Cheoma | `Cheoma` | 추녀+처마 12 |
| ⑭ SumaksaeSelect | `SumaksaeSelect` | 수막새 필터, 187 receiver mesh+material 동시 |
| ⑮ TilePlace | `TilePlace` | Auto_Tile_hammer 6개 시퀀스, 껍데기 1~6 등장, VC_Tile_1→2 전환 |

### ⚠ 진행 중 / 부분 구현

| 단계 | 상태 | 남은 일 |
|---|---|---|
| **⑮ TilePlace** | 코드 OK | 합각지붕/용마루 추가 동반 등장 인스펙터 연결 (아래 상세) |
| ⑪ Nabijang | enum만 | 아트팀 연출 자산 대기 |
| ⑰ Wall (벽 미장) | TNTC 통합 동작 | 사운드, 완료→외벽 fade-in polish |
| ⑳ LayerBuild | 객체 있음 | 360 회전만 유지 |
| ㉑ BorrowedScenery | 객체 있음 | 동작 검증 |

### ❌ 미구현

| 단계 | 명세 |
|---|---|
| ⑨ 대들보 | **건너뛰기 결정** |
| ⑯ 마루기와 마감 | 자동 배치 (Cheoma/Rafter 패턴 재사용) |
| ⑱ 창호지 | 밀어 끼우기 → 바로 ⑳ |
| ⑲ 난간 | 자동 생성 (선택 UI 없음) |
| ㉒ 엔딩 | AI 영상 + 민화풍 2D |
| ㉓ 방명록 | 책 사인 |

---

## 🛠 핵심 컴포넌트 (위치)

| 컴포넌트 | 경로 | 역할 |
|---|---|---|
| `ScenarioManager` | `Assets/02.Scripts/Managers/ScenarioManager.cs` | 페이즈 enum + phases 배열 |
| `HanokLayerManager` | `Assets/02.Scripts/Managers/HanokLayerManager.cs` | 페이즈별 hanok_final 레이어 누적 공개 |
| `CameraManager` | `Assets/02.Scripts/Camera/CameraManager.cs` | Cinemachine VC priority로 전환 |
| `AutoStackAnimator` | `Assets/02.Scripts/AutoStackAnimator.cs` | 범용 자동 적층 (Soro, UpperFrame, Cheoma, Marudaegong 등 5곳에서 재사용) |
| `StackPhaseAdvancer` | `Assets/02.Scripts/Interaction/StackPhaseAdvancer.cs` | OnStackComplete → AdvancePhase 헬퍼 |
| `CameraPanDuringPhase` | `Assets/02.Scripts/Camera/CameraPanDuringPhase.cs` | 페이즈 진입 시 카메라 lerp |
| `MarudoriMiniGameController` | `Assets/02.Scripts/Interaction/MarudoriMiniGameController.cs` | ⑫ 미니게임 |
| `TileRoofPhaseController` | `Assets/02.Scripts/Interaction/TileRoofPhaseController.cs` | ⑮ 기와 배열 (per-step 축 override, vfx, additionalCovers) |
| `MaterialSelectController` | `Assets/02.Scripts/Managers/MaterialSelectController.cs` | 자재 선택 (`singleCategoryFilter`로 목재/수막새 분리) |
| `MaterialReceiver` | `Assets/02.Scripts/Interaction/MaterialReceiver.cs` | categoryKey="목재"/"수막새" 태그 컴포넌트 (목재 37개, 수막새 187개) |
| `WallPlasterPainter`, `WallPlasterToolFollower` | `Assets/02.Scripts/Interaction/` | ⑰ 벽 미장 (TNTC 통합) |

---

## 🔄 진행 중이던 작업 — ⑮ 추가 부재 동반 등장

`TileRoofPhaseController.TileStep`에 `additionalCovers : List<GameObject>` 필드 **방금 추가됨**.

### 인스펙터에서 해야 할 매핑

씬 → `TileRoofPhase` 선택 → `TileRoofPhaseController.Steps`:

```
Element 0 (hammer1 → 껍데기4)
  Additional Covers: [합각지붕2]

Element 1 (hammer2 → 껍데기5)
  Additional Covers: [용마루2]

Element 2 (hammer5 → 껍데기3, simultaneous)
  Additional Covers: []

Element 3 (hammer3 → 껍데기2, camera switch)
  Additional Covers: [합각지붕3, 용마루1]

Element 4 (hammer6 → 껍데기1, simultaneous)
  Additional Covers: []

Element 5 (hammer4 → 껍데기6, last)
  Additional Covers: [합각지붕1]
```

### 사전 작업
씬에서 **합각지붕1/2/3, 용마루1/2 SetActive(false)** 후 저장 (페이즈 시작 전 안 보이게).

### MCP 가능 시 자동 setup 코드 패턴

```csharp
var ctrl = GameObject.Find("TileRoofPhase").GetComponent<TileRoofPhaseController>();
ctrl.steps[0].additionalCovers = new List<GameObject>{ Find("합각지붕2") };
// ...
```

---

## 🎬 시나리오 phases 순서 (마지막 확인)

```
[0]  Prologue
[1]  Intro
[2]  Adaptation
[3]  MaterialSelect (목재)
[4]  Floor (기둥)
[5]  Pillar (보아지)
[6]  Bracket (창방)
[7]  Roof (주두)
[8]  Soro (소로+장여+도리)
[9]  UpperFrame (동자주+종보+중도리)
[10] Marudori (마루도리·상량식)
[11] Rafter (서까래)
[12] Cheoma (추녀+처마)
[13] SumaksaeSelect (수막새 문양 선택)
[14] TilePlace (기와 배열) ← 작업 중
[15] Wall (벽 미장)
[16] LayerBuild (한옥 완성·360)
[17] BorrowedScenery (차경)
```

---

## 🗂 enum 정수값 (직렬화 호환성 위해 고정)

```
Intro=0, Prologue=1, MaterialSelect=2, Adaptation=3, Floor=4, Pillar=5,
Bracket=6, Roof=7, LayerBuild=8, BorrowedScenery=9, (10·11 제거됨),
Review=12, Rafter=13, Wall=14, Daedulbo=15, Soro=16, Nabijang=17,
Marudori=18, TileSelect=19, TilePlace=20, MaruTile=21, Changhoji=22,
Nangan=23, Ending=24, UpperFrame=25, Cheoma=26, SumaksaeSelect=27
```

**제거됨**: SeasonTime(10), WindView(11) — 시나리오에서 빠짐.

---

## 🎥 카메라 매핑 (CameraManager.phaseCameraMap)

```
Intro/Prologue       → VC_Intro
MaterialSelect       → VC_Pillar_Select
Adaptation           → VC_Material (기단 기본)
Floor                → 사용자 세팅
Pillar               → 〃
Bracket              → VC_Changbang
Roof                 → VC_Eave_Work
Soro                 → VC_Soro (pan VC_Soro_Start → VC_Soro_End)
UpperFrame           → VC_UpperFrame (VC_UpperFrame_Start/End)
Marudori             → VC_Marudori (VC_Maru_Start/End)
Rafter               → VC_Rafter
Cheoma               → 미설정 (직전 카메라 유지)
SumaksaeSelect       → 미설정
TilePlace            → VC_ Tile_1 (시작) → VC_ Tile_2 (Step 3에서 전환)
Wall                 → VC_WallPlaster
BorrowedScenery      → VC_Assembly_Side
Review               → VC_Final_Orbit
```

---

## 🔧 자주 발생한 이슈 & 해결

1. **MCP UnityMCP 연결 끊김** — Unity 측에서 Register 다시 누르거나 Claude Code 세션 재시작
2. **CameraPanDuringPhase가 씬 시작 시점에 발동** — `triggerOnPhaseChange=true, triggerPhase=<해당 enum>` 으로 설정 (priority 방식 호환)
3. **HanokLayerManager 페이즈 매핑 enumValueIndex로 보면 어긋나 보임** — intValue 기준으로 봐야 정확함
4. **MaterialReceiver 자동 부착** — `Tools/Hanok/Tag Selected as 수막새/목재` 메뉴 또는 코드로 일괄
5. **Auto_hammer 회전축 어긋남** — 망치마다 로컬 축 다름. `TileStep.axisOverride` (월드 좌표) 사용
6. **AutoStackAnimator 이름 충돌** — 짧은 이름(예: "1_2") 검색 시 여러 underscore 변형이 있음. orderedNames에 `__1_2` `___1_2` 식으로 정확한 이름 전달

---

## 💾 메모리 파일 위치

- `~/.claude/projects/C--Users-User-Capstone2/memory/MEMORY.md` — 인덱스
- `~/.claude/projects/C--Users-User-Capstone2/memory/project_overview.md` — 23단계 시나리오 표
- `Capstone2/docs/LeapMotion_Setup.md` — 다른 PC에서 Leap 설정 가이드
- `Capstone2/docs/HANDOFF.md` — 이 문서

---

## 🧑‍💻 사용자 직접 처리 예정 (Claude 외)

| 항목 | 비고 |
|---|---|
| **꼬인 씬 간 연결 해결** | 페이즈 GameObject 간 참조/활성화 흐름 정리 |
| **망치 수정** | 망치 동작/감지 폴리시 |
| **미장 디테일** | 브러쉬 네모 모양으로, 크기 살짝 줄이기 / 반듯하게 세네 줄 그으면 완료 처리 |
| **기둥 수정** | PillarPhase 세부 동작 |
| **기단 수정** | 기단 단계 polish |
| **립모션 손 깨지는 현상** | 손 렌더링/추적 이슈 |

---

## ▶️ 새 세션에서 시작할 때

1. 이 문서 읽기
2. `git log --oneline -20` 으로 최근 변경 확인
3. UnityMCP 연결 상태 확인 (Unity Tools → MCP For Unity → Register)
4. 사용자에게 "어디까지 했는지" 묻거나 마지막 작업 (`TileStep.additionalCovers` 매핑) 이어서 진행
5. 다음 우선순위:
   1. ⑮ additionalCovers 인스펙터 연결 마무리
   2. ⑯ 마루기와 마감 자동 적층
   3. ⑱ 창호지 인터랙션
   4. ⑲ 난간 자동 생성
   5. ⑳/㉑ 카메라·차경 검증
   6. ㉒/㉓ 엔딩·방명록
