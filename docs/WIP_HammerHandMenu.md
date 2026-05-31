# WIP — 망치 토글을 Ultraleap Hand-attached Button으로 마이그레이션

> 다른 창/세션에서 이어가기 위한 현재 상태 메모.
>
> **✅ 2026-05-30 핵심 작업 완료 (Claude + Unity MCP로 자동 처리, 씬 저장됨).**
> 아래 "완료된 작업" 참조. 남은 것은 (a) 플레이 모드 실기 테스트, (b) 페이즈 게이팅 여부 결정 1건.

---

## 🎯 목표

기존 화면 중앙에 떠있던 망치 ON/OFF 버튼(HammerToggleUI)을 **손에 떠다니는 Physical Hands Button** 으로 교체.

레퍼런스: Ultraleap 샘플의 손바닥 옆 떠다니는 큐브 버튼 패턴 (Day/Night, Wireframe 등).

---

## 📍 현재까지 진행한 것

씬 (Hanok_Scene_final) Hierarchy에 이미 만들어져 있음:

```
Attachment Hand Menu
└ Attachment Hand (Left)
   └ Palm
      └ Palm UI Pivot
         └ Palm UI
            └ Buttons Panel
               ├ Panel BG
               ├ Physical Hands But... (여러 개)
               └ Cube UI Slider Panel
└ Attachment Hand (Right) ...
```

- AttachmentHands 컴포넌트로 손에 부착됨 ✓
- Physical Hands Button (Toggle) 인스턴스 배치 완료 ✓
- 인스펙터에 `PhysicalHandsButton` 컴포넌트 보임 (Button Type: Standard, Which Hand Can Activate: BOTH)

---

## ✅ 완료된 작업 (2026-05-30, MCP 자동 처리 + 씬 저장 검증)

설계 판단: **HammerToggleUI를 ScenarioManager 페이즈에서 제거하지 않았다.** 대신 중앙 버튼
*비주얼만* 영구 숨김 처리. 이유 — `HammerModeController` 컴포넌트가 HammerToggleUI에
얹혀 있고, ScenarioManager가 이 GO를 망치 페이즈(③기단/⑤기둥/⑧주두)에서만 SetActive(true)
하므로, 이 per-phase 토글이 곧 "망치 기능을 망치 페이즈에만 켜는 게이팅" 역할을 한다.
페이즈 리스트에서 빼버리면 이 게이팅이 사라지고, 7개 페이즈의 중첩 배열을 손대는 리스크도 크다.

| # | 변경 | 대상 | 결과 |
|---|---|---|---|
| 1 | 중앙 버튼 비주얼 끄기 | `HammerToggleUI/HammerToggleButton` (자식) `SetActive(false)` | ✅ 부모가 페이즈로 켜져도 자식은 독립적으로 꺼져 있어 **중앙 버튼 영구 비표시** |
| 2 | 옛 중앙 핀치 입력 끄기 | `HammerToggleUI`의 `LeapUIPinchSelector.enabled = false` | ✅ 컴포넌트 enabled는 GO 재활성과 무관하게 유지 |
| 3 | 손 버튼 이벤트 연결 | `Attachment Hand (Left) → … → Buttons Panel → Physical Hands Button`의 `OnButtonPressed` → `HammerModeController.ToggleHammerMode()` (RuntimeOnly) | ✅ 영속 리스너 1개, 빈 리스너 1개는 제거 |

검증(`execute_code`로 저장 후 디스크 상태 재확인):
- `OnButtonPressed count=1` → `HammerToggleUI/HammerModeController.ToggleHammerMode (RuntimeOnly)`
- `LeapUIPinchSelector.enabled=False`, `HammerToggleButton.activeSelf=False`
- 씬 `isDirty=false` (Hanok_Scene_final 저장 완료)
- 씬 인스턴스는 **`Assets/09.Assets/Attachment Hand Menu.prefab`(가변 사본)** 에 연결됨 →
  콘솔의 "Saving Prefab to immutable folder" 에러는 이전 수동 작업의 stale 메시지(무관).

> 연결한 버튼은 **두 개 중 위쪽(`Physical Hands Button`, localY≈0.0036)**. 아래쪽
> `Physical Hands Button (1)`은 비워둠. 다른 버튼을 쓰고 싶으면 바꿔도 됨.

---

## ⚠️ 페이즈 게이팅 — 가드 제거(되돌림), 버튼은 어느 페이즈서나 동작

