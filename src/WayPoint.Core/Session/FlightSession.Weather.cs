using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.Weather;

namespace WayPoint.Core.Session;

public sealed partial class FlightSession
{
    private FlownWeather? _sky;
    /// <summary>The last weather of each airport in this flight, by its end: the two can have an ATIS each. In memory only.</summary>
    private (string Flight, Dictionary<(string Icao, bool Departing), AirportWeatherView> Last) _lastWeather = ("", []);

    /// <summary>Whether the sim's weather program runs; null when that can't be told or there is none.</summary>
    private bool? WeatherRuns => WeatherProgram is { } program ? Known(program.Id) : null;
    private KnownProgram? WeatherProgram => WeatherId is { } id ? _programs.Find(id) : null;

    private static bool HasWeather(StoredFlight flight) => flight.Status is FlightStatus.Open or FlightStatus.Completed;

    /// <summary>The two airports: the plan's, or where the pilot says it goes, else what was typed. Null without a departure.</summary>
    private (string From, string? To)? Ends(StoredFlight flight)
    {
        var start = flight.Start;
        var plan = PlanFlown;
        var from = plan?.Origin.Icao ?? Plan?.Start.From ?? start?.From;
        return from is not { Length: 4 } ? null : (from, plan?.Destination.Icao ?? Plan?.Start.To ?? (start?.To is { Length: 4 } to ? to : null));
    }

    /// <summary>The airports to look up in the weather program's file now; empty while it is not to be read.</summary>
    public IReadOnlyList<string> SkyAirports()
    {
        if (_flight is not { } flight || !HasWeather(flight) || flight.Id == _doneId || Ends(flight) is not var (from, to) || WeatherRuns != true)
        {
            _sky = null;
            return [];
        }
        IReadOnlyList<string> ends = to is null ? [from] : [from, to];
        return EmergencyOn && _nearest is { } near && near.Flight == flight.Id ? [.. ends.Union(near.View.Nearest.Select(a => a.Icao))] : ends;
    }

    /// <summary>
    /// What was read. The file is written anew in place, so a read can meet half of it: an airport missing now keeps its
    /// report of before while that is fresh, and so does all of it when nothing could be read.
    /// </summary>
    public void SkyRead(FlownWeather? sky, DateTimeOffset now)
    {
        var before = _sky is { } held && now - held.WrittenAt <= AirportWeather.SkyFresh ? held : null;
        if (sky is null) { _sky = before ?? new(DateTimeOffset.MinValue, new Dictionary<string, string>()); return; }
        var kept = before?.Metars.Where(m => !sky.Metars.ContainsKey(m.Key) && sky.Asked?.Contains(m.Key, StringComparer.OrdinalIgnoreCase) == true).ToList();
        // The older report makes the whole reading as old as it is.
        _sky = kept is { Count: > 0 } ? sky with { WrittenAt = before!.WrittenAt, Metars = sky.Metars.Concat(kept).ToDictionary(StringComparer.OrdinalIgnoreCase) } : sky;
    }

    /// <summary>The warnings that are not over, at the time the aircraft is there; null when nothing can time them.</summary>
    private static IReadOnlyList<RouteWarning>? PlannedOn(BriefState state, StoredFlight flight, PlanSummary plan, DateTimeOffset now)
    {
        // Made anew only when one has ended, so that there is one less, or with another take-off.
        var takeOff = TakeOffOf(flight, plan, now);
        var holding = state.Touching.Where(w => w.To > now).ToList();
        if (state.Holding is not { } made || made.Count != holding.Count || made.TakeOff != takeOff)
            state.Holding = made = (holding.Count, takeOff, RouteWarnings.On(plan, holding, takeOff));
        return made.Planned;
    }

    /// <summary>The weather up to the next gate, in climb and cruise. Null where the aircraft can't be placed on the plan route.</summary>
    private SectorWeatherView? SectorOf(StoredFlight flight, DateTimeOffset now)
    {
        if (flight.Status != FlightStatus.Open || GoesElsewhere || _detector?.Stage is not (FlightStage.Climb or FlightStage.Cruise) || Plan?.Picked is not { } plan
            || PlanRoute.Stretch(plan, _sample?.Latitude, _sample?.Longitude, _detector.Stage == FlightStage.Climb) is not { } stretch) return null;
        var state = BriefOf(flight);
        if (state.RequestId != plan.RequestId || state.Read is not { Warnings: not null } told) return new(stretch.Gate, stretch.Winds, stretch.More, [], "none", null);
        // One that was over before it was read says nothing: the read had none in its place.
        var here = state.Lying.Where(w => w.Until > told.At && w.ToNm + RouteWarnings.EdgeNm >= stretch.FromNm && w.FromNm - RouteWarnings.EdgeNm <= stretch.ToNm).ToList();
        var warnings = here.Where(w => w.Until > now).Select(w => new SectorWarningView(w.Kind, w.Near, Math.Max(0, w.FromNm - stretch.FromNm), w.From > now ? w.From : null, w.Until, w.TopFt, w.LevelTold)).ToList();
        // A warning is given for a few hours and may be given anew: where one stood and is over, "none" would be a guess.
        return new(stretch.Gate, stretch.Winds, stretch.More, warnings, here.Count > 0 && warnings.Count == 0 ? "over" : told.AllWarnings ? "whole" : "part", told.At);
    }

