using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Stages;
using WayPoint.Core.Tracking;

namespace WayPoint.Core.Session;

/// <param name="Since">The first look that missed the tracker.</param>
public sealed record TrackerGoneView(DateTimeOffset Since);

/// <summary>The tracker that stops running in flight. It is only looked at: nothing here presses or starts anything.</summary>
public sealed partial class FlightSession
{
    /// <summary>What the looks at the tracker's process came to, for one flight.</summary>
    private sealed class TrackerLooks(string flightId)
    {
        public string FlightId => flightId;
        public bool Seen;
        public DateTimeOffset? Missed;
        public bool Gone;
        /// <summary>Told before a critical phase, it stays through it.</summary>
        public bool Shown;
    }

    private TrackerLooks? _trackerLooks;

    private void TrackerLooked(IReadOnlyDictionary<string, bool?> running, DateTimeOffset now)
    {
        // One that is not looked at any more is not known to be gone.
        if (_flight is not { } flight || TrackerId is not { } its || !running.TryGetValue(its, out var runs))
        {
            _trackerLooks = null;
            return;
        }
        if (_trackerLooks is not { } looks || looks.FlightId != flight.Id) _trackerLooks = looks = new(flight.Id);
        // A look that could not tell changes nothing.
        if (runs == true) (looks.Seen, looks.Missed, looks.Gone, looks.Shown) = (true, null, false, false);
        else if (runs == false)
        {
            looks.Missed ??= now;
            looks.Gone |= now - looks.Missed >= TrackerRules.GoneAfter;
        }
        if (MissesTracker(flight) && Mark(flight, m => m with { TrackerGone = true })) _recorder.Flush(now, stamp: false);
    }

    /// <summary>From off blocks to on blocks. A tracker that never ran for this flight is no loss: its start has an ask of its own.</summary>
    private bool MissesTracker(StoredFlight flight) => _trackerLooks is { Gone: true } looks && looks.FlightId == flight.Id
        && flight is { Status: FlightStatus.Open, Active: true, State.Stopped: false } && OffBlocks(flight) && !StaysOpen(flight)
        && _detector?.Stage is not (FlightStage.Prepare or FlightStage.OnStand)
        && Plan is { StartLeftOut: false } plan && (looks.Seen || plan.LogTracks);

    private TrackerGoneView? TrackerGoneNow(StoredFlight flight, bool quiet)
    {
        // While its start is asked for, that ask says what to do.
        if (!MissesTracker(flight) || Plan!.StateOf(AskIds.Of(TrackerStep.Start)) == "open") return null;
        _trackerLooks!.Shown |= !quiet;
        return _trackerLooks.Shown ? new(_trackerLooks.Missed!.Value) : null;
    }
}
