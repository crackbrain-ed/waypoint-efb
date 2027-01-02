using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.Tracking;

namespace WayPoint.Core.Session;

/// <summary>The session's side of "wayPoint handles it": the airline's flight in the tracker's window.</summary>
public sealed partial class FlightSession
{
    /// <summary>
    /// The sequence of one flight, kept with every outcome until another flight needs one, so nothing that was stopped
    /// starts again after an interruption, a Resume or the setting going off and on. In memory only.
    /// </summary>
    private TrackerHandling? _handling;

    /// <summary>A test's own steps that can be pressed; null for those of the buttons the flight's tracker declares.</summary>
    internal IReadOnlySet<TrackerStep>? TrackerPresses { get; set; }

    /// <summary>The programs of this wayPoint that follow an airline's flight.</summary>
    public IReadOnlyList<string> Trackers => _trackers ??= [.. (_plugins?.Filling<IFlightTracker>() ?? []).Select(t => t.Plugin.Id)];
    private volatile IReadOnlyList<string>? _trackers;

    private (string FlightId, PluginEntry Plugin, FlightRoles Roles)? _tracked;

    /// <summary>
    /// The tracker of the held flight, the same one to its end; null when it has none, or no longer has it in its flow. A
    /// flight that came back for its report has the one the reminder is of, and no other answers for it.
    /// </summary>
    private PluginEntry? Tracker
    {
        get
        {
            if (_plugins is null || _flight is not { Start: { } start } flight || On.Tracker is not { } its || !(Flow(start).Contains(its) || ReportAwaited)) return null;
            if (_tracked?.FlightId != flight.Id)
            {
                if (ReportOnly && its != _takenForReport?.Tracker || _plugins.Filler<IFlightTracker>(its)?.Plugin is not { } chosen) return null;
                var roles = new FlightRoles(_plugins);
                roles.Choose<IFlightTracker>(chosen.Id);
                _tracked = (flight.Id, chosen, roles);
            }
            return _tracked?.Plugin;
        }
    }

    /// <summary>
    /// wayPoint pressed Submit for this flight and its ask is still open. From then on the log is read to its answer whatever is switched off
    /// or not ticked. Only the log: with the tracker out nothing looks at its window or presses in it.
    /// </summary>
    public bool ReportAwaited => _flight is { } flight && _plan is { } plan && plan.FlightId == flight.Id
        && plan.TrackerPressed(TrackerStep.Submit) && plan.StateOf(AskIds.Of(TrackerStep.Complete)) == "open";

    /// <summary>The id of the program that follows the held flight; null when none does.</summary>
    public string? TrackerId => Tracker?.Id;

    /// <summary>Who looks and presses for this flight; null when there is no such flight, or it has no tracker.</summary>
    public FlightRoles? TrackerOf(string flightId) => _flight?.Id == flightId && Tracker is not null ? _tracked?.Roles : null;

    /// <summary>What sentences and the log call it.</summary>
    public string TrackerName => Tracker?.Called ?? "your tracker";

    /// <summary>The pilot's own tracker, for a look before there is a flight; null when it is not in use.</summary>
    public (string Id, string Called, FlightRoles Roles)? TrackerBefore
    {
        get
        {
            if (Scenarios.Pilots.Tracker is not { } its || KeptOut(its) || !Settings.Tools.GetValueOrDefault(its)
                || _plugins?.Filler<IFlightTracker>(its)?.Plugin is not { Usable: true } plugin) return null;
            var roles = new FlightRoles(_plugins);
            roles.Choose<IFlightTracker>(plugin.Id);
            return (plugin.Id, plugin.Called, roles);
        }
    }

    /// <summary>"wayPoint handles it" is on, and the pilot did not take the tracker's tick away in this flight.</summary>
    private bool HandlesTracker => Does(On.Tracker, SettingUse.Handle);

