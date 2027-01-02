using WayPoint.Core.Network;
using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Session;

/// <summary>The session's side of "Connect for me".</summary>
public sealed partial class FlightSession
{
    /// <summary>One flight's connect and disconnect. What was used is in the file; the rest is in memory only.</summary>
    private ClientHandling? _client;
    /// <summary>The client as the last turn saw it.</summary>
    private ClientState _link = new ClientState.None();
    /// <summary>The logon of whatever the client is or was connected as. It outlives a flight: the next one starts while the network still lists that connection.</summary>
    private OwnLogon _anyLogon = new();
    private (string Network, MemberId Id)? _anyLogonOf;

    /// <summary>The held flight's stored connect and disconnect.</summary>
    public ClientRecord? ClientRecordOf => _flight?.State.Client;

    /// <summary>"Connect for me" is on, and the pilot did not take the client's tick away in this flight: the pipe listens.</summary>
    public bool ConnectsForMe => Its(ClientId).On(SettingUse.Connect) && !ClientTakenOff;

    private bool TakenOff(string tool) => _flight?.State.TakenOff?.Contains(tool) == true;

    private bool ClientTakenOff => ClientId is { } client && TakenOff(client);

    /// <summary>The held flight's flying network and client.</summary>
    private FlightNetwork OnNetwork
    {
        get
        {
            if (_flight?.Start is null) return FlightNetwork.None;
            if (_flownOn?.On != On) _flownOn = (On, FlightNetwork.Of(_plugins, On));
            return _flownOn.Value.Network;
        }
    }

    private (FlightPlugins On, FlightNetwork Network)? _flownOn;

    /// <summary>Whom a command decided for this flight goes to; null when there is no such flight, or it has no client.</summary>
    public FlightRoles? RolesOf(string flightId) =>
        _flownOff is { } off && off.FlightId == flightId ? off.Roles : _flight?.Id == flightId ? OnNetwork.Roles : null;

    /// <summary>The held flight's connect and disconnect, or null while wayPoint is to make neither.</summary>
    /// <param name="onPress">The pilot's own disconnect, which a flight held for its report alone has too.</param>
    private ClientHandling? Connecting(bool onPress = false)
    {
        if (ActsHeld || _rowsUnread || (HeldForReport && !onPress) || !ConnectsForMe || _flight is not { } flight || PageOnly(flight) || Plan is not { } plan || plan.FlightId != flight.Id
            || !On.Online || OnNetwork.Roles is null) return null;
        // Off the network, with the pilot asked: no countdown beside that.
        if (flight.Status == FlightStatus.Open && AwayOf(flight) is { Unasked: true }) return null;
        if (_client?.FlightId != flight.Id)
        {
            var used = flight.State.Client;
            _client = new(flight.Id, used?.ConnectUsedAt is not null, used is { DisconnectUsedAt: not null } or { OffAt: not null }, OnNetwork.Names) { AskedOffBefore = used is { DisconnectUsedAt: not null, LeftOn: false, OffAt: null } };
        }
        return _client;
    }

    private ClientShown? ClientSaid(string flightId) => _client is { } h && h.FlightId == flightId && (ConnectsForMe || h is { Unfollowed: true, MayStillConnect: true })
        ? new(h.Counting, h.Words, h.HoldsDisconnect, h.Held, h.CanAgain) { ConnectAt = h.At(true), DisconnectAt = h.At(false), StoppedByPilot = h.StoppedByPilot } : null;

    /// <summary>The plan's callsign while another pilot is online with it, and wayPoint has not asked the client yet.</summary>
    private string? TakenCallsign(StoredFlight flight, PlanFlow plan, DateTimeOffset now) =>
        plan.Picked?.Callsign is { } callsign && Network?.Use(callsign, now) == CallsignUse.Taken && !ClientHandling.Ours(_link, callsign)
        && !(_client is { } h && h.FlightId == flight.Id && (h.ConnectUsed && !h.AsksAgain || h.Anyway)) ? callsign : null;

