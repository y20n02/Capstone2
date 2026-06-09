using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 이 GameObject의 uGUI Button이 클릭될 때 지정한 효과음을 재생한다.
/// (예: 재료 선택 '다음(NextButton)' 버튼에 붙여 건축재선택음을 재생)
///
/// Button.onClick에 자체 리스너를 등록하므로, 버튼이 어떤 동작을 하든(또는 onClick이
/// 비어 있어도) 클릭이 인식되면 사운드가 난다. 볼륨은 PlayOneShot으로 1 초과 증폭 가능.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class ButtonClickSound : MonoBehaviour
{
    [Tooltip("클릭 시 재생할 효과음 클립.")]
    public AudioClip clip;

    [Range(0f, 3f)]
    [Tooltip("효과음 볼륨(1 초과면 증폭).")]
    public float volume = 1.5f;

    private AudioSource _src;

    private void Awake()
    {
        _src = GetComponent<AudioSource>();
        if (_src != null) _src.playOnAwake = false;
    }

    private void Start()
    {
        var btn = GetComponent<Button>();
        if (btn != null) btn.onClick.AddListener(PlayClickSound);
    }

    /// <summary>외부(UnityEvent 등)에서도 직접 호출 가능.</summary>
    public void PlayClickSound()
    {
        if (clip != null && _src != null) _src.PlayOneShot(clip, volume);
    }
}
