#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class Esp32FanPlayerSettings
{
    static Esp32FanPlayerSettings()
    {
        if (PlayerSettings.insecureHttpOption == InsecureHttpOption.AlwaysAllowed)
            return;

        PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
        AssetDatabase.SaveAssets();
        Debug.Log("[ESP32 Fan] Enabled HTTP requests for local ESP32 control.");
    }
}
#endif