    /// <summary>The sim's word now, where a flight is loaded and not just being loaded.</summary>
    private SimSample? LoadedSample(DateTimeOffset now) =>
        StateAt(now) is SimState.Running or SimState.Paused && _sample is { } sample && _presence.IsUsable(sample) ? sample : null;

    /// <summary>The network lists the pilot by a connection that the client says has ended, or that ended before the present one.</summary>
    private bool OfBefore(NetworkFlow network) => OffNetwork.Knows(_link) && _anyLogon.IsOfBefore(network.OwnSince, network.FeedAt);

    private static bool AtOrigin(PlanSummary? plan, SimSample? sample) =>
        plan?.Origin is { Lat: { } lat, Lon: { } lon } && sample is { Latitude: { } y, Longitude: { } x }
        && Geo.DistanceNm(y, x, lat, lon) <= PlanFlow.AtOriginNm;

    private ClientFacts ClientFactsNow(StoredFlight flight, PlanFlow plan, DateTimeOffset now, bool screenSeen, ClientState link)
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
            Network?.OnlineNow(now) == true && !OfBefore(Network), StateAt(now) == SimState.Running, atOrigin, loaded && sample!.OnGround == true,
            flight is { Status: FlightStatus.Open } && !flight.State.MovedUnseen
                && !flight.Stages.Any(s => s.Stage is not (null or Stages.FlightStage.Prepare)),
            EndRuns(flight) && DisconnectAfter == TimeSpan.Zero && flight.State.Ended?.StayedAt is null,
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
    public (string FlightId, ClientCommand Command)? ClientTurn(DateTimeOffset now, TimeSpan at, bool screenSeen, ClientState link)
    {
        // The pipe closes a moment after the tick is gone: what it still says is not used.
        if (ClientTakenOff) link = new ClientState.None();
        var before = _link;
        (_link, _linkRead) = (link, true);
        SeeClientOff(before, now);
        SeeTimedOff(now);
        _anyLogon.Look(link is ClientState.Connected { Type: not null }, now);
        // The client closed ends the connection too.
        if (_stillConnected is { } still && (link is ClientState.None || Ended(link, still))) _stillConnected = null;
        if (_connectsYet is { } late && ClientHandling.Ours(link, late)) (_stillConnected, _connectsYet) = (late, null);
        FollowAtc(link, now);
        if ((ClientTakenOff || EmergencyOn) && _away.Send is not null) AwayByHand();
        var command = AwayTurn(link, now);
        if (_away is not { Held: true, Ready: false }) Alerts.DropAll(ToastKind.NeedsYou);
        NoteStretch(link, now);
        if (command is { } asked) return (_flight!.Id, asked);
        return HandlingTurn(now, at, screenSeen, link) ?? ParkedTurn(now, at, link);
    }

    private (string FlightId, ClientCommand Command)? HandlingTurn(DateTimeOffset now, TimeSpan at, bool screenSeen, ClientState link)
    {
        if (Connecting() is not { } handling || Plan is not { } plan || _flight is not { } flight)
        {
            // The switch went off: an ask raised for the countdown, or for what cut it, goes.
            if (_client is { } dropped)
            {
                dropped.Drop();
                if (dropped.FlightId == Plan?.FlightId) Plan.WithdrawClient(!dropped.ConnectUsed, !dropped.DisconnectUsed);
            }
            return null;
        }
        var facts = ClientFactsNow(flight, plan, now, screenSeen, link);
        var command = handling.Step(facts, at);
        ClientAsks(handling, plan, facts, now);
        if (command is null) return null;
        if (!ClientUsed(flight, command.Connect, now))
        {
            handling.NotRecorded(command.Connect);
            return null;
        }
        if (command.Connect && PassSelcal && OnNetwork.Filing is { } filing)
            command = command with { Selcal = filing.TextOf(plan.Picked)?.Selcal };
        return (flight.Id, command);
    }

