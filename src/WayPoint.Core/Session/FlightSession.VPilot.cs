using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.VPilot;

namespace WayPoint.Core.Session;

/// <summary>The session's side of "Connect vPilot for me".</summary>
public sealed partial class FlightSession
{
    /// <summary>One flight's connect and disconnect. What was used is in the file; the rest is in memory only.</summary>
    private VPilotHandling? _vpilot;

    /// <summary>The held flight's stored connect and disconnect.</summary>
    public VPilotRecord? VPilotRecordOf => _flight?.State.VPilot;

    /// <summary>"Connect vPilot for me" is on: the pipe listens.</summary>
    public bool ConnectsForMe => Settings.ConnectForMe;

    /// <summary>The held flight's connect and disconnect, or null while wayPoint is to make neither.</summary>
    private VPilotHandling? Connecting()
    {
        if (_rowsUnread || !Settings.ConnectForMe || _flight is not { } flight || Plan is not { } plan || plan.FlightId != flight.Id
            || !Tools.Online(plan.Start.Scenario)) return null;
        if (_vpilot?.FlightId != flight.Id)
            _vpilot = new(flight.Id, flight.State.VPilot?.ConnectUsedAt is not null, flight.State.VPilot?.DisconnectUsedAt is not null);
        return _vpilot;
    }

    private VPilotShown? VPilotSaid(string flightId) => Settings.ConnectForMe && _vpilot is { } h && h.FlightId == flightId
        ? new(h.Counting, h.Words, h.HoldsDisconnect) : null;

    private VPilotFacts VPilotFactsNow(StoredFlight flight, PlanFlow plan, DateTimeOffset now, bool screenSeen, VPilotState link)
    {
        var state = StateAt(now);
        var sample = state is SimState.Running or SimState.Paused ? _sample : null;
        var picked = plan.Picked;
        var loaded = sample is not null && _presence.IsUsable(sample) && !_presence.MainMenu;
        var atOrigin = loaded && picked?.Origin is { Lat: { } lat, Lon: { } lon } && sample is { Latitude: { } y, Longitude: { } x }
            && Geo.DistanceNm(y, x, lat, lon) <= PlanFlow.AtOriginNm;
        var filed = picked is null ? null : Network?.FiledFor(picked);
        var agrees = filed is not null && FilingComparison.Judge(picked!, filed).State == "matches"
            && (filed.Callsign is null || filed.Callsign.Equals(picked!.Callsign, StringComparison.OrdinalIgnoreCase));
        return new(
            Settings.ConnectForMe, link, agrees, picked?.Callsign?.ToUpperInvariant(), picked?.AircraftIcao?.ToUpperInvariant(),
            Network?.OnlineNow(now) == true, state == SimState.Running, atOrigin, loaded && sample!.OnGround == true,
            flight is { Status: FlightStatus.Open } && !flight.State.MovedUnseen
                && !flight.Stages.Any(s => s.Stage is not (null or Stages.FlightStage.Prepare)),
            flight.Status == FlightStatus.Completed && flight.Id != _doneId,
            loaded && FlightPresence.ParkedEnginesOff(sample!, _enginesRead),
            screenSeen, plan.StateOf(AskId.Connect) is not (null or "open"), plan.StateOf(AskId.Disconnect) is not (null or "open"));
    }

    /// <summary>
    /// Takes one look on the facts as they stand now, and gives at most one command. A command is given only once it is in
    /// the file.
    /// </summary>
    public (string FlightId, VPilotCommand Command)? VPilotTurn(DateTimeOffset now, TimeSpan at, bool screenSeen, VPilotState link)
    {
        if (Connecting() is not { } handling || Plan is not { } plan || _flight is not { } flight)
        {
            if (_vpilot is { Counting: not null } dropped)
            {
                dropped.Drop();
                if (dropped.FlightId == Plan?.FlightId) Plan.WithdrawVPilot(!dropped.ConnectUsed, !dropped.DisconnectUsed);
            }
            return null;
        }
        var facts = VPilotFactsNow(flight, plan, now, screenSeen, link);
        var command = handling.Step(facts, at);
        VPilotAsks(handling, plan, facts, now);
        if (command is null) return null;
        if (!VPilotUsed(flight, command.Connect, now))
        {
            handling.NotRecorded(command.Connect);
            return null;
        }
        return (flight.Id, command);
    }

    /// <summary>The asks follow the countdown: raised for it or for its stop, and gone with it when it is withdrawn.</summary>
    private void VPilotAsks(VPilotHandling handling, PlanFlow plan, VPilotFacts facts, DateTimeOffset now)
    {
        plan.VPilot = VPilotSaid(handling.FlightId);
        var connected = facts.Link is VPilotState.Connected || facts.OnlineInFeed;
        if (handling.Counting is { } c) plan.RaiseVPilot(c.Connect, now);
        else if (handling.ConnectUsed && !connected && facts.BeforeOffBlocks) plan.RaiseVPilot(true, now);
        else plan.WithdrawVPilot(!handling.ConnectUsed, !handling.DisconnectUsed);
        Apply(handling.Disconnected ? plan.VPilotDisconnected(now) : PlanEffects.None, now);
    }

    private bool VPilotUsed(StoredFlight flight, bool connect, DateTimeOffset now)
    {
        if (_recorder.Store is ReopeningStore { IsOpen: false } || (_recorder.Failed && !_recorder.Flush(now))) return false;
        return MarkVPilotUsed(flight, connect, now);
    }

    /// <summary>Marks the step used and saves; a save that fails stays queued.</summary>
    private bool MarkVPilotUsed(StoredFlight flight, bool connect, DateTimeOffset now)
    {
        var was = flight.State.VPilot ?? new(null, null);
        flight.State.VPilot = connect ? was with { ConnectUsedAt = now } : was with { DisconnectUsedAt = now };
        _recorder.Touch();
        return _recorder.Flush(now);
    }

    public void VPilotAnswered(string flightId, bool connect, VPilotAnswer answer)
    {
        if (_vpilot?.FlightId == flightId) _vpilot.Answered(connect, answer);
    }

    /// <summary>"Stop", for the countdown the page showed. It is final, and kept across a restart.</summary>
    public CommandResult StopVPilot(string id, int round, DateTimeOffset now)
    {
        if (_flight is not { } flight || flight.Id != id || Connecting() is not { } handling || Plan is not { } plan
            || handling.Counting is not { } counting || !handling.Stop(round)) return CommandResult.VPilotOver;
        // Nothing is sent, so a save that fails is no reason to forget the stop: it is marked and saved when it can be.
        MarkVPilotUsed(flight, counting.Connect, now);
        // Raised already with the countdown: it stays, with the line that says what to do.
        plan.RaiseVPilot(counting.Connect, now);
        return CommandResult.Ok;
    }
}
