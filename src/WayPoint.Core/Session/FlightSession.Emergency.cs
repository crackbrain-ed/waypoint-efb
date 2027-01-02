using WayPoint.Core.Airports;
using WayPoint.Core.Network;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.Weather;

namespace WayPoint.Core.Session;

/// <summary>While an emergency is on nothing is sent, closed, disconnected, filed or pressed. It ends by itself at the latest once the aircraft stands.</summary>
public sealed partial class FlightSession
{
    /// <summary>For so long the aircraft stands with its brake set, or nothing is read of it, before an emergency ends by itself.</summary>
    public static readonly TimeSpan EmergencyEndsAfter = TimeSpan.FromMinutes(2);
    private const double NearestWithinNm = 500;
    private const int NearestOfAny = 5, NearestLarger = 3;
    private const string EmergencyCode = "7700";

    private DateTimeOffset? _overSince;
    private (string Flight, DateTimeOffset At, EmergencyView View)? _nearest;

    private static Emergency? LastEmergency(StoredFlight? flight) => flight?.State.Emergencies is { Count: > 0 } all ? all[^1] : null;

    /// <summary>Asked before every act, also from outside the session's channel.</summary>
    public bool EmergencyOn => LastEmergency(_flight) is { To: null };

    /// <summary>From off blocks until it is parked, wherever that is.</summary>
    private bool CanDeclare(StoredFlight flight, DateTimeOffset now) => flight is { Status: FlightStatus.Open, Active: true } && !_rowsUnread && !EmergencyOn
        && StateAt(now) is (SimState.Running or SimState.Paused) && OffBlocks(flight) && _detector?.Stage is not (FlightStage.Prepare or FlightStage.OnStand);

    public CommandResult Emergency(string id, bool on, DateTimeOffset now)
    {
        if (_flight is not { } flight || flight.Id != id) return CommandResult.NoFlight;
        if (on == EmergencyOn) return CommandResult.Ok;
        if (on && !CanDeclare(flight, now)) return CommandResult.NoEmergency;
        // Kept in memory where the file refuses it: a press that holds everything never fails.
        if (on) Declare(flight, EmergencyBy.Pilot, now);
        else CloseEmergency(flight, now, pressed: true);
        _recorder.Touch();
        _recorder.Flush(now);
        return CommandResult.Ok;
    }

    private void Declare(StoredFlight flight, EmergencyBy by, DateTimeOffset now)
    {
        flight.State.Emergencies = [.. flight.State.Emergencies ?? [], new(now, null, by) { Coded = by == EmergencyBy.Network }];
        (_overSince, _nearest) = (null, null);
        _client?.Drop();
        _handling?.StopCountdown(true);
        (_away.PressedAt, _away.Stop, _away.Asking, _away.First, _away.Held) = (null, null, false, null, false);
        if (_away.Send is not null) AwayByHand();
    }

    /// <param name="pressed">The pilot said that it is over: a code sent until then, or still sent, says nothing new.</param>
    private static void CloseEmergency(StoredFlight flight, DateTimeOffset at, bool pressed = false)
    {
        if (LastEmergency(flight) is not { To: null } on) return;
        flight.State.Emergencies = [.. flight.State.Emergencies!.SkipLast(1), on with { To = at < on.From ? on.From : at, Coded = pressed }];
    }

    // Seen once from this flight's own callsign it is enough, and gone again it ends nothing.
    // After the pilot's end another code has to be seen first. An aircraft that stands waits until it moves, or it would go on and off by itself.
    private void SeeCode(NetworkFlow network, DateTimeOffset now)
    {
        if (_flight is not { } flight || _hand == OtherHand || network.Transponder is not { } code || network.FeedAt is not { } at
            || network.NetworkCallsign is not { } online || !online.Equals(Plan?.Picked?.Callsign, StringComparison.OrdinalIgnoreCase)) return;
        var last = LastEmergency(flight);
        // A list made before the end tells nothing of what is sent after it.
        if (last is { To: { } ended } && at <= ended) return;
        var coded = code == EmergencyCode;
        if (last is not null && last.Coded != coded && (coded ? last.To is null : true))
            flight.State.Emergencies = [.. flight.State.Emergencies!.SkipLast(1), last with { Coded = coded }];
        else if (coded && last is not { Coded: true } && !Stands(flight, now) && CanDeclare(flight, now)) Declare(flight, EmergencyBy.Network, now);
        else return;
        _recorder.Touch();
        _recorder.Flush(now);
    }

