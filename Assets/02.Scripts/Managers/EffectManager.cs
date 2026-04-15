using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

namespace Hanok.Managers
{
    /// <summary>
    /// 게임 전반의 시각·청각 피드백 이펙트를 중앙에서 관리하는 싱글톤 매니저.
    ///
    /// <para>
    /// <b>제공 기능:</b><br/>
    /// - <see cref="PlayHammerEffect"/>: 망치질 위치에 먼지 파티클 + 타격음 재생<br/>
    /// - <see cref="PlayBuildCompleteEffect"/>: 레이어 조립 완료 시 화면 흔들림(Cinemachine Impulse)
    ///   + 전체 화면 플래시
    /// </para>
    /// </summary>
    public class EffectManager : MonoBehaviour
    {
        // ──────────────────────────────────────────────
        // Singleton
        // ──────────────────────────────────────────────

        /// <summary>씬 전역에서 접근 가능한 싱글톤 인스턴스.</summary>
        public static EffectManager Instance { get; private set; }

        // ──────────────────────────────────────────────
        // Inspector — 망치 이펙트
        // ──────────────────────────────────────────────

        [Header("망치질 이펙트")]
        [Tooltip("망치질 성공 위치에 재생할 먼지/파편 파티클 프리팹.")]
        [SerializeField] private ParticleSystem hammerDustPrefab;

        [Tooltip("망치질 성공 시 재생할 타격음 AudioSource.")]
        [SerializeField] private AudioSource hammerAudioSource;

        [Tooltip("랜덤으로 선택될 타격음 클립 배열.")]
        [SerializeField] private AudioClip[] hammerSoundClips;

        [Range(0f, 1f)]
        [SerializeField] private float hammerSoundVolume = 0.85f;

        // ──────────────────────────────────────────────
        // Inspector — 조립 완료 이펙트
        // ──────────────────────────────────────────────

        [Header("조립 완료 이펙트 — 카메라 흔들림")]
        [Tooltip("CinemachineImpulseSource 컴포넌트. 같은 GameObject에 추가 후 연결.")]
        [SerializeField] private CinemachineImpulseSource impulseSource;

        [Range(0f, 3f)]
        [SerializeField] private float impulseForce = 0.5f;

        [Header("조립 완료 이펙트 — 화면 플래시")]
        [Tooltip("전체 화면 플래시에 사용할 CanvasGroup (흰색 Image 위에 부착).")]
        [SerializeField] private CanvasGroup flashOverlay;

        [Range(0f, 1f)]
        [SerializeField] private float flashPeakAlpha = 0.4f;

        [Range(0.1f, 1.5f)]
        [SerializeField] private float flashDuration = 0.35f;

        [Tooltip("조립 완료 시 재생할 축하 음향.")]
        [SerializeField] private AudioSource completeSoundSource;

        [SerializeField] private AudioClip completeSoundClip;

        // ──────────────────────────────────────────────
        // Runtime State
        // ──────────────────────────────────────────────

        private Coroutine _flashCoroutine;

        // ──────────────────────────────────────────────
        // Unity Lifecycle
        // ──────────────────────────────────────────────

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

        // ──────────────────────────────────────────────
        // Public API
        // ──────────────────────────────────────────────

        /// <summary>
        /// 지정 위치에 먼지 파티클을 생성하고 타격음을 재생한다.
        /// <c>BuildModule.OnPlacementComplete()</c>에서 자동 호출된다.
        /// </summary>
        /// <param name="position">파티클을 생성할 월드 좌표.</param>
        public void PlayHammerEffect(Vector3 position)
        {
            SpawnDustParticle(position);
            PlayRandomHammerSound();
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

        // ──────────────────────────────────────────────
        // Private — 망치 이펙트
        // ──────────────────────────────────────────────

        private void SpawnDustParticle(Vector3 position)
        {
            if (hammerDustPrefab == null) return;

            ParticleSystem dust = Instantiate(hammerDustPrefab, position, Quaternion.identity);
            dust.Play();
            Destroy(dust.gameObject, dust.main.duration + dust.main.startLifetime.constantMax);
        }

        private void PlayRandomHammerSound()
        {
            if (hammerAudioSource == null || hammerSoundClips == null || hammerSoundClips.Length == 0)
                return;

            int index = Random.Range(0, hammerSoundClips.Length);
            hammerAudioSource.PlayOneShot(hammerSoundClips[index], hammerSoundVolume);
        }

        // ──────────────────────────────────────────────
        // Private — 조립 완료 이펙트
        // ──────────────────────────────────────────────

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