    /// <summary>The held flight's sequence, or null while it is not to be used.</summary>
    private TrackerHandling? Handled()
    {
        if (ActsHeld || !HandlesTracker || TrackerWatch() is not { } id) return null;
        if (_handling?.FlightId != id)
            _handling = new(id, TrackerName, TrackerPresses ?? TrackerSteps.Of(Tracker?.Manifest), step => _flight?.Id == id && Plan?.TrackerPressed(step) == true, afterRestart: EndedBefore);
        return _handling;
    }

    private TrackerWords? TrackerSaid(string flightId) => !HandlesTracker ? null
        : _handling?.FlightId == flightId ? _handling.Words : new(true, false);

    private TrackerFacts Facts(PlanFlow plan, DateTimeOffset now, bool screenSeen, bool? running, TrackerLook? look, TrackerLogFacts? logAtLook)
    {
        var state = StateAt(now);
        // A silent sim says nothing about now; a paused one holds its values, and is told as paused.
        var sample = state is SimState.Running or SimState.Paused ? _sample : null;
        var flight = _flight!;
        var loaded = sample is not null && _presence.IsUsable(sample) && !_presence.MainMenu;
        bool? At(PlanAirport? airport) => loaded && airport is { Lat: { } lat, Lon: { } lon }
            && sample is { Latitude: { } y, Longitude: { } x }
                ? Geo.DistanceNm(y, x, lat, lon) <= PlanFlow.AtOriginNm : null;
        bool? engines = sample is null ? null
            : sample.EnginesRunning.Any(e => e == true) ? false
            : sample.EnginesRunning is [false, false, ..] ? true : null;
        return new(
            Its(On.Tracker).On(SettingUse.Submit), plan.StateOf(AskId.MakePlan) == "seen", running,
            state switch { SimState.Running => true, SimState.Paused => false, _ => null },
            // While the closing part has seen MSFS gone, its countdown is the only one.
            SimGone: state == SimState.Off || SeenGone,
            Unmoved: flight is { Status: FlightStatus.Open, Active: false },
            OnStand: OnStand(flight),
            At(plan.Picked?.Origin), At(plan.Picked?.Destination), sample is null ? null : FlightPresence.Grounded(sample),
            sample?.GroundSpeedKt is { } speed ? speed < 1 : null, engines, sample?.ParkingBrakeSet,
            plan.Log, screenSeen, look, logAtLook)
        {
            BookingAsked = StandingAsks(flight) || BooksAgain(flight),
            StartMayBeOut = (BackupRead() && now < _backupAt + TrackerRules.TrackingWait) || now < HandCameAt + TrackerRules.TrackingWait,
            RefreshAsk = plan.StateOf(AskIds.Of(TrackerStep.Refresh)) == "open",
            StartAsk = plan.StateOf(AskIds.Of(TrackerStep.Start)) == "open",
            CompleteAsk = plan.StateOf(AskIds.Of(TrackerStep.Complete)) == "open",
            EndedAsPlanned = EndedAsPlanned(flight, plan.Picked), Yours = YoursFor(flight.State, plan.Picked),
            ParkedElsewhere = StaysOpen(flight) && !_elsewhereNow,
            ReportSent = plan.ReportSending && (StaysOpen(flight) || plan.StateOf(AskIds.Of(TrackerStep.Complete)) is "seen" or "done" or "skipped"),
            LooksAgain = plan.LooksAgain && flight.Status == FlightStatus.Open, LogTracks = plan.LogTracks,
            MayShow = !SeenGone && !RaisesNothing(now) && (BeforeTheSim(flight)
                || (loaded && sample is { OnRunway: false, GroundSpeedKt: < 1 } && FlightPresence.Grounded(sample) == true)),
            ComesWithApps = On.Tracker is { } its && Run?.Brings(its, StartsKnown ? Refusal : null) == true, LeftOut = plan.StartLeftOut,
        };
    }

