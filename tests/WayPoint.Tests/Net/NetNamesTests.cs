using System.Text.RegularExpressions;

namespace WayPoint.Tests.Net;

/// <summary>No name in the files of the invented evenings but an invented one. It lists what may stand there, so it holds no real name itself.</summary>
public sealed class NetNamesTests
{
    private const RegexOptions Anywhere = RegexOptions.CultureInvariant;

    /// <summary>Words of four capitals that are no airport: of data, of code and the invented types and marks.</summary>
    private const string Words = "MSFS|HTTP|HTML|JSON|ATIS|POST|NULL|INTO|FROM|WITH|SHOW|WHAT|HAND|CORE|XTWN|EXMP|OTHR";

    /// <summary>What a name of the kind looks like, and those of it that are invented.</summary>
    private static readonly (string Kind, Regex Like, Regex May)[] Kinds =
    [
        ("airport", new(@"(?<![A-Za-z0-9])[A-Z]{4}(?=\d{4}(?!\d)|(?![A-Za-z0-9]))", Anywhere), new($"^(XEX[A-E]|{Words})$")),
        ("callsign", new(@"(?<![A-Za-z0-9])[A-Z]{3}\d{1,4}[A-Z]{0,2}(?![A-Za-z0-9])", Anywhere), new(@"^((WPT|EXA|OEX|XMP)\d+|UTF8)$")),
        ("registration", new(@"(?<![A-Za-z0-9%])((?=[A-Z0-9]?[A-Z])[A-Z0-9]{1,2}-[A-Z0-9]{3,5}|N[1-9]\d{1,4}[A-Z]{0,2})(?![A-Za-z0-9])", Anywhere), new("^X-(EXMP|OTHR)$")),
        ("flight", new(@"(?<![A-Za-z0-9])(?=[A-Z0-9]?[A-Z])[A-Z0-9]{2,3} \d{2,4}(?![A-Za-z0-9.])", Anywhere), new("^(WPT|EXA|OEX|XMP) ")),
        ("id", new(@"(?<![\w.])\d{6,}(?![\w.])", Anywhere), new("^900")),
        ("host", new(@"(?<=https?://)[^/\s""'?{}]+|(?<![\w.@/])([a-z0-9-]+\.)+(com|net|org|io|app|gov|eu|uk|de|bg)(?![\w.(])", Anywhere),
            new(@"^(([\w-]+\.)*example(\.org|\.com|\.invalid)?|([\w-]+\.)*(simbrief\.com|vatsim\.net)|aviationweather\.gov|127\.0\.0\.1)(:\d+)?$")),
        ("address", new(@"[\w.+-]+@[\w-]+\.\w+|[\\/](Users|home)[\\/]+\w+", Anywhere), new("^$")),
        ("moment", new(@"20\d\d-\d\d-\d\dT", Anywhere), new("^2026-(01|03)-10T$")),
    ];

    // Data of the program, no name: a sector everybody can look up, and a week in seconds.
    private static readonly string[] Public = ["SUEO_FSS", "604800"];

    private static string Tests { get; } = Path.Combine(BuildOutputTests.Root(), "tests");
    private static IEnumerable<string> Files() =>
        Directory.GetFiles(Path.Combine(Tests, "fixtures", "net"), "*", SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(Path.Combine(Tests, "fixtures"), "returned-flight*"))
            .Concat(Directory.GetFiles(Path.Combine(Tests, "WayPoint.Tests", "Net"), "*.cs", SearchOption.AllDirectories));

    private static IEnumerable<string> Names(string text)
    {
        foreach (var known in Public) text = text.Replace(known, "", StringComparison.Ordinal);
        return Kinds.SelectMany(k => k.Like.Matches(text).Where(m => !k.May.IsMatch(m.Value)).Select(m => $"{k.Kind} {m.Value}"))
            .Concat(Places.Matches(text).Where(m => !Invented(m)).Select(m => $"position {m.Value}")).Distinct();
    }

