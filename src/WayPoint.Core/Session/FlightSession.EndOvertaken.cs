using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Tracking;

namespace WayPoint.Core.Session;

/// <summary>What the worker looks at for a report on its way out, of the flight before the one held.</summary>
public sealed record OvertakenLook(string FlightId, string Tracker, string Called, FlightRoles Roles, TrackedFlight Flight);

/// <param name="Asks">The question at its end is unanswered; else its report is open.</param>
/// <param name="Report">The question is about its report.</param>
/// <param name="Sends">wayPoint would still send it.</param>
public sealed record EndLeftOpen(bool Asks, bool Report, bool MayBeSent, bool Sends, string Callsign, string Tracker);

/// <summary>The end of a flight that another one began over.</summary>
public sealed partial class FlightSession
{
    private sealed record Overtaken(OvertakenLook Look, PlanFlow Plan, TrackerHandling Handling, DateTimeOffset Since);

    /// <summary>A report that goes through shows it well within this time.</summary>
    private static readonly TimeSpan OvertakenFor = TimeSpan.FromMinutes(2);

    /// <summary>Its Submit was pressed or its line came, and the window is still to prove it.</summary>
    private Overtaken? _overtaken;
    /// <summary>The flight whose report was open when the one held began by itself.</summary>
    private string? _overtakenId;

    /// <summary>Asked before another flight is held over this one.</summary>
    private void Overtake(StoredFlight old, DateTimeOffset now)
    {
        (_overtaken, _overtakenId) = (null, Reminder(old.Id)?.FlightId);
        if (old.State.Report is not { Is: ReportIs.MayBeSent, MayBeOut: true } || _handling is not { } handling || handling.FlightId != old.Id
            || Plan is not { } plan || TrackerOf(old.Id) is not { } roles || TrackedFlight() is not { } flight) return;
        _overtaken = new(new(old.Id, TrackerId!, TrackerName, roles, flight), plan, handling, now);
    }

    /// <summary>No ask and no Submit: whatever the window shows, nothing is pressed for a flight that is over.</summary>
    private static TrackerFacts OvertakenFacts(PlanFlow plan, bool? running, TrackerLook? look, TrackerLogFacts? logAtLook) =>
        new(false, true, running, null, false, false, OnStand: true, null, null, null, null, null, null, plan.Log, false, look, logAtLook) { ReportSent = plan.ReportSending };

    /// <summary>Null while no look is due. Over once the pilot answered for it, or the flight held has a tracker of its own: a line of the log names no flight.</summary>
    public OvertakenLook? OvertakenWants(DateTimeOffset now, TimeSpan at)
    {
        if (_overtaken is not { } old) return null;
        if (TrackerWatch() is not null || !Within(now - old.Since, OvertakenFor)) _overtaken = null;
        return _overtaken is not null && old.Handling.Wants(OvertakenFacts(old.Plan, null, null, null), at) ? old.Look : null;
    }

    public TrackerLogFacts? OvertakenLog(string flightId) => OvertakenBy(flightId)?.Plan.Log;

    private Overtaken? OvertakenBy(string flightId) => _overtaken is { } old && old.Look.FlightId == flightId ? old : null;

    /// <summary>What it changes is not applied: that would be written into the flight held.</summary>
    private void OvertakenArrived(Overtaken old, TrackerRead read, DateTimeOffset now)
    {
        var tracked = old.Plan.Log.Tracked;
        old.Plan.Tracker(read, true, now);
        // The next flight is tracked: what the log and the window say is no longer known to be of this one.
        if (old.Plan.Log.Tracked != tracked) _overtaken = null;
    }

    /// <summary>Gives no press. A report proven after all ends its reminder, where it has one.</summary>
    public void OvertakenSeen(string flightId, bool? running, TrackerLook look, TrackerLogFacts? logAtLook, DateTimeOffset now, TimeSpan at)
    {
        if (OvertakenBy(flightId) is not { } old) return;
        old.Handling.Step(OvertakenFacts(old.Plan, running, look, logAtLook), at);
        if (!old.Handling.ReportProven) return;
        if (!KeepSaid(flightId, ReportIs.Sent, now, SaidBy.TrackerLog)) return;
        if (_unsent.RemoveAll(r => r.FlightId == flightId) > 0) KeepReport();
    }

    /// <summary>Nothing of the flight held is under way: its end only waits for the pilot.</summary>
    public bool EndAsksPilot => !GoesAgain && (EndAsked() is not null || OpenReport() is not null);

    /// <summary>Parked elsewhere with its engines on again, before its movement takes the question away.</summary>
    private bool GoesAgain => _flight is { } flight && StaysOpen(flight) && _sample is { } sample && (FlightPresence.EngineRuns(sample) || FlightPresence.Moves(sample));

    /// <summary>What an exit of the pilot's leaves for them at the end of a flight; null for nothing.</summary>
    public EndLeftOpen? LeftOpen(DateTimeOffset now)
    {
        if (EndAsksPilot && _flight is { } flight)
        {
            var (asks, view) = (EndAsked() is not null, ReportViewOf(now));
            return new(asks, !asks || AsksReport(flight), view?.MayBeSent == true, view?.CanSend == true, Plan?.Picked?.Callsign ?? OpenReport()?.Callsign ?? "", TrackerName);
        }
        return Reminder(_overtakenId) is { } left ? new(false, true, SavedReport(left.FlightId) is { Is: ReportIs.MayBeSent, MayBeOut: true }, false, left.Callsign, UnsentTracker(left)?.Called ?? "your tracker") : null;
    }

    private FlightReport? SavedReport(string id)
    {
        try { return _recorder.Store.Load(id)?.State.Report; }
        catch (StoreException) { return null; }
    }
}
