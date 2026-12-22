using System.Text.RegularExpressions;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// K2.6: the core names no product. files-with-product-words.txt lists the files that still do. A task that empties one of a
/// product's words takes it off the list; nobody puts one on.
/// </summary>
public sealed class ProductWordTests
{
    private static readonly Regex Words = new(
        "fenix|a220|gsx|fsdt|couatl|pegasus|vamsys|vpilot|simbrief|navigraph|active[ _-]?sky|as_fs|vatsim|ivao|flightradar|fr24|ads-?b|aviationweather|discord|pmdg",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly string[] Kinds = [".cs", ".json", ".txt"];

    private static string Tests => Path.Combine(PluginScanTests.Root(), "tests", "WayPoint.Tests", "Plugins");

    /// <summary>The program's sources and the texts built into it, with their names. Comments count.</summary>
    private static List<string> WithWords()
    {
        var root = PluginScanTests.Root();
        return new[] { "src/WayPoint.Core", "src/WayPoint.App" }.SelectMany(p => Directory.EnumerateFiles(Path.Combine(root, p), "*", SearchOption.AllDirectories))
            .Select(f => (Full: f, Path: Path.GetRelativePath(root, f).Replace('\\', '/')))
            .Where(f => Kinds.Contains(Path.GetExtension(f.Path)) && !Regex.IsMatch(f.Path, "/(bin|obj)/") && Holds(f.Path, File.ReadAllText(f.Full)))
            .Select(f => f.Path).Order(StringComparer.Ordinal).ToList();
    }

    private static bool Holds(string path, string text) => Words.IsMatch(path) || Words.IsMatch(text);

    private static (List<string> New, List<string> Clean) Compare(IEnumerable<string> listed, IReadOnlyCollection<string> found) =>
        (found.Except(listed).ToList(), listed.Except(found).ToList());

    [Fact]
    public void No_other_file_of_the_core_names_a_product()
    {
        var listed = File.ReadAllLines(Path.Combine(Tests, "files-with-product-words.txt")).Where(l => l.Length > 0 && l[0] != '#').ToList();
        Assert.Equal(listed.Distinct().Order(StringComparer.Ordinal), listed);
        var (added, clean) = Compare(listed, WithWords());
        Assert.True(added.Count == 0, $"These name a product and are not on the list. Move the words to the product's plugin; the list does not grow:\n{string.Join('\n', added)}");
        Assert.True(clean.Count == 0, $"These name no product any more. Take them off the list:\n{string.Join('\n', clean)}");
        // Everything of the plugins' frame is clean from the first day.
        Assert.DoesNotContain(listed, l => l.StartsWith("src/WayPoint.Core/Plugins/") || l.EndsWith("/PluginRoutes.cs"));
    }

    [Fact]
    public void A_new_name_and_a_cleaned_file_are_both_seen()
    {
        Assert.All(new[] { "// as Active Sky does", "ActiveSkyFile", "AS_FS.exe", "\"adsbLol\"", "ADS-B", "ivao", "PMDG", "Any2GSX" }, t => Assert.True(Holds("src/WayPoint.Core/Example.cs", t), t));
        Assert.True(Holds("src/WayPoint.Core/PegasusFile.cs", ""));
        Assert.False(Holds("src/WayPoint.Core/Example.cs", "the airline, the flying network and the plan source"));
        var (added, clean) = Compare(["a", "c"], ["b", "c"]);
        Assert.Equal(["b"], added);
        Assert.Equal(["a"], clean);
    }
}
