using System.Runtime.InteropServices;

/// <summary>
/// Run inside wayPoint's own program before its Main, through DOTNET_STARTUP_HOOKS: the program has nothing a test could
/// press for a crash or for its normal end. A file "crash" or "end" in the folder of WAYPOINT_TEST_ORDERS does it; the
/// program's process id stands there as a file's name.
/// </summary>
internal static class StartupHook
{
    private const uint Quit = 0x0012;

    public static void Initialize()
    {
        if (Environment.GetEnvironmentVariable("WAYPOINT_TEST_ORDERS") is not { Length: > 0 } folder) return;
        // The launcher (HiddenDesktop) is a .NET program too and hands the variables on.
        if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) != "WayPoint.App") return;
        File.WriteAllText(Path.Combine(folder, $"{Environment.ProcessId}"), "");
        // This is the thread of Main and of the windows.
        var windows = GetCurrentThreadId();
        new Thread(() =>
        {
            while (true)
            {
                if (File.Exists(Path.Combine(folder, "crash"))) throw new InvalidOperationException("example crash");
                // Ends the windows' loop, as the tray's End does.
                if (File.Exists(Path.Combine(folder, "end"))) { PostThreadMessage(windows, Quit, 0, 0); return; }
                Thread.Sleep(50);
            }
        }) { IsBackground = true }.Start();
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", EntryPoint = "PostThreadMessageW")]
    private static extern bool PostThreadMessage(uint thread, uint message, nint wide, nint @long);
}