    /// <summary>Not off blocks, and MSFS known to be closed or in its menu. One that is only silent, or not connected yet, is not known to be closed.</summary>
    private bool BeforeTheSim(StoredFlight flight) => flight is { Status: FlightStatus.Open, Active: false } && !OffBlocks(flight)
        && (_connected ? _presence.MainMenu : Known(ProgramList.Sim) == false);

    /// <summary>The one reason that is told: what hides most of the flight goes first.</summary>
    private static ReportYours? YoursFor(SavedState state, PlanSummary? plan) => state switch
    {
        { LandingUnknown: true } => ReportYours.LandingUnseen,
        { TrackedBefore: true } => ReportYours.TrackedBefore,
        { ReportMarks.SlewedDown: true } => ReportYours.SlewedDown,
        { ReportMarks.Slewed.LandedElsewhere: false } => ReportYours.Slewed,
        { LeftFrom: { } left } when plan?.Origin is { Lat: { } lat, Lon: { } lon } && Geo.DistanceNm(left.Lat, left.Lon, lat, lon) > PlanFlow.AtOriginNm => ReportYours.LeftElsewhere,
        { ReportMarks.Slewed: not null } or { FirstLanding.FlownOn: true } => ReportYours.LandedElsewhereFirst,
        { ReportMarks.Interrupted: true } => ReportYours.Interrupted,
        { ReportMarks.Froze: true } => ReportYours.Froze,
        { ReportMarks.TrackerGone: true } => ReportYours.TrackerGone,
        { ReportMarks.TrackedLate: true } => ReportYours.TrackedLate,
        _ => null,
    };

    /// <summary>True when that was not known yet; it is still to be saved.</summary>
    private bool Mark(StoredFlight flight, Func<ReportMarks, ReportMarks> seen)
    {
        var marks = flight.State.ReportMarks ?? new();
        var now = seen(marks);
        if (now == marks) return false;
        flight.State.ReportMarks = now == new ReportMarks() ? null : now;
        _recorder.Touch();
        return true;
    }

    private static bool OffBlocks(StoredFlight flight) =>
        HasFlown(flight) || flight.State.Detector.AirborneSeen || flight.Stages.Any(s => s.Stage is not (null or FlightStage.Prepare));

    /// <summary>When the held flight left its stand, or was first seen away from it; null before.</summary>
    public DateTimeOffset? OffBlocksAt =>
        _flight?.Stages.FirstOrDefault(s => s.Stage is not (null or FlightStage.Prepare)) is { } first ? first.At ?? first.NoticedAt : null;

    /// <summary>Before the detector's state of this sample is kept: where the aircraft stood, and whether it flew, are still those of the sample before.</summary>
    private bool MarkMoves(StoredFlight flight, DateTimeOffset at, SimSample sample, IReadOnlyList<StageChange> changes)
    {
        var before = flight.State.Detector;
        var marked = false;
        if (!OffBlocks(flight) && changes.Any(c => c.Stage is not (null or FlightStage.Prepare)) && before.Grounded == true && (before.GapLatitude ?? before.Latitude) is { } lat && (before.GapLongitude ?? before.Longitude) is { } lon)
            flight.State.LeftFrom = new(lat, lon);
        marked |= MarkSlew(flight, at, sample);
        // The sim was closed while wayPoint was. A start time that can't be read tells nothing.
        if (OffBlocks(flight) && flight.State.SimStartedAt is { } was && _simStartedAt is { } its && was != its)
            marked |= Mark(flight, m => m with { Interrupted = true });
        // wayPoint alone being away is no silence: the sim was silent already when it was last read.
        if (_silentFrom is { } silent && silent.Flight == flight.Id)
        {
            if (at - silent.Last.At >= TrackerRules.FreezeLimit) marked |= Mark(flight, m => m with { Froze = true });
            else if (sample is { Latitude: { } hereLat, Longitude: { } hereLon } && Jumped(silent.Last, hereLat, hereLon, at, SimRateOf(sample)))
                marked |= Mark(flight, m => m with { Interrupted = true });
        }
        _silentFrom = null;
        return marked;
    }

