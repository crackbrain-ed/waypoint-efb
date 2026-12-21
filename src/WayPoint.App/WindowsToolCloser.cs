using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using WayPoint.Core.Apps;
using WayPoint.Core.Closing;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;

namespace WayPoint.App;

public enum PostOutcome { Posted, Refused, Gone }

/// <summary>The calls a test stands in for.</summary>
/// <param name="ProcessOf">The id of the process a window belongs to; 0 for a window that is gone.</param>
/// <param name="Higher">Whether the process runs above wayPoint's own level; null when unreadable.</param>
internal sealed record WindowCalls(
    Func<SafeProcessHandle, string?> PathOf, Func<nint, PostOutcome> Post, Func<nint, int> ProcessOf, Func<SafeProcessHandle, bool?> Higher);

/// <summary>
/// Asks a tool's windows to close, as pressing X does. It ends no process, types nothing and answers no question: a
/// tool that stays open is left open with the reason. The only file with the window calls. A tool that runs as
/// administrator, whose close Windows refused, is handed to Windows' own close, which Windows asks the pilot about.
/// </summary>
public sealed class WindowsToolCloser : IToolCloser, IAppCloser
{
    private const uint Close = 0x0010;
    private const int ErrorInvalidWindow = 1400;
    private static readonly TimeSpan Look = TimeSpan.FromMilliseconds(100);

    private readonly Func<ToolId, string?> _processName;
    private readonly TimeSpan _answerWait;
    private readonly TimeProvider _clock;
    private readonly WindowCalls _calls;
    private readonly WindowsElevatedClose? _elevated;

    public WindowsToolCloser(SimSourceKind kind, Func<ToolId, string?> processName, TimeSpan answerWait, TimeProvider clock,
        WindowsElevatedClose elevated)
        : this(kind, processName, answerWait, clock, null, elevated) { }

    /// <param name="elevated">Windows' own close for a tool that runs as administrator; without it such a tool is left open.</param>
    internal WindowsToolCloser(SimSourceKind kind, Func<ToolId, string?> processName, TimeSpan answerWait, TimeProvider clock,
        WindowCalls? calls, WindowsElevatedClose? elevated = null)
    {
        if (kind != SimSourceKind.Real) throw new InvalidOperationException("Only a real run may ask a program to close.");
        (_processName, _answerWait, _clock, _elevated) = (processName, answerWait, clock, elevated);
        _calls = calls ?? RealCalls;
    }

    internal static WindowCalls RealCalls { get; } = new(ToolProcess.PathOf, Send, ToolProcess.ProcessOf, ToolProcess.Higher);

    public async Task<ToolClosed> CloseAsync(ToolId tool, string? executable, CancellationToken ct)
    {
        if (_processName(tool) is not { } name) return new(CloseResult.NotRunning);
        var processes = Process.GetProcessesByName(name);
        try
        {
            var answers = await Task.WhenAll(processes.Where(p => p.Id != Environment.ProcessId).Select(p => One(p, executable, ct)));
            // The worst of them speaks for the tool.
            return answers.FirstOrDefault(a => a.Result == CloseResult.LeftOpen)
                ?? answers.FirstOrDefault(a => a.Result == CloseResult.Closed)
                ?? new ToolClosed(CloseResult.NotRunning);
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }

    /// <summary>The one run wayPoint started, asked as a tool is.</summary>
    public async Task<ToolClosed> CloseAsync(AppRun run, CancellationToken ct)
    {
        if (run.ProcessId == Environment.ProcessId) return new(CloseResult.NotRunning);
        // Held while it is asked, so the id can't pass to another program after the check.
        using var handle = ToolProcess.Open(run.ProcessId, out var error);
        if (handle.IsInvalid)
        {
            return error == ToolProcess.ErrorInvalidParameter
                ? new(CloseResult.NotRunning) : new(CloseResult.LeftOpen, LeftOpen.CantRead);
        }
        if (ToolProcess.Ended(handle) || ToolProcess.MadeAt(handle) != run.MadeAt) return new(CloseResult.NotRunning);
        try
        {
            using var process = Process.GetProcessById(run.ProcessId);
            return await One(process, run.Path, ct);
        }
        catch (ArgumentException) { return new(CloseResult.NotRunning); }
    }

    private async Task<ToolClosed> One(Process process, string? executable, CancellationToken ct)
    {
        // Held to the end, so the process id can't pass to another program between the check and the post.
        using var handle = ToolProcess.Open(process.Id, out var error);
        if (handle.IsInvalid)
        {
            return error == ToolProcess.ErrorInvalidParameter
                ? new(CloseResult.NotRunning) : new(CloseResult.LeftOpen, LeftOpen.CantRead);
        }
        if (ToolProcess.Ended(handle)) return new(CloseResult.NotRunning);
        if (_calls.PathOf(handle) is not { } path) return new(CloseResult.LeftOpen, LeftOpen.CantRead);
        if (executable is null) return new(CloseResult.LeftOpen, LeftOpen.NoPath);
        if (!ToolProcess.SamePath(path, executable))
            return new(CloseResult.LeftOpen, LeftOpen.OtherPlace);

        // Listed once: a question that appears later is never touched.
        var (windows, asking) = ToolProcess.Windows(process, _calls.ProcessOf);
        LeftOpen? why = asking ? LeftOpen.Asking : windows.Count == 0 ? LeftOpen.NoWindow : null;
        if (why is null)
        {
            foreach (var window in windows)
                // Looked at again: the window handle may have passed to another program since the listing.
                if (_calls.ProcessOf(window) == process.Id && _calls.Post(window) == PostOutcome.Refused)
                    why = LeftOpen.Refused;
        }
        // Refused, and not at wayPoint's own level: Windows itself may ask it, once the pilot says yes to Windows.
        if (why == LeftOpen.Refused && _elevated is not null && _calls.Higher(handle) != false)
        {
            why = await _elevated.AskAsync(handle, process.Id, ct) switch
            {
                ElevatedAnswer.Asked => null,
                ElevatedAnswer.Declined => LeftOpen.Declined,
                _ => LeftOpen.Refused,
            };
        }

        // From the answer to Windows' question on, never while the pilot reads it.
        var from = _clock.GetTimestamp();
        while (!ToolProcess.Ended(handle))
        {
            if (_clock.GetElapsedTime(from) >= _answerWait) return new(CloseResult.LeftOpen, why ?? LeftOpen.StillOpen);
            await Task.Delay(Look, _clock, ct);
        }
        return new(CloseResult.Closed);
    }

    private static PostOutcome Send(nint window)
    {
        if (PostMessage(window, Close, 0, 0)) return PostOutcome.Posted;
        return Marshal.GetLastWin32Error() == ErrorInvalidWindow ? PostOutcome.Gone : PostOutcome.Refused;
    }

    [DllImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)]
    private static extern bool PostMessage(nint window, uint message, nint first, nint second);
}
