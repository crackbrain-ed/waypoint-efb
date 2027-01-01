using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Starting;

namespace WayPoint.App;

/// <param name="Watch">Looks before anything is started.</param>
/// <param name="Clock">Real time, never the replay's: the waits are the pilot's.</param>
public sealed record StartingParts(IProgramWatch Watch, IToolStarter Starter, TimeProvider Clock);

/// <summary>Starting the flight's programs: one attempt at a time is decided on the channel, and made off it.</summary>
public sealed partial class SessionWorker
{
    private Task _startingLoop = Task.CompletedTask;
    private readonly SemaphoreSlim _startingTurn = new(1, 1);
    /// <summary>The attempts made; no turn waits for them.</summary>
    private readonly System.Collections.Concurrent.ConcurrentBag<Task> _starts = [];
    private readonly long _startingFrom;
    /// <summary>Used on the session's channel only.</summary>
    private readonly List<(string Flight, string Id, CancellationTokenSource Cancel)> _attempts = [];
    /// <summary>Asked to close and not answered yet. Used on the session's channel only.</summary>
    private readonly HashSet<string> _busy = [];
    /// <summary>The programs logged as running already, per flight. Used on the session's channel only.</summary>
    private readonly HashSet<(string? Flight, string Tool)> _runningLogged = [];

    private TimeSpan StartingElapsed() => _plans!.Starting!.Clock.GetElapsedTime(_startingFrom);

    /// <summary>On the channel, with an accepted Start.</summary>
    private void Started(FlightSession session, DateTimeOffset now)
    {
        // Held until the booking, the plan and the filing are seen; a flight without a plan is let go in this same command.
        if (_plans?.Starting is not null) session.BeginStarts(now, StartingElapsed(), held: true);
        _closing.FlightStarted(session.SimLinked);
        SeeClosing(session);
    }

    /// <summary>After each work item: once the flight may start, its programs are let go.</summary>
    private void ReleaseHeld(FlightSession session, DateTimeOffset now)
    {
        // Closing: what is let go now would have no step behind it. The next start of wayPoint carries on.
        if (_plans?.Starting is not null && !_stop.IsCancellationRequested) session.ReleaseStarts(now, StartingElapsed());
    }

    /// <summary>"Start the apps anyway", after a step the pilot left out.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> StartAnywayAsync(string id) =>
        HandCommand((s, now) => _plans?.Starting is null ? CommandResult.NothingHeld : s.StartAnyway(id, now, StartingElapsed()));

    /// <summary>"Start the rest", after a run that stopped halfway or stands still, or a program that did not start.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> StartRestAsync(string id) =>
        HandCommand((s, now) => _plans?.Starting is null ? CommandResult.NothingHeld : s.StartRest(id, now, StartingElapsed()));

