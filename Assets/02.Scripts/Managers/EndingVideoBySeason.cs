using UnityEngine;
using UnityEngine.Video;

namespace Hanok.Managers
{
    /// <summary>
    /// 계절별 엔딩 영상 자동 선택.
    /// 차경에서 그림을 스냅해 계절이 확정되면(SeasonSwitcher.onSeasonChanged) 그 계절의
    /// 엔딩 영상을 EndingSequenceController.videoClip 에 꽂는다. (엔딩 영상 재생 전에 확정됨)
    /// 비어있는 계절 칸은 fallback(임시) 영상을 사용.
    ///
    /// 부착: BorrowedSceneryManager (EndingSequenceController · SeasonSwitcher 와 같은 GO) 권장.
    /// ※ 서명/복귀 등 영상 이후 로직은 계절과 무관하게 전부 동일하다(여기선 영상만 고름).
    /// </summary>
    [DisallowMultipleComponent]
    public class EndingVideoBySeason : MonoBehaviour
    {
        [Header("연결 (비우면 자동 검색)")]
        public EndingSequenceController ending;
        public SeasonSwitcher seasonSwitcher;

        [Header("계절별 엔딩 영상 (책 덮히며 끝나는 영상)")]
        public VideoClip spring;
        public VideoClip summer;
        public VideoClip fall;
        public VideoClip winter;

        [Header("기본/임시 영상 (해당 계절 칸이 비어있을 때)")]
        public VideoClip fallback;

        void OnEnable()
        {
            if (ending == null) ending = GetComponent<EndingSequenceController>();
            if (ending == null) ending = FindFirstObjectByType<EndingSequenceController>(FindObjectsInactive.Include);
            if (seasonSwitcher == null) seasonSwitcher = GetComponent<SeasonSwitcher>();
            if (seasonSwitcher == null) seasonSwitcher = FindFirstObjectByType<SeasonSwitcher>(FindObjectsInactive.Include);

            if (seasonSwitcher != null)
            {
                seasonSwitcher.onSeasonChanged.RemoveListener(ApplySeason);
                seasonSwitcher.onSeasonChanged.AddListener(ApplySeason);
                // 이미 계절이 확정된 상태에서 활성화되면 즉시 반영
                if (seasonSwitcher.SeasonChosen) ApplySeason(seasonSwitcher.CurrentSeason);
            }
            else
            {
                Debug.LogWarning("[EndingVideoBySeason] SeasonSwitcher 를 찾지 못했습니다.", this);
            }
        }

        void OnDisable()
        {
            if (seasonSwitcher != null) seasonSwitcher.onSeasonChanged.RemoveListener(ApplySeason);
        }

        /// <summary>확정된 계절의 영상을 EndingSequenceController.videoClip 에 넣는다.</summary>
        public void ApplySeason(SeasonSwitcher.Season season)
        {
            if (ending == null) return;
            VideoClip clip = null;
            switch (season)
            {
                case SeasonSwitcher.Season.Spring: clip = spring; break;
                case SeasonSwitcher.Season.Summer: clip = summer; break;
                case SeasonSwitcher.Season.Fall:   clip = fall;   break;
                case SeasonSwitcher.Season.Winter: clip = winter; break;
            }
            if (clip == null) clip = fallback;
            if (clip != null) ending.videoClip = clip;
        }
    }
}
