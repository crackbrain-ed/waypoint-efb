using System.Globalization;
using System.Text.Json.Serialization;
using WayPoint.Core.Sim;
using WayPoint.Core.Weather;

namespace WayPoint.Core.Plans;

/// <summary>One short line, made by fixed rules from values: never a service's own words.</summary>
/// <param name="Id">departure, cruise, warnings, arrival, runway, fuel, landing, stable, turbulence, storms or times: its icon.</param>
/// <param name="Strong">The words that stand out; the line reads Before, Strong, Text.</param>
/// <param name="Warn">It is marked amber.</param>
public sealed record BriefLine(string Id, string Text, string? Before = null, string? Strong = null, bool Warn = false)
{
    /// <summary>What did not fit in the line, a press away.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? More { get; init; }
}

/// <summary>The same as a figure with its name, for the setting Figures.</summary>
/// <param name="Plan">It is the plan's figure.</param>
public sealed record BriefRow(string Id, string Name, string Value, bool Plan = false, bool Warn = false);

/// <param name="Kind">flight, arrival or summary.</param>
/// <param name="Foot">Where the lines come from, with the times.</param>
/// <param name="Rows">What the page's own figures don't hold: at the stand and once parked often nothing.</param>
public sealed record BriefView(string Kind, IReadOnlyList<BriefLine> Lines, IReadOnlyList<BriefRow> Rows, string? Foot);

/// <summary>The warned stretch that is nearest in cruise, as miles ahead of the aircraft.</summary>
/// <param name="FromNm">0 while the aircraft is in it.</param>
public sealed record WarningAheadView(string Kind, string? Near, double FromNm, double ToNm, string Text);

/// <param name="From">The runway is the ATIS's, or the plan's.</param>
public sealed record BriefRunway(string Runway, bool FromAtis);

/// <summary>
/// The flight brief and the arrival brief: short lines like a dispatcher's note. A line without its source is left out;
/// a forecast or warnings that could not be read are said, because "none" would be a guess.
/// </summary>
public static class FlightBrief
{
    private const double LightKt = 10, NoWindKt = 3, GoodM = 10_000, MostWritten = 2;

    public static BriefView Flight(PlanSummary plan, DateTimeOffset? planReadAt, AirportWeatherView? departure, RealWeatherRead? read)
    {
        List<BriefLine> lines = [];
        List<BriefRow> rows = [];
        if (departure?.Report is { } report && Departure(report, departure.Source!) is { } first) lines.Add(first);
        if (Cruise(plan) is { } wind) lines.Add(wind);
        if (read is not null && Warnings(plan, read) is { } warned) lines.Add(warned);
        if (read is not null) lines.Add(Arrival(plan, read));
        if (read is not null) rows.AddRange(Told(plan, read));
        if (Fuel(plan, "Landing fuel") is { } fuel) lines.Add(fuel);
        var issued = ForecastFor(read, plan.Destination.Icao)?.IssuedAt;
        return new("flight", lines, rows, string.Join(" · ", new[]
        {
            planReadAt is { } at ? $"Plan {Clock(at)}" : null,
            issued is { } made ? $"real-world forecast {Clock(made)}{(read!.Warnings is null ? "" : $", warnings {Clock(read.At)}")}"
                : read?.Warnings is not null ? $"real-world warnings {Clock(read.At)}" : null,
        }.OfType<string>()) is { Length: > 0 } foot ? foot : null);
    }

