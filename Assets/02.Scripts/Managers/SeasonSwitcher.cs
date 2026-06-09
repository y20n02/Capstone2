using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 차경 계절 전환 관리자 (그림 선택형).
///
/// 흐름:
///   1. 시작 시 4계절 그림(PaintingFrame)을 모두 깨워(BeginFadeIn → AwaitingGrab) 동시에 띄운다.
///      계절 그룹은 전부 끈다.
///   2. 사용자가 그림 하나를 잡아 창틀에 스냅하면(onSnapped):
///        - 그 그림에 매핑된 계절 그룹만 켜고 나머지 계절은 전부 끈다.
///        - 나머지 3개 그림은 숨긴다(BeginFadeOut).
///
/// Inspector 설정:
///   - entries 에 (계절, 그림 PaintingFrame, 계절 그룹 GameObject들) 한 줄씩 등록.
///   - 그림(PaintingFrame)의 snapTarget/카메라 등은 기존대로 그림에 세팅돼 있으면 됨.
///   - 이 매니저가 onSnapped 리스너를 런타임에 자동 등록하므로,
///     인스펙터에서 onSnapped 에 수동 연결할 필요 없음.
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
    public class SeasonEntry
    {
        [Tooltip("이 항목이 나타내는 계절")]
        public Season season;

        [Tooltip("이 계절의 그림 액자 (PaintingFrame). 비워두면 그림 없는 계절로 간주.")]
        public PaintingFrame painting;

        [Tooltip("이 계절에서 켤 그룹 오브젝트들 (예: summer 그룹 루트). 비워두면 미구현 계절.")]
        public GameObject[] groupObjects;

        [Tooltip("스냅 후 순차로 등장시킬 풍경 오브젝트들 (그 계절 그룹 안의 나무/건물 등). " +
                 "비워두면 그룹 활성화만 하고 reveal 연출은 생략.")]
        public GameObject[] revealTargets;
    }

    [Header("계절 항목 (계절 ↔ 그림 ↔ 그룹)")]
    public SeasonEntry[] entries;

    [Header("연출 (그림→배경 순차 등장)")]
    [Tooltip("스냅 후 파티클+그림 페이드아웃+배경 순차 등장 연출을 담당. 비워두면 자동 검색.")]
    public BorrowedSceneryController revealController;

    [Header("그랩 대상 선택 (손과 가장 가까운 그림만 잡기)")]
    [Tooltip("ON: 매 프레임 손에 가장 가까운 그림 1개만 grab 허용, 나머지는 잠근다. 4분면 배치에서 오잡힘 방지.")]
    public bool onlyGrabNearestPainting = true;
    [Tooltip("손 입력 소스 (비워두면 자동 검색). 그림이 쓰는 것과 같은 소스 권장.")]
    public MonoBehaviour handInputComponent;
    [Tooltip("그림 선택 기준 카메라 (화면상 손↔그림 거리 비교). 비워두면 Camera.main.")]
    public Camera selectionCamera;
    [Tooltip("이 화면거리(viewport, 0~1) 안에 손이 있어야 후보로 인정. 너무 멀면 아무것도 안 잡힘.")]
    public float maxSelectViewportDist = 0.35f;

    [Header("시작 동작")]
    [Tooltip("시작 시 모든 그림을 깨워(BeginFadeIn) 동시에 띄운다.")]
    public bool fadeInAllPaintingsOnStart = true;

    [Tooltip("시작 시 모든 계절 그룹을 끈다(스냅 전엔 풍경 없음).")]
    public bool deactivateAllGroupsOnStart = true;

    [Tooltip("그림을 깨우기 전 대기 시간 (초). 씬/립모션 셋업 대기용.")]
    public float startDelay = 1.0f;

    [Header("스냅 후 동작")]
    [Tooltip("그림 스냅 시 다른 계절 그림들을 페이드아웃으로 숨긴다.")]
    public bool hideOtherPaintingsOnSnap = true;

    [Header("plane 교체 (nothing→계절, reveal 마지막)")]
    [Tooltip("항상 켜져있는 nothing 그룹의 루트 Transform. reveal 마지막에 이 안의 plane_*를 끄고 계절 것으로 교체한다. 비워두면 교체 안 함.")]
    public Transform nothingRoot;
    [Tooltip("교체할 plane 자식 이름들. nothing 그룹과 각 계절 그룹에 공통으로 있는 자식 이름.")]
    public string[] swapPlaneNames = new string[] { "plane_tree", "plane_mountain", "plane_sky" };

    [Header("창틀 프레임 (WindowFrame)")]
    [Tooltip("그림 맞추는 창틀 UI(WindowFrame)의 CanvasGroup. 그림 4개와 함께 페이드인, 그림 스냅 시 함께 페이드아웃. 비워두면 미사용.")]
    public CanvasGroup windowFrame;
    [Tooltip("WindowFrame 페이드인 시간(초). 그림 페이드인과 맞춤.")]
    public float windowFrameFadeInDuration = 1.2f;

    [Header("그림 등장 효과")]
    [Tooltip("ON이면 계절 그림 페이드인 시 마법 입자 효과를 끄고 알파 페이드만 한다.")]
    public bool disablePaintingEntranceParticles = true;

    [Header("디버그")]
    public bool logTransitions = true;

    [Header("이벤트")]
    [Tooltip("계절이 확정될 때 호출 (활성화된 계절 전달)")]
    public UnityEvent<Season> onSeasonChanged;

    public Season CurrentSeason { get; private set; }
    public bool SeasonChosen { get; private set; }

    // onSnapped 핸들러 추적 (중복 등록/해제용)
    readonly List<KeyValuePair<PaintingFrame, UnityEngine.Events.UnityAction>> _handlers
        = new List<KeyValuePair<PaintingFrame, UnityEngine.Events.UnityAction>>();

    bool _initialRevealDone;
    Coroutine _windowFrameRoutine;

    void OnEnable()
    {
        // 페이즈 인트로 타이틀이 끝나는 순간을 받아 그림+창틀을 띄운다.
        Hanok.UI.PhaseIntroController.OnIntroFinished += HandleIntroFinished;
    }

    void OnDisable()
    {
        Hanok.UI.PhaseIntroController.OnIntroFinished -= HandleIntroFinished;
    }

    IEnumerator Start()
    {
        // 그림별 onSnapped 리스너 등록
        RegisterPaintingHandlers();

        // 계절 그림 등장 입자 효과 on/off 적용
        ApplyEntranceParticleSetting();

        if (deactivateAllGroupsOnStart)
            DeactivateAllGroups();

        // 창틀(WindowFrame)은 꺼진(alpha 0) 상태로 시작 — 그림과 함께 등장
        InitWindowFrameHidden();

        if (startDelay > 0f)
            yield return new WaitForSeconds(startDelay);

        // fadeInAllPaintingsOnStart=true면 즉시(테스트용), false면 인트로 타이틀 종료 후 등장.
        if (fadeInAllPaintingsOnStart)
            FadeInAllPaintings();
    }

    void OnDestroy()
    {
        // 리스너 해제
        foreach (var kv in _handlers)
            if (kv.Key != null) kv.Key.onSnapped.RemoveListener(kv.Value);
        _handlers.Clear();
    }

    /// <summary>페이즈 인트로 타이틀이 끝나면 호출 — 차경 페이즈일 때 그림+창틀을 띄운다.</summary>
    void HandleIntroFinished(ScenarioManager.ScenarioPhase phase)
    {
        if (phase != ScenarioManager.ScenarioPhase.BorrowedScenery) return;
        if (_initialRevealDone) return;
        if (logTransitions) Debug.Log("[SeasonSwitcher] 인트로 타이틀 종료 → 4계절 그림 + 창틀 등장");
        FadeInAllPaintings();
    }

    /// <summary>계절 그림들의 페이드인 입자 효과를 설정대로 끈다.</summary>
    void ApplyEntranceParticleSetting()
    {
        if (!disablePaintingEntranceParticles || entries == null) return;
        foreach (var e in entries)
            if (e != null && e.painting != null) e.painting.playEntranceParticles = false;
    }

    /// <summary>창틀(WindowFrame)을 보이지 않는(alpha 0) 상태로 둔다. 오브젝트는 활성 유지(페이드 가능).</summary>
    void InitWindowFrameHidden()
    {
        if (windowFrame == null) return;
        if (!windowFrame.gameObject.activeSelf) windowFrame.gameObject.SetActive(true);
        windowFrame.alpha = 0f;
        windowFrame.interactable = false;
        windowFrame.blocksRaycasts = false;
    }

    IHandInputSource _selHand;

    void Update()
    {
        if (!onlyGrabNearestPainting) return;
        if (_grabbed || SeasonChosen) return;   // 이미 하나 잡았으면 선택 종료

        var cam = selectionCamera != null ? selectionCamera : Camera.main;
        if (cam == null || entries == null) return;

        // 손 입력 소스
        if (_selHand == null || !_selHand.IsActive) ResolveSelectionHand();
        if (_selHand == null) return;

        // 가장 가까운 손 화면 위치
        Vector2? handVP = GetHandViewport(cam);

        // 후보 중 손과 가장 가까운 그림 1개만 grab 허용
        PaintingFrame nearest = null;
        float best = float.MaxValue;
        if (handVP.HasValue)
        {
            foreach (var e in entries)
            {
                if (e == null || e.painting == null) continue;
                if (e.painting.CurrentState != PaintingFrame.State.AwaitingGrab) continue;
                Vector3 pvp = cam.WorldToViewportPoint(e.painting.transform.position);
                if (pvp.z <= 0) continue;
                float d = Vector2.Distance(handVP.Value, new Vector2(pvp.x, pvp.y));
                if (d < best) { best = d; nearest = e.painting; }
            }
            if (best > maxSelectViewportDist) nearest = null; // 너무 멀면 아무것도 선택 안 함
        }

        // 잠금 적용: nearest만 풀고 나머지는 잠금
        foreach (var e in entries)
        {
            if (e == null || e.painting == null) continue;
            e.painting.grabLocked = (e.painting != nearest);
        }
    }

    void ResolveSelectionHand()
    {
        if (handInputComponent is IHandInputSource s && s.IsActive) { _selHand = s; return; }
        // 씬에서 활성 소스 검색 (MouseHandInput 우선 → LeapHandInput)
        foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (mb is IHandInputSource src && src.IsActive) { _selHand = src; return; }
        }
        _selHand = null;
    }

    Vector2? GetHandViewport(Camera cam)
    {
        var r = _selHand.GetRightHand();
        var l = _selHand.GetLeftHand();
        Vector2? best = null; float bestZ = float.MaxValue;
        if (r.isValid)
        {
            var vp = cam.WorldToViewportPoint(r.worldPosition);
            if (vp.z > 0) { best = new Vector2(vp.x, vp.y); bestZ = vp.z; }
        }
        if (l.isValid)
        {
            var vp = cam.WorldToViewportPoint(l.worldPosition);
            if (vp.z > 0 && vp.z < bestZ) best = new Vector2(vp.x, vp.y);
        }
        return best;
    }

    void RegisterPaintingHandlers()
    {
        if (entries == null) return;
        foreach (var e in entries)
        {
            if (e == null || e.painting == null) continue;
            Season captured = e.season;
            PaintingFrame pf = e.painting;

            // 잡는 순간 → 나머지 그림 숨김 + 그 계절 미리보기로 전환
            UnityEngine.Events.UnityAction grabHandler = () => OnPaintingGrabbed(captured);
            pf.onGrabbed.RemoveListener(grabHandler);
            pf.onGrabbed.AddListener(grabHandler);
            _handlers.Add(new KeyValuePair<PaintingFrame, UnityEngine.Events.UnityAction>(pf, grabHandler));

            // 스냅(창틀에 붙임) → 계절 확정
            UnityEngine.Events.UnityAction snapHandler = () => OnPaintingSnapped(captured);
            pf.onSnapped.RemoveListener(snapHandler);
            pf.onSnapped.AddListener(snapHandler);
            _handlers.Add(new KeyValuePair<PaintingFrame, UnityEngine.Events.UnityAction>(pf, snapHandler));

            // 창문에 안 놓고 그냥 놓음(release) → 선택 취소, 나머지 그림 다시 등장
            UnityEngine.Events.UnityAction releaseHandler = () => OnPaintingReleased(captured);
            pf.onReleased.RemoveListener(releaseHandler);
            pf.onReleased.AddListener(releaseHandler);
            _handlers.Add(new KeyValuePair<PaintingFrame, UnityEngine.Events.UnityAction>(pf, releaseHandler));
        }
    }

    /// <summary>그림을 창문에 안 놓고 놓았을 때 — 선택 취소하고 4개 그림 다시 보이게.</summary>
    void OnPaintingReleased(Season season)
    {
        // 이미 계절 확정(스냅)됐으면 무시
        if (SeasonChosen) return;

        if (logTransitions) Debug.Log($"[SeasonSwitcher] {season} 그림 놓음(취소) → 다른 그림 다시 등장");

        _grabbed = false;   // 다시 선택 가능

        // 숨겼던 나머지 그림들을 다시 페이드인 (놓은 그림은 ReturnHomeRoutine이 알아서 복귀)
        if (entries != null)
            foreach (var e in entries)
            {
                if (e == null || e.painting == null) continue;
                if (e.season == season) continue; // 방금 놓은 그림은 자체 복귀
                var st = e.painting.CurrentState;
                // 숨겨졌던(FadingOut/Done) 그림만 다시 깨움
                if (st == PaintingFrame.State.FadingOut || st == PaintingFrame.State.Done || !e.painting.gameObject.activeSelf)
                {
                    if (!e.painting.gameObject.activeSelf) e.painting.gameObject.SetActive(true);
                    e.painting.BeginFadeIn();
                }
            }
    }

    /// <summary>모든 계절 그림을 깨워 동시에 띄운다 (AwaitingGrab). 창틀도 함께 페이드인.</summary>
    public void FadeInAllPaintings()
    {
        _initialRevealDone = true;
        _grabbed = false;
        SeasonChosen = false;
        if (entries != null)
            foreach (var e in entries)
            {
                if (e == null || e.painting == null) continue;
                if (!e.painting.gameObject.activeSelf)
                    e.painting.gameObject.SetActive(true);
                e.painting.BeginFadeIn();
            }

        // 창틀(WindowFrame)도 그림과 함께 서서히 등장
        if (windowFrame != null)
        {
            if (_windowFrameRoutine != null) StopCoroutine(_windowFrameRoutine);
            _windowFrameRoutine = StartCoroutine(
                FadeCanvasGroupAlpha(windowFrame, windowFrame.alpha, 1f, windowFrameFadeInDuration));
        }

        if (logTransitions) Debug.Log("[SeasonSwitcher] 4계절 그림 + 창틀 페이드인");
    }

    bool _grabbed;

    /// <summary>그림을 잡는 순간 호출 — 나머지 3개 그림을 즉시 숨겨 잡은 것만 움직이게 한다.</summary>
    void OnPaintingGrabbed(Season season)
    {
        // 첫 grab만 처리 (이미 하나 잡은 뒤 다른 게 또 grab되는 일 방지)
        if (_grabbed) return;
        _grabbed = true;

        if (logTransitions) Debug.Log($"[SeasonSwitcher] 그림 잡음 → {season} (나머지 그림 숨김)");

        // 잡은 뒤엔 잠금 해제 (선택 로직 종료) — 잡은 그림이 잠기는 일 방지
        if (entries != null)
            foreach (var e in entries)
                if (e != null && e.painting != null) e.painting.grabLocked = false;

        if (hideOtherPaintingsOnSnap)
            HideOtherPaintings(season);
    }

    /// <summary>그림이 스냅됐을 때 호출 — 해당 계절 활성화 + reveal 연출 + 다른 그림 숨김.</summary>
    void OnPaintingSnapped(Season season)
    {
        if (logTransitions) Debug.Log($"[SeasonSwitcher] 그림 스냅 감지 → {season}");

        // 1) 그 계절 그룹 ON (나머지 계절 OFF)
        ActivateSeason(season);

        // 2) 연출 — 파티클 + 그림 페이드아웃 + 배경(reveal 대상) 순차 등장
        var entry = FindEntry(season);
        if (revealController != null && entry != null && entry.revealTargets != null && entry.revealTargets.Length > 0)
        {
            // 마지막에 교체할 plane: nothing 것은 끄고, 이 계절 것은 페이드인
            var seasonPlanes = CollectPlanes(entry.groupObjects, swapPlaneNames);
            var nothingPlanes = CollectPlanes(nothingRoot, swapPlaneNames);
            revealController.PlayRevealSequence(entry.painting, entry.revealTargets, nothingPlanes, seasonPlanes);
            if (logTransitions) Debug.Log($"[SeasonSwitcher] {season} reveal 연출 시작 (대상 {entry.revealTargets.Length}개, plane 교체 계절 {(seasonPlanes != null ? seasonPlanes.Length : 0)}/nothing {(nothingPlanes != null ? nothingPlanes.Length : 0)})");
        }
        else
        {
            // 연출 대상 없으면 그림만 페이드아웃
            if (entry != null && entry.painting != null) entry.painting.BeginFadeOut();
        }

        // 2.5) 창틀(WindowFrame)을 스냅된 그림이 사라질 때 같이 페이드아웃
        if (windowFrame != null && entry != null)
        {
            if (_windowFrameRoutine != null) StopCoroutine(_windowFrameRoutine);
            _windowFrameRoutine = StartCoroutine(FadeOutWindowFrameWithPainting(entry.painting));
        }

        // 3) 나머지 계절 그림 숨김
        if (hideOtherPaintingsOnSnap)
            HideOtherPaintings(season);

        SeasonChosen = true;
    }

    SeasonEntry FindEntry(Season s)
    {
        if (entries == null) return null;
        foreach (var e in entries) if (e != null && e.season == s) return e;
        return null;
    }

    /// <summary>그룹 루트들 아래에서 지정한 이름의 plane 자식들을 모은다 (reveal 마지막 교체용).</summary>
    GameObject[] CollectPlanes(GameObject[] groupRoots, string[] names)
    {
        if (groupRoots == null || names == null || names.Length == 0) return null;
        var list = new List<GameObject>();
        foreach (var root in groupRoots)
        {
            if (root == null) continue;
            foreach (var n in names)
            {
                var t = root.transform.Find(n);
                if (t != null && !list.Contains(t.gameObject)) list.Add(t.gameObject);
            }
        }
        return list.ToArray();
    }

    /// <summary>한 루트 Transform 아래에서 지정한 이름의 plane 자식들을 모은다 (nothing 그룹용).</summary>
    GameObject[] CollectPlanes(Transform root, string[] names)
    {
        if (root == null || names == null || names.Length == 0) return null;
        var list = new List<GameObject>();
        foreach (var n in names)
        {
            var t = root.Find(n);
            if (t != null) list.Add(t.gameObject);
        }
        return list.ToArray();
    }

    /// <summary>선택 계절 외 그림들을 페이드아웃.</summary>
    void HideOtherPaintings(Season keep)
    {
        if (entries == null) return;
        foreach (var e in entries)
        {
            if (e == null || e.painting == null) continue;
            if (e.season == keep) continue;
            // AwaitingGrab/Held 등 어떤 상태든 사라지게
            e.painting.BeginFadeOut();
        }
    }

    /// <summary>지정 계절 그룹만 켜고 나머지 계절 그룹은 모두 끈다.</summary>
    public void ActivateSeason(Season season)
    {
        if (entries == null) return;

        bool foundAny = false;
        foreach (var e in entries)
        {
            if (e == null || e.groupObjects == null) continue;
            bool on = e.season == season;
            foreach (var go in e.groupObjects)
            {
                if (go == null) continue;
                go.SetActive(on);
                if (on) foundAny = true;
            }
        }

        CurrentSeason = season;

        if (logTransitions)
        {
            if (foundAny) Debug.Log($"[SeasonSwitcher] → {season} 계절 그룹 활성화");
            else Debug.LogWarning($"[SeasonSwitcher] {season} 계절에 등록된 그룹 오브젝트가 없습니다.");
        }

        onSeasonChanged?.Invoke(season);
    }

    /// <summary>모든 계절 그룹 OFF.</summary>
    [ContextMenu("Deactivate All Groups")]
    public void DeactivateAllGroups()
    {
        if (entries == null) return;
        foreach (var e in entries)
        {
            if (e == null || e.groupObjects == null) continue;
            foreach (var go in e.groupObjects)
                if (go != null) go.SetActive(false);
        }
    }

    // ──────────────────────────────────────────
    // 창틀(WindowFrame) 페이드
    // ──────────────────────────────────────────

    /// <summary>스냅된 그림이 실제로 사라지기 시작하면(BeginFadeOut) 창틀을 한번에(즉시) 제거.</summary>
    IEnumerator FadeOutWindowFrameWithPainting(PaintingFrame snapped)
    {
        if (windowFrame == null) yield break;

        // 연출 지연(postSnapHold 등) 후 그림이 BeginFadeOut() 되어 FadingOut 상태가 될 때까지 대기
        float guard = 0f;
        while (snapped != null
               && snapped.CurrentState != PaintingFrame.State.FadingOut
               && snapped.CurrentState != PaintingFrame.State.Done
               && guard < 12f)
        {
            guard += Time.deltaTime;
            yield return null;
        }

        // 그림이 사라지기 시작하는 순간 창틀은 서서히가 아니라 한번에(즉시) 사라진다.
        windowFrame.alpha = 0f;
        windowFrame.interactable = false;
        windowFrame.blocksRaycasts = false;
        _windowFrameRoutine = null;
    }

    /// <summary>CanvasGroup 알파를 from→to로 dur초 동안 보간.</summary>
    IEnumerator FadeCanvasGroupAlpha(CanvasGroup cg, float from, float to, float dur)
    {
        if (cg == null) yield break;
        cg.alpha = from;
        float t = 0f;
        float d = Mathf.Max(0.0001f, dur);
        while (t < d)
        {
            t += Time.deltaTime;
            cg.alpha = Mathf.Lerp(from, to, t / d);
            yield return null;
        }
        cg.alpha = to;
        _windowFrameRoutine = null;
    }

    // ──────────────────────────────────────────
    // 인스펙터 UnityEvent용 무인자 헬퍼 (수동 연결도 가능)
    // ──────────────────────────────────────────
    public void ActivateSpring() => ActivateSeason(Season.Spring);
    public void ActivateSummer() => ActivateSeason(Season.Summer);
    public void ActivateFall()   => ActivateSeason(Season.Fall);
    public void ActivateWinter() => ActivateSeason(Season.Winter);
}
