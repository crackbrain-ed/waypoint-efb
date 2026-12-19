using System.Diagnostics;
using System.Runtime.InteropServices;
using WayPoint.Core.Setup;
using WayPoint.Core.Starting;

namespace WayPoint.App;

/// <summary>
/// Brings a running tool's window forward, or starts the tool. Nothing is written into the tool: its window is only
/// raised, as the pilot would with the task bar. Windows may refuse the raise when wayPoint is not in front; the
/// window then flashes in the task bar and the answer is still <see cref="FrontResult.Brought"/>.
/// </summary>
internal sealed class WindowsAppFront(Func<ToolId, string?> processName, IToolStarter starter) : IAppFront
{
    private const int Restore = 9;

    public async Task<FrontResult> BringAsync(ToolId tool, CancellationToken ct)
    {
        if (processName(tool) is not { } name) return FrontResult.NotFound;
        var processes = Process.GetProcessesByName(name).Where(p => p.Id != Environment.ProcessId).ToList();
        try
        {
            foreach (var process in processes)
            {
                var (windows, _) = ToolProcess.Windows(process, ToolProcess.ProcessOf);
                if (windows.Count == 0) continue;
                var window = windows[0];
                if (ToolProcess.Minimised(window)) ShowWindow(window, Restore);
                SetForegroundWindow(window);
                return FrontResult.Brought;
            }
        }
        finally { foreach (var process in processes) process.Dispose(); }
        return await starter.StartAsync(tool, ct) switch
        {
            StartResult.Started or StartResult.AlreadyRunning => FrontResult.Started,
            StartResult.NoFile => FrontResult.NotFound,
            _ => FrontResult.Failed,
        };
    }

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint window, int command);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint window);
}