    /// <param name="landing">The estimate; it picks the part of the forecast and is not shown, so the line stays still.</param>
    public static BriefView Arriving(PlanSummary plan, DateTimeOffset? planReadAt, DateTimeOffset landing, AirportWeatherView? weather, BriefRunway? runway, RealWeatherRead? read)
    {
        List<BriefLine> lines = [];
        List<BriefRow> rows = [];
        var icao = plan.Destination.Icao;
        var forecast = ForecastFor(read, icao);
        var told = forecast is null ? null : ForecastDocument.At(forecast, landing);
        if (read is null || read.Forecasts is null || forecast is null || told is null)
        {
            lines.Add(new("unread", Unread(read, icao, forecast is not null)));
            rows.Add(UnreadRow(read, icao, forecast is not null));
        }
        else
        {
            var also = RainAndGusts(told);
            lines.Add(told.Storms == "none" ? new("arrival", also is null ? "No storms in the forecast." : $"{Capital(also)}.")
                : new("arrival", $" {Hours(told)}{(also is null ? "" : ", " + also)}.", null, $"Thunderstorms {StormWord(told.Storms)}", true));
            rows.Add(new("arrival", "Thunderstorms", told.Storms == "none" ? "None in the forecast" : $"{Capital(StormWord(told.Storms))}, {Hours(told)}", false, told.Storms != "none"));
        }
        if (runway is { } r && weather is { Report: { WindFromDeg: { } from, WindKt: { } kt } wind, Given: true } && Degrees(r.Runway) is { } heading && kt > 0)
        {
            var (ahead, across) = (Share(from, heading, Math.Cos), Share(from, heading, Math.Sin));
            var (along, cross) = (Whole(kt * ahead), Whole(kt * across));
            var gust = wind.GustKt is { } g ? Math.Abs(Whole(g * across)) : 0;
            var side = cross < 0 || cross == 0 && across < 0 ? "left" : "right";
            var name = along < 0 ? "tailwind" : "headwind";
            List<string> words = [$"{name} {Math.Abs(along)} kt"];
            if (cross != 0 || gust > 0) words.Add($"crosswind {Math.Abs(cross)} kt from the {side}");
            if (gust > Math.Abs(cross)) words.Add($"{gust} in gusts");
            lines.Add(new("runway", $"{(r.FromAtis ? "Runway" : "Planned runway")} {r.Runway}: {string.Join(", ", words)}."));
            if (!r.FromAtis) rows.Add(new("planned", "Runway", r.Runway, true));
            rows.Add(new("runway", $"{Capital(name)} {r.Runway}", $"{Math.Abs(along)} kt"));
            if (words.Count > 1) rows.Add(new("crosswind", $"Crosswind {r.Runway}", $"{Math.Abs(cross)} kt {side}{(gust > Math.Abs(cross) ? $", gusts {gust}" : "")}"));
        }
        if (Fuel(plan, "Planned landing fuel") is { } fuel) lines.Add(fuel);
        if (plan.Fuel.LandingKg is { } kg) rows.Add(new("fuel", "Landing fuel", $"{Kg(kg)} kg", true));
        if (plan.Alternate is { Length: > 0 } alternate) rows.Add(new("alternate", "Alternate", alternate));

        var source = weather?.Report is null ? null : weather.Source switch
        {
            "atis" => $"ATIS{(weather.Letter is { } l ? " " + l : "")}{(weather.At is { } at ? " " + Clock(at) : "")}",
            _ when weather.Given => $"{weather.Program ?? AirportWeather.Unnamed}{(weather.At is { } at ? " " + Clock(at) : "")}",
            _ => null,
        };
        var issued = forecast?.IssuedAt is { } made ? $"real-world forecast {Clock(made)}" : null;
        var planned = source is null && issued is null && planReadAt is { } p ? $"Plan {Clock(p)}" : source is null ? "Plan" : "plan";
        return new("arrival", lines, rows, string.Join(" · ", new[] { source, planned, issued }.OfType<string>()));
    }

    /// <summary>The one line of cruise: the nearest warned stretch that is not behind yet.</summary>
    public static WarningAheadView? Ahead(IReadOnlyList<RouteWarning> warnings, double alongNm)
    {
        var next = warnings.FirstOrDefault(w => w.LevelTold && w.ToNm + RouteWarnings.EdgeNm >= alongNm);
        return next is null ? null : new(next.Kind, next.Near, Math.Max(0, next.FromNm - alongNm), Math.Max(0, next.ToNm - alongNm),
            $"{(next.Kind == "storms" ? "Thunderstorms" : "Severe turbulence")} warned{(next.Near is { } near ? $" around {near}" : " ahead")}");
    }

    private static BriefLine? Departure(WeatherReport r, string source)
    {
        List<string> words = [];
        if (r.WindKt is { } kt)
            words.Add(kt < NoWindKt && r.GustKt is null ? "hardly any wind" : kt <= LightKt && r.GustKt is null ? "light wind"
                : $"wind {kt} kt{(r.GustKt is { } g ? $", gusts {g}" : "")}");
        // The sim tells no rain: "dry" is said only from a report.
        var storms = r.Weather.Any(c => c.Contains("TS", StringComparison.Ordinal));
        if (source != "sim" && r.WeatherTold) words.Add(storms ? "thunderstorms" : Falls(r.Weather));
        if (r.VisibilityM is { } m)
            words.Add(m >= GoodM ? "good visibility" : $"visibility {(m >= 1000 ? $"{(m / 1000.0).ToString("0.#", CultureInfo.InvariantCulture)} km" : $"{m} m")}");
        return words.Count == 0 ? null : new("departure", $"Departure: {string.Join(", ", words)}.", null, null, storms);
    }

