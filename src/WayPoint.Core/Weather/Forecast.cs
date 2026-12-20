using System.Text.Json;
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

/// <summary>
/// The forecasts (TAF) as aviationweather.gov gives them, taken apart by the service itself. Outside text: only airports
/// that were asked for, counted entries, times and numbers held to a range, and codes wayPoint knows. No text is kept.
/// </summary>
public static class ForecastDocument
{
    private const int MostForecasts = 12, MostParts = 30, MostCodes = 6, LongestCodes = 80, MostGustKt = 200;
    private static readonly TimeSpan Longest = TimeSpan.FromHours(48), Near = TimeSpan.FromDays(5);

    /// <returns>Null for an answer that is none. An airport without a forecast is missing from the list.</returns>
    public static IReadOnlyList<Forecast>? Parse(string json, IReadOnlyCollection<string> asked, DateTimeOffset now)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
            List<Forecast> forecasts = [];
            foreach (var entry in doc.RootElement.EnumerateArray().Take(MostForecasts))
            {
                if (entry.ValueKind != JsonValueKind.Object || OutsideJson.Text(entry, "icaoId", 4) is not { } icao
                    || !asked.Contains(icao, StringComparer.Ordinal) || forecasts.Any(f => f.Icao == icao)) continue;
                if (!entry.TryGetProperty("fcsts", out var list) || list.ValueKind != JsonValueKind.Array) continue;
                var parts = list.EnumerateArray().Take(MostParts).Select(p => Part(p, now)).OfType<ForecastPart>().ToList();
                if (parts.Any(p => p.Kind == "main")) forecasts.Add(new(icao, OutsideJson.Iso(entry, "issueTime", now, Near), parts));
            }
            return forecasts;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    private static ForecastPart? Part(JsonElement part, DateTimeOffset now)
    {
        if (part.ValueKind != JsonValueKind.Object || OutsideJson.Unix(part, "timeFrom", now, Near) is not { } from
            || OutsideJson.Unix(part, "timeTo", now, Near) is not { } to || to <= from || to - from > Longest) return null;
        var change = OutsideJson.Text(part, "fcstChange", 8);
        var probable = OutsideJson.Number(part, "probability", 1, 100) is not null || change is "PROB";
        var kind = probable ? "possible" : change switch { null or "FM" or "BECMG" => "main", "TEMPO" or "INTER" => "atTimes", _ => null };
        if (kind is null) return null;
        var codes = (OutsideJson.Text(part, "wxString", LongestCodes) ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(WeatherCodes.Known).Distinct().Take(MostCodes).ToList();
        return new(kind, from, to, codes, OutsideJson.Number(part, "wgst", 0, MostGustKt) is { } gust ? (int)Math.Round(gust) : null)
        {
            Settled = change == "BECMG" && OutsideJson.Unix(part, "timeBec", now, Near) is { } bec && bec > from && bec < to ? bec : null,
        };
    }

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
