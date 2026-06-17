public static class GuideInputGate
{
    private static int _lockCount;

    public static bool IsLocked => _lockCount > 0;

    public static void PushLock()
    {
        _lockCount++;
    }

    public static void PopLock()
    {
        if (_lockCount > 0)
            _lockCount--;
    }

    public static void Reset()
    {
        _lockCount = 0;
    }
}
