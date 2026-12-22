using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Vatsim;

/// <summary>The events feed, read tolerantly: an event that can't be read is dropped, not the answer. Pure.</summary>
public static partial class VatsimEvents
{
    [GeneratedRegex("^[A-Z0-9]{4}$")]
    private static partial Regex Icao();

    private static bool IsIcao(string? text) => text is not null && Icao().IsMatch(text);

    public static ImmutableList<ServiceEvent>? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var list = root.ValueKind == JsonValueKind.Array ? root
                : root.ValueKind == JsonValueKind.Object && root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array ? data
                : (JsonElement?)null;
            if (list is not { } items) return null;
            return items.EnumerateArray().Select(One).OfType<ServiceEvent>().Take(NetworkLimits.MostEvents).ToImmutableList();
        }
        catch (JsonException) { return null; }
    }

    private static ServiceEvent? One(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        if (!e.TryGetProperty("id", out var idValue) || idValue.ValueKind != JsonValueKind.Number || !idValue.TryGetInt32(out var id)) return null;
        if (Text(e, "name") is not { Length: > 0 } name || Time(Text(e, "start_time")) is not { } start || Time(Text(e, "end_time")) is not { } end)
            return null;
        var airports = Get(e, "airports") is { ValueKind: JsonValueKind.Array } a
            ? a.EnumerateArray().Select(x => Text(x, "icao")?.ToUpperInvariant()).Where(IsIcao).Select(x => x!).Distinct().ToList()
            : [];
        var routes = Get(e, "routes") is { ValueKind: JsonValueKind.Array } r
            ? r.EnumerateArray().Select(x => (Text(x, "departure")?.ToUpperInvariant(), Text(x, "arrival")?.ToUpperInvariant()))
                .Where(x => IsIcao(x.Item1) && IsIcao(x.Item2)).Select(x => new ServiceRoute(x.Item1!, x.Item2!)).Distinct().ToList()
            : [];
        var link = Text(e, "link") is { } l && Uri.TryCreate(l, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.UserInfo == "" ? u.ToString() : null;
        var description = Text(e, "short_description") is { } d ? OutsideText.Plain(d) : null;
        return new(Cut(name, NetworkLimits.LongestEventName), start, end, [.. airports])
        {
            Id = id, Type = Text(e, "type"), Link = link, Routes = [.. routes], Description = description is { Length: > 0 } ? Cut(description, NetworkLimits.LongestEventText) : null,
        };
    }

    private static string Cut(string text, int most) => text.Length <= most ? text : text[..most];

    private static JsonElement? Get(JsonElement of, string name) =>
        of.ValueKind == JsonValueKind.Object && of.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null ? v : null;

    private static string? Text(JsonElement of, string name) => Get(of, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

    private static DateTimeOffset? Time(string? text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t) ? t : null;
}
