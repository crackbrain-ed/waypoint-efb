using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace WayPoint.Core.Airports;

/// <summary>One end of a runway, as the file gives it. Null fields are not known: the source leaves them empty.</summary>
/// <param name="Name">Two digits, and L, C or R where there is one: "06", "24L".</param>
/// <param name="Lat">Where the runway itself begins at this end. A displaced threshold lies <paramref name="DisplacedFt"/> further on.</param>
/// <param name="FarLat">The position of the other end: the centreline runs from here to there.</param>
/// <param name="TrueHeading">Degrees from true north, never magnetic, in the direction of a landing on this end.</param>
/// <param name="Surface">The source's own words, "ASP" or "Grass": no fixed list, at most 40 characters.</param>
public sealed record RunwayEnd(string Airport, string Name, double Lat, double Lon, double FarLat, double FarLon,
    double? TrueHeading, double? DisplacedFt, double? LengthFt, double? WidthFt, string? Surface);

/// <summary>
/// The runways of the airports wayPoint ships: a trimmed OurAirports file (Public Domain) inside the core. It is read once,
/// when the first airport is asked for. A file that is missing or damaged gives no runways and one line in the log.
/// </summary>
public sealed partial class RunwayDirectory
{
    public const string Resource = "WayPoint.Core.Airports.runways.tsv.gz";

    /// <summary>What the file may be at most, unpacked. The real one stays well under each.</summary>
    public const int MaxBytes = 8 * 1024 * 1024, MaxLines = 60_000, MaxLineLength = 400;

    private const double ShortestFt = 500, LongestFt = 25_000, WidestFt = 1_000, SamePlaceFt = 250, FeetPerNm = 6076.12;

    private sealed record Held(string Source, int Runways, Dictionary<string, RunwayEnd[]> Ends);
    private static readonly Held Nothing = new("", 0, []);

    private readonly Lazy<Held> _held;

    /// <param name="open">Opens the generator's gzip file; null when there is none.</param>
    public RunwayDirectory(Func<Stream?> open, Action<string>? log = null) => _held = new(() => Load(open, log));

    /// <summary>The file shipped inside the core. Nothing is read yet.</summary>
    public static RunwayDirectory Shipped(Action<string>? log = null) =>
        new(() => typeof(RunwayDirectory).Assembly.GetManifestResourceStream(Resource), log);

    /// <summary>Knows no runway. For tests.</summary>
    public static RunwayDirectory Empty { get; } = new(() => null);

    /// <summary>The file was read, or its read was tried.</summary>
    public bool WasRead => _held.IsValueCreated;
    /// <summary>The source line of the file, as the generator wrote it; empty without a file.</summary>
    public string Source => _held.Value.Source;
    /// <summary>How many runways, each with two ends.</summary>
    public int Count => _held.Value.Runways;

    /// <summary>The runway ends of an airport, both ends of a runway beside each other. Empty when none is known.</summary>
    public IReadOnlyList<RunwayEnd> Ends(string? icao) =>
        icao is not null && _held.Value.Ends.TryGetValue(icao.Trim().ToUpperInvariant(), out var ends) ? ends : [];

    /// <summary>The runway ends of every airport that has one within <paramref name="nm"/> of a position.</summary>
    public IReadOnlyList<RunwayEnd> Near(double lat, double lon, double nm) => _held.Value.Ends.Values
        .Where(ends => ends.Any(e => Math.Abs(e.Lat - lat) * 60 <= nm + 1 && Sim.Geo.DistanceNm(lat, lon, e.Lat, e.Lon) <= nm))
        .SelectMany(ends => ends).ToList();

    private static Held Load(Func<Stream?> open, Action<string>? log)
    {
        try
        {
            using var stream = open();
            if (stream is not null) return Read(stream);
            log?.Invoke("Runways: the list is not in this build, no runway is known");
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            log?.Invoke($"Runways: the list could not be read, no runway is known: {e.Message}");
        }
        return Nothing;
    }