    private void FollowEmergency(DateTimeOffset now)
    {
        if (!EmergencyOn || _flight is not { } flight) return;
        var cut = flight.Status == FlightStatus.Interrupted;
        // In the air only a closed sim ends it: a silent one, a menu or a question not answered yet does not.
        var unread = !_connected || flight.State.Detector.Grounded != false && (cut || StateAt(now) is SimState.Off or SimState.NoData);
        if (!unread && !Stands(flight, now)) _overSince = null;
        else if (now - (_overSince ??= now) >= EmergencyEndsAfter)
        {
            // Days may lie between: what was not read is not told as an emergency.
            CloseEmergency(flight, unread || cut ? flight.State.Detector.LastAt ?? now : now);
            _recorder.Touch();
            _recorder.Flush(now);
        }
    }

    private bool Stands(StoredFlight flight, DateTimeOffset now) => _detector?.Stage == FlightStage.OnStand && flight.Status == FlightStatus.Open
        || !_presence.MainMenu && StateAt(now) == SimState.Running && LoadedSample(now) is { OnGround: true, GroundSpeedKt: < 1 } s
            && (s.ParkingBrakeSet == true || FlightPresence.ParkedEnginesOff(s, _enginesRead));

    // Without the hand this wayPoint can't say that nothing is sent: another one acts.
    private EmergencyView? EmergencyOf(StoredFlight flight, DateTimeOffset now)
    {
        if (_hand == OtherHand || LastEmergency(flight) is not { To: null } on) return null;
        if (_nearest is { } held && held.Flight == flight.Id && now >= held.At && now - held.At < TimeSpan.FromSeconds(5)) return held.View;
        var view = new EmergencyView(on.From, on.By, [], null);
        if (LoadedSample(now) is not { Latitude: { } lat, Longitude: { } lon }) view = view with { None = "noPlace" };
        else if (Directory is not { Count: > 0 } known) view = view with { None = "noList" };
        else
        {
            var around = known.Near(lat, lon, NearestWithinNm).Select(known.Find).OfType<Airport>().Where(a => a.Size < 3)
                .Select(a => (Airport: a, Nm: Geo.DistanceNm(lat, lon, a.Lat!.Value, a.Lon!.Value))).OrderBy(a => a.Nm).ToList();
            // Small fields lie close together: the next larger airports are always among those told.
            view = view with
            {
                Nearest = [.. around.Take(NearestOfAny).Union(around.Where(a => a.Airport.Size < 2).Take(NearestLarger)).OrderBy(a => a.Nm).Select(a => Nearby(a.Airport, a.Nm, now))],
                None = around.Count == 0 ? "noneNear" : null,
            };
        }
        _nearest = (flight.Id, now, view);
        return view;
    }

    private NearAirport Nearby(Airport airport, double nm, DateTimeOffset now)
    {
        var ends = Runways.Ends(airport.Icao);
        // Both ends of a runway stand beside each other.
        var longest = Enumerable.Range(0, ends.Count / 2).Select(i => (One: ends[2 * i], Other: ends[2 * i + 1])).Where(r => r.One.LengthFt is not null)
            .OrderByDescending(r => r.One.LengthFt).FirstOrDefault();
        var weather = AirportWeather.At(airport.Icao, Network?.AtisText(airport.Icao, false, now), WeatherProgram, _sky, WeatherRuns, null, now);
        return new(airport.Icao, airport.Name, nm, longest.One is { } one ? $"{one.Name}/{longest.Other.Name}" : null, longest.One?.LengthFt,
            // Without its own time a report's age is not known, and an old wind would read as the one of now.
            weather is { Given: true, At: { } at, Report: { WindKt: { } kt } report } ? new(report.WindFromDeg, kt, report.GustKt, at) : null) { Small = airport.Size > 1 };
    }
}
