using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.Core.Network;

namespace WayPoint.Core.Events;

public sealed record EventRoute(string From, string To);

/// <summary>One VATSIM network event as myVATSIM publishes it. A value the answer does not have is null or empty.</summary>
public sealed record NetworkEvent(int Id, string? Type, string Name, string? Link, IReadOnlyList<string> Airports, IReadOnlyList<EventRoute> Routes,
    DateTimeOffset Start, DateTimeOffset End, string? Description);

/// <summary>Where a reading of events stands. The page has words for each (src/web/src/events.ts).</summary>
public enum EventsAt { None, Reading, Ready, SignedOut, Unreadable, NoAnswer, NoWindow, Limited, ChooseAirline, RobotCheck }

/// <summary>What the events feed said: the events, and when they were read. A stored copy keeps its time.</summary>
public sealed record NetworkEventsRead(IReadOnlyList<NetworkEvent> Events, DateTimeOffset ReadAt);

public interface IVatsimEventsSource
{
    Task<VatsimRead<NetworkEventsRead>> ReadEventsAsync(CancellationToken ct);
}

/// <summary>The events feed, read tolerantly: an event that can't be read is dropped, not the answer. Pure.</summary>
public static partial class EventsDocument
{
    public const int MostEvents = 300;

    [GeneratedRegex("^[A-Z0-9]{4}$")]
    private static partial Regex Icao();

    public static bool IsIcao(string? text) => text is not null && Icao().IsMatch(text);

    public static IReadOnlyList<NetworkEvent>? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var list = root.ValueKind == JsonValueKind.Array ? root
                : root.ValueKind == JsonValueKind.Object && root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array ? data
                : (JsonElement?)null;
            if (list is not { } items) return null;
            return items.EnumerateArray().Select(One).OfType<NetworkEvent>().Take(MostEvents).ToList();
        }
        catch (JsonException) { return null; }
    }

    private static NetworkEvent? One(JsonElement e)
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
                .Where(x => IsIcao(x.Item1) && IsIcao(x.Item2)).Select(x => new EventRoute(x.Item1!, x.Item2!)).Distinct().ToList()
            : [];
        var link = Text(e, "link") is { } l && Uri.TryCreate(l, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.UserInfo == "" ? u.ToString() : null;
        var description = Text(e, "short_description") is { } d ? Plain(d) : null;
        return new(id, Text(e, "type"), Cut(name, 120), link, airports, routes, start, end, description is { Length: > 0 } ? Cut(description, 400) : null);
    }

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tags();

    private static string Plain(string html) => System.Net.WebUtility.HtmlDecode(Tags().Replace(html, " ")).Trim();

    private static string Cut(string text, int most) => text.Length <= most ? text : text[..most];

    private static JsonElement? Get(JsonElement of, string name) =>
        of.ValueKind == JsonValueKind.Object && of.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null ? v : null;

    private static string? Text(JsonElement of, string name) => Get(of, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

    private static DateTimeOffset? Time(string? text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t) ? t : null;

    /// <summary>The stored copy: the events and when they were read.</summary>
    public static string Store(NetworkEventsRead read) => JsonSerializer.Serialize(new Stored(read.ReadAt, read.Events));

    public static NetworkEventsRead? Restore(string json)
    {
        try
        {
            var stored = JsonSerializer.Deserialize<Stored>(json);
            return stored?.Events is { } events ? new(events.Where(e => e.Name is not null).ToList(), stored.ReadAt) : null;
        }
        catch (JsonException) { return null; }
    }

    private sealed record Stored(DateTimeOffset ReadAt, IReadOnlyList<NetworkEvent> Events);
}

/// <summary>When an event counts, and where ATC is on. Pure.</summary>
public static class EventRules
{
    /// <summary>How far ahead an event counts: one that starts within it, or is on now.</summary>
    public static readonly TimeSpan Ahead = TimeSpan.FromHours(2);

    public static bool Relevant(NetworkEvent e, DateTimeOffset now) => e.Start <= now + Ahead && e.End >= now;

