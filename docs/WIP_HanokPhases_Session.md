# WIP — 한옥 페이즈/인터랙션 작업 정리 (이어하기용)

> 작성: 2026-05-31. 이 세션에서 한 작업 + 남은 작업 메모.
> ⚠️ 세션 끝에 **Unity MCP 연결이 끊김** → 마지막 "미장 브러쉬 튜닝"은 **씬에 미적용**(인스펙터 수동 or Unity 재연결 후 적용).

씬: `Assets/01.Scenes/Hanok_Scene_final.unity`

---

## 🔴 가장 먼저 — 남은 작업 (미적용)

### 미장(벽) 브러쉬 — "한 줄씩 3~4번이면 벽 전체가 칠해지게"
**의도**: "3~4번 치면 무조건 완료"가 아니라, **브러쉬가 충분히 커서 한 획이 벽 높이의 ~1/3을 덮는 두꺼운 띠 → 한 줄씩 3~4번 그으면 벽 전체가 꽉 차고, 그때(=거의 다 칠해질 때) 완료.**

- **코드는 적용됨**: `PaintManager.CreateDefaultBrushTexture()` → 원형→**속 꽉 찬 네모 브러쉬**(grain 제거). Unity 재컴파일 시 자동 반영.
- **인스펙터 값 미적용** (MCP 끊겨서 직접 못 바꿈). 아래를 **수동 설정** 필요:

| 오브젝트 → 컴포넌트 | 필드 | 현재(잘못됨) | 바꿀 값 |
|---|---|---|---|
| `WallBrush` → ModelBrushPainter | Brush Size | 0.06 | **0.15** (한 줄 ≈ 벽 높이 30% 띠) |
| `WallBrush` → ModelBrushPainter | Strength | 0.6 | **0.9** (진하게/솔리드) |
| `PaintableWall` → WallPlasterCompletion | Completion Ratio | **0.4(틀림)** | **0.85** (벽 거의 다 칠해져야 완료) |

- 원리: 반경 0.15 → 한 가로획 ≈ 30% 덮음 → 3~4줄 = 90~120% → 벽 전체 + 완료.
- `logProgress` ON → 플레이 중 콘솔 `[WallPlasterCompletion] progress=` 보며 튜닝:
  - 3~4줄로 **다 안 덮이면(가운데 빔)** → **Brush Size ↑** (0.15→0.18).
  - 3~4줄로 다 덮이는데 **완료가 안 되면** → **Completion Ratio ↓** (0.85→0.8).
- 네모 더 또렷하게: `PaintManager.CreateDefaultBrushTexture`의 `edge`(0.06) ↓.

---

## ✅ 이 세션에서 완료한 것

### A. 망치 → 손 부착 버튼 마이그레이션 + 연출
- **HammerToggleUI 중앙 버튼 제거**: 자식 `HammerToggleButton` SetActive(false), `LeapUIPinchSelector` 비활성. (씬 저장됨)
- **손 메뉴 버튼**(`Attachment Hand (Left)/…/Physical Hands Button`) `OnButtonPressed` → `HammerModeController.ToggleHammerMode` 연결.
- **`HammerButtonColorFeedback.cs`** (신규): 버튼 눌리면 Cube 노랑, 로그 `[HammerButton] PRESSED`.
- **토르 망치 Fly-In**: `HammerVisualFollower.cs` — 망치 ON 시 멀리서 회전하며 손으로 날아와 안착. 인스펙터 `enableFlyIn/flyInDuration/flyInSpinSpeed/flyInCameraOffset/flyInStartPoint` 등.
- `HammerModeController.cs`: `useToggleGuard`는 **테스트 위해 OFF** 해둠(원하면 다시 ON — 배치 맞을 때만 망치 허용). `FlashDisabledColor`에 비활성 GO `Invoke` 가드 추가.

### B. 카메라 전환 중 손 숨김
- **`HandHideDuringCameraBlend.cs`** (신규, Main Camera에 부착): CinemachineBrain.IsBlending 동안 `hideRoots`(=GhostHands, Attachment Hand Menu) 끔 → 전환 끝나면 복구. 모든 전환에 자동 적용.

### C. 기둥(Pillar) 길이 복원
- `PillarPhaseController.cs`: 망치 3타 확정 시 기둥 길이를 **원래(씬 세팅) 길이로 은근슬쩍 복원** (`revertToOriginalLengthOnLock`, `revertDuration`). 그래야 보아지가 딱 맞음.
- 망치 모드 중엔 길이 조절(HandleTwoHandScale) 멈춤 가드 추가.

