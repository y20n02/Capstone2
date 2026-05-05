# Capstone2 작업일지
> Unity 6 (6000.2.6f2) · URP 17 · Ultraleap Physical Hands
> 작성일: 2026-05-04

---

## 목차

1. [프로젝트 구조 개요](#1-프로젝트-구조-개요)
2. [FeedbackManager 컴파일 에러 수정](#2-feedbackmanager-컴파일-에러-수정)
3. [FloorController NullReference 수정](#3-floorcontroller-nullreference-수정)
4. [MaterialReceiver 자동 적용 툴](#4-materialreceiver-자동-적용-툴)
5. [Leap Motion 인식 불가 원인 분석 및 수정](#5-leap-motion-인식-불가-원인-분석-및-수정)
6. [씬 구성 비교 (bbangsik vs 2차)](#6-씬-구성-비교-bbangsik-vs-2차)

---

## 1. 프로젝트 구조 개요

### 주요 씬
| 파일 | 설명 |
|------|------|
| `Hanok_Scene.unity` | 기준 씬 (chukbok 버전, MaterialReceiver 218개 설정됨) |
| `Hanok_Scene_bbangsik.unity` | Leap Motion 정상 동작 씬 |
| `Hanok_Scene_2차.unity` | 메인 개발 씬, 약 1,813,785 lines |

### 핵심 매니저 구조

```
ScenarioManager (1)          ← 13페이즈 중앙 컨트롤러, 15+ 스크립트 의존
HanokLayerManager            ← ScenarioManager 이벤트 구독자
HanokBuildManager            ← 빌드 페이즈별 인터랙션 권한 관리
FeedbackManager              ← 렌더러 색상 피드백 싱글턴
FloorController              ← Leap 손 감지 → 기단 스케일 조절
```

### Leap Motion 프리팹 구조

```
Main Camera (1)
└── Motionmanager
    └── Service Provider (Desktop)   ← guid: b9c7aaf0d314cb847a3b2a20e893f1b6
                                       fileID: 1906540273

Physical Hands Manager (1)           ← guid: 710c6a51e481b5a419c8c7a3eae1bada
└── HardContact
    └── HardContactParent

GhostHands                           ← guid: e7e358565e530214c97adba8c82fedc6
└── HandBinder (뼈대 바인딩)
```

---

## 2. FeedbackManager 컴파일 에러 수정

### 증상
```
CreateImpl can only be called from the main thread
  at FeedbackManager..cctor()
```

### 원인
`static readonly` 필드에서 `MaterialPropertyBlock` 생성 → static 생성자(`cctor`)에서 Unity 오브젝트 생성 불가

```csharp
// ❌ 수정 전 (line 152)
private static readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
```

### 수정
```csharp
// ✅ 수정 후
private static MaterialPropertyBlock _mpb;   // 선언만

void Awake()
{
    if (Instance != null && Instance != this) { Destroy(gameObject); return; }
    Instance = this;
    if (_mpb == null) _mpb = new MaterialPropertyBlock();  // 메인 스레드에서 초기화
}
```

### 파일
`Assets/02.Scripts/FeedbackManager.cs`

### 추가 조치
수정 후에도 에러가 지속될 경우 → `Library/ScriptAssemblies` 폴더 삭제 후 Unity 재시작 (강제 전체 재컴파일)

---

## 3. FloorController NullReference 수정

### 증상
```
NullReferenceException: Object reference not set to an instance of an object
  FloorController.Update() (at Assets/02.Scripts/Managers/FloorController.cs:273)
```

### 원인
`leapProvider.CurrentFrame`이 null일 때 `frame.Hands`에 접근

### 수정
```csharp
// ✅ Update() 내부, foreach 직전에 추가
var frame = leapProvider.CurrentFrame;
if (frame == null) return;   // ← 추가된 null 체크

foreach (var h in frame.Hands)
{
    // ...
}
```

### 파일
`Assets/02.Scripts/Managers/FloorController.cs`

---

## 4. MaterialReceiver 자동 적용 툴

### 배경
`Hanok_Scene.unity`의 `hanok_final (1)` 하위에 218개의 `MaterialReceiver` 컴포넌트가 씬 오버라이드로 설정되어 있음.
이를 `hanok_final` (메인)에도 동일하게 적용하기 위해 Editor 툴 작성.

### 구성
- **목재 38개**: 한국어 이름 부재 (기둥, 보, 도리, 서까래 등)
- **수막새 180개**: `MeshXXXX` 패턴 지붕 타일
  - 범위: 587–742, 965, 1380–1428, 1704–1844, 2198–2662, 3783–4054

### 생성 파일
`Assets/02.Scripts/Editor/HanokMaterialReceiverApplier.cs`

### 사용법
1. Hierarchy에서 `hanok_final` 선택
2. 메뉴: `Tools → Hanok → Apply MaterialReceiver to Selected hanok_final`
3. Console에서 적용 완료 로그 확인

### 목재 부재 목록 (38개)
```
기단_상, 기단_하, 누하주, 두공_상, 두공_중, 두공_하,
대들보, 대들보_단부, 덧서까래, 도리_외, 도리_중, 도리_중_단부,
마루_대들보, 마루_보, 마루_보_단부, 방풍판, 방풍판_단부,
부연, 서까래, 선자연, 추녀, 추녀_단부, 평고대_외, 평고대_중,
충량, 충량_단부, 평주, 중주, 창방, 창방_단부,
제공_상, 제공_중, 제공_하, 소로, 첨차_외, 첨차_중,
화반, 화반_단부
```

---

## 5. Leap Motion 인식 불가 원인 분석 및 수정

### 증상
- `Hanok_Scene_bbangsik.unity`: Leap Motion 정상 인식
- `Hanok_Scene_2차.unity`: Play 약 15초 후 Ultraleap Hand Tracking Service 자체가 크래시
  - Ultraleap Control Panel: "Hand Tracking Stopped" 알림 표시
  - Console: `Leap Service not connected; attempting to reconnect for try X/5...`

### 분석 방법
두 씬 YAML 파일을 grep으로 비교:
- 전체 규모: bbangsik(94 MonoBehaviour) vs 2차(652 MonoBehaviour)
- Leap 관련 오브젝트 설정값 비교
- `m_RemovedGameObjects` 오버라이드 비교
- `leapProvider` 참조값 비교

---

### 발견된 문제 3가지

#### 🔴 문제 1: GhostHands 프리팹 자식 GO 삭제 (가장 치명적)

**위치**: `Hanok_Scene_2차.unity` line 384887

```yaml
# ❌ 수정 전
m_RemovedGameObjects:
- {fileID: 7780187846446140012, guid: e7e358565e530214c97adba8c82fedc6, type: 3}
```

`fileID: 7780187846446140012`는 `GhostHands.prefab` 내부의 HandBinder 뼈대 노드.
이 GO가 씬 오버라이드로 삭제되면서 HandBinder의 `DefaultHandPose` 리스트 참조가 null이 됨.
런타임에 Ultraleap native interop 레이어에서 null 접근 → 서비스 크래시.

**수정**:
```yaml
# ✅ 수정 후
m_RemovedGameObjects: []
```

#### 🔴 문제 2-3: leapProvider 참조 null (3개)

| 스크립트 | 위치 | 상태 |
|---------|------|------|
| `LeapUIPinchSelector` | line 748545 | `{fileID: 0}` → null |
| `LeapUIPinchSelector` | line 960932 | `{fileID: 0}` → null |
| `MaterialOptionSphere` | line 1070949 | `{fileID: 0}` → null |

첫 `Update()` 호출 시 `leapProvider.CurrentFrame`에서 NullReferenceException.

**수정**: 전부 `{fileID: 1906540273}` (Service Provider Desktop)으로 연결

---

### 수정된 씬 파일
`Assets/01.Scenes/Hanok_Scene_2차.unity`

### 수정 확인
```
leapProvider: {fileID: 0}  → 0개 (전부 수정)
7780187846446140012 삭제 오버라이드 → 제거됨
전체 leapProvider 참조 7개 모두 {fileID: 1906540273}
```

---

## 6. 씬 구성 비교 (bbangsik vs 2차)

| 항목 | bbangsik (정상) | 2차 (수정 후) |
|------|----------------|--------------|
| GameObject 수 | 19,848 | 49,476 |
| PrefabInstance 수 | 58,897 | 147,316 |
| MonoBehaviour 수 | 94 | 652 |
| 루트 GO 수 | 21 | 31 |
| 카메라 수 | 3 | 4 (`art_Camera` 추가) |
| 물 에셋 | `WaterBlock_50m` | `StylizedWater_Desktop` |
| GhostHands RemovedGO | `[]` (정상) | `[]` (수정됨) |
| null leapProvider | 0개 | 0개 (수정됨) |

### 2차 씬에만 있는 주요 오브젝트
- `HammerVisualFollower` (루트 GO, Leap 인터랙션)
- `LeapPinchCursor` (LeapUIPinchSelector UI)
- `2Phase_material` (재료 선택 UI)
- `6Phase_roof` (지붕 조립)
- `Hammer`, `art_Camera`
- `hanok_bbang`, `hanok_chuk`, `hanok_final`, `hanok_mirror` (모델 4개)
- `에셋_기단`, `창호지`, `라이팅`

### 알려진 경고 (수정 불필요)
```
The project currently uses the compatibility mode where the Render Graph API is disabled.
→ StylizedWater_Desktop이 Unity 6 Render Graph 미지원 (런타임에 영향 없음)
```

---

## 기타 참고

### ScenarioManager 의존 스크립트 (삭제 불가)
`ScenarioManager`는 다음 15+ 스크립트가 `ScenarioManager.Instance`를 직접 참조:
`IntroHandDetectTrigger`, `FloorController`, `PillarPhaseController`, `PillarController`, `RoofController`, `HanokLayerManager`, `CameraManager`, `PhaseTransitionFX`, `GestureGuideUI`, `HandInteractionManager` 등

→ `HanokLayerManager`는 ScenarioManager의 대체가 아닌 **이벤트 구독자**

### LeapProviderResolver 사용법
```csharp
// 씬 내 LeapProvider 자동 탐색 유틸
leapProvider = LeapProviderResolver.Find();
if (leapProvider == null)
    Debug.LogWarning("LeapProvider를 찾지 못했습니다.");
```

### BuildPhase 순서
```csharp
Intro → MaterialSelect → FoundationSetup → PillarPlace → PillarFix → RoofAssemble → Appreciation
```
