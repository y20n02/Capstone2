using System.Collections;
using System.Collections.Generic;
using Leap;
using UnityEngine;
using UnityEngine.Events;

namespace Hanok.Interaction
{
    /// <summary>
    /// ⑯ 마루기와(가장자리 기와) 마감 페이즈.
    /// 가장자리에 크기가 안 맞는 기와를 망치질로 톡톡 깨서 맞춰 끼우는 연출.
    ///
    /// 흐름:
    ///   0) ___340_NoBreak 표시 (깨기 전), 카메라 VC_MaruTile_Start
    ///   1) 망치질 1회 → kiwaBreak01 표시, "part" 잔해 서서히 소멸 (소멸 중 망치 인식 잠금)
    ///   2) 망치질 1회 → kiwaBreak02 표시, "part" 잔해 소멸 (잠금)
    ///   3) 망치질 1회 → kiwaBreak03 표시, "part" 잔해 소멸 (잠금)
    ///   4) 잔해 소멸 후 자동으로 ___340_AfterBreak 로 전환
    ///   5) ___340_AfterBreak 가 Mesh1293_Anchor 위치로 Y축만 서서히 하강하며 끼워짐
    ///      → 카메라 VC_MaruTile_End 전환 → 페이즈 종료
    /// </summary>
    [DisallowMultipleComponent]
    public class MaruTilePhaseController : MonoBehaviour
    {
        [Header("── Leap / Input ──")]
        public LeapProvider leapProvider;
        [Tooltip("손바닥 Y 하강 속도가 이 값보다 빠르면 망치질 1회로 인식 (m/s).")]
        public float hammerStrikeVelocity = 1.2f;
        [Tooltip("Either=가장 가까운 손, Left/Right 지정 가능.")]
        public HandSide userHand = HandSide.Either;
        public enum HandSide { Left, Right, Either }
        [Tooltip("Leap 없이 테스트할 때 Space 키로 망치질 대신.")]
        public bool useSpaceKeyAsHammer = true;

        [Header("── 망치 토글 (선택) ──")]
        [Tooltip("망치 모드 토글 UI GameObject. AfterBreak 전환 시 자동으로 SetActive(false).")]
        public GameObject hammerToggleUI;
        [Tooltip("HammerModeController. AfterBreak 전환 시 망치 모드 자동 해제.")]
        public HammerModeController hammerModeController;

        [Header("── 기와 모델 (깨짐 단계) ──")]
        [Tooltip("깨기 전 온전한 모델.")]
        public GameObject noBreak;            // ___340_NoBreak
        [Tooltip("1·2·3번째 망치질로 순서대로 보일 깨짐 모델 (kiwaBreak01,02,03).")]
        public GameObject[] breakStages;      // [kiwaBreak01, kiwaBreak02, kiwaBreak03]
        [Tooltip("최종 끼워질 모델.")]
        public GameObject afterBreak;         // ___340_AfterBreak

        [Tooltip("잔해로 간주해 소멸시킬 자식 이름 키워드 (소문자 비교, Contains).")]
        public string debrisNameKeyword = "part";

        [Header("── 끼움 위치 (Mesh1293_Anchor) ──")]
        [Tooltip("끼워질 최종 위치 앵커. 살아있으면 이 위치를 사용. 비활성이어도 위치는 읽힘.")]
        public Transform fitTarget;           // Mesh1293_Anchor (선택)
        [Tooltip("fitTarget이 없을 때 사용할 최종 월드 Y. (Mesh1293_Anchor 기록값)")]
        public float fitTargetWorldY = 22.5185356f;

        [Header("── 타이밍 ──")]
        [Tooltip("망치질 연타 방지 디바운스 (초).")]
        public float hammerDebounce = 0.5f;
        [Tooltip("잔해 1세트가 서서히 사라지는 시간 (초). 이 동안 망치 인식 잠김.")]
        public float debrisFadeDuration = 0.9f;
        [Tooltip("잔해 소멸 후 다음 망치 인식까지 추가 여유 (초).")]
        public float postFadeDelay = 0.2f;
        [Tooltip("마지막 깨짐 → AfterBreak 전환(크로스 페이드) 시간 (초).")]
        public float toAfterBreakDuration = 0.5f;
        [Tooltip("AfterBreak가 끼움 위치로 하강하는 시간 (초).")]
        public float fitDropDuration = 1.4f;
        [Tooltip("끼움 완료 후 다음 페이즈 진행 전 대기 (초).")]
        public float advanceDelay = 1.5f;

