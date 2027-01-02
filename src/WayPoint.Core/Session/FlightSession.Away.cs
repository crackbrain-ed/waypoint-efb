using WayPoint.Core.Insights;
using WayPoint.Core.Network;
using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Session;

/// <summary>A press in the bar of a time away.</summary>
public enum AwayPress { Leave, Now, Stay, Back, Connect, File, Keep, Cancel, End }

public sealed record AwayAtc(string Callsign, string Frequency);

/// <summary>Where a time away stands. The page has the words; a line that is there is the shipped one of the filing or of the client.</summary>
/// <param name="Offline">Off the network since <paramref name="Since"/>, as the header says it.</param>
/// <param name="Here">A controller online where the aircraft is.</param>
/// <param name="Online">Everybody online there, at the end; null when it can't be told.</param>
/// <param name="Observer">What the client is connected as, when that is not the flight.</param>
/// <param name="ByHand">The pilot files it themselves: their page can be opened again.</param>
/// <param name="Mine">The plan as it reads now, or as it was when the pilot left, beside <paramref name="Theirs"/>.</param>
public sealed record AwayView(string Step, DateTimeOffset Since, bool Offline, string Callsign, string? Type)
{
    public AwayAtc? Here { get; init; }
    public IReadOnlyList<AwayAtc>? Online { get; init; }
    public string? Observer { get; init; }
    public string? Squawk { get; init; }
    public string? Mine { get; init; }
    public string? Theirs { get; init; }
    public string? Line { get; init; }
    public string? Button { get; init; }
    /// <summary>wayPoint may not file: the pilot's own way is the one offered.</summary>
    public bool FileByHand { get; init; }
    public bool ByHand { get; init; }
    public bool NotSaved { get; init; }
    /// <summary>The connection ended without wayPoint's doing: the pilot is asked whether to reconnect.</summary>
    public bool Unasked { get; init; }
    /// <summary>The pilot stays off: one line, and the way back.</summary>
    public bool Quiet { get; init; }
    /// <summary>Nothing can be asked of the client, and <see cref="Why"/>.</summary>
    public bool NoPlugin { get; init; }
    public string? Why { get; init; }
    public bool SinceUnknown { get; init; }
    /// <summary>The plan beside the other one is the filing, not what the connection showed.</summary>
    public bool SeenFiled { get; init; }
    /// <summary>What Reconnect does when no plan is there: "first" (files before it connects), "files", "asks", "filed" (once already, not again) or "byHand". While it is looked for only "files".</summary>
    public string? IfGone { get; init; }
    /// <summary>Back, with the plan wayPoint filed on this return attached; before the connect, the plan is in the network's list.</summary>
    public bool Filed { get; init; }
    /// <summary>Back, with a plan on the pilot's own connection. Not after "Go on without it".</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Attached { get; init; }
    /// <summary>By when the pilot is needed again, about. Null while connected, and when it is not known.</summary>
    public AwayBackBy? BackBy { get; init; }
}

/// <summary>
/// "Step away": the pilot leaves the network in cruise and comes back. wayPoint disconnects and connects only on a press, each
/// once and each in the file first; after the connect it looks for the plan, and files again at most once. A connection that
/// ended by itself is the same with the pilot gone already: Reconnect is "I'm back", and Stay off leaves it.
/// </summary>
public sealed partial class FlightSession
{
    /// <summary>What of a time away is in memory only: a restart takes back no press, and repeats none.</summary>
    private sealed class AwayNow
    {
        public bool Asking, NotSaved;
        /// <summary>To be sent at the next look, once.</summary>
        public ClientCommand? Send;
        public DateTimeOffset? SentAt;
        /// <summary>The client did not do it, or there is no plugin: the pilot does it there.</summary>
        public bool Failed, ObserverEnded;
        /// <summary>The pilot said that the client's connection as another flight may end.</summary>
        public bool EndsOther;
        /// <summary>Connected since the return, as last seen: an end now is an end like any other.</summary>
        public bool On;
        public string? Reason;
        public DateTimeOffset? PressedAt, WaitsSince, AbsentSince, MissingSince;
        /// <summary>The list that showed a pilot who connected by hand, without the client's word, once the wait was over.</summary>
        public DateTimeOffset? ShownAt;
        public bool Missing, Anyway, Keep, File, Filing;
        public AwayStep? Stop;
        /// <summary>Since when the connect waits for the plan to be filed.</summary>
        public DateTimeOffset? First;
        /// <summary>Held: the filing stopped and the pilot was told. Ready: nothing waits for the plan any more.</summary>
        public bool Held, Listed, Ready;
        /// <summary>The controller and the connection <see cref="Stop"/> is about, so that the bar never names nobody.</summary>
        public AwayAtc? StopHere;
        public string? StopAs;
        public AwayPlan? Over;
        public AwayWatch? Watch;
    }

    private AwayNow _away = new();
    /// <summary>The end the pilot was asked about: a critical phase holds back the next one.</summary>
    private DateTimeOffset? _askShown;

    /// <summary>From "Step away" until the return is over.</summary>
    public bool IsAway => AwayOf(_flight) is not null;

    private static AwayRecord? AwayOf(StoredFlight? flight) => flight?.State.Away is { Over: false } away ? away : null;

    /// <summary>Written before what it stands for is done. False when it is not in the file: then nothing is done.</summary>
    private bool KeepAway(StoredFlight flight, AwayRecord? away, DateTimeOffset now)
    {
        if (_recorder.Store is ReopeningStore { IsOpen: false } || (_recorder.Failed && !_recorder.Flush(now))) return false;
        var was = flight.State.Away;
        flight.State.Away = away;
        _recorder.Touch();
        if (_recorder.Flush(now)) return true;
        flight.State.Away = was;
        return false;
    }