    private static string Falls(IReadOnlyList<string> codes) =>
        codes.Any(c => c.Contains("GR", StringComparison.Ordinal) || c.Contains("GS", StringComparison.Ordinal)) ? "hail"
        : codes.Any(c => c.Contains("PL", StringComparison.Ordinal)) ? "ice pellets"
        : codes.Any(c => c.Contains("SN", StringComparison.Ordinal) || c.Contains("SG", StringComparison.Ordinal)) ? "snow"
        : codes.Any(c => c.Contains("FZ", StringComparison.Ordinal) && !c.Contains("FG", StringComparison.Ordinal)) ? "freezing rain"
        : WeatherCodes.Rain(codes) is { } rain ? Rainy(rain)
        : codes.Any(c => c.Contains("UP", StringComparison.Ordinal)) ? "rain or snow"
        : codes.Any(c => c.Contains("FG", StringComparison.Ordinal)) ? "fog" : "dry";

    private static string Rainy(string rain) => rain == "moderate" ? "rain" : $"{rain} rain";

    /// <summary>The plan's wind along the track, as the mean over the fixes at cruise.</summary>
    private static BriefLine? Cruise(PlanSummary plan)
    {
        var fixes = plan.Fixes.ToList();
        var (from, to) = (fixes.FindIndex(f => f.Ident == "TOC"), fixes.FindIndex(f => f.Ident == "TOD"));
        if (from < 0 || to <= from) return null;
        List<double> along = [];
        for (var i = from; i < to; i++)
        {
            var (a, b) = (fixes[i], fixes[i + 1]);
            if (a is { WindFromDeg: { } wind, WindSpeedKt: { } kt } && Geo.DistanceNm(a.Lat, a.Lon, b.Lat, b.Lon) > 0.1)
                along.Add(kt * Math.Cos((wind - Geo.BearingDeg(a.Lat, a.Lon, b.Lat, b.Lon)) * Math.PI / 180));
        }
        if (along.Count == 0) return null;
        var mean = Whole(along.Average());
        return new("cruise", Math.Abs(mean) < NoWindKt ? "Cruise: hardly any wind along the route."
            : $"Cruise: {(mean > 0 ? "headwind" : "tailwind")}, {Math.Abs(mean)} kt on average.");
    }

    private static BriefLine Warnings(PlanSummary plan, RealWeatherRead read)
    {
        if (read.Warnings is null) return new("unread", "Warnings not read.");
        if (RouteWarnings.On(plan, read.Warnings) is not { } found) return new("unread", "The plan has no times to check the warnings against.");
        if (found.Count == 0)
        {
            if (!read.AllWarnings) return new("unread", "Warnings not read in full.");
            // Warnings are given for a few hours only: "none" counts as far as they reach.
            var reach = read.Warnings.Count == 0 ? (DateTimeOffset?)null : read.Warnings.Max(w => w.To);
            return reach <= plan.Times.EstOff ? new("unread", $"Warnings reach only until {Clock(reach.Value)}, before this flight.")
                : new("warnings", $"No storm or turbulence warnings on the route{(reach < plan.Times.EstOn ? $" until {Clock(reach.Value)}" : "")}.");
        }
        var said = found.Select((w, i) => (Strong: w.Kind == "storms" ? i == 0 ? "Thunderstorms" : "thunderstorms" : i == 0 ? "Severe turbulence" : "severe turbulence",
            Tail: $"{(w.Near is { } near ? $" near {near}" : "")}, about {Clock(Round(w.At))}{(w.TopFt is { } top ? $", up to {Level(top)}" : w.LevelTold ? "" : ", level not told")}")).ToList();
        var more = said.Skip((int)MostWritten).ToList();
        return new("warnings", $"{said[0].Tail}{(said.Count > 1 ? $"; {said[1].Strong}{said[1].Tail}" : "")}.", null, said[0].Strong, true)
        {
            More = more.Count == 0 ? null : [.. more.Select(m => $"{Capital(m.Strong)}{m.Tail}.")],
        };
    }

    /// <summary>As figures: a warning, storms at the arrival, and what was not read. Nothing where there is none.</summary>
    private static IEnumerable<BriefRow> Told(PlanSummary plan, RealWeatherRead read)
    {
        var found = read.Warnings is null ? null : RouteWarnings.On(plan, read.Warnings);
        if (read.Warnings is null) yield return new("unread", "Warnings", "Not read");
        else if (!read.AllWarnings) yield return new("unread", "Warnings", "Not read in full");
        foreach (var w in (found ?? []).Take((int)MostWritten))
            yield return new(w.Kind, w.Kind == "storms" ? "Thunderstorms" : "Severe turbulence", $"{(w.Near is { } near ? near + ", " : "")}{Clock(Round(w.At))}{(w.LevelTold ? "" : ", level not told")}", false, true);
        if (found?.Count > MostWritten) yield return new("unread", "More warnings", $"{found.Count - MostWritten}", false, true);
        var icao = plan.Destination.Icao;
        var forecast = ForecastFor(read, icao);
        if (forecast is null || plan.Times.EstOn is not { } landing || ForecastDocument.At(forecast, landing) is not { } told) yield return UnreadRow(read, icao, forecast is not null);
        else if (told.Storms != "none") yield return new("arrival", $"Thunderstorms at {icao}", $"{Capital(StormWord(told.Storms))}, {Hours(told)}", false, true);
    }