### D. 보아지/조립 정렬 안전망
- **`AuthoredLayoutSnap.cs`** (신규, hanok_controller): 씬 시작 시 기둥·보아지 정답 TRS 저장 → 보아지 시퀀서 `onComplete` 시 복원. (단, 보아지는 BracketHammerStartController로 진행돼 onComplete가 안 터질 수 있음 — 보조 안전망)
- `BracketHammerStartController.cs`: 보아지 망치 삽입 곡선을 **Linear**(`tapInsertCurve`)로 → 매 타격 같은 양 (기존엔 처음 푹/나중 찔끔).
- **확인 결과**: 보아지/창방 등 자동 적층은 이미 씬 authored 위치로 안착 → 기둥 길이만 맞으면 딱 맞음.

### E. 기단(Floor) 인터랙션 전면 개편 — 넓이→높이(석축 단)
`FloorScaleController.cs`에 **tierMode** 추가:
- **양손 핀치 + 위/아래** → 단 쌓기/빼기. 잡으면 기단 살짝 하이라이트(`grabTintColor/Strength`).
- **빌드 중**: 위로 **노란 기단 복제본**이 쌓임(테트리스, `tierCopyColor/UpSpacing`).
- **망치 3타 확정**: 노란 복제본 제거 → **미리 세팅된 아래쪽 실제 단(기단(1)/(2)) 배치** (활성 `기단`=맨 위 고정, 한옥 위치 불변).
- **Nature 연동**: 쌓는 동안 Nature(물) 끔 → 확정 시 단수에 맞춘 Y로 켬 (`natureRoot`, `natureYDropPerTier=8.2`).
- 진행도 디버그 로그 `[Tier] ...` (logTransitions).
- 인스펙터: `tierObjects=[기단(1),기단(2)]`, `tierRaiseThresholds=[0.2,0.4]`, `tierPinchThreshold`, `requiredTier`.
- **기본 1단**: 기단(1)/(2)를 비활성으로 저장 (시작은 기단만).

### F. 페이즈 진행(advance) 연결 — 전수 감사 + 수정
끊겨 있던 곳 2군데 수정:
- **주두(⑧) → 소로**: `JuduPhaseController.onAllJuduComplete` → `ScenarioManager.AdvancePhase` 연결.
- **벽 미장 → 다음**: `WallPlasterCompletion.OnFadeFinished` → `AdvancePhase` 연결.
- **수막새 다음 버튼**: 수막새 페이즈 `activateOnEnter`에 `NextButton` 추가 (목재 때 꺼진 채라 안 보였음).
- 목재 다음 버튼: `NextButton wood.onClick` → `MaterialSelectController.OnNextPressed` 연결(+OnNextPressed public화).
- **나머지 18개 페이즈는 자체 코드/플래그로 정상 진행** 확인 완료.

---

## 🧪 재연결 후/플레이로 검증할 것
- [ ] 미장: 위 인스펙터 3값 적용 후 줄 3~4개로 꽉 차게 + 완료되는지
- [ ] 주두 끝 → 소로로 넘어가는지 (`→ Soro` 로그)
- [ ] 벽 미장 끝 → 다음으로 넘어가는지
- [ ] 수막새 옵션 선택 → 버튼 → 다음
- [ ] 기단: 양손 핀치(밝아짐) → 위로(노란 복제본) → 망치3타(아래 실제 단+물) 흐름
- [ ] 망치 버튼 → 토르 망치 날아오는지 (③기단/⑤기둥/⑧주두 페이즈)
- [ ] 카메라 전환 시 손 안 보이는지

## 📌 미정/선택 사항
- `HammerModeController.useToggleGuard` 운영에선 다시 ON 권장(현재 테스트용 OFF).
- 기단 단 임계값(0.2/0.4 m), 복제본 간격(8.2), Nature 낙폭(8.2) — 플레이로 튜닝.
- 완성(쇼케이스) 단계에서 기단 3단 보이게 하려면 별도 처리 필요(현재 기본 1단).

## 🔗 이 세션에서 바뀐 파일
- `Assets/02.Scripts/Interaction/FloorScaleController.cs` (대폭 — tierMode)
- `Assets/02.Scripts/Interaction/PillarPhaseController.cs`
- `Assets/02.Scripts/Interaction/HammerModeController.cs`
- `Assets/02.Scripts/HammerVisualFollower.cs`
- `Assets/02.Scripts/Interaction/HammerButtonColorFeedback.cs` (신규)
- `Assets/02.Scripts/Camera/HandHideDuringCameraBlend.cs` (신규)
- `Assets/02.Scripts/Managers/AuthoredLayoutSnap.cs` (신규)
- `Assets/02.Scripts/Interaction/BracketHammerStartController.cs`
- `Assets/02.Scripts/Managers/MaterialSelectController.cs`
- `Assets/09.Assets/PaintingSystemExport/Scripts/PaintManager.cs` (네모 브러쉬)

> 새 세션에서 이어가려면: 이 파일 읽기 → Unity 열고 Hanok_Scene_final → 위 "🔴 남은 작업"부터 → "🧪 검증" 순.
