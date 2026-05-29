using UnityEngine;

namespace Hanok.Interaction
{
    /// <summary>
    /// 창방 양 끝의 박자 타겟 비주얼.
    /// - HitZone: 고정 크기 동심원 (히트존).
    /// - Telegraph: 박자 직전부터 큰 반경에서 HitZone 반경까지 수축 → 일치 순간 = 박자.
    /// 두 LineRenderer를 자식 GameObject로 자동 생성한다.
    /// </summary>
    [DisallowMultipleComponent]
    [ExecuteAlways]
    public class ChangbangHitZone : MonoBehaviour
    {
        [Header("Owner")]
        public ChangbangController owner;

        [Header("Ring Geometry")]
        [Tooltip("히트존(고정 원) 반경. 손/망치가 들어가야 하는 영역.")]
        public float hitZoneRadius = 0.15f;
        [Tooltip("텔레그래프 링이 시작할 반경(박자 leadTime 만큼 전).")]
        public float telegraphStartRadius = 0.45f;
        [Tooltip("링을 그릴 세그먼트 개수.")]
        public int segments = 48;
        [Tooltip("링이 위치할 평면의 로컬 노멀(보통 +Y = 위에서 보임).")]
        public Vector3 planeNormal = Vector3.up;

        [Header("Colors")]
        public Color hitZoneColor = new Color(1f, 0.85f, 0.3f, 0.9f);
        public Color telegraphColor = new Color(0.4f, 0.85f, 1f, 0.85f);
        [Tooltip("박자 일치 ±tolerance 구간일 때 텔레그래프 색.")]
        public Color telegraphHitColor = new Color(0.4f, 1f, 0.5f, 1f);

        [Header("Line Width")]
        public float hitZoneWidth = 0.015f;
        public float telegraphWidth = 0.02f;

        [Header("Telegraph Behavior")]
        [Tooltip("박자 직전 텔레그래프 표시 선행 시간(초). owner.leadCueTime과 동일하게 두면 자연스러움.")]
        public float leadTime = 0.6f;
        [Tooltip("박자 직후 잠깐 깜빡일 시간(초).")]
        public float postBeatFlash = 0.08f;

        [Header("Impact FX (히트 순간 충격파)")]
        [Tooltip("성공 시 사용할 충격파 색.")]
        public Color impactSuccessColor = new Color(1f, 1f, 0.5f, 1f);
        [Tooltip("미스 시 사용할 충격파 색.")]
        public Color impactMissColor = new Color(1f, 0.3f, 0.3f, 0.9f);
        [Tooltip("자동망치 박자(우측 자동 히트) 충격파 색.")]
        public Color impactAutoColor = new Color(1f, 0.85f, 0.4f, 1f);
        [Tooltip("충격파 최대 반경(hitZoneRadius 배수).")]
        public float impactRadiusMul = 2.5f;
        [Tooltip("충격파 지속(초).")]
        public float impactDuration = 0.35f;
        [Tooltip("충격파 시작 라인 굵기(끝나면서 줄어듦).")]
        public float impactStartWidth = 0.12f;
        [Tooltip("동시에 그릴 충격파 링 개수(연속 히트 대비 풀).")]
        public int impactPoolSize = 3;

        private LineRenderer _hitLine;
        private LineRenderer _telegraphLine;
        private float _lastBeatTime = -999f;

        private struct ImpactState { public LineRenderer lr; public float startTime; public Color color; public bool active; }
        private ImpactState[] _impacts;
        private int _impactCursor;

        private void Awake()
        {
            // ExecuteAlways + 재컴파일/리로드 시 자식 ring이 누적되는 문제 방지
            // 시작 전에 기존 ring 자식들 다 정리
            CleanupExistingRings();

            _hitLine = CreateRingChild("HitZoneRing", hitZoneColor, hitZoneWidth);
            _telegraphLine = CreateRingChild("TelegraphRing", telegraphColor, telegraphWidth);
            DrawRing(_hitLine, hitZoneRadius);
            DrawRing(_telegraphLine, telegraphStartRadius);
            EnsureImpactPool();
        }

