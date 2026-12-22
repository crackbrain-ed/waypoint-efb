using Microsoft.AspNetCore.Http;
using WayPoint.Core.Pegasus;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Starting;
using WayPoint.Core.Tracking;
using static WayPoint.App.CommandAnswers;
using static WayPoint.App.WebServer;

namespace WayPoint.App;

/// <summary>What pressing Pegasus's buttons needs. Without it nothing is ever pressed.</summary>
/// <param name="Clock">Real time, never the replay's: the countdown is the pilot's.</param>
public sealed record HandlingParts(IPegasusWindow Window, Func<string, string?> Executable, PegasusNames Names, TimeProvider Clock);

public sealed partial class SessionWorker
{
    private Task _handlingLoop = Task.CompletedTask;
    /// <summary>One turn at a time, so an older look is never judged after a newer one.</summary>
    private readonly SemaphoreSlim _handlingTurn = new(1, 1);
    /// <summary>The log gives its lines once: read and applied in one piece, by the poll and by the handling.</summary>
    private readonly SemaphoreSlim _trackerLog = new(1, 1);
    /// <summary>The press decided on and not answered yet. Used on the session's channel only.</summary>
    private (string FlightId, PegasusStep Step, PegasusFlight? Expected, CancellationTokenSource Cancel)? _pressing;
    private readonly long _handlingFrom;
    /// <summary>How often the pilot has taken Pegasus's tick away.</summary>
    private volatile int _pegasusTaken;
    /// <summary>What was last logged of why nothing is pressed, and for which flight.</summary>
    private (string? FlightId, string Why)? _pegasusWhy;
    /// <summary>The shape of the look last logged, and for which flight.</summary>
    private (string? FlightId, string Shape)? _pegasusShape;

    /// <summary>Whether somebody could see a countdown and stop it: a connected page that is not locked.</summary>
    public Func<bool> ScreenSeen { get; set; } = () => false;

