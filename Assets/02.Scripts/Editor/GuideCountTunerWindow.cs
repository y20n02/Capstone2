using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Hanok.EditorTools
{
    /// <summary>
    /// 손동작 가이드 "반복 횟수"를 한 창에서 조절하는 에디터 윈도우.
    ///  - 망치 전환 횟수: AdaptationHammerCue.triggerCount (기단=tier 수, 기둥=조절 횟수)
    ///  - 가이드 영상 반복: MotionDemoVideo.playCount (데모 영상이 몇 번 돌고 사라질지)
    /// 망치 큐는 부수적으로 hammerAttachDelay / blockSensorInputDuringCueVideos 도 같이 노출(가이드 중 조절·딜레이 튜닝).
    /// 값 변경은 SerializedObject로 적용되어 Undo·씬 dirty가 자동 처리됨. (에디터 전용, 런타임 영향 없음)
    /// </summary>
    public class GuideCountTunerWindow : EditorWindow
    {
        [MenuItem("Hanok/가이드 횟수 조절 (Guide Count Tuner)")]
        public static void Open()
        {
            var w = GetWindow<GuideCountTunerWindow>();
            w.titleContent = new GUIContent("가이드 횟수 조절");
            w.minSize = new Vector2(420, 300);
            w.Refresh();
        }

        private Vector2 _scroll;
        private readonly List<Hanok.Interaction.AdaptationHammerCue> _cues = new();
        private readonly List<Hanok.UI.MotionDemoVideo> _videos = new();
        private readonly List<PillarPhaseController> _pillars = new();

        private void OnEnable() => Refresh();
        private void OnHierarchyChange() { Refresh(); Repaint(); }

        private void Refresh()
        {
            _cues.Clear();
            _cues.AddRange(Object.FindObjectsByType<Hanok.Interaction.AdaptationHammerCue>(
                FindObjectsInactive.Include, FindObjectsSortMode.None)
                .OrderBy(c => c.gameObject.name));

            _videos.Clear();
            _videos.AddRange(Object.FindObjectsByType<Hanok.UI.MotionDemoVideo>(
                FindObjectsInactive.Include, FindObjectsSortMode.None)
                .OrderBy(v => GetInt(v, "activePhase")));

            _pillars.Clear();
            _pillars.AddRange(Object.FindObjectsByType<PillarPhaseController>(
                FindObjectsInactive.Include, FindObjectsSortMode.None));
        }

        private static int GetInt(Object o, string prop)
        {
            var so = new SerializedObject(o);
            var p = so.FindProperty(prop);
            return p != null ? p.intValue : 0;
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("손동작 가이드 반복 횟수 — 한 곳에서 조절", EditorStyles.boldLabel);
                if (GUILayout.Button("새로고침", GUILayout.Width(80))) Refresh();
            }
            EditorGUILayout.HelpBox(
                "값을 바꾸면 바로 씬에 반영됩니다(Ctrl+Z 가능). 씬 저장(Ctrl+S)을 잊지 마세요.",
                MessageType.Info);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            // ── 망치 전환 횟수 ──────────────────────────────
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("■ 망치 전환 횟수  (triggerCount)", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("   몇 번 조절하면 '망치 부르기' 단계로 넘어갈지 (기단=단 수, 기둥=조절 횟수)", EditorStyles.miniLabel);
            foreach (var cue in _cues)
            {
                if (cue == null) continue;
                var so = new SerializedObject(cue);
                so.Update();
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField(cue.gameObject.name, EditorStyles.boldLabel);
                    DrawProp(so, "triggerCount", "망치 전환 횟수");
                    DrawProp(so, "hammerAttachDelay", "망치 부착 후 스윙UI 딜레이(초)");
                    DrawProp(so, "blockSensorInputDuringCueVideos", "가이드 중 입력 잠금(끄면 조절 가능)");
                }
                so.ApplyModifiedProperties();
            }

            // ── 기둥: 흰색범위 hold 트리거 ───────────────────
            if (_pillars.Count > 0)
            {
                EditorGUILayout.Space(8);
                EditorGUILayout.LabelField("■ 기둥 망치 트리거  (흰색범위 유지 시간)", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("   기둥은 조절 횟수가 아니라, 고정가능(흰색) 범위에 이 시간만큼 머물면 망치 가이드가 뜸", EditorStyles.miniLabel);
                foreach (var pl in _pillars)
                {
                    if (pl == null) continue;
                    var so = new SerializedObject(pl);
                    so.Update();
                    using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                    {
                        EditorGUILayout.LabelField(pl.gameObject.name, EditorStyles.boldLabel);
                        DrawProp(so, "holdToTriggerHammer", "흰색 유지 → 망치 트리거(초)");
                    }
                    so.ApplyModifiedProperties();
                }
            }

            // ── 가이드 영상 반복 ────────────────────────────
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("■ 가이드 영상 반복 횟수  (playCount)", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("   데모 영상이 몇 번 돌고 사라질지", EditorStyles.miniLabel);
            foreach (var v in _videos)
            {
                if (v == null) continue;
                var so = new SerializedObject(v);
                so.Update();
                int phase = GetInt(v, "activePhase");
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField($"[P{phase}] {v.gameObject.name}", GUILayout.MinWidth(220));
                    var pc = so.FindProperty("playCount");
                    if (pc != null)
                    {
                        pc.intValue = Mathf.Max(1, EditorGUILayout.IntField(pc.intValue, GUILayout.Width(60)));
                    }
                }
                so.ApplyModifiedProperties();
            }

            EditorGUILayout.EndScrollView();
        }

        private static void DrawProp(SerializedObject so, string name, string label)
        {
            var p = so.FindProperty(name);
            if (p != null) EditorGUILayout.PropertyField(p, new GUIContent(label));
        }
    }
}