    private static Held Read(Stream gzip)
    {
        var source = "";
        int said = -1, lines = 0, runways = 0;
        var ends = new Dictionary<string, List<RunwayEnd>>(StringComparer.Ordinal);
        using var reader = new StringReader(Unpack(gzip));
        for (var line = reader.ReadLine(); line is not null; line = reader.ReadLine())
        {
            if (++lines > MaxLines) throw new InvalidDataException("too many lines");
            if (line.Length > MaxLineLength) throw new InvalidDataException("a line is too long");
            if (line.StartsWith('#'))
            {
                if (lines > 1) continue;
                source = line.TrimStart('#', ' ');
                if (Said().Match(line) is { Success: true } m) said = int.Parse(m.Groups[1].ValueSpan, CultureInfo.InvariantCulture);
                continue;
            }
            if (line.Length == 0) continue;
            runways++;
            if (Runway(line.Split('\t')) is not var (one, other)) continue;
            if (!ends.TryGetValue(one.Airport, out var held)) ends[one.Airport] = held = [];
            held.Add(one);
            held.Add(other);
        }
        // The first line says how many there are: a file that lost its end is not taken for a whole one.
        if (runways != said) throw new InvalidDataException("it does not hold as many runways as it says");
        return new(source, ends.Values.Sum(e => e.Count) / 2, ends.ToDictionary(e => e.Key, e => e.Value.ToArray(), StringComparer.Ordinal));
    }

    /// <summary>The text, never more of it than the limit, whatever the packed file claims to hold.</summary>
    private static string Unpack(Stream gzip)
    {
        using var unzip = new GZipStream(gzip, CompressionMode.Decompress);
        using var text = new MemoryStream();
        var part = new byte[81920];
        for (var n = unzip.Read(part); n > 0; n = unzip.Read(part))
        {
            if (text.Length + n > MaxBytes) throw new InvalidDataException("it is too large");
            text.Write(part, 0, n);
        }
        return Encoding.UTF8.GetString(text.GetBuffer(), 0, (int)text.Length);
    }

    /// <summary>Both ends of one line, or null: a runway with one wrong value is left out whole.</summary>
    private static (RunwayEnd, RunwayEnd)? Runway(string[] f)
    {
        if (f.Length != 14 || !AirportDirectory.IsCode(f[0])) return null;
        if (!Field(f[1], ShortestFt, LongestFt, out var length) || !Field(f[2], 1, WidestFt, out var width)) return null;
        var surface = f[3].Length == 0 ? null : f[3];
        if (surface is not null && !SurfaceShape().IsMatch(surface)) return null;
        if (End(f.AsSpan(4, 5)) is not { } a || End(f.AsSpan(9, 5)) is not { } b) return null;
        if (Sim.Geo.DistanceNm(a.Lat, a.Lon, b.Lat, b.Lon) * FeetPerNm < SamePlaceFt) return null;
        return (new(f[0], a.Name, a.Lat, a.Lon, b.Lat, b.Lon, a.Heading, a.Displaced, length, width, surface),
            new(f[0], b.Name, b.Lat, b.Lon, a.Lat, a.Lon, b.Heading, b.Displaced, length, width, surface));
    }

    private static (string Name, double Lat, double Lon, double? Heading, double? Displaced)? End(ReadOnlySpan<string> f) =>
        NameShape().IsMatch(f[0])
        && Field(f[1], -90, 90, out var lat) && lat is { } y && Field(f[2], -180, 180, out var lon) && lon is { } x
        && Field(f[3], 0, 360, out var heading) && Field(f[4], 0, LongestFt, out var displaced)
            ? (f[0], y, x, heading, displaced) : null;

    /// <summary>An empty field is a value that is not known. False: it is no number, or outside what it can be.</summary>
    private static bool Field(string s, double min, double max, out double? value)
    {
        value = null;
        if (s.Length == 0) return true;
        if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || !(v >= min && v <= max)) return false;
        value = v;
        return true;
    }

    [GeneratedRegex(@" ([0-9]{1,6}) runways\.$", RegexOptions.CultureInvariant)]
    private static partial Regex Said();
    [GeneratedRegex(@"\A(0[1-9]|[12][0-9]|3[0-6])[LCR]?\z", RegexOptions.CultureInvariant)]
    private static partial Regex NameShape();
    [GeneratedRegex(@"\A[A-Za-z0-9 ,.()/+-]{1,40}\z", RegexOptions.CultureInvariant)]
    private static partial Regex SurfaceShape();
}