    /// <summary>The asks follow the countdown: raised for it or for its stop, and gone with it when it is withdrawn.</summary>
    private void ClientAsks(ClientHandling handling, PlanFlow plan, ClientFacts facts, DateTimeOffset now)
    {
        plan.Client = ClientSaid(handling.FlightId);
        var connected = facts.Link is ClientState.Connected || facts.OnlineInFeed;
        if (handling.Counting is { } c) plan.RaiseClient(c.Connect, now);
        else if (handling.Held || handling.Waits) plan.RaiseClient(true, now);
        else if (handling.ConnectUsed && !connected && facts.BeforeOffBlocks) plan.RaiseClient(true, now);
        else plan.WithdrawClient(!handling.ConnectUsed, !handling.DisconnectUsed);
        if (handling.At(false) == ClientAt.NoEvent) plan.RaiseClient(false, now);
        Apply(handling.Disconnected ? plan.ClientDisconnected(now) : PlanEffects.None, now);
    }

    /// <summary>The plan a connect is decided on. Another one, or the same one read with other values, takes it back.</summary>
    public (string? Id, string? Callsign, string? Type) PlanNow => Plan?.Picked is { } p ? (p.RequestId, p.Callsign, p.AircraftIcao) : default;

    /// <summary>Asked once more just before a command goes out. Where it no longer holds, the step is the pilot's and its ask stays.</summary>
    /// <param name="of"><see cref="PlanNow"/> as the command was decided.</param>
    public bool StillSends(string flightId, bool connect, (string? Id, string? Callsign, string? Type) of, DateTimeOffset now)
    {
        if (StillWants(flightId, connect, of)) return true;
        NotSent(flightId, connect, now);
        return false;
    }

    /// <summary>A disconnect ends only with the switch or the tick, the one after parking with all that its time was counted for, and the one of "Close the apps" with a flight under way; a connect also with the flight, its plan, and the pilot's answer to its ask.</summary>
    public bool StillWants(string flightId, bool connect, (string? Id, string? Callsign, string? Type) of)
    {
        if (EmergencyOn || (connect && ActsHeld)) return false;
        if (!connect && _timed == flightId) return StillTimed(flightId);
        if (!connect && _tonight?.FlightId == flightId && OffBlocksUnfinished() != false) return false;
        if (!ConnectsForMe || !connect) return ConnectsForMe;
        if (_flight is not { Status: FlightStatus.Open } flight || flight.Id != flightId || PlanNow != of) return false;
        return AwayOf(flight) is { } away ? away.BackAt is not null : Plan?.StateOf(AskId.Connect) is null or "open";
    }

    /// <summary>A command that was decided did not go out, and will not.</summary>
    public void NotSent(string flightId, bool connect, DateTimeOffset now)
    {
        if (!connect) TimerFailed(flightId);
        if (!connect && _flownOff is { } off && off.FlightId == flightId) (_flownOff, _stillConnected) = (null, off.Callsign);
        else if (_flight is { } flight && flight.Id == flightId)
        {
            if (AwayOf(flight) is { } away)
            {
                // A return the pilot took back is over: there is nothing to do by hand.
                if (!connect || away.BackAt is not null) AwayByHand();
            }
            else if (_client?.FlightId == flightId)
            {
                _client.NotSent(connect);
                if (Plan?.FlightId == flightId) Plan.RaiseClient(connect, now);
            }
        }
    }

    private bool ClientUsed(StoredFlight flight, bool connect, DateTimeOffset now)
    {
        if (_recorder.Store is ReopeningStore { IsOpen: false } || (_recorder.Failed && !_recorder.Flush(now))) return false;
        return MarkClientUsed(flight, connect, now);
    }

    /// <summary>Marks the step used and saves; a save that fails stays queued.</summary>
    private bool MarkClientUsed(StoredFlight flight, bool connect, DateTimeOffset now, bool stopped = false)
    {
        var was = flight.State.Client ?? new(null, null);
        flight.State.Client = connect ? was with { ConnectUsedAt = now } : was with { DisconnectUsedAt = now, LeftOn = stopped };
        _recorder.Touch();
        return _recorder.Flush(now);
    }

