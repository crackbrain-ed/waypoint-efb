using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WayPoint.Core.Network;

public enum StationKind { Centre, Approach, Tower }

/// <summary>An outline on the map, without heights: what it holds is only ever likely in the sector.</summary>
public sealed class Outline
{
    private readonly double[][][] _polygons;
    private readonly (double West, double South, double East, double North)[] _boxes;

    /// <param name="polygons">Each the rings of one area, the first its outside; a ring is longitude, latitude, and so on.</param>
    public Outline(string id, double[][][] polygons)
    {
        (Id, _polygons) = (id, polygons);
        _boxes = [.. polygons.Select(p =>
        {
            var (lons, lats) = (p[0].Where((_, i) => i % 2 == 0).ToList(), p[0].Where((_, i) => i % 2 == 1).ToList());
            return (lons.Min(), lats.Min(), lons.Max(), lats.Max());
        })];
    }

    public string Id { get; }

    public bool Holds(double lat, double lon)
    {
        for (var i = 0; i < _polygons.Length; i++)
        {
            var box = _boxes[i];
            if (lon < box.West || lon > box.East || lat < box.South || lat > box.North) continue;
            var inside = false;
            // Crossings of a line to the north, holes counted with the outside.
            foreach (var ring in _polygons[i])
                for (int a = 0, b = ring.Length - 2; a < ring.Length; b = a, a += 2)
                    if (ring[a] > lon != ring[b] > lon
                        && lat < (ring[b + 1] - ring[a + 1]) * (lon - ring[a]) / (ring[b] - ring[a]) + ring[a + 1]) inside = !inside;
            if (inside) return true;
        }
        return false;
    }
}

/// <summary>One ATC position online, and where it is. Without an outline that can't be told, except a tower's, by its airport.</summary>
/// <param name="Airport">The airport its callsign begins with, if it is one's.</param>
public sealed record Station(
    string Callsign, string Frequency, StationKind Kind, string? Name, string? Airport, IReadOnlyList<Outline> Outlines)
{
    public bool Holds(double lat, double lon) => Outlines.Any(o => o.Holds(lat, lon));
}

/// <summary>
/// Where VATSIM's positions are, from the outlines of two community projects, joined into one file by
/// tools/sectors/build-sectors.mjs (CC BY-SA 4.0, see THIRD-PARTY-NOTICES.md).
/// </summary>
public sealed class Sectors
{
    private const string Resource = "WayPoint.Core.Network.sectors.json.gz";
    private const string NoFrequency = "199.998";
    private static readonly Lazy<Sectors> Once = new(() =>
    {
        using var stream = typeof(Sectors).Assembly.GetManifestResourceStream(Resource)
            ?? throw new InvalidOperationException($"{Resource} is not in the build");
        return Read(stream);
    });

    private static readonly (string Suffix, StationKind Kind)[] Kinds =
    [
        ("DEL", StationKind.Tower), ("GND", StationKind.Tower), ("TWR", StationKind.Tower), ("APP", StationKind.Approach),
        ("DEP", StationKind.Approach), ("CTR", StationKind.Centre), ("FSS", StationKind.Centre),
    ];

    private sealed record Versions(string Vatspy, string Tracon);
    private sealed record Fir(string Id, string? Suffix, [property: JsonPropertyName("as")] string[][] Called, double[][][] Polygons);
    private sealed record Uir(string Prefix, string Name, string[] Firs);
    private sealed record Tracon(string Id, string Name, string[] Prefixes, string? Suffix, double[][][] Polygons);
    private sealed record Document(Versions Versions, Fir[] Firs, Uir[] Uirs, Tracon[] Tracons, Dictionary<string, string> Airports);

    /// <summary>By callsign prefix and suffix; the suffix is empty where the outline is for any.</summary>
    private readonly Dictionary<(string Prefix, string Suffix), (string Name, List<Outline> Outlines)> _centres = [], _approaches = [];
    private readonly List<Outline> _firs = [];
    private readonly Dictionary<string, string> _airports;

    private Sectors(Document document)
    {
        static void Add(Dictionary<(string, string), (string, List<Outline> Outlines)> to, string prefix, string? suffix, string name, Outline outline)
        {
            if (to.TryGetValue((prefix, suffix ?? ""), out var held)) held.Outlines.Add(outline);
            else to[(prefix, suffix ?? "")] = (name, [outline]);
        }
        var byId = new Dictionary<string, Outline>(StringComparer.Ordinal);
        foreach (var fir in document.Firs)
        {
            var outline = new Outline(fir.Id, fir.Polygons);
            _firs.Add(outline);
            if (fir.Suffix is null) byId[fir.Id] = outline;
            foreach (var called in fir.Called) Add(_centres, called[0], fir.Suffix, called[1], outline);
        }
        foreach (var uir in document.Uirs)
            _centres.TryAdd((uir.Prefix, ""), (uir.Name, [.. uir.Firs.Where(byId.ContainsKey).Select(id => byId[id])]));
        foreach (var tracon in document.Tracons)
        {
            var outline = new Outline(tracon.Id, tracon.Polygons);
            foreach (var prefix in tracon.Prefixes) Add(_approaches, prefix, tracon.Suffix, tracon.Name, outline);
        }
        _airports = document.Airports;
    }

    /// <summary>The outlines that come with wayPoint, read when they are first asked for.</summary>
    public static Sectors Shipped() => Once.Value;

    public static Sectors Read(Stream gzip)
    {
        using var unzip = new GZipStream(gzip, CompressionMode.Decompress);
        return new(JsonSerializer.Deserialize<Document>(unzip, JsonSerializerOptions.Web) ?? throw new InvalidDataException("no sectors"));
    }

    /// <summary>Null for what is not ATC: an observer, a supervisor, an ATIS.</summary>
    public Station? Place(NetworkController c)
    {
        var parts = c.Callsign.ToUpperInvariant().Split('_');
        var kind = Kinds.FirstOrDefault(k => k.Suffix == parts[^1]);
        if (kind.Suffix is null || parts.Length < 2 || c.Facility is < 1 or > 6 || c.Frequency == NoFrequency) return null;
        var airport = kind.Kind == StationKind.Centre ? null : _airports.GetValueOrDefault(parts[0]) ?? (parts[0].Length == 4 ? parts[0] : null);
        Station At(string? name, IReadOnlyList<Outline> outlines) => new(c.Callsign, c.Frequency, kind.Kind, name, airport, outlines);
        if (kind.Kind == StationKind.Tower) return At(null, []);
        var (from, suffixes) = kind.Kind == StationKind.Centre ? (_centres, new[] { kind.Suffix, "" })
            : (_approaches, kind.Suffix == "DEP" ? ["DEP", "APP", ""] : ["APP", ""]);
        for (var length = parts.Length - 1; length > 0; length--)
            foreach (var suffix in suffixes)
                if (from.TryGetValue((string.Join('_', parts.Take(length)), suffix), out var found)) return At(found.Name, found.Outlines);
        return At(null, []);
    }

    /// <summary>The centres' outlines around a point, whether or not one is online there.</summary>
    public IEnumerable<string> FirsAt(double lat, double lon) => _firs.Where(f => f.Holds(lat, lon)).Select(f => f.Id);
}
