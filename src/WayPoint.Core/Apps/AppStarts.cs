namespace WayPoint.Core.Apps;

/// <summary>A question or a failed start told to the pilot.</summary>
/// <param name="Kind">changed or failed.</param>
/// <param name="Why">For a failed start: needsAdmin, missing, refused, cantTell or badOptions.</param>
/// <param name="Hash">The file the question was raised for.</param>
/// <param name="Flight">The flight it was to start for; null for one that starts with wayPoint.</param>
public sealed record AppNotice(string Key, string Id, string Kind, string? Why, string? Hash, string? Flight = null);

/// <param name="Over">The key is no longer a question.</param>
/// <param name="Start">Set when the pilot answered Start: the file they approve.</param>
/// <param name="Flight">The flight a changed file's start, or a second try, is for.</param>
/// <param name="Again">The pilot wants a second try of the file they have: Windows' prompt was not accepted.</param>
public sealed record AppAnswer(bool Over, string? Id = null, string? Start = null, string? Flight = null, bool Again = false);

/// <summary>
/// The apps that start with wayPoint, and what became of every app's start. An app of a flight is started by the flight's
/// own run alone. No clock and no IO of its own, and used on the session's channel only.
/// </summary>
public sealed class AppStarts
{
    private bool _wayPointDue;
    /// <summary>Waiting for their turn, with wayPoint.</summary>
    private readonly List<string> _due = [];
    private readonly HashSet<string> _trying = [];
    private readonly Dictionary<string, AppNotice> _notices = [];
    private readonly Dictionary<string, AppRun> _runs = [];
    private int _keys;

    /// <summary>Once per run of wayPoint; taken with the first step, when the settings are read.</summary>
    public void WayPointStarted() => _wayPointDue = true;

    public IReadOnlyList<AppNotice> Notices => _notices.Values.OrderBy(n => int.Parse(n.Key[1..])).ToList();

    public IReadOnlyDictionary<string, AppRun> Runs => _runs;

    /// <summary>An app switched off, or gone, waits for nothing and has no question; nor has one of a flight that is over.</summary>
    /// <param name="flight">The flight whose programs are started now.</param>
    public void Keep(IReadOnlyList<PilotApp> apps, string? flight)
    {
        var on = apps.Where(a => a.On).Select(a => a.Id).ToHashSet();
        foreach (var gone in _notices.Values.Where(n => !on.Contains(n.Id) || (n.Flight is { } f && f != flight)).ToList()) _notices.Remove(gone.Id);
        _due.RemoveAll(id => !on.Contains(id));
    }

    /// <summary>The apps to attempt now.</summary>
    /// <param name="leaving">Apps on their way out: their turn waits.</param>
    public IReadOnlyList<string> Step(IReadOnlyList<PilotApp> apps, IReadOnlySet<string> leaving)
    {
        if (_wayPointDue)
        {
            _wayPointDue = false;
            _due.AddRange(apps.Where(a => a.On && a.Moment == AppMoment.WithWayPoint).Select(a => a.Id));
        }
        _due.RemoveAll(id => !apps.Any(a => a.Id == id && a.On));
        var now = _due.Where(id => !_trying.Contains(id) && !leaving.Contains(id)).ToList();
        foreach (var id in now)
        {
            _due.Remove(id);
            _trying.Add(id);
        }
        return now;
    }

    /// <summary>A flight's own run attempts it: until that is answered no answer to a notice starts it as well.</summary>
    public void Attempting(string id) => _trying.Add(id);

    /// <summary>What became of an attempt.</summary>
    /// <param name="hash">The file found, for a changed one.</param>
    public void Answered(string id, AppStartResult result, string? hash, AppRun? run, string? flight = null)
    {
        _trying.Remove(id);
        switch (result)
        {
            case AppStartResult.Started:
                if (run is not null) _runs[id] = run;
                _notices.Remove(id);
                break;
            case AppStartResult.AlreadyRunning or AppStartResult.StartedBySim:
                _notices.Remove(id);
                break;
            case AppStartResult.Changed:
                Raise(id, "changed", null, hash, flight);
                break;
            default:
                Raise(id, "failed", System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(result.ToString()), null, flight);
                break;
        }
    }

    /// <summary>An attempt that was given up: the app was off or gone, or its flight is over.</summary>
    public void Dropped(string id)
    {
        _trying.Remove(id);
        _notices.Remove(id);
    }

    /// <summary>Started before wayPoint itself started again. One started since stands.</summary>
    public void RanBefore(string id, AppRun run) => _runs.TryAdd(id, run);

    /// <summary>It runs: nothing is left to ask about its start.</summary>
    public void Seen(string id) => _notices.Remove(id);

    private void Raise(string id, string kind, string? why, string? hash, string? flight) =>
        _notices[id] = new($"n{++_keys}", id, kind, why, hash, flight);

    /// <summary>The pilot's answer. An approved start is marked as under way: the caller makes it.</summary>
    public AppAnswer Answer(string key, bool start)
    {
        if (_notices.Values.FirstOrDefault(n => n.Key == key) is not { } notice) return new(true);
        var again = notice is { Kind: "failed", Why: "needsAdmin" };
        if (start && (again || notice.Kind == "changed"))
        {
            if (!_trying.Add(notice.Id)) return new(true);
            _notices.Remove(notice.Id);
            return new(false, notice.Id, notice.Hash, notice.Flight, again);
        }
        _notices.Remove(notice.Id);
        return new(false, notice.Id, Flight: notice.Kind == "changed" ? notice.Flight : null);
    }
}
