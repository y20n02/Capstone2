using UnityEngine;

namespace Hanok.Managers
{
    /// <summary>
    /// Leap SDK 의 LoadScene race condition 으로 인한
    /// MissingReferenceException 콘솔 로그를 silence.
    /// 다른 로그는 정상 출력.
    /// </summary>
    [DefaultExecutionOrder(-32000)]
    public class LeapErrorSilencer : MonoBehaviour
    {
        static bool _installed;

        void Awake()
        {
            if (_installed) return;
            _installed = true;
            var orig = Debug.unityLogger.logHandler;
            Debug.unityLogger.logHandler = new FilterHandler(orig);
        }

        class FilterHandler : ILogHandler
        {
            readonly ILogHandler _orig;
            public FilterHandler(ILogHandler o) { _orig = o; }

            public void LogException(System.Exception ex, Object context)
            {
                if (ex is MissingReferenceException && ex.Message != null
                    && ex.Message.Contains("LeapServiceProvider"))
                    return; // silence
                _orig.LogException(ex, context);
            }

            public void LogFormat(LogType type, Object context, string format, params object[] args)
            {
                _orig.LogFormat(type, context, format, args);
            }
        }
    }
}
