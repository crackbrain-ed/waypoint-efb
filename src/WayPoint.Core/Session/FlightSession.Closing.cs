using WayPoint.Core.Booking;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Session;

/// <summary>What closing the tools needs to know of the flight. Only asked: nothing stored changes.</summary>
public sealed partial class FlightSession
{
    private Closing.ClosingView? _closing;
    private bool _closingHolds;

    private bool SeenGone => _closing is not null || _closingHolds;

    private IReadOnlyList<AppNoticeView>? _appNotices;

    private ListsStamp? _lists;

    /// <summary>Which reading of the airline's lists stands: the page fetches it when the version changes.</summary>
    public void ListsSeen(ListsStamp stamp) => _lists = stamp;

    private Booking.AirlineAirport? _airlineAirport;

    public Booking.AirlineAirport? AirlineAirport => _airlineAirport;

    /// <summary>Where the airline has the pilot, as its page said it last. A settled jumpseat gives way to a later word, and to another airline (null).</summary>
    public void AirlineAirportSeen(Booking.AirlineAirport? airport)
    {
        _airlineAirport = airport;
        if (airport is null || (_moving is null && _moved is { } moved && airport.At > moved.At && airport.Icao != moved.To)) _moved = null;
    }

    private Booking.JumpseatView? _jumpseat;

    /// <summary>What is said of the jumpseat. It is no part of a flight.</summary>
    /// <param name="pressed">When it was pressed. Null: nothing was, or it is known that it did nothing.</param>
    public void JumpseatSeen(Booking.JumpseatView? jumpseat, DateTimeOffset? pressed = null)
    {
        (_jumpseat, _moving) = (jumpseat, null);
        if (pressed is not { } at || jumpseat is null) return;
        if (jumpseat.At == JumpseatAt.Done) _moved = new(jumpseat.Icao, at);
        // Settled after a restart: nobody knows whose reading it was.
        else if (jumpseat.At == JumpseatAt.Elsewhere) _moved = new(null, at);
        else if (jumpseat.At is not (JumpseatAt.NotDone or JumpseatAt.Refused)) _moving = at;
    }

    /// <summary>The last jumpseat that is settled, and the press of one that is not. The worker keeps the first over a restart.</summary>
    private Insights.Moved? _moved;
    public Insights.Moved? LastMoved => _moved;
    public void MovedBefore(Insights.Moved? moved) => _moved = moved;
    private DateTimeOffset? _moving;

    /// <summary>The open notices of the pilot's apps. They are no part of a flight.</summary>
    public void AppsSeen(IReadOnlyList<AppNoticeView> notices)
    {
        _appNotices = notices.Count > 0 ? notices : null;
        Run?.NoticesAre(notices.Where(n => n.Kind == "changed").Select(n => n.Id).ToHashSet());
    }

    /// <summary>What the pages are told about closing the tools. It is no part of the flight.</summary>
    /// <param name="closes">The programs that would be closed.</param>
    /// <param name="kept">What the flight's file is to say of the round.</param>
    public void ClosingSeen(Closing.ClosingView? view, StepCase? at = null, bool holds = false, IReadOnlyList<string>? closes = null, Closing.ClosingKept? kept = null)
    {
        KeepApps(kept, _clockNow);
        if (view is { State: "asks" } && _tonight is { } stopped) view = view with { Stays = new(stopped.Booking, stopped.FlightPlan, Disconnects(stopped.Client, closes)) };
        (_closing, _closingAt, _closingHolds) = (view, at, holds);
        // In the same work item, so two countdowns never stand side by side.
        if (SeenGone) _handling?.StopCountdown(Unflown(_flight));
    }

    /// <summary>The answer as it stood when the sim link closed, kept until the sim is back.</summary>
    private (bool? Value, bool Held) _atClose;

    /// <summary>
    /// Is a flight under way: one that left the blocks and is not finished. Null when it can't be told. It stands from
    /// the moment the sim link closed, so ending the flight while the sim is still shutting down changes nothing.
    /// </summary>
    public bool? OffBlocksUnfinished() => _atClose.Held ? _atClose.Value : UnderWay();

    private void KeepUnderWay()
    {
        var now = UnderWay();
        // One that stays open until the pilot ends it is no longer under way once that is done.
        _atClose = (now, now != false && !(_flight is { } flight && StaysOpen(flight)));
    }

    private bool? UnderWay()
    {
        var unopened = _recorder.Store is ReopeningStore { IsOpen: false };
        if (_flight is not { Status: FlightStatus.Open or FlightStatus.Interrupted } flight) return unopened ? null : false;
        var state = flight.State;
        var segments = flight.Stages.Select(s => s.Segment).Concat(state.Flown.Select(m => m.Segment))
            .Concat(state.Kept.Select(k => k.Segment)).Append(state.Segment).Append(0).Distinct()
            // A segment that is known to have finished says nothing about now.
            .Where(s => !(state.Stopped && s == state.Segment) && !state.Kept.Any(k => k.Segment == s && k.Completed))
            .ToList();
        var live = _detector?.Stage;
        var prepareNow = flight.Status == FlightStatus.Open && live == FlightStage.Prepare;
        if (segments.Any(s => (s == state.Segment && LeftBlocks(live)) || LeftBlocks(NamedStage(flight, s))
            || (!prepareNow && HasFlownIn(flight, s))))
            return true;
        if (unopened || (live == FlightStage.Prepare && state.Detector.JoinedRunning)) return null;
        // A segment that moved or ran an engine and has no named stage may have left the blocks. An older Prepare row
        // does not answer for it: after a lost link with engines running neither Prepare nor Taxi out can be named.
        if (segments.Any(s => (s == 0 && flight.Active || state.Kept.Any(k => k.Segment == s))
            && (s == state.Segment ? live : flight.Stages.LastOrDefault(r => r.Segment == s)?.Stage) is null))
            return null;
        // Taxi out takes a few seconds to be confirmed.
        if (segments.Contains(state.Segment) && live == FlightStage.Prepare && _sample is { } sample && FlightPresence.Moves(sample))
            return null;
        return false;
    }

