# Leap Motion (Ultraleap) — 다른 컴퓨터 셋업 가이드

이 프로젝트(Capstone2 / Hanok_Scene_final)를 새 컴퓨터에서 클론한 뒤 Leap Motion 인터랙션을 정상 동작시키기 위한 순서.

---

## 1. 하드웨어 / 드라이버 (Unity 외부)

Unity 패키지만 받아서는 손이 인식되지 않음. **PC에 Ultraleap 트래킹 서비스(드라이버)** 가 먼저 설치돼 있어야 함.

1. <https://developer.leapmotion.com/tracking-software-download> 또는 <https://leap2.ultraleap.com> 접속
2. **Gemini (V5+)** Hand Tracking Software (또는 Hyperion) 다운로드 — Windows용 `.exe` 인스톨러
3. 설치 후 시스템 트레이에 **🖐 Ultraleap Control Panel** 아이콘이 떠야 함
4. 디바이스 USB 연결 후 Control Panel에서 손이 인식되는지 확인 (Visualizer 탭)

> Unity에서 손이 안 잡히면 99% 이 단계 누락. Tracking Service 실행 상태인지 먼저 확인.

---

## 2. Unity 프로젝트 의존성 (자동 — 이미 구성됨)

`Packages/manifest.json`에 다음이 이미 등록돼 있으므로 **프로젝트만 열면 자동으로 다운로드됨**:

### 2.1 Scoped Registry (OpenUPM)

```json
"scopedRegistries": [
  {
    "name": "Ultraleap",
    "url": "https://package.openupm.com",
    "scopes": [ "com.ultraleap" ]
  }
]
```

### 2.2 패키지

```json
"com.ultraleap.tracking": "7.3.0"
```

새 컴퓨터에서 프로젝트 처음 열 때:
1. Unity Hub에서 프로젝트 추가 → Open
2. 처음 열면 패키지 다운로드 진행 (몇 분 소요, 인터넷 필요)
3. 다운 끝나면 Console에 `Ultraleap Tracking Plugin loaded` 비슷한 로그
4. **Player Settings → XR Plugin Management** 확인은 보통 불필요 (UnityXR 없이 Desktop 모드로 동작)

### 2.3 의존 모듈 (이미 manifest에 포함)

- `com.unity.inputsystem` 1.14.2 (New Input System)
- `com.unity.modules.physics` (트리거/콜라이더)

---

## 3. 씬에 이미 세팅된 컴포넌트 (확인용)

Hanok_Scene_final 씬에 다음 GameObject들이 존재하면 정상:

| GameObject | 컴포넌트 | 역할 |
|---|---|---|
| `Service Provider (Desktop)` | LeapServiceProvider | Tracking Service에서 손 데이터 수신 |
| `Physical Hands Manager` | PhysicalHandsManager | 손 비주얼/물리 |
| `Main Camera` 자식의 손 모델 | HandModelBase 계열 | 시각화 |

검색: Hierarchy 검색창에 `Service Provider` 또는 `Leap` 입력.

> Leap 손이 안 보이면 LeapServiceProvider 인스펙터에서 `Mode = Desktop`인지 확인. VR 헤드셋이면 `HMD`.

---

## 4. 처음 플레이 시 체크리스트

1. ✅ Ultraleap Tracking Service가 실행 중 (시스템 트레이 아이콘)
2. ✅ Leap Motion / Stereo IR 170 디바이스가 USB로 연결, Control Panel Visualizer에서 손 보임
3. ✅ Unity에서 프로젝트 열고 패키지 다운로드 완료 (Console 에러 없음)
4. ✅ Hanok_Scene_final 씬 로드
5. ✅ Play 버튼 → Game 뷰에 손 모델 보임

---

## 5. 자주 발생하는 문제

### 문제: `LeapProvider was not assigned. Auto assigning...`

- 정상. LeapProvider 컴포넌트가 자기 자신을 자동으로 잡는 경고. 무시 가능.

### 문제: 손 안 보임 / 트래킹 안 됨

1. 시스템 트레이 Ultraleap 아이콘 → Visualizer 실행 → 손 보이는지 확인
   - 안 보이면 USB 재연결, 케이블 교체
2. Unity Console 빨간 에러 확인
3. LeapServiceProvider의 `Mode` 설정 확인 (Desktop / HMD)

### 문제: 패키지 import 실패 ("com.ultraleap.tracking not found")

- OpenUPM scopedRegistry 등록 누락. `Packages/manifest.json` 직접 열어서 위 2.1 블록 추가 후 Unity 재시작
- 회사/학교 네트워크에서 OpenUPM 차단 시 모바일 핫스팟으로 시도

### 문제: 손이 카메라랑 정렬이 안 됨

- LeapServiceProvider 또는 그 부모 Transform의 위치/회전 조정
- VR 모드라면 `XR Leap Provider Manager`로 교체

### 문제: 콘솔에 `In LeapServiceProvider:OnEnable - no need to call AndroidServiceBinder`

- 정상 로그. Windows에서 Android 코드 패스 무시 알림.

---

## 6. 빌드 시 주의사항

- **Player Settings → Other Settings → Active Input Handling**: `Both` 또는 `Input System Package (New)` 권장
- **Build Target**: Windows 64bit
- **빌드 후**: Tracking Service가 빌드한 PC에도 설치돼 있어야 .exe 실행 시 손 잡힘
- 트래킹 서비스 없는 PC에 빌드만 전달하면 동작 안 함 — 배포 시 같이 안내 필요

---

## 7. 코드에서 LeapProvider 참조

```csharp
using Leap;
// ...
public LeapProvider leapProvider;  // 인스펙터에서 Service Provider (Desktop) 드래그

void Update() {
    var frame = leapProvider.CurrentFrame;
    if (frame == null || frame.Hands.Count == 0) return;
    var hand = frame.Hands[0];
    Vector3 palm = hand.PalmPosition;  // 손바닥 위치
    bool isLeft = hand.IsLeft;
}
```

이 프로젝트에서는 다음 컴포넌트들이 LeapProvider 사용:
- `RafterPhase` 의 `LeapHandSwipeDetector`
- `MarudoriMiniGameController` 의 `ClapDetector`
- `WallPlasterToolFollower` (마우스 모드와 양쪽 지원)
- 기둥/창방/주두 페이즈의 망치 감지 (Palm Velocity)

---

## 8. 요약 — 새 PC에서 0 → 동작까지 최소 단계

```
1. Ultraleap Tracking Service 인스톨 (.exe) 후 USB 디바이스 연결
2. Visualizer로 손 인식 확인
3. Unity Hub로 프로젝트 폴더 Open
4. 패키지 자동 다운로드 대기 (최초 1회)
5. Hanok_Scene_final 씬 열고 Play
6. Game 뷰에 손 보이면 완료
```
