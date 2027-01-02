using WayPoint.Core.Network;
using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Session;

/// <summary>
/// What controllers send the pilot, the ATC online on the route, and a connection to the network that ended without wayPoint's
/// doing. In memory only, but for the record of that end, a time away nobody asked for (FlightSession.Away.cs), and the ATC along
/// the way (FlightSession.AtcAlong.cs).
/// </summary>
public sealed partial class FlightSession
{
    private readonly AtcMessages _messages = new();
    private readonly PilotMessages _pilots = new();
    private OffNetwork _off = new();
    private string? _offAlert;

    /// <summary>What the last feed with the pilot under the flight's callsign showed, and the type the client connected with.</summary>
    /// <remarks>Bare: the first of the lists in a row without a plan. Gone: a later one had none either.</remarks>
    private (AwayPlan? Plan, string? Squawk, bool Differed, DateTimeOffset? Bare, bool Gone)? _lastOnline;
    private string? _lastType;
    private OwnLogon _logon = new();
    /// <summary>The flight taken up from the file or resumed, until its connection was looked at once.</summary>
    private string? _takenUp;

    /// <summary>A connection is made with the SELCAL of the plan. Off until the client's form for it is proven.</summary>
    public bool PassSelcal { get; set; }

    /// <summary>What was told of the flight that is put away.</summary>
    private void ForgetTold()
    {
        Alerts.Clear();
        ForgetAltimeter();
        _messages.Clear();
        _pilots.Clear();
        (_off, _offAlert, _lastOnline, _lastType, _logon) = (new(), null, null, null, new());
        (_atc, _atcWatch, _atcLookedAt, _descentWatch) = (null, null, null, null);
        (_arrivalWatch, _atisStations, _standWatch) = (null, [], null);
        _away = new();
    }

    private AtcAheadView? _atc;
    /// <summary>When <see cref="_atc"/> was worked out.</summary>
    private DateTimeOffset? _atcAt;
    private AtcWatch? _atcWatch;
    private DateTimeOffset? _atcLookedAt;
    /// <summary>The plan <see cref="_atc"/> goes along.</summary>
    private string? _atcOf;

    /// <summary>With each feed, and as often between them: the aircraft moves on. At once when it goes somewhere else.</summary>
    private void LookAtAtc(DateTimeOffset now)
    {
        var due = !(now - _atcLookedAt < NetworkPace.Round);
        if (!due && _atcOf == PlanFlown?.RequestId) return;
        if (due) _atcLookedAt = now;
        if (FlownOnNetwork is not { } flight || Network is not { } network) return;
        if (due) KeepAtc(flight, network, now);
        if (_atcOf != PlanFlown?.RequestId) _atc = null;
        if (!network.Fresh(now)) return;
        _atcOf = PlanFlown?.RequestId;
        var sample = LoadedSample(now);
        var times = FlightFigures.Times(flight.Stages);
        var ahead = new AtcAhead(network.Atc, PlanFlown,
            sample?.Latitude, sample?.Longitude, sample?.GroundSpeedKt, times.TakeOff is null, network.Areas, AirportAt, sample?.SimRate, _figures?.TakeOffKt);
        // Without places the ATC ahead can't be told: the line says so, or is not there when the network never gives them.
        (_atc, _atcAt) = (network.Places == PlacesTold.Known ? ahead.View : null, now);
        if (network.Places == PlacesTold.CantTell) return;
        // Away has its own alerts: a station is not told twice. Nobody went away when the connection ended by itself.
        if (OffNetworkAway && AwayOf(flight) is { Unasked: false }) _atcWatch = null;
        else (_atcWatch ??= new(Alerts)).Look(ahead, times.OffBlocks is not null || (sample is not null && FlightPresence.InAir(sample)), network.FeedAt!.Value, now, network.FreshFor, RaisesNothing(now));
    }

