using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Tracking;

namespace WayPoint.Core.Session;

/// <summary>The one question about a flight that did not end as planned, or whose report is in doubt.</summary>
public sealed partial class FlightSession
{
    /// <summary>The flight whose question was put off. In memory only: after a restart it stands in full again.</summary>
    private string? _endLater;

    private EndWhy? EndAsked() => _flight is { State.EndAnswer: null } ? EndHeld() : null;

    /// <summary>What the end waits for the pilot with: the question, or after "Send it" the report.</summary>
    private EndWhy? EndHeld()
    {
        if (EmergencyOn || !EndWaits || _flight is not { } flight) return null;
        return flight.State.End?.Kind switch
        {
            EndKind.Returned => EndWhy.Returned,
            EndKind.Diverted => EndWhy.Diverted,
            EndKind.AwayFromAirport => EndWhy.AwayFromAirport,
            null when EndedAsPlanned(flight, Plan?.Picked) == false => BackAtOrigin(flight) ? EndWhy.Returned : EndWhy.Diverted,
            _ => YoursFor(flight.State, Plan?.Picked) switch
            {
                ReportYours.LandingUnseen => EndWhy.LandingUnseen,
                ReportYours.TrackedBefore => EndWhy.TrackedBefore,
                ReportYours.SlewedDown => EndWhy.SlewedDown,
                ReportYours.Slewed => EndWhy.Slewed,
                ReportYours.LeftElsewhere => EndWhy.LeftElsewhere,
                ReportYours.LandedElsewhereFirst => EndWhy.LandedElsewhereFirst,
                ReportYours.Interrupted => EndWhy.Interrupted,
                ReportYours.Froze => EndWhy.Froze,
                ReportYours.TrackedLate => EndWhy.TrackedLate,
                ReportYours.TrackerGone => EndWhy.TrackerGone,
                _ => EndWhy.PlaceNotKnown,
            },
        };
    }

    private bool AsksReport(StoredFlight flight) => On.Tracker is not null && flight.State.Report is null or { Open: true };

    private EndQuestionView? EndQuestionOf(StoredFlight flight) => EndHeld() is not { } why ? null : new(why, AsksReport(flight), _endLater == flight.Id)
    {
        SendItAt = flight.State.EndAnswer?.At, Landed = flight.State.End?.Airport, Planned = Plan?.Picked?.Destination.Icao ?? flight.Start?.To,
        Tracker = On.Tracker is null ? null : TrackerName, Client = On.Online ? OnNetwork.Names.Client : null,
        Connected = !On.Online ? null : ClientHandling.Ours(_link, Plan?.Picked?.Callsign) ? true : OffNetwork.Knows(_link) ? false : null,
        CanDisconnect = ToDisconnectAtEnd(_link) is not null, DisconnectsFirst = MayDisconnectFirst(flight),
        DisconnectSaid = _client is { } client && client.FlightId == flight.Id && ClientHandling.Ours(_link, Plan?.Picked?.Callsign) ? client.NotDisconnected : null,
    };

    /// <summary>The pilot's answer. It opens, presses and sends nothing: with <see cref="EndSaid.SendIt"/> the report stays the pilot's to send.</summary>
    public CommandResult AnswerEnd(string id, EndSaid said, DateTimeOffset now)
    {
        if (_flight is not { } flight || flight.Id != id) return CommandResult.NoFlight;
        if (_rowsUnread) return CommandResult.StoreUnavailable;
        if (Plan is not { } plan) return CommandResult.AskClosed;
        SeeReport(flight, plan, now);
        if (EndAsked() is null || !AsksReport(flight)) return CommandResult.AskClosed;
        var parked = StaysOpen(flight);
        if (parked && !KeepPress() && !GoesWithPress) return CommandResult.StoreUnavailable;
        var state = flight.State;
        var was = (flight.Status, flight.EndedAt, state.End, state.Emergencies, state.Report, state.Ended);
        if (parked) Finish(flight, FlightStatus.Completed, ParkedAt(flight) ?? now, state.End);
        if (said == EndSaid.NoReport) Say(flight, ReportIs.None, SaidBy.Pilot, now);
        KeepAnswer(flight, said, now);
        KeepOnStand();
        _recorder.Touch();
        if (!_recorder.Flush(now))
        {
            (flight.Status, flight.EndedAt, state.End, state.Emergencies, state.Report, state.Ended) = was;
            state.EndAnswer = null;
            _recorder.Touch();
            return CommandResult.StoreUnavailable;
        }
        if (parked) EndParked(flight, now);
        if (said == EndSaid.NoReport)
        {
            _unsent.RemoveAll(r => r.FlightId == id);
            CloseReportAsk(plan, ReportIs.None, now);
        }
        KeepReport();
        return CommandResult.Ok;
    }

    private static void KeepAnswer(StoredFlight flight, EndSaid said, DateTimeOffset now)
    {
        flight.State.EndAnswer = new(said, now);
        if (said == EndSaid.NoReport && flight.State.End is { Final: false } end) flight.State.End = EndJudge.Confirmed(end);
    }

    /// <summary>Parked elsewhere and answered: from here on it is a finished flight on its stand.</summary>
    private void EndParked(StoredFlight flight, DateTimeOffset now)
    {
        // What stands in the sim since is another flight's.
        _loadedSinceEnd = _elsewhereNow;
        if (!_elsewhereNow)
        {
            SetAtc(flight, AtcAlong.End(flight.Atc, flight.EndedAt!.Value, AtcKeptAt(flight)));
            Network?.Parked(true, now);
        }
        _elsewhereNow = false;
        StopStarts(now);
        LogbookChanged(flight.Id);
        FlightCompleted(flight);
        Measure(flight, now);
        JudgeOnStand(now);
        _recorder.Flush(now);
    }

    /// <summary>"Later" is no answer: the question is folded, and all that waits for it goes on waiting.</summary>
    public CommandResult EndLater(string id)
    {
        if (_flight?.Id != id) return CommandResult.NoFlight;
        if (EndAsked() is null) return CommandResult.AskClosed;
        _endLater = id;
        return CommandResult.Ok;
    }

    private ClientHandling? ToDisconnectAtEnd(ClientState link) => (EndHeld() is not null || _flight?.State.Ended?.StayedAt is not null || (_parkedOff.At is not null && _parkedOff.FlightId == _flight?.Id)) && Connecting(onPress: true) is { } handling
        && handling.At(false) != ClientAt.Sent && ClientHandling.Ours(link, Plan?.Picked?.Callsign) ? handling : null;

    /// <summary>"Disconnect now" beside the question, which stays, beside the warning, or after "Stay connected". Saved before it goes out.</summary>
    public (CommandResult Result, ClientCommand? Command) DisconnectAtEnd(string id, DateTimeOffset now, TimeSpan at, ClientState link)
    {
        if (LeftStands && _left!.Value.FlightId == id && _parkedOff.At is not null && _parkedOff.FlightId == id && ClientHandling.Ours(link, _left.Value.Callsign))
        {
            _parkedOff.Reset();
            var left = SendLeft(now);
            _left = null;
            return (CommandResult.Ok, left);
        }
        if (_flight is not { } flight || flight.Id != id) return (CommandResult.NoFlight, null);
        if (ToDisconnectAtEnd(link) is not { } handling) return (CommandResult.AskClosed, null);
        var command = handling.DisconnectNow(at);
        _parkedOff.Reset();
        var kept = ClientUsed(flight, false, now);
        if (!kept) handling.NotRecorded(false);
        SayDisconnect(flight, now);
        return kept ? (CommandResult.Ok, command) : (CommandResult.StoreUnavailable, null);
    }
}
