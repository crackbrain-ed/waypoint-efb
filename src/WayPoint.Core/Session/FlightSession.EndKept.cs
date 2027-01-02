using WayPoint.Core.Closing;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Session;

/// <summary>The end of a flight, kept step by step, so that a restart makes the next one and repeats none.</summary>
public sealed partial class FlightSession
{
    /// <summary>A flight finished longer ago than this is another evening's: its end does not go on.</summary>
    private static readonly TimeSpan EndGoesOnFor = TimeSpan.FromHours(2);
    /// <summary>Later than this after MSFS closed, what runs may have been started for something else.</summary>
    private static readonly TimeSpan ClosingGoesOnFor = TimeSpan.FromMinutes(30);

    /// <summary>The finished flight taken up from the file whose end goes on, and when.</summary>
    private (string FlightId, DateTimeOffset At)? _goesOn;
    /// <summary>No reading has yet said whether its aircraft still stands there.</summary>
    private bool _standUnseen;
    private bool _appsTaken, _openTaken, _runsTaken;
    /// <summary>The network client was asked how it stands in this run.</summary>
    private bool _linkRead;

    /// <summary>A PC clock set back makes an age negative: beyond a small correction nobody knows how old it is.</summary>
    private static bool Within(TimeSpan age, TimeSpan limit) => age >= -TimeSpan.FromMinutes(5) && age <= limit;

    private bool EndGoesOn => _goesOn is { } its && its.FlightId == _flight?.Id;

    /// <summary>Taken up for its report, and nothing else of it goes on: not yet, or not at all.</summary>
    private bool HeldForReport => ReportOnly && (!EndGoesOn || OpenReport() is not null);

    /// <summary>When wayPoint started again, while a step of the end is still to come.</summary>
    private DateTimeOffset? StartedAgainAt(StoredFlight flight) => EndGoesOn && flight.Id != _doneId && !IsOver(flight) && (OpenReport() is not null || flight.State.Ended?.Apps is { Is: AppsAt.Open }
        || (flight.State.Ended?.StayedAt is null && ClientLeft(flight) && (!_linkRead || NetworkClient.ClientHandling.Ours(_link, Plan?.Picked?.Callsign)))) ? _goesOn!.Value.At : null;

    private void KeepOnStand()
    {
        // MSFS may have closed before the pilot ended the flight: then what became of the programs is kept already.
        if (_rowsUnread || ReportOnly || _flight is not { State.Ended: not { OnStand: true } } flight || !OnStand(flight)) return;
        flight.State.Ended = (flight.State.Ended ?? new(true)) with { OnStand = true };
        _recorder.Touch();
    }

    /// <summary>The pilot put it away, or another flight begins.</summary>
    /// <param name="another">Then what is not closed stays open, as in the round that goes with it.</param>
    private void LeaveStand(DateTimeOffset now, bool another = false)
    {
        if (_flight is not { State.Ended: { } end } flight || !RecordingOver(flight)) return;
        if (another && end.Apps is { Is: AppsAt.Open } apps) end = end with { Apps = apps with { Is = AppsAt.KeptOpen, At = now } };
        end = end with { OnStand = false };
        if (end == flight.State.Ended) return;
        flight.State.Ended = end;
        _recorder.Touch();
    }

    /// <summary>So that the time of the last save says until when wayPoint was there.</summary>
    private void StampStand(DateTimeOffset now)
    {
        if (_flight is { State.Ended.OnStand: true } flight && OnStand(flight) && flight.LastSavedAt != now) _recorder.Touch();
    }

    /// <summary>What the round of closing says of the flight that ended before it.</summary>
    private void KeepApps(ClosingKept? said, DateTimeOffset now)
    {
        if (said is null || _rowsUnread || _flight is not { } flight || (PageOnly(flight) && !EndGoesOn) || !(RecordingOver(flight) || StaysOpen(flight))) return;
        var was = flight.State.Ended?.Apps;
        if (said.Is == was?.Is && (was is null || (was.Asked.SequenceEqual(said.Asked) && (was.Left ?? []).SequenceEqual(said.Left)))) return;
        flight.State.Ended = (flight.State.Ended ?? new(false)) with { Apps = said.Is is { } state ? new(state, was?.Is == state ? was.At : now, said.Asked) { Left = said.Left.Count > 0 ? said.Left : null } : null };
        _recorder.Touch();
        _recorder.Flush(now, stamp: false);
    }

