using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Hanok.Managers
{
    /// <summary>
    /// 씬 시작(Awake) 시 지정한 루트들(+자식)의 local TRS를 '정답(authored)'으로 저장해두고,
    /// Restore() 호출 시 그 값으로 복원한다.
    ///
    /// 용도: 빌드 인터랙션(기둥 길이 조절·배치, 보아지 결구 등)으로 위치/크기가 틀어져도
    ///       "다 끼워졌을 때" 한 번에 씬 세팅 그대로 딱 맞게 스냅. 진단 없이 결과 보장.
    ///
    /// 주의: 반드시 **씬 시작부터 활성**인 GameObject(예: hanok_controller)에 붙일 것.
    ///       비활성 오브젝트에 붙으면 Awake가 늦게 돌아 이미 틀어진 값을 저장할 수 있다.
    /// </summary>
    public class AuthoredLayoutSnap : MonoBehaviour
    {
        [Tooltip("정답 위치를 저장/복원할 루트들 (예: 기둥, 보아지). includeChildren면 자식 TRS까지.")]
        public Transform[] roots;

        [Tooltip("각 루트의 모든 자식 TRS까지 저장/복원.")]
        public bool includeChildren = true;

        [Tooltip("복원에 걸리는 시간(초). 0이면 즉시 스냅, >0이면 부드럽게(은근슬쩍).")]
        public float restoreDuration = 0.4f;

        [Tooltip("로그 출력.")]
        public bool logTransitions = true;

        private struct Snapshot { public Transform t; public Vector3 pos; public Quaternion rot; public Vector3 scale; }
        private readonly List<Snapshot> _snaps = new List<Snapshot>();
        private bool _captured;

        private void Awake() => Capture();

        /// <summary>현재 local TRS를 '정답'으로 저장. (보통 Awake에서 자동 호출)</summary>
        [ContextMenu("Capture Now")]
        public void Capture()
        {
            _snaps.Clear();
            if (roots != null)
            {
                foreach (var root in roots)
                {
                    if (root == null) continue;
                    AddSnap(root);
                    if (includeChildren)
                    {
                        var all = root.GetComponentsInChildren<Transform>(true);
                        foreach (var ch in all)
                            if (ch != root) AddSnap(ch);
                    }
                }
            }
            _captured = true;
            if (logTransitions) Debug.Log($"[AuthoredLayoutSnap] 정답 TRS 저장: {_snaps.Count}개");
        }

        private void AddSnap(Transform t)
        {
            _snaps.Add(new Snapshot { t = t, pos = t.localPosition, rot = t.localRotation, scale = t.localScale });
        }

        /// <summary>저장된 정답 위치로 복원. 버튼 onClick / 시퀀서 onComplete 등에 연결.</summary>
        [ContextMenu("Restore Now")]
        public void Restore()
        {
            if (!_captured)
            {
                if (logTransitions) Debug.LogWarning("[AuthoredLayoutSnap] 저장된 TRS 없음 — Capture 먼저 필요");
                return;
            }

            StopAllCoroutines();
            if (restoreDuration <= 0f)
            {
                foreach (var s in _snaps)
                {
                    if (s.t == null) continue;
                    s.t.localPosition = s.pos;
                    s.t.localRotation = s.rot;
                    s.t.localScale = s.scale;
                }
                if (logTransitions) Debug.Log($"[AuthoredLayoutSnap] 즉시 복원 완료 ({_snaps.Count}개)");
            }
            else
            {
                StartCoroutine(RestoreSmooth());
            }
        }

        private IEnumerator RestoreSmooth()
        {
            int n = _snaps.Count;
            var fromP = new Vector3[n];
            var fromR = new Quaternion[n];
            var fromS = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                var t = _snaps[i].t;
                if (t == null) continue;
                fromP[i] = t.localPosition;
                fromR[i] = t.localRotation;
                fromS[i] = t.localScale;
            }

            float dur = Mathf.Max(0.01f, restoreDuration);
            float e = 0f;
            while (e < dur)
            {
                e += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, e / dur);
                for (int i = 0; i < n; i++)
                {
                    var s = _snaps[i];
                    if (s.t == null) continue;
                    s.t.localPosition = Vector3.Lerp(fromP[i], s.pos, k);
                    s.t.localRotation = Quaternion.Slerp(fromR[i], s.rot, k);
                    s.t.localScale = Vector3.Lerp(fromS[i], s.scale, k);
                }
                yield return null;
            }
            for (int i = 0; i < n; i++)
            {
                var s = _snaps[i];
                if (s.t == null) continue;
                s.t.localPosition = s.pos;
                s.t.localRotation = s.rot;
                s.t.localScale = s.scale;
            }
            if (logTransitions) Debug.Log($"[AuthoredLayoutSnap] 복원 완료 ({_snaps.Count}개)");
        }
    }
}