    /// <summary>What was seen, not pressed: saved when it can be.</summary>
    private void NoteAway(StoredFlight flight, AwayRecord? away)
    {
        flight.State.Away = away;
        _recorder.Touch();
    }

    /// <summary>
    /// The stretch flown off the network, noted where it is seen to begin and to end. It follows the record and decides nothing.
    /// A record keeps its <see cref="AwayRecord.GoneAt"/> across a restart, so no stretch is noted twice;
    /// one that began while wayPoint was closed is told by the connection, which is gone.
    /// </summary>
    private void NoteStretch(ClientState link, DateTimeOffset now)
    {
        if (_flight is not { Status: FlightStatus.Open or FlightStatus.Completed } flight) return;
        var (away, all) = (flight.State.Away, flight.State.Aways);
        var off = away is { Offline: true } && !_away.On;
        if (all is [.., { To: null } open])
        {
            if (off) return;
            // The record was taken back: on the stand, before the flight's connect was asked for.
            flight.State.Aways = away is null ? [.. all.SkipLast(1)] : [.. all.SkipLast(1), open with { To = End(open.From), ToShare = Share() }];
        }
        else if (off && away!.GoneAt is { } gone && all.All(s => s.From != gone))
            flight.State.Aways = [.. all, new(gone, null, Share(), null, away.SinceUnknown)];
        // Connected again since, and off once more after a restart: when it ended was not seen.
        else if (off && Dropped(link, now)) flight.State.Aways = [.. all, new(now, null, Share(), null, true)];
        else return;
        flight.Gaps = Gaps.WithAways(flight.Gaps, flight.State.Aways, flight.Stages);
        _recorder.Touch();

        // The answer that completes a flight can come long after it ended, with the aircraft somewhere else.
        DateTimeOffset End(DateTimeOffset from) => flight is { Status: FlightStatus.Completed, EndedAt: { } ended } && ended >= from ? ended : now;
        double? Share()
        {
            var sample = LoadedSample(now);
            var (lat, lon) = flight.Status == FlightStatus.Completed ? (flight.State.Detector.Latitude, flight.State.Detector.Longitude) : (sample?.Latitude, sample?.Longitude);
            return Plan?.Picked is { } plan ? PlanRoute.Share(plan, lat, lon) : null;
        }
    }

    /// <param name="before">The logon of the connection that ended: a later one is the new connection's, however soon it shows.</param>
    private bool FeedShows(string callsign, DateTimeOffset? since, DateTimeOffset now, DateTimeOffset? before = null) =>
        Network is { } n && n.OnlineNow(now) && callsign.Equals(n.NetworkCallsign, StringComparison.OrdinalIgnoreCase)
        && (since is not { } at || n.FeedAt - at >= AwayRule.FeedLag || AwayRule.IsNewer(n.OwnSince, before));

    private bool MayLeave(DateTimeOffset now) =>
        !_rowsUnread && FlownOnNetwork is { } flight && OnNetwork.MayStepAway && Plan?.Picked?.Callsign is { } callsign
        && AwayRule.CanLeave(StageAway, Online(callsign, null, now), flight.State.Away);

    /// <summary>The plugin's word where there is one, else the feed's.</summary>
    private bool Online(string callsign, DateTimeOffset? since, DateTimeOffset now, DateTimeOffset? before = null) =>
        OffNetwork.Knows(_link) ? ClientHandling.Ours(_link, callsign) : FeedShows(callsign, since, now, before);

    private AwayCover CoverNow(DateTimeOffset now) => AwayRule.Cover(AtcView(now));