    /// <summary>What can't be told is the pilot's: only a slew before the take-off, or one that stays at the destination after landing there, is none.</summary>
    private bool MarkSlew(StoredFlight flight, DateTimeOffset at, SimSample sample)
    {
        if (flight.State.ReportMarks?.Slewed is not null || sample is not { Latitude: { } lat, Longitude: { } lon }) return false;
        var before = flight.State.Detector;
        var own = Own(flight);
        (double Lat, double Lon)? from = before is { Latitude: { } y, Longitude: { } x } ? (y, x) : null;
        var down = own.Stages.LastOrDefault(s => s.Stage is not null)?.Stage is FlightStage.TaxiIn or FlightStage.OnStand or FlightStage.TaxiOut && HasFlown(own);
        var elsewhere = down && from is not null && Destination(flight) is not null && !Near(from, Destination(flight));
        // A new detector has no time of its last reading.
        var unseen = before.LastAt is not { } last || at - last > _rules.NoDataAfter;

        if (sample.Slew != true && !before.Slewed && !before.LetGo)
        {
            // Nobody saw how it came to its destination from there: flown or slewed, it had landed elsewhere.
            if (!elsewhere || !(unseen || Geo.DistanceNm(from!.Value.Lat, from.Value.Lon, lat, lon) > HiddenTaxiNm)
                || !Near((lat, lon), Destination(flight)) || flight.State.FirstLanding is { FlownOn: true }) return false;
            flight.State.FirstLanding = (flight.State.FirstLanding ?? new(flight.State.End?.Airport, null)) with { FlownOn = true };
            return true;
        }
        if (down && Near(from, Destination(flight)) && Near((lat, lon), Destination(flight))) return false;
        // This reading may be the first one of the recording, and then says nothing about where it left.
        var began = _figures?.BeganOnGroundAt;
        // Lifted by slew, or falling after it, it has not taken off. What a gap hid in that slew can't be told.
        var lifted = !unseen && before.GapFrom is null && !before.Confirmations.ContainsKey("flip")
            && ((sample.Slew == true && before.Slewed) || (before.Grounded == true && sample.GroundSpeedKt < _stageRules.TaxiMinKt));
        if (!HasFlown(own) && !before.AirborneSeen && (lifted || FlightPresence.Grounded(sample) == true)
            && (Near((lat, lon), Departure(flight)) || (Near((lat, lon), began) && (from is null ? Departure(flight) is null : Near(from, began))))) return false;
        return Mark(flight, m => m with { Slewed = new(from?.Lat, from?.Lon, elsewhere) });

        static bool Near((double Lat, double Lon)? place, (double Lat, double Lon)? airport) =>
            place is { } p && airport is { } a && Geo.DistanceNm(p.Lat, p.Lon, a.Lat, a.Lon) <= PlanFlow.AtOriginNm;
    }

    /// <summary>The last reading in the air, where wayPoint was started or connected anew in a silence and nothing was recorded since.</summary>
    private (string Flight, (double Lat, double Lon, DateTimeOffset At) Last)? _silentFrom;

    /// <summary>Kept here, as Resume begins a new detector, and with it the last reading is gone.</summary>
    private void KeepSilentFrom(StoredFlight flight)
    {
        if (flight.State is { SilentInAir: true, Detector: { Grounded: false, Latitude: { } lat, Longitude: { } lon, LastAt: { } at } })
            _silentFrom = (flight.Id, (lat, lon, at));
    }

    /// <summary>Asked before a reading, a pause or a tick is taken in: how long the sim has been silent since the last reading or pause.</summary>
    private void MarkFreeze(DateTimeOffset now)
    {
        if (!_connected || _pause != 0 || (_lastSampleAt is { } read && !(read < _since) ? read : _since) is not { } from || now - from < TrackerRules.FreezeLimit
            || _flight is not { Status: FlightStatus.Open or FlightStatus.Interrupted, State: { Stopped: false, Detector.Grounded: false } } flight) return;
        // Not stamped: the time of the last save is that of the last reading.
        if (Mark(flight, m => m with { Froze = true })) _recorder.Flush(now, stamp: false);
    }

