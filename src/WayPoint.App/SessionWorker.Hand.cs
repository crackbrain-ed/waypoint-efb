using WayPoint.Core.Session;

namespace WayPoint.App;

/// <param name="Clock">Real time, never the replay's.</param>
public sealed record HandParts(IHandMark Mark, TimeProvider Clock);

/// <summary>Of several wayPoints on one PC the one with the hand acts. The others record and show.</summary>
public sealed partial class SessionWorker
{
    /// <summary>So long nobody has the hand before another takes it: a wayPoint that starts again gets it back.</summary>
    public static readonly TimeSpan HandGone = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan HandSaid = TimeSpan.FromSeconds(60);

    /// <summary>Written on the session's channel only, and with each act decided there. Without a mark this one always has it.</summary>
    private volatile bool _hasHand = true;
    /// <summary>It came from another wayPoint, whose flight may still go on: until a Dispatch here.</summary>
    private bool _tookOver;
    /// <summary>The pilot pressed for it here, or for the other one there.</summary>
    private bool _byPress;
    private long? _handFree, _handTaken;
    /// <summary>Starts decided on and not over. Counted up on the channel.</summary>
    private int _acts;
    private Task _handLoop = Task.CompletedTask;

    private void FirstHand()
    {
        if (_plans?.Hand is not { } parts) return;
        parts.Mark.Asked = GiveHandAsync;
        _hasHand = parts.Mark.Take();
        if (!_hasHand) _log?.Invoke("Another wayPoint has the hand.");
        SeeHand();
    }

    private async Task PollForHand()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            do await PollHandAsync(); while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>One look at who has the hand.</summary>
    public Task PollHandAsync() => _plans?.Hand is not { } parts ? Task.CompletedTask : Command((s, now) =>
    {
        if (_hasHand) return true;
        // Only the wayPoint that dispatched a flight can send its report: one that ended and is back asks for the hand at once.
        var own = s.OwnFlight && !_byPress;
        if (own) parts.Mark.AskBack();
        if (!parts.Mark.Free) _handFree = null;
        else
        {
            _handFree ??= parts.Clock.GetTimestamp();
            if ((own || parts.Clock.GetElapsedTime(_handFree.Value) >= HandGone) && parts.Mark.Take()) HandTaken(s, now, parts, byPress: false);
        }
        return true;
    });

    /// <summary>"Take over here".</summary>
    public async Task<(CommandResult Result, Snapshot Snapshot)> TakeHandAsync()
    {
        if (_plans?.Hand is not { } parts || await Command((_, _) => _hasHand)) return await Command((_, _) => CommandResult.Ok);
        var said = await parts.Mark.AskAsync(_stop.Token);
        return await Command((s, now) =>
        {
            if (said == HandAnswer.Taken && !_hasHand) HandTaken(s, now, parts, byPress: true);
            return said switch { HandAnswer.Taken => CommandResult.Ok, HandAnswer.Busy => CommandResult.HandBusy, _ => CommandResult.HandSilent };
        });
    }

    private void HandTaken(FlightSession s, DateTimeOffset now, HandParts parts, bool byPress)
    {
        s.HandCame(now);
        (_hasHand, _tookOver, _byPress, _handFree, _handTaken) = (true, true, byPress, null, parts.Clock.GetTimestamp());
        _log?.Invoke("This wayPoint has the hand now.");
    }

    /// <param name="back">Asked for by the wayPoint that dispatched the flight, not by the pilot.</param>
    private Task<bool> GiveHandAsync(bool back) => Command((s, now) =>
    {
        if (!_hasHand || (back && (_byPress || s.OwnFlight))) return false;
        // Before the look at what is at work: a window that begins after it asks MayAct, and finds the hand gone.
        _hasHand = false;
        // Nothing between the two tells of an emergency, so it stays where it is on.
        if (s.EmergencyOn || AtPress(s, now)) return !(_hasHand = true);
        (_tookOver, _byPress, _handFree) = (false, !back, null);
        // A countdown for the apps and a Dispatch that waits would go on where nobody sees them.
        _closing.Needs(false, default);
        SeeClosing(s);
        s.LeaveLook();
        _plans!.Client?.Link.Listen(false);
        _plans.Hand!.Mark.Give();
        _log?.Invoke("The hand goes to the other wayPoint.");
        return true;
    });

    /// <summary>Something goes out, is worked on in a window, or counts down to it. A window that waits for the pilot is none.</summary>
    private bool AtPress(FlightSession s, DateTimeOffset now) => Volatile.Read(ref _acts) > 0 || _pressing is not null || _sending is not null || _busy.Count + _busyApps.Count > 0
        || Jumpseating || _plans is { } plans && (plans.HandOver?.Works == true || plans.Booking?.Works == true || plans.Filing?.Works == true || plans.Lists?.Switching == true)
        || (_plans?.Handling is { } tracker && s.TrackerAwaited(tracker.Clock.GetElapsedTime(_handlingFrom)))
        || s.Snapshot(now) is var told && (told.Tracker is not null || told.Flight?.Asks.Any(a => a.Countdown is not null) == true);

    /// <summary>After each work item: what would be cut of a flight's end that the flight itself no longer shows.</summary>
    private void SeeEnd() => _session.EndAtWork(_closing.Works || _busy.Count + _busyApps.Count > 0 || _pressing is not null || _sending is not null
        || _plans?.Filing?.Works == true || (_plans?.Handling is { } tracker && _session.TrackerAwaited(tracker.Clock.GetElapsedTime(_handlingFrom))));

    /// <summary>Whether its report is sent nobody here can tell, so no app is closed after it.</summary>
    private bool NotDispatchedHere(FlightSession s) => _tookOver && !s.DispatchedHere;

    /// <summary>After each work item: what the page is told of it.</summary>
    private void SeeHand() => _session.HandSeen(!_hasHand ? FlightSession.OtherHand
        : _tookOver && !_session.DispatchedHere && _session.FlightUnderWay ? "takenInFlight"
        : _handTaken is { } at && _plans!.Hand!.Clock.GetElapsedTime(at) < HandSaid ? "taken" : null);

    /// <summary>Asked before every act, the pilot's and its own.</summary>
    private bool Acts => _hasHand && !_session.EmergencyOn;
    private CommandResult? NoAct => !_hasHand ? CommandResult.OtherHasHand : _session.EmergencyOn ? CommandResult.HeldByEmergency : null;

    /// <summary>A press that starts, books, files, sends or connects.</summary>
    private Task<(CommandResult, Snapshot)> HandCommand(Func<FlightSession, DateTimeOffset, CommandResult> run) =>
        Command((s, now) => NoAct ?? run(s, now));

    /// <summary>One start that <see cref="_acts"/> counts.</summary>
    private Task Acting(Func<Task> start) => Task.Run(async () =>
    {
        try { await start(); }
        finally { Interlocked.Decrement(ref _acts); }
    });
}
