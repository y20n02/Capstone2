using UnityEngine;

/// <summary>
/// Keyboard-only tester for PillarController height scaling feedback.
/// Attach to a pillar with PillarController, then press bracket keys in Play Mode.
/// </summary>
[RequireComponent(typeof(PillarController))]
public class PillarScaleKeyboardTester : MonoBehaviour
{
    [Header("Keys")]
    public KeyCode shorterKey = KeyCode.LeftBracket;
    public KeyCode tallerKey = KeyCode.RightBracket;
    public KeyCode forceTooShortKey = KeyCode.Minus;
    public KeyCode forceTooTallKey = KeyCode.Equals;

    [Header("Step")]
    public float scaleStep = 0.08f;
    public float forceOvershoot = 2f;

    private PillarController _pillar;

    private void Awake()
    {
        _pillar = GetComponent<PillarController>();
    }

    private void Update()
    {
        if (_pillar == null) return;

        if (Input.GetKey(shorterKey))
            _pillar.AdjustScaleY(-scaleStep * Time.deltaTime * 10f);

        if (Input.GetKey(tallerKey))
            _pillar.AdjustScaleY(scaleStep * Time.deltaTime * 10f);

        if (Input.GetKeyDown(forceTooShortKey))
            _pillar.AdjustScaleY(-forceOvershoot);

        if (Input.GetKeyDown(forceTooTallKey))
            _pillar.AdjustScaleY(forceOvershoot);
    }
}
