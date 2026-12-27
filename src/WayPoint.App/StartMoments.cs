using System.Diagnostics;

namespace WayPoint.App;

/// <summary>What a start goes through, in its usual order. Which moment came is told by its name, never by a text from outside.</summary>
internal enum StartMoment { ProcessBegun, FirstFrame, ServerListening, BrowserReady, BrowserInWindow, NavigationBegun, NavigationDone, PageDrawn, WindowShown }

/// <summary>What of a start is told with its length.</summary>
internal enum StartStep { BrowserTry, CacheCleared }

/// <summary>
/// When each moment of the start came, in milliseconds since Windows began the process, one line each. A line holds the
/// moment's name and numbers and nothing else: no path and no address can get in. Any thread may tell a moment.
/// </summary>
internal sealed class StartMoments
{
    private readonly object _gate = new();
    private readonly TimeSpan _before;
    private readonly long _made = Stopwatch.GetTimestamp();
    private readonly HashSet<StartMoment> _come = [];
    private readonly List<string> _kept = [];
    private Action<string>? _log;
    private int _tries;
    private bool _over;

    /// <param name="before">How long the process has run already.</param>
    public StartMoments(TimeSpan before)
    {
        _before = before > TimeSpan.Zero ? before : TimeSpan.Zero;
        _come.Add(StartMoment.ProcessBegun);
        _kept.Add(Line(Name(StartMoment.ProcessBegun), 0));
    }

    public static StartMoments OfThisProcess()
    {
        using var process = Process.GetCurrentProcess();
        return new(DateTime.Now - process.StartTime);
    }

    /// <summary>
    /// From here on the lines are written, those kept so far first. Until then the log still belongs to the run before: a
    /// reset may remove it, and its end is read for a report.
    /// </summary>
    public void WriteTo(Action<string> log)
    {
        lock (_gate)
        {
            _log = log;
            _kept.ForEach(log);
            _kept.Clear();
        }
    }

    /// <summary>The moment is now. Only its first time counts.</summary>
    public void Mark(StartMoment moment)
    {
        lock (_gate)
            if (!_over && _come.Add(moment)) Write(Line(Name(moment), Now));
    }

    /// <summary>A step is over now, however it went.</summary>
    /// <param name="began">Its beginning, from <see cref="Stopwatch.GetTimestamp"/>.</param>
    public void Took(StartStep step, long began)
    {
        lock (_gate)
        {
            if (_over) return;
            var name = step == StartStep.BrowserTry ? $"browser try {++_tries}" : "cache cleared";
            Write($"{Line(name, Now)[..^1]}, took {(long)Stopwatch.GetElapsedTime(began).TotalMilliseconds} ms.");
        }
    }

    /// <summary>The window could not be used, or the start has none: what a later window does is no part of the start.</summary>
    public void End()
    {
        lock (_gate) _over = true;
    }

    private long Now => (long)(_before + Stopwatch.GetElapsedTime(_made)).TotalMilliseconds;

    private void Write(string line)
    {
        if (_log is { } log) log(line);
        else _kept.Add(line);
    }

    private static string Line(string name, long at) => $"Start: {name} at {at} ms.";

    internal static string Name(StartMoment moment) => moment switch
    {
        StartMoment.ProcessBegun => "process begun",
        StartMoment.FirstFrame => "first frame",
        StartMoment.ServerListening => "server listening",
        StartMoment.BrowserReady => "browser environment ready",
        StartMoment.BrowserInWindow => "browser in the window",
        StartMoment.NavigationBegun => "navigation begun",
        StartMoment.NavigationDone => "navigation done",
        StartMoment.PageDrawn => "page says it is drawn",
        StartMoment.WindowShown => "window shown",
        _ => throw new ArgumentOutOfRangeException(nameof(moment)),
    };
}