        [Header("── 카메라 (Cinemachine priority) ──")]
        public GameObject vcStart;            // VC_MaruTile_Start
        public GameObject vcEnd;              // VC_MaruTile_End
        public int activePriority = 20;
        public int inactivePriority = 0;
        [Tooltip("끼움 시작과 동시에 End 카메라로 전환.")]
        public bool switchToEndOnFit = true;

        [Header("── Audio / VFX ──")]
        public AudioSource audioSource;
        public AudioClip clipHammerTap;       // 망치 톡
        public AudioClip clipFit;             // 끼워질 때
        [Tooltip("망치질(깨짐) 시 터질 이펙트 prefab (선택, 예: Hit_1_Yellow).")]
        public GameObject hitEffectPrefab;
        public Vector3 hitEffectOffset = Vector3.zero;

        [Header("── Events ──")]
        public UnityEvent OnFitComplete;

        // ── 내부 상태 ───────────────────────────────────────────────
        private int _stage;                   // 0=깨기전, 1..3=kiwaBreakN 표시중
        private bool _locked;                 // 잔해 소멸 중 망치 인식 잠금
        private bool _finished;
        private bool _wasHammerDown;
        private float _lastTapTime = -999f;

        // 재진입 복원용 캐시
        private struct PartCache { public Transform tr; public Vector3 scale; public Material[] sharedMats; public Renderer rend; }
        private readonly List<PartCache> _partCache = new List<PartCache>();
        private bool _cached;

        void Awake()
        {
            if (leapProvider == null) leapProvider = FindAnyObjectByType<LeapProvider>();
            CacheOriginalStates();
        }

        void OnEnable()
        {
            if (leapProvider == null) leapProvider = FindAnyObjectByType<LeapProvider>();
            CacheOriginalStates();
            RestoreOriginalStates();

            _stage = 0;
            _locked = false;
            _finished = false;
            _wasHammerDown = false;
            _lastTapTime = -999f;

            // 초기 표시 상태
            if (noBreak != null) noBreak.SetActive(true);
            if (breakStages != null) foreach (var b in breakStages) if (b != null) b.SetActive(false);
            if (afterBreak != null) afterBreak.SetActive(false);

            // 카메라 Start
            SetCameraPriority(vcStart, activePriority);
            SetCameraPriority(vcEnd, inactivePriority);

            // 망치 자동 장착 — 이 페이즈는 진입 즉시 망치가 손에 보이도록 한다.
            // (깨기 입력은 손바닥 하강 속도라 망치 모드와 무관하게 동작. 모드는 시각용.)
            StartCoroutine(EquipHammerRoutine());
        }

        /// <summary>
        /// 망치 모드를 강제 ON 해 망치 비주얼을 손에 띄운다.
        /// HammerToggleUI를 먼저 켜고 한 프레임 기다리는 이유: 그 GO가 비활성 상태였다면
        /// HammerModeController.Start()가 startInHammerMode(=false)로 한 번 리셋할 수 있어,
        /// Start() 실행 뒤에 ON 해야 확실히 켜진 채로 유지된다.
        /// </summary>
        private IEnumerator EquipHammerRoutine()
        {
            if (hammerToggleUI != null) hammerToggleUI.SetActive(true);
            yield return null; // HammerModeController.Start()가 먼저 돌도록 한 프레임 대기
            if (hammerModeController != null) hammerModeController.SetHammerMode(true);
        }

        void Update()
        {
            if (Hanok.UI.PhaseIntroController.IsIntroActive) return; // 인트로 타이틀 동안 입력 차단
            if (_finished || _locked) return;
            if (GuideInputGate.IsLocked)
            {
                _wasHammerDown = false;
                return;
            }
            if (_stage >= 3) return; // 3번 다 깨면 더 이상 입력 안 받음

            if (DetectHammerTap())
                StartCoroutine(DoBreakStep());
        }

        // ── 망치질 감지 ─────────────────────────────────────────────
        private bool DetectHammerTap()
        {
            if (Time.time - _lastTapTime < hammerDebounce) { return false; }

            // Space 폴백
            if (useSpaceKeyAsHammer && Input.GetKeyDown(KeyCode.Space))
            {
                _lastTapTime = Time.time;
                return true;
            }

            var hand = FindUserHand();
            if (hand == null) { _wasHammerDown = false; return false; }

            bool hammerDown = hand.PalmVelocity.y < -hammerStrikeVelocity;
            bool tapped = hammerDown && !_wasHammerDown;
            _wasHammerDown = hammerDown;
            if (tapped) _lastTapTime = Time.time;
            return tapped;
        }

