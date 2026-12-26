using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Vatsim;

/// <summary>
/// Where VATSIM's positions are, from the outlines of two community projects, joined into one file by
/// tools/sectors/build-sectors.mjs (CC BY-SA 4.0, see THIRD-PARTY-NOTICES.md).
/// </summary>
public sealed class Sectors
{
    private const string Resource = "Vatsim/sectors.json.gz";
    private static readonly Lazy<Sectors> Once = new(() => Read(BuiltInFile.Unpacked(typeof(Sectors), Resource)));

    private sealed record Versions(string Vatspy, string Tracon);
    private sealed record Fir(string Id, string? Suffix, [property: JsonPropertyName("as")] string[][] Called, double[][][] Polygons);
    private sealed record Uir(string Prefix, string Name, string[] Firs);
    private sealed record Tracon(string Id, string Name, string[] Prefixes, string? Suffix, double[][][] Polygons);
    private sealed record Document(Versions Versions, Fir[] Firs, Uir[] Uirs, Tracon[] Tracons, Dictionary<string, string> Airports);

    /// <summary>By callsign prefix and suffix; the suffix is empty where the outline is for any.</summary>
    private readonly Dictionary<(string Prefix, string Suffix), (string Name, ImmutableList<Outline> Outlines)> _centres = [], _approaches = [];
    /// <summary>The centres' outlines by the two letters their names begin with, and by the one of <see cref="OneLetter"/>.</summary>
    private readonly Dictionary<string, ImmutableList<Outline>> _near;
    private readonly Dictionary<string, string> _airports;

    private Sectors(Document document)
    {
        static void Add(Dictionary<(string, string), (string, ImmutableList<Outline> Outlines)> to, string prefix, string? suffix, string name, Outline outline) =>
            to[(prefix, suffix ?? "")] = to.TryGetValue((prefix, suffix ?? ""), out var held) ? held with { Outlines = held.Outlines.Add(outline) } : (name, [outline]);
        var byId = new Dictionary<string, Outline>(StringComparer.Ordinal);
        List<Outline> firs = [];
        foreach (var fir in document.Firs)
        {
            var outline = new Outline(fir.Id, fir.Polygons);
            firs.Add(outline);
            if (fir.Suffix is null) byId[fir.Id] = outline;
            foreach (var called in fir.Called) Add(_centres, called[0], fir.Suffix, called[1], outline);
        }
        Areas = [.. firs];
        _near = firs.GroupBy(f => f.Id[..2]).ToDictionary(g => g.Key, g => g.ToImmutableList(), StringComparer.Ordinal);
        foreach (var letter in OneLetter) _near[$"{letter}"] = [.. firs.Where(f => f.Id[0] == letter)];
        foreach (var uir in document.Uirs)
            _centres.TryAdd((uir.Prefix, ""), (uir.Name, [.. uir.Firs.Where(byId.ContainsKey).Select(id => byId[id])]));
        foreach (var tracon in document.Tracons)
        {
            var outline = new Outline(tracon.Id, tracon.Polygons);
            foreach (var prefix in tracon.Prefixes) Add(_approaches, prefix, tracon.Suffix, tracon.Name, outline);
        }
        _airports = document.Airports;
    }

    /// <summary>The outlines of all centres.</summary>
    public ImmutableList<Outline> Areas { get; }

    /// <summary>The approaches' outlines, each with the airport its callsign names.</summary>
    public IEnumerable<(string Airport, ImmutableList<Outline> Outlines)> Approaches =>
        _approaches.Select(a => (AirportOf(a.Key.Prefix.Split('_')[0]), a.Value.Outlines)).Where(a => a.Item1 is not null).Select(a => (a.Item1!, a.Outlines));

    private string? AirportOf(string prefix) => _airports.GetValueOrDefault(prefix) ?? (prefix.Length == 4 ? prefix : null);

    /// <summary>The outlines that come with wayPoint, read when they are first asked for.</summary>
    public static Sectors Shipped() => Once.Value;

    public static Sectors Read(byte[] json) => new(JsonSerializer.Deserialize<Document>(json, JsonSerializerOptions.Web) ?? throw new JsonException("no sectors"));

    /// <summary>Null for one that serves no area: an ATIS, a supervisor.</summary>
    public StationPlace? Place(NetworkStation station)
    {
        var parts = station.Name.ToUpperInvariant().Split('_');
        var centre = station.Kind is NetworkStationKind.Centre or NetworkStationKind.FlightService;
        var approach = station.Kind is NetworkStationKind.Approach or NetworkStationKind.Departure;
        if (!centre && !approach && station.Kind is not (NetworkStationKind.Delivery or NetworkStationKind.Ground or NetworkStationKind.Tower)) return null;
        var airport = centre ? null : AirportOf(parts[0]);
        if (!centre && !approach) return new(station.Name, null, airport, [], []);
        var (from, suffixes) = centre ? (_centres, new[] { parts[^1], "" }) : (_approaches, parts[^1] == "DEP" ? ["DEP", "APP", ""] : ["APP", ""]);
        for (var length = parts.Length - 1; length > 0; length--)
            foreach (var suffix in suffixes)
                if (from.TryGetValue((string.Join('_', parts.Take(length)), suffix), out var found))
                    return found.Outlines.IsEmpty ? Unplaced(station.Name, found.Name, airport, parts[0]) : new(station.Name, found.Name, airport, found.Outlines, []);
        return Unplaced(station.Name, null, airport, parts[0]);
    }

    private StationPlace Unplaced(string station, string? called, string? airport, string prefix)
    {
        var near = Near(airport, prefix);
        return new(station, called, airport, [], near) { Alike = near.IsEmpty && prefix.Length >= 2 ? _near.GetValueOrDefault(prefix[..2]) ?? [] : [] };
    }

    /// <summary>
    /// The United States, Canada and Australia: their codes share one letter only, and the second says nothing of where a centre's
    /// outline is.
    /// </summary>
    private const string OneLetter = "KCY";

    /// <summary>The areas of the region an ICAO code names. Empty for any other callsign: its letters say nothing of where it is.</summary>
    /// <param name="airport">The one it serves, if it is one's.</param>
    private ImmutableList<Outline> Near(string? airport, string prefix)
    {
        var code = airport ?? prefix;
        // A code from the file may hold digits; one that is only the callsign's has to look like one.
        if (code == prefix && !(code.Length == 4 && code.All(char.IsAsciiLetterUpper) && (code[0] != 'C' || code[1] is 'Y' or 'Z'))) return [];
        return _near.GetValueOrDefault(OneLetter.Contains(code[0]) ? code[..1] : code[..2]) ?? [];
    }
}
