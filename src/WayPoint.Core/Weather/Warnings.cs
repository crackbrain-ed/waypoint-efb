using System.Text.Json;

namespace WayPoint.Core.Weather;

/// <summary>One warning (SIGMET) for an area: severe turbulence or thunderstorms, in values.</summary>
/// <param name="Kind">turbulence or storms.</param>
/// <param name="FromFt">Null: from the ground.</param>
/// <param name="ToFt">Null: no upper level is told. Without both the warning doesn't tell its level.</param>
public sealed record AreaWarning(string Kind, double? FromFt, double? ToFt, DateTimeOffset From, DateTimeOffset To, IReadOnlyList<(double Lat, double Lon)> Area)
{
    public bool LevelTold => FromFt is not null || ToFt is not null;
}

/// <summary>
/// The warnings of aviationweather.gov: the world's list and the United States' own. Both are fetched whole, so the
/// route is never sent. Outside text: counted, held to ranges, and none of it is kept as text.
/// </summary>
public static class WarningDocument
{
    private const int MostWarnings = 1500, MostCorners = 400, MostAreas = 12;
    private const double HighestFt = 100_000;
    private static readonly TimeSpan Near = TimeSpan.FromDays(2);

    public static IReadOnlyList<AreaWarning>? Parse(string json, DateTimeOffset now) => Parse(json, now, out _);

    /// <param name="whole">No storm or turbulence warning had to be left out: only then may "none" be said.</param>
    /// <returns>Null for an answer that is none.</returns>
    public static IReadOnlyList<AreaWarning>? Parse(string json, DateTimeOffset now, out bool whole)
    {
        whole = false;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
            List<AreaWarning> warnings = [];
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
            return warnings;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    private static string? Kind(JsonElement entry) => OutsideJson.Text(entry, "hazard", 20) switch
    {
        // The world's list names the strength; the United States give a SIGMET for severe turbulence only.
        "TURB" => OutsideJson.Text(entry, "qualifier", 20) is { } q ? q.Contains("SEV", StringComparison.Ordinal) ? "turbulence" : null
            : OutsideJson.Text(entry, "airSigmetType", 20) == "SIGMET" ? "turbulence" : null,
        "TS" or "CONVECTIVE" => "storms",
        _ => null,
    };

    private static double? Level(JsonElement entry, string name) => OutsideJson.Number(entry, name, 0, HighestFt);
    private static double? Higher(double? a, double? b) => a is null ? b : b is null ? a : Math.Max(a.Value, b.Value);

    private static (IReadOnlyList<IReadOnlyList<(double, double)>> Read, bool All) Areas(JsonElement entry)
    {
        if (!entry.TryGetProperty("coords", out var coords) || coords.ValueKind != JsonValueKind.Array || coords.GetArrayLength() == 0) return ([], false);
        // One area is a list of corners, several are a list of those.
        List<JsonElement> lists = coords[0].ValueKind == JsonValueKind.Array ? [.. coords.EnumerateArray()] : [coords];
        var read = lists.Take(MostAreas).Select(Corners).OfType<IReadOnlyList<(double, double)>>().ToList();
        return (read, read.Count == lists.Count);
    }

    private static List<(double, double)>? Corners(JsonElement list)
    {
        if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() is < 3 or > MostCorners) return null;
        List<(double, double)> corners = [];
        foreach (var corner in list.EnumerateArray())
        {
            // A corner that can't be read would bend the area: then the whole area is left out.
            if (OutsideJson.Number(corner, "lat", -90, 90) is not { } lat || OutsideJson.Number(corner, "lon", -180, 180) is not { } lon) return null;
            corners.Add((lat, lon));
        }
        return corners;
    }

    /// <summary>On a flat map around the point, the short way round the earth.</summary>
    public static bool Holds(IReadOnlyList<(double Lat, double Lon)> area, double lat, double lon)
    {
        static double Wrap(double degrees) => degrees - 360 * Math.Round(degrees / 360);
        var x = Wrap(lon - area[0].Lon);
        // Each corner by the short way from the one before, so an area across the 180th meridian stays in one piece.
        var xs = new double[area.Count];
        for (var i = 1; i < area.Count; i++) xs[i] = xs[i - 1] + Wrap(area[i].Lon - area[i - 1].Lon);
        foreach (var at in (double[])[x - 360, x, x + 360])
        {
            var inside = false;
            for (int i = 0, j = area.Count - 1; i < area.Count; j = i++)
                if (area[i].Lat > lat != area[j].Lat > lat && at < (xs[j] - xs[i]) * (lat - area[i].Lat) / (area[j].Lat - area[i].Lat) + xs[i]) inside = !inside;
            if (inside) return true;
        }
        return false;
    }
}