    private static BriefRow UnreadRow(RealWeatherRead? read, string icao, bool held) =>
        new("unread", $"Forecast {icao}", read?.Forecasts is null ? "Not read" : held ? "Doesn't reach the landing" : "There is none");

    private static BriefLine Arrival(PlanSummary plan, RealWeatherRead read)
    {
        var icao = plan.Destination.Icao;
        var forecast = ForecastFor(read, icao);
        if (forecast is null || plan.Times.EstOn is not { } landing || ForecastDocument.At(forecast, landing) is not { } told)
            return new("unread", Unread(read, icao, forecast is not null));
        var (also, lands) = (RainAndGusts(told), $" Landing {Clock(landing)}.");
        return told.Storms == "none" ? new("arrival", $"{icao}: {also ?? "no storms in the forecast"}.{lands}")
            : new("arrival", $" {Hours(told)}{(also is null ? "" : ", " + also)}.{lands}", $"{icao}: ", $"thunderstorms {StormWord(told.Storms)}", true);
    }

    private static string Unread(RealWeatherRead? read, string icao, bool held) =>
        read?.Forecasts is null ? $"Forecast for {icao} not read." : held ? $"The forecast for {icao} doesn't reach the landing." : $"There is no forecast for {icao}.";

    private static BriefLine? Fuel(PlanSummary plan, string name)
    {
        var words = string.Join(" ", new[]
        {
            plan.Fuel.LandingKg is { } kg ? $"{name} {Kg(kg)} kg." : null, plan.Alternate is { Length: > 0 } alternate ? $"Alternate {alternate}." : null,
        }.OfType<string>());
        return words.Length == 0 ? null : new("fuel", words);
    }

    private static Forecast? ForecastFor(RealWeatherRead? read, string icao) => read?.Forecasts?.FirstOrDefault(f => f.Icao == icao);

    private static string StormWord(string storms) => storms switch { "expected" => "expected", "atTimes" => "at times", _ => "possible" };

    private static string? RainAndGusts(ForecastAt told)
    {
        // With storms "rain and gusts"; by itself how much rain matters.
        var rain = told.Rain is null ? null : told.Storms == "none" ? Rainy(told.Rain) : "rain";
        return (rain, told.GustKt) switch
        {
            (null, null) => null, ({ } r, null) => r, (null, _) => "gusts",
            var (r, _) => told.Storms == "none" ? $"{r}, gusts" : $"{r} and gusts",
        };
    }

    /// <summary>"21 to 23Z", with the minutes only where the part has them.</summary>
    private static string Hours(ForecastAt told)
    {
        static string Hour(DateTimeOffset at) => at.UtcDateTime.ToString(at.Minute == 0 ? "HH" : "HH:mm", CultureInfo.InvariantCulture);
        if (told.To - told.From >= TimeSpan.FromHours(24)) return "all day";
        return $"{Hour(told.From!.Value)} to {Hour(told.To!.Value)}Z";
    }

    /// <summary>A runway's direction from its number, near magnetic as a reported wind is.</summary>
    private static double? Degrees(string runway) =>
        runway.Length is 2 or 3 && int.TryParse(runway.AsSpan(0, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 36 ? n * 10 : null;

    /// <summary>Above 0: from ahead, or from the right.</summary>
    private static double Share(double from, double heading, Func<double, double> part) => part((from - heading) * Math.PI / 180);

    internal static string Clock(DateTimeOffset at) => at.UtcDateTime.ToString("HH:mm'Z'", CultureInfo.InvariantCulture);
    private static DateTimeOffset Round(DateTimeOffset at) => new((long)Math.Round(at.UtcTicks / (double)TimeSpan.FromMinutes(5).Ticks) * TimeSpan.FromMinutes(5).Ticks, TimeSpan.Zero);
    private static string Level(double feet) => feet >= 10_000 ? $"FL{Whole(feet / 100):000}" : $"{feet.ToString("N0", CultureInfo.InvariantCulture)} ft";
    private static string Kg(double kg) => Math.Round(kg).ToString("N0", CultureInfo.InvariantCulture);
    private static int Whole(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
    private static string Capital(string words) => char.ToUpperInvariant(words[0]) + words[1..];
}
