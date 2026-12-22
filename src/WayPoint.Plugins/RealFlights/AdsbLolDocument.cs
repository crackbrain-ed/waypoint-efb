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
        catch (JsonException) { return null; }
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
        catch (JsonException) { return false; }
    }

    /// <summary>Points are <c>[offsetSeconds, lat, lon, altitude|"ground", groundSpeed, …]</c> from the base <c>timestamp</c>.</summary>
    public static ImmutableList<RealTrackPoint>? Trace(string json)
    {
        try
        {
            var root = JsonDocument.Parse(json).RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("timestamp", out var ts) || !ts.TryGetDouble(out var basis)
                || !root.TryGetProperty("trace", out var trace) || trace.ValueKind != JsonValueKind.Array) return null;
            List<RealTrackPoint> points = [];
            foreach (var p in trace.EnumerateArray())
            {
                if (p.ValueKind != JsonValueKind.Array || p.GetArrayLength() < 4
                    || p[0].ValueKind != JsonValueKind.Number || p[1].ValueKind != JsonValueKind.Number || p[2].ValueKind != JsonValueKind.Number) continue;
                int? alt = p[3].ValueKind == JsonValueKind.Number ? (int)Math.Round(p[3].GetDouble())
                    : p[3].ValueKind == JsonValueKind.String && p[3].GetString() == "ground" ? 0 : null;
                int? speed = p.GetArrayLength() > 4 && p[4].ValueKind == JsonValueKind.Number ? (int)Math.Round(p[4].GetDouble()) : null;
                points.Add(new RealTrackPoint(DateTimeOffset.FromUnixTimeMilliseconds((long)((basis + p[0].GetDouble()) * 1000)), p[1].GetDouble(), p[2].GetDouble(), alt, speed));
            }
            return [.. points];
        }
        catch (JsonException) { return null; }
    }

    private static bool Icao(string s) => s.Length == 4 && s.All(char.IsLetterOrDigit);
}
