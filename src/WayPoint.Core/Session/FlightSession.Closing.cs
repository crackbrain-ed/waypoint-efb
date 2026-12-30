using WayPoint.Core.Recording;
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

    /// <summary>Where the airline has the pilot, as its page said it last.</summary>
    public void AirlineAirportSeen(Booking.AirlineAirport? airport) => _airlineAirport = airport;

    private Booking.JumpseatView? _jumpseat;

    /// <summary>What is said of the jumpseat. It is no part of a flight.</summary>
    public void JumpseatSeen(Booking.JumpseatView? jumpseat) => _jumpseat = jumpseat;

    /// <summary>The open notices of the pilot's apps. They are no part of a flight.</summary>
    public void AppsSeen(IReadOnlyList<AppNoticeView> notices)
    {
        _appNotices = notices.Count > 0 ? notices : null;
        Run?.NoticesAre(notices.Where(n => n.Kind == "changed").Select(n => n.Id).ToHashSet());
    }

    /// <summary>What the pages are told about closing the tools. It is no part of the flight.</summary>
    public void ClosingSeen(Closing.ClosingView? view, StepCase? at = null, bool holds = false)
    {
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
        if (unopened) return null;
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

    private static bool LeftBlocks(FlightStage? stage) => stage == FlightStage.TaxiOut || Flown(stage);

    private static FlightStage? NamedStage(StoredFlight flight, int segment) =>
        flight.Stages.LastOrDefault(s => s.Segment == segment && s.Stage is not null)?.Stage;

    /// <summary>Not <see cref="HasFlown"/>: that reads every segment, and another flight's landing is not this one's.</summary>
    private static bool HasFlownIn(StoredFlight flight, int segment) =>
        flight.Stages.Any(s => s.Segment == segment && Flown(s.Stage))
        || flight.State.Flown.Any(m => m.Segment == segment)
        || (segment == flight.State.Segment && flight.State.Detector.AirborneSeen);
}
