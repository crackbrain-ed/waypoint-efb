using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>The session's side of "Disconnect after parking", with minutes set.</summary>
public sealed partial class FlightSession
{
    /// <summary>A connection that ends later than this after wayPoint asked may be the pilot's doing.</summary>
    private static readonly TimeSpan EndsWithin = TimeSpan.FromSeconds(30);

    private readonly ParkedDisconnect _parkedOff = new();
    /// <summary>A flight the pilot ended on the ground and that is no longer held, with its client still connected. A restart, a load and another flight forget it.</summary>
    private (string FlightId, string Callsign, FlightRoles? Roles, string Client, DateTimeOffset Since, DateTimeOffset? SentAt, DateTimeOffset? OffAt)? _left;
    /// <summary>The flight whose disconnect the time gave, until its answer: that one can still be taken back.</summary>
    private string? _timed;

    /// <summary>Zero: at the stand, after the countdown. Null: never by itself.</summary>
    private TimeSpan? DisconnectAfter => Its(ClientId).DisconnectAfter;

    private bool TimerOn => ConnectsForMe && DisconnectAfter > TimeSpan.Zero;

    /// <summary>The time parked is running, or waits for the report: the PC stays awake, and nothing reminds of a disconnect that comes.</summary>
    private bool ParkedCounts => _parkedOff.FlightId is not null;

    public bool IsTimed(string flightId) => _timed == flightId;

    private bool ParkedOff(Sim.SimSample? sample) => sample is not null && FlightPresence.ParkedEnginesOff(sample, _enginesRead);

    /// <summary>What was ended and let go still stands there: an aircraft that is only seen in the sim is no other flight yet.</summary>
    private bool LeftStands => _left is { SentAt: null } && _flight is null or { Start: null, Active: false };

    private bool HasEnded(StoredFlight flight) => RecordingOver(flight) ? !_loadedSinceEnd && !PageOnly(flight) && !(ReportOnly && !EndGoesOn) && !(EndGoesOn && _standUnseen)
        : StaysOpen(flight) && !_elsewhereNow;

    /// <summary>The flight whose time may run now, and whether it waits. Null: it begins anew.</summary>
    private (string FlightId, bool Waits)? ParkedNow(DateTimeOffset now, ClientState link)
    {
        if (!TimerOn || EmergencyOn || SeenGone || !(now - _lastSampleAt <= _rules.NoDataAfter) || !ParkedOff(LoadedSample(now))) return null;
        if (LeftStands) return ClientHandling.Ours(link, _left!.Value.Callsign) ? (_left.Value.FlightId, false) : null;
        if (_flight is not { } flight || !HasEnded(flight) || flight.State.Ended is { StayedAt: not null } or { TimerAt: not null }
            || Connecting(onPress: true) is not { DisconnectUsed: false } || Plan?.StateOf(AskId.Disconnect) is not (null or "open" or "seen")
            || !ClientHandling.Ours(link, Plan?.Picked?.Callsign)) return null;
        return (flight.Id, AwayOf(flight) is not null || Handled()?.SendsReport == true);
    }

    private (string FlightId, ClientCommand Command)? ParkedTurn(DateTimeOffset now, TimeSpan at, ClientState link)
    {
        if (_left is { SentAt: null } && !LeftStands) _left = null;
        var its = ParkedNow(now, link);
        if (!_parkedOff.Step(its?.FlightId, DisconnectAfter ?? default, its?.Waits == true, at, now)) return null;
        _timed = its!.Value.FlightId;
        if (LeftStands) return (_timed, SendLeft(now));
        var (flight, handling, was) = (_flight!, Connecting(onPress: true)!, _flight!.State.Ended);
        var command = handling.DisconnectNow(at);
        flight.State.Ended = (was ?? new(false)) with { TimerAt = now };
        // An earlier end of the connection is not this one's.
        if (flight.State.Client is { OffAt: not null } client) flight.State.Client = client with { OffAt = null };
        var kept = ClientUsed(flight, false, now);
        if (!kept)
        {
            handling.NotRecorded(false);
            (flight.State.Ended, _timed) = (was, null);
        }
        SayDisconnect(flight, now);
        return kept ? (flight.Id, command) : null;
    }

    /// <summary>The ask says what comes of a disconnect without a countdown. Where the question of the end stands, it does.</summary>
    private void SayDisconnect(StoredFlight flight, DateTimeOffset now)
    {
        if (!OnStand(flight) || EndHeld() is not null || Plan is not { } plan) return;
        plan.RaiseClient(false, now);
        plan.Client = ClientSaid(flight.Id);
    }

    private ClientCommand SendLeft(DateTimeOffset now)
    {
        var left = _left!.Value;
        (_flownOff, _stillConnected, _left) = ((left.FlightId, left.Callsign, left.Roles), null, left with { SentAt = now });
        return new(false);
    }