    private async Task PollToStart()
    {
        // On the starting clock, as every wait of the starts is: a test that moves that clock by hand has no look come between its steps.
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), _plans!.Starting!.Clock);
        try
        {
            do await PollStartingAsync(); while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>One look for starting the tools. The program it starts is not waited for.</summary>
    public async Task PollStartingAsync()
    {
        if (_plans is not { Starting: { } parts } plans || !Acts) return;
        try
        {
            await _startingTurn.WaitAsync(_stop.Token);
            try
            {
                // A program on its way out when the look is taken may be gone, and answered for, when it is applied.
                var (look, ran, leaving) = await Command((s, _) => (s.StartLook(StartingElapsed()), s.StartLookApps(StartingElapsed()), _busy.ToHashSet()));
                if (look.Count == 0 && ran.Count == 0) return;
                var at = StartingElapsed();
                var (running, (apps, there)) = await Task.Run(() => (parts.Watch.Running(look), AppsRunning(ran)), _stop.Token);
                var attempt = await Command((s, now) =>
                {
                    plans.Setup.Reload();
                    leaving.UnionWith(_busy);
                    // A program running before wayPoint looked is started by nobody: the log says so once.
                    foreach (var (tool, runs) in running)
                        if (runs == true && _runningLogged.Add((s.FlightId, tool))) _log?.Invoke($"Starting {tool}: already running.");
                    s.AppFilesThere(there);
                    foreach (var (id, runs) in apps) if (runs == true && !_busyApps.Contains(id)) _appStarts.Seen(id);
                    if (!Acts || s.StartStep(running, leaving, at, StartingElapsed(), now, _busyApps, apps) is not { } give) return default;
                    Interlocked.Increment(ref _acts);
                    if (give.Entry.Tool is null) _appStarts.Attempting(give.Entry.Id);
                    return (give.FlightId, give.Entry, Token: (CancellationToken?)Wanted(give.FlightId, give.Entry.Id));
                });
                if (attempt is (var flight, { Tool: { } tool } entry, { } token)) _starts.Add(Acting(() => Attempt(parts, flight, tool, entry.Pressed, token)));
                else if (attempt is (var forFlight, { } app, { } ct)) _starts.Add(Acting(() => AttemptApp(app.Id, null, forFlight, app.Pressed, ct)));
            }
            finally { _startingTurn.Release(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log?.Invoke($"Starting the tools failed: {e.GetType().Name}"); }
    }

    /// <summary>The pilot's apps by their path, null for one that can't be told; and those whose file is there.</summary>
    private (Dictionary<string, bool?> Running, HashSet<string> There) AppsRunning(IReadOnlyList<string> ids)
    {
        if (ids.Count == 0) return ([], []);
        var paths = _plans?.Apps?.Stored.Where(a => ids.Contains(a.Id)).ToDictionary(a => a.Id, a => a.Path) ?? [];
        var seen = paths.Count == 0 ? new Dictionary<string, bool?>() : _plans!.Apps!.Parts.Watch.Running(paths.Values.Distinct().ToList());
        return (ids.ToDictionary(id => id, id => paths.TryGetValue(id, out var path) ? seen.GetValueOrDefault(path) : null),
            paths.Where(p => _plans!.Apps!.Parts.Sources.Exists(p.Value)).Select(p => p.Key).ToHashSet());
    }

    /// <summary>On the channel, with the attempt: a cancel that follows ends it.</summary>
    private CancellationToken Wanted(string flight, string id)
    {
        var cancel = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        _attempts.Add((flight, id, cancel));
        return cancel.Token;
    }

    /// <summary>On the channel: an attempt given up may still answer, and must not answer for a newer one of the same program.</summary>
    private bool Stands(CancellationToken attempt) => _attempts.Any(a => a.Cancel.Token == attempt);

    /// <summary>The attempts made so far.</summary>
    public Task StartsAnswered() => Task.WhenAll(_starts);

    private async Task Attempt(StartingParts parts, string flight, string tool, bool pressed, CancellationToken ct)
    {
        StartResult result;
        try
        {
            // Looked at again: the pilot may have started it since.
            var again = parts.Watch.Running([tool]).GetValueOrDefault(tool);
            if (again == true)
            {
                result = StartResult.AlreadyRunning;
                _log?.Invoke($"Starting {tool}: already running.");
            }
            else if (again is null) result = StartResult.CantTell;
            else
            {
                ct.ThrowIfCancellationRequested();
                _log?.Invoke($"Starting {tool}.");
                result = await (pressed ? parts.Starter.StartAsync(tool, ct) : parts.Starter.StartBehindAsync(tool, ct));
                _log?.Invoke($"Starting {tool}: {result}.");
            }
        }
        catch (OperationCanceledException) { return; }
        catch (Exception e)
        {
            _log?.Invoke($"Starting {tool} failed: {e.GetType().Name}");
            result = StartResult.Refused;
        }
        _work.Writer.TryWrite((s, now) =>
        {
            if (Stands(ct)) s.StartAnswered(flight, tool, result, StartingElapsed(), now);
        });
    }

    /// <summary>Before a command answers and after each work item: an attempt no longer wanted must not start anything.</summary>
    private void EndAttempts()
    {
        for (var i = _attempts.Count - 1; i >= 0; i--)
        {
            var (flight, id, cancel) = _attempts[i];
            if (_session.StillStarting(flight, id)) continue;
            cancel.Cancel();
            _attempts.RemoveAt(i);
        }
    }
}
