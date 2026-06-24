using UnityEngine;
using UnityEngine.Events;
using System.Collections;
using Hanok.UI;

public class ButterflyPathLand : MonoBehaviour
{
    [Header("Path Settings")]
    public Transform[] waypoints;
    public float flySpeed = 2f;
    public float rotateSpeed = 5f;
    public float arriveDistance = 0.05f;

    [Header("Animation")]
    public Animator animator;

    [Header("Landing Effect")]
    public ParticleSystem glowParticle;

    [Tooltip("Prefab particle used when the butterfly transforms into Nabijang. If empty, it is loaded from Resources.")]
    public ParticleSystem glowParticlePrefab;

    [Tooltip("Resources path for the Nabijang transform particle prefab.")]
    public string glowParticleResourcePath = "Nabijang/Butterfly_Glow_Particle1";

    [Tooltip("Seconds before a spawned transform particle instance is destroyed.")]
    public float spawnedParticleDestroyDelay = 6f;

    [Tooltip("Delay after landing before the particle effect starts.")]
    public float particleDelay = 1.0f;

    [Tooltip("Delay after landing before the butterfly disappears.")]
    public float butterflyDisappearDelay = 4.0f;

    [Tooltip("Delay after the butterfly disappears before the Nabijang model appears.")]
    public float nabijangAppearDelay = 0.0f;

    [Header("Nabijang Model")]
    public GameObject nabijangModel;

    [Header("Butterfly Renderers To Hide")]
    public Renderer[] butterflyRenderers;

    private int currentIndex = 0;
    private bool hasLanded = false;

    [Header("Phase Advance")]
    public bool autoAdvancePhase = true;
    public float advanceDelayAfterNabijang = 2f;

    [Header("Events")]
    [Tooltip("나비장 모델이 등장한 직후 발화. NabijangGuidePanel의 GraphicGroupFader.FadeIn 등을 연결.")]
    public UnityEvent onNabijangAppeared;

    [Header("Guide UI")]
    [Tooltip("NabijangGuidePanel fader. If empty, this is found by name at runtime.")]
    public GraphicGroupFader nabijangGuideBoxFader;
    public bool hideGuideBoxUntilTransform = true;
    public bool revealGuideBoxWhenParticleStarts = true;
    [Tooltip("Extra delay after the particle starts before the Nabijang guide box fades in.")]
    public float guideBoxRevealDelay = 0.5f;

    [Header("Sound Effects")]
    [Tooltip("효과음 재생용 AudioSource. 비우면 자동으로 추가됨.")]
    public AudioSource sfxAudioSource;
    [Tooltip("나비가 앉아 파티클이 터지며 나비장으로 변신할 때 재생할 효과음 (나비 변신).")]
    public AudioClip transformClip;
    [Range(0f, 1f)]
    public float sfxVolume = 1f;

    private bool _guideBoxRevealed;
    private Coroutine _guideBoxRevealRoutine;
    private ParticleSystem _loadedGlowParticlePrefab;


    void OnEnable()
    {
        _guideBoxRevealed = false;
        _guideBoxRevealRoutine = null;
        if (hideGuideBoxUntilTransform)
            SetNabijangGuideBoxAlpha(0f);
    }

    void OnDisable()
    {
        if (_guideBoxRevealRoutine != null)
        {
            StopCoroutine(_guideBoxRevealRoutine);
            _guideBoxRevealRoutine = null;
        }
    }

    void Start()
    {
        EnsureSfxSource();

        if (animator == null)
            animator = GetComponent<Animator>();

        if (animator != null)
        {
            animator.SetBool("fly", true);
            animator.SetBool("landing", false);
            animator.SetBool("eat", false);
        }

        if (glowParticle != null)
        {
            glowParticle.Stop();
        }

        // Hide the Nabijang model at the start.
        if (nabijangModel != null)
        {
            nabijangModel.SetActive(false);
        }

        // Show the butterfly at the start.
        SetButterflyVisible(true);

        if (hideGuideBoxUntilTransform)
            SetNabijangGuideBoxAlpha(0f);
    }