        private void CleanupExistingRings()
        {
            // 자식 중 자동 생성된 ring 이름들을 가진 것 전부 삭제 (역순 순회 — destroy 중 인덱스 안 어긋나게)
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i);
                if (child == null) continue;
                string n = child.name;
                if (n == "HitZoneRing" || n == "TelegraphRing" || n.StartsWith("ImpactRing_"))
                {
#if UNITY_EDITOR
                    if (!Application.isPlaying)
                    {
                        // 에디터 모드에서 DestroyImmediate — 안전하게 delayCall로 큐잉
                        var go = child.gameObject;
                        UnityEditor.EditorApplication.delayCall += () =>
                        {
                            if (go != null) UnityEngine.Object.DestroyImmediate(go);
                        };
                        continue;
                    }
#endif
                    Destroy(child.gameObject);
                }
            }
        }

        private void EnsureImpactPool()
        {
            int n = Mathf.Max(1, impactPoolSize);
            if (_impacts != null && _impacts.Length == n) return;
            _impacts = new ImpactState[n];
            for (int i = 0; i < n; i++)
            {
                var lr = CreateRingChild("ImpactRing_" + i, new Color(0,0,0,0), impactStartWidth);
                lr.gameObject.SetActive(false);
                _impacts[i] = new ImpactState { lr = lr, startTime = -999f, color = Color.white, active = false };
            }
        }

        public void PlayImpact(ImpactKind kind)
        {
            EnsureImpactPool();
            Color c = kind switch
            {
                ImpactKind.Success => impactSuccessColor,
                ImpactKind.Miss => impactMissColor,
                _ => impactAutoColor
            };
            int idx = _impactCursor % _impacts.Length;
            _impactCursor++;
            _impacts[idx].startTime = Time.time;
            _impacts[idx].color = c;
            _impacts[idx].active = true;
            _impacts[idx].lr.gameObject.SetActive(true);
        }

        public enum ImpactKind { Auto, Success, Miss }

        private void OnEnable()
        {
            _lastBeatTime = -999f;
            if (_hitLine != null) DrawRing(_hitLine, hitZoneRadius);
        }

        private void LateUpdate()
        {
            if (owner == null || _telegraphLine == null) return;

            float now = Time.time;
            float nextBeat = owner.NextAutoHitTime;
            float interval = Mathf.Max(0.01f, owner.beatInterval);
            float effectiveLead = Mathf.Min(leadTime, interval * 0.95f);

            float timeToBeat = nextBeat - now;
            float radius;
            Color col = telegraphColor;

            if (timeToBeat <= 0f && now - nextBeat < postBeatFlash)
            {
                // 박자 직후 잠깐 큰 링으로 플래시
                radius = hitZoneRadius * 1.4f;
                col = telegraphHitColor;
            }
            else if (timeToBeat <= effectiveLead && timeToBeat >= 0f)
            {
                float t = 1f - Mathf.Clamp01(timeToBeat / effectiveLead); // 0→1
                radius = Mathf.Lerp(telegraphStartRadius, hitZoneRadius, t);
                // 일치 근처면 색상 강조
                if (timeToBeat <= owner.timingTolerance) col = telegraphHitColor;
            }
            else
            {
                // 박자에서 멀면 숨김(반경 0)
                radius = 0f;
            }

            _telegraphLine.startColor = _telegraphLine.endColor = col;
            DrawRing(_telegraphLine, radius);

            // Impact rings
            if (_impacts != null)
            {
                float maxR = hitZoneRadius * Mathf.Max(1.1f, impactRadiusMul);
                for (int i = 0; i < _impacts.Length; i++)
                {
                    var s = _impacts[i];
                    if (!s.active) continue;
                    float p = (now - s.startTime) / Mathf.Max(0.01f, impactDuration);
                    if (p >= 1f)
                    {
                        _impacts[i].active = false;
                        s.lr.gameObject.SetActive(false);
                        continue;
                    }
                    float r = Mathf.Lerp(hitZoneRadius * 0.6f, maxR, p);
                    float w = Mathf.Lerp(impactStartWidth, 0.001f, p);
                    var cc = s.color; cc.a = s.color.a * (1f - p);
                    s.lr.startWidth = s.lr.endWidth = w;
                    s.lr.startColor = s.lr.endColor = cc;
                    DrawRing(s.lr, r);
                }
            }
        }

        private LineRenderer CreateRingChild(string childName, Color color, float width)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = Mathf.Max(8, segments);
            lr.startWidth = lr.endWidth = width;
            lr.startColor = lr.endColor = color;
            lr.numCapVertices = 2;
            lr.numCornerVertices = 2;
            lr.material = new Material(Shader.Find("Sprites/Default"));
            return lr;
        }

        private void DrawRing(LineRenderer lr, float radius)
        {
            if (lr == null) return;
            int n = lr.positionCount;
            // planeNormal 기준 직교 두 축
            Vector3 normal = planeNormal.sqrMagnitude < 0.0001f ? Vector3.up : planeNormal.normalized;
            Vector3 tangent = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.99f ? Vector3.up : Vector3.right).normalized;
            Vector3 bitangent = Vector3.Cross(normal, tangent).normalized;
            for (int i = 0; i < n; i++)
            {
                float a = (i / (float)n) * Mathf.PI * 2f;
                Vector3 p = tangent * (Mathf.Cos(a) * radius) + bitangent * (Mathf.Sin(a) * radius);
                lr.SetPosition(i, p);
            }
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (_hitLine != null) { _hitLine.startWidth = _hitLine.endWidth = hitZoneWidth; _hitLine.startColor = _hitLine.endColor = hitZoneColor; DrawRing(_hitLine, hitZoneRadius); }
        }
#endif
    }
}