    private static bool Ended(ClientState link, string callsign) => OffNetwork.Knows(link) && !ClientHandling.Ours(link, callsign);

    /// <summary>The finished flight's one disconnect, while it is unused and the client is still connected as that flight.</summary>
    private ClientHandling? ToDisconnect(ClientState link) =>
        _flight is { } flight && OnStand(flight)
        && Connecting() is { DisconnectUsed: false } handling && ClientHandling.Ours(link, Plan!.Picked?.Callsign) ? handling : null;

    /// <summary>"Fly on from here": Done, and with <paramref name="disconnect"/> (the page said so) the one disconnect, saved first.</summary>
    public (CommandResult Result, ClientCommand? Command) FlyOn(string id, bool disconnect, DateTimeOffset now, TimeSpan at, ClientState link)
    {
        if (_flight is not { } flight || !Finished || flight.Id != id) return (CommandResult.NotCompleted, null);
        ClientCommand? command = null;
        var callsign = Plan?.Picked?.Callsign?.ToUpperInvariant();
        (_flownOff, _stillConnected) = (null, null);
        if (disconnect && !EmergencyOn && ToDisconnect(link) is { } handling)
        {
            command = handling.DisconnectNow(at);
            if (!ClientUsed(flight, false, now))
            {
                handling.NotRecorded(false);
                (command, _stillConnected) = (null, callsign);
            }
            else _flownOff = (id, callsign!, OnNetwork.Roles);
        }
        JudgeOnStand(now);
        PutDown(flight, now);
        return (CommandResult.Ok, command);
    }

    public void ClientAnswered(string flightId, bool connect, ClientAnswer answer)
    {
        if (!connect && answer is not (ClientAnswer.Taken or ClientAnswer.NotConnected)) TimerFailed(flightId);
        else if (!connect && _timed == flightId) _timed = null;
        if (!connect && _flownOff is { } off && off.FlightId == flightId)
        {
            _flownOff = null;
            if (answer is not (ClientAnswer.Taken or ClientAnswer.NotConnected) && !Ended(_link, off.Callsign)) _stillConnected = off.Callsign;
        }
        if (_flight?.Id == flightId && AwayAnswered(connect, answer)) return;
        if (_client?.FlightId != flightId) return;
        _client.Answered(connect, answer);
        if (connect && !ConnectsForMe) _client.Unfollow();
    }

    /// <summary>"Connect anyway": the countdown starts although another pilot has the callsign. Not kept across a restart.</summary>
    public CommandResult ConnectAnyway(string id)
    {
        if (_flight?.Id != id || Connecting() is not { } handling || Plan is not { } plan || !handling.ConnectAnyway()) return CommandResult.ClientOver;
        plan.Client = ClientSaid(id);
        return CommandResult.Ok;
    }

    /// <summary>"Try again", after the client refused to connect.</summary>
    public CommandResult ConnectAgain(string id)
    {
        if (_flight?.Id != id || Connecting() is not { } handling || Plan is not { } plan || !handling.Again()) return CommandResult.ClientOver;
        plan.Client = ClientSaid(id);
        return CommandResult.Ok;
    }

    /// <summary>"Stop", for the countdown the page showed. It is final, and kept across a restart.</summary>
    public CommandResult StopClient(string id, int round, DateTimeOffset now)
    {
        if (_flight is not { } flight || flight.Id != id || Connecting() is not { } handling || Plan is not { } plan
            || handling.Counting is not { } counting || !handling.Stop(round)) return CommandResult.ClientOver;
        // Nothing is sent, so a save that fails is no reason to forget the stop: it is marked and saved when it can be.
        MarkClientUsed(flight, counting.Connect, now, stopped: true);
        // Raised already with the countdown: it stays, with the line that says what to do.
        plan.RaiseClient(counting.Connect, now);
        return CommandResult.Ok;
    }
}
