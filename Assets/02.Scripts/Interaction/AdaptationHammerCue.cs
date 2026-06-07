using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using Hanok.UI;

namespace Hanok.Interaction
{
    /// <summary>
    /// 기단 페이즈 진행에 따라 안내 UI(액션 안내문 PNG + 손동작 영상)를 단계별로 교체한다.
    ///
    /// 흐름:
    ///  1) 기단 페이즈 진입 → 기본 안내 (FloorScaleController 가이드)
    ///  2) tier가 triggerTier(기본 2) 이상 도달 → "손을 펴고 기다리면 망치를…" 안내 + Hammer_summon 영상 1회
    ///  3) 망치 모드 ON(망치가 손에 등장) → "지금 이대로 고정하려면 망치를 세 번…" 안내 + Hammer_swing 영상 3회
    /// </summary>
    [DisallowMultipleComponent]
    public class AdaptationHammerCue : MonoBehaviour
    {
        [Header("Source Controllers")]
        public FloorScaleController floor;
        public HammerModeController hammerMode;

        [Header("Targets")]
        [Tooltip("AdaptationGuidePanel/ActionButton/ActionImage의 Image (안내문 PNG 표시).")]
        public Image actionImage;
        [Tooltip("AdaptationHandVideo의 MotionDemoVideo (영상 + 페이드 처리).")]
        public MotionDemoVideo demoVideo;

        [Header("Stage 2 — Tier 도달 (망치 소환 안내)")]
        public Sprite tier2Sprite;
        public VideoClip tier2Clip;
        [Tooltip("Stage 2 영상 재생 횟수 (기본 1회).")]
        public int tier2PlayCount = 1;
        [Tooltip("이 tier 이상 도달 시 Stage 2로 전환.")]
        public int triggerTier = 2;

        [Header("Stage 3 — 망치 등장 (망치질 안내)")]
        public Sprite hammerSwingSprite;
        public VideoClip hammerSwingClip;
        [Tooltip("Stage 3 영상 재생 횟수 (기본 3회).")]
        public int hammerSwingPlayCount = 3;

        [Header("Debug")]
        public bool logTransitions = false;

        private bool _stage2Shown;
        private bool _stage3Shown;
        private bool _prevHammerMode;

        private void OnEnable()
        {
            _stage2Shown = false;
            _stage3Shown = false;
            _prevHammerMode = false;
            if (floor != null) floor.onTierChanged.AddListener(HandleTierChanged);
        }

        private void OnDisable()
        {
            if (floor != null) floor.onTierChanged.RemoveListener(HandleTierChanged);
        }

        private void Update()
        {
            // Stage 3 — 망치 모드 ON 시 (망치가 손에 등장) — Stage 2를 거친 뒤에만 발화
            if (hammerMode != null)
            {
                bool hm = hammerMode.IsHammerMode;
                if (hm && !_prevHammerMode && _stage2Shown && !_stage3Shown)
                {
                    _stage3Shown = true;
                    Show("Stage 3 (망치질)", hammerSwingSprite, hammerSwingClip, hammerSwingPlayCount);
                }
                _prevHammerMode = hm;
            }
        }

        private void HandleTierChanged(int tier)
        {
            if (!_stage2Shown && tier >= triggerTier)
            {
                _stage2Shown = true;
                Show("Stage 2 (망치 소환)", tier2Sprite, tier2Clip, tier2PlayCount);
            }
        }

        private void Show(string label, Sprite sprite, VideoClip clip, int playCount)
        {
            if (logTransitions) Debug.Log($"[AdaptationHammerCue] {label}");
            if (actionImage != null && sprite != null) actionImage.sprite = sprite;
            if (demoVideo != null)
            {
                if (clip != null && demoVideo.player != null) demoVideo.player.clip = clip;
                demoVideo.playCount = Mathf.Max(1, playCount);
                demoVideo.PlayDemo();
            }
        }
    }
}
