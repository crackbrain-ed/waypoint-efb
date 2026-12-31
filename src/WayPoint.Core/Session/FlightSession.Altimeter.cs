using System.Globalization;
using WayPoint.Core.Notifications;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.Weather;

namespace WayPoint.Core.Session;

public sealed partial class FlightSession
{
    private readonly AltimeterRule _altimeterRule = new();
    private AltimeterView? _altimeter;
    private string? _altimeterAlert;

    private void ForgetAltimeter()
    {
        _altimeterRule.Forget();
        _altimeter = null;
        TellAltimeter(default);
    }

    /// <summary>Reads only: the pilot sets the altimeter.</summary>
    private void LookAtAltimeter(DateTimeOffset now)
    {
        _altimeter = _flight is { Status: FlightStatus.Open } flight && LoadedSample(now) is { AltimeterHpa: not null } sample
            ? _altimeterRule.Look(AltimeterFactsOf(flight, sample, now), now) : null;
        TellAltimeter(now);
    }

    /// <summary>The sample as the flight file gets it: a setting the aircraft may not pass on is no setting.</summary>
    private SimSample Kept(SimSample sample) => _altimeterRule.Followed ? sample : sample with { AltimeterHpa = null };

    private AltimeterFacts AltimeterFactsOf(StoredFlight flight, SimSample sample, DateTimeOffset now)
    {
        var facts = new AltimeterFacts(sample.AltimeterHpa, _detector?.Stage, sample.PressureAltitudeFt, sample.HeightAboveGroundFt);
        // The sim's own pressure is no airport's report.
        if (WeatherOf(flight, now) is not { } weather || NearerEnd(sample) is not var (arrival, nm)
            || (arrival ? weather.Arrival : weather.Departure) is not { Given: true, Report: { } report }) return facts;
        return facts with
        {
            QnhHpa = report.QnhHpa, QnhInHg = report.QnhInHg, TransitionFt = report.TransitionLevel * 100, AirportNm = nm,
            // The altitude last seen on the ground. The arrival's is not known before the landing.
            FieldElevationFt = !arrival || sample.OnGround == true ? _departureAltitudeFt : null,
        };
    }

    /// <summary>Whether the arrival is the nearer of the two airports, and how far that one is; null when it can't be told. Before the take-off it is the departure.</summary>
    private (bool Arrival, double? Nm)? NearerEnd(SimSample sample)
    {
        if (_detector?.Stage is FlightStage.Prepare or FlightStage.TaxiOut) return (false, null);
        if (_flight is not { } flight || Ends(flight) is not var (from, to) || sample is not { Latitude: { } lat, Longitude: { } lon }) return null;
        var plan = Plan?.Picked;
        return Far(from, plan?.Origin.Lat, plan?.Origin.Lon) is { } departure && Far(to, plan?.Destination.Lat, plan?.Destination.Lon) is { } arrival
            ? (arrival < departure, Math.Min(arrival, departure)) : null;

        double? Far(string? icao, double? planLat, double? planLon)
        {
            var known = planLat is null || planLon is null ? Directory?.Find(icao) : null;
            return (planLat ?? known?.Lat) is { } y && (planLon ?? known?.Lon) is { } x ? Geo.DistanceNm(lat, lon, y, x) : null;
        }
    }

    private void TellAltimeter(DateTimeOffset now)
    {
        // A new QNH is another alert; the same one is not told twice in a flight.
        var qnh = _altimeter?.QnhInHg?.ToString("0.00", CultureInfo.InvariantCulture) ?? _altimeter?.QnhHpa?.ToString(CultureInfo.InvariantCulture);
        var id = _altimeter?.Wrong switch
        {
            AltimeterWrong.SetStandard => "altimeter:standard",
            AltimeterWrong.SetQnh => $"altimeter:qnh:{qnh}",
            _ => null,
        };
        if (id == _altimeterAlert) return;
        if (_altimeterAlert is { } was) Alerts.Drop(was);
        _altimeterAlert = id;
        if (id is null) return;
        // Loud: the transition level lies in the critical phases, and after them it is too late.
        Alerts.Raise(new(id, ToastKind.WrongAltimeter, "Wrong altimeter setting", _altimeter!.Wrong == AltimeterWrong.SetStandard
            ? "Set standard. You are above the transition level." : $"Set QNH {qnh}. You are below the transition level.", now, Loud: true));
    }
}
