using System.Collections.Immutable;
using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Forecast;

/// <summary>
/// The forecasts (TAF) as aviationweather.gov gives them, taken apart by the service itself. Outside text: only airports
/// that were asked for, counted entries, and times and numbers held to a range. No text is kept but the codes of the weather.
/// </summary>
internal static class ForecastList
{
    private const int MostForecasts = 12, MostParts = 30, LongestCodes = 80, MostGustKt = 200;
    private static readonly TimeSpan Longest = TimeSpan.FromHours(48), Near = TimeSpan.FromDays(5);

    /// <returns>Null for an answer that is none. An airport without a forecast is missing from the list.</returns>
    public static ImmutableList<AirportForecast>? Parse(string json, IReadOnlyCollection<string> asked, DateTimeOffset now)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
            var forecasts = ImmutableList.CreateBuilder<AirportForecast>();
            foreach (var entry in doc.RootElement.EnumerateArray().Take(MostForecasts))
            {
                if (entry.ValueKind != JsonValueKind.Object || OutsideJson.Text(entry, "icaoId", 4) is not { } icao
                    || !asked.Contains(icao, StringComparer.Ordinal) || forecasts.Any(f => f.Airport == icao)) continue;
                if (!entry.TryGetProperty("fcsts", out var list) || list.ValueKind != JsonValueKind.Array) continue;
                var parts = list.EnumerateArray().Take(MostParts).Select(p => Part(p, now)).OfType<ForecastSpell>().ToImmutableList();
                if (parts.Any(p => p.Kind == ForecastKind.Main)) forecasts.Add(new(icao, OutsideJson.Iso(entry, "issueTime", now, Near), parts));
            }
            return forecasts.ToImmutable();
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    private static ForecastSpell? Part(JsonElement part, DateTimeOffset now)
    {
        if (part.ValueKind != JsonValueKind.Object || OutsideJson.Unix(part, "timeFrom", now, Near) is not { } from
            || OutsideJson.Unix(part, "timeTo", now, Near) is not { } to || to <= from || to - from > Longest) return null;
        var change = OutsideJson.Text(part, "fcstChange", 8);
        var probable = OutsideJson.Number(part, "probability", 1, 100) is not null || change is "PROB";
        ForecastKind? of = probable ? ForecastKind.Possible : change switch { null or "FM" or "BECMG" => ForecastKind.Main, "TEMPO" or "INTER" => ForecastKind.AtTimes, _ => null };
        if (of is not { } kind) return null;
        var codes = (OutsideJson.Text(part, "wxString", LongestCodes) ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToImmutableList();
        return new(kind, from, to, codes, OutsideJson.Number(part, "wgst", 0, MostGustKt) is { } gust ? (int)Math.Round(gust) : null)
        {
            Settled = change == "BECMG" && OutsideJson.Unix(part, "timeBec", now, Near) is { } bec && bec > from && bec < to ? bec : null,
        };
    }
}