처음엔 `ToggleHammerMode()`에 `if (!isActiveAndEnabled) return;` 가드를 넣었으나, 이게
**비망치 페이즈에서 테스트 시 "버튼 눌러도 망치 안 생김"** 의 원인이 됨(컨트롤러가 그 페이즈에서
비활성이라 가드가 막음). 사용자 피드백으로 **가드 제거** → 어느 페이즈서나 버튼이 망치를 토글.
대신 `FlashDisabledColor` 안에만 `if (!isActiveAndEnabled) return;`를 두어 비활성 GO `Invoke`
예외만 국소적으로 막음.

남은 게이팅 수단(여전히 유효):
- **canToggle 가드** — 기단(Floor)/기둥(Pillar) 페이즈에선 배치가 맞아야(와이어 초록) 토글 허용.
  배치 틀리면(빨강) 누르면 `토글 거부됨 (canToggle=false)` 로그 + 무반응. (의도된 동작)
- stray hammer가 신경쓰이면 추후 **손 버튼 GameObject 자체를 ScenarioManager로 페이즈 켜고 끄기**.

---

## ✨ 버튼 색 피드백 (사용자 요청)

`Assets/02.Scripts/Interaction/HammerButtonColorFeedback.cs` (신규) — 망치 버튼(-21334)에 부착.
런타임에 `OnButtonPressed/UnPressed` 자동 구독 → 눌리면 Cube가 `pressedColor`(기본 노랑)로,
떼면 원래 색으로(0.12s 후) 복귀. URP `_BaseColor`/Built-in `_Color` 둘 다 대응. 콘솔에
`[HammerButton] PRESSED` 로그도 출력(버튼이 실제로 눌렸는지 진단용).

진단 흐름(Cube 누르며 콘솔 보기):
1. Cube 노래짐 + `[HammerButton] PRESSED` → 버튼 정상 인식.
2. `ToggleHammerMode() 호출됨` → 이벤트 연결 정상.
3a. `Hammer mode ON` → 토글 성공. 망치 안 보이면 → 오른손 트래킹/ fly-in 문제.
3b. `토글 거부됨 (canToggle=false)` → 기단/기둥서 배치 안 맞음(정상 가드).
4. 색도 로그도 없음 → 버튼이 물리적으로 안 눌림(손 접촉/콜라이더).

---

## ✨ 추가 연출 — "토르 망치" Fly-In (사용자 요청)

망치 모드 ON 시 망치가 **멀리서 회전하며 손으로 날아와 안착**(Mjolnir 느낌) 후 기존 Follow로 인계.
`Assets/02.Scripts/HammerVisualFollower.cs`에 통합(인트로 종료 후 동작은 원래와 동일).

인스펙터 튜닝 필드 (Hammer/HammerVisualFollower, 모두 기본값으로 즉시 동작):
| 필드 | 기본 | 의미 |
|---|---|---|
| `enableFlyIn` | true | 연출 on/off |
| `flyInDuration` | 0.7 | 날아오는 시간(초) |
| `flyInStartPoint` | (없음) | 지정 시 그 Transform에서 출발(카메라/오프셋 무시) |
| `flyInFromCamera` | true | 카메라 정면 먼 곳에서 출발 |
| `flyInCameraOffset` | (0.4, 0.5, 3.5) | 카메라 로컬 출발 위치(좌우/상하/정면 m) |
| `flyInWorldOffset` | (0, 2.5, 0) | 카메라 미사용 시 손 기준 출발 오프셋 |
| `flyInSpinSpeed` | 1080 | 날아오는 동안 회전 속도(도/초) |
| `flyInPosEase` | EaseInOut | 위치 가속 곡선 |
| `flyInAlignStart` | 0.65 | 마지막 35% 구간서 손 자세로 정렬 시작 |

작동 원리: `OnEnable`에서 인트로 시작 → 손이 처음 잡히는 프레임에 출발점/타이머 확정 →
출발점→실시간 손 위치로 호밍하며 월드축 회전 → `flyInAlignStart`부터 손 자세로 Slerp 정렬 →
`flyInDuration` 경과 시 일반 `Follow()`로 인계. (targetHand=Right, requireGrab=false 그대로)

---

## (선택) 다른 버튼도 라벨/이벤트 부여

같은 패턴 그대로:
- Day/Night, Wireframe 같은 버튼은 `Physical Hands Button (1)` 또는 형제로 더 두고 각자
  `OnButtonPressed`에 다른 메서드 연결.
- 라벨은 자식으로 World Space Canvas + TextMeshPro 추가하거나 기존 Text 수정.

---

## ⚠️ 주의 / 자주 발생한 이슈