    void Update()
    {
        if (hasLanded || waypoints == null || waypoints.Length == 0)
            return;

        Transform target = waypoints[currentIndex];

        Vector3 dir = target.position - transform.position;

        if (dir.sqrMagnitude > 0.0001f)
        {
            Quaternion lookRot = Quaternion.LookRotation(dir);
            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                lookRot,
                rotateSpeed * Time.deltaTime
            );
        }

        float currentSpeed = flySpeed;

        // Slow down near the final landing point.
        if (currentIndex == waypoints.Length - 1)
        {
            float distanceToLand = Vector3.Distance(transform.position, target.position);

            if (distanceToLand < 1.0f)
            {
                currentSpeed = Mathf.Lerp(0.1f, flySpeed, distanceToLand / 1.0f);
            }
        }

        transform.position = Vector3.MoveTowards(
            transform.position,
            target.position,
            currentSpeed * Time.deltaTime
        );

        if (Vector3.Distance(transform.position, target.position) <= arriveDistance)
        {
            if (currentIndex == waypoints.Length - 1)
            {
                Land(target);
            }
            else
            {
                currentIndex++;
            }
        }
    }

    void Land(Transform landPoint)
    {
        hasLanded = true;

        transform.position = landPoint.position;
        transform.rotation = landPoint.rotation;

        if (animator != null)
        {
            animator.SetBool("fly", false);
            animator.SetBool("landing", true);
        }

        if (glowParticle != null)
        {
            StartCoroutine(PlayParticleAfterDelay());
        }

        StartCoroutine(DisappearButterflyAndShowNabijang());
    }

    IEnumerator PlayParticleAfterDelay()
    {
        yield return new WaitForSeconds(particleDelay);

        ParticleSystem playedParticle = PlayTransformParticle();
        if (playedParticle != null)
        {
            if (revealGuideBoxWhenParticleStarts)
                ScheduleNabijangGuideBoxReveal();

            // 파티클이 터지며 나비장으로 변신 — '나비 변신' 효과음.
            PlaySfx(transformClip);

            // 변신하는 순간 배경음(BGM)을 잠깐 줄였다가 원래 볼륨으로 복귀시킨다(덕킹).
            BGMManager.Instance?.DuckMomentary();
        }
    }

    ParticleSystem PlayTransformParticle()
    {
        ParticleSystem prefab = ResolveGlowParticlePrefab();
        if (prefab != null)
        {
            ParticleSystem spawned = Instantiate(prefab, transform.position, prefab.transform.rotation);
            spawned.name = prefab.name;
            spawned.transform.localScale = prefab.transform.localScale;
            spawned.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            spawned.Play(true);
            Destroy(spawned.gameObject, Mathf.Max(0.1f, spawnedParticleDestroyDelay));
            return spawned;
        }

        if (glowParticle == null)
            return null;

        glowParticle.transform.position = transform.position;
        glowParticle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        glowParticle.Play(true);
        return glowParticle;
    }

    ParticleSystem ResolveGlowParticlePrefab()
    {
        if (glowParticlePrefab != null)
            return glowParticlePrefab;

        if (_loadedGlowParticlePrefab != null)
            return _loadedGlowParticlePrefab;

        string path = string.IsNullOrWhiteSpace(glowParticleResourcePath)
            ? "Nabijang/Butterfly_Glow_Particle1"
            : glowParticleResourcePath;

        _loadedGlowParticlePrefab = Resources.Load<ParticleSystem>(path);
        if (_loadedGlowParticlePrefab != null)
            return _loadedGlowParticlePrefab;

        GameObject prefabObject = Resources.Load<GameObject>(path);
        if (prefabObject != null)
            _loadedGlowParticlePrefab = prefabObject.GetComponentInChildren<ParticleSystem>(true);

        return _loadedGlowParticlePrefab;
    }

    IEnumerator DisappearButterflyAndShowNabijang()
    {
        // Wait before hiding the butterfly.
        yield return new WaitForSeconds(butterflyDisappearDelay);

        // Hide the butterfly.
        SetButterflyVisible(false);

        // Wait before showing the Nabijang model.
        yield return new WaitForSeconds(nabijangAppearDelay);

        // Show the Nabijang model.
        if (nabijangModel != null)
        {
            nabijangModel.SetActive(true);
            Debug.Log("Nabijang model appeared.");
            onNabijangAppeared?.Invoke();
            if (autoAdvancePhase) StartCoroutine(AdvanceAfterDelay());
        }
        else
        {
            Debug.LogWarning("Nabijang model is not assigned.");
        }
    }

    void SetButterflyVisible(bool visible)
    {
        if (butterflyRenderers == null)
            return;

        foreach (Renderer renderer in butterflyRenderers)
        {
            if (renderer != null)
            {
                renderer.enabled = visible;
            }
        }
    }

    void EnsureSfxSource()
    {
        if (sfxAudioSource == null)
        {
            sfxAudioSource = GetComponent<AudioSource>();
            if (sfxAudioSource == null) sfxAudioSource = gameObject.AddComponent<AudioSource>();
        }
        sfxAudioSource.playOnAwake = false;
    }

    void PlaySfx(AudioClip clip)
    {
        if (clip != null && sfxAudioSource != null)
            sfxAudioSource.PlayOneShot(clip, sfxVolume);
    }

    void RevealNabijangGuideBox()
    {
        if (_guideBoxRevealed) return;
        _guideBoxRevealed = true;

        GraphicGroupFader fader = ResolveNabijangGuideBoxFader();
        if (fader != null)
            fader.FadeIn();
    }

    void ScheduleNabijangGuideBoxReveal()
    {
        if (_guideBoxRevealed) return;

        if (_guideBoxRevealRoutine != null)
            StopCoroutine(_guideBoxRevealRoutine);

        if (guideBoxRevealDelay <= 0f)
        {
            RevealNabijangGuideBox();
            return;
        }

        _guideBoxRevealRoutine = StartCoroutine(RevealNabijangGuideBoxAfterDelay());
    }

    IEnumerator RevealNabijangGuideBoxAfterDelay()
    {
        yield return new WaitForSeconds(guideBoxRevealDelay);
        _guideBoxRevealRoutine = null;
        RevealNabijangGuideBox();
    }

    void SetNabijangGuideBoxAlpha(float alpha)
    {
        GraphicGroupFader fader = ResolveNabijangGuideBoxFader();
        if (fader != null)
            fader.SetAlpha(alpha);
    }

    GraphicGroupFader ResolveNabijangGuideBoxFader()
    {
        if (nabijangGuideBoxFader != null)
            return nabijangGuideBoxFader;

        var faders = FindObjectsByType<GraphicGroupFader>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var fader in faders)
        {
            if (fader != null && fader.gameObject.name == "NabijangGuidePanel")
            {
                nabijangGuideBoxFader = fader;
                return nabijangGuideBoxFader;
            }
        }

        return null;
    }

    IEnumerator AdvanceAfterDelay()
    {
        yield return new WaitForSeconds(advanceDelayAfterNabijang);
        if (ScenarioManager.Instance != null)
        {
            // 현재 페이즈가 Nabijang일 때만 진행 — 다른 페이즈(기단 등) 중 나비 연출이
            // 끝나면서 엉뚱하게 페이즈를 건너뛰는 것 방지.
            if (ScenarioManager.Instance.CurrentPhase != ScenarioManager.ScenarioPhase.Nabijang)
            {
                Debug.Log($"[ButterflyPathLand] 현재 페이즈가 Nabijang이 아님 ({ScenarioManager.Instance.CurrentPhase}) → AdvancePhase 취소");
                yield break;
            }
            Debug.Log("[ButterflyPathLand] Nabijang done -> AdvancePhase");
            ScenarioManager.Instance.AdvancePhase();
        }
    }
}
