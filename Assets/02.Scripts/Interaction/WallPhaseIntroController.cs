using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace Hanok.Interaction
{
    /// <summary>
    /// ⑰ 벽 미장 페이즈 "진입" 연출.
    /// 수막새 선택 → 벽미장 전환 시 카메라가 벽을 관통하지 않도록 경유 카메라(VC_Wall2)를
    /// 거쳐 작업 카메라(VC_Wall)로 이동하고, 카메라 전환이 끝난 뒤 미장 벽(PaintableWall)을
    /// 서서히 페이드인한다. (실제 미장/칠하기 완료 연출은 WallPlasterCompletion 담당)
    ///
    /// 중요: Paintable 셰이더 동작을 깨뜨리지 않기 위해
    /// 진입 동안 Renderer.enabled만 토글하고 sharedMaterials은 절대 건드리지 않는다.
    /// (Paintable.Start가 만든 material 인스턴스에 _MaskTexture가 설정돼 있어, 교체하면
    /// 마스크 텍스처가 끊겨 손으로 그려도 화면에 안 나타난다.)
    /// </summary>
    [DisallowMultipleComponent]
    public class WallPhaseIntroController : MonoBehaviour
    {
        [Header("── 미장 벽 (PaintableWall) ──")]
        [Tooltip("페이드인 시킬 미장 벽 렌더러.")]
        public Renderer paintableRenderer;
        [Tooltip("진입 연출 동안 칠하기 막을 콜라이더 (보통 PaintableWall의 MeshCollider).")]
        public Collider paintableCollider;

        [Header("── 카메라 전환 ──")]
        [Tooltip("경유 카메라 이름 (페이즈 진입 시 매핑으로 먼저 활성). 참고용.")]
        public string viaCameraName = "VC_Wall2";
        [Tooltip("최종 작업 카메라 이름. 경유 후 이 카메라로 전환.")]
        public string workCameraName = "VC_Wall";
        [Tooltip("경유 카메라(VC_Wall2)로 블렌드되는 동안 대기 (기본 블렌드 2초 + 여유).")]
        public float viaHoldDuration = 2.2f;
        [Tooltip("VC_Wall로 블렌드되는 동안 대기 (전환 완료까지).")]
        public float workBlendDuration = 2.2f;

        [Header("── 벽 페이드인 ──")]
        [Tooltip("카메라 전환 완료 후 미장 벽이 서서히 나타나는 시간 (초). Paintable 머티리얼의 _BaseColor/_Color alpha를 0→1로 lerp.")]
        public float wallFadeInDuration = 1.5f;

        [Header("── 손 시각화 숨김 (도구만 보이게) ──")]
        [Tooltip("Wall 페이즈 동안 숨길 GhostHands 등 손 시각화 오브젝트들. OnDisable에서 자동 복원.")]
        public GameObject[] handVisualsToHide;

        [Header("── 도구 (WallBrush) ──")]
        [Tooltip("벽 페이드인이 끝난 직후 함께 보이게 할 미장 도구(WallBrush). 진입 동안 숨김, 페이드 완료 시 활성.")]
        public GameObject wallBrushTool;

        [Header("── Events ──")]
        public UnityEvent OnIntroComplete;

        [Header("Debug")]
        public bool logTransitions = true;

        private Coroutine _routine;
        private bool[] _handVisualOrig;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private void OnEnable()
        {
            // 진입: 미장 벽 안 보이게 + 칠하기 잠금 (sharedMaterials은 건드리지 않음 — Paintable 보호)
            if (paintableRenderer != null) paintableRenderer.enabled = false;
            if (paintableCollider != null) paintableCollider.enabled = false;

            // 도구도 벽 생긴 뒤에 등장
            if (wallBrushTool != null) wallBrushTool.SetActive(false);

            // 손 시각화 숨김 (도구만 보이게)
            if (handVisualsToHide != null && handVisualsToHide.Length > 0)
            {
                _handVisualOrig = new bool[handVisualsToHide.Length];
                for (int i = 0; i < handVisualsToHide.Length; i++)
                {
                    var go = handVisualsToHide[i];
                    if (go == null) continue;
                    _handVisualOrig[i] = go.activeSelf;
                    go.SetActive(false);
                }
            }

            _routine = StartCoroutine(IntroRoutine());
        }

        private void OnDisable()
        {
            if (_routine != null) { StopCoroutine(_routine); _routine = null; }
            // 중간에 떠나도 미장 가능한 상태로 보장 (그랩하면 그려져야 한다)
            if (paintableRenderer != null) paintableRenderer.enabled = true;
            if (paintableCollider != null) paintableCollider.enabled = true;
            // 도구는 페이즈 떠나면 다시 숨김 (다른 페이즈에서 안 보이게)
            if (wallBrushTool != null) wallBrushTool.SetActive(false);

            // 손 시각화 복원
            if (handVisualsToHide != null && _handVisualOrig != null)
            {
                for (int i = 0; i < handVisualsToHide.Length && i < _handVisualOrig.Length; i++)
                {
                    var go = handVisualsToHide[i];
                    if (go != null) go.SetActive(_handVisualOrig[i]);
                }
            }
        }

        private IEnumerator IntroRoutine()
        {
            // 1) 경유 카메라(VC_Wall2)로 블렌드되는 동안 대기 — 매핑이 VC_Wall2면 자동 활성됨
            yield return new WaitForSeconds(viaHoldDuration);

            // 2) 작업 카메라(VC_Wall)로 전환
            var cm = FindAnyObjectByType<Hanok.Camera.CameraManager>();
            if (cm != null && !string.IsNullOrEmpty(workCameraName))
            {
                cm.SwitchCameraByName(workCameraName);
                if (logTransitions) Debug.Log($"[WallPhaseIntro] 카메라 전환 → {workCameraName}");
            }
            else if (cm == null)
            {
                Debug.LogWarning("[WallPhaseIntro] CameraManager 못 찾음 — 카메라 전환 스킵");
            }

            // 3) VC_Wall 블렌드 완료까지 대기
            yield return new WaitForSeconds(workBlendDuration);

            // 4) 미장 벽 서서히 등장 — Paintable의 material 인스턴스에 직접 alpha lerp
            yield return FadeInWall();

            // 5) 칠하기 허용 — 무조건 true 보장 (그래야 그랩으로 그려진다)
            if (paintableCollider != null) paintableCollider.enabled = true;
            if (paintableRenderer != null) paintableRenderer.enabled = true;
            // 도구 등장 — 벽이 다 생긴 직후
            if (wallBrushTool != null) wallBrushTool.SetActive(true);

            if (logTransitions) Debug.Log("[WallPhaseIntro] 진입 연출 완료 — 미장 시작 가능");
            OnIntroComplete?.Invoke();
            _routine = null;
        }

        private IEnumerator FadeInWall()
        {
            if (paintableRenderer == null) yield break;

            // Paintable.Start가 이미 sharedMaterials을 인스턴스화하고 _MaskTexture를 셋업했다.
            // 그 인스턴스에 alpha만 0→1로 lerp — 머티리얼 교체는 절대 안 함.
            paintableRenderer.enabled = true;
            var mats = paintableRenderer.materials; // 인스턴스 배열 (Paintable이 만든 것)

            // 시작 alpha 0
            SetAlpha(mats, 0f);

            float t = 0f;
            while (t < wallFadeInDuration)
            {
                t += Time.deltaTime;
                float a = Mathf.Clamp01(t / wallFadeInDuration);
                SetAlpha(mats, a);
                yield return null;
            }
            SetAlpha(mats, 1f);
        }

        private static void SetAlpha(Material[] mats, float a)
        {
            if (mats == null) return;
            foreach (var m in mats)
            {
                if (m == null) continue;
                if (m.HasProperty(BaseColorId))
                {
                    var c = m.GetColor(BaseColorId); c.a = a; m.SetColor(BaseColorId, c);
                }
                else if (m.HasProperty(ColorId))
                {
                    var c = m.GetColor(ColorId); c.a = a; m.SetColor(ColorId, c);
                }
            }
        }
    }
}
