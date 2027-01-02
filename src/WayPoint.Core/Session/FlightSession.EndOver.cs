using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>A finished flight is put away without a press once nothing of it is open any more. Its page stays until the pilot flies on or another flight begins.</summary>
public sealed partial class FlightSession
{
    /// <summary>The first feed without the pilot: one alone may have lost the connection for a moment.</summary>
    private (string FlightId, DateTimeOffset At)? _absentSince;

    private static bool IsOver(StoredFlight flight) => RecordingOver(flight) && flight.State.Ended is { OnStand: true, OverAt: not null };

    /// <summary>Put away before this run and here for its page: of its end only the closing of apps may go on.</summary>
    private bool PageOnly(StoredFlight flight) => flight.Id == _doneId && IsOver(flight);

    /// <summary>Written once. Only a report that is asked about after all opens the flight anew.</summary>
    private void SeeOver(DateTimeOffset now)
    {
        if (_flight is not { } flight || !OnStand(flight)) return;
        var (was, over, off) = (flight.State.Ended, IsOver(flight), OffTheNetwork(flight, now));
        if (over ? OpenReport() is null : !(off && NothingLeft(flight, now))) return;
        flight.State.Ended = (was ?? new(true)) with { OnStand = true, OverAt = over ? null : now };
        _recorder.Touch();
        if (!_recorder.Flush(now, stamp: false))
        {
            flight.State.Ended = was;
            _recorder.Touch();
            return;
        }
        _bookListed = false;
        ForgetFlown();
        _log?.Invoke(over ? "The flight is followed again." : "The flight is over and put away.");
    }

    /// <summary>No question, no countdown, and nothing of wayPoint's own still at work.</summary>
    private bool NothingLeft(StoredFlight flight, DateTimeOffset now) => !_rowsUnread && StoreOpen && !_recorder.Failed && !EmergencyOn && !EndWaits
        && OpenReport() is null && Plan?.StateOf(AskId.TrackerComplete) != "open" && Plan?.StateOf(AskId.Disconnect) != "open"
        // The log's line asks nothing, but the tracker's window may still show that the report did not go.
        && (flight.State.Report is not { Is: ReportIs.MayBeSent, At: var at } || now - at >= OvertakenFor)
        && AwayOf(flight) is null && !_endAtWork && _flownOff is null && !ParkedCounts && !ParkedGoes(now)
        && !(_client is { } client && client.FlightId == flight.Id && (client.Counting is not null || client.At(false) == ClientAt.Sent))
        && !_closingHolds && _closing is null or { State: "left" or "flightCantTell" };

    /// <summary>Off it, never on it, or no longer followed there. The client's word goes before the feed's.</summary>
    private bool OffTheNetwork(StoredFlight flight, DateTimeOffset now)
    {
        if (!On.Online) return true;
        if (OffNetwork.Knows(_link)) return !ClientHandling.Ours(_link, Plan?.Picked?.Callsign);
        if (HeldForReport || KeptOut(On.Network)) return true;
        if (ConnectsForMe && !_linkRead) return false;
        if (Network is { } network && Member is not null && network.Fresh(now))
        {
            if (network.OnlineNow(now)) _absentSince = null;
            else if (_absentSince?.FlightId != flight.Id) _absentSince = (flight.Id, network.FeedAt!.Value);
            return network.FeedAt > _absentSince?.At;
        }
        return flight.State.Client is { OffAt: not null } || NetworkFlow.Ended(flight.External) || Plan?.StateOf(AskId.Disconnect) == "done"
            // wayPoint's plugin answered before and is gone: so is the client.
            || (flight.State.Client?.ConnectUsedAt is null ? NetworkFlow.ConnectedAs(flight.External) is null : ConnectsForMe);
    }
}