    /// <summary>By the shipped file. One placed at exactly 0, 0 has a placeholder, not a place.</summary>
    private (double Lat, double Lon)? AirportAt(string icao) =>
        Directory?.Find(icao) is { Lat: { } lat, Lon: { } lon } && !(lat == 0 && lon == 0) ? (lat, lon) : null;

    /// <summary>On a time away, and not connected again: the plan may still be looked for after that.</summary>
    private bool OffNetworkAway => IsAway && !_away.On;

    /// <summary>Shown once the aircraft has moved.</summary>
    private AtcAheadView? AtcView(DateTimeOffset now) =>
        FlownOnNetwork is not { Active: true } ? null : Network is not { } network ? AtcAheadView.Unread(OnNetwork.Names.Network)
            : network.Places == PlacesTold.NotGiven ? null : !network.Fresh(now) ? AtcAheadView.Unread(OnNetwork.Names.Network)
            : _atc ?? AtcAheadView.WithoutPlaces(OnNetwork.Names.Network);

    private StoredFlight? FlownOnNetwork =>
        _flight is { Status: FlightStatus.Open, Start: not null } flight && Member is not null ? flight : null;

    private static bool BeforeOffBlocks(StoredFlight flight) => flight.Stages.All(s => s.Stage is null or FlightStage.Prepare);

    private static bool HasLanded(StoredFlight flight) => flight.Stages.Any(s => s.Stage == FlightStage.TaxiIn);

    /// <summary>On the stand the filing or the connect is still to be asked for: those asks are the way then.</summary>
    private bool AsksToConnect(StoredFlight flight) => BeforeOffBlocks(flight)
        && (Plan?.StateOf(AskId.SubmitFiling) is null or "open" || Plan.StateOf(AskId.Connect) == "open");

    /// <summary>After landing only while the aircraft is seen moving: parked, the pilot disconnects.</summary>
    private bool MayTellOff(DateTimeOffset now) =>
        FlownOnNetwork is { } flight && !OffNetworkAway && !AsksToConnect(flight)
        && (!HasLanded(flight) || LoadedSample(now)?.GroundSpeedKt >= 1);

    /// <summary>False when there is no flight on the network to show it on, or no controller sent it. A SELCAL has no kind of sender.</summary>
    public bool MessageArrived(AtcSaid said, DateTimeOffset now)
    {
        if (said.Kind == MessageKind.Pilot)
        {
            if (FlownOnNetwork is null || !TellsPilots || !_pilots.Add(said, now)) return false;
            TellPilots(now);
            return true;
        }
        if (FlownOnNetwork is null || (said.Kind != MessageKind.Selcal && !OnNetwork.Calls(said.From))) return false;
        var message = _messages.Add(said, now);
        var (title, body) = AtcMessages.Told(message);
        Alerts.Raise(new(MessageAlert(message.N), ToastKind.AtcMessage, title, body, now, Loud: true));
        PruneMessages(now);
        return true;
    }

    /// <summary>A PIN is set and no screen is unlocked.</summary>
    public Func<bool> Locked { get; set; } = () => false;

    private bool TellsPilots => (Settings.Notifications ?? new()).PilotMessages;

    /// <summary>In a critical phase and an emergency none is raised: it stays among those that wait, and is told after it.</summary>
    private void TellPilots(DateTimeOffset now)
    {
        if (!TellsPilots)
        {
            _pilots.Clear();
            Alerts.DropAll(ToastKind.PilotMessage);
            return;
        }
        var locked = Locked();
        foreach (var id in _pilots.Prune(now, locked)) Alerts.Drop(id);
        if (RaisesNothing(now) || _pilots.Next(now, locked) is not { } next) return;
        if (next.Before is { } before) Alerts.Drop(before);
        Alerts.Raise(new(next.Id, ToastKind.PilotMessage, next.Title, next.Body, next.At));
    }

    /// <summary>"Clear", on every device.</summary>
    public CommandResult ClearMessages(string id)
    {
        if (_flight?.Id != id) return CommandResult.NoFlight;
        _messages.Clear();
        Alerts.DropAll(ToastKind.AtcMessage);
        Alerts.DropAll(ToastKind.PilotMessage);
        return CommandResult.Ok;
    }

