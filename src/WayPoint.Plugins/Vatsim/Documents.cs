using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Vatsim;

/// <param name="Cid">Whose it is. It stays in this file and in the one that asks.</param>
public sealed record VatsimPilot(string Cid, OwnConnection Connection)
{
    public override string ToString() => Connection.Callsign;
}

public sealed record VatsimPrefile(string Cid, FiledPlan Plan)
{
    public override string ToString() => $"{Plan}";
}

public sealed record VatsimFeed(DateTimeOffset? UpdatedAt, List<VatsimPilot> Pilots, ImmutableList<NetworkStation> Controllers, List<VatsimPrefile> Prefiles)
{
    /// <summary>A position may be online that is not among them: the list was missing, or an entry could not be read.</summary>
    public bool ControllersMissing { get; init; }
    /// <summary>Pilots and prefiles were both there with somebody in them, and every entry was read.</summary>
    public bool PlansWhole { get; init; }
}

/// <summary>
/// VATSIM's documents, read tolerantly: an entry that can't be read is dropped, not the document. Null means the
/// document is not one.
/// </summary>
public static class VatsimDocument
{
    private const string NoFrequency = "199.998";

    /// <param name="facility">VATSIM's number for the kind of position: 0 observes, 1 to 6 control.</param>
    public static NetworkStation Station(string callsign, string frequency, int? facility = null) =>
        new(callsign, VatsimPlugin.Kind(callsign.ToUpperInvariant()), callsign.IndexOf('_') is > 0 and var end ? callsign[..end].ToUpperInvariant() : null, frequency)
        {
            Controls = facility is not (< 1 or > 6) && frequency != NoFrequency,
        };

    public static VatsimFeed? Feed(string json) => Read(json, root =>
    {
        if (root.ValueKind != JsonValueKind.Object || Get(root, "pilots") is not { ValueKind: JsonValueKind.Array } pilots) return null;
        var made = Time(Text(Get(root, "general"), "update_timestamp"));
        var feed = new VatsimFeed(
            made,
            List(pilots, p => Text(p, "cid") is { } cid && Text(p, "callsign") is { } callsign
                ? new VatsimPilot(cid, new(callsign, Text(p, "transponder"), Text(Get(p, "flight_plan"), "assigned_transponder"),
                    Get(p, "flight_plan") is { ValueKind: JsonValueKind.Object } plan ? FeedPlan(plan, callsign, Text(p, "last_updated")) : null) { Since = Logon(p, made) })
                : null),
            [.. List(Get(root, "controllers"), c => Text(c, "callsign") is { } callsign && Text(c, "frequency") is { } frequency
                ? Station(callsign, frequency, int.TryParse(Text(c, "facility"), out var facility) ? facility : null) : null)],
            List(Get(root, "prefiles"), p => Text(p, "cid") is { } cid && Get(p, "flight_plan") is { ValueKind: JsonValueKind.Object } plan
                ? new VatsimPrefile(cid, FeedPlan(plan, Text(p, "callsign"), Text(p, "last_updated"))) : null))
        {
            ControllersMissing = Get(root, "controllers") is not { ValueKind: JsonValueKind.Array } all || all.EnumerateArray().Any(Unread),
        };
        return feed with
        {
            PlansWhole = feed is { Pilots.Count: > 0, Prefiles.Count: > 0 } && feed.Pilots.Count == pilots.GetArrayLength()
                && feed.Prefiles.Count == Get(root, "prefiles")!.Value.GetArrayLength(),
        };
    });

    /// <summary>Null for one that can't be: a time of zeros, or later than the feed itself.</summary>
    private static DateTimeOffset? Logon(JsonElement pilot, DateTimeOffset? made) =>
        Time(Text(pilot, "logon_time")) is { Year: > 2000 } at && !(at > made) ? at : null;

    /// <summary>Without a callsign or a frequency, and not said to be an observer.</summary>
    private static bool Unread(JsonElement controller) => (Text(controller, "callsign") is null || Text(controller, "frequency") is null)
        && Text(controller, "facility") != "0" && Text(controller, "frequency") != NoFrequency;

