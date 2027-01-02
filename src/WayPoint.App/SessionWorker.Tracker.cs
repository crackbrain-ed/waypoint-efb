using Microsoft.AspNetCore.Http;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Starting;
using WayPoint.Core.Tracking;
using static WayPoint.App.CommandAnswers;
using static WayPoint.App.WebServer;

namespace WayPoint.App;

/// <summary>What looking and pressing in the tracker's window needs. Without it nothing is ever pressed.</summary>
/// <param name="Clock">Real time, never the replay's: the countdown is the pilot's.</param>
public sealed record HandlingParts(ITrackerWindow Window, TimeProvider Clock);

public sealed partial class SessionWorker
{
    private Task _handlingLoop = Task.CompletedTask;
    /// <summary>One turn at a time, so an older look is never judged after a newer one.</summary>
    private readonly SemaphoreSlim _handlingTurn = new(1, 1);
    /// <summary>The log gives its lines once: read and applied in one piece, by the poll and by the handling.</summary>
    private readonly SemaphoreSlim _trackerLog = new(1, 1);
    /// <summary>The press decided on and not answered yet. Used on the session's channel only.</summary>
    private Pressing? _pressing;

    /// <summary>One press from its decision on. Taking it back and its going out exclude each other.</summary>
    /// <param name="expected">The flight the window was matched with.</param>
    /// <param name="tracker">The program it is made in.</param>
    private sealed class Pressing(string flightId, TrackerStep step, TrackedFlight? expected, string? tracker, CancellationTokenSource cancel)
    {
        public string FlightId => flightId;
        public TrackerStep Step => step;
        public TrackedFlight? Expected => expected;
        public string? Tracker => tracker;
        /// <summary>Cancelled when it was taken back.</summary>
        public CancellationTokenSource Cancel => cancel;
        private const int Out = 1, Back = 2;
        private int _at;
        /// <summary>Asked last, right before the press: from true on it can't be taken back.</summary>
        public bool GoesOut() => Interlocked.CompareExchange(ref _at, Out, 0) == 0;
        /// <summary>From here on it is not made, unless it went out already.</summary>
        public void TakeBack() => Interlocked.CompareExchange(ref _at, Back, 0);
    }

    private readonly long _handlingFrom;
    /// <summary>How often the pilot has taken the tracker's tick away.</summary>
    private volatile int _trackerTaken;
    /// <summary>What was last logged of why nothing is pressed, and for which flight.</summary>
    private (string? FlightId, string Why)? _trackerWhy;
    /// <summary>The shape of the look last logged, and for which flight.</summary>
    private (string? FlightId, string Shape)? _trackerShape;

    /// <summary>Whether somebody could see a countdown and stop it: a connected page that is not locked.</summary>
    public Func<bool> ScreenSeen { get; set; } = () => false;

    public Func<bool> Locked { set => _session.Locked = value; }

