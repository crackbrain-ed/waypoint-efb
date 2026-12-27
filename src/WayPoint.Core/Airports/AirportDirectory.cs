using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace WayPoint.Core.Airports;

/// <summary>An airport as the file or a plan gives it. Null fields are not known.</summary>
/// <param name="Size">0 large, 1 medium, 2 small, 3 seaplane base, 4 known only from a plan.</param>
public sealed record Airport(string Icao, string? Iata, string? Name, string? City, string? Country, string? CountryName,
    double? Lat, double? Lon, int Size);

/// <summary>
/// The airports wayPoint knows: the shipped OurAirports file (Public Domain), read once at start-up, and the names the
/// plans gave. A plan's name wins over the file's; a plan's airport the file lacks is added. Nothing is guessed.
/// </summary>
public sealed class AirportDirectory
{
    public const string Resource = "WayPoint.Core.Airports.airports.tsv.gz";

    private readonly Dictionary<string, Airport> _file;
    private readonly ConcurrentDictionary<string, string> _planNames = new(StringComparer.Ordinal);
    private readonly (Airport Airport, string Code, string Iata, string Name, string City, string Country)[] _keys;

    /// <summary>The source line of the file, as the generator wrote it.</summary>
    public string Source { get; }
    public int Count => _file.Count;

    private AirportDirectory(Dictionary<string, Airport> file, string source)
    {
        (_file, Source) = (file, source);
        _keys = [.. file.Values.Select(a => (a, a.Icao, a.Iata ?? "", Fold(a.Name), Fold(a.City), Fold(a.CountryName)))];
    }

    /// <summary>No file: only what plans say. For a build without the file, and for tests.</summary>
    public static AirportDirectory Empty { get; } = new([], "");

    /// <summary>The file shipped inside the core.</summary>
    public static AirportDirectory Shipped()
    {
        using var stream = typeof(AirportDirectory).Assembly.GetManifestResourceStream(Resource)
            ?? throw new InvalidOperationException($"{Resource} is not in the build");
        return Read(stream);
    }

    /// <summary>Reads the generator's gzip file: a header, the countries, then one airport per line.</summary>
    public static AirportDirectory Read(Stream gzip)
    {
        using var unzip = new GZipStream(gzip, CompressionMode.Decompress);
        using var reader = new StreamReader(unzip, Encoding.UTF8);
        var countries = new Dictionary<string, string>(StringComparer.Ordinal);
        var airports = new Dictionary<string, Airport>(StringComparer.Ordinal);
        var source = "";
        var part = 0;
        for (var line = reader.ReadLine(); line is not null; line = reader.ReadLine())
        {
            if (line.Length == 0) continue;
            if (line.StartsWith('#'))
            {
                if (part == 0) source = line.TrimStart('#', ' ');
                part++;
                continue;
            }
            var f = line.Split('\t');
            if (part == 2 && f.Length == 2) countries[f[0]] = f[1];
            else if (part >= 3 && f.Length == 8 && IsCode(f[0]))
            {
                var country = Blank(f[4]);
                airports[f[0]] = new(f[0], Blank(f[1]), Blank(f[2]), Blank(f[3]), country,
                    country is not null && countries.TryGetValue(country, out var n) ? n : null,
                    Number(f[5]), Number(f[6]), f[7] switch { "L" => 0, "M" => 1, "S" => 2, _ => 3 });
            }
        }
        return new(airports, source);
    }

