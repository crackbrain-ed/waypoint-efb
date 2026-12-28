using System.Buffers.Binary;
using System.Text.Json;
using WayPoint.Core.Booking;
using WayPoint.Core.Recording;

namespace WayPoint.Tests.Net;

/// <param name="Track">Null: its readings were not read this time.</param>
internal sealed record KeptFlight(StoredFlight Flight, IReadOnlyList<EventRow> Events, IReadOnlyList<TrackRow>? Track)
{
    /// <summary>The pilot dispatched it, or it moved: from then on it is a flight. What began by itself at the stand is none yet.</summary>
    public bool Counts => Flight.Start is not null || Flight.Active;
}

/// <param name="Readable">False: there is a store, and nobody can read it.</param>
internal sealed record Kept(IReadOnlyList<KeptFlight> Flights, bool Readable = true)
{
    public KeptFlight? Of(string? id) => Flights.FirstOrDefault(f => f.Flight.Id == id);
}

/// <summary>Reads the files of one core from beside it, always a copy: the core is never kept from writing.</summary>
internal sealed class StoreEye(string folder) : IDisposable
{
    private const int All = 1000;
    private readonly TempFolder _copy = new();
    private (long, uint, bool) _read;
    private Kept? _kept;

    private string Db => Path.Combine(folder, Path.GetFileName(_copy.Db));

    /// <param name="track">With every reading. That takes long, so it is for a start, a crash and the end.</param>
    public Kept Read(bool track = false)
    {
        var file = new FileInfo(Db);
        if (!file.Exists) return new([]);
        var now = (file.Length, Changes(), track);
        if (_kept is not null && now == _read) return _kept;
        foreach (var end in new[] { "", "-journal" })
        {
            File.Delete(_copy.Db + end);
            if (File.Exists(Db + end)) File.Copy(Db + end, _copy.Db + end);
        }
        try
        {
            using var store = FlightStore.Open(_copy.Db, copyFirst: false);
            var ids = store.LoadRecent(All).Select(f => f.Id).ToList();
            if (store.LoadUnfinished() is { } open) ids.Add(open.Id);
            _kept = new([.. ids.Select(id => new KeptFlight(store.Load(id)!, store.LoadEvents(id), track ? store.LoadTrack(id) : null))]);
        }
        catch (StoreException) { return new([], false); }
        _read = now;
        return _kept;
    }

    // SQLite counts its writes in the head of the file. Windows is late with the file's time while somebody has it open.
    private uint Changes()
    {
        using var file = new FileStream(Db, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var head = new byte[28];
        return file.ReadAtLeast(head, head.Length, false) < head.Length ? 0 : BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(24));
    }

    /// <summary>Whether a press is written down, and not another one before it.</summary>
    /// <param name="last">The press of its kind before.</param>
    public bool Holds(Entry press, DateTimeOffset? last)
    {
        bool Its(DateTimeOffset? at) => at <= press.At && !(at <= last);
        if (press is { On: "airline", What: "book" } && Presses().Any(p => Its(p.At))) return true;
        var kept = Read();
        return press.On switch
        {
            "airline" => kept.Flights.Any(f => Its(f.Flight.State.Booking?.PressedAt)),
            "network" => kept.Flights.Any(f => Its(f.Flight.State.Filing?.PressedAt)),
            _ => kept.Flights.SelectMany(f => f.Events).Any(e => e.Kind == EventKind.TrackerPressed && Its(e.At) && StepOf(e) == JsonNamingPolicy.CamelCase.ConvertName(press.What)),
        };
    }

    private static string? StepOf(EventRow row) => row.Detail is { } detail ? JsonDocument.Parse(detail).RootElement.GetProperty("step").GetString() : null;

    private List<BookingPress> Presses()
    {
        var file = Path.Combine(folder, BookingPressFile.FileName);
        if (!File.Exists(file)) return [];
        try { return JsonSerializer.Deserialize<List<BookingPress>>(File.ReadAllText(file), JsonSerializerOptions.Web) ?? []; }
        catch (JsonException) { return []; }
    }

    public void Dispose() => _copy.Dispose();
}

/// <summary>Asks at every press that is made once whether its core had written it down, before anything outside answers it.</summary>
internal sealed class PressWatch(Func<string, StoreEye?> eyeOf)
{
    private readonly List<Entry> _unwritten = [];
    private readonly Dictionary<(string, string, string), DateTimeOffset> _last = [];

    public IReadOnlyList<Entry> Unwritten => _unwritten;

    public void Heard(Entry e)
    {
        if (e.Who == Ledger.Pilot || !Rule1.Once(e)) return;
        var kind = (e.Who, e.On, e.What);
        if (eyeOf(e.Who)?.Holds(e, _last.TryGetValue(kind, out var last) ? last : null) != true) _unwritten.Add(e);
        _last[kind] = e.At;
    }
}
