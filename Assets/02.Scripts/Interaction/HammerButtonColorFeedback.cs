using UnityEngine;
using Leap.PhysicalHands;

namespace Hanok.Interaction
{
    /// <summary>
    /// PhysicalHandsButton이 눌릴 때 대상 렌더러 색을 바꿔 "눌렸다"는 시각 피드백을 준다.
    /// 버튼 GameObject에 붙이면 런타임에 OnButtonPressed/OnButtonUnPressed를 자동 구독한다.
    /// URP(_BaseColor)와 Built-in(_Color) 둘 다 대응.
    /// </summary>
    [RequireComponent(typeof(PhysicalHandsButton))]
    public class HammerButtonColorFeedback : MonoBehaviour
    {
        [Header("대상 렌더러")]
        [Tooltip("색을 바꿀 렌더러. 비우면 자식 'Cube'(또는 첫 렌더러)를 자동 탐색.")]
        public Renderer targetRenderer;

        [Header("색")]
        [Tooltip("눌렸을 때 색.")]
        public Color pressedColor = new Color(1f, 0.86f, 0.3f, 1f);
        [Tooltip("ON: 평상시 색을 아래 normalColor로 강제. OFF: 시작 시 머티리얼 색을 평상시 색으로 사용.")]
        public bool overrideNormalColor = false;
        public Color normalColor = Color.white;

        [Header("타이밍")]
        [Tooltip("뗀 뒤 평상시 색으로 돌아가기 전 유지 시간(초). 0이면 즉시 복귀.")]
        public float holdAfterRelease = 0.12f;

        [Header("디버그")]
        [Tooltip("눌림/뗌 시 콘솔 로그 출력 (버튼이 실제로 눌렸는지 확인용).")]
        public bool logPresses = true;

        private PhysicalHandsButton _button;
        private Color _baseColor = Color.white;
        private bool _subscribed;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private void Awake()
        {
            _button = GetComponent<PhysicalHandsButton>();

            if (targetRenderer == null)
            {
                Transform cube = transform.Find("Cube");
                if (cube != null) targetRenderer = cube.GetComponent<Renderer>();
                if (targetRenderer == null) targetRenderer = GetComponentInChildren<Renderer>();
            }

            _baseColor = overrideNormalColor ? normalColor : ReadColor();
        }

        private void OnEnable()
        {
            if (_button != null && !_subscribed)
            {
                _button.OnButtonPressed.AddListener(HandlePressed);
                _button.OnButtonUnPressed.AddListener(HandleReleased);
                _subscribed = true;
            }
            CancelInvoke(nameof(RestoreNormal));
            ApplyColor(_baseColor);
        }

        private void OnDisable()
        {
            if (_button != null && _subscribed)
            {
                _button.OnButtonPressed.RemoveListener(HandlePressed);
                _button.OnButtonUnPressed.RemoveListener(HandleReleased);
                _subscribed = false;
            }
            CancelInvoke(nameof(RestoreNormal));
        }

        private void HandlePressed()
        {
            if (logPresses) Debug.Log($"[HammerButton] PRESSED — '{name}'");
            CancelInvoke(nameof(RestoreNormal));
            ApplyColor(pressedColor);
        }

        private void HandleReleased()
        {
            if (logPresses) Debug.Log($"[HammerButton] released — '{name}'");
            if (holdAfterRelease > 0f) Invoke(nameof(RestoreNormal), holdAfterRelease);
            else RestoreNormal();
        }

        private void RestoreNormal() => ApplyColor(_baseColor);

        private Color ReadColor()
        {
            if (targetRenderer == null) return Color.white;
            Material m = targetRenderer.material;   // 인스턴스화 (공유 에셋 보호)
            if (m.HasProperty(BaseColorId)) return m.GetColor(BaseColorId);
            if (m.HasProperty(ColorId)) return m.GetColor(ColorId);
            return m.color;
        }

        private void ApplyColor(Color c)
        {
            if (targetRenderer == null) return;
            Material m = targetRenderer.material;
            if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, c);
            if (m.HasProperty(ColorId)) m.SetColor(ColorId, c);
        }
    }
}
