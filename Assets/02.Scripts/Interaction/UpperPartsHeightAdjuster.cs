using UnityEngine;
using UnityEngine.Events;

namespace Hanok.Interaction
{
    /// <summary>
    /// 기둥(柱) 스케일 변경 후, 그 변위만큼 모든 상부 부재(보아지/창방/주두/대들보/지붕 등)의 Y 위치를 일괄 보정.
    ///
    /// 사용법:
    /// 1. Awake에서 기둥 top Y를 캐시
    /// 2. 기둥 스케일 phase 끝나는 시점에 ApplyPillarHeightDelta() 호출
    ///    (PillarPhaseController의 onComplete UnityEvent에 연결하거나 ScenarioManager phase onExit에 연결)
    /// 3. delta = (현재 기둥 top) - (원본 기둥 top) 를 upperParts 모두에 Y 평행이동
    /// 4. 이후 부재들은 baked 위치 대신 보정된 위치를 finalPosition으로 사용
    /// </summary>
    [DisallowMultipleComponent]
    public class UpperPartsHeightAdjuster : MonoBehaviour
    {
        [Header("Pillar Reference")]
        [Tooltip("기둥 그룹 root (hanok_controller/hanok_final/기둥 등). 자식 모든 Renderer의 bounds.max.y의 평균/최대로 top 계산.")]
        public Transform pillarRoot;
        [Tooltip("top 계산 방식. Max: 가장 높은 기둥 끝, Mean: 평균.")]
        public TopMode topMode = TopMode.Max;
        public enum TopMode { Max, Mean }

        [Header("상부 부재 (Y 보정 대상)")]
        [Tooltip("기둥 위에 놓이는 모든 부재의 root Transform들. 보아지/창방/주두/대들보/지붕 등.")]
        public Transform[] upperParts;

        [Header("Behavior")]
        [Tooltip("Awake에서 원본 기둥 top Y 자동 캐시. 기둥 GameObject가 비활성 상태일 때 호출되면 부정확. 안전하게 OFF 권장.")]
        public bool captureOnAwake = false;
        [Tooltip("이 Phase 진입 시 자동으로 baseline 캐시. 보통 Floor(=기둥) Phase 직전. Auto면 ScenarioManager.OnPhaseChanged 구독.")]
        public ScenarioManager.ScenarioPhase captureOnPhaseEnter = ScenarioManager.ScenarioPhase.Floor;
        [Tooltip("ON이면 captureOnPhaseEnter 페이즈 진입 시 자동 baseline 캐시.")]
        public bool autoCaptureOnPhaseEnter = true;
        [Tooltip("이 값보다 큰 delta는 baseline 오류로 간주하고 적용 거부 (safety).")]
        public float maxSaneDelta = 20f;
        [Tooltip("로그 출력.")]
        public bool logTransitions = true;

        [Header("Events")]
        [Tooltip("보정 적용 직후 호출. (다른 컨트롤러가 finalPosition 재계산 등에 사용 가능.)")]
        public UnityEvent<float> onAdjustedDeltaY;

        private float _originalTopY;
        private bool _baselineCaptured;
        private float _appliedDelta; // 누적 적용량 (중복 적용 방지)

        private void Awake()
        {
            if (captureOnAwake) CaptureBaseline();
        }

        private void OnEnable()
        {
            if (autoCaptureOnPhaseEnter)
                ScenarioManager.OnPhaseChanged += OnPhaseChanged;
        }

        private void OnDisable()
        {
            ScenarioManager.OnPhaseChanged -= OnPhaseChanged;
        }

        private void OnPhaseChanged(ScenarioManager.ScenarioPhase phase)
        {
            if (phase == captureOnPhaseEnter)
            {
                // 페이즈 진입 시 항상 재캡처 — Awake에서 이미 잡혔다면 그건 폐기.
                // InitPillarPhase가 기둥 start scale로 줄여놓는 타이밍 이후를 잡아야 함.
                StartCoroutine(DelayedCapture());
            }
        }

        private System.Collections.IEnumerator DelayedCapture()
        {
            // 1프레임 + WaitForEndOfFrame — InitPillarPhase / 활성화 변경 끝나길 보장
            yield return null;
            yield return new WaitForEndOfFrame();
            // 강제 재캡처
            _baselineCaptured = false;
            _appliedDelta = 0f;
            CaptureBaseline();
        }

