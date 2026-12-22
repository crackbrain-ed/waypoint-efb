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
    /// <summary>vPilot as the last turn saw it.</summary>
    private VPilotState _link = new VPilotState.None();

    /// <summary>The held flight's stored connect and disconnect.</summary>
    public VPilotRecord? VPilotRecordOf => _flight?.State.VPilot;

    /// <summary>"Connect vPilot for me" is on, and the pilot did not take vPilot's tick away in this flight: the pipe listens.</summary>
    public bool ConnectsForMe => Settings.ConnectForMe && !TakenOff(ToolId.VPilot);

    private bool TakenOff(ToolId tool) => _flight?.State.TakenOff?.Contains(Tools.Id(tool)) == true;

    /// <summary>The held flight's connect and disconnect, or null while wayPoint is to make neither.</summary>
    private VPilotHandling? Connecting()
    {
        if (_rowsUnread || ReportOnly || !ConnectsForMe || _flight is not { } flight || Plan is not { } plan || plan.FlightId != flight.Id
            || !Tools.Online(plan.Start.Scenario)) return null;
        // Off VATSIM, with the pilot asked: no countdown beside that.
        if (flight.Status == FlightStatus.Open && AwayOf(flight) is { Unasked: true }) return null;
        if (_vpilot?.FlightId != flight.Id)
            _vpilot = new(flight.Id, flight.State.VPilot?.ConnectUsedAt is not null, flight.State.VPilot?.DisconnectUsedAt is not null);
        return _vpilot;
    }

    private VPilotShown? VPilotSaid(string flightId) => ConnectsForMe && _vpilot is { } h && h.FlightId == flightId
        ? new(h.Counting, h.Words, h.HoldsDisconnect, h.Held, h.CanAgain) : null;

    /// <summary>The plan's callsign while another pilot is online with it, and wayPoint has not asked vPilot yet.</summary>
    private string? TakenCallsign(StoredFlight flight, PlanFlow plan, DateTimeOffset now) =>
        plan.Picked?.Callsign is { } callsign && Network?.Use(callsign, now) == CallsignUse.Taken && !VPilotHandling.Ours(_link, callsign)
        && !(_vpilot is { } h && h.FlightId == flight.Id && (h.ConnectUsed && !h.AsksAgain || h.Anyway)) ? callsign : null;

    /// <summary>The sim's word now, where a flight is loaded and not just being loaded.</summary>
    private SimSample? LoadedSample(DateTimeOffset now) =>
        StateAt(now) is SimState.Running or SimState.Paused && _sample is { } sample && _presence.IsUsable(sample) ? sample : null;

    private static bool AtOrigin(PlanSummary? plan, SimSample? sample) =>
        plan?.Origin is { Lat: { } lat, Lon: { } lon } && sample is { Latitude: { } y, Longitude: { } x }
        && Geo.DistanceNm(y, x, lat, lon) <= PlanFlow.AtOriginNm;

    private VPilotFacts VPilotFactsNow(StoredFlight flight, PlanFlow plan, DateTimeOffset now, bool screenSeen, VPilotState link)
    {
        var sample = LoadedSample(now);
        var loaded = sample is not null;
        var picked = plan.Picked;
        var atOrigin = AtOrigin(picked, sample);
        var filed = picked is null ? null : Network?.FiledFor(picked);
        var agrees = filed is not null && FilingComparison.Judge(picked!, filed).State == "matches"
            && (filed.Callsign is null || filed.Callsign.Equals(picked!.Callsign, StringComparison.OrdinalIgnoreCase));
        return new(
            ConnectsForMe, link, agrees, picked?.Callsign?.ToUpperInvariant(), picked?.AircraftIcao?.ToUpperInvariant(),
            Network?.OnlineNow(now) == true, StateAt(now) == SimState.Running, atOrigin, loaded && sample!.OnGround == true,
            flight is { Status: FlightStatus.Open } && !flight.State.MovedUnseen
                && !flight.Stages.Any(s => s.Stage is not (null or Stages.FlightStage.Prepare)),
            flight.Status == FlightStatus.Completed && flight.Id != _doneId,
            loaded && FlightPresence.ParkedEnginesOff(sample!, _enginesRead),
            screenSeen, plan.StateOf(AskId.Connect) is not (null or "open"), plan.StateOf(AskId.Disconnect) is not (null or "open"),
            Network?.Use(picked?.Callsign, now) ?? CallsignUse.CantTell)
        {
            SimPaused = StateAt(now) == SimState.Paused, LostSight = flight.State.MovedUnseen,
        };
    }

    /// <summary>
    /// Takes one look on the facts as they stand now, and gives at most one command. A command is given only once it is in
    /// the file.
    /// </summary>
    public (string FlightId, VPilotCommand Command)? VPilotTurn(DateTimeOffset now, TimeSpan at, bool screenSeen, VPilotState link)
    {
        // The pipe closes a moment after the tick is gone: what it still says is not used.
        if (TakenOff(ToolId.VPilot)) link = new VPilotState.None();
        _link = link;
        // vPilot closed ends the connection too.
        if (_stillConnected is { } still && (link is VPilotState.None || Ended(link, still))) _stillConnected = null;
        if (_connectsYet is { } late && VPilotHandling.Ours(link, late)) (_stillConnected, _connectsYet) = (late, null);
        FollowAtc(link, now);
        if (TakenOff(ToolId.VPilot) && _away.Send is not null) AwayByHand();
        if (AwayTurn(link, now) is { } asked) return (_flight!.Id, asked);
        if (Connecting() is not { } handling || Plan is not { } plan || _flight is not { } flight)
        {
            // The switch went off: an ask raised for the countdown, or for what cut it, goes.
            if (_vpilot is { } dropped)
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
        if (command.Connect && PassSelcal && FilingAddress.Parse(plan.Picked?.FilingLink) is { } filing)
            command = command with { Selcal = FilingText.Parse(filing)?.Selcal };
        return (flight.Id, command);
    }

    /// <summary>The asks follow the countdown: raised for it or for its stop, and gone with it when it is withdrawn.</summary>
    private void VPilotAsks(VPilotHandling handling, PlanFlow plan, VPilotFacts facts, DateTimeOffset now)
    {
        plan.VPilot = VPilotSaid(handling.FlightId);
        var connected = facts.Link is VPilotState.Connected || facts.OnlineInFeed;
        if (handling.Counting is { } c) plan.RaiseVPilot(c.Connect, now);
        else if (handling.Held || handling.Waits) plan.RaiseVPilot(true, now);
        else if (handling.ConnectUsed && !connected && facts.BeforeOffBlocks) plan.RaiseVPilot(true, now);
        else plan.WithdrawVPilot(!handling.ConnectUsed, !handling.DisconnectUsed);
        Apply(handling.Disconnected ? plan.VPilotDisconnected(now) : PlanEffects.None, now);
    }

    /// <summary>
    /// The pilot took these ticks away. During a flight that ends what vPilot's or Pegasus's step was doing, as the pilot's Stop
    /// does, and the steps are the pilot's for the rest of the flight: also after a restart, and with the tick back. Outside a
    /// flight it changes nothing here. Nothing is started or closed.
    /// </summary>
    public void TicksTaken(IReadOnlyList<ToolId> tools, DateTimeOffset now)
    {
        Plan?.TicksTaken(tools);
        if (_flight is not { Start: not null, Status: not FlightStatus.Incomplete } flight || flight.Id == _doneId) return;
        var taken = tools.Where(t => t is ToolId.VPilot or ToolId.Pegasus).Select(Tools.Id).Except(flight.State.TakenOff ?? []).ToList();
        if (taken.Count == 0) return;
        flight.State.TakenOff = [.. flight.State.TakenOff ?? [], .. taken];
        var plan = Plan?.FlightId == flight.Id ? Plan : null;
        if (tools.Contains(ToolId.VPilot) && _vpilot is { } vpilot && vpilot.FlightId == flight.Id && vpilot.GiveUp() is { } connect)
        {
            MarkVPilotUsed(flight, connect, now);
            plan?.RaiseVPilot(connect, now);
        }
        if (plan is not null) plan.VPilot = VPilotSaid(flight.Id);
        if (tools.Contains(ToolId.Pegasus) && _handling is { } pegasus && pegasus.FlightId == flight.Id) pegasus.GiveUp();
        // As for the pilot's Stop: a save that fails is no reason to forget it. It stays marked, and is saved when it can be.
        _recorder.Touch();
        _recorder.Flush(now);
    }

    /// <summary>Asked once more just before a command goes out. Where it no longer holds, the step is the pilot's and its ask stays.</summary>
    public bool StillSends(string flightId, bool connect, DateTimeOffset now)
    {
        if (ConnectsForMe) return true;
        if (!connect && _flownOff is { } off && off.FlightId == flightId) (_flownOff, _stillConnected) = (null, off.Callsign);
        else if (_flight is { } flight && flight.Id == flightId)
        {
            if (AwayOf(flight) is not null) AwayByHand();
            else if (_vpilot?.FlightId == flightId)
            {
                _vpilot.NotSent(connect);
                if (Plan?.FlightId == flightId) Plan.RaiseVPilot(connect, now);
            }
        }
        return false;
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

    private static bool Ended(VPilotState link, string callsign) => OffVatsim.Knows(link) && !VPilotHandling.Ours(link, callsign);

    /// <summary>The finished flight's one disconnect, while it is unused and vPilot is still connected as that flight.</summary>
    private VPilotHandling? ToDisconnect(VPilotState link) =>
        _flight is { Status: FlightStatus.Completed } flight && flight.Id != _doneId
        && Connecting() is { DisconnectUsed: false } handling && VPilotHandling.Ours(link, Plan!.Picked?.Callsign) ? handling : null;

    /// <summary>"Fly on from here": Done, and with <paramref name="disconnect"/> (the page said so) the one disconnect, saved first.</summary>
    public (CommandResult Result, VPilotCommand? Command) FlyOn(string id, bool disconnect, DateTimeOffset now, TimeSpan at, VPilotState link)
    {
        if (_flight is not { Status: FlightStatus.Completed } flight || flight.Id != id) return (CommandResult.NotCompleted, null);
        VPilotCommand? command = null;
        var callsign = Plan?.Picked?.Callsign?.ToUpperInvariant();
        (_flownOff, _stillConnected) = (null, null);
        if (disconnect && ToDisconnect(link) is { } handling)
        {
            command = handling.DisconnectNow(at);
            if (!VPilotUsed(flight, false, now))
            {
                handling.NotRecorded(false);
                (command, _stillConnected) = (null, callsign);
            }
            else _flownOff = (id, callsign!);
        }
        return (Done(id, now, without: true), command);
    }

    public void VPilotAnswered(string flightId, bool connect, VPilotAnswer answer)
    {
        if (!connect && _flownOff is { } off && off.FlightId == flightId)
        {
            _flownOff = null;
            if (answer is not (VPilotAnswer.Taken or VPilotAnswer.NotConnected) && !Ended(_link, off.Callsign)) _stillConnected = off.Callsign;
        }
        if (_flight?.Id == flightId && AwayAnswered(connect, answer)) return;
        if (_vpilot?.FlightId == flightId) _vpilot.Answered(connect, answer);
    }

    /// <summary>"Connect anyway": the countdown starts although another pilot has the callsign. Not kept across a restart.</summary>
    public CommandResult ConnectAnyway(string id)
    {
        if (_flight?.Id != id || Connecting() is not { } handling || Plan is not { } plan || !handling.ConnectAnyway()) return CommandResult.VPilotOver;
        plan.VPilot = VPilotSaid(id);
        return CommandResult.Ok;
    }

    /// <summary>"Try again", after vPilot refused to connect.</summary>
    public CommandResult ConnectAgain(string id)
    {
        if (_flight?.Id != id || Connecting() is not { } handling || Plan is not { } plan || !handling.Again()) return CommandResult.VPilotOver;
        plan.VPilot = VPilotSaid(id);
        return CommandResult.Ok;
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
