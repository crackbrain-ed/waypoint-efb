using System.Text.RegularExpressions;

namespace WayPoint.Core.Weather;

/// <param name="Kind">main for what lasts, atTimes for TEMPO, possible for PROB.</param>
/// <param name="Weather">The codes of the weather: "-SHRA", "TS".</param>
public sealed record ForecastPart(string Kind, DateTimeOffset From, DateTimeOffset To, IReadOnlyList<string> Weather, int? GustKt)
{
    /// <summary>A change that comes bit by bit (BECMG) is complete by then; until then what was before may last.</summary>
    public DateTimeOffset? Settled { get; init; }
    public bool Storms => Weather.Any(c => c.Contains("TS", StringComparison.Ordinal));
    /// <summary>light, moderate or heavy; null without rain.</summary>
    public string? Rain => WeatherCodes.Rain(Weather);
}

public sealed record Forecast(string Icao, DateTimeOffset? IssuedAt, IReadOnlyList<ForecastPart> Parts);

/// <summary>What the forecast says for one moment, in values.</summary>
/// <param name="Storms">expected, atTimes, possible or none.</param>
/// <param name="From">The hours of the part that tells of the storms.</param>
public sealed record ForecastAt(string Storms, DateTimeOffset? From, DateTimeOffset? To, string? Rain, int? GustKt);

public static partial class WeatherCodes
{
    [GeneratedRegex(@"\A[-+]?(?:VC)?(?:MI|BC|PR|DR|BL|SH|TS|FZ|DZ|RA|SN|SG|IC|PL|GR|GS|UP|BR|FG|FU|VA|DU|SA|HZ|PO|SQ|FC|SS|DS){1,5}\z")]
    private static partial Regex Code();

    public static bool Known(string code) => Code().IsMatch(code);

    /// <summary>The strongest rain among the codes.</summary>
    public static string? Rain(IEnumerable<string> codes)
    {
        var falls = codes.Where(c => c.Contains("RA", StringComparison.Ordinal) || c.Contains("DZ", StringComparison.Ordinal)).ToList();
        return falls.Count == 0 ? null : falls.Any(c => c[0] == '+') ? "heavy" : falls.Any(c => c[0] != '-') ? "moderate" : "light";
    }
}

/// <summary>What is made of a forecast.</summary>
public static class ForecastDocument
{
    /// <summary>What it says for a moment, or null where it does not reach.</summary>
    public static ForecastAt? At(Forecast forecast, DateTimeOffset moment)
    {
        var then = forecast.Parts.Where(p => p.From <= moment && moment < p.To).ToList();
        if (then.Where(p => p.Kind == "main").MaxBy(p => p.From) is not { } main) return null;
        // While a change comes in, the part before it counts too, up to the end of the change.
        var before = main.Settled > moment ? forecast.Parts.Where(p => p.Kind == "main" && p.From < main.From).MaxBy(p => p.From) : null;
        List<ForecastPart> told = [main, .. then.Where(p => p.Kind != "main")];
        if (before is not null) told.Add(before with { To = main.Settled!.Value });
        var storm = told.FirstOrDefault(p => p is { Storms: true, Kind: "main" }) ?? told.FirstOrDefault(p => p is { Storms: true, Kind: "atTimes" }) ?? told.FirstOrDefault(p => p.Storms);
        // With storms their own part tells of rain and gusts; without, whatever the forecast has for that time.
        var of = storm is null ? told : [storm];
        return new(storm is null ? "none" : storm.Kind == "main" ? "expected" : storm.Kind, storm?.From, storm?.To,
            WeatherCodes.Rain(of.SelectMany(p => p.Weather)), of.Max(p => p.GustKt));
    }
}
