using System.Globalization;
using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Forecast;

/// <summary>Single values of an answer from outside: the right kind, a length and a range, or null.</summary>
internal static class OutsideJson
{
    private static JsonElement? Get(JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var value) ? value : null;

    public static string? Text(JsonElement node, string name, int longest) =>
        Get(node, name) is { ValueKind: JsonValueKind.String } v && v.GetString() is { Length: > 0 } text && text.Length <= longest ? text : null;

    public static double? Number(JsonElement node, string name, double least, double most) =>
        Get(node, name) is { ValueKind: JsonValueKind.Number } v && v.TryGetDouble(out var n) && WeatherLimits.In(n, least, most) ? n : null;

    /// <summary>Seconds since 1970, not further from now than <paramref name="near"/>.</summary>
    public static DateTimeOffset? Unix(JsonElement node, string name, DateTimeOffset now, TimeSpan near) =>
        Number(node, name, 0, 4_000_000_000) is { } s && DateTimeOffset.FromUnixTimeSeconds((long)s) is var at && WeatherLimits.Near(at, now, near) ? at : null;

    public static DateTimeOffset? Iso(JsonElement node, string name, DateTimeOffset now, TimeSpan near) =>
        Text(node, name, 40) is { } text && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at)
        && WeatherLimits.Near(at, now, near) ? at : null;
}