    private async Task PollToHandle()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            do await PollTrackerAsync(); while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>One turn: what must be read is read off the channel, decided on it, and the press made off it.</summary>
    public async Task PollTrackerAsync()
    {
        if (_plans is not { Handling: { } parts } plans) return;
        try
        {
            await _handlingTurn.WaitAsync(_stop.Token);
            try { await HandlingTurn(plans, parts); }
            finally { _handlingTurn.Release(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log?.Invoke($"Handling the tracker failed: {e.GetType().Name}"); }
    }

    /// <summary>The tracker the answers to the flight's asks name.</summary>
    public string? TrackedBy => _session.TrackedBy;

    internal (string Planner, string Network) RoleNames => _session.RoleNames;

    private async Task ReadTrackerAsync(FlightTracking tracking, string watch)
    {
        await _trackerLog.WaitAsync(_stop.Token);
        try
        {
            var (awaited, offBlocks, held) = await Command((s, _) => s.HoldsFlight(watch) ? (s.ReportAwaited, s.OffBlocksAt, s.AsksHeld) : (s.OvertakenLog(watch) is not null, null, false));
            var seen = await tracking.ReadAsync(watch, _stop.Token, awaited, offBlocks);
            if (held && seen.Readable) seen = seen with { NothingHeld = await tracking.NothingHeldAsync(_stop.Token) };
            await Command((s, now) => { s.TrackerArrived(watch, seen, now); return true; });
        }
        finally { _trackerLog.Release(); }
    }

    private async Task HandlingTurn(WorkerPlans plans, HandlingParts parts)
    {
        TimeSpan Elapsed() => parts.Clock.GetElapsedTime(_handlingFrom);
        var taken = _trackerTaken;
        var (watch, id, called, roles, flight, overtaken) = await Command((s, now) =>
        {
            var watch = Acts && s.TrackerWants(now, Elapsed()) ? s.TrackerWatch() : null;
            return (watch, s.TrackerId, s.TrackerName, watch is null ? null : s.TrackerOf(watch), s.TrackedFlight(),
                Acts && watch is null ? s.OvertakenWants(now, Elapsed()) : null);
        });
        if (overtaken is not null) await FollowOvertaken(plans, parts, overtaken, Elapsed);
        // No setting, no flight, nothing left to do: no process, log or window call.
        if (watch is null || id is null) return;
        var leaving = await Command((_, _) => _busy.Contains(id));

        // The log of another tracker says nothing of this flight.
        if (plans.Tracking.FirstOrDefault(t => t.Program == id) is { } tracking) await ReadTrackerAsync(tracking, watch);
        var logAtLook = await Command((s, _) => s.TrackerLogNow());
        var running = leaving ? false
            : (await Task.Run(() => plans.Watch.Running([id]), _stop.Token)).GetValueOrDefault(id);
        var look = running == false ? new(WindowReach.NotRunning) : await Look(parts, called, roles, flight);

        TrackerStep? shows = null;
        var press = await Command((s, now) =>
        {
            // Asked to close meanwhile: a program on its way out reads as not running.
            var gone = leaving || _busy.Contains(id);
            // The picked plan changed meanwhile: the look was matched against another flight and counts for nothing.
            var changed = !Equals(s.TrackedFlight(), flight);
            var given = changed || !Acts ? null : s.TrackerTurn(now, Elapsed(), ScreenSeen(), gone ? false : running,
                gone ? new(WindowReach.NotRunning) : look, logAtLook);
            LogWhy(s);
            if (given is not { } next)
            {
                shows = changed || !Acts ? null : s.TrackerShows();
                return null;
            }
            var cancel = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            _pressing = new(next.FlightId, next.Step, flight, id, cancel);
            return ((Pressing Way, TrackerLook Seen, CancellationToken Token)?)(_pressing, next.Seen, cancel.Token);
        });
        if (shows is { } needs)
            await Show(parts, called, roles, needs, () => !_stop.IsCancellationRequested && ScreenSeen()
                && SwitchedOn(plans, id, PluginActions.Of(needs).Action) && _trackerTaken == taken);
        if (press is not var (made, seen, token)) return;

        var name = made.Step.ToString().ToLowerInvariant();
        _log?.Invoke($"Pressing {name} in {called}.");
        // Every press has a countdown, so every press needs a screen that could have stopped it. A switch or a tick that went off
        // counts from its save on: the channel takes the press back only when it comes to it.
        bool May() => !_stop.IsCancellationRequested && !token.IsCancellationRequested && ScreenSeen()
            && SwitchedOn(plans, id, PluginActions.Of(made.Step).Action) && _trackerTaken == taken && made.GoesOut();
        PressAnswer answer;
        try
        {
            answer = await parts.Window.PressAsync(made.Step, seen, roles, flight, May, token).WaitAsync(_stop.Token);
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
        catch (Exception e)
        {
            _log?.Invoke($"Pressing in {called} failed: {e.GetType().Name}");
            answer = new(PressResult.CantTell);
        }
        // Whatever of it still runs presses nothing from here on.
        finally { made.TakeBack(); }
        _log?.Invoke(answer.Result.ToString());
        await Command((s, _) =>
        {
            s.TrackerAnswered(made.FlightId, made.Step, answer, Elapsed());
            LogWhy(s);
            _pressing = null;
            return true;
        });
    }

    /// <summary>The report of the flight before is on its way out, and another flight began: it is only looked at.</summary>
    private async Task FollowOvertaken(WorkerPlans plans, HandlingParts parts, OvertakenLook old, Func<TimeSpan> elapsed)
    {
        if (plans.Tracking.FirstOrDefault(t => t.Program == old.Tracker) is { } tracking) await ReadTrackerAsync(tracking, old.FlightId);
        var (log, leaving) = await Command((s, _) => (s.OvertakenLog(old.FlightId), _busy.Contains(old.Tracker)));
        var running = leaving ? false : (await Task.Run(() => plans.Watch.Running([old.Tracker]), _stop.Token)).GetValueOrDefault(old.Tracker);
        var look = running == false ? new(WindowReach.NotRunning) : await Look(parts, old.Called, old.Roles, old.Flight);
        await Command((s, now) => { s.OvertakenSeen(old.FlightId, running, look, log, now, elapsed()); return true; });
    }

    /// <summary>The pilot's switches as they are saved now. The report has one of its own beside the first.</summary>
    private static bool SwitchedOn(WorkerPlans plans, string? tracker, string action) =>
        plans.Setup.Of(tracker) is var saved && saved.On(SettingUse.Handle) && (action != Capability.TrackerSubmit || saved.On(SettingUse.Submit));

    /// <summary>One line when the reason changes; the words are fixed and hold nothing of the window.</summary>
    private void LogWhy(FlightSession session)
    {
        if (session.TrackerWhy() is not { } why) return;
        if (_trackerWhy != (session.FlightId, why))
        {
            _trackerWhy = (session.FlightId, why);
            _log?.Invoke($"{session.TrackerName}: {why}");
        }
        // The page that held it, in states and counts only; a shape already written is not written again.
        if (session.TrackerLastLook() is not { Shape: { } shape } look || _trackerShape == (session.FlightId, shape)) return;
        _trackerShape = (session.FlightId, shape);
        // The plugin's words are written only when they are of the core's list.
        if (LookWords.Are(look.Words)) _log?.Invoke($"{LookWords.Line(session.TrackerName)}{look.Words}");
    }

    /// <summary>What it came to is not taken over: the next look says whether the window can be read.</summary>
    private async Task Show(HandlingParts parts, string called, FlightRoles? roles, TrackerStep step, Func<bool> may)
    {
        var done = "not done";
        try { if (await parts.Window.ShowAsync(step, roles, may, _stop.Token).WaitAsync(_stop.Token)) done = "done"; }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { throw; }
        catch (Exception e) { done = e.GetType().Name; }
        _log?.Invoke($"Bringing {called}'s window back for {step.ToString().ToLowerInvariant()}: {done}.");
    }

    private async Task<TrackerLook> Look(HandlingParts parts, string called, FlightRoles? roles, TrackedFlight? flight)
    {
        try { return await parts.Window.LookAsync(roles, flight, _stop.Token).WaitAsync(_stop.Token); }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { throw; }
        catch (Exception e)
        {
            _log?.Invoke($"Reading {called}'s window failed: {e.GetType().Name}");
            return new(WindowReach.CantRead);
        }
    }

    /// <summary>Before a command answers and after each work item: a press that is no longer wanted is taken back before it is made.</summary>
    private void EndPresses()
    {
        if (_pressing is not { } press || press.Cancel.IsCancellationRequested) return;
        // The booking the press was matched against must still be the picked plan's.
        if (!_session.StillHandling(press.FlightId, press.Step, _source.Clock.GetUtcNow()) || (press.Tracker is { } its && _busy.Contains(its))
            || !Equals(_session.TrackedFlight(), press.Expected))
        {
            press.TakeBack();
            press.Cancel.Cancel();
        }
    }

    /// <summary>"Send it" at the question of the end: kept first, then the window comes. The pilot sends the report there.</summary>
    public async Task<(CommandResult Result, Snapshot Snapshot)> SendItAsync(string id)
    {
        var answer = await HandCommand((s, now) => s.AnswerEnd(id, Core.Session.EndSaid.SendIt, now));
        return answer.Item1 == CommandResult.Ok ? await OpenTrackerAsync(id) : answer;
    }

    public Task<(CommandResult Result, Snapshot Snapshot)> NoReportAsync(string id) => Command((s, now) => s.AnswerEnd(id, Core.Session.EndSaid.NoReport, now));

    /// <summary>"This is not right" on how it ended. Null takes back what was said.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> CorrectEndAsync(string id, EndTyped? typed) => Command((s, now) => s.CorrectEnd(id, typed, now));

    public Task<(CommandResult Result, Snapshot Snapshot)> EndLaterAsync(string id) => Command((s, _) => s.EndLater(id));

    /// <summary>
    /// Brings the tracker's window forward, or starts it. Only for the flight held and the one of the reminder, each with its own tracker;
    /// any other flight changes nothing. Nothing is pressed in it.
    /// </summary>
    public async Task<(CommandResult Result, Snapshot Snapshot)> OpenTrackerAsync(string id)
    {
        if (!(await Command((s, _) => s.TrackerToOpen(id))).Known) return await Command((_, _) => CommandResult.NoFlight);
        // Asked once more, last before anything is brought: "It's sent" or a Start may have come in between. Counted with the yes: the
        // hand is not given until it is over.
        var (refused, starts, tracker, called, held) = await Command((s, _) =>
        {
            var (known, tracker, called) = s.TrackerToOpen(id);
            CommandResult? no = NoAct is { } not ? not : !known ? CommandResult.NoFlight : _plans?.Front is null || tracker is null ? CommandResult.ToolNotFound : null;
            var starts = no is null && !s.MayStartTracker(id);
            if (no is null && !starts) Interlocked.Increment(ref _acts);
            return (no, starts, tracker, called, s.HoldsFlight(id));
        });
        if (refused is { } why) return await Command((_, _) => why);
        // It is on its way already: a second one is never started.
        if (starts) return await Command((_, _) => CommandResult.Ok);
        FrontResult result;
        try { result = await _plans!.Front!.BringAsync(tracker!, _stop.Token); }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { throw; }
        catch (Exception e)
        {
            _log?.Invoke($"Opening {called} failed: {e.GetType().Name}");
            result = FrontResult.Failed;
        }
        finally { Interlocked.Decrement(ref _acts); }
        if (result == FrontResult.Hidden) _log?.Invoke($"Opening {called}: it runs with its window hidden, nothing started.");
        // A cancel committed during the action answers as no flight, not as a success. A reminder answered meanwhile is no fault.
        return await Command((s, _) =>
        {
            if (result is FrontResult.NotFound or FrontResult.Failed) s.TrackerNotStarted(id);
            return held && !s.HoldsFlight(id) ? CommandResult.NoFlight : result switch
            {
                FrontResult.NotFound => CommandResult.ToolNotFound,
                FrontResult.Failed => CommandResult.ToolNotStarted,
                // Running with its window in the tray: nothing was started or shown, and the pilot opens it there.
                FrontResult.Hidden => CommandResult.ToolHidden,
                _ => CommandResult.Ok,
            };
        });
    }

    /// <summary>"Send it": wayPoint goes on with the report where its own rules let it press.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> SendReportAsync(string id) => HandCommand((s, now) => s.SendReport(id, now));

    /// <summary>"It's sent", on Fly or where the finished flight asks.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> ReportSentAsync(string id) => Command((s, now) => s.ReportSent(id, now));

    /// <summary>"Leave it to me", for the countdown the page showed.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> LeaveTrackerAsync(string id, int round) =>
        Command((s, _) => s.LeaveTracker(id, round));
}

/// <summary>Behind the paths the tracker's plugin declares.</summary>
internal static class TrackerRoutes
{
    public static IEnumerable<CoreRoute> Of(WebServer.WebParts parts)
    {
        var trackers = (parts.Plugins?.Filling<IFlightTracker>() ?? []).Select(t => t.Plugin).ToList();
        foreach (var tracker in trackers)
            foreach (var route in Of(parts, tracker.Manifest!, tracker.Id, tracker.Called)) yield return route;
        // The reminder is wayPoint's own and outlives its tracker: the pilot's word that it was sent is taken without it too.
        foreach (var id in trackers.Select(t => t.Id).DefaultIfEmpty(""))
            yield return new(id, "reportSent", RouteMethod.Post, async (string id) => CommandAnswers.Told(await parts.Worker.ReportSentAsync(id), null),
                Always: new("reportSent", RouteMethod.Post, "/api/flights/{id}/report/sent"));
    }

    private static IEnumerable<CoreRoute> Of(WebServer.WebParts parts, PluginManifest declared, string plugin, string called)
    {
        var worker = parts.Worker;
        IResult Answer((CommandResult Result, Snapshot Snapshot) done) => Told(done, called);
        yield return new(plugin, "leave", RouteMethod.Post, async (string id, HttpRequest request) =>
            (await Body<KeepBody>(request))?.Round is { } round
                ? Answer(await worker.LeaveTrackerAsync(id, round)) : Refusal(CommandResult.TrackerOver, called));
        yield return new(plugin, "open", RouteMethod.Post, async (string id) =>
        {
            // The reminder's tracker may be another one than this: the answer names the one that was to come.
            var its = await worker.Command((s, _) => s.TrackerToOpen(id));
            return Told(await worker.OpenTrackerAsync(id), its.Tracker is null ? called : its.Called);
        }, OpensWindow: true) { AnotherDoes = id => worker.Command((s, _) => s.ReminderOpens(id)) };
        yield return new(plugin, "sendReport", RouteMethod.Post, async (string id) => Answer(await worker.SendReportAsync(id)));
        if (parts.Setup is not { } setup) yield break;
        yield return new(plugin, "handle", RouteMethod.Post, SetupAnswers.Switch(parts, setup, (on, shown) => setup.SwitchAsync(declared, SettingUse.Handle, on, shown))) { Field = "on" };
        yield return new(plugin, "submit", RouteMethod.Post, SetupAnswers.Switch(parts, setup, (on, shown) => setup.SwitchAsync(declared, SettingUse.Submit, on, shown))) { Field = "on" };
    }
}