        private Hand FindUserHand()
        {
            if (GuideInputGate.IsLocked) return null;

            var frame = leapProvider != null ? leapProvider.CurrentFrame : null;
            if (frame == null || frame.Hands == null) return null;
            foreach (var h in frame.Hands)
            {
                bool match = userHand switch
                {
                    HandSide.Left => h.IsLeft,
                    HandSide.Right => !h.IsLeft,
                    _ => true
                };
                if (match) return h;
            }
            return null;
        }

        // ── 깨짐 단계 진행 ───────────────────────────────────────────
        private IEnumerator DoBreakStep()
        {
            _locked = true;
            _stage++;

            // 이전 모델 숨김
            if (_stage == 1) { if (noBreak != null) noBreak.SetActive(false); }
            else { var prev = GetStage(_stage - 1); if (prev != null) prev.SetActive(false); }

            // 현재 깨짐 모델 표시
            var cur = GetStage(_stage);
            if (cur != null) cur.SetActive(true);

            PlayClip(clipHammerTap);
            SpawnHitEffect(GetBoundsBottomCenter(cur) + hitEffectOffset);

            // 잔해("part") 서서히 소멸
            yield return FadeOutDebris(cur);

            if (postFadeDelay > 0f) yield return new WaitForSeconds(postFadeDelay);

            if (_stage >= 3)
            {
                // 마지막 → 자동으로 AfterBreak 전환 + 끼움
                yield return TransitionToAfterBreakAndFit();
            }
            else
            {
                _locked = false; // 다음 망치 인식 허용
            }
        }

        private GameObject GetStage(int stage1Based)
        {
            int idx = stage1Based - 1;
            if (breakStages == null || idx < 0 || idx >= breakStages.Length) return null;
            return breakStages[idx];
        }

        /// <summary>기와 렌더러 바운드의 아래쪽 중앙 (이펙트가 기와 밑에서 나오도록).</summary>
        private Vector3 GetBoundsBottomCenter(GameObject go)
        {
            if (go == null) return transform.position;
            var rends = go.GetComponentsInChildren<Renderer>(true);
            if (rends.Length == 0) return go.transform.position;
            Bounds b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
            return new Vector3(b.center.x, b.min.y, b.center.z);
        }

        private IEnumerator FadeOutDebris(GameObject stageRoot)
        {
            if (stageRoot == null) { yield return new WaitForSeconds(debrisFadeDuration); yield break; }

            var rends = new List<Renderer>();
            foreach (var r in stageRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (r.transform.name.ToLowerInvariant().Contains(debrisNameKeyword.ToLowerInvariant()))
                    rends.Add(r);
            }
            if (rends.Count == 0) { yield return new WaitForSeconds(debrisFadeDuration); yield break; }

            // 인스턴스 머티리얼을 투명으로 전환 (alpha 페이드 가능하게)
            var mats = new List<Material>();
            foreach (var r in rends)
            {
                var inst = r.materials; // 인스턴스 복사본
                foreach (var m in inst) MakeTransparent(m);
                r.materials = inst;
                mats.AddRange(inst);
            }

            float e = 0f;
            while (e < debrisFadeDuration)
            {
                e += Time.deltaTime;
                float a = Mathf.Clamp01(1f - e / debrisFadeDuration);
                foreach (var m in mats) SetAlpha(m, a);
                yield return null;
            }
            foreach (var r in rends) if (r != null) r.gameObject.SetActive(false);
        }

