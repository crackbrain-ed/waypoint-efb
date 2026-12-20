using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Weather;

namespace WayPoint.Core.Session;

public sealed partial class FlightSession
{
    private ActiveSkyWeather? _sky;

    private static bool HasWeather(StoredFlight flight) => flight.Status is FlightStatus.Open or FlightStatus.Completed;

    /// <summary>The two airports: the plan's, else what was typed. Null without a departure.</summary>
    private (string From, string? To)? Ends(StoredFlight flight)
    {
        var start = flight.Start;
        var from = Plan?.Picked?.Origin.Icao ?? Plan?.Start.From ?? start?.From;
        return from is not { Length: 4 } ? null : (from, Plan?.Picked?.Destination.Icao ?? Plan?.Start.To ?? (start?.To is { Length: 4 } to ? to : null));
    }

    /// <summary>The airports to look up in Active Sky's file now; empty while it is not to be read.</summary>
    public IReadOnlyList<string> SkyAirports()
    {
        if (_flight is not { } flight || !HasWeather(flight) || flight.Id == _doneId || Ends(flight) is not var (from, to) || Known(ToolId.ActiveSky) != true)
        {
            _sky = null;
            return [];
        }
        return to is null ? [from] : [from, to];
    }

    /// <summary>
    /// What was read. The file is written anew in place, so a read can meet half of it: an airport missing now keeps its
    /// report of before while that is fresh, and so does all of it when nothing could be read.
    /// </summary>
    public void SkyRead(ActiveSkyWeather? sky, DateTimeOffset now)
    {
        var before = _sky is { } held && now - held.WrittenAt <= AirportWeather.SkyFresh ? held : null;
        if (sky is null) { _sky = before ?? new(DateTimeOffset.MinValue, new Dictionary<string, string>()); return; }
        var kept = before?.Metars.Where(m => !sky.Metars.ContainsKey(m.Key) && sky.Asked?.Contains(m.Key, StringComparer.OrdinalIgnoreCase) == true).ToList();
        // The older report makes the whole reading as old as it is.
        _sky = kept is { Count: > 0 } ? sky with { WrittenAt = before!.WrittenAt, Metars = sky.Metars.Concat(kept).ToDictionary(StringComparer.OrdinalIgnoreCase) } : sky;
    }

    private WeatherView? WeatherOf(StoredFlight flight, DateTimeOffset now)
    {
        if (!HasWeather(flight) || flight.Id == _doneId || Ends(flight) is not var (from, to)) return null;
        var runs = Known(ToolId.ActiveSky);
        // The sim tells the weather where the aircraft is: at the departure, while it stands or rolls there.
        var here = LoadedSample(now) is { OnGround: true } sample && AtDeparture(sample) ? sample : null;
        return new(
            AirportWeather.At(from, Network?.AtisText(from, true, now), _sky, runs, here, now, _lastSampleAt),
            to is null ? null : AirportWeather.At(to, Network?.AtisText(to, false, now), _sky, runs, null, now));

        // Without a plan nothing places the departure: the aircraft of a flight that has not moved stands there.
        bool AtDeparture(SimSample s) => Plan?.Picked is { } picked ? AtOrigin(picked, s) : flight.Stages.Count == 0 || flight.Stages.All(e => e.Stage is Stages.FlightStage.Prepare or Stages.FlightStage.TaxiOut);
    }
}