        /// <summary>원본 기둥 top Y를 캐시. 보통 씬 시작 시.</summary>
        public void CaptureBaseline()
        {
            if (pillarRoot == null) { Debug.LogWarning("[UpperPartsHeightAdjuster] pillarRoot 비어있음."); return; }
            _originalTopY = ComputePillarTopY();
            _baselineCaptured = true;
            _appliedDelta = 0f;
            if (logTransitions) Debug.Log($"[UpperPartsHeightAdjuster] baseline pillarTopY={_originalTopY:F3}");
        }

        /// <summary>
        /// 현재 기둥 top과 baseline의 차이만큼 모든 upperParts를 Y 평행이동.
        /// 이미 적용된 양은 자동 차감 (idempotent).
        /// </summary>
        public void ApplyPillarHeightDelta()
        {
            if (!_baselineCaptured) { Debug.LogWarning("[UpperPartsHeightAdjuster] baseline 미캐시 — CaptureBaseline() 먼저 호출."); return; }
            if (pillarRoot == null) return;

            float currentTop = ComputePillarTopY();
            float totalDelta = currentTop - _originalTopY;
            float deltaToApply = totalDelta - _appliedDelta;
            if (Mathf.Abs(deltaToApply) < 0.0001f)
            {
                if (logTransitions) Debug.Log("[UpperPartsHeightAdjuster] delta 0 — skip");
                return;
            }
            // Sanity check — 비상식적으로 큰 delta는 baseline 오류로 간주하고 거부
            if (Mathf.Abs(deltaToApply) > maxSaneDelta)
            {
                Debug.LogWarning($"[UpperPartsHeightAdjuster] |delta|={Mathf.Abs(deltaToApply):F2} > {maxSaneDelta} — baseline 오류 의심, 적용 거부. CaptureBaseline()을 페이즈 진입 후 재호출 필요.");
                return;
            }

            Vector3 shift = Vector3.up * deltaToApply;
            if (upperParts != null)
            {
                for (int i = 0; i < upperParts.Length; i++)
                {
                    var t = upperParts[i];
                    if (t == null) continue;
                    t.position += shift;
                }
            }
            _appliedDelta = totalDelta;
            if (logTransitions) Debug.Log($"[UpperPartsHeightAdjuster] applied ΔY={deltaToApply:+0.000;-0.000} (total={totalDelta:+0.000;-0.000})");
            onAdjustedDeltaY?.Invoke(totalDelta);
        }

        private float ComputePillarTopY()
        {
            // MeshFilter 기반으로 계산 — Renderer.bounds는 활성/렌더 상태 의존성 있음.
            var meshFilters = pillarRoot.GetComponentsInChildren<MeshFilter>(true);
            if (meshFilters.Length == 0)
            {
                if (logTransitions) Debug.LogWarning("[UpperPartsHeightAdjuster] MeshFilter 없음 — fallback to pillarRoot.position.y");
                return pillarRoot.position.y;
            }

            float best = float.NegativeInfinity;
            float sum = 0f;
            int n = 0;
            foreach (var mf in meshFilters)
            {
                if (mf.sharedMesh == null) continue;
                // 로컬 mesh bounds → world AABB
                Bounds wb = TransformBoundsToWorld(mf.transform, mf.sharedMesh.bounds);
                if (wb.max.y > best) best = wb.max.y;
                sum += wb.max.y;
                n++;
            }
            if (n == 0 || float.IsNegativeInfinity(best))
            {
                if (logTransitions) Debug.LogWarning("[UpperPartsHeightAdjuster] 유효 mesh 없음 — fallback to pillarRoot.position.y");
                return pillarRoot.position.y;
            }
            return topMode == TopMode.Max ? best : sum / n;
        }

        private static Bounds TransformBoundsToWorld(Transform t, Bounds local)
        {
            Vector3 center = t.TransformPoint(local.center);
            Vector3 e = local.extents;
            Vector3 ax = t.right   * e.x;
            Vector3 ay = t.up      * e.y;
            Vector3 az = t.forward * e.z;
            Vector3 worldE = new Vector3(
                Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x),
                Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y),
                Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));
            return new Bounds(center, worldE * 2f);
        }

#if UNITY_EDITOR
        [ContextMenu("Capture Baseline Now")]
        private void EditorCaptureBaseline() => CaptureBaseline();

        [ContextMenu("Apply Pillar Height Delta Now")]
        private void EditorApplyDelta() => ApplyPillarHeightDelta();
#endif
    }
}