        private IEnumerator TransitionToAfterBreakAndFit()
        {
            // 망치질 끝 — 망치 토글/모드 자동 OFF
            if (hammerModeController != null) hammerModeController.SetHammerMode(false);
            if (hammerToggleUI != null) hammerToggleUI.SetActive(false);

            // 마지막 깨짐 모델 숨기고 AfterBreak 등장
            var last = GetStage(3);
            if (afterBreak != null) afterBreak.SetActive(true);
            if (toAfterBreakDuration > 0f) yield return new WaitForSeconds(toAfterBreakDuration);
            if (last != null) last.SetActive(false);

            // 끼움 위치(Y만) 계산
            if (afterBreak == null) { FinishPhase(); yield break; }
            Vector3 from = afterBreak.transform.position;
            float targetY = (fitTarget != null) ? fitTarget.position.y : fitTargetWorldY;
            Vector3 to = new Vector3(from.x, targetY, from.z);

            // 카메라 End 전환
            if (switchToEndOnFit)
            {
                SetCameraPriority(vcStart, inactivePriority);
                SetCameraPriority(vcEnd, activePriority);
            }

            // 서서히 하강
            float e = 0f;
            while (e < fitDropDuration)
            {
                e += Time.deltaTime;
                float u = Mathf.Clamp01(e / fitDropDuration);
                float eu = 1f - (1f - u) * (1f - u); // ease-out
                afterBreak.transform.position = Vector3.Lerp(from, to, eu);
                yield return null;
            }
            afterBreak.transform.position = to;
            PlayClip(clipFit);

            FinishPhase();
        }

        private void FinishPhase()
        {
            if (_finished) return;
            _finished = true;
            OnFitComplete?.Invoke();
            if (advanceDelay > 0f) StartCoroutine(AdvanceAfterDelay());
            else if (ScenarioManager.Instance != null) ScenarioManager.Instance.AdvancePhase();
        }

        private IEnumerator AdvanceAfterDelay()
        {
            yield return new WaitForSeconds(advanceDelay);
            if (ScenarioManager.Instance != null) ScenarioManager.Instance.AdvancePhase();
        }

        // ── 재진입 복원: 잔해 scale/material/active 원복 ───────────────
        private void CacheOriginalStates()
        {
            if (_cached) return;
            _partCache.Clear();
            if (breakStages != null)
            {
                foreach (var b in breakStages)
                {
                    if (b == null) continue;
                    foreach (var r in b.GetComponentsInChildren<Renderer>(true))
                    {
                        _partCache.Add(new PartCache
                        {
                            tr = r.transform,
                            scale = r.transform.localScale,
                            sharedMats = r.sharedMaterials,
                            rend = r
                        });
                    }
                }
            }
            _cached = true;
        }

        private void RestoreOriginalStates()
        {
            foreach (var p in _partCache)
            {
                if (p.rend == null) continue;
                p.rend.gameObject.SetActive(true);
                p.rend.sharedMaterials = p.sharedMats; // 원본 공유 머티리얼 복원 (투명 인스턴스 제거)
                if (p.tr != null) p.tr.localScale = p.scale;
            }
        }

        // ── 머티리얼 투명 전환 / alpha ─────────────────────────────────
        private static void MakeTransparent(Material m)
        {
            if (m == null) return;
            // URP Lit / Simple Lit 기준 투명 전환
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            m.SetOverrideTag("RenderType", "Transparent");
            if (m.HasProperty("_SrcBlend")) m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetInt("_ZWrite", 0);
            if (m.HasProperty("_Blend")) m.SetInt("_Blend", 0);
            m.DisableKeyword("_SURFACE_TYPE_OPAQUE");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }

        private static void SetAlpha(Material m, float a)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseColor"))
            {
                var c = m.GetColor("_BaseColor"); c.a = a; m.SetColor("_BaseColor", c);
            }
            else if (m.HasProperty("_Color"))
            {
                var c = m.color; c.a = a; m.color = c;
            }
        }

        private void SetCameraPriority(GameObject vc, int priority)
        {
            if (vc == null) return;
            var cam = vc.GetComponent<Unity.Cinemachine.CinemachineCamera>();
            if (cam != null) cam.Priority = priority;
        }

        private void PlayClip(AudioClip clip)
        {
            if (clip == null || audioSource == null) return;
            audioSource.PlayOneShot(clip);
        }

        private void SpawnHitEffect(Vector3 worldPos)
        {
            if (hitEffectPrefab == null) return;
            var fx = Instantiate(hitEffectPrefab, worldPos, Quaternion.identity);
            fx.SetActive(true);
            float life = 2f;
            foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main; main.loop = false; ps.Play(true);
                float l = main.duration + main.startLifetime.constantMax;
                if (l > life) life = l;
            }
            Destroy(fx, life + 0.5f);
        }

#if UNITY_EDITOR
        [ContextMenu("Force Hammer Tap")]
        private void EditorForceTap() { if (Application.isPlaying && !_locked && !_finished && _stage < 3) StartCoroutine(DoBreakStep()); }
#endif
    }
}
