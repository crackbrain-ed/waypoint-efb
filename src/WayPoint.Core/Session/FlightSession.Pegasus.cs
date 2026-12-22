using WayPoint.Core.Pegasus;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Session;

/// <summary>The session's side of "wayPoint handles Pegasus".</summary>
public sealed partial class FlightSession
{
    /// <summary>
    /// The sequence of one flight, kept with every outcome until another flight needs one, so nothing that was stopped
    /// starts again after an interruption, a Resume or the setting going off and on. In memory only.
    /// </summary>
    private PegasusHandling? _handling;

    public PegasusNames PegasusNames { get; set; } = PegasusNames.Shipped;

    /// <summary>"wayPoint handles it" is on, and the pilot did not take Pegasus's tick away in this flight.</summary>
    private bool HandlesPegasus => Settings.HandlePegasus && !TakenOff(Tools.Pegasus);

    /// <summary>The held flight's sequence, or null while it is not to be used.</summary>
    private PegasusHandling? Handled()
    {
        if (!HandlesPegasus || PegasusWatch() is not { } id) return null;
        if (_handling?.FlightId != id)
            _handling = new(id, PegasusNames, step => _flight?.Id == id && Plan?.PegasusPressed(step) == true, afterRestart: ReportOnly);
        return _handling;
    }

    private PegasusWords? PegasusSaid(string flightId) => !HandlesPegasus ? null
        : _handling?.FlightId == flightId ? _handling.Words : new(true, false);

    private PegasusFacts Facts(PlanFlow plan, DateTimeOffset now, bool screenSeen, bool? running, PegasusLook? look, PegasusLogFacts? logAtLook)
    {
        var state = StateAt(now);
        // A silent sim says nothing about now; a paused one holds its values, and is told as paused.
        var sample = state is SimState.Running or SimState.Paused ? _sample : null;
        var flight = _flight!;
        var loaded = sample is not null && _presence.IsUsable(sample) && !_presence.MainMenu;
        bool? At(Plugins.Contracts.PlanAirport? airport) => loaded && airport is { Lat: { } lat, Lon: { } lon }
            && sample is { Latitude: { } y, Longitude: { } x }
                ? Geo.DistanceNm(y, x, lat, lon) <= PlanFlow.AtOriginNm : null;
        bool? engines = sample is null ? null
            : sample.EnginesRunning.Any(e => e == true) ? false
            : sample.EnginesRunning is [false, false, ..] ? true : null;
        return new(
            Settings.SubmitsReport, plan.StateOf(AskId.MakePlan) == "seen", running,
            state switch { SimState.Running => true, SimState.Paused => false, _ => null },
            // While the closing part has seen MSFS gone, its countdown is the only one.
            SimGone: state == SimState.Off || _closing is not null,
            Unmoved: flight is { Status: FlightStatus.Open, Active: false },
            OnStand: flight.Status == FlightStatus.Completed && flight.Id != _doneId,
            At(plan.Picked?.Origin), At(plan.Picked?.Destination), sample is null ? null : FlightPresence.Grounded(sample),
            sample?.GroundSpeedKt is { } speed ? speed < 1 : null, engines, sample?.ParkingBrakeSet,
            plan.Log, screenSeen, look, logAtLook)
        {
            RefreshAsk = plan.StateOf(AskId.RefreshPegasus) == "open",
            StartAsk = plan.StateOf(AskId.StartPegasus) == "open",
            CompleteAsk = plan.StateOf(AskId.CompletePegasus) == "open",
        };
    }

    /// <summary>Whether a look at Pegasus is due. False means no process, log or window call.</summary>
    public bool PegasusWants(DateTimeOffset now, TimeSpan at) =>
        Handled() is { } handling && Plan is { } plan && handling.Wants(Facts(plan, now, false, null, null, null), at);

    /// <summary>wayPoint's own flight, for the window to compare with; null while Pegasus is not handled or there is no plan.</summary>
    public PegasusFlight? PegasusFlight() =>
        HandlesPegasus && Plan?.Picked is { } p ? new(p.Callsign, p.Origin.Icao, p.Destination.Icao) : null;