    /// <summary>One press. Each moves the bar one step: pressed again, or on another device, it no longer applies.</summary>
    public CommandResult PressAway(string id, AwayPress press, DateTimeOffset now)
    {
        if (FlownOnNetwork is not { } flight || flight.Id != id) return CommandResult.NoFlight;
        var away = AwayOf(flight);
        var step = away is null ? (AwayStep?)null : AwayStepNow(flight, away, now);
        switch (press)
        {
            case AwayPress.Leave when !_away.Asking && MayLeave(now):
                if (CoverNow(now) == AwayCover.None) Leave(flight, now);
                else _away = new() { Asking = true };
                return CommandResult.Ok;
            case AwayPress.Now when _away.Asking && MayLeave(now):
                Leave(flight, now);
                return CommandResult.Ok;
            case AwayPress.Stay when _away.Asking:
                _away = new();
                return CommandResult.Ok;
            // Still connected: an end from here on is an end like any other.
            case AwayPress.Stay when step == AwayStep.LeaveByHand:
                return KeepAway(flight, null, now) ? Reset() : CommandResult.StoreUnavailable;
            case AwayPress.Stay when step == AwayStep.Away && away is { Unasked: true }:
                return StayOff();
            case AwayPress.Back when step == AwayStep.Away:
                if (away is { Unasked: true, Stayed: true }) NoteAway(flight, away with { Stayed = false });
                _away = new() { PressedAt = now, Stop = AwayStep.Checking, Watch = _away.Watch };
                return CommandResult.Ok;
            case AwayPress.Connect when step == AwayStep.Taken:
                (_away.Anyway, _away.Stop) = (true, AwayStep.Checking);
                // The press covers a connect that nothing else stops.
                return CommandResult.Ok;
            case AwayPress.Connect when step == AwayStep.ConnectedAs:
                (_away.EndsOther, _away.Stop) = (true, AwayStep.Checking);
                return CommandResult.Ok;
            // One press connects: what the last list shows still asks, and a list that is not there does not.
            case AwayPress.Connect when step == AwayStep.PlanNotFiled:
                (_away.Ready, _away.Stop) = (true, AwayStep.Checking);
                return CommandResult.Ok;
            case AwayPress.Connect when step is AwayStep.Coordinate or AwayStep.Observer or AwayStep.CantTellAtc:
                return Connect(flight, away!, now) ? CommandResult.Ok : CommandResult.StoreUnavailable;
            case AwayPress.Cancel when step is >= AwayStep.Checking and <= AwayStep.ConnectByHand && away is { Unasked: true }:
                return StayOff();
            case AwayPress.Cancel when step is >= AwayStep.Checking and < AwayStep.Connecting:
                _away = new() { Watch = _away.Watch };
                return CommandResult.Ok;
            // The next "I'm back" connects again. What was filed in this return stays the one filing.
            case AwayPress.Cancel when step is AwayStep.Connecting or AwayStep.ConnectByHand:
                // The client can't be told to forget a connect: it may still come, with nobody there.
                NoteAway(flight, away! with { BackAt = null, ConnectSentAt = null, Stayed = away.Stayed || _away.SentAt is not null });
                _away = new() { Watch = _away.Watch };
                _off = new();
                TellOff();
                return CommandResult.Ok;
            case AwayPress.Keep when step == AwayStep.PlanChanged:
                _away.Keep = true;
                return CommandResult.Ok;
            case AwayPress.End when step is >= AwayStep.LookingForPlan and < AwayStep.Back:
                NoteAway(flight, away! with { EndedAt = now });
                _away = new();
                return CommandResult.Ok;
            case AwayPress.File when away is { ByHand: false } && step is AwayStep.PlanChanged or AwayStep.PlanGone:
                (_away.File, _away.Over) = (true, step == AwayStep.PlanChanged ? AwayPlan.Of(Network?.OwnPlan) : null);
                return CommandResult.Ok;
            default: return CommandResult.AwayOver;
        }

        CommandResult Reset()
        {
            _away = new();
            return CommandResult.Ok;
        }

        // Nothing is sent, so a save that fails is no reason to forget it.
        CommandResult StayOff()
        {
            NoteAway(flight, away! with { BackAt = null, ConnectSentAt = null, Stayed = true, ConnectMayCome = away.ConnectMayCome || _away.SentAt is not null });
            _recorder.Flush(now);
            (_away, _off) = (new(), new());
            TellOff();
            return CommandResult.Ok;
        }
    }

    private AwayRecord NewAway(DateTimeOffset at, string? type, AwayPlan? seen, string? squawk, bool differed)
    {
        var picked = Plan!.Picked!;
        return new(at, picked.Callsign!.ToUpperInvariant(), (type ?? picked.AircraftIcao)?.ToUpperInvariant(),
            OnNetwork.Filing?.TextOf(picked)?.Selcal, squawk, seen, differed) { SeenSince = _logon.Now };
    }

    /// <summary>The connection ended by itself: the one record made without a press. It sends nothing.</summary>
    private void Unasked(StoredFlight flight)
    {
        if (_off.Since is not { } at || _rowsUnread || AwayOf(flight) is not null || Plan?.Picked?.Callsign is null) return;
        NoteAway(flight, UnaskedSince(at, _off.Assumed));
        _away = new();
    }

    /// <summary>What was read of the connection; the filing where no plan was read on it, as after a restart.</summary>
    private AwayRecord UnaskedSince(DateTimeOffset at, bool sinceUnknown)
    {
        var picked = Plan!.Picked!;
        var (seen, squawk, differed, _, gone) = _lastOnline ?? default;
        var filed = seen is null ? Network?.FiledFor(picked) : null;
        return NewAway(at, _lastType, seen ?? AwayPlan.Of(filed), squawk, differed || Differs(filed)) with
        {
            GoneAt = at, Unasked = true, SinceUnknown = sinceUnknown, SeenFiled = filed is not null, PlanId = picked.RequestId, PlanGone = gone,
        };
    }

    /// <summary>Another plan was picked: the record is about the one it replaced, and would hold back the new one's filing.</summary>
    private void Replan(StoredFlight flight)
    {
        if (AwayOf(flight) is not { Unasked: true, PlanId: { } of } away || Plan?.Picked is not { Callsign: not null } picked || picked.RequestId == of) return;
        (_lastOnline, _lastType, _away, _askShown) = (null, null, new(), null);
        if (AsksToConnect(flight))
        {
            NoteAway(flight, null);
            _off = new();
            TellOff();
        }
        else NoteAway(flight, UnaskedSince(away.GoneAt!.Value, away.SinceUnknown) with { Stayed = away.Stayed });
    }

    private void Leave(StoredFlight flight, DateTimeOffset now)
    {
        var online = Network?.OnlineNow(now) == true ? Network : null;
        var record = NewAway(now, (_link as ClientState.Connected)?.Type, AwayPlan.Of(online?.OwnPlan), online?.AssignedSquawk, Differs(online?.OwnPlan));
        if (!KeepAway(flight, record, now))
        {
            _away = new() { Asking = true, NotSaved = true };
            return;
        }
        var plugin = ClientHandling.Ours(_link, record.Callsign);
        _away = new() { Send = plugin ? new(false) : null, Failed = !plugin };
    }

