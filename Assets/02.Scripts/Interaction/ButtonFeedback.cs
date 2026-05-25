using UnityEngine;
using Leap.PhysicalHands;

public class ButtonFeedback : MonoBehaviour
{
    [SerializeField] private Renderer buttonRenderer;
    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color pressedColor = Color.green;

    private PhysicalHandsButton physicalButton;
    private MaterialPropertyBlock propBlock;

    void Start()
    {
        physicalButton = GetComponent<PhysicalHandsButton>();
        propBlock = new MaterialPropertyBlock();

        // 버튼 이벤트 연결
        physicalButton.OnButtonPressed.AddListener(OnPressed);
        physicalButton.OnButtonUnPressed.AddListener(OnUnpressed);

        SetColor(normalColor);
    }

    void OnPressed()
    {
        SetColor(pressedColor);
    }

    void OnUnpressed()
    {
        SetColor(normalColor);
    }

    void SetColor(Color color)
    {
        buttonRenderer.GetPropertyBlock(propBlock);
        propBlock.SetColor("_BaseColor", color);
        buttonRenderer.SetPropertyBlock(propBlock);
    }
}
