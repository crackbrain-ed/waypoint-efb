using System.Runtime.InteropServices;

/// <summary>
/// Run inside wayPoint's own program before its Main, through DOTNET_STARTUP_HOOKS: the program has nothing a test could
/// press for a crash or for its normal end. A file "crash" or "end" in the folder of WAYPOINT_TEST_ORDERS does it, for one of
/// several with its process id behind it ("crash-12"); the id stands there as a file's name, and as "watch-12" for the run that
/// only watches for a crash.
/// </summary>
internal static class StartupHook
{
    private const uint Quit = 0x0012;

    public static void Initialize()
    {
        if (Environment.GetEnvironmentVariable("WAYPOINT_TEST_ORDERS") is not { Length: > 0 } folder) return;
        // The launcher (HiddenDesktop) is a .NET program too and hands the variables on.
        if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) != "WayPoint.App") return;
        var watches = Environment.GetCommandLineArgs().Contains(WayPoint.App.Comeback.Switch);
        File.WriteAllText(Path.Combine(folder, $"{(watches ? "watch-" : "")}{Environment.ProcessId}"), "");
        if (watches) return;
        bool Ordered(string what) => File.Exists(Path.Combine(folder, what)) || File.Exists(Path.Combine(folder, $"{what}-{Environment.ProcessId}"));
        // This is the thread of Main and of the windows.
        var windows = GetCurrentThreadId();
        new Thread(() =>
        {
            while (true)
            {
                if (Ordered("crash")) throw new InvalidOperationException("example crash");
                // Ends the windows' loop, as the tray's End does.
                if (Ordered("end")) { PostThreadMessage(windows, Quit, 0, 0); return; }
                Thread.Sleep(50);
            }
        }) { IsBackground = true }.Start();
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", EntryPoint = "PostThreadMessageW")]
    private static extern bool PostThreadMessage(uint thread, uint message, nint wide, nint @long);
}