    private bool Connect(StoredFlight flight, AwayRecord away, DateTimeOffset now)
    {
        if (!KeepAway(flight, away with { BackAt = now, ConnectSentAt = now, Stayed = false, Listed = _away.Listed }, now)) return false;
        var able = OffNetwork.Knows(_link) && FlightNetwork.IsCallsign(away.Callsign) && FlightNetwork.IsType(away.Type);
        _away = new()
        {
            Send = able ? new(true, away.Callsign, away.Type, PassSelcal ? away.Selcal : null) : null,
            Failed = !able, WaitsSince = now, EndsOther = _away.EndsOther, Watch = _away.Watch,
            // The form the pilot files on stays open.
            File = away.ByHand && _away.First is not null,
            Reason = OnNetwork.Names.LinkLine(_link) ?? (able ? null : FlightNetwork.IsCallsign(away.Callsign)
                ? "wayPoint doesn't know the aircraft type." : $"{OnNetwork.Names.Client} does not take this callsign."),
        };
        return true;
    }

    /// <summary>Once a second, with the client as it stands. Gives a command that a press has asked for, once.</summary>
    private ClientCommand? AwayTurn(ClientState link, DateTimeOffset now)
    {
        if (_flight is { Status: FlightStatus.Completed } landed && AwayOf(landed) is { } last)
        {
            NoteAway(landed, last with { EndedAt = now });
            _away = new();
            Alerts.DropAll(ToastKind.Away);
        }
        if (FlownOnNetwork is { } flown) Replan(flown);
        if (FlownOnNetwork is not { } flight || AwayOf(flight) is not { } away)
        {
            // Asked, and no longer connected or in cruise: there is nothing to leave any more.
            if (_away.Asking && !MayLeave(now) || FlownOnNetwork is null) _away = new();
            return null;
        }
        if (away.GoneAt is null) return Leaving(flight, away, link, now);
        if (away.BackAt is null && !Returned(flight, away, link, now)) return null;
        away = flight.State.Away!;
        if (Online(away, now)) (_away.On, _away.Send, _away.AbsentSince) = (true, null, null);
        // An end nobody asked for, once more: asked afresh, or let go where it would not be told.
        else if (away.Unasked && _away.On && Dropped(link, now))
        {
            var told = MayTellOff(now);
            NoteAway(flight, told ? away with { GoneAt = now, BackAt = null, ConnectSentAt = null, SinceUnknown = false, SeenSince = _logon.Now, PlanGone = GoneNow() } : null);
            (_away, _askShown) = (new(), null);
            return null;
        }
        // The connection ended before the plan was found: the pilot connects again, or stays away.
        else if (_away.On && Dropped(link, now))
        {
            NoteAway(flight, away = away with { GoneAt = now, SeenSince = _logon.Now, PlanGone = GoneNow() });
            _away = new() { Failed = true, Reason = OnNetwork.Names.LinkLine(link), Watch = _away.Watch };
        }
        if (_away.On)
        {
            Alerts.DropAll(ToastKind.Away);
            FollowPlan(flight, away, now);
            return null;
        }
        if (!away.Unasked) WatchAway(away, now);
        return ConnectTurn(link, now);

        bool GoneNow() => _away.Missing && away.FiledAt is null;
    }

    /// <summary>As the client says it; without its word, two feeds in a row.</summary>
    private bool Dropped(ClientState link, DateTimeOffset now)
    {
        if (OffNetwork.Knows(link)) return true;
        if (Network is not { } n || !n.Fresh(now) || n.OnlineNow(now)) return false;
        _away.AbsentSince ??= n.FeedAt;
        return n.FeedAt > _away.AbsentSince;
    }

    /// <summary>Nobody is at the controls: whoever is away is called at the first way down, not when it is sure to be the descent, and nobody is sent away then.</summary>
    private FlightStage? StageAway => _detector is { Leaving: true } ? FlightStage.Descent : _detector?.Stage;

    private void WatchAway(AwayRecord away, DateTimeOffset now) =>
        (_away.Watch ??= new(Alerts, away.LeftAt, now - away.GoneAt > TimeSpan.FromSeconds(5), OnNetwork.Names.Network))
            .Look(LoadedSample(now) is not null, TopOfDescentMinutes(now), AtcView(now), StageAway, now);

    private bool Online(AwayRecord away, DateTimeOffset now) => Online(away.Callsign, away.GoneAt, now, away.SeenSince);

    private ClientCommand? Leaving(StoredFlight flight, AwayRecord away, ClientState link, DateTimeOffset now)
    {
        if (_away.Send is { } command)
        {
            (_away.Send, _away.SentAt) = (null, now);
            return command;
        }
        var absent = Network is { } n && n.Fresh(now) && !n.OnlineNow(now) && n.FeedAt >= away.LeftAt;
        if (!absent) _away.AbsentSince = null;
        else _away.AbsentSince ??= Network!.FeedAt;
        if (link is ClientState.Disconnected || !OffNetwork.Knows(link) && _away.AbsentSince is { } first && Network!.FeedAt > first)
        {
            NoteAway(flight, away with { GoneAt = now });
            _away = new();
        }
        // Taken up after a restart: nothing is sent again.
        else if (_away.SentAt is not { } sent || now - sent >= ClientHandling.EventLimit) _away.Failed = true;
        return null;
    }

