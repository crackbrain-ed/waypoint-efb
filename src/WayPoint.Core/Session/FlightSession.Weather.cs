using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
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

    /// <summary>What of the warnings on the route is not over.</summary>
    /// <param name="Count">Of how many it was made: a warning that ends makes it one less.</param>
    /// <param name="Planned">Those at the time the plan has the aircraft there; null when the plan can't time them.</param>
    private sealed record HoldingWarnings(int Count, IReadOnlyList<RouteWarning>? Planned, IReadOnlyList<LyingWarning> Lying);

    private static HoldingWarnings HoldingOn(BriefState state, PlanSummary plan, DateTimeOffset now)
    {
        var holding = state.Touching.Where(w => w.To > now).ToList();
        return state.Holding is { } made && made.Count == holding.Count ? made
            : state.Holding = new(holding.Count, RouteWarnings.On(plan, holding), RouteWarnings.Lying(plan, holding));
    }

    /// <summary>The weather up to the next gate, in climb and cruise. Null where the aircraft can't be placed on the plan route.</summary>
    private SectorWeatherView? SectorOf(StoredFlight flight, DateTimeOffset now)
    {
        if (flight.Status != FlightStatus.Open || _detector?.Stage is not (FlightStage.Climb or FlightStage.Cruise) || Plan?.Picked is not { } plan
            || PlanRoute.Stretch(plan, _sample?.Latitude, _sample?.Longitude, _detector.Stage == FlightStage.Climb) is not { } stretch) return null;
        var state = BriefOf(flight);
        if (state.RequestId != plan.RequestId || state.Read is not { Warnings: { } read } told) return new(stretch.Gate, stretch.Winds, [], "none", null);
        var warnings = HoldingOn(state, plan, now).Lying
            .Where(w => w.ToNm + RouteWarnings.EdgeNm >= stretch.FromNm && w.FromNm - RouteWarnings.EdgeNm <= stretch.ToNm)
            .Select(w => new SectorWarningView(w.Kind, w.Near, Math.Max(0, w.FromNm - stretch.FromNm), w.From > now ? w.From : null, w.Until, w.TopFt, w.LevelTold)).ToList();
        // Warnings are given for a few hours only. Once all that were read are over, "none" would be a guess.
        return new(stretch.Gate, stretch.Winds, warnings, read.Count > 0 && read.All(w => w.To <= now) ? "over" : told.AllWarnings ? "whole" : "part", told.At);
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
