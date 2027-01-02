using System.Text.Json;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Booking.Lists;

/// <summary>The flights from one airport, as the airline's pages had them: the same for every pilot of the airline there.</summary>
/// <param name="ReadAt">By the PC's clock.</param>
public sealed record KeptList(string Icao, DateTimeOffset ReadAt, bool Cut, IReadOnlyList<AirlineRow> Rows);

/// <summary>
/// The flights read last, by airport, from one start to the next. It never holds who the pilot is, a booking, their airlines, an
/// aircraft, an event or a notice: only a live page may say those.
/// </summary>
/// <param name="airline">The airline's plugin: the file goes by its id, and its manifest declares it for the reset.</param>
public sealed class AirlineListsFile(string folder, string airline, Action<string> log)
{
    public const string FileEnd = "-lists.json";
    public const int Version = 1, MostAirports = 8;
    private const long Longest = 8_000_000;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Stored(int Version, string Host, string? Airline, IReadOnlyList<KeptList> Airports);

    private string Path_ => Path.Combine(folder, airline + FileEnd);

    public KeptList? Load(string host, string icao) => Read(host)?.Airports.FirstOrDefault(a => a.Icao == icao);

    /// <param name="name">What the airline is called as read. Another one than before: nothing kept is this airline's.</param>
    public void Keep(string host, string? name, KeptList list)
    {
        var before = Read(host) is { } held && held.Airline == name ? held.Airports : [];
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
        foreach (var path in new[] { Path_, Path_ + ".tmp" })
        {
            try { File.Delete(path); }
            catch (DirectoryNotFoundException) { }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log($"The airline's flights kept were not removed: {e.GetType().Name}"); }
        }
    }

    /// <summary>Whole or not at all: anything else than what this version writes for this address is removed.</summary>
    private Stored? Read(string host)
    {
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