    /// <summary>Given once, after a start: the programs already asked to close in a round that was cut. Null: there is none to go on with.</summary>
    public IReadOnlyList<string>? TakeAppsLeft(DateTimeOffset now)
    {
        if (_appsTaken || _recorder.Store is ReopeningStore { IsOpen: false }) return null;
        _appsTaken = true;
        return _flight is { State.Ended: { } end } flight && (EndGoesOn || StaysOpen(flight)) && ClosingLeft(end, now) ? end.Apps!.Asked : null;
    }

    /// <summary>Given once, after a start: what was still open of a flight that was put away.</summary>
    public IReadOnlyList<LeftKept>? TakeAppsOpen(DateTimeOffset now)
    {
        if (_openTaken || _recorder.Store is ReopeningStore { IsOpen: false }) return null;
        _openTaken = true;
        return _flight is { State.Ended: { } end } && EndGoesOn && OpenLeft(end, now) ? end.Apps!.Left : null;
    }

    /// <summary>Given once, after a start: the apps to close once MSFS has closed. Who uses one looks first whether it still is that run.</summary>
    public IReadOnlyList<RunKept> TakeRuns()
    {
        if (_runsTaken || _recorder.Store is ReopeningStore { IsOpen: false }) return [];
        _runsTaken = true;
        return EndGoesOn ? _flight?.State.Ended?.Runs ?? [] : [];
    }

    /// <summary>What is to be closed after this flight and still runs.</summary>
    public void KeepRuns(IReadOnlyList<RunKept> runs, DateTimeOffset now)
    {
        // Those of the run before are read first.
        if (!_runsTaken || _rowsUnread || _flight is not { } flight || (PageOnly(flight) && !EndGoesOn) || !RecordingOver(flight) || (flight.State.Ended?.Runs ?? []).SequenceEqual(runs)) return;
        flight.State.Ended = (flight.State.Ended ?? new(false)) with { Runs = runs.Count > 0 ? runs : null };
        _recorder.Touch();
        _recorder.Flush(now, stamp: false);
    }

    private static bool OpenLeft(EndKept end, DateTimeOffset now) =>
        end is { OnStand: false } or { OverAt: not null } && end.Apps is { Is: AppsAt.Closed, Left.Count: > 0 } apps && Within(now - apps.At, EndGoesOnFor);

    private static bool ClosingLeft(EndKept end, DateTimeOffset now) => end.Apps is { Is: AppsAt.Open } apps && Within(now - apps.At, ClosingGoesOnFor);

    /// <summary>Something of its end is still to be made or looked at.</summary>
    private bool EndLeft(StoredFlight flight, DateTimeOffset now) => flight.State.Ended is { } end && (ClosingLeft(end, now) || OpenLeft(end, now)
        || (end is { OnStand: false } or { OverAt: not null } && end.Runs is { Count: > 0 }) || (end.OnStand && Within(now - (flight.LastSavedAt ?? flight.EndedAt ?? flight.StartedAt), EndGoesOnFor)
            && (end.OverAt is null || (end.Apps is null && Settings.CloseTools))));

    private bool ClientLeft(StoredFlight flight) => Scenarios.Of(flight.Start) is { Online: true, Client: { } client }
        && Its(client).On(SettingUse.Connect) && flight.State.TakenOff?.Contains(client) != true
        && flight.State.Client is null or { LeftOn: false, OffAt: null }
        && !flight.Asks.Any(a => a.Id == "disconnect" && a.ClosedHow is not null);

    /// <summary>The first reading after the restart: another aircraft or another place is another flight's.</summary>
    private void SeeStand(StoredFlight flight, SimSample sample)
    {
        if (!_standUnseen || !(EndGoesOn || PageOnly(flight))) return;
        _standUnseen = false;
        var there = flight.State.Detector is { Latitude: { } lat, Longitude: { } lon } && Geo.DistanceNm(lat, lon, sample.Latitude!.Value, sample.Longitude!.Value) <= SameStandNm
            && !(flight.State.SimStartedAt is { } was && _simStartedAt is { } its && was != its);
        if (there) return;
        // Its report keeps it here; nothing else of it goes on.
        if (ReportOnly && OpenReport() is not null) _goesOn = null;
        else _loadedSinceEnd = true;
    }

    private void SeeClientOff(ClientState before, DateTimeOffset now)
    {
        if (_flight is not { State.Ended: { } end } flight || !(end.TimerAt is not null || (end.OnStand && OnStand(flight))) || !On.Online || ClientTakenOff || flight.State.Client?.OffAt is not null) return;
        if (_link is not ClientState.Disconnected && !(_link is ClientState.None && NetworkClient.ClientHandling.Ours(before, Plan?.Picked?.Callsign))) return;
        flight.State.Client = (flight.State.Client ?? new(null, null)) with { OffAt = now };
        _recorder.Touch();
        _recorder.Flush(now, stamp: false);
    }
}