    /// <param name="stands">It ended on the ground, and nothing was loaded since.</param>
    private void LeaveConnected(string flightId, string callsign, FlightRoles? roles, string client, DateTimeOffset since, bool stands) =>
        (_stillConnected, _left) = (callsign, stands ? (flightId, callsign, roles, client, since, null, null) : null);

    /// <summary>Asked again until the command is out: what the time was counted for may be gone.</summary>
    private bool StillTimed(string flightId) => TimerOn && ParkedOff(_sample) && (_left?.FlightId == flightId
        || (_flight is { } flight && flight.Id == flightId && HasEnded(flight) && flight.State.Ended?.StayedAt is null));

    /// <summary>What wayPoint disconnected is its own only where the connection ended soon after, and until there is another one.</summary>
    private void SeeTimedOff(DateTimeOffset now)
    {
        var on = _link is ClientState.Connected;
        if (_left is { SentAt: { } sent } left)
        {
            if (left.OffAt is null ? now - sent > EndsWithin : on) _left = null;
            else if (_link is ClientState.Disconnected) _left = left with { OffAt = left.OffAt ?? now };
        }
        if (_flight is not { State: { Ended: { TimerAt: { } asked } end, Client.OffAt: { } off } } flight || (!on && off - asked <= EndsWithin)) return;
        flight.State.Ended = end with { TimerAt = null };
        _recorder.Touch();
    }

    /// <summary>What the time gave did not disconnect, or was not sent.</summary>
    private void TimerFailed(string flightId)
    {
        if (_timed != flightId) return;
        _timed = null;
        if (_left?.FlightId == flightId) _left = null;
        if (_flight is not { State.Ended: { TimerAt: not null } end } flight || flight.Id != flightId) return;
        flight.State.Ended = end with { TimerAt = null };
        _recorder.Touch();
    }

    /// <summary>"Stay connected": no disconnect by itself until the next Dispatch. In the file before the page is answered.</summary>
    public CommandResult StayConnected(string id, DateTimeOffset now)
    {
        var comes = _timed == id || (_parkedOff.FlightId == id && _parkedOff.At is not null);
        if (_left?.FlightId == id && comes)
        {
            _left = null;
            _parkedOff.Reset();
            return CommandResult.Ok;
        }
        if (_flight is not { } flight || flight.Id != id) return CommandResult.NoFlight;
        var was = flight.State.Ended;
        if (was?.StayedAt is not null) return CommandResult.Ok;
        if (!comes) return CommandResult.ClientOver;
        if (_rowsUnread) return CommandResult.StoreUnavailable;
        flight.State.Ended = (was ?? new(false)) with { StayedAt = now };
        _recorder.Touch();
        if (!_recorder.Flush(now))
        {
            flight.State.Ended = was;
            _recorder.Touch();
            return CommandResult.StoreUnavailable;
        }
        _parkedOff.Reset();
        return CommandResult.Ok;
    }

    private ParkedDisconnectView? ParkedDisconnectNow()
    {
        if (_left is { } left && _flight is null or { Start: null, Active: false })
            return left.SentAt is null ? Warned(left.FlightId, left.Client, left.Callsign, left.Since)
                : left.OffAt is { } ended ? new(left.FlightId, left.Client, left.Callsign) { DoneAt = ended } : null;
        if (_flight is not { } flight || !On.Online || Plan?.Picked?.Callsign?.ToUpperInvariant() is not { } callsign) return null;
        return flight.State is { Ended.TimerAt: not null, Client.OffAt: { } off }
            ? _link is ClientState.Connected ? null : new(flight.Id, OnNetwork.Names.Client, callsign) { DoneAt = off }
            : Warned(flight.Id, OnNetwork.Names.Client, callsign, flight.EndedAt ?? ParkedAt(flight));
    }

    /// <summary>Until the client says that it is off, or its time to say so is over.</summary>
    private bool ParkedGoes(DateTimeOffset now) => _left is { SentAt: { } sent } ? _link is not ClientState.Disconnected && now - sent < ClientHandling.EventLimit
        : _flight is { State: { Ended.TimerAt: not null } } && _client?.At(false) == ClientAt.Sent;

    private ParkedDisconnectView? Warned(string flightId, string client, string callsign, DateTimeOffset? since) =>
        _parkedOff is { At: { } at } counts && counts.FlightId == flightId ? new(flightId, client, callsign) { Since = since, At = at } : null;

    /// <summary>The disconnect may come before the question of the end is answered.</summary>
    private bool MayDisconnectFirst(StoredFlight flight) => TimerOn && On.Online && flight.State.Ended is not { StayedAt: not null }
        && (flight.State.Client?.DisconnectUsedAt is null || flight.State.Ended?.TimerAt is not null);
}