    /// <summary>The id and log facts a look begins with.</summary>
    public PegasusLogFacts? PegasusLogNow() => Plan?.Log;

    /// <summary>
    /// Takes one look, on the facts as they stand now, and gives at most one press. A press is given only once it is in
    /// the file.
    /// </summary>
    public (string FlightId, PegasusStep Step, PegasusLook Seen)? PegasusTurn(
        DateTimeOffset now, TimeSpan at, bool screenSeen, bool? running, PegasusLook look, PegasusLogFacts? logAtLook)
    {
        if (Handled() is not { } handling || Plan is not { } plan) return null;
        var given = handling.Step(Facts(plan, now, screenSeen, running, look, logAtLook), at);
        // The log's line closes it too, where the line is applied.
        if (handling.BookingShows)
            Apply(plan.CloseHandled(AskId.RefreshPegasus, "Your booking shows in Pegasus", now), now);
        if (handling.ReportProven)
            Apply(plan.CloseHandled(AskId.CompletePegasus, "Pegasus sent your report", now), now);
        if (given is not { } press) return null;
        if (_recorder.Store is ReopeningStore { IsOpen: false } || (_recorder.Failed && !_recorder.Flush(now)))
        {
            handling.NotRecorded(press.Step);
            return null;
        }
        Apply(plan.PressPegasus(press.Step, now), now);
        if (_recorder.Failed)
        {
            handling.NotRecorded(press.Step);
            return null;
        }
        return (handling.FlightId, press.Step, press.Seen);
    }

    public void PegasusAnswered(string flightId, PegasusStep step, PressAnswer answer, TimeSpan at)
    {
        if (_handling?.FlightId == flightId) _handling.Answered(step, answer, at);
    }

    public bool HoldsFlight(string id) => id == _flight?.Id;

    public CommandResult LeavePegasus(string id, int round) =>
        _handling?.FlightId == id && id == _flight?.Id && _handling.Leave(round) ? CommandResult.Ok : CommandResult.PegasusOver;

    /// <summary>
    /// A press decided on is still wanted: the flight is followed, nobody took the step back and its guards hold now.
    /// </summary>
    public bool StillHandling(string id, PegasusStep step, DateTimeOffset now) =>
        Handled() is { } handling && handling.FlightId == id && Plan is { } plan
        && handling.StillFits(step, Facts(plan, now, false, null, null, null));

    /// <summary>
    /// wayPoint's own Submit is proven for the flight held, and nothing of a later flight or report has been read since.
    /// It outlives Done.
    /// </summary>
    public bool PegasusReportProven => Settings.HandlePegasus && _handling is { ProvenLog: { } proven } handling
        && handling.FlightId == _flight?.Id && Plan?.Log is { } log
        && log.Tracked == proven.Tracked && log.Sent == proven.Sent;

    private PegasusCountdownView? PegasusView() => Handled()?.View;

    /// <summary>What held or ended a Pegasus step, for the log: fixed words, nothing of the window.</summary>
    public string? PegasusWhy() => Handled()?.Why;

    /// <summary>The last look at Pegasus's window, for the log's shape line.</summary>
    public PegasusLook? PegasusLastLook() => Handled()?.LastLook;

    /// <summary>The pilot answered a Pegasus ask: that ask's steps end.</summary>
    private void PegasusAskAnswered(string flightId, AskId ask)
    {
        if (_handling is not { } handling || handling.FlightId != flightId) return;
        PegasusStep[] steps = ask switch
        {
            AskId.RefreshPegasus => [PegasusStep.Continue, PegasusStep.Refresh],
            AskId.StartPegasus => [PegasusStep.Next, PegasusStep.Start],
            AskId.CompletePegasus => [PegasusStep.Complete, PegasusStep.Submit],
            _ => [],
        };
        foreach (var step in steps) handling.Stop(step);
    }
}
