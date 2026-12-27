using System.Collections.Immutable;
using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;
using static WayPoint.Core.Plugins.Contracts.WeatherLimits;

namespace WayPoint.Plugins.Forecast;

/// <summary>
/// The forecasts (TAF) as aviationweather.gov gives them, taken apart by the service itself. Outside text: only airports
/// that were asked for, counted entries, and times and numbers held to a range. Of its text the codes of the weather and the forecast's own words are kept, no longer than the core takes.
/// </summary>
internal static class ForecastList
{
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
                var parts = list.EnumerateArray().Take(MostSpells).Select(p => Part(p, now)).OfType<ForecastSpell>().ToImmutableList();
                if (parts.Any(p => p.Kind == ForecastKind.Main)) forecasts.Add(new(icao, OutsideJson.Iso(entry, "issueTime", now, ForecastNear), parts) { Text = Words(entry) });
            }
            return forecasts.ToImmutable();
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    private static string? Words(JsonElement entry) => OutsideJson.Text(entry, "rawTAF", int.MaxValue) is { } text ? text.Length <= LongestText ? text : text[..LongestText] : null;

    /// <summary>Null as soon as one layer can't be read: the lowest could be that one.</summary>
    private static ImmutableList<ForecastCloud>? Clouds(JsonElement part)
    {
        if (!part.TryGetProperty("clouds", out var list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() > MostClouds) return null;
        var layers = ImmutableList.CreateBuilder<ForecastCloud>();
        foreach (var layer in list.EnumerateArray())
        {
            if (OutsideJson.Text(layer, "cover", 5) is not { } cover) return null;
            var above = OutsideJson.Number(layer, "base", 0, HighestFt);
            // The service's own word for a sky that can't be seen; how far one sees up stands beside the layers.
            if (cover == "OVX") (cover, above) = ("VV", above ?? OutsideJson.Number(part, "vertVis", 0, HighestFt));
            if (above is null && cover is not ("CLR" or "SKC" or "NSC" or "CAVOK")) return null;
            layers.Add(new(cover, (int?)above));
        }
        return layers.ToImmutable();
    }

    private static ForecastSpell? Part(JsonElement part, DateTimeOffset now)
    {
        if (part.ValueKind != JsonValueKind.Object || OutsideJson.Unix(part, "timeFrom", now, ForecastNear) is not { } from
            || OutsideJson.Unix(part, "timeTo", now, ForecastNear) is not { } to || to <= from || to - from > LongestSpell) return null;
        var change = OutsideJson.Text(part, "fcstChange", 8);
        var probable = OutsideJson.Number(part, "probability", 1, 100) is not null || change is "PROB";
        ForecastKind? of = probable ? ForecastKind.Possible : change switch { null or "FM" or "BECMG" => ForecastKind.Main, "TEMPO" or "INTER" => ForecastKind.AtTimes, _ => null };
        if (of is not { } kind) return null;
        var codes = (OutsideJson.Text(part, "wxString", LongestCodes) ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToImmutableList();
        return new(kind, from, to, codes, OutsideJson.Number(part, "wgst", 0, MostGustKt) is { } gust ? (int)Math.Round(gust) : null)
        {
            Settled = change == "BECMG" && OutsideJson.Unix(part, "timeBec", now, ForecastNear) is { } bec && bec > from && bec <= to ? bec : null,
            Clouds = Clouds(part),
        };
    }
}
