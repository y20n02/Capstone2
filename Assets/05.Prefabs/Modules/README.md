# 05.Prefabs / Modules

조립 시뮬레이션에 사용되는 한옥 부재 프리팹 폴더.

- 03.Models 의 FBX에 Material·Collider·스크립트를 붙여 완성한 프리팹 저장
- 각 모듈에는 `InteractableModule.cs` 컴포넌트 부착 권장
- 명칭 규칙: `Module_[부재명].prefab` (예: `Module_Column.prefab`)
- 조립 순서 메타데이터는 프리팹의 SerializedField 또는 ScriptableObject로 관리