    /// <summary>"XEXA_ATIS", or "XEXA_D_ATIS" and "XEXA_A_ATIS" where the two differ. Any other is no airport's.</summary>
    private static (string Airport, AtisFor For)? AtisOf(string callsign) => callsign.ToUpperInvariant().Split('_') switch
    {
        [var airport, "ATIS"] => (airport, AtisFor.Both),
        [var airport, "D", "ATIS"] => (airport, AtisFor.Departure),
        [var airport, "A", "ATIS"] => (airport, AtisFor.Arrival),
        _ => null,
    };

    public static ImmutableList<NetworkAtis>? Atis(string json) => Read(json, root => Array(root) is { } list
        ? List(list, a => Text(a, "callsign") is { } callsign && AtisOf(callsign) is var (airport, whose)
            ? new NetworkAtis(callsign, airport, whose, Text(a, "atis_code"), Get(a, "text_atis") is { ValueKind: JsonValueKind.Array } lines
                ? string.Join(' ', lines.EnumerateArray().Where(l => l.ValueKind == JsonValueKind.String).Select(l => l.GetString()))
                : Text(a, "text_atis") ?? "")
            : null).ToImmutableList()
        : null);

    public static ImmutableList<FiledPlan>? Filings(string json) => Read(json, root => Array(root) is { } list
        ? List(list, f => f.ValueKind == JsonValueKind.Object
            ? new FiledPlan(Text(f, "callsign"), Text(f, "dep"), Text(f, "arr"), Text(f, "alt") ?? "", Text(f, "altitude"), Text(f, "aircraft"),
                Text(f, "route"), Time(Text(f, "filed"))) { OffBlock = Text(f, "deptime") }
            : null).ToImmutableList()
        : null);

    public static NetworkFlights? HistoryPage(string json) => Read(json, root =>
    {
        if ((Get(root, "items") is { ValueKind: JsonValueKind.Array } items ? items : Array(root)) is not { } list) return null;
        return new NetworkFlights(
            [.. List(list, e => e.ValueKind == JsonValueKind.Object
                ? new NetworkFlight(Text(e, "id"), Text(e, "callsign"), Time(Text(e, "start")), Time(Text(e, "end")), Text(e, "callsign")?.Contains('_') == true)
                : null)],
            list.GetArrayLength(),
            Get(root, "count") is { ValueKind: JsonValueKind.Number } n && n.TryGetInt32(out var count) && count >= 0 ? count : null,
            json.Length);
    });

    public static PastFilings? HistoryFilings(string json) => Read(json, root => Array(root) is { } list
        ? new PastFilings([.. List(list, f => f.ValueKind == JsonValueKind.Object
            ? new PastFiling(Text(f, "connection_id") is { } on and not "0" ? on : null, Text(f, "callsign"), Text(f, "dep"), Text(f, "arr"), Time(Text(f, "filed")))
            : null)], json.Length)
        : null);

    /// <summary>The member's hours; only the pilot's are read.</summary>
    public static PilotTime? Stats(string json) => Read(json, root => root.ValueKind == JsonValueKind.Object
        ? new PilotTime(Get(root, "pilot") is { ValueKind: JsonValueKind.Number } n && n.TryGetDouble(out var hours) ? hours : null, json.Length)
        : null);

    /// <summary>One filed without an alternate has none, whichever way VATSIM leaves it out.</summary>
    private static FiledPlan FeedPlan(JsonElement plan, string? callsign, string? updated) => new(
        callsign, Text(plan, "departure"), Text(plan, "arrival"), Text(plan, "alternate") ?? "", Text(plan, "altitude"),
        Text(plan, "aircraft_short") ?? Text(plan, "aircraft"), Text(plan, "route"), Time(updated)) { OffBlock = Text(plan, "deptime") };

    /// <summary>Whatever is odd in the text, it is the text that can't be read: no fault of the plugin's.</summary>
    internal static T? Read<T>(string json, Func<JsonElement, T?> read) where T : class
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return read(doc.RootElement);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or FormatException or OverflowException
            or KeyNotFoundException or IndexOutOfRangeException) { return null; }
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
