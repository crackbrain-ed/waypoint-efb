using System.Collections.Immutable;
using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.RealFlights;

/// <summary>The free source's answers read into records. Pure: unreadable text gives null.</summary>
public static class AdsbLolDocument
{
    /// <summary>
    /// An <c>airport_codes</c> pair "ORIG-DEST"; <c>plausible:false</c>, "unknown", a single code or an empty list is no route
    /// (Got(null) upstream): an empty list is a readable answer, "no such flight". Text that is not JSON, or a first row that is
    /// not an object, gives null.
    /// </summary>
    public static RealRoute? Route(string json, string callsign)
    {
        try
        {
            var root = JsonDocument.Parse(json).RootElement;
            if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() == 0) return new RealRoute(callsign, null, null);
            var row = root.ValueKind == JsonValueKind.Array ? root[0] : root;
            if (row.ValueKind != JsonValueKind.Object) return null;
            if (row.TryGetProperty("plausible", out var p) && p.ValueKind == JsonValueKind.False) return new RealRoute(callsign, null, null);
            var codes = Fr24Document.Text(row, "airport_codes");
            var parts = codes?.Split('-');
            return parts is { Length: 2 } && Icao(parts[0]) && Icao(parts[1])
                ? new RealRoute(Fr24Document.Text(row, "callsign") ?? callsign, parts[0].ToUpperInvariant(), parts[1].ToUpperInvariant())
                : new RealRoute(callsign, null, null);
        }
        catch (Exception e) when (Unread(e)) { return null; }
    }

    /// <summary>False when the text is not an answer; true with a null aircraft when none was seen.</summary>
    public static bool TryLive(string json, out RealLive? live)
    {
        live = null;
        try
        {
            var root = JsonDocument.Parse(json).RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("ac", out var ac) || ac.ValueKind != JsonValueKind.Array) return false;
            foreach (var a in ac.EnumerateArray())
                if (a.ValueKind == JsonValueKind.Object && Fr24Document.Text(a, "hex") is { } hex)
                {
                    live = new RealLive(hex.ToLowerInvariant(), Fr24Document.Text(a, "flight")?.Trim(), Fr24Document.Text(a, "t"));
                    break;
                }
            return true;
        }
        catch (Exception e) when (Unread(e)) { return false; }
    }

    /// <summary>
    /// Points are <c>[offsetSeconds, lat, lon, altitude|"ground", groundSpeed, …]</c> from the base <c>timestamp</c>. A base that is no
    /// time gives null; a row that is no point, or whose time is none, is left out.
    /// </summary>
    public static ImmutableList<RealTrackPoint>? Trace(string json)
    {
        try
        {
            var root = JsonDocument.Parse(json).RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("timestamp", out var ts) || Number(ts) is not { } basis || Time(basis) is null
                || !root.TryGetProperty("trace", out var trace) || trace.ValueKind != JsonValueKind.Array) return null;
            List<RealTrackPoint> points = [];
            foreach (var p in trace.EnumerateArray())
            {
                if (p.ValueKind != JsonValueKind.Array || p.GetArrayLength() < 4
                    || Number(p[0]) is not { } offset || Number(p[1]) is not { } lat || Number(p[2]) is not { } lon || Time(basis + offset) is not { } at) continue;
                var alt = p[3].ValueKind == JsonValueKind.String && p[3].GetString() == "ground" ? 0 : Whole(p[3]);
                points.Add(new RealTrackPoint(at, lat, lon, alt, p.GetArrayLength() > 4 ? Whole(p[4]) : null));
            }
            return [.. points];
        }
        catch (Exception e) when (Unread(e)) { return null; }
    }

    /// <summary>The second is what a text gives that is not whole.</summary>
    private static bool Unread(Exception e) => e is JsonException or InvalidOperationException;

    private static double? Number(JsonElement value) => value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && double.IsFinite(number) ? number : null;

    private static int? Whole(JsonElement value) => Number(value) is { } number && Math.Abs(number) < int.MaxValue ? (int)Math.Round(number) : null;

    /// <summary>Null for seconds that no date can hold.</summary>
    private static DateTimeOffset? Time(double seconds) =>
        seconds >= DateTimeOffset.MinValue.ToUnixTimeSeconds() && seconds < DateTimeOffset.MaxValue.ToUnixTimeSeconds() ? DateTimeOffset.FromUnixTimeMilliseconds((long)(seconds * 1000)) : null;

    private static bool Icao(string s) => s.Length == 4 && s.All(char.IsLetterOrDigit);
}