    private static string MessageAlert(int n) => $"msg:{n}";

    private void PruneMessages(DateTimeOffset now)
    {
        foreach (var n in _messages.Prune(now)) Alerts.Drop(MessageAlert(n));
    }

    /// <summary>Once a second, with the client as it stands.</summary>
    private void FollowAtc(ClientState link, DateTimeOffset now)
    {
        PruneMessages(now);
        TellPilots(now);
        if (FlownOnNetwork is not { } flight) (_off, _logon) = (new(), new());
        else
        {
            TakeUp(flight);
            var ours = ClientHandling.Ours(link, Plan?.Picked?.Callsign);
            _logon.Look(ours, now);
            if (ours) _lastType = ((ClientState.Connected)link).Type;
            _off.Look(link, Plan?.Picked?.Callsign, MayTellOff(now), now);
            Unasked(flight);
        }
        TellOff();
    }

    /// <summary>
    /// Once after a restart or an interruption, before a feed changes the file's rows: a connection that ended meanwhile is
    /// an end too.
    /// </summary>
    private void TakeUp(StoredFlight flight)
    {
        if (_takenUp != flight.Id || _rowsUnread) return;
        _takenUp = null;
        // Whether that connection still stands was not seen: the next one can't be told from it by the logon.
        if (AwayOf(flight) is { BackAt: not null } back) NoteAway(flight, back with { SeenSince = null });
        if (AwayOf(flight) is null && !HasLanded(flight) && !NetworkFlow.Ended(flight.External)
            && NetworkFlow.ConnectedAs(flight.External) is { } callsign && callsign.Equals(Plan?.Picked?.Callsign, StringComparison.OrdinalIgnoreCase)) _off.Assume();
    }

    private void FeedSeen(bool online, DateTimeOffset readAt, DateTimeOffset now)
    {
        if (FlownOnNetwork is not { } flight) return;
        var before = _logon.Now;
        var ours = online && Plan?.Picked is { Callsign: { } callsign } && callsign.Equals(Network!.NetworkCallsign, StringComparison.OrdinalIgnoreCase);
        if (ours)
        {
            var bare = Network!.OwnPlan is null ? _lastOnline?.Bare ?? readAt : (DateTimeOffset?)null;
            _lastOnline = (AwayPlan.Of(Network.OwnPlan), Network.AssignedSquawk, Differs(Network.OwnPlan), bare, readAt > bare);
            _logon.Read(Network.OwnSince, readAt);
        }
        if (OffNetwork.Knows(_link)) return;
        // On the stand another callsign is the flight before: its end is no end of this one.
        if (online && !ours && BeforeOffBlocks(flight)) return;
        _off.Feed(online, readAt, MayTellOff(now), online && AwayRule.IsNewer(Network!.OwnSince, before));
        Unasked(flight);
        TellOff();
    }

    private bool Differs(Filing? seen) => seen is not null && Plan?.Picked is { } picked && FilingComparison.Judge(picked, seen).State == "differs";

    private void TellOff()
    {
        var id = _off.Since is { } at ? $"off:{at.ToUnixTimeMilliseconds()}" : null;
        if (id == _offAlert) return;
        if (_offAlert is { } was) Alerts.Drop(was);
        _offAlert = id;
        if (_off.Since is not { } since) return;
        var body = _off.Assumed ? "It ended while wayPoint was not watching." : $"The connection ended at {since.UtcDateTime:HH:mm}Z. Not known why.";
        Alerts.Raise(new(id!, ToastKind.OffNetwork, $"You are off {OnNetwork.Names.Network}",
            $"{body} {(AwayOf(_flight) is { Unasked: true } ? "Reconnect or stay off on the flight page." : $"Look in {OnNetwork.Names.Client} and connect again.")}", since));
    }
}