    /// <summary>True once the pilot is on the way back for good: connected by hand, or the connect asked for.</summary>
    private bool Returned(StoredFlight flight, AwayRecord away, ClientState link, DateTimeOffset now)
    {
        if (Online(away, now))
        {
            // Pressed again meanwhile: the pilot is there.
            var stayed = away.Stayed && _away.PressedAt is null;
            NoteAway(flight, away with { BackAt = now, Stayed = stayed && !away.Unasked, ConnectMayCome = false });
            // After "Stay off" alone it is the pilot who connected.
            if (stayed && (!away.Unasked || away.ConnectMayCome))
                Alerts.Raise(new($"late:{now.ToUnixTimeMilliseconds()}", ToastKind.OffNetwork, $"You are on {OnNetwork.Names.Network} again",
                    $"{OnNetwork.Names.Client} connected as {away.Callsign} after you chose {(away.Unasked ? "Stay off" : "Stay away")}.", now, Loud: true) { Connected = true });
            _away = new() { WaitsSince = now, Watch = _away.Watch };
            return true;
        }
        if (!away.Unasked) WatchAway(away, now);
        if (_away.PressedAt is not { } pressed || WaitsForPlan(flight, away, pressed, now)) return false;
        var atc = AtcView(now);
        // On the stand no controller is asked, as before the first connect of the flight.
        var cover = away.Unasked && BeforeOffBlocks(flight) ? AwayCover.None : AwayRule.Cover(atc);
        var told = _away is { Held: true, Ready: true };
        if (told && cover == AwayCover.CantTell) cover = AwayCover.None;
        var stop = AwayRule.BeforeConnect(told || Network?.ReadSince(pressed, now) == true, now - pressed,
            Network?.Use(away.Callsign, now) ?? CallsignUse.CantTell, _away.Anyway,
            link is ClientState.Connected { Type: not null } && !_away.EndsOther, link is ClientState.Connected { Type: null }, cover);
        (_away.StopHere, _away.StopAs) = (FirstHere(atc), (link as ClientState.Connected)?.Callsign);
        // Nothing in the way: the press connects. What once stopped it needs the pilot again, who may have gone.
        if (stop is null && _away.Stop == AwayStep.Checking)
        {
            if (Connect(flight, away, now)) return true;
            _away.NotSaved = true;
        }
        if (stop is null) (_away.PressedAt, _away.Stop) = (null, null);
        else _away.Stop = stop;
        return false;
    }

    /// <summary>As before the first connect of a flight: filed, seen in the network's list, then connected. True while the connect waits for that.</summary>
    private bool WaitsForPlan(StoredFlight flight, AwayRecord away, DateTimeOffset pressed, DateTimeOffset now)
    {
        if (_away.Ready) return false;
        var read = Network?.ReadSince(pressed, now) == true;
        if (_away.First is null)
        {
            if (_away.Stop != AwayStep.Checking || !read || !FilesFirst(away, pressed) || Network!.Use(away.Callsign, now) == CallsignUse.Taken && !_away.Anyway) return false;
            (_away.First, _filing) = (now, null);
            if (away.FiledAt is not null) Say(flight.Id, new(FilingAt.Pressed));
        }
        _away.Listed = read && Plan?.Picked is { } picked && Network!.Holds(picked, away.Callsign);
        if (_away.Listed && !_away.Held)
        {
            (_away.Ready, _away.First, _away.Stop) = (true, null, AwayStep.Checking);
            return false;
        }
        var stopped = _filing is { Step.Works: false } f && f.FlightId == flight.Id;
        if (!_away.Held && (stopped || now - (away.FiledAt ?? _away.First) >= ProofWait))
        {
            if (!stopped) Say(flight.Id, new(away.FiledAt is null ? FilingAt.NoAnswer : FilingAt.CantTell));
            _away.Held = true;
            NoteAway(flight, away with { NotFiled = true });
            if (NotFiledLine(away) is { } why) Alerts.Raise(new($"notfiled:{now.ToUnixTimeMilliseconds()}", ToastKind.NeedsYou, $"You are still off {OnNetwork.Names.Network}", why, now));
        }
        _away.Stop = _away.Held ? AwayStep.PlanNotFiled : AwayStep.FilingFirst;
        return true;
    }

