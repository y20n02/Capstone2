using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

namespace Hanok.Managers
{
    /// <summary>
    /// 게임 전반의 시각·청각 피드백(파티클, 사운드, 화면 효과)을 중앙에서 관리하는 싱글톤 매니저.
    ///
    /// <para>
    /// <b>제공 기능:</b><br/>
    /// - <see cref="PlayHammerEffect(Vector3)"/>: 망치질 위치에 먼지 파티클 + 망치 소리 + 약한 타격 임펄스<br/>
    /// - <see cref="PlayBuildCompleteEffect"/>: 레이어 조립 완료 시 화면 흔들림(Cinemachine Impulse)
    ///   + 전체 화면 플래시 + 축하 음향
    /// </para>
    /// </summary>
    public class EffectManager : MonoBehaviour
    {
        // ----------------------------------------------------------------
        // Singleton
        // ----------------------------------------------------------------

        /// <summary>어디서든 접근 가능한 싱글톤 인스턴스.</summary>
        public static EffectManager Instance { get; private set; }

        // ----------------------------------------------------------------
        // Inspector — 망치질 이펙트
        // ----------------------------------------------------------------

        [Header("망치질 이펙트")]
        [Tooltip("망치질 성공 위치에 재생할 먼지/파편 파티클 프리팹.")]
        [SerializeField] private ParticleSystem hammerDustPrefab;

        [Tooltip("ParticleSystem이 루트가 아닌 VFX 프리팹을 넣을 때 사용합니다. 예: HitEffect_B")]
        [SerializeField] private GameObject hammerEffectPrefab;

        [Tooltip("망치 이펙트가 작게 보일 때 프리팹 인스턴스의 월드 스케일을 키웁니다.")]
        [SerializeField] private float hammerEffectScaleMultiplier = 2.5f;

        [Range(0f, 0.5f)]
        [Tooltip("타격마다 먼지 크기를 ±비율만큼 랜덤하게 흔들어, 매번 똑같이 안 보이게 합니다. 0이면 변화 없음.")]
        [SerializeField] private float hammerEffectScaleJitter = 0.15f;

        [Tooltip("망치질 성공 시 재생할 망치 소리 AudioSource.")]
        [SerializeField] private AudioSource hammerAudioSource;

        [Tooltip("랜덤으로 선택할 망치 소리 클립 배열.")]
        [SerializeField] private AudioClip[] hammerSoundClips;

        [Range(0f, 1f)]
        [SerializeField] private float hammerSoundVolume = 0.85f;

        // ----------------------------------------------------------------
        // Inspector — 망치 타격 임펄스 (타격 손맛)
        // ----------------------------------------------------------------

        [Header("망치 타격 임펄스")]
        [Tooltip("망치질 한 번마다 약한 카메라 흔들림을 줄지 여부. '뚱땅' 타격 손맛용.")]
        [SerializeField] private bool hammerImpulseEnabled = true;

        [Range(0f, 1f)]
        [Tooltip("망치질 한 번당 카메라 임펄스 세기. 완성 흔들림(impulseForce)보다 약하게 두세요.")]
        [SerializeField] private float hammerImpulseForce = 0.12f;

        // ----------------------------------------------------------------
        // Inspector — 완성 효과: 카메라 흔들림
        // ----------------------------------------------------------------

        [Header("완성 효과 — 카메라 흔들림")]
        [Tooltip("CinemachineImpulseSource 컴포넌트. 같은 GameObject에 추가 후 연결. (망치 타격·완성 흔들림 공용)")]
        [SerializeField] private CinemachineImpulseSource impulseSource;

        [Range(0f, 3f)]
        [SerializeField] private float impulseForce = 0.5f;

        // ----------------------------------------------------------------
        // Inspector — 완성 효과: 화면 플래시
        // ----------------------------------------------------------------

        [Header("완성 효과 — 화면 플래시")]
        [Tooltip("전체 화면 플래시에 사용할 CanvasGroup (흰색 Image 위에 부착).")]
        [SerializeField] private CanvasGroup flashOverlay;

        [Range(0f, 1f)]
        [SerializeField] private float flashPeakAlpha = 0.4f;

        [Range(0.1f, 1.5f)]
        [SerializeField] private float flashDuration = 0.35f;

        // ----------------------------------------------------------------
        // Inspector — 완성 효과: 사운드
        // ----------------------------------------------------------------

        [Header("완성 효과 — 사운드")]
        [Tooltip("조립 완료 시 재생할 축하 음향.")]
        [SerializeField] private AudioSource completeSoundSource;

        [SerializeField] private AudioClip completeSoundClip;

        // ----------------------------------------------------------------
        // Runtime State
        // ----------------------------------------------------------------

        private Coroutine _flashCoroutine;

        // ----------------------------------------------------------------
        // Unity Lifecycle
        // ----------------------------------------------------------------

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            if (impulseSource == null)
                impulseSource = GetComponent<CinemachineImpulseSource>();

