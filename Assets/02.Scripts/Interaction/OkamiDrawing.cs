using System.Collections.Generic;
using UnityEngine;

namespace Hanok.Interaction
{
    /// <summary>
    /// 오카미 원본(Mix and Jam) 그리기 로직 그대로.
    /// - GameManager의 붓 따라가기(ScreenToWorldPoint z=brushDepth) + Animator X/Y/isDrawing
    /// - Demo.cs의 LineRenderer 그리기: 마우스 누르면 DrawingPrefab 생성, 매 프레임 점 추가
    ///   (Camera.main.ScreenToWorldPoint(mouse, lineDepth)) → Brush Shader로 매끈한 먹선
    /// 원본과 동일. Cinemachine/제스처 인식/폭탄은 사인엔 불필요해 제외. 립모션 없이 마우스.
    /// </summary>
    [DisallowMultipleComponent]
    public class OkamiDrawing : MonoBehaviour
    {
        [Header("Refs (원본과 동일)")]
        public Transform brush;              // BrushParent
        public Animator brushAnimator;       // OkamiBrush 의 Animator
        public GameObject drawingPrefab;     // DrawingPrefab (LineRenderer + Brush Shader)

        [Header("Depths (원본 GameManager=0.4 / Demo=10)")]
        public float brushDepth = 0.4f;
        public float lineDepth = 10f;

        [Header("Reset")]
        public KeyCode clearKey = KeyCode.R;

        readonly List<LineRenderer> _lines = new List<LineRenderer>();
        LineRenderer _cur;
        int _vc;

        void Update()
        {
            var cam = UnityEngine.Camera.main;
            if (cam == null) return;
            Vector3 mp = Input.mousePosition;

            // 붓 따라가기 (원본 GameManager)
            if (brush != null)
            {
                Vector3 t = new Vector3(mp.x, mp.y, brushDepth);
                brush.position = Vector3.Lerp(brush.position, cam.ScreenToWorldPoint(t), 0.5f);
            }

            // 휨 애니메이션 (원본 GameManager: Mouse X/Y 축)
            if (brushAnimator != null)
            {
                brushAnimator.SetFloat("X", Mathf.Lerp(brushAnimator.GetFloat("X"), Input.GetAxis("Mouse X"), 0.07f));
                brushAnimator.SetFloat("Y", Mathf.Lerp(brushAnimator.GetFloat("Y"), Input.GetAxis("Mouse Y"), 0.07f));
                brushAnimator.SetBool("isDrawing", Input.GetMouseButton(0));
            }

            // 그리기 (원본 Demo: 매 프레임 점 추가, z=lineDepth)
            if (Input.GetMouseButtonDown(0) && drawingPrefab != null)
            {
                var go = Instantiate(drawingPrefab);
                _cur = go.GetComponentInChildren<LineRenderer>();
                _vc = 0;
                if (_cur != null) _lines.Add(_cur);
            }
            if (Input.GetMouseButton(0) && _cur != null)
            {
                _cur.positionCount = ++_vc;
                _cur.SetPosition(_vc - 1, cam.ScreenToWorldPoint(new Vector3(mp.x, mp.y, lineDepth)));
            }

            if (Input.GetKeyDown(clearKey)) ClearAll();
        }

        public void ClearAll()
        {
            foreach (var lr in _lines) if (lr != null) Destroy(lr.gameObject);
            _lines.Clear();
            _cur = null; _vc = 0;
        }
    }
}
