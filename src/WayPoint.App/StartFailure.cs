namespace WayPoint.App;

/// <summary>A start that can't go on: the splash goes, then the pilot is told why.</summary>
internal static class StartFailure
{
    /// <param name="show">Shows the message; it may wait for the pilot.</param>
    /// <returns>The code the program ends with.</returns>
    public static int Tell(int code, string message, Action<string>? log, ISplash? splash, Action<string> show)
    {
        splash?.End();
        log?.Invoke(message);
        show(message);
        return code;
    }
}
