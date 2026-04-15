# 08.Settings

프로젝트 전역 설정 에셋 저장 폴더.

| 파일 예시 | 내용 |
|---|---|
| `CM_MainCamera.asset` | Cinemachine Brain 및 Virtual Camera 설정 |
| `CM_AssemblySequence.asset` | 조립 연출용 Dolly Track·Shot 설정 |
| `UniversalRenderPipelineAsset.asset` | URP 렌더 파이프라인 프로파일 |
| `UniversalRenderer.asset` | URP 렌더러 (포워드/디퍼드 선택) |
| `InputSystem.inputactions` | Unity Input System 액션 맵 |

- Project Settings → Graphics 에서 URP 에셋을 참조할 것.
- Cinemachine 설정 변경 시 이 폴더의 에셋만 수정하여 씬 오염 방지.
