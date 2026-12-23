using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.RealFlights;

/// <summary>Flightradar24's answers read into records. Pure: unreadable text gives null, never an exception.</summary>
public static class Fr24Document
{
    public static RealUsage? Usage(string json)
    {
        if (Data(json) is not { } data) return null;
        int sum = 0;
        var any = false;
        foreach (var row in data.EnumerateArray())
            if (row.ValueKind == JsonValueKind.Object && Whole(row, "credits") is { } c) { sum += c; any = true; }
        return new RealUsage(any || data.GetArrayLength() == 0 ? sum : null);
    }

    public static ImmutableList<RealFlightSummary>? Summaries(string json)
    {
        if (Data(json) is not { } data) return null;
        List<RealFlightSummary> flights = [];
        foreach (var row in data.EnumerateArray())
            if (row.ValueKind == JsonValueKind.Object && One(row) is { } flight) flights.Add(flight);
        return [.. flights];
    }

    public static ImmutableList<RealTrackPoint>? Track(string json)
    {
        if (Data(json) is not { } data) return null;
        List<RealTrackPoint> points = [];
        foreach (var row in data.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object) continue;
            if (row.TryGetProperty("tracks", out var tracks) && tracks.ValueKind == JsonValueKind.Array)
                foreach (var p in tracks.EnumerateArray()) Add(points, p);
            else Add(points, row);
        }
        return [.. points];
    }

    private static void Add(List<RealTrackPoint> points, JsonElement p)
    {
        if (p.ValueKind != JsonValueKind.Object || Time(p, "timestamp") is not { } at
            || Number(p, "lat") is not { } lat || Number(p, "lon") is not { } lon) return;
        points.Add(new RealTrackPoint(at, lat, lon, Whole(p, "alt"), Whole(p, "gspeed")));
    }

    private static RealFlightSummary? One(JsonElement row)
    {
        var id = Text(row, "fr24_id");
        var origin = Text(row, "orig_icao") ?? Text(row, "origin_icao");
        var destination = Text(row, "dest_icao") ?? Text(row, "destination_icao");
        if (id is null || origin is null || destination is null) return null;
        return new RealFlightSummary(id, Text(row, "flight"), Text(row, "callsign"), Text(row, "type"), Text(row, "reg"),
            origin.ToUpperInvariant(), destination.ToUpperInvariant(), Time(row, "datetime_takeoff"), Time(row, "datetime_landed"),
            Text(row, "runway_takeoff"), Text(row, "runway_landed"), Number(row, "actual_distance"), Number(row, "flight_time"));
    }

    /// <summary>The <c>data</c> array, or a bare array; null when the text is neither.</summary>
    private static JsonElement? Data(string json)
    {
        try
        {
            var root = JsonDocument.Parse(json).RootElement;
            if (root.ValueKind == JsonValueKind.Array) return root;
            return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Array ? d : null;
        }
        catch (JsonException) { return null; }
    }

    internal static string? Text(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;

    internal static double? Number(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? d : null;

    internal static int? Whole(JsonElement o, string name) => Number(o, name) is { } d && Math.Abs(d) < int.MaxValue ? (int)Math.Round(d) : null;

    /// <summary>ISO text without an offset is UTC; a number is Unix seconds.</summary>
    internal static DateTimeOffset? Time(JsonElement o, string name)
    {
        if (!o.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var secs) && secs is > 0 and < 253402300799) return DateTimeOffset.FromUnixTimeSeconds(secs);
        return v.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(v.GetString(), CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t) ? t : null;
    }
}
