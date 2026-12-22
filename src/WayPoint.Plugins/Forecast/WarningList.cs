using System.Collections.Immutable;
using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Forecast;

/// <summary>
/// The warnings (SIGMET) of aviationweather.gov: the world's list and the United States' own. Outside text: counted, held to
/// ranges, and none of it is kept as text.
/// </summary>
internal static class WarningList
{
    private const int MostWarnings = 1500, MostCorners = 400, MostAreas = 12;
    private const double HighestFt = 100_000;
    private static readonly TimeSpan Near = TimeSpan.FromDays(2);

    /// <param name="whole">No storm or turbulence warning had to be left out: only then may "none" be said.</param>
    /// <returns>Null for an answer that is none.</returns>
    public static ImmutableList<WarnedArea>? Parse(string json, DateTimeOffset now, out bool whole)
    {
        whole = false;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
            var warnings = ImmutableList.CreateBuilder<WarnedArea>();
            whole = doc.RootElement.GetArrayLength() <= MostWarnings;
            foreach (var entry in doc.RootElement.EnumerateArray().Take(MostWarnings))
            {
                if (entry.ValueKind != JsonValueKind.Object || Kind(entry) is not { } kind) continue;
                if (OutsideJson.Unix(entry, "validTimeFrom", now, Near) is not { } from || OutsideJson.Unix(entry, "validTimeTo", now, Near) is not { } to || to <= from) { whole = false; continue; }
                var (low, high) = (Level(entry, "base") ?? Level(entry, "altitudeLow1"), Level(entry, "top") ?? Higher(Level(entry, "altitudeHi1"), Level(entry, "altitudeHi2")));
                var (areas, all) = Areas(entry);
                if (low > high || !all) whole = false;
                if (low > high) continue;
                foreach (var area in areas) warnings.Add(new(kind, low, high, from, to, area));
            }
            return warnings.ToImmutable();
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    private static WarningKind? Kind(JsonElement entry) => OutsideJson.Text(entry, "hazard", 20) switch
    {
        // The world's list names the strength; the United States give a SIGMET for severe turbulence only.
        "TURB" => OutsideJson.Text(entry, "qualifier", 20) is { } q ? q.Contains("SEV", StringComparison.Ordinal) ? WarningKind.Turbulence : null
            : OutsideJson.Text(entry, "airSigmetType", 20) == "SIGMET" ? WarningKind.Turbulence : null,
        "TS" or "CONVECTIVE" => WarningKind.Storms,
        _ => null,
    };

    private static double? Level(JsonElement entry, string name) => OutsideJson.Number(entry, name, 0, HighestFt);
    private static double? Higher(double? a, double? b) => a is null ? b : b is null ? a : Math.Max(a.Value, b.Value);

    private static (List<ImmutableList<MapPoint>> Read, bool All) Areas(JsonElement entry)
    {
        if (!entry.TryGetProperty("coords", out var coords) || coords.ValueKind != JsonValueKind.Array || coords.GetArrayLength() == 0) return ([], false);
        // One area is a list of corners, several are a list of those.
        List<JsonElement> lists = coords[0].ValueKind == JsonValueKind.Array ? [.. coords.EnumerateArray()] : [coords];
        var read = lists.Take(MostAreas).Select(Corners).OfType<ImmutableList<MapPoint>>().ToList();
        return (read, read.Count == lists.Count);
    }

    private static ImmutableList<MapPoint>? Corners(JsonElement list)
    {
        if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() is < 3 or > MostCorners) return null;
        var corners = ImmutableList.CreateBuilder<MapPoint>();
        foreach (var corner in list.EnumerateArray())
        {
            // A corner that can't be read would bend the area: then the whole area is left out.
            if (OutsideJson.Number(corner, "lat", -90, 90) is not { } lat || OutsideJson.Number(corner, "lon", -180, 180) is not { } lon) return null;
            corners.Add(new(lat, lon));
        }
        return corners.ToImmutable();
    }
}