    private static readonly string[] Facilities = ["DEL", "GND", "TWR", "APP", "DEP", "CTR"];

    /// <summary>
    /// The facilities on at each airport, by the callsign's prefix: "EHAM_TWR", "EHAM_N_APP". A prefix that is not an
    /// airport's ICAO, such as a centre's FIR, says nothing of any airport: it is left out rather than guessed.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> AtcOnline(IEnumerable<NetworkController> controllers)
    {
        var at = new Dictionary<string, SortedSet<int>>();
        foreach (var c in controllers)
        {
            var parts = c.Callsign.ToUpperInvariant().Split('_', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 || !EventsDocument.IsIcao(parts[0])) continue;
            var kind = Array.IndexOf(Facilities, parts[^1]);
            if (kind < 0) continue;
            if (!at.TryGetValue(parts[0], out var set)) at[parts[0]] = set = [];
            set.Add(kind);
        }
        return at.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)p.Value.Select(i => Facilities[i]).ToList());
    }
}

/// <summary>
/// The events feed as wayPoint holds it: read at most once an hour, with a stored copy on disk that keeps its time,
/// so the age can be shown. A failed read keeps the copy and is tried once more after a minute, then hourly.
/// </summary>
public sealed class NetworkEventsCache(IVatsimEventsSource source, TimeProvider clock, string? file, Action<string>? log = null)
{
    public static readonly TimeSpan Every = TimeSpan.FromHours(1);
    public static readonly TimeSpan AfterFailure = TimeSpan.FromMinutes(1);

    private readonly SemaphoreSlim _one = new(1, 1);
    private NetworkEventsRead? _held;
    /// <summary>No reading by itself before it.</summary>
    private DateTimeOffset _next = DateTimeOffset.MinValue;
    private int _tries, _failures;
    private bool _loaded;
    private EventsAt _at = EventsAt.None;

    public (EventsAt At, NetworkEventsRead? Read) Held => (_at, _held);

    /// <summary>Reads again when it is time to; otherwise serves what is held.</summary>
    public async Task<(EventsAt At, NetworkEventsRead? Read)> GetAsync(CancellationToken ct)
    {
        await _one.WaitAsync(ct);
        try
        {
            Load();
            if (clock.GetUtcNow() >= _next) await Read(ct);
            return (_at, _held);
        }
        finally { _one.Release(); }
    }

    /// <summary>The pilot's press: reads now. One under way serves.</summary>
    /// <returns>False: no answer. What was held stays.</returns>
    public async Task<bool> ReadAsync(CancellationToken ct)
    {
        var tries = Volatile.Read(ref _tries);
        await _one.WaitAsync(ct);
        try
        {
            Load();
            if (tries == _tries) await Read(ct);
            return _failures == 0;
        }
        finally { _one.Release(); }
    }

    // Callers hold _one.
    private async Task Read(CancellationToken ct)
    {
        _failures++;
        _next = clock.GetUtcNow() + (_failures == 1 ? AfterFailure : Every);
        var answer = await source.ReadEventsAsync(ct);
        // Only now: whoever pressed while it ran is served by it.
        _tries++;
        if (answer is VatsimRead<NetworkEventsRead>.Got got)
        {
            (_held, _at, _failures, _next) = (got.Value, EventsAt.Ready, 0, clock.GetUtcNow() + Every);
            Save(got.Value);
            return;
        }
        _at = _held is null ? EventsAt.NoAnswer : EventsAt.Ready;
        log?.Invoke("VATSIM events: no answer");
    }

    private void Load()
    {
        if (_loaded) return;
        _loaded = true;
        if (file is null || !File.Exists(file)) return;
        try
        {
            if (EventsDocument.Restore(File.ReadAllText(file)) is { } copy) (_held, _at, _next) = (copy, EventsAt.Ready, copy.ReadAt + Every);
        }
        catch (IOException) { log?.Invoke("VATSIM events: the stored copy can't be read"); }
    }

    private void Save(NetworkEventsRead read)
    {
        if (file is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, EventsDocument.Store(read));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log?.Invoke("VATSIM events: the copy can't be stored"); }
    }
}