    /// <summary>The flight whose log was read to its end once it was off blocks: only a line read after that was surely written after it.</summary>
    private string? _readOffBlocks;

    private void MarkTracked(StoredFlight flight, PlanFlow plan, TrackerRead read, DateTimeOffset now)
    {
        // Once it is put away, or the report is on its way out, a new start is the next flight's.
        var next = RecordingOver(flight) && (IsOver(flight) || plan.ReportSending || read.Signs.TakeWhile(s => s != TrackerSign.TrackingStarted).Contains(TrackerSign.ReportSending));
        if (_readOffBlocks == flight.Id && !next && read.Signs.Contains(TrackerSign.TrackingStarted) && Mark(flight, m => m with { TrackedLate = true }))
            _recorder.Flush(now, stamp: false);
        if (read.Readable && OffBlocks(flight)) _readOffBlocks = flight.Id;
    }

    /// <summary>Whether a look at the tracker is due. False means no process, log or window call.</summary>
    public bool TrackerWants(DateTimeOffset now, TimeSpan at) =>
        Handled() is { } handling && Plan is { } plan && handling.Wants(Facts(plan, now, false, null, null, null), at);

    /// <summary>wayPoint's own flight, for the window to compare with; null while the tracker is not handled or the plan lacks one of them: nothing is pressed on a route alone.</summary>
    public TrackedFlight? TrackedFlight() =>
        HandlesTracker && Plan?.Picked is { } p && new TrackedFlight(p.Callsign, p.Origin.Icao, p.Destination.Icao) is { Complete: true } its ? its : null;

    /// <summary>The id and log facts a look begins with.</summary>
    public TrackerLogFacts? TrackerLogNow() => Plan?.Log;

    /// <summary>
    /// Takes one look, on the facts as they stand now, and gives at most one press. A press is given only once it is in
    /// the file.
    /// </summary>
    public (string FlightId, TrackerStep Step, TrackerLook Seen)? TrackerTurn(
        DateTimeOffset now, TimeSpan at, bool screenSeen, bool? running, TrackerLook look, TrackerLogFacts? logAtLook)
    {
        if (Handled() is not { } handling || Plan is not { } plan) return null;
        var given = handling.Step(Facts(plan, now, screenSeen, running, look, logAtLook), at);
        // Nothing new is asked in a critical phase: it is asked at the first look after it.
        if (plan.LooksAgain && _flight is { Status: FlightStatus.Open } flight && (handling.Still == StillTracks.Yes
            || !(flight.Active && RaisesNothing(now))))
            Apply(plan.LookedAgain(handling.Still, now), now);
        if (handling.Runs) Apply(plan.TrackerRuns(now), now);
        // The log's line closes it too, where the line is applied.
        if (handling.BookingShows)
            Apply(plan.CloseHandled(AskIds.Of(TrackerStep.Refresh), $"Your booking shows in {TrackerName}", now), now);
        if (handling.ReportProven)
            Apply(plan.CloseHandled(AskIds.Of(TrackerStep.Complete), $"{TrackerName} sent your report", now), now);
        else if (handling.LeftUnsent || handling.StillThere is not null || _flight?.State.Report is { Is: ReportIs.None, By: SaidBy.WayPoint }) Apply(PlanEffects.None, now);
        if (given is not { } press) return null;
        if (_recorder.Store is ReopeningStore { IsOpen: false } || (_recorder.Failed && !_recorder.Flush(now)) || (press.Step == TrackerStep.Start && !BackupRead()))
        {
            handling.NotRecorded(press.Step);
            return null;
        }
        if (press.Step == TrackerStep.Submit) Say(_flight!, ReportIs.MayBeSent, SaidBy.WayPoint, now);
        Apply(plan.PressTracker(press.Step, now), now);
        if (_recorder.Failed)
        {
            handling.NotRecorded(press.Step);
            if (press.Step == TrackerStep.Submit) SubmitNotMade(handling.FlightId);
            return null;
        }
        return (handling.FlightId, press.Step, press.Seen);
    }

