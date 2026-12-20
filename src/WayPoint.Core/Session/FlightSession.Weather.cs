using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Weather;

namespace WayPoint.Core.Session;

public sealed partial class FlightSession
{
    private ActiveSkyWeather? _sky;

    private static bool HasWeather(StoredFlight flight) => flight.Status is FlightStatus.Open or FlightStatus.Completed;

    private static (string From, string? To) Ends(PlanFlow plan) =>
        (plan.Picked?.Origin.Icao ?? plan.Start.From, plan.Picked?.Destination.Icao ?? plan.Start.To);

    /// <summary>The airports to look up in Active Sky's file now; empty while it is not to be read.</summary>
    public IReadOnlyList<string> SkyAirports()
    {
        if (_flight is not { } flight || !HasWeather(flight) || flight.Id == _doneId || Plan is not { } plan || Known(ToolId.ActiveSky) != true)
        {
            _sky = null;
            return [];
        }
        var (from, to) = Ends(plan);
        return to is null ? [from] : [from, to];
    }

    public void SkyRead(ActiveSkyWeather? sky) => _sky = sky;

    private WeatherView? WeatherOf(StoredFlight flight, PlanFlow plan, DateTimeOffset now)
    {
        if (!HasWeather(flight) || flight.Id == _doneId) return null;
        var (from, to) = Ends(plan);
        var runs = Known(ToolId.ActiveSky);
        // The sim tells the weather where the aircraft is: at the departure, while it stands or rolls there.
        var here = LoadedSample(now) is { OnGround: true } sample && AtOrigin(plan.Picked, sample) ? sample : null;
        return new(
            AirportWeather.At(from, Network?.AtisText(from, true, now), _sky, runs, here, now),
            to is null ? null : AirportWeather.At(to, Network?.AtisText(to, false, now), _sky, runs, null, now));
    }
}
