using UnityEngine;

namespace Hanok.Interaction
{
    /// <summary>
    /// [DEBUG / 임시] 립모션 없을 때 마우스 커서로 미장 테스트.
    /// WallBrush GameObject에 부착하고, 같은 오브젝트의 WallBrushHandFollower는 자동으로 비활성화됨.
    /// 나중에 이 컴포넌트만 지우고 WallBrushHandFollower를 다시 켜면 원래 동작 복귀.
    /// </summary>
    [DisallowMultipleComponent]
    public class WallBrushMouseDebug : MonoBehaviour
    {
        [Header("Refs")]
        [Tooltip("페인팅 raycast용 카메라. 비워두면 Camera.main 사용.")]
        public UnityEngine.Camera referenceCamera;
        [Tooltip("페인팅을 토글할 컴포넌트. 비워두면 GetComponent로 자동 탐색.")]
        public ModelBrushPainter targetPainter;

        [Header("Plane")]
        [Tooltip("벽 평면 normal (월드 좌표).")]
        public Vector3 wallPlaneNormal = new Vector3(1f, 0f, 0f);
        [Tooltip("ON이면 lockedX를 사용. OFF면 Start 시점 transform.position.x를 자동 캡처.")]
        public bool useManualLockedX = false;
        public float lockedX = 0f;

        [Header("Paint Trigger")]
        [Tooltip("ON: 마우스가 벽 위에 있으면 항상 페인팅. OFF: 마우스 왼쪽 버튼 눌러야 페인팅.")]
        public bool paintOnHover = true;

        [Header("Brush")]
        [Tooltip("사각 brush 가장자리 부드러움 (0=하드, 0.05=원래 자연스러움).")]
        [Range(0f, 0.5f)] public float squareEdgeSoftness = 0.05f;

        private bool _capturedLockedX = false;
        private float _autoLockedX;
        private WallBrushHandFollower _handFollower;

        void OnEnable()
        {
            // 같은 오브젝트의 손 추적기는 자동으로 비활성
            _handFollower = GetComponent<WallBrushHandFollower>();
            if (_handFollower != null) _handFollower.enabled = false;
            if (targetPainter == null) targetPainter = GetComponent<ModelBrushPainter>();
            if (!_capturedLockedX) { _autoLockedX = transform.position.x; _capturedLockedX = true; }
            // 부드러운 가장자리 사각 brush (원래 WallBrushHandFollower와 동일한 방식)
            if (targetPainter != null)
                targetPainter.brushTexture = CreateSquareBrush(squareEdgeSoftness);
            SetPainting(false);
        }

        static Texture2D CreateSquareBrush(float edgeSoftness)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            float soft = Mathf.Clamp(edgeSoftness, 0f, 0.5f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)(size - 1);
                    float v = y / (float)(size - 1);
                    float dx = Mathf.Min(u, 1f - u);
                    float dy = Mathf.Min(v, 1f - v);
                    float d = Mathf.Min(dx, dy);
                    float a = soft > 0f ? Mathf.SmoothStep(0f, soft, d) : 1f;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return tex;
        }

        void OnDisable()
        {
            // 디버그 컴포넌트 끄면 손 추적기 복귀
            if (_handFollower != null) _handFollower.enabled = true;
            SetPainting(false);
        }

        void LateUpdate()
        {
            var cam = referenceCamera != null ? referenceCamera : UnityEngine.Camera.main;
            if (cam == null) return;

            // 마우스 위치 → 카메라 ray → 벽 평면에 투영
            float fixedX = useManualLockedX ? lockedX : _autoLockedX;
            Vector3 planePoint = new Vector3(fixedX, 0f, 0f);
            Plane wallPlane = new Plane(wallPlaneNormal.normalized, planePoint);

            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            if (!wallPlane.Raycast(ray, out float dist))
            {
                SetPainting(false);
                return;
            }
            Vector3 hit = ray.origin + ray.direction * dist;
            Vector3 newPos = new Vector3(fixedX, hit.y, hit.z);
            transform.position = newPos;

            // 페인팅 ON/OFF
            bool wantPaint;
            if (paintOnHover) wantPaint = true;
            else wantPaint = Input.GetMouseButton(0);
            SetPainting(wantPaint);
        }

        void SetPainting(bool on)
        {
            if (targetPainter != null) targetPainter.enabled = on;
        }
    }
}