    private (string FlightId, string? Client, Plugins.FlightRoles? Roles, bool Booking, bool FlightPlan)? _tonight;

    /// <summary>A flight of a Dispatch that has not left the blocks, also one that the sim's end or a restart cut there. Then the sim going closes nothing.</summary>
    public bool KeptAtGate => _flight is { Start: not null, Status: FlightStatus.Open or FlightStatus.Interrupted } flight && NothingFlown(flight) && UnderWay() == false;

    private static bool NothingFlown(StoredFlight flight) => flight.State is { Kept.Count: 0, Flown.Count: 0, Detector.AirborneSeen: false }
        && flight.Stages.All(s => s.Stage is null or FlightStage.Prepare);

    /// <summary>Where "Stop for tonight" is offered: "simGone" once MSFS went, "allGone" after a restart without it, "longAgo" while a flight of long ago waits for the pilot, "stands" with the aircraft at the stand and no app being started; else null.</summary>
    private string? AtGateNow(SimState state) => _longAgo is { } its && its == _flight?.Id ? "longAgo" : !KeptAtGate ? null
        : CaseNow() is SequenceCase.SimGoneAtGate ? "simGone" : CaseNow() is SequenceCase.AllGoneAtGate ? "allGone"
        : state is SimState.Running or SimState.Paused && _detector?.Stage == FlightStage.Prepare && Run is not ({ Held: true } or { Live: true })
            && (_flight!.Status == FlightStatus.Interrupted || CanCancel(state)) ? "stands" : null;

    /// <summary>"Stop for tonight": as a cancel, and the client is only looked at. Nothing outside is touched.</summary>
    public CommandResult StopForTonight(string id, DateTimeOffset now)
    {
        if (_flight is not { } flight || flight.Id != id) return CommandResult.NoFlight;
        if (AtGateNow(StateAt(now)) is null) return CommandResult.NotCancellable;
        var (callsign, client, since) = (Plan?.Picked?.Callsign?.ToUpperInvariant(), OnNetwork.Names.Client, ParkedAt(flight) ?? now);
        var left = (id, On.Online ? ClientId : null, OnNetwork.Roles, On.Booked && flight.State.Booking is { Known: true }, Plan?.Picked is { } picked && Network?.FiledFor(picked) is not null);
        var asked = _client is { MayStillConnect: true } its && its.FlightId == id;
        if (Discard(flight, now) is var result && result != CommandResult.Ok) return result;
        // Nothing left the blocks here, whatever could not be told when the sim closed.
        (_tonight, _atClose) = (left, default);
        if (ClientHandling.Ours(_link, callsign)) LeaveConnected(id, callsign!, left.Roles, client, since, stands: true);
        else if (asked) _connectsYet = callsign;
        return CommandResult.Ok;
    }

    /// <summary>Said also where only the client's end would show it: a connection nobody told of is not left out.</summary>
    private bool Disconnects(string? client, IReadOnlyList<string>? closes) => _stillConnected is not null
        || (client is not null && closes?.Contains(client) == true && Known(client) != false && _link is not ClientState.Disconnected);

    /// <summary>"Close the apps" after "Stop for tonight": the one disconnect, where the client is still connected as that flight.</summary>
    public (string FlightId, ClientCommand Command)? DisconnectTonight()
    {
        if (OffBlocksUnfinished() != false || _tonight is not { Roles: { } roles } stopped || _stillConnected is not { } callsign || !ClientHandling.Ours(_link, callsign)) return null;
        (_flownOff, _stillConnected) = ((stopped.FlightId, callsign, roles), null);
        return (stopped.FlightId, new(false));
    }

    public bool Disconnecting => _flownOff is not null;

    private static bool LeftBlocks(FlightStage? stage) => stage == FlightStage.TaxiOut || Flown(stage);

    private static FlightStage? NamedStage(StoredFlight flight, int segment) =>
        flight.Stages.LastOrDefault(s => s.Segment == segment && s.Stage is not null)?.Stage;

    /// <summary>Not <see cref="HasFlown"/>: that reads every segment, and another flight's landing is not this one's.</summary>
    private static bool HasFlownIn(StoredFlight flight, int segment) =>
        flight.Stages.Any(s => s.Segment == segment && Flown(s.Stage))
        || flight.State.Flown.Any(m => m.Segment == segment)
        || (segment == flight.State.Segment && flight.State.Detector.AirborneSeen);
}