            if (flashOverlay != null)
                flashOverlay.alpha = 0f;
        }

        // ----------------------------------------------------------------
        // Public API
        // ----------------------------------------------------------------

        /// <summary>
        /// 지정 위치에 먼지 파티클을 생성하고 망치 소리 + 약한 타격 임펄스를 재생한다.
        /// <c>BuildModule.OnPlacementComplete()</c> 등에서 자동 호출된다.
        /// </summary>
        /// <param name="position">파티클을 생성할 월드 좌표.</param>
        public void PlayHammerEffect(Vector3 position) => PlayHammerEffect(position, 1f);

        /// <summary>
        /// <see cref="PlayHammerEffect(Vector3)"/> 와 동일하되, 부재 크기에 맞춰 먼지 크기를 조절한다.
        /// 큰 부재(대들보·도리 등)는 1보다 크게, 작은 부재(소로 등)는 1보다 작게 넘기면 된다.
        /// </summary>
        /// <param name="position">파티클을 생성할 월드 좌표.</param>
        /// <param name="partScale">부재별 먼지 크기 배율 (1 = 기본).</param>
        public void PlayHammerEffect(Vector3 position, float partScale)
        {
            SpawnDustParticle(position, partScale);
            PlayRandomHammerSound();
            TriggerHammerImpulse();
        }

        /// <summary>
        /// 한 레이어 조립 완료 시의 축하 이펙트를 재생한다.
        /// 카메라 흔들림 + 화면 플래시 + 축하 음향을 동시에 처리한다.
        /// </summary>
        public void PlayBuildCompleteEffect()
        {
            TriggerCameraShake();
            TriggerScreenFlash();
            PlayCompleteSound();
        }

        // ----------------------------------------------------------------
        // Private — 망치질 이펙트
        // ----------------------------------------------------------------

        private void SpawnDustParticle(Vector3 position, float partScale)
        {
            float jitter = hammerEffectScaleJitter > 0f
                ? 1f + Random.Range(-hammerEffectScaleJitter, hammerEffectScaleJitter)
                : 1f;
            float scale = hammerEffectScaleMultiplier * Mathf.Max(0.01f, partScale) * jitter;

            if (hammerEffectPrefab != null)
            {
                GameObject effect = Instantiate(hammerEffectPrefab, position, Quaternion.identity);
                effect.transform.localScale *= scale;
                Destroy(effect, 3f);
                return;
            }

            if (hammerDustPrefab == null) return;

            ParticleSystem dust = Instantiate(hammerDustPrefab, position, Quaternion.identity);
            dust.transform.localScale *= scale;
            dust.Play();
            Destroy(dust.gameObject, dust.main.duration + dust.main.startLifetime.constantMax);
        }

        private void PlayRandomHammerSound()
        {
            if (hammerAudioSource == null)
                return;

            if (hammerSoundClips != null && hammerSoundClips.Length > 0)
            {
                int index = Random.Range(0, hammerSoundClips.Length);
                hammerAudioSource.PlayOneShot(hammerSoundClips[index], hammerSoundVolume);
                return;
            }

            if (hammerAudioSource.clip != null)
                hammerAudioSource.PlayOneShot(hammerAudioSource.clip, hammerSoundVolume);
        }

        private void TriggerHammerImpulse()
        {
            if (!hammerImpulseEnabled || impulseSource == null) return;
            impulseSource.GenerateImpulse(hammerImpulseForce);
        }

        // ----------------------------------------------------------------
        // Private — 완성 효과
        // ----------------------------------------------------------------

        private void TriggerCameraShake()
        {
            if (impulseSource == null)
            {
                Debug.LogWarning("[EffectManager] CinemachineImpulseSource가 연결되지 않았습니다.");
                return;
            }
            impulseSource.GenerateImpulse(impulseForce);
        }

        private void TriggerScreenFlash()
        {
            if (flashOverlay == null) return;

            if (_flashCoroutine != null)
                StopCoroutine(_flashCoroutine);

            _flashCoroutine = StartCoroutine(FlashRoutine());
        }

        private IEnumerator FlashRoutine()
        {
            float half = flashDuration * 0.5f;
            float elapsed = 0f;

            while (elapsed < half)
            {
                elapsed += Time.deltaTime;
                flashOverlay.alpha = Mathf.Lerp(0f, flashPeakAlpha, elapsed / half);
                yield return null;
            }

            elapsed = 0f;

            while (elapsed < half)
            {
                elapsed += Time.deltaTime;
                flashOverlay.alpha = Mathf.Lerp(flashPeakAlpha, 0f, elapsed / half);
                yield return null;
            }

            flashOverlay.alpha = 0f;
            _flashCoroutine = null;
        }

        private void PlayCompleteSound()
        {
            if (completeSoundSource != null && completeSoundClip != null)
                completeSoundSource.PlayOneShot(completeSoundClip);
        }
    }
}
