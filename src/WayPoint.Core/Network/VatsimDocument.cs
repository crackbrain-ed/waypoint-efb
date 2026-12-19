using System.Globalization;
using System.Text.Json;

namespace WayPoint.Core.Network;

/// <summary>
/// VATSIM's documents, read tolerantly: an entry that can't be read is dropped, not the document. Null means the
/// document is not one.
/// </summary>
public static class VatsimDocument
{
    public static NetworkFeed? Feed(string json) => Read(json, root =>
    {
        if (root.ValueKind != JsonValueKind.Object || Get(root, "pilots") is not { ValueKind: JsonValueKind.Array } pilots) return null;
        return new NetworkFeed(
            Time(Text(Get(root, "general"), "update_timestamp")),
            List(pilots, p => Text(p, "cid") is { } cid && Text(p, "callsign") is { } callsign
                ? new NetworkPilot(cid, callsign, Text(p, "transponder"), Text(Get(p, "flight_plan"), "assigned_transponder"),
                    Get(p, "flight_plan") is { ValueKind: JsonValueKind.Object } plan ? FeedPlan(plan, callsign, Text(p, "last_updated")) : null)
                : null),
            List(Get(root, "controllers"), c => Text(c, "callsign") is { } callsign && Text(c, "frequency") is { } frequency
                ? new NetworkController(callsign, frequency, int.TryParse(Text(c, "facility"), out var facility) ? facility : null) : null),
            List(Get(root, "prefiles"), p => Text(p, "cid") is { } cid && Get(p, "flight_plan") is { ValueKind: JsonValueKind.Object } plan
                ? new NetworkPrefile(cid, FeedPlan(plan, Text(p, "callsign"), Text(p, "last_updated"))) : null));
    });

    public static AtisList? Atis(string json) => Read(json, root => Array(root) is { } list
        ? new AtisList(List(list, a => Text(a, "callsign") is { } callsign
            ? new NetworkAtis(callsign, Text(a, "atis_code"), Get(a, "text_atis") is { ValueKind: JsonValueKind.Array } lines
                ? string.Join(' ', lines.EnumerateArray().Where(l => l.ValueKind == JsonValueKind.String).Select(l => l.GetString()))
                : Text(a, "text_atis") ?? "")
            : null))
        : null);

    public static FilingList? Filings(string json) => Read(json, root => Array(root) is { } list
        ? new FilingList(List(list, f => f.ValueKind == JsonValueKind.Object
            ? new Filing(Text(f, "callsign"), Text(f, "dep"), Text(f, "arr"), Text(f, "alt"), Text(f, "altitude"), Text(f, "aircraft"),
                Text(f, "route"), Time(Text(f, "filed")))
            : null))
        : null);

    public static HistoryPage? HistoryPage(string json) => Read(json, root =>
    {
        if ((Get(root, "items") is { ValueKind: JsonValueKind.Array } items ? items : Array(root)) is not { } list) return null;
        return new HistoryPage(
            List(list, e => e.ValueKind == JsonValueKind.Object
                ? new HistoryEntry(Text(e, "id"), Text(e, "callsign"), Time(Text(e, "start")), Time(Text(e, "end")))
                : null),
            list.GetArrayLength(),
            Get(root, "count") is { ValueKind: JsonValueKind.Number } n && n.TryGetInt32(out var count) && count >= 0 ? count : null,
            json.Length);
    });

    public static HistoryFilings? HistoryFilings(string json) => Read(json, root => Array(root) is { } list
        ? new HistoryFilings(List(list, f => f.ValueKind == JsonValueKind.Object
            ? new HistoryFiling(Text(f, "connection_id"), Text(f, "callsign"), Text(f, "dep"), Text(f, "arr"), Time(Text(f, "filed")))
            : null), json.Length)
        : null);

    /// <summary>The member's hours; only the pilot's are read.</summary>
    public static MemberStats? Stats(string json) => Read(json, root => root.ValueKind == JsonValueKind.Object
        ? new MemberStats(Get(root, "pilot") is { ValueKind: JsonValueKind.Number } n ? n.GetDouble() : null, json.Length)
        : null);

    private static Filing FeedPlan(JsonElement plan, string? callsign, string? updated) => new(
        callsign, Text(plan, "departure"), Text(plan, "arrival"), Text(plan, "alternate"), Text(plan, "altitude"),
        Text(plan, "aircraft_short") ?? Text(plan, "aircraft"), Text(plan, "route"), Time(updated));

    private static T? Read<T>(string json, Func<JsonElement, T?> read) where T : class
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return read(doc.RootElement);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException) { return null; }
    }

    /// <summary>The list bare, or wrapped in an object.</summary>
    private static JsonElement? Array(JsonElement root) => root.ValueKind == JsonValueKind.Array ? root
        : root.ValueKind == JsonValueKind.Object
            ? root.EnumerateObject().Select(p => (JsonElement?)p.Value).FirstOrDefault(v => v!.Value.ValueKind == JsonValueKind.Array)
            : null;

    private static List<T> List<T>(JsonElement? array, Func<JsonElement, T?> entry) where T : class
    {
        List<T> entries = [];
        if (array is { ValueKind: JsonValueKind.Array } list)
            foreach (var item in list.EnumerateArray())
                if (entry(item) is { } read) entries.Add(read);
        return entries;
    }

    private static JsonElement? Get(JsonElement? node, string name) =>
        node is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var value) ? value : null;

    /// <summary>Text, or a number as written.</summary>
    private static string? Text(JsonElement? node, string name) => Get(node, name) switch
    {
        { ValueKind: JsonValueKind.String } s when s.GetString() is { Length: > 0 } text => text,
        { ValueKind: JsonValueKind.Number } n => n.GetRawText(),
        _ => null,
    };

    /// <summary>A time without a zone is read as UTC.</summary>
    private static DateTimeOffset? Time(string? text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time)
            ? time : null;
}