    /// <summary>The weather with each airport's local time, the wind on its runway, and what the forecast has for the landing while that is to come.</summary>
    private WeatherView? Fuller(FlightView view, StoredFlight flight, DateTimeOffset now)
    {
        if (view.Weather is not { } weather) return null;
        var plan = PlanFlown;
        var landing = plan is null || flight.Status != FlightStatus.Open || HasLanded(flight) ? null : HeldLanding(flight, plan, now);
        int? Zone(string icao, DateTimeOffset at, int? planned, DateTimeOffset? there) =>
            LocalTimes?.Ahead(icao, at, planned is { } minutes ? new(minutes, there, plan!.ZonesCountSummer) : null);
        return new(
            weather.Departure.On(RunwayOf(view.Network?.Departure, plan?.OriginRunway, landing: false)?.Runway) with
            {
                Zone = Zone(weather.Departure.Icao, now, plan?.OriginZone, plan?.Times.EstOut),
            },
            weather.Arrival is not { } arrival ? null : arrival.On(RunwayOf(view.Network?.Arrival, plan?.DestinationRunway, landing: true)?.Runway) with
            {
                Zone = Zone(arrival.Icao, landing ?? now, plan?.DestinationZone, plan?.Times.EstOn),
                AtLanding = landing is { } at ? AtLanding(flight, plan!, at) : null,
            });
    }

    private LandingForecast? AtLanding(StoredFlight flight, PlanSummary plan, DateTimeOffset landing)
    {
        var state = BriefOf(flight);
        return state.RequestId == plan.RequestId && state.Read is { } read && read.Forecasts?.FirstOrDefault(f => f.Icao == plan.Destination.Icao) is { } forecast
            ? LandingForecast.Of(forecast, read.ForecastsAt, landing) : null;
    }

    private ArrivalWatch? _arrivalWatch;
    /// <summary>The newest list of ATIS, for the name of the station: the weather needs none.</summary>
    private IReadOnlyList<NetworkAtis> _atisStations = [];

    private void LookAtArrival(DateTimeOffset now)
    {
        if (_flight is not { Status: FlightStatus.Open } flight || Network is not { } network) return;
        var to = Ends(flight)?.To;
        var found = to is null ? null : network.AtisText(to, false, now);
        var station = found?.Text is not { } text ? null
            : _atisStations.FirstOrDefault(a => a.For != AtisFor.Departure && a.Text == text && a.Airport.Equals(to, StringComparison.OrdinalIgnoreCase))?.Station;
        (_arrivalWatch ??= new(Alerts)).Look(to, station, found,
            station is not null && WeatherOf(flight, now)?.Arrival is { Source: "atis", Given: true } arrival ? arrival.Report : null,
            _detector?.Stage, RaisesNothing(now), network.FreshFor, now);
    }

    private WeatherView? WeatherOf(StoredFlight flight, DateTimeOffset now)
    {
        if (!HasWeather(flight) || flight.Id == _doneId || Ends(flight) is not var (from, to)) return null;
        var (program, runs) = (WeatherProgram, WeatherRuns);
        // The sim tells the weather where the aircraft is: at the departure, while it stands or rolls there.
        var here = LoadedSample(now) is { OnGround: true } sample && AtDeparture(sample) ? sample : null;
        if (_lastWeather.Flight != flight.Id) _lastWeather = (flight.Id, []);
        var last = _lastWeather.Last;
        return new(Newest(from, true), to is null ? null : Newest(to, false));

        AirportWeatherView Newest(string icao, bool departing)
        {
            var view = AirportWeather.At(icao, Network?.AtisText(icao, departing, now), program, _sky, runs, departing ? here : null, now, _lastSampleAt);
            var before = last.GetValueOrDefault((icao, departing));
            // An ATIS that is online is of now, also without weather: its letter and its runway never give way to an old report.
            if (view is { Report: null, Text: not null }) return view;
            if (view.Report is null || view.Source != "atis" && view.IsBefore(before)) return (before ?? last.GetValueOrDefault((icao, !departing)))?.AsOld() ?? view;
            // The sim's own values are of where the aircraft is now: once it has left, the last report says more.
            if (view.Given || before is not { Given: true }) last[(icao, departing)] = view;
            return view;
        }

        // Without a plan nothing places the departure: the aircraft of a flight that has not moved stands there.
        bool AtDeparture(SimSample s) => Plan?.Picked is { } picked ? AtOrigin(picked, s) : flight.Stages.Count == 0 || flight.Stages.All(e => e.Stage is Stages.FlightStage.Prepare or Stages.FlightStage.TaxiOut);
    }
}
