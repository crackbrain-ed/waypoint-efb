using WayPoint.Core.Apps;
using WayPoint.Core.Closing;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;

namespace WayPoint.App;

/// <summary>Starting and closing the pilot's apps: decided on the channel, done off it.</summary>
public sealed partial class SessionWorker
{
    private Task _appsLoop = Task.CompletedTask;
    private readonly SemaphoreSlim _appsTurn = new(1, 1);
    private readonly System.Collections.Concurrent.ConcurrentBag<Task> _appAttempts = [];
    /// <summary>Used on the session's channel only.</summary>
    private readonly AppStarts _appStarts = new();
    /// <summary>Apps asked to close and not answered yet. Used on the session's channel only.</summary>
    private readonly HashSet<string> _busyApps = [];
    /// <summary>Runs wayPoint started that were seen gone.</summary>
    private readonly HashSet<AppRun> _ranOut = [];

    private async Task PollForApps()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            do await PollAppsAsync(); while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>One look for the apps that start with wayPoint. No program is waited for.</summary>
    public async Task PollAppsAsync()
    {
        if (_plans is not { Apps: { } apps } plans) return;
        try
        {
            await _appsTurn.WaitAsync(_stop.Token);
            try
            {
                plans.Setup.Reload();
                // Unread settings are not "no apps": nothing is decided on them.
                if (!plans.Setup.Loaded) return;
                var due = await Command((_, _) =>
                {
                    var starts = Acts ? _appStarts.Step(apps.Stored, _busyApps) : [];
                    Interlocked.Add(ref _acts, starts.Count);
                    return starts;
                });
                foreach (var id in due) _appAttempts.Add(Acting(() => AttemptApp(id, null, null, pressed: false, _stop.Token)));
            }
            finally { _appsTurn.Release(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log?.Invoke($"Starting your apps failed: {e.GetType().Name}"); }
    }

    /// <summary>The attempts made so far.</summary>
    public Task AppsAnswered() => Task.WhenAll(_appAttempts);

    private void AppAnswered(string? flight, CancellationToken attempt, string id, AppStartResult result, string? hash = null, AppRun? run = null) =>
        _work.Writer.TryWrite((s, now) =>
        {
            // One that was started all the same is remembered, so it can be closed after the flight.
            _appStarts.Answered(id, result, hash, run, flight);
            if (flight is not null && Stands(attempt)) s.AppStartAnswered(flight, id, result, now);
        });

    private void AppDropped(string? flight, CancellationToken attempt, string id) => _work.Writer.TryWrite((s, now) =>
    {
        _appStarts.Dropped(id);
        if (flight is not null && Stands(attempt)) s.AppStartAnswered(flight, id, null, now);
    });

    /// <summary>One attempt, with the app as the settings have it now.</summary>
    /// <param name="approved">The hash the pilot said yes to, or null.</param>
    /// <param name="flight">The flight whose run asks for it; null for one that starts with wayPoint.</param>
    /// <param name="pressed">The pilot asked for the app itself: it may come to the front.</param>
    /// <param name="ct">Cancelled once the start is not wanted any more.</param>
    private async Task AttemptApp(string id, string? approved, string? flight, bool pressed, CancellationToken ct)
    {
        if (_plans!.Apps is not { } apps)
        {
            AppDropped(flight, ct, id);
            return;
        }
        void AppAnswered(string app, AppStartResult result, string? hash = null, AppRun? run = null) => this.AppAnswered(flight, ct, app, result, hash, run);
        var parts = apps.Parts;
        try
        {
            if (apps.Stored.FirstOrDefault(a => a.Id == id) is not { On: true } app || _plans.Setup.Programs.Has(app.Id)
                || apps.Rules().Covers(app.Path))
            {
                AppDropped(flight, ct, id);
                return;
            }
            SimStarts simList;
            try { simList = SimStartList.Parse(parts.Sources.SimStartList()); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { simList = new(false, []); }
            if (simList.Entries.Any(e => !e.Disabled && AppsService.SamePath(e.Path, app.Path)))
            {
                AppAnswered(id, AppStartResult.StartedBySim);
                return;
            }
            // The sim may start it as well, and it would run twice.
            if (!simList.Readable)
            {
                AppAnswered(id, AppStartResult.CantTell);
                return;
            }
            var path = app.Path;
            // What can't be told is neither started nor taken for running.
            if (parts.Watch.Running([path]).GetValueOrDefault(path) is var runs && runs != false)
            {
                AppAnswered(id, runs is null ? AppStartResult.CantTell : AppStartResult.AlreadyRunning);
                return;
            }
            if (!parts.Sources.Exists(path))
            {
                await apps.ScanAsync();
                // Only a known app is looked for elsewhere, and what is found there needs the pilot's yes.
                if (_plans.Setup.Programs.Known.Find(id) is null || apps.LastScan?.Found.FirstOrDefault(f => f.Id == id) is not { } moved)
                {
                    AppAnswered(id, AppStartResult.Missing);
                    return;
                }
                path = moved.Path;
                if (parts.Watch.Running([path]).GetValueOrDefault(path) is var there && there != false)
                {
                    AppAnswered(id, there is null ? AppStartResult.CantTell : AppStartResult.AlreadyRunning);
                    return;
                }
            }
            // Held through the start, so it can't be swapped between the check and the start.
            using var file = parts.Files.Open(path);
            if (file is null)
            {
                AppAnswered(id, AppStartResult.CantTell);
                return;
            }
            var moved_ = !AppsService.SamePath(path, app.Path);
            if (file.Sha256 != (approved ?? app.Sha256) || (moved_ && approved is null))
            {
                AppAnswered(id, AppStartResult.Changed, file.Sha256);
                return;
            }
            if (approved is not null && (moved_ || approved != app.Sha256)
                && await apps.ApproveAsync(id, path, approved) != SetupResult.Ok)
            {
                // Not saved: nothing starts, and the question stays.
                AppAnswered(id, AppStartResult.Changed, approved);
                return;
            }
            // Checked again: the settings file can be changed by hand.
            if (StartOptions.Of(app, _plans.Setup.Programs.Known) is not { } options)
            {
                AppAnswered(id, AppStartResult.BadOptions);
                return;
            }
            ct.ThrowIfCancellationRequested();
            _log?.Invoke($"Starting {id}.");
            var started = await (pressed ? parts.Starter.StartAsync(path, options, ct) : parts.Starter.StartBehindAsync(path, options, ct));
            _log?.Invoke($"Starting {id}: {started.Result}.");
            if (started is { Result: AppStartResult.Started, Run: null } && app.Close)
                _log?.Invoke($"{id}: wayPoint doesn't know its process, so it will not be asked to close.");
            AppAnswered(id, started.Result, run: started.Run);
        }
        catch (OperationCanceledException) { AppDropped(flight, ct, id); }
        catch (Exception e)
        {
            _log?.Invoke($"Starting {id} failed: {e.GetType().Name}");
            AppAnswered(id, AppStartResult.Refused);
        }
    }

    /// <summary>The pilot's answer to a notice.</summary>
    public async Task<(CommandResult Result, Snapshot Snapshot)> AnswerAppAsync(string key, bool start)
    {
        (string Id, string? Hash, string? Flight, CancellationToken Token)? wanted = null;
        var answer = await Command((s, now) =>
        {
            if (start && NoAct is { } not) return not;
            var said = _appStarts.Answer(key, start);
            if (said.Over) return CommandResult.NoticeOver;
            if (said is { Start: null, Again: false })
            {
                if (said.Flight is { } of) s.StartAppLeft(of, said.Id!, now);
                return CommandResult.Ok;
            }
            if (said.Flight is { } flight && !s.StartAppAgain(flight, said.Id!, StartingElapsed(), now))
            {
                _appStarts.Dropped(said.Id!);
                return CommandResult.NoticeOver;
            }
            Interlocked.Increment(ref _acts);
            wanted = (said.Id!, said.Start, said.Flight, said.Flight is null ? _stop.Token : Wanted(said.Flight, said.Id!));
            return CommandResult.Ok;
        });
        // A second try takes the way of the first: what runs by then is not started again, and a changed file is asked about.
        if (wanted is { } yes) _appAttempts.Add(Acting(() => AttemptApp(yes.Id, yes.Hash, yes.Flight, pressed: true, yes.Token)));
        return answer;
    }

    /// <summary>After each work item: the notices as the page is told them.</summary>
    private void SeeApps()
    {
        if (_plans is not { Apps: { } apps } plans || !plans.Setup.Loaded) return;
        var stored = apps.Stored;
        _appStarts.Keep(stored, _session.StartsFor);
        _session.AppsSeen(_appStarts.Notices
            .Select(n => new AppNoticeView(n.Key, n.Id, stored.First(a => a.Id == n.Id).Name, n.Kind) { Why = n.Why }).ToList());
    }

    /// <summary>The apps wayPoint started that are to be closed after the flight.</summary>
    private List<(string Id, AppRun Run)> AppsToClose()
    {
        if (_plans?.Apps is not { } apps) return [];
        var close = apps.Stored.Where(a => a.On && a.Close).Select(a => a.Id).ToHashSet();
        return _appStarts.Runs.Where(r => close.Contains(r.Key)).Select(r => (r.Key, r.Value)).ToList();
    }

    /// <summary>The closing view for the pages, with the apps' names.</summary>
    private void SeeClosing(FlightSession session)
    {
        var view = _closing.View();
        if (view is not null && (view.Tools.Any(t => t.App) || view.Administrator?.Any(t => t.App) == true))
        {
            // One the pilot forgot since is not told of any more.
            var names = (_plans?.Apps?.Stored ?? []).DistinctBy(a => a.Id).ToDictionary(a => a.Id, a => a.Name);
            var tools = view.Tools.Where(t => !t.App || names.ContainsKey(t.Id)).Select(t => t.App ? t with { Name = names[t.Id] } : t).ToList();
            var administrators = view.Administrator?.Where(t => !t.App || names.ContainsKey(t.Id)).Select(t => t.App ? t with { Name = names[t.Id] } : t).ToList();
            // A countdown names no tools of its own and stays.
            view = tools.Count == 0 && view.Tools.Count > 0 ? null
                : view with { Tools = tools, Administrator = administrators is { Count: > 0 } ? administrators : null };
        }
        var kept = _closing.Kept;
        if (kept?.Left.Any(l => l.App) == true) kept = kept with { Left = [.. kept.Left.Select(l => l.App ? l with { Run = _appStarts.Runs.GetValueOrDefault(l.Id) } : l)] };
        session.ClosingSeen(view, _closing.Over, _closing.Holds, view is { State: "asks" } ? _plans?.Setup.ToClose : null, kept);
    }

    private async Task CloseApp(string id, AppRun run, int round)
    {
        ToolClosed answer;
        try
        {
            _log?.Invoke($"Asking {id} to close.");
            answer = await _plans!.Apps!.Parts.Closer.CloseAsync(run, _stop.Token);
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
        catch (Exception e)
        {
            _log?.Invoke($"Closing {id} failed: {e.GetType().Name}");
            answer = new(CloseResult.LeftOpen, LeftOpen.CantTell);
        }
        if (answer.Result == CloseResult.LeftOpen) _log?.Invoke($"{id} is left open: {answer.Why}.");
        _work.Writer.TryWrite((s, _) =>
        {
            _busyApps.Remove(id);
            _closing.AnsweredApp(round, id, answer);
            SeeClosing(s);
        });
    }
}