    /// <summary>A latitude or a longitude by its name, or two numbers side by side as exact as a place.</summary>
    private static readonly Regex Places = new(
        @"(?<![a-z])(?:(?<lat>lat(?:itude)?)|lon(?:g|gitude)?)""?\s*[:=]\s*""?(?<one>-?\d+(\.\d+)?)|(?<![\d.])(?<one>-?\d{1,2}\.\d{3,})\s*[,/ ]\s*(?<two>-?\d{1,3}\.\d{3,})", Anywhere | RegexOptions.IgnoreCase);

    /// <summary>In the box round the invented airports, or where the sim is before it has a flight.</summary>
    private static bool Invented(Match place)
    {
        double Of(string group) => double.Parse(place.Groups[group].Value, System.Globalization.CultureInfo.InvariantCulture);
        bool Lat(double at) => at is 0 or (> -36 and < -33);
        bool Lon(double at) => at is 0 or (> -26 and < -6);
        return place.Groups["two"].Success ? place.Value == "-0.0000002, 90.0003" || (Lat(Of("one")) && Lon(Of("two"))) : place.Groups["lat"].Success ? Lat(Of("one")) : Lon(Of("one"));
    }

    /// <summary>A file by its name and by what stands in it.</summary>
    private static IEnumerable<string> In(string file, string text) => Names($"{file.Replace('\\', '/')}\n{text}");

    [Fact]
    public void Every_name_in_the_evenings_is_an_invented_one()
    {
        var files = Files().ToList();
        foreach (var part in new[] { "states.json", "versions.json", "returned-flight-second.jsonl", "World.cs", "pages.txt" }) Assert.Contains(files, f => Path.GetFileName(f) == part);
        Assert.Empty(files.SelectMany(f => In(Path.GetRelativePath(Tests, f), File.ReadAllText(f)).Select(n => $"{Path.GetRelativePath(Tests, f)}: {n}")));
    }

    /// <summary>It stands with the recording alone, or where a fault was found: it is no day of a flight.</summary>
    [Fact]
    public void A_day_stands_only_where_a_program_was_looked_at()
    {
        var day = new Regex(@"20\d\d-\d\d-\d\d(?!T)", Anywhere);
        Assert.Empty(Files().Where(f => !Regex.IsMatch(Path.GetFileName(f), "^KnownFaults") && !f.Contains($"{Path.DirectorySeparatorChar}recorded{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => day.Matches(Regex.Replace($"{Path.GetFileName(f)}\n{File.ReadAllText(f)}", @"[\w./-]+/[\w.-]*20\d\d-\d\d-\d\d#", "")).Select(m => $"{Path.GetRelativePath(Tests, f)}: {m.Value}")));
    }

    // Made of single letters and numbers, or this file would hold them.
    public static TheoryData<string, string> Planted => new()
    {
        { "airport", new string('Q', 4) }, { "airport", new string('Q', 4) + "1003" }, { "callsign", new string('Q', 3) + 12 }, { "callsign", new string('Q', 3) + 4 + new string('Q', 2) },
        { "registration", "Q" + "-" + new string('Q', 4) }, { "registration", "N" + 123 + "QQ" }, { "registration", "9Q" + "-" + new string('Q', 3) }, { "flight", "Q9" + " " + 1234 }, { "position", "lat" + ": " + "51" + ".5" }, { "position", "51" + ".501" + ", " + "7" + ".502" }, { "id", $"{1234 * 1000 + 567}" },
        { "host", "www.nobody" + ".net" }, { "address", "nobody" + "@" + "nobody" + ".net" }, { "address", string.Join('\\', "C:", "Users", "nobody") }, { "moment", $"{2026}-12-28" + "T10:00:00Z" },
    };

    [Theory]
    [MemberData(nameof(Planted))]
    public void One_that_looks_real_is_found_wherever_it_stands(string kind, string name)
    {
        foreach (var file in Files().Where(f => f.EndsWith(".json", StringComparison.Ordinal) || f.EndsWith("World.cs", StringComparison.Ordinal)))
        {
            var text = File.ReadAllText(file);
            var at = text.IndexOf('"') + 1;
            foreach (var found in new[] { In(file, $"{text[..at]}{name}\", \"{text[at..]}"), In(file, $"{text}\n// see {name} there"), In($"{file} {name} .json", text) })
                Assert.Contains(found, n => n.StartsWith(kind + " ", StringComparison.Ordinal));
        }
    }
}
