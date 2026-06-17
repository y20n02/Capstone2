using UnityEngine;
using Leap;

public class HandMenuActivator : MonoBehaviour
{
    public GameObject menuPanel;
    [SerializeField] float activationAngle = 0.7f;

    private LeapProvider leapProvider;

    void Start()
    {
        leapProvider = FindObjectOfType<LeapProvider>();
    }

    void Update()
    {
        if (GuideInputGate.IsLocked)
        {
            if (menuPanel != null) menuPanel.SetActive(false);
            return;
        }

        if (leapProvider == null)
        {
            menuPanel.SetActive(false);
            return;
        }

        Hand leftHand = null;
        foreach (Hand hand in leapProvider.CurrentFrame.Hands)
        {
            if (hand.IsLeft) { leftHand = hand; break; }
        }

        if (leftHand == null)
        {
            menuPanel.SetActive(false);
            return;
        }

        bool isActive = leftHand.PalmNormal.y > activationAngle;
        menuPanel.SetActive(isActive);
    }
}