    private static string? Blank(string s) => s.Length == 0 ? null : s;
    private static double? Number(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    public static bool IsCode(string? s) => s is { Length: 4 } && s.All(c => c is >= 'A' and <= 'Z');

    /// <summary>What a plan called an airport. A blank name is no name.</summary>
    public void Learn(string? icao, string? name)
    {
        if (!IsCode(icao) || string.IsNullOrWhiteSpace(name)) return;
        _planNames[icao!] = name.Trim();
    }

    /// <summary>The airport of that code, with the plan's name where a plan gave one; null when nobody knows it.</summary>
    public Airport? Find(string? icao)
    {
        if (icao is null) return null;
        var code = icao.Trim().ToUpperInvariant();
        _file.TryGetValue(code, out var known);
        if (!_planNames.TryGetValue(code, out var planned)) return known;
        return known is null ? new(code, null, planned, null, null, null, null, null, 4) : known with { Name = planned };
    }

    /// <summary>
    /// Airports for what was typed: the exact ICAO code first, then the IATA code, then a name, city or country that
    /// starts with it, then one that holds it; larger airports first in each. Case and accents don't count.
    /// </summary>
    public IReadOnlyList<Airport> Search(string? typed, int max = 8)
    {
        var q = Fold(typed);
        if (q.Length == 0 || max <= 0) return [];
        var upper = q.ToUpperInvariant();
        var found = new List<(int Rank, Airport Airport)>();
        var taken = new HashSet<string>(StringComparer.Ordinal);
        void Add(int rank, Airport a)
        {
            if (taken.Add(a.Icao)) found.Add((rank, a));
        }
        // The plans' own airports, which the file may lack.
        foreach (var (code, name) in _planNames)
        {
            var n = Fold(name);
            var rank = code == upper ? 0 : n.StartsWith(q, StringComparison.Ordinal) ? 2 : n.Contains(q, StringComparison.Ordinal) ? 3 : -1;
            if (rank >= 0) Add(rank, Find(code)!);
        }
        foreach (var k in _keys)
        {
            var rank = k.Code == upper ? 0
                : k.Iata.Length > 0 && k.Iata == upper ? 1
                : k.Code.StartsWith(upper, StringComparison.Ordinal) && upper.Length >= 2 ? 2
                : Starts(k.Name, q) || Starts(k.City, q) || Starts(k.Country, q) ? 2
                : q.Length >= 3 && (k.Name.Contains(q, StringComparison.Ordinal) || k.City.Contains(q, StringComparison.Ordinal)) ? 3
                : -1;
            if (rank >= 0) Add(rank, Find(k.Code)!);
        }
        return [.. found.OrderBy(f => f.Rank).ThenBy(f => f.Airport.Size).ThenBy(f => f.Airport.Icao, StringComparer.Ordinal)
            .Take(max).Select(f => f.Airport)];
    }

    private Dictionary<string, string>? _byThreeLetters;

    /// <summary>
    /// The airport of a tower named by three letters, only where towers are named so (<see cref="NamedByThree"/>): the one around that has
    /// them as its IATA code, or after the K, P or C of its ICAO code; else one farther away, which says only that the tower is not here. Null when two around fit,
    /// which can't be told apart, and when none is known.
    /// </summary>
    /// <param name="around">The codes of the airports around.</param>
    public string? ByThreeLetters(string code, IReadOnlyList<string> around)
    {
        code = code.ToUpperInvariant();
        var here = around.Where(icao => NamedByThree(icao) && (icao[1..] == code || _file.GetValueOrDefault(icao)?.Iata == code)).Take(2).ToList();
        if (here.Count > 0) return here.Count == 1 ? here[0] : null;
        _byThreeLetters ??= _file.Values.Where(a => NamedByThree(a.Icao)).SelectMany(a => new[] { a.Icao[1..], a.Iata }.OfType<string>().Distinct().Select(three => (three, a.Icao)))
            .GroupBy(a => a.three, a => a.Icao, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        return _byThreeLetters.GetValueOrDefault(code);
    }

    /// <summary>
    /// Whether towers there may be named by three letters: the United States with its Pacific (K, P), Canada (C), Puerto Rico and the
    /// Virgin Islands (TJ, TI). The same three letters are often the IATA code of a field elsewhere in the world, which is never meant.
    /// </summary>
    public static bool NamedByThree(string icao) => icao is ['K' or 'P' or 'C', _, _, _] or ['T', 'J' or 'I', _, _];

    private int _nearScans;
    /// <summary>How many times <see cref="Near"/> went through the file.</summary>
    public int NearScans => Volatile.Read(ref _nearScans);

    /// <summary>
    /// The codes of the file's airports within that distance of the position, a plan's airport without a position left
    /// out, and one placed at exactly 0, 0 too: that is a placeholder, not a place.
    /// </summary>
    public IEnumerable<string> Near(double lat, double lon, double nm)
    {
        Interlocked.Increment(ref _nearScans);
        return Scan();
        IEnumerable<string> Scan()
        {
            // A degree of latitude is 60 nm: the rest are passed over before any distance is worked out.
            var band = nm / 60;
            foreach (var a in _file.Values)
                if (a is { Lat: { } aLat, Lon: { } aLon } && !(aLat == 0 && aLon == 0)
                    && Math.Abs(aLat - lat) <= band && Sim.Geo.DistanceNm(lat, lon, aLat, aLon) <= nm)
                    yield return a.Icao;
        }
    }

    /// <summary>A word of the field starts with what was typed: "example" finds "Example Field", "field" finds it too.</summary>
    private static bool Starts(string field, string q) =>
        field.StartsWith(q, StringComparison.Ordinal) || field.Contains(" " + q, StringComparison.Ordinal);

    /// <summary>Lower case, accents taken off, runs of space and punctuation made one space.</summary>
    public static string Fold(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var d = s.Trim().Normalize(NormalizationForm.FormD);
        var b = new StringBuilder(d.Length);
        var space = false;
        foreach (var c in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c))
            {
                if (space && b.Length > 0) b.Append(' ');
                b.Append(char.ToLowerInvariant(c));
                space = false;
            }
            else space = true;
        }
        return b.ToString();
    }
}
