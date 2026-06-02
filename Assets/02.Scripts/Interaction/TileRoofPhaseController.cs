using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Hanok.Interaction
{
    /// <summary>
    /// ⑮ 기와 배열 페이즈.
    /// Auto_Tile_hammer1~6이 순서대로 (일부는 동시에) 뚝딱뚝딱하면서 기와지붕_껍데기1~6이 효과와 함께 등장.
    /// 흐름:
    ///   1. hammer1 → 껍데기4
    ///   2. hammer2 → 껍데기5
    ///   3. hammer5 → 껍데기3 (2와 거의 동시)
    ///   4. hammer3 → 껍데기2 (이때 카메라 VC_Tile_1 → VC_Tile_2 전환)
    ///   5. hammer6 → 껍데기1 (4와 거의 동시)
    ///   6. hammer4 → 껍데기6 (마지막)
    /// </summary>
    [DisallowMultipleComponent]
    public class TileRoofPhaseController : MonoBehaviour
    {
        [System.Serializable]
        public class TileStep
        {
            [Tooltip("뚝딱뚝딱할 망치 (Auto_Tile_hammerN).")]
            public GameObject hammer;

            [Tooltip("뿅하고 등장할 껍데기 GameObject.")]
            public GameObject cover;

            [Tooltip("이 step에서 재생할 파티클 효과 GameObject (씬에 위치 미리 잡아둔 vfx). 비워두면 컨트롤러의 popParticlePrefab 사용.")]
            public GameObject vfx;

            [Tooltip("이 step에서 cover와 함께 SetActive(true)할 추가 GameObject들 (예: 합각지붕, 용마루).")]
            public List<GameObject> additionalCovers = new List<GameObject>();

            [Tooltip("ON이면 이전 step과 동시에 시작 (대기 안 함).")]
            public bool simultaneousWithPrev = false;

            [Tooltip("ON이면 이 step 시작 시점에 카메라 전환 시작.")]
            public bool triggerCameraSwitchHere = false;

            [Header("이 망치 전용 회전 (비워두면 컨트롤러 기본값 사용)")]
            [Tooltip("스윙 축 (월드). (0,0,0)이면 컨트롤러의 strikeAxisWorld 사용.")]
            public Vector3 axisOverride = Vector3.zero;

            [Tooltip("스윙 각도 (도). 0이면 컨트롤러 기본값 사용. 음수 입력해서 반대 방향도 가능.")]
            public float angleOverride = 0f;

            [Tooltip("Y축 오프셋 (도). 컨트롤러 기본값 무시하고 이 값 사용 (NaN 못 쓰니까 항상 적용).")]
            public bool useYOffsetOverride = false;
            public float yOffsetOverride = 0f;
        }

        [Header("── Sequence Steps ──")]
        public List<TileStep> steps = new List<TileStep>();

        [Header("── Hammer Swing ──")]
        public int strikesPerStep = 2;
        public float strikeRaiseDuration = 0.15f;
        public float strikeHitDuration = 0.08f;
        public float strikeReturnDuration = 0.15f;
        public float strikeAngle = 35f;
        public Vector3 strikeAxisWorld = Vector3.right;
        public float yOffsetAngle = 0f;

        [Header("── Pop Effect ──")]
        [Tooltip("ON: scale 0→1 애니메이션. OFF: 즉시 풀 크기로 등장 (제자리에서 뿅).")]
        public bool useScalePop = false;
        public float popDuration = 0.3f;

        [Tooltip("등장 시 터지는 파티클 prefab (없으면 코드로 간단한 burst 생성).")]
        public ParticleSystem popParticlePrefab;

        [Tooltip("코드 생성 파티클 색상.")]
        public Color popParticleColor = new Color(1f, 0.9f, 0.6f, 1f);

        [Tooltip("코드 생성 파티클 한 번에 몇 개.")]
        public int popParticleCount = 50;

        [Tooltip("파티클 비행 속도.")]
        public float popParticleSpeed = 6f;

        [Tooltip("파티클 수명 (초).")]
        public float popParticleLifetime = 0.7f;

        [Tooltip("파티클 크기.")]
        public float popParticleSize = 0.3f;

        [Header("── Timing ──")]
        public float gapBetweenSteps = 0.4f;
        public float advanceDelay = 1.5f;

        [Header("── Camera ──")]
        public GameObject vcTile1;
        public GameObject vcTile2;
        [Tooltip("이 priority 값 차이로 Cinemachine이 블렌드 결정.")]
        public int activePriority = 20;
        public int inactivePriority = 0;

        [Header("── Audio ──")]
        public AudioSource audioSource;
        public AudioClip clipHammerStrike;
        public AudioClip clipPopAppear;

        [Header("── Events ──")]
        public UnityEvent OnSequenceComplete;

        private bool _running;

        void OnEnable()
        {
            // 초기화(숨기기)는 _running 가드와 무관하게 매번 수행 —
            // 페이즈 재진입/타이밍 문제로 용마루 등이 숨겨지지 않고 처음부터 보이던 버그 방지.
            foreach (var step in steps)
            {
                if (step.hammer != null) step.hammer.SetActive(false);
                if (step.cover != null) step.cover.SetActive(false);
                if (step.additionalCovers != null)
                {
                    foreach (var extra in step.additionalCovers)
                        if (extra != null) extra.SetActive(false);
                }
            }

            if (_running) return;
            _running = true;
            SetCameraPriority(vcTile1, activePriority);
            SetCameraPriority(vcTile2, inactivePriority);
            StartCoroutine(RunSequence());
        }

        IEnumerator RunSequence()
        {
            // 약간의 진입 대기 (블렌드 안정화)
            yield return new WaitForSeconds(0.8f);

            var pending = new List<Coroutine>();
            for (int i = 0; i < steps.Count; i++)
            {
                var step = steps[i];

                // 이전 step과 동시 진행이 아니면 이전 step 끝날 때까지 대기
                if (!step.simultaneousWithPrev)
                {
                    foreach (var c in pending) if (c != null) yield return c;
                    pending.Clear();
                    if (i > 0 && gapBetweenSteps > 0f) yield return new WaitForSeconds(gapBetweenSteps);
                }

                // 카메라 전환 시점
                if (step.triggerCameraSwitchHere)
                {
                    SetCameraPriority(vcTile1, inactivePriority);
                    SetCameraPriority(vcTile2, activePriority);
                }

                pending.Add(StartCoroutine(RunStep(step)));
            }
            // 마지막 step 끝까지 대기
            foreach (var c in pending) if (c != null) yield return c;

            if (advanceDelay > 0f) yield return new WaitForSeconds(advanceDelay);
            OnSequenceComplete?.Invoke();
            if (ScenarioManager.Instance != null) ScenarioManager.Instance.AdvancePhase();
        }

        IEnumerator RunStep(TileStep step)
        {
            // 1) 망치 등장
            if (step.hammer != null) step.hammer.SetActive(true);

            // step별 회전 설정 (override 또는 컨트롤러 기본값)
            Vector3 axis = step.axisOverride.sqrMagnitude > 1e-4f ? step.axisOverride : strikeAxisWorld;
            float angle = Mathf.Abs(step.angleOverride) > 0.01f ? step.angleOverride : strikeAngle;
            float yOff = step.useYOffsetOverride ? step.yOffsetOverride : yOffsetAngle;

            // 2) 뚝딱뚝딱
            for (int k = 0; k < strikesPerStep; k++)
            {
                yield return HammerStrike(step.hammer, axis, angle, yOff);
                PlayClip(clipHammerStrike);
            }
            yield return new WaitForSeconds(0.1f);

            // 3) 껍데기 등장 — 파티클 + (옵션) scale pop + 사운드
            if (step.cover != null)
            {
                step.cover.SetActive(true);
                // 추가 부재들도 같이 활성화 (합각지붕, 용마루 등)
                if (step.additionalCovers != null)
                {
                    foreach (var extra in step.additionalCovers)
                    {
                        if (extra != null) extra.SetActive(true);
                    }
                }
                // step.vfx가 있으면 그것 활성화/Play, 없으면 코드 spawn
                if (step.vfx != null) PlaySceneVfx(step.vfx);
                else SpawnPopParticles(GetBoundsCenter(step.cover));
                PlayClip(clipPopAppear);
                if (useScalePop) yield return PopIn(step.cover.transform);
            }

            // 4) 망치 숨김
            if (step.hammer != null) step.hammer.SetActive(false);
        }

        IEnumerator HammerStrike(GameObject hammer, Vector3 axisIn, float angle, float yOff)
        {
            if (hammer == null) yield break;
            var h = hammer.transform;
            Vector3 axis = axisIn.sqrMagnitude < 1e-4f ? Vector3.right : axisIn.normalized;
            Quaternion yOffsetRot = Quaternion.AngleAxis(yOff, Vector3.up);
            Quaternion baseRot = yOffsetRot * h.rotation;
            Quaternion raisedRot = Quaternion.AngleAxis(-angle, axis) * baseRot;
            Quaternion hitRot = Quaternion.AngleAxis(angle * 0.4f, axis) * baseRot;

            // raise
            float e = 0f;
            while (e < strikeRaiseDuration)
            {
                e += Time.deltaTime;
                float u = Mathf.Clamp01(e / strikeRaiseDuration);
                float eu = 1f - (1f - u) * (1f - u);
                h.rotation = Quaternion.Slerp(baseRot, raisedRot, eu);
                yield return null;
            }
            h.rotation = raisedRot;
            // hit
            e = 0f;
            while (e < strikeHitDuration)
            {
                e += Time.deltaTime;
                float u = Mathf.Clamp01(e / strikeHitDuration);
                h.rotation = Quaternion.Slerp(raisedRot, hitRot, u * u);
                yield return null;
            }
            h.rotation = hitRot;
            yield return new WaitForSeconds(0.04f);
            // return
            e = 0f;
            while (e < strikeReturnDuration)
            {
                e += Time.deltaTime;
                float u = Mathf.Clamp01(e / strikeReturnDuration);
                h.rotation = Quaternion.Slerp(hitRot, baseRot, u);
                yield return null;
            }
            h.rotation = baseRot;
        }

        IEnumerator PopIn(Transform t)
        {
            Vector3 finalScale = t.localScale;
            if (finalScale.sqrMagnitude < 1e-6f) finalScale = Vector3.one;
            t.localScale = Vector3.zero;
            float e = 0f;
            while (e < popDuration)
            {
                e += Time.deltaTime;
                float u = Mathf.Clamp01(e / popDuration);
                // EaseOutBack feel (살짝 튕김)
                float s = 1f - Mathf.Pow(1f - u, 3f);
                float overshoot = 1.1f * s - 0.1f * Mathf.Pow(s, 2f);
                t.localScale = finalScale * overshoot;
                yield return null;
            }
            t.localScale = finalScale;
        }

        void PlaySceneVfx(GameObject vfx)
        {
            vfx.SetActive(true);
            // 모든 ParticleSystem: looping OFF + stop + play (한 번만)
            var pss = vfx.GetComponentsInChildren<ParticleSystem>(true);
            float maxLifetime = 0f;
            foreach (var ps in pss)
            {
                var main = ps.main;
                main.loop = false;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.Play(true);
                // 가장 긴 lifetime 추적 (끝나면 자동 비활성화 위해)
                float life = main.startLifetime.constantMax + main.duration;
                if (life > maxLifetime) maxLifetime = life;
            }
            // 끝나면 비활성화
            if (maxLifetime > 0f) StartCoroutine(DeactivateAfter(vfx, maxLifetime + 0.5f));
        }

        IEnumerator DeactivateAfter(GameObject go, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (go != null) go.SetActive(false);
        }

        Vector3 GetBoundsCenter(GameObject go)
        {
            var rends = go.GetComponentsInChildren<Renderer>(true);
            if (rends.Length == 0) return go.transform.position;
            Bounds b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
            return b.center;
        }

        void SpawnPopParticles(Vector3 worldPos)
        {
            // 옵션 A: prefab 사용
            if (popParticlePrefab != null)
            {
                var ps = Instantiate(popParticlePrefab, worldPos, Quaternion.identity);
                ps.Play();
                Destroy(ps.gameObject, popParticleLifetime + 1f);
                return;
            }

            // 옵션 B: 코드로 즉석 ParticleSystem 생성 (간단한 사방으로 흩어지는 burst)
            var holder = new GameObject("PopBurst");
            holder.transform.position = worldPos;
            var ps2 = holder.AddComponent<ParticleSystem>();
            var main = ps2.main;
            main.duration = 0.5f;
            main.loop = false;
            main.startLifetime = popParticleLifetime;
            main.startSpeed = popParticleSpeed;
            main.startSize = popParticleSize;
            main.startColor = popParticleColor;
            main.gravityModifier = 0.3f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = popParticleCount * 2;
            var emission = ps2.emission;
            emission.rateOverTime = 0f;
            var burst = new ParticleSystem.Burst(0f, popParticleCount);
            emission.SetBursts(new[] { burst });
            var shape = ps2.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.5f;
            var colOverLife = ps2.colorOverLifetime;
            colOverLife.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(popParticleColor, 0f), new GradientColorKey(popParticleColor, 0.7f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.5f), new GradientAlphaKey(0f, 1f) }
            );
            colOverLife.color = gradient;
            // 기본 머티리얼 (Default-Particle)
            var renderer = ps2.GetComponent<ParticleSystemRenderer>();
            renderer.material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            renderer.material.SetFloat("_Surface", 1f); // transparent
            ps2.Play();
            Destroy(holder, popParticleLifetime + 1f);
        }

        void SetCameraPriority(GameObject vc, int priority)
        {
            if (vc == null) return;
            var cam = vc.GetComponent<Unity.Cinemachine.CinemachineCamera>();
            if (cam != null) cam.Priority = priority;
        }

        void PlayClip(AudioClip clip)
        {
            if (clip == null || audioSource == null) return;
            audioSource.PlayOneShot(clip);
        }
    }
}
