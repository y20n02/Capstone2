using System;
using System.Collections;
using System.IO;
using System.Net;
using Hanok.Managers;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

public sealed class Esp32FanRelayRuntime : MonoBehaviour
{
    private const string TargetSceneName = "custom_season_pati";
    private const string TargetScenePath = "Assets/01.Scenes/custom_season_pati.unity";
    private const string DefaultBaseUrl = "http://192.168.0.117";
    private const string ConfigFileName = "esp32_fan_url.txt";
    private const string SerialConfigFileName = "esp32_fan_serial.txt";
    private const string SerialScriptFileName = "esp32_send_serial.ps1";
    private const string DefaultSerialPortName = "COM4";
    private const int SerialProcessTimeoutMilliseconds = 2500;

    private const int RequestTimeoutSeconds = 3;
    private const int RetryCount = 2;
    private const float RetryDelaySeconds = 0.5f;

    private static Esp32FanRelayRuntime instance;

    private string esp32BaseUrl = DefaultBaseUrl;
    private string serialPortName = DefaultSerialPortName;
    private bool serialUnavailableLogged;
    private Coroutine requestRoutine;
    private bool? requestedFanState;
    private bool suppressFanUntilSceneExit;
    private bool isQuitting;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null) return;

        var go = new GameObject("[ESP32 Fan Relay Runtime]");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<Esp32FanRelayRuntime>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);

        esp32BaseUrl = LoadBaseUrl();
        serialPortName = LoadSerialPortName();
        SceneManager.sceneLoaded += HandleSceneLoaded;
        SceneManager.activeSceneChanged += HandleActiveSceneChanged;
        SceneFadeOutLoader.OnFadeStarted += HandleFadeStarted;
        EndingSequenceController.OnEndingVideoStarted += HandleEndingVideoStarted;
    }

    private void Start()
    {
        EvaluateScene(SceneManager.GetActiveScene(), forceRequest: true);
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EvaluateScene(scene, forceRequest: false);
    }

    private void HandleActiveSceneChanged(Scene oldScene, Scene newScene)
    {
        suppressFanUntilSceneExit = false;
        EvaluateScene(newScene, forceRequest: true);
    }

    private void HandleFadeStarted(float fadeDuration)
    {
        if (!IsTargetScene(SceneManager.GetActiveScene())) return;

        suppressFanUntilSceneExit = true;
        SetFan(false, forceRequest: true);
    }

    private void HandleEndingVideoStarted()
    {
        suppressFanUntilSceneExit = true;
        SetFan(false, forceRequest: true);
    }

    private void EvaluateScene(Scene scene, bool forceRequest)
    {
        bool shouldRunFan = IsTargetScene(scene) && !suppressFanUntilSceneExit;
        SetFan(shouldRunFan, forceRequest);
    }

    private static bool IsTargetScene(Scene scene)
    {
        if (!scene.IsValid()) return false;
        if (string.Equals(scene.name, TargetSceneName, StringComparison.OrdinalIgnoreCase)) return true;
        return string.Equals(scene.path, TargetScenePath, StringComparison.OrdinalIgnoreCase);
    }

    private void SetFan(bool on, bool forceRequest = false)
    {
        if (!forceRequest && requestedFanState.HasValue && requestedFanState.Value == on)
            return;

        requestedFanState = on;

        if (TrySendSerial(on))
            return;

        if (requestRoutine != null)
            StopCoroutine(requestRoutine);

        requestRoutine = StartCoroutine(SendFanRequest(on));
    }

    private bool TrySendSerial(bool on)
    {
        if (string.IsNullOrWhiteSpace(serialPortName))
            return false;

        try
        {
            string scriptPath = Path.Combine(Application.streamingAssetsPath, SerialScriptFileName);
            if (!File.Exists(scriptPath))
                return false;

            string command = on ? "fan/on" : "fan/off";
            var processInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -File {QuoteArgument(scriptPath)} -PortName {QuoteArgument(serialPortName)} -CommandText {QuoteArgument(command)}",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };

            using (var process = System.Diagnostics.Process.Start(processInfo))
            {
                if (process == null)
                    return false;

                if (!process.WaitForExit(SerialProcessTimeoutMilliseconds))
                {
                    try
                    {
                        process.Kill();
                    }
                    catch (Exception)
                    {
                        // Ignore shutdown errors from a timed-out helper process.
                    }

                    throw new TimeoutException("Serial helper timed out.");
                }

                if (process.ExitCode != 0)
                {
                    string error = process.StandardError.ReadToEnd().Trim();
                    throw new IOException(error.Length > 0 ? error : "Serial helper failed.");
                }
            }

            Debug.Log($"[ESP32 Fan] Serial {(on ? "ON" : "OFF")} -> {serialPortName}");
            return true;
        }
        catch (Exception ex)
        {
            if (!serialUnavailableLogged)
            {
                Debug.LogWarning($"[ESP32 Fan] Serial control unavailable on {serialPortName}. Close Arduino Serial Monitor/Arduino IDE or edit StreamingAssets/esp32_fan_serial.txt. {ex.Message}");
                serialUnavailableLogged = true;
            }

            return false;
        }
    }

    private static string QuoteArgument(string value)
    {
        return "\"" + value.Replace("\"", "\\\"") + "\"";
    }

    private IEnumerator SendFanRequest(bool on)
    {
        string url = esp32BaseUrl.TrimEnd('/') + (on ? "/fan/on" : "/fan/off");

        for (int attempt = 0; attempt <= RetryCount; attempt++)
        {
            using (UnityWebRequest request = UnityWebRequest.Get(url))
            {
                request.timeout = RequestTimeoutSeconds;
                UnityWebRequestAsyncOperation operation;
                try
                {
                    operation = request.SendWebRequest();
                }
                catch (InvalidOperationException ex)
                {
                    Debug.LogWarning($"[ESP32 Fan] Unity blocked the HTTP request. Enable Player Settings > Allow downloads over HTTP > Always allowed. {ex.Message}");
                    requestRoutine = null;
                    yield break;
                }

                yield return operation;

                if (request.result == UnityWebRequest.Result.Success)
                {
                    Debug.Log($"[ESP32 Fan] {(on ? "ON" : "OFF")} -> {url}");
                    requestRoutine = null;
                    yield break;
                }

                Debug.LogWarning($"[ESP32 Fan] Request failed ({attempt + 1}/{RetryCount + 1}): {url} / {request.error}");
            }

            if (attempt < RetryCount)
                yield return new WaitForSeconds(RetryDelaySeconds);
        }

        requestRoutine = null;
    }

    private static string LoadBaseUrl()
    {
        string path = Path.Combine(Application.streamingAssetsPath, ConfigFileName);
        if (!File.Exists(path)) return DefaultBaseUrl;

        foreach (string rawLine in File.ReadAllLines(path))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
            return line;
        }

        return DefaultBaseUrl;
    }

    private static string LoadSerialPortName()
    {
        string path = Path.Combine(Application.streamingAssetsPath, SerialConfigFileName);
        if (!File.Exists(path)) return DefaultSerialPortName;

        foreach (string rawLine in File.ReadAllLines(path))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
            return line;
        }

        return "";
    }

    private void OnApplicationQuit()
    {
        isQuitting = true;
        SendOffBlocking();
    }

    private void SendOffBlocking()
    {
        if (TrySendSerial(false))
            return;

        try
        {
            string url = esp32BaseUrl.TrimEnd('/') + "/fan/off";
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET";
            request.Timeout = 1000;

            using (request.GetResponse())
            {
            }
        }
        catch (Exception)
        {
            // The app may already be shutting down or the ESP32 may be disconnected.
        }
    }

    private void OnDestroy()
    {
        if (instance != this) return;

        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.activeSceneChanged -= HandleActiveSceneChanged;
        SceneFadeOutLoader.OnFadeStarted -= HandleFadeStarted;
        EndingSequenceController.OnEndingVideoStarted -= HandleEndingVideoStarted;

        if (!isQuitting)
            SendOffBlocking();

        instance = null;
    }
}
