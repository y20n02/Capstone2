using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 차경 계절 전환 관리자.
///
/// 각 계절(봄/여름/가을/겨울)에 대응하는 그룹 GameObject들을 등록해두고,
/// ActivateSeason()이 호출되면 해당 계절 그룹만 켜고 나머지 계절은 모두 끈다.
///
/// 사용 흐름:
///   1. Inspector의 seasons 배열에 계절별 그룹 등록 (예: Summer → "summer" 그룹)
///      - 아직 소스가 없는 계절(봄/가을/겨울)은 objects를 비워두면 됨. 나중에 그림+그룹 받으면 채우기만 하면 동작.
///   2. 그림(PaintingFrame)의 onSnapped 이벤트에:
///        - 파라미터 있는 ActivateSeason(Season) 직접 연결, 또는
///        - 파라미터 없는 ActivateSummer()/ActivateSpring()/ActivateFall()/ActivateWinter() 연결
///   3. 씬 시작 시 defaultSeason만 켜짐 (applyDefaultOnStart=true).
///
/// 그림마다 계절이 다르므로, 그림 액자별로 onSnapped에 해당 계절 메서드를 연결하면
/// "여름 그림 놓으면 여름, 가을 그림 놓으면 가을" 이 자동으로 동작한다.
/// </summary>
public class SeasonSwitcher : MonoBehaviour
{
    public enum Season
    {
        Spring,
        Summer,
        Fall,
        Winter
    }

    [Serializable]
    public class SeasonGroup
    {
        [Tooltip("이 항목이 나타내는 계절")]
        public Season season;

        [Tooltip("이 계절에서 켤 그룹 오브젝트들 (예: summer 그룹 루트). 비워두면 아직 미구현 계절로 간주.")]
        public GameObject[] objects;
    }

    [Header("계절별 그룹")]
    [Tooltip("계절 ↔ 켤 오브젝트 매핑. 같은 계절을 여러 줄에 나눠 넣어도 됨.")]
    public SeasonGroup[] seasons;

    [Header("시작 설정")]
    [Tooltip("씬 시작 시 defaultSeason만 켜고 나머지 끔")]
    public bool applyDefaultOnStart = true;

    [Tooltip("시작 시 적용할 기본 계절")]
    public Season defaultSeason = Season.Summer;

    [Header("디버그")]
    public bool logTransitions = true;

    [Header("이벤트")]
    [Tooltip("계절이 바뀔 때 호출 (활성화된 계절 전달)")]
    public UnityEvent<Season> onSeasonChanged;

    public Season CurrentSeason { get; private set; }

    void Start()
    {
        if (applyDefaultOnStart)
            ActivateSeason(defaultSeason);
    }

    /// <summary>지정한 계절 그룹만 켜고 나머지 계절 그룹은 전부 끈다.</summary>
    public void ActivateSeason(Season season)
    {
        if (seasons == null) return;

        bool foundAny = false;
        foreach (var group in seasons)
        {
            if (group == null || group.objects == null) continue;
            bool on = group.season == season;
            foreach (var go in group.objects)
            {
                if (go == null) continue;
                go.SetActive(on);
                if (on) foundAny = true;
            }
        }

        CurrentSeason = season;

        if (logTransitions)
        {
            if (foundAny)
                Debug.Log($"[SeasonSwitcher] → {season} 계절 활성화");
            else
                Debug.LogWarning($"[SeasonSwitcher] {season} 계절에 등록된 오브젝트가 없습니다 (아직 미구현 계절일 수 있음).");
        }

        onSeasonChanged?.Invoke(season);
    }

    // ──────────────────────────────────────────
    // 인스펙터 UnityEvent용 무인자 헬퍼
    // (PaintingFrame.onSnapped 등에 직접 연결)
    // ──────────────────────────────────────────

    public void ActivateSpring() => ActivateSeason(Season.Spring);
    public void ActivateSummer() => ActivateSeason(Season.Summer);
    public void ActivateFall()   => ActivateSeason(Season.Fall);
    public void ActivateWinter() => ActivateSeason(Season.Winter);

    /// <summary>int(0=봄,1=여름,2=가을,3=겨울)로 계절 전환. 드롭다운/버튼 인덱스 연결용.</summary>
    public void ActivateSeasonByIndex(int index)
    {
        if (index < 0 || index > 3)
        {
            Debug.LogWarning($"[SeasonSwitcher] 잘못된 계절 인덱스: {index} (0~3만 유효)");
            return;
        }
        ActivateSeason((Season)index);
    }

    /// <summary>모든 계절 그룹을 끈다.</summary>
    [ContextMenu("Deactivate All Seasons")]
    public void DeactivateAll()
    {
        if (seasons == null) return;
        foreach (var group in seasons)
        {
            if (group == null || group.objects == null) continue;
            foreach (var go in group.objects)
                if (go != null) go.SetActive(false);
        }
    }
}
