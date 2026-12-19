using System.Runtime.InteropServices;

namespace WayPoint.App;

/// <summary>A second start of the program asks the running one to show its window.</summary>
/// <param name="key">Names the data folder: one instance has one.</param>
public sealed class SecondStart(string key) : IDisposable
{
    private readonly EventWaitHandle _event = new(false, EventResetMode.AutoReset, $@"Local\wayPoint-open-{key}");
    private RegisteredWaitHandle? _wait;

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int process);

    public void Ask()
    {
        // Without this the running instance could only flash its taskbar button.
        AllowSetForegroundWindow(-1);
        _event.Set();
    }

    /// <summary>A start that asked before this is heard at once.</summary>
    public void Listen(Action open) =>
        _wait = ThreadPool.RegisterWaitForSingleObject(_event, (_, _) => open(), null, Timeout.Infinite, executeOnlyOnce: false);

    public void Dispose()
    {
        _wait?.Unregister(null);
        _event.Dispose();
    }
}
