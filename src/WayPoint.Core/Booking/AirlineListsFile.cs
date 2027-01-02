using System.Text.Json;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Booking.Lists;

/// <param name="ReadAt">By the PC's clock.</param>
public sealed record KeptList(string Icao, DateTimeOffset ReadAt, bool Cut, IReadOnlyList<AirlineRow> Rows)
{
    /// <summary>Whose flights they are; null: the site did not say. The file has it once, for all its airports.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? Airline { get; init; }
}

/// <summary>The flights read last, by airport, from one start to the next. Never who the pilot is, a booking, their airlines, an aircraft, an event or a notice.</summary>
public sealed class AirlineListsFile(string folder, string airline, Action<string> log)
{
    public const string FileEnd = "-lists.json";
    public const int Version = 1, MostAirports = 8;
    private const long Longest = 8_000_000;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private sealed record Stored(int Version, string Host, string? Airline, IReadOnlyList<KeptList> Airports);
    private string Path_ => Path.Combine(folder, airline + FileEnd);
    /// <summary>Beside a file that is to go and that another program holds: while it stands there the file is never read, after a restart too.</summary>
    private string Mark => Path_ + ".gone";
    private bool _owed = File.Exists(Path.Combine(folder, airline + FileEnd + ".gone"));

    public KeptList? Load(string host, string icao) => Read(host) is { } held && held.Airports.FirstOrDefault(a => a.Icao == icao) is { } list ? list with { Airline = held.Airline } : null;

    public void Keep(string host, string? name, KeptList? list)
    {
        var held = Read(host);
        // Flights read of another airline that can't be kept take those of the last one away, and a file that can't be read may be that one's.
        if (list is null && name is not null && held?.Airline != name) Drop();
        if (list is null || _owed) return;
        var before = held is not null && held.Airline == name ? held.Airports : [];
        var after = before.Where(a => a.Icao != list.Icao).Concat(list.Rows.Count > 0 ? [list] : []).OrderByDescending(a => a.ReadAt).Take(MostAirports).ToList();
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path_ + ".tmp", JsonSerializer.Serialize(new Stored(Version, host, name, after), Json));
            File.Move(Path_ + ".tmp", Path_, true);
            if (after.Count == 0) Drop();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"The airline's flights were not kept: {e.GetType().Name}");
            // What stands there may be another airline's.
            if (before.Count == 0) Drop();
        }
    }

    public void Drop()
    {
        string[] held = [Path_, Path_ + ".tmp"];
        if (!_owed && !held.Any(File.Exists)) return;
        var first = !_owed;
        _owed = true;
        try
        {
            // The mark comes first, so that a crash in between leaves no file that is believed.
            if (!File.Exists(Mark)) File.WriteAllText(Mark, "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (first) log($"The airline's flights to remove were not marked: {e.GetType().Name}"); }
        try
        {
            foreach (var path in held) File.Delete(path);
            // A file opened with leave to delete it stands there until it is closed.
            if (held.Any(File.Exists)) return;
            File.Delete(Mark);
            _owed = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (first) log($"The airline's flights kept are removed later: {e.GetType().Name}"); }
    }

    /// <summary>Removes what another program held when it was to go.</summary>
    public void DropOwed() { if (_owed) Drop(); }

    /// <summary>Whole or not at all: anything else than what this version writes for this address is removed.</summary>
    private Stored? Read(string host)
    {
        DropOwed();
        if (_owed) return null;
        try
        {
            if (!File.Exists(Path_)) return null;
            if (new FileInfo(Path_).Length <= Longest && JsonSerializer.Deserialize<Stored>(File.ReadAllText(Path_), Json) is { } held && IsWhole(held, host)) return held;
        }
        catch (JsonException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"The airline's flights kept could not be read: {e.GetType().Name}");
            return null;
        }
        Drop();
        return null;
    }

    private static bool IsWhole(Stored held, string host) => held is { Version: Version, Airports: { Count: <= MostAirports } airports } && string.Equals(held.Host, host, StringComparison.OrdinalIgnoreCase)
        && Fits(held.Airline) && airports.All(a => a is { Cut: false, Rows: { Count: > 0 and <= ListText.MostFlights } rows } && KnownAirports.IsCode(a.Icao) && rows.All(r => IsRow(r, a.Icao)));

    private static bool IsRow(AirlineRow? r, string icao) => r is { To: not null, Zones: { Count: <= AirlineLimits.MostZones } zones } && r.From == icao
        && zones.All(z => z is not null && Fits(z)) && new[] { r.To, r.Flight, r.Operator, r.Types, r.Departs, r.Arrives, r.Duration, r.Days }.All(Fits);

    private static bool Fits(string? text) => text is null or { Length: <= AirlineLimits.LongestText };
}
