using WayPoint.Core.Network;
using WayPoint.Core.Notifications;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.VPilot;

namespace WayPoint.Core.Session;

/// <summary>
/// What controllers send the pilot, the ATC online on the route, and a connection to VATSIM that ended in flight. All of it
/// in memory only.
/// </summary>
public sealed partial class FlightSession
{
    private static readonly TimeSpan OwnDisconnect = TimeSpan.FromSeconds(60);

    private readonly AtcMessages _messages = new();
    private OffVatsim _off = new();
    private string? _offAlert;
    /// <summary>When wayPoint last asked vPilot to disconnect.</summary>
    private DateTimeOffset? _askedOffAt;

    /// <summary>A connection is made with the SELCAL of the plan. Off until vPilot's form for it is proven.</summary>
    public bool PassSelcal { get; set; }

    /// <summary>What was told of the flight that is put away.</summary>
    private void ForgetTold()
    {
        Alerts.Clear();
        _messages.Clear();
        (_off, _offAlert) = (new(), null);
        (_atc, _atcWatch, _atcLookedAt) = (null, null, null);
        _away = new();
    }

    private AtcAheadView? _atc;
    private AtcWatch? _atcWatch;
    private DateTimeOffset? _atcLookedAt;

    /// <summary>With each feed, and as often between them: the aircraft moves on.</summary>
    private void LookAtAtc(DateTimeOffset now)
    {
        if (now - _atcLookedAt < VatsimPace.Round) return;
        _atcLookedAt = now;
        if (FlownOnVatsim is not { } flight || Network is not { } network || !network.Fresh(now)) return;
        var sectors = Sectors.Shipped();
        var sample = LoadedSample(now);
        var times = FlightFigures.Times(flight.Stages);
        var ahead = new AtcAhead(sectors, [.. network.Controllers.Select(sectors.Place).OfType<Station>()], Plan?.Picked,
            sample?.Latitude, sample?.Longitude, sample?.GroundSpeedKt, times.TakeOff is null);
        _atc = ahead.View;
        // Away has its own alerts: a station is not told twice.
        if (OffVatsimAway) _atcWatch = null;
        else (_atcWatch ??= new(Alerts)).Look(ahead, times.OffBlocks is not null || (sample is not null && FlightPresence.InAir(sample)), network.FeedAt!.Value, now);
    }

    /// <summary>On a time away, and not connected again: the plan may still be looked for after that.</summary>
    private bool OffVatsimAway => IsAway && !_away.On;

    /// <summary>Shown once the aircraft has moved.</summary>
    private AtcAheadView? AtcView(DateTimeOffset now) =>
        FlownOnVatsim is not { Active: true } ? null : Network?.Fresh(now) == true && _atc is { } atc ? atc : AtcAheadView.Unread;

    private StoredFlight? FlownOnVatsim =>
        _flight is { Status: FlightStatus.Open, Start: { } start } flight && Tools.Online(start.Scenario) && Settings.Vatsim is not null ? flight : null;

    private bool MayTellOff(DateTimeOffset now) =>
        FlownOnVatsim is { } flight && !OffVatsimAway && FlightFigures.Times(flight.Stages).OffBlocks is not null && !(now - _askedOffAt <= OwnDisconnect);

    /// <summary>False when there is no flight on VATSIM to show it on.</summary>
    public bool MessageArrived(AtcSaid said, DateTimeOffset now)
    {
        if (FlownOnVatsim is null) return false;
        var message = _messages.Add(said, now);
        var (title, body) = AtcMessages.Told(message);
        Alerts.Raise(new(MessageAlert(message.N), ToastKind.AtcMessage, title, body, now));
        PruneMessages(now);
        return true;
    }

    /// <summary>"Clear", on every device.</summary>
    public CommandResult ClearMessages(string id)
    {
        if (_flight?.Id != id) return CommandResult.NoFlight;
        _messages.Clear();
        Alerts.DropAll(ToastKind.AtcMessage);
        return CommandResult.Ok;
    }

    private static string MessageAlert(int n) => $"msg:{n}";

    private void PruneMessages(DateTimeOffset now)
    {
        foreach (var n in _messages.Prune(now)) Alerts.Drop(MessageAlert(n));
    }

    /// <summary>Once a second, with vPilot as it stands.</summary>
    private void FollowAtc(VPilotState link, DateTimeOffset now)
    {
        PruneMessages(now);
        if (FlownOnVatsim is null) _off = new();
        else _off.Look(link, Plan?.Picked?.Callsign, MayTellOff(now), now);
        TellOff();
    }

    private void FeedSeen(bool online, DateTimeOffset readAt, DateTimeOffset now)
    {
        if (FlownOnVatsim is null || OffVatsim.Knows(_link)) return;
        _off.Feed(online, readAt, MayTellOff(now));
        TellOff();
    }

    private void TellOff()
    {
        var id = _off.Since is { } at ? $"off:{at.ToUnixTimeMilliseconds()}" : null;
        if (id == _offAlert) return;
        if (_offAlert is { } was) Alerts.Drop(was);
        _offAlert = id;
        if (_off.Since is { } since)
            Alerts.Raise(new(id!, ToastKind.OffVatsim, "You are off VATSIM", $"The connection ended at {since.UtcDateTime:HH:mm}Z. wayPoint can't tell why.", since));
    }
}
