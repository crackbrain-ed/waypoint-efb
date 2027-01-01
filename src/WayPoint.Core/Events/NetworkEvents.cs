using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.Core.Network;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Events;

public sealed record EventRoute(string From, string To);

/// <summary>One event of the network as it publishes it. A value the answer does not have is null or empty.</summary>
public sealed record NetworkEvent(int Id, string? Type, string Name, string? Link, IReadOnlyList<string> Airports, IReadOnlyList<EventRoute> Routes,
    DateTimeOffset Start, DateTimeOffset End, string? Description);

/// <summary>Where a reading of events stands. The page has words for each (src/web/src/events.ts).</summary>
public enum EventsAt { None, Reading, Ready, SignedOut, Unreadable, NoAnswer, NoWindow, Limited, ChooseAirline, RobotCheck, NotInUse, NoticesFirst }

/// <summary>What the events feed said: the events, and when they were read. A stored copy keeps its time.</summary>
public sealed record NetworkEventsRead(IReadOnlyList<NetworkEvent> Events, DateTimeOffset ReadAt);

public interface INetworkEventsSource
{
    Task<NetworkRead<NetworkEventsRead>> ReadEventsAsync(CancellationToken ct);
}

/// <summary>The network's events as wayPoint stores them. Pure.</summary>
public static partial class EventsDocument
{
    [GeneratedRegex("^[A-Z0-9]{4}$")]
    private static partial Regex Icao();

    public static bool IsIcao(string? text) => text is not null && Icao().IsMatch(text);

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

    /// <summary>The kinds told, in their order, each with the page's word for it.</summary>
    private static readonly (NetworkStationKind Kind, string Code)[] Facilities =
        [(NetworkStationKind.Delivery, "DEL"), (NetworkStationKind.Ground, "GND"), (NetworkStationKind.Tower, "TWR"), (NetworkStationKind.Approach, "APP"),
            (NetworkStationKind.Departure, "DEP"), (NetworkStationKind.Centre, "CTR")];

    /// <summary>
    /// The facilities on at each airport, by the code the station's name begins with. One that is not an
    /// airport's ICAO, such as a centre's FIR, says nothing of any airport: it is left out rather than guessed.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> AtcOnline(IEnumerable<NetworkStation> stations)
    {
        var at = new Dictionary<string, SortedSet<int>>();
        foreach (var s in stations)
        {
            if (s.Airport is not { } airport || !EventsDocument.IsIcao(airport)) continue;
            var kind = Array.FindIndex(Facilities, f => f.Kind == s.Kind);
            if (kind < 0) continue;
            if (!at.TryGetValue(airport, out var set)) at[airport] = set = [];
            set.Add(kind);
        }
        return at.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)p.Value.Select(i => Facilities[i].Code).ToList());
    }
}

/// <summary>
/// The events feed as wayPoint holds it: read at most once an hour, with a stored copy on disk that keeps its time,
/// so the age can be shown. A failed read keeps the copy and is tried once more after a minute, then hourly.
/// </summary>
/// <param name="network">Its name, for the log.</param>
public sealed class NetworkEventsCache(INetworkEventsSource source, TimeProvider clock, string? file, Action<string>? log = null, string network = "Network")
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
        if (answer is NetworkRead<NetworkEventsRead>.Got got)
        {
            (_held, _at, _failures, _next) = (got.Value, EventsAt.Ready, 0, clock.GetUtcNow() + Every);
            Save(got.Value);
            return;
        }
        _at = _held is null ? EventsAt.NoAnswer : EventsAt.Ready;
        log?.Invoke($"{network} events: no answer");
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
        catch (IOException) { log?.Invoke($"{network} events: the stored copy can't be read"); }
    }

    private void Save(NetworkEventsRead read)
    {
        if (file is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, EventsDocument.Store(read));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log?.Invoke($"{network} events: the copy can't be stored"); }
    }
}