    private async Task PollToHandle()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            do await PollPegasusAsync(); while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>One turn: what must be read is read off the channel, decided on it, and the press made off it.</summary>
    public async Task PollPegasusAsync()
    {
        if (_plans is not { Handling: { } parts } plans) return;
        try
        {
            await _handlingTurn.WaitAsync(_stop.Token);
            try { await HandlingTurn(plans, parts); }
            finally { _handlingTurn.Release(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log?.Invoke($"Handling Pegasus failed: {e.GetType().Name}"); }
    }

    private async Task ReadTrackerAsync(FlightTracking tracking, string watch)
    {
        await _trackerLog.WaitAsync(_stop.Token);
        try
        {
            var seen = await tracking.ReadAsync(watch, _stop.Token);
            await Command((s, now) => { s.PegasusArrived(watch, seen, now); return true; });
        }
        finally { _trackerLog.Release(); }
    }

    private async Task HandlingTurn(WorkerPlans plans, HandlingParts parts)
    {
        TimeSpan Elapsed() => parts.Clock.GetElapsedTime(_handlingFrom);
        var taken = _pegasusTaken;
        var (watch, leaving, flight) = await Command((s, now) =>
            (s.PegasusWants(now, Elapsed()) ? s.PegasusWatch() : null, _busy.Contains(Tools.Pegasus), s.PegasusFlight()));
        // No setting, no flight, nothing left to do: no process, log or window call.
        if (watch is null) return;

        if (plans.Tracking is { } tracking) await ReadTrackerAsync(tracking, watch);
        var logAtLook = await Command((s, _) => s.PegasusLogNow());
        var running = leaving ? false
            : (await Task.Run(() => plans.Watch.Running([Tools.Pegasus]), _stop.Token)).GetValueOrDefault(Tools.Pegasus);
        var executable = parts.Executable(Tools.Pegasus);
        var look = running == false ? new(WindowReach.NotRunning) : await Look(parts, executable, flight);

        var press = await Command((s, now) =>
        {
            // Asked to close meanwhile: a program on its way out reads as not running.
            var gone = leaving || _busy.Contains(Tools.Pegasus);
            // The picked plan changed meanwhile: the look was matched against another flight and counts for nothing.
            var changed = !Equals(s.PegasusFlight(), flight);
            var given = changed ? null : s.PegasusTurn(now, Elapsed(), ScreenSeen(), gone ? false : running,
                gone ? new(WindowReach.NotRunning) : look, logAtLook);
            LogWhy(s);
            if (given is not { } next) return null;
            var cancel = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            _pressing = (next.FlightId, next.Step, flight, cancel);
            return ((string FlightId, PegasusStep Step, PegasusLook Seen, CancellationToken Token)?)(next.FlightId, next.Step, next.Seen, cancel.Token);
        });
        if (press is not { } made) return;

        var name = made.Step.ToString().ToLowerInvariant();
        _log?.Invoke($"Pressing {name} in Pegasus.");
        // Every press has a countdown, so every press needs a screen that could have stopped it. A switch or a tick that went off
        // counts from its save on: the channel takes the press back only when it comes to it.
        bool May() => !_stop.IsCancellationRequested && !made.Token.IsCancellationRequested && ScreenSeen()
            && plans.Setup.Settings is { HandlePegasus: true } saved && (made.Step != PegasusStep.Submit || saved.SubmitReport) && _pegasusTaken == taken;
        var control = PegasusHandling.ControlOf(made.Step, made.Seen);
        PressAnswer answer;
        try
        {
            answer = await parts.Window.PressAsync(control, made.Seen, executable, flight, May, made.Token).WaitAsync(_stop.Token);
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
        catch (Exception e)
        {
            _log?.Invoke($"Pressing in Pegasus failed: {e.GetType().Name}");
            answer = new(PressResult.CantTell);
        }
        _log?.Invoke(answer.Result.ToString());
        await Command((s, _) =>
        {
            s.PegasusAnswered(made.FlightId, made.Step, answer, Elapsed());
            LogWhy(s);
            _pressing = null;
            return true;
        });
    }

    /// <summary>One line when the reason changes; the words are fixed and hold nothing of the window.</summary>
    private void LogWhy(FlightSession session)
    {
        if (session.PegasusWhy() is not { } why) return;
        if (_pegasusWhy != (session.FlightId, why))
        {
            _pegasusWhy = (session.FlightId, why);
            _log?.Invoke($"Pegasus: {why}");
        }
        // The page that held it, in states and counts only; a shape already written is not written again.
        if (session.PegasusLastLook() is not { Shape: { } shape } look || _pegasusShape == (session.FlightId, shape)) return;
        _pegasusShape = (session.FlightId, shape);
        _log?.Invoke($"{PegasusShapes.LookLine}{PegasusShapes.Describe(look)}");
    }

    private async Task<PegasusLook> Look(HandlingParts parts, string? executable, PegasusFlight? flight)
    {
        try { return await parts.Window.LookAsync(executable, flight, _stop.Token).WaitAsync(_stop.Token); }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { throw; }
        catch (Exception e)
        {
            _log?.Invoke($"Reading Pegasus's window failed: {e.GetType().Name}");
            return new(WindowReach.CantRead);
        }
    }

    /// <summary>Before a command answers and after each work item: a press that is no longer wanted is taken back before it is made.</summary>
    private void EndPresses()
    {
        if (_pressing is not { } press || press.Cancel.IsCancellationRequested) return;
        // The booking the press was matched against must still be the picked plan's.
        if (!_session.StillHandling(press.FlightId, press.Step, _source.Clock.GetUtcNow()) || _busy.Contains(Tools.Pegasus)
            || !Equals(_session.PegasusFlight(), press.Expected))
            press.Cancel.Cancel();
    }

    /// <summary>
    /// Brings Pegasus's window forward, or starts it. Only for the flight held; a flight that is not held changes nothing.
    /// </summary>
    public async Task<(CommandResult Result, Snapshot Snapshot)> OpenPegasusAsync(string id)
    {
        var held = await Command((s, _) => s.HoldsFlight(id));
        if (!held) return await Command((_, _) => CommandResult.NoFlight);
        if (_plans?.Front is not { } front) return await Command((_, _) => CommandResult.ToolNotFound);
        FrontResult result;
        try { result = await front.BringAsync(Tools.Pegasus, _stop.Token); }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { throw; }
        catch (Exception e)
        {
            _log?.Invoke($"Opening Pegasus failed: {e.GetType().Name}");
            result = FrontResult.Failed;
        }
        if (result == FrontResult.Hidden) _log?.Invoke("Opening Pegasus: it runs with its window hidden, nothing started.");
        // A cancel committed during the action answers as no flight, not as a success.
        return await Command((s, _) => !s.HoldsFlight(id) ? CommandResult.NoFlight : result switch
        {
            FrontResult.NotFound => CommandResult.ToolNotFound,
            FrontResult.Failed => CommandResult.ToolNotStarted,
            // Running with its window in the tray: nothing was started or shown, and the pilot opens it there.
            FrontResult.Hidden => CommandResult.ToolHidden,
            _ => CommandResult.Ok,
        });
    }

    /// <summary>"Send it": wayPoint goes on with the report where its own rules let it press.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> SendReportAsync(string id) => Command((s, now) => s.SendReport(id, now));

    /// <summary>"It's sent", on Fly.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> ReportSentAsync(string id) => Command((s, _) => s.ReportSent(id));

    /// <summary>"Leave it to me", for the countdown the page showed.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> LeavePegasusAsync(string id, int round) =>
        Command((s, _) => s.LeavePegasus(id, round));
}

/// <summary>Behind the paths the tracker's plugin declares.</summary>
internal static class TrackerRoutes
{
    private const string Id = "pegasus";

    public static IEnumerable<CoreRoute> Of(WebServer.WebParts parts)
    {
        var worker = parts.Worker;
        yield return new(Id, "leave", RouteMethod.Post, async (string id, HttpRequest request) =>
            (await Body<KeepBody>(request))?.Round is { } round
                ? Answer(await worker.LeavePegasusAsync(id, round)) : Refusal(CommandResult.PegasusOver));
        yield return new(Id, "open", RouteMethod.Post, async (string id) => Answer(await worker.OpenPegasusAsync(id)), OpensWindow: true);
        yield return new(Id, "sendReport", RouteMethod.Post, async (string id) => Answer(await worker.SendReportAsync(id)));
        yield return new(Id, "reportSent", RouteMethod.Post, async (string id) => Answer(await worker.ReportSentAsync(id)));
        if (parts.Setup is not { } setup) yield break;
        yield return new(Id, "handle", RouteMethod.Post, SetupAnswers.Switch(parts, setup, setup.PegasusAsync));
        yield return new(Id, "submit", RouteMethod.Post, SetupAnswers.Switch(parts, setup, setup.PegasusSubmitAsync));
    }
}