    /// <summary>Not one that somebody changed, or that the pilot files: those are looked for first.</summary>
    private bool FilesFirst(AwayRecord away, DateTimeOffset at) => AwayRule.PlanFirst(away.SinceUnknown ? null : at - away.GoneAt, away.PlanGone)
        && away is { SeenDiffered: false, ByHand: false } && !NeverFiled(away) && !ActsHeld && CanFileAgain
        // Filed under this callsign, or not at all.
        && away.Callsign.Equals(Plan?.Picked?.Callsign, StringComparison.OrdinalIgnoreCase)
        && _link is not ClientState.Connected { Type: not null }
        && !(Network is { NetworkCallsign: { } on } n && (n.OwnPlan is not null || !on.Equals(away.Callsign, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Why the plan is not filed; null where nothing is known of it.</summary>
    private string? NotFiledLine(AwayRecord away) => _away.Listed ? "Your flight plan is filed now." : Plan?.Filing switch
    {
        null => null,
        { At: FilingAt.SignedOut } when away.FiledAt is null => Core.Words.SignedOut(OnNetwork.Names.Network, "files your plan"),
        { At: FilingAt.RobotCheck } when away.FiledAt is null => Core.Words.SecurityCheck(ClientNames.First(OnNetwork.Names.Network), "files your plan"),
        _ => Plan.FilingSays,
    };

    private static AwayAtc? FirstHere(AtcAheadView? atc) => atc?.Here.Select(h => new AwayAtc(h.Callsign, h.Frequency)).FirstOrDefault();

    private double? TopOfDescentMinutes(DateTimeOffset now) => PlaceOnRoute(now)?.TodMinutes;

    /// <summary>The command of the connect press, after the observer connection ended if there is one.</summary>
    private ClientCommand? ConnectTurn(ClientState link, DateTimeOffset now)
    {
        if (_away.Send is not { } command)
        {
            if (!_away.Failed && now - (_away.SentAt ?? _flight!.State.Away!.BackAt) >= ClientHandling.EventLimit)
                (_away.Failed, _away.Reason) = (true, _away.Reason ?? OnNetwork.Names.LinkLine(link) ?? OnNetwork.Names.NoEventLine);
            return null;
        }
        switch (link)
        {
            case ClientState.Connected c when !_away.ObserverEnded && (c.Type is null || _away.EndsOther):
                _away.ObserverEnded = true;
                return new(false);
            case ClientState.Disconnected:
                (_away.Send, _away.SentAt) = (null, now);
                return command;
            case ClientState.Connected when now - _away.WaitsSince < ClientHandling.EventLimit:
                return null;
            default:
                (_away.Send, _away.Failed, _away.Reason) = (null, true, OnNetwork.Names.LinkLine(link) ?? OnNetwork.Names.AnswerLine(ClientAnswer.Failed));
                return null;
        }
    }

    /// <summary>
    /// What a press asked of the client is not sent: the pilot does it there, and is told so at once. With the switch or the tick
    /// gone nothing can be asked any more; with them on, another plan took a connect back.
    /// </summary>
    private void AwayByHand() =>
        (_away.Send, _away.SentAt, _away.Failed, _away.Reason) = (null, null, true, ConnectsForMe ? OnNetwork.Names.StoppedLine : OnNetwork.Names.LinkLine(new ClientState.None()));

    private void FollowPlan(StoredFlight flight, AwayRecord away, DateTimeOffset now)
    {
        _away.WaitsSince ??= now;
        // Without the client's word the first list after the wait only shows who is there: a plan is missing from the next on.
        if (away.ConnectSentAt is null && !OffNetwork.Knows(_link) && FeedShows(away.Callsign, away.GoneAt, now)) _away.ShownAt ??= Network!.FeedAt;
        var missing = Waited(away, now) && Network!.OwnPlan is null && Network.FeedAt != _away.ShownAt;
        if (!missing) _away.MissingSince = null;
        else _away.MissingSince ??= Network!.FeedAt;
        _away.Missing = missing && Network!.FeedAt > _away.MissingSince;
        switch (AwayStepNow(flight, away, now))
        {
            case AwayStep.Back:
                NoteAway(flight, away with { EndedAt = now });
                _away = new();
                break;
            // Missing for good: the press covers filing it again, once.
            case AwayStep.Filing: _away.File |= away.FiledAt is null; break;
            // A plan came meanwhile, or wayPoint may not file any more.
            case not AwayStep.FilingUnknown when !away.ByHand: (_away.File, _away.Filing) = (false, false); break;
        }
    }

    /// <summary>The pilot's own entry, read since they came back.</summary>
    private bool PlanKnown(AwayRecord away, DateTimeOffset now) =>
        Network is { } n && n.ReadSince(away.BackAt!.Value, now) && FeedShows(away.Callsign, away.GoneAt, now, away.SeenSince);

    /// <summary>The same with the wait over. A plan can attach a moment after its connection shows: whatever files goes by this alone.</summary>
    private bool Waited(AwayRecord away, DateTimeOffset now) => PlanKnown(away with { SeenSince = null }, now);

    private AwayStep AwayStepNow(StoredFlight flight, AwayRecord away, DateTimeOffset now)
    {
        if (away.GoneAt is null) return _away.Failed ? AwayStep.LeaveByHand : AwayStep.Leaving;
        if (away.BackAt is not { } back) return _away.PressedAt is null ? AwayStep.Away : _away.Stop ?? AwayStep.Checking;
        if (!_away.On && !Online(away, now)) return _away.Failed ? AwayStep.ConnectByHand : AwayStep.Connecting;
        var lagOver = away.GoneAt.Value + AwayRule.FeedLag;
        var waits = _away.WaitsSince ?? back;
        return AwayRule.AfterConnect(new(PlanKnown(away, now), now - (waits > lagOver ? waits : lagOver) >= AwayRule.CheckLimit, AwayPlan.Of(Network?.OwnPlan),
            _away.Missing, Network?.Prefiled == true, away.Seen, away.SeenDiffered, _away.Keep, _away.File, away.ByHand, away.FiledOver ?? _away.Over,
            CanFileAgain, now - away.FiledAt, AskedFirst(away), away.Listed));
    }

    /// <summary>The pilot passed over the filing and none was seen: wayPoint does not make the first one unasked.</summary>
    private bool NeverFiled(AwayRecord away) => away.Seen is null && Plan?.StateOf(AskId.SubmitFiling) == "skipped";

    /// <summary>The pilot connected by themselves, or never had wayPoint file: no filing without a press.</summary>
    private bool AskedFirst(AwayRecord away) => away.NotFiled || away is { Unasked: true, ConnectSentAt: null } || NeverFiled(away);

    private string IfGone(AwayRecord away) => away.FiledAt is not null ? "filed" : away.ByHand || !CanFileAgain ? "byHand"
        : away.SeenDiffered || away.NotFiled || NeverFiled(away) ? "asks" : "files";

    /// <summary>What the client is connected as in this flight's place, or the network's data without its word; null for nobody.</summary>
    private string? OtherCallsign(AwayRecord away, DateTimeOffset now)
    {
        var other = OffNetwork.Knows(_link) ? _link is ClientState.Connected { Type: not null } c ? c.Callsign : null
            : Network?.OnlineNow(now) == true ? Network.NetworkCallsign : null;
        if (other is null || other.Equals(away.Callsign, StringComparison.OrdinalIgnoreCase)) return null;
        return FlightNetwork.IsCallsign(other) ? other : "another callsign";
    }

    /// <summary>Not when the client connected after "Stay away": nothing is filed for a pilot who is not there.</summary>
    private bool CanFileAgain => FilesForMe && (AwayOf(_flight) is not { Stayed: true } || _away.PressedAt is not null) && Plan?.Picked is { } picked && OnNetwork.Filing?.AddressOf(picked) is not null;

    /// <summary>The plugin's answer to a command of a time away. False when there is none.</summary>
    private bool AwayAnswered(bool connect, ClientAnswer answer)
    {
        if (AwayOf(_flight) is not { } away || _away.SentAt is null || connect != (away.BackAt is not null)) return false;
        // Asked to disconnect while not connected: that is what was wanted, and the client's state says it.
        if (answer is ClientAnswer.Taken || !connect && answer is ClientAnswer.NotConnected) return true;
        (_away.Failed, _away.Reason) = (true, OnNetwork.Names.AnswerLine(answer));
        return true;
    }

    /// <summary>This return's filing is wayPoint's to make or to prove.</summary>
    private AwayRecord? AwayFiling(string id) =>
        FlownOnNetwork is { } flight && flight.Id == id && AwayOf(flight) is { } away
            && (away.BackAt is null ? _away.First is not null : _away.File || away.FiledAt is not null) ? away : null;

    private FilingJob? AwayFilingDue(IFilingJobTold told, DateTimeOffset now)
    {
        if (_flight is not { } flight || !FilesForMe || AwayFiling(flight.Id) is not { FiledAt: null, ByHand: false } || Plan?.Picked is not { } picked
            || OnNetwork.Filing is not { } on) return null;
        if (_filing is { Step: { At: FilingAt.Limited, Until: { } until } } held && held.FlightId == flight.Id && _away.Filing && now >= until) _away.Filing = false;
        if (_away.Filing || _away.Ready) return null;
        // Asked for before the wait is over: it is made then. Without a list to wait for, the press is judged and says that it can't be read.
        if (Network?.Fresh(now) == true && (_away.First is null && Network.FeedAt - flight.State.Away!.GoneAt < AwayRule.FeedLag || Network.FeedAt < BackupShown))
        {
            _filing = null;
            return null;
        }
        _away.Filing = true;
        if (_away.First is not null && Network?.InTheWay(picked) is { } other) Say(flight.Id, new(other));
        else if (on.AddressOf(picked) is not { } address || on.TextIn(address) is not { } text) Say(flight.Id, new(FilingAt.NoText));
        else if (FilingText.AgainstPlan(text, picked) is { } d)
            Say(flight.Id, new(FilingAt.TextDiffers, d.CantCompare ? "?" + d.Field : d.Field, d.Planned, d.Filed));
        else
        {
            _filing = (flight.Id, new(FilingAt.Working));
            return new(flight.Id, picked.RequestId, address, text, false, told, FiledValues.From(text, picked)) { On = on };
        }
        return null;
    }

    /// <summary>The one press of this return, with everything judged again and in the file first.</summary>
    private FilingAt? WhyNoPressAgain(AwayRecord away, string planId, DateTimeOffset now)
    {
        if (away.BackAt is null)
            return Network?.Fresh(now) != true ? FilingAt.Unread
                : _away.Ready || _away.PressedAt is not { } pressed || Plan?.Picked is not { } picked || picked.RequestId != planId
                    || !FilesFirst(away, pressed) || Network.InTheWay(picked) is not null ? FilingAt.NoLongerFits : null;
        var plan = AwayPlan.Of(Network?.OwnPlan);
        if (!Waited(away, now)) return FilingAt.Unread;
        return Plan?.Picked?.RequestId != planId || away.ByHand || plan is not null && !(_away.Over is { } over && plan.Same(over)) || Network?.Prefiled == true
            ? FilingAt.NoLongerFits : null;
    }

    private bool MayFileAgain(AwayRecord away, string planId, DateTimeOffset now)
    {
        var flight = _flight!;
        if (away.FiledAt is not null) return false;
        if (WhyNoPressAgain(away, planId, now) is { } not) return Held(not);
        return KeepAway(flight, away with { FiledAt = now, FiledOver = _away.Over }, now) || Held(FilingAt.NotRecorded);

        bool Held(FilingAt why)
        {
            Say(flight.Id, new(why) { NotShown = why == FilingAt.Unread && away.BackAt is { } back && Network?.ReadSince(back, now) == true });
            return false;
        }
    }

    /// <summary>The form of this return's filing: wayPoint's window, or the page itself for the pilot to file on.</summary>
    private (CommandResult, Uri?, FilingJob?)? OpenAwayFiling(string id, bool site, IFilingJobTold told)
    {
        if (FlownOnNetwork is not { } flight || flight.Id != id || AwayOf(flight) is not { } away) return null;
        var step = AwayStepNow(flight, away, _clockNow);
        // While wayPoint looks for the plan there is nothing to file, unless the pilot is at it themselves.
        if (step is < AwayStep.LookingForPlan and not (AwayStep.FilingFirst or AwayStep.PlanNotFiled) or AwayStep.Back
            || !away.ByHand && step is AwayStep.LookingForPlan or AwayStep.PlanUnread or AwayStep.PlanWaits) return null;
        if (Plan?.Picked is not { } picked || OnNetwork.Filing is not { } on || on.AddressOf(picked) is not { } address) return (CommandResult.NoFilingLink, null, null);
        var pressed = away.FiledAt is not null;
        if (pressed) address = new UriBuilder(address) { Query = "" }.Uri;
        var noWindow = !FilesForMe || _filing is { } f && f.FlightId == id && f.Step.At == FilingAt.NoRuntime;
        if (site || noWindow || AwayFiling(id) is null)
        {
            if (!pressed) ByHand();
            return (CommandResult.Ok, address, null);
        }
        var going = _filing is { } h && h.FlightId == id && (h.Step.Works || h.Step.Waits);
        if (!pressed && going && on.TextIn(address) is { } text)
            return (CommandResult.Ok, null, new(id, picked.RequestId, address, text, false, told, FiledValues.From(text, picked)) { On = on });
        // Opened after a stop, the form is the pilot's to file.
        if (!pressed) ByHand();
        return (CommandResult.Ok, null, new(id, picked.RequestId, address, null, true, told) { On = on });

        void ByHand()
        {
            if (!away.ByHand) NoteAway(flight, away with { ByHand = true, FiledOver = _away.Over ?? AwayPlan.Of(Network?.OwnPlan) });
        }
    }

    /// <param name="quiet">A critical phase: an end shows only when it was shown before it.</param>
    private AwayView? AwayViewOf(StoredFlight flight, bool quiet, DateTimeOffset now)
    {
        if (FlownOnNetwork is null || _rowsUnread) return null;
        var atc = AtcView(now);
        var here = FirstHere(atc);
        if (_away.Asking) return new(Named(AwayStep.AskLeave), now, false, Plan?.Picked?.Callsign ?? "", null) { Here = here, NotSaved = _away.NotSaved };
        if (flight.State.Away is not { } away) return null;
        if (away.Unasked && _askShown != away.LeftAt)
        {
            if (quiet || away.Over) return null;
            _askShown = away.LeftAt;
        }
        if (away.EndedAt is { } ended)
            return now - ended >= AwayRule.BackShown ? null : new(Named(AwayStep.Back), ended, false, away.Callsign, away.Type)
            {
                Unasked = away.Unasked,
                Filed = away.FiledAt is not null && Network?.OwnPlan is not null, Attached = Network?.OwnPlan is not null,
                Squawk = away.Squawk,
                Online = atc is null || AwayRule.Cover(atc) == AwayCover.CantTell ? null : [.. atc.Here.Select(h => new AwayAtc(h.Callsign, h.Frequency))],
            };
        var step = AwayStepNow(flight, away, now);
        var planned = Plan?.Picked is { } p
            ? new AwayPlan(p.Origin.Icao, p.Destination.Icao, p.Alternate, p.InitialAltitudeFt?.ToString("0", System.Globalization.CultureInfo.InvariantCulture), p.AircraftIcao, p.Route) : null;
        var (mine, theirs) = step switch
        {
            AwayStep.PlanChanged => AwayPlan.Of(Network!.OwnPlan)!.Beside(away.Seen!),
            AwayStep.PlanGone when planned is not null => (away.Seen?.Beside(planned).Mine, (away.Seen ?? planned).Beside(planned).Theirs),
            _ => ((string?)null, (string?)null),
        };
        var offline = away.Offline && !_away.On && !Online(away, now);
        return new(Named(step), away.GoneAt ?? away.LeftAt, offline, away.Callsign, away.Type)
        {
            BackBy = !offline || BeforeOffBlocks(flight) ? null : AwayBackBy.Of(_heading.NotThere ? null : PlanFlown, LoadedSample(now), StageAway,
                flight.Stages.Any(s => s.Stage == FlightStage.Cruise), atc, _atcAt, now),
            Here = step is AwayStep.Coordinate or AwayStep.Observer ? _away.StopHere : here, Mine = mine, Theirs = theirs, NotSaved = _away.NotSaved,
            Observer = step is AwayStep.Observer or AwayStep.ConnectedAs ? FlightNetwork.IsCallsign(_away.StopAs) ? _away.StopAs : null
                : step is >= AwayStep.Away and < AwayStep.Connecting && away.Unasked ? OtherCallsign(away, now) : null,
            SeenFiled = away.SeenFiled, IfGone = away.Unasked && step == AwayStep.Away ? away.FiledAt is null && FilesFirst(away, now) ? "first" : IfGone(away) : step == AwayStep.LookingForPlan && !AskedFirst(away) && IfGone(away) == "files" ? "files" : null,
            Unasked = away.Unasked, Quiet = away is { Unasked: true, Stayed: true } && step == AwayStep.Away, SinceUnknown = away.SinceUnknown,
            NoPlugin = away.Unasked && !OffNetwork.Knows(_link),
            Why = !away.Unasked ? null : _link is ClientState.None ? $"wayPoint's plugin is not attached to {OnNetwork.Names.Client}." : OnNetwork.Names.LinkLine(_link),
            Line = step switch
            {
                AwayStep.ConnectByHand => _away.Reason,
                AwayStep.PlanNotFiled => NotFiledLine(away),
                AwayStep.Filing => Plan?.FilingSays,
                AwayStep.FilingFirst when away.FiledAt is not null => Plan?.FilingSays,
                _ => null,
            },
            Button = step is AwayStep.Filing || step is AwayStep.PlanNotFiled && !_away.Listed ? Plan?.FilingButton : null,
            Filed = step is AwayStep.PlanNotFiled && _away.Listed,
            FileByHand = !CanFileAgain, ByHand = away.ByHand,
        };
    }

    private static string Named(AwayStep step) => System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(step.ToString());
}