    /// <summary>Asked right after <see cref="TrackerTurn"/>: the step whose press needs the tracker's hidden window; null when none does.</summary>
    public TrackerStep? TrackerShows() => Handled()?.Shows;

    public void TrackerAnswered(string flightId, TrackerStep step, PressAnswer answer, TimeSpan at)
    {
        if (_handling?.FlightId == flightId) _handling.Answered(step, answer, at);
        if (step != TrackerStep.Submit || answer.Result != PressResult.NotPressed) return;
        if (OvertakenBy(flightId) is not null) _overtaken = null;
        SubmitNotMade(flightId);
    }

    /// <summary>What came of a press in the tracker is still to show: another wayPoint would see its button as not pressed.</summary>
    public bool TrackerAwaited(TimeSpan at) => _handling?.AwaitsResult(at) == true;

    public bool HoldsFlight(string id) => id == _flight?.Id;

    /// <param name="round">Of the countdown the page showed; 0 while the tracker does not run and nothing counts.</param>
    public CommandResult LeaveTracker(string id, int round) =>
        _handling?.FlightId == id && id == _flight?.Id && (round == 0 ? _handling.PilotStarts() : _handling.Leave(round)) ? CommandResult.Ok : CommandResult.TrackerOver;

    /// <summary>Asked with the press that brings the tracker forward or starts it. False while a start of it is already on its way.</summary>
    public bool MayStartTracker(string id) => !HoldsFlight(id)
        || ((TrackerId is not { } its || Run?.Wants(its) != true) && (_handling?.FlightId != id || _handling.MayStartProgram()));

    public void TrackerNotStarted(string id)
    {
        if (_handling?.FlightId == id) _handling.ProgramNotStarted();
    }

    /// <summary>
    /// A press decided on is still wanted: the flight is followed, nobody took the step back and its guards hold now.
    /// </summary>
    public bool StillHandling(string id, TrackerStep step, DateTimeOffset now) =>
        Handled() is { } handling && handling.FlightId == id && Plan is { } plan
        && handling.StillFits(step, Facts(plan, now, false, null, null, null));

    /// <summary>
    /// wayPoint's own Submit is proven for the flight held, and nothing of a later flight or report has been read since.
    /// It outlives Done.
    /// </summary>
    public bool TrackerReportProven => Its(On.Tracker).On(SettingUse.Handle) && _handling is { ProvenLog: { } proven } handling
        && handling.FlightId == _flight?.Id && Plan?.Log is { } log
        && log.Tracked == proven.Tracked && log.Sent == proven.Sent;

    private TrackerCountdownView? TrackerCountdown() => Handled()?.View;

    /// <summary>What held or ended a step, for the log: fixed words, nothing of the window.</summary>
    public string? TrackerWhy() => Handled()?.Why;

    /// <summary>The last look at the tracker's window, for the log's line of it.</summary>
    public TrackerLook? TrackerLastLook() => Handled()?.LastLook;

    /// <summary>The pilot answered one of the tracker's asks: that ask's steps end.</summary>
    private void TrackerAskAnswered(string flightId, AskId ask)
    {
        if (_handling is not { } handling || handling.FlightId != flightId) return;
        TrackerStep[] steps = AskIds.TrackerAsk(ask) switch
        {
            TrackerStep.Refresh => [TrackerStep.Continue, TrackerStep.Refresh],
            TrackerStep.Start => [TrackerStep.Next, TrackerStep.Start],
            TrackerStep.Complete => [TrackerStep.Complete, TrackerStep.Submit],
            _ => [],
        };
        foreach (var step in steps) handling.Stop(step);
    }
}