- **Package 폴더 prefab 직접 수정 불가** → 씬에 인스턴스로 가져오거나, Assets 폴더로 복사한 뒤 수정
  - 에러: `ArgumentException: Saving Prefab to immutable folder is not allowed`
- Buttons Panel 안에 버튼이 여러 개 보이는데 어느 게 망치용인지 **인스펙터에서 Pressable Object 확인** 또는 위치/색상으로 구별

---

## 🔗 관련 코드

| 파일 | 역할 |
|---|---|
| `Assets/02.Scripts/Interaction/HammerModeController.cs` | `public void ToggleHammerMode()` — 버튼 OnPress가 호출할 메서드. 코드 변경 불필요 |
| `Packages/com.ultraleap.tracking/.../PhysicalHandsButton.cs` | 손에 닿으면 눌리는 버튼 로직 (Ultraleap 제공) |
| `Packages/com.ultraleap.tracking/.../AttachmentHand.cs` | 손의 특정 부위(palm 등) 위치를 따라가는 Transform |

---

## ▶️ 새 세션에서 이어 시작

1. 이 파일 읽기
2. Unity 켜고 Hanok_Scene_final 열기
3. 위 "남은 작업" 1, 2번 순서대로 인스펙터 작업
4. 플레이 → 손에 떠있는 버튼 누르면 망치 토글되는지 확인
5. 동작하면 git 커밋

---

## 🔧 검증 체크리스트

에디터 정적 검증 (완료):
- [x] 화면 중앙에 망치 버튼 안 보임 — `HammerToggleButton.activeSelf=False`
- [x] 페이즈 진입 시 중앙 버튼이 다시 안 켜짐 — 자식 비주얼을 껐기 때문에 부모가 페이즈로
      SetActive(true) 돼도 비표시 (ScenarioManager 페이즈는 일부러 그대로 둠 = 컨트롤러 게이팅)
- [x] 손 버튼 OnButtonPressed → ToggleHammerMode 연결 (RuntimeOnly, 1개)
- [x] 옛 LeapUIPinchSelector 비활성

플레이 모드 실기 테스트 (사용자, **③기단/⑤기둥/⑧주두 페이즈에서**):
- [ ] 손이 카메라에 잡히면 손바닥 옆에 큐브 버튼 보임
- [ ] 다른 손으로 큐브 누르면 망치 비주얼 등장 (`[HammerModeController] Hammer mode ON` 로그)
- [ ] **망치가 멀리서 회전하며 손으로 날아와 붙는지(토르 망치 인트로)** — 느낌은
      `flyInDuration`/`flyInSpinSpeed`/`flyInCameraOffset`로 튜닝
- [ ] 다시 누르면 망치 사라짐 (`… Hammer mode OFF`)
- [ ] 비망치 페이즈(예 startPhase=8)에선 버튼 무반응 = 정상(가드 동작 확인)

> 변경된 코드: `HammerModeController.cs`(가드 제거+Invoke 국소가드), `HammerVisualFollower.cs`(fly-in),
> `HammerButtonColorFeedback.cs`(신규, 색 피드백), `FloorScaleController.cs`/`PillarPhaseController.cs`
> (망치 ON 중 크기조절 차단). 컴파일 에러 없음. 동작 확인되면 git 커밋.

---

## ✨ 망치 ON 중 크기조절 잠금 (사용자 요청)

증상: 망치질 중 두 손이 잡히면 기단/기둥 크기가 갑자기 조절됨.

원인: `FloorScaleController.Update`/`PillarPhaseController.Update`가 **크기조절(양손 핀치)** 과
**망치 3타 확정(TickHammer)** 을 같은 Update에서 돌림 → 컴포넌트 전체를 끄면 확정까지 죽음.

처리: 두 컨트롤러의 크기조절 메서드(`TickPinchScale`/`HandleTwoHandScale`) **최상단에**
`if (hammerModeController != null && hammerModeController.IsHammerMode) { 플래그리셋; return; }`
가드 추가. → 망치 ON이면 크기조절만 스킵, `TickHammer`(확정)·`SetCanToggle`은 그대로 동작.
(두 컨트롤러의 `hammerModeController` 참조는 HammerToggleUI에 이미 연결돼 있음.)

> ⚠️ `useToggleGuard`가 현재 **OFF**(fly-in 테스트용으로 꺼둠). 운영에선 **다시 ON 권장** —
> 그래야 기단/기둥 크기가 맞을 때(와이어 초록)만 망치 버튼이 작동(엉뚱한 크기로 잠금 방지).
