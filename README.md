# ITDA

중앙대학교 예술공학부 2026 캡스톤 졸업전시 출품작입니다.

Leap Motion으로 손을 인식해서, 관람자가 한옥 한 채를 처음부터 끝까지 직접 지어 보는 인터랙티브 작품입니다.
Unity로 만들었고, 테크팀 2명과 아트팀 3명이 함께 작업했습니다.

![Unity](https://img.shields.io/badge/Unity-6000.2.6f2-000000?logo=unity&logoColor=white)
![URP](https://img.shields.io/badge/URP-17.2-4A90E2)
![Ultraleap](https://img.shields.io/badge/Ultraleap-7.3.0-00B4A0)
![Git LFS](https://img.shields.io/badge/Git-LFS-F64935?logo=git&logoColor=white)

<table>
  <tr>
    <td width="50%"><img src="Assets/Screenshots/preview_interaction.png" alt="목재 선택 화면"/></td>
    <td width="50%"><img src="docs/images/borrowed_scenery_seasons.jpg" alt="차경 화면"/></td>
  </tr>
  <tr>
    <td align="center">목재 선택 화면</td>
    <td align="center">차경 화면 (봄, 여름, 가을, 겨울 그림)</td>
  </tr>
</table>

## 목차

1. [소개](#소개)
2. [전시](#전시)
3. [체험 순서](#체험-순서)
4. [단계별 인터랙션](#단계별-인터랙션)
5. [기술 스택](#기술-스택)
6. [실행 방법](#실행-방법)
7. [운영자용 단축키](#운영자용-단축키)
8. [폴더 구조](#폴더-구조)
9. [참고 문서](#참고-문서)
10. [팀](#팀)

## 소개

관람자는 조선시대 목수의 우두머리인 도편수가 되어 실제 한옥 시공 순서대로 집을 짓습니다.
컨트롤러는 쓰지 않습니다. 손으로 망치질을 하고, 대들보를 들어 올리고, 박수를 쳐서 상량식을 올리고, 벽에 흙을 바릅니다.

부재를 하나하나 전부 손으로 끼우게 하면 체험 시간이 너무 길어지고 금방 지칩니다. 그래서 구조를 이해하는 데 꼭 필요한 단계만 관람자가 직접 하고, 소로나 도리처럼 같은 부재가 반복되는 부분은 자동으로 쌓이는 장면을 보여 주는 방식으로 나눴습니다.

| 항목 | 내용 |
|---|---|
| 전시 | 중앙대학교 예술공학부 2026 캡스톤 졸업전시 |
| 입력 장치 | Leap Motion (Ultraleap) 손 인식 |
| 손동작 | 집기(핀치), 망치질, 양손 들기, 박수, 좌우로 쓸기, 붓질 |
| 추가 장치 | ESP32로 제어하는 선풍기 (차경 단계에서 바람을 보냄) |
| 화면 | 1920x1080 전체화면, 1인 체험 |

## 전시

기둥과 기와 지붕을 올린 한옥 모양 부스 안에서 체험합니다. 화면 앞 받침대 위에 Leap Motion이 있고, 화면 아래에는 차경 단계에서 바람을 보내는 선풍기를 두었습니다.

<table>
  <tr>
    <td width="50%"><img src="docs/images/booth_layout.jpg" alt="부스 배치도"/></td>
    <td width="50%"><img src="docs/images/exhibition_photo.jpg" alt="실제 전시 모습"/></td>
  </tr>
  <tr>
    <td align="center">부스 배치도</td>
    <td align="center">실제 전시 모습</td>
  </tr>
</table>

## 체험 순서

```mermaid
flowchart LR
    subgraph A["시작"]
        A1[손 인식] --> A2[오프닝 영상]
    end
    subgraph B["기초와 재료"]
        B1[기단 쌓기] --> B2[목재 선택]
    end
    subgraph C["골조"]
        C1[기둥] --> C2[보아지] --> C3[창방] --> C4[주두] --> C5[대들보]
    end
    subgraph D["상부와 상량"]
        D1[상부 가구] --> D2[나비장] --> D3[마루도리 상량식]
    end
    subgraph E["지붕과 벽"]
        E1[서까래] --> E2[마루기와] --> E3[기와 배열] --> E4[수막새 선택] --> E5[벽 미장]
    end
    subgraph F["마무리"]
        F1[한옥 완성] --> F2[차경] --> F3[엔딩]
    end
    A --> B --> C --> D --> E --> F
    F3 -. 다음 관람자 .-> A1
```

엔딩이 끝나면 첫 화면으로 돌아가서 다음 관람자를 기다립니다.

## 단계별 인터랙션

| 순서 | 단계 | 관람자가 하는 일 | 직접/자동 |
|:-:|---|---|:-:|
| 1 | 손 인식 | 센서 위에 손을 올리면 체험이 시작됩니다 | 직접 |
| 2 | 기단 쌓기 | 양손으로 기단을 잡고 위아래로 움직여 몇 단으로 쌓을지 정한 뒤, 망치로 세 번 쳐서 고정합니다 | 직접 |
| 3 | 목재 선택 | 소나무, 느티나무, 밤나무 중 하나를 엄지와 검지로 집어 고릅니다. 고른 나무가 집 전체 목재에 바로 입혀집니다 | 직접 |
| 4 | 기둥 | 기둥 길이를 맞추고 망치로 박습니다 | 직접 |
| 5 | 보아지 | 망치로 두드려 기둥 머리에 끼웁니다 | 직접 |
| 6 | 창방 | 대목장과 박자를 맞춰 창방 양 끝을 동시에 망치질합니다 | 직접 |
| 7 | 주두 | 주두를 90도 돌려 맞춥니다 | 직접 |
| 8 | 대들보 | 두 손바닥으로 대들보를 받쳐 들어 기둥 위에 올립니다 | 직접 |
| 9 | 상부 가구 | 소로, 장여, 도리, 동자주, 종보, 중도리가 차례로 쌓입니다 | 자동 |
| 10 | 나비장 | 부재를 이어 주는 나비장이 어떻게 들어가는지 보여 줍니다 | 자동 |
| 11 | 마루도리 상량식 | 마루대공이 쌓이고 나면 박수를 쳐서 마루도리를 올립니다 | 직접 |
| 12 | 서까래 | 손을 옆으로 쓸어 서까래를 올립니다 | 직접 |
| 13 | 마루기와 | 망치로 마루기와를 마감합니다 | 직접 |
| 14 | 기와 배열 | 망치질 여섯 번에 맞춰 지붕에 기와가 덮입니다 | 자동 |
| 15 | 수막새 선택 | 수막새 문양을 고르면 지붕 전체 수막새가 바뀝니다 | 직접 |
| 16 | 벽 미장 | 손을 붓처럼 움직여 벽에 흙을 바릅니다 | 직접 |
| 17 | 한옥 완성 | 다 지은 한옥이 층별로 드러나고 한 바퀴 돕니다 | 자동 |
| 18 | 차경 | 계절 그림을 집어 창틀에 끼우면 창밖 풍경이 그 계절로 바뀝니다. 이때 선풍기가 켜집니다 | 직접 |
| 19 | 엔딩 | 고른 계절에 맞는 엔딩 영상이 나오고, 마지막 화면의 책에 손가락으로 서명합니다 | 직접 |

단계가 바뀔 때마다 장 제목이 먼저 뜨고, 이어서 손동작 시범 영상이 나옵니다.

## 기술 스택

| 분야 | 사용한 것 |
|---|---|
| 엔진 | Unity 6 (6000.2.6f2), Universal Render Pipeline 17.2 |
| 손 인식 | Ultraleap Tracking 7.3.0, Physical Hands, Attachment Hands |
| 카메라 | Cinemachine 3.1.6 |
| 그래픽 | Shader Graph, VFX Graph, ProBuilder |
| UI | TextMesh Pro (Pretendard, ChosunNm), Vector Graphics |
| 입력 | Input System 1.14 |
| 하드웨어 | ESP32 (Wi-Fi HTTP 또는 USB 시리얼) |
| 협업 | Git, Git LFS, Claude Code, Unity MCP |

### 코드 구조

`ScenarioManager`가 전체 진행을 맡습니다. 단계마다 `ScenarioPhase` 값이 하나씩 있고, 각 단계에 필요한 오브젝트를 켜고 끕니다. 단계가 끝나면 `AdvancePhase()`를 불러 다음 단계로 넘어갑니다.

```
ScenarioManager           단계 진행
 ├ HanokLayerManager      단계에 맞춰 한옥 부재를 하나씩 보이게 함
 ├ CameraManager          단계별 카메라 전환
 ├ PhaseIntroController   장 제목과 손동작 시범 영상
 └ 단계별 Controller      FloorScaleController, PillarPhaseController,
                          ChangbangController, JuduPhaseController,
                          DaedulboPhaseController, MarudoriMiniGameController,
                          RafterPhaseController, TileRoofPhaseController,
                          WallPlasterCompletion 등
```

부재가 자동으로 쌓이는 장면은 모두 `AutoStackAnimator` 하나로 처리합니다.
목재와 수막새를 고르면 `MaterialReceiver`가 붙은 부재(목재 37개, 수막새 187개)에 한꺼번에 적용됩니다.

## 실행 방법

### 준비

- Unity Hub, Unity 6000.2.6f2
- Git LFS (설치하지 않고 받으면 모델, 텍스처, 씬 파일이 깨집니다)
- Leap Motion Controller와 [Ultraleap Hand Tracking Software](https://leap2.ultraleap.com)
- ESP32 선풍기 (없어도 실행은 됩니다)

### 받기

```bash
git lfs install
git clone https://github.com/y20n02/Capstone2.git
cd Capstone2
git lfs pull
```

### 실행

1. Unity Hub에서 Add를 눌러 받은 폴더를 엽니다. 처음 열 때는 패키지를 내려받느라 몇 분 걸립니다.
2. `Assets/01.Scenes/Hanok_Scene_final.unity`를 엽니다.
3. Ultraleap Control Panel에서 손이 잡히는지 확인합니다.
4. Play를 누릅니다.

손이 안 잡히면 Ultraleap Tracking Service가 켜져 있는지 먼저 확인해 주세요. 자세한 설정은 [docs/LeapMotion_Setup.md](docs/LeapMotion_Setup.md)에 있습니다.

### ESP32 선풍기 연결

차경 씬(`custom_season_pati`)에 들어가면 선풍기가 켜지고, 엔딩 영상이 시작되면 꺼집니다.
연결 정보는 `Assets/StreamingAssets/` 폴더의 텍스트 파일에서 바꿀 수 있습니다.

| 파일 | 넣을 값 |
|---|---|
| `esp32_fan_url.txt` | Wi-Fi로 연결할 때 ESP32 주소 (예: `http://192.168.0.117`) |
| `esp32_fan_serial.txt` | USB로 연결할 때 시리얼 포트 (예: `COM4`) |

### 씬

| 씬 | 설명 |
|---|---|
| `Hanok_Scene_final` | 메인 씬. 손 인식부터 한옥 완성까지 |
| `custom_season_pati` | 차경과 엔딩. 메인 씬이 끝나면 자동으로 넘어옵니다 |
| `Hanok_Scene_final_Night` | 밤 조명 버전 |

## 운영자용 단축키

전시 중에 문제가 생겼을 때 쓰는 키입니다. 관람자는 손으로만 조작합니다.

| 키 | 기능 |
|:-:|---|
| F5 | 처음부터 다시 시작 |
| Space | 다음 단계로 넘김 |
| 1~9, 0, -, =, \ | 해당 순번 단계로 이동 |
| F | 기단 단계에서 망치 고정을 강제로 실행 |
| R | 서까래 단계에서 쓸기 동작을 강제로 실행 |

F5는 항상 동작합니다. 나머지 키는 `ScenarioManager`의 `Enable Debug Keys`가 켜져 있을 때만 동작합니다.

## 폴더 구조

```
Capstone2/
├ Assets/
│ ├ 01.Scenes/         씬
│ ├ 02.Scripts/
│ │ ├ Managers/        진행, 레이어, 자재 선택, 엔딩, ESP32
│ │ ├ Interaction/     단계별 손 인터랙션
│ │ ├ Camera/          카메라 전환
│ │ ├ UI/              안내 패널, 장 제목, 시범 영상
│ │ └ Editor/          씬 세팅용 에디터 도구
│ ├ 03.Models/         한옥 모델
│ ├ 04.Materials/      머티리얼
│ ├ 05.Prefabs/        프리팹
│ ├ 06.UI/             UI 이미지
│ ├ 09.Assets/         폰트, 손 메뉴 등
│ ├ Resources/         실행 중에 불러오는 이미지
│ ├ StreamingAssets/   ESP32 연결 설정
│ └ Screenshots/       스크린샷
├ docs/                작업 기록, 설정 가이드
├ HANOK_PROJECT.md     기획 문서
└ Packages/            패키지 목록
```

## 참고 문서

| 문서 | 내용 |
|---|---|
| [HANOK_PROJECT.md](HANOK_PROJECT.md) | 기획 문서. 스토리, 단계별 시나리오, 카메라와 사운드 설계 |
| [docs/LeapMotion_Setup.md](docs/LeapMotion_Setup.md) | 다른 컴퓨터에서 Leap Motion 설정하는 법 |
| [docs/HANDOFF.md](docs/HANDOFF.md) | 주요 스크립트 위치와 작업 인계 내용 |
| [docs/적용가이드_20260608.md](docs/적용가이드_20260608.md) | 브랜치를 합친 뒤 씬에서 직접 맞춰야 하는 값 목록 |
| [docs/작업상세_20260608.md](docs/작업상세_20260608.md) | 수정 내역 (증상, 원인, 수정, 결과) |

브랜치를 합칠 때 스크립트는 그대로 반영되지만 씬 파일의 인스펙터 값은 자동으로 합쳐지지 않습니다. 합친 다음에는 적용가이드 문서의 목록대로 값을 다시 확인해 주세요.

## 팀

| 팀 | GitHub |
|---|---|
| 테크 | [y20n02](https://github.com/y20n02), [Bless7ou](https://github.com/Bless7ou) |
| 아트 | [jeehay03](https://github.com/jeehay03), [Jy3617](https://github.com/Jy3617), [mszszs](https://github.com/mszszs) |
