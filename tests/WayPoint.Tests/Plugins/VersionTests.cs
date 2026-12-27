using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.App;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>The version of each plugin, and of each program that is found: read on this PC, shown as text, and nothing said of a newer one.</summary>
public sealed class VersionTests : IDisposable
{
    private static readonly PluginRegistry Ours = Support.BuiltIns();
    private readonly MadeUpPc _pc = new();
    private readonly TempFolder _data = new();
    public void Dispose()
    {
        _pc.Dispose();
        _data.Dispose();
    }

    private Dictionary<string, string?> Read() => _pc.Detector(Ours).Detect().ToDictionary(d => d.Id, d => d.Version);
    private SetupService Setup() => new(new JsonSettingsStore(_data.Path, _ => { }), new PlanReader(null!), _pc.Detector(Ours));
    private static PluginCatalogue Shown(SetupService setup) => PluginCatalogue.Of(Ours, new PluginFacts(setup, () => null, Ours, []), _ => true);

    // Risk 1

    [Theory]
    [InlineData("1.0.13", "1.0.13")]
    [InlineData("  2.0 beta \r\n", "2.0 beta")]
    [InlineData("<script>alert(1)</script>", "<script>alert(1)</script")]
    [InlineData("1.0\0\u0007\u001b[31m\n2", "1.0[31m2")]
    [InlineData("1.0\u202e2.3\u200b\u2028", "1.02.3")]
    [InlineData("123456789012345678901234", "123456789012345678901234")]
    [InlineData("1234567890123456789012 45", "1234567890123456789012 4")]
    [InlineData("12345678901234567890123 5", "12345678901234567890123")]
    [InlineData("12345678901234567890123\ud83d\ude00", "12345678901234567890123")]
    [InlineData("1.2.3+build2026.01.10.1100", "1.2.3")]
    [InlineData("1.2.3-4 +a+b", "1.2.3-4")]
    [InlineData("12345678901234567890123456+1", "123456789012345678901234")]
    [InlineData("+build", null)]
    [InlineData("\0\n ", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void A_version_is_one_short_line_of_text(string? given, string? shown) => Assert.Equal(shown, VersionText.Of(given));

    [Fact]
    public void A_program_s_version_with_markup_or_without_end_comes_out_short_and_as_it_is_written()
    {
        _pc.InstallAll();
        _pc.Versions = file => (file.EndsWith("vPilot.exe") ? "<script>" : new string('9', 500), null);
        var rows = Shown(Setup()).Plugins.ToDictionary(p => p.Id);
        Assert.Equal("<script>", rows[ProgramId.VPilot].ProgramVersion);
        Assert.Equal(new string('9', 24), rows[ProgramId.Pegasus].ProgramVersion);
        // A plugin's own is cut in the same way, though the check of its manifest lets no such version in.
        Assert.NotNull(ManifestCheck.Refuse(Manifested("one") with { Version = "<script>" }));
        Assert.NotNull(ManifestCheck.Refuse(Manifested("one") with { Version = new string('9', 500) }));
    }

    [Theory]
    [InlineData("1.2.3", "9.8.7.6", "1.2.3")]
    [InlineData(null, "9.8.7.6", "9.8.7.6")]
    [InlineData(" \0", "9.8.7.6", "9.8.7.6")]
    [InlineData("+build", "9.8.7.6+x", "9.8.7.6")]
    [InlineData("", "0.0.0.0", null)]
    [InlineData("", "0, 0, 0, 0", null)]
    [InlineData("", "0.0.1.0", "0.0.1.0")]
    [InlineData("", "", null)]
    [InlineData(null, null, null)]
    public void Without_a_product_version_a_program_shows_its_file_version(string? product, string? file, string? shown)
    {
        _pc.InstallAll();
        _pc.Versions = path => path.EndsWith("couatl64_MSFS2024.exe") ? (product, file) : ("4.5.6", null);
        Assert.Equal(shown, Shown(Setup()).Plugins.Single(p => p.Id == ProgramId.Gsx).ProgramVersion);
    }

    [Fact]
    public void The_pilot_s_own_profile_shows_no_version()
    {
        var profile = Ours.All.First(p => p.Manifest!.Profile is not null).Manifest!.Profile! with { Own = "example" };
        (OwnProfile, bool)[] files = [(new("example", "Example", "a.json", profile, null), true), (new("yours.2", "b.json", "b.json", null, "it is not written as a profile is"), false)];
        var rows = PluginCatalogue.Of(Ours, own: files).Plugins.Where(p => p.Yours == true).ToList();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.True(r is { Version: null, ProgramVersion: null }));
    }

    // Each row

    [Fact]
    public void Every_plugin_shows_its_own_version_and_a_found_program_the_one_of_its_file()
    {
        _pc.InstallAll();
        _pc.Versions = _ => ("4.5.6", null);
        _pc.Registry.Remove(MadeUpPc.PegasusKey);
        var rows = Shown(Setup()).Plugins;
        Assert.Equal(Ours.All.Select(p => p.Manifest!.Version), rows.Select(r => r.Version));
        Assert.Equal([ProgramId.ActiveSky, ProgramId.Any2Gsx, ProgramId.Gsx, ProgramId.VPilot], rows.Where(r => r.ProgramVersion == "4.5.6").Select(r => r.Id).Order(StringComparer.Ordinal));
        Assert.All(rows.Where(r => r.Group != PluginGroup.Apps || r.Id == ProgramId.Pegasus), r => Assert.Null(r.ProgramVersion));
        // Without what is known of the PC there is the plugin's own alone.
        Assert.All(PluginCatalogue.Of(Ours).Plugins, r => Assert.True(r is { Version: not null, ProgramVersion: null }));
    }

    [Fact]
    public void The_files_are_read_when_the_programs_are_looked_for_and_not_for_an_answer()
    {
        _pc.InstallAll();
        var (reads, version) = (0, "1.0");
        _pc.Versions = _ => { reads++; return (version, null); };
        var setup = Setup();
        Assert.Equal(5, reads);
        version = "2.0";
        for (var i = 0; i < 3; i++)
        {
            setup.View();
            Assert.Equal("1.0", Shown(setup).Plugins.Single(p => p.Id == ProgramId.VPilot).ProgramVersion);
        }
        Assert.Equal(5, reads);
        setup.Look();
        Assert.Equal(10, reads);
        Assert.Equal("2.0", Shown(setup).Plugins.Single(p => p.Id == ProgramId.VPilot).ProgramVersion);
    }

    // Risk 2: from a phone too in PluginSettingsHostTests.

    [Fact]
    public void The_answers_hold_the_version_and_no_place_of_a_program()
    {
        _pc.InstallAll();
        _pc.Versions = _ => ("4.5.6", null);
        var setup = Setup();
        var said = JsonSerializer.Serialize(Shown(setup), Snapshot.Json) + JsonSerializer.Serialize(setup.View(), Snapshot.Json);
        Assert.Contains("\"programVersion\":\"4.5.6\"", said);
        foreach (var place in new[] { MadeUpPc.User, "Roaming", ".exe", "InstallLocation", @"\\" }) Assert.DoesNotContain(place, said);
        Assert.DoesNotMatch(@"\b[A-Za-z]:[\\/](?!/)", said);
    }

    // Risk 3

    [Fact]
    public void A_file_that_is_missing_locked_or_without_a_version_gives_nothing_and_the_look_goes_on()
    {
        _pc.InstallAll();
        var real = typeof(PluginRegistry).Assembly.Location;
        var expected = VersionText.Of(FileVersionInfo.GetVersionInfo(real).ProductVersion);
        Assert.NotNull(expected);
        string At(string tool) => _pc.Detector(Ours).Executable(tool)!;
        foreach (var tool in new[] { ProgramId.Pegasus, ProgramId.VPilot, ProgramId.ActiveSky }) File.Copy(real, At(tool), true);
        File.Delete(At(ProgramId.Gsx));
        using (new FileStream(At(ProgramId.VPilot), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var found = _pc.Detector(Ours).Detect();
            Assert.All(found, d => Assert.True(d.Found, d.Id));
            // The file of the fourth is empty.
            Assert.Equal([ProgramId.ActiveSky, ProgramId.Pegasus], found.Where(d => d.Version is not null).Select(d => d.Id).Order(StringComparer.Ordinal));
            Assert.All(found.Where(d => d.Version is not null), d => Assert.Equal(expected, d.Version));
        }
        Assert.Equal(expected, Read()[ProgramId.VPilot]);
    }

    [Fact]
    public void Whatever_Windows_says_no_with_is_no_version()
    {
        _pc.InstallAll();
        foreach (var no in new Exception[] { new FileNotFoundException(), new IOException(), new UnauthorizedAccessException(), new System.Security.SecurityException(), new ArgumentException(), new NotSupportedException() })
        {
            _pc.Versions = file => file.EndsWith("vPilot.exe") ? throw no : ("4.5.6", null);
            var read = Read();
            Assert.Null(read[ProgramId.VPilot]);
            Assert.Equal(4, read.Values.Count(v => v == "4.5.6"));
        }
    }

    // Risk 4

    private static readonly Regex Claim = new(@"newest|latest|up[ -]to[ -]date|update", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex OfOne = new(@"\b(plugin|program|version|app)s?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Texts about wayPoint's own version, which it does look for: the only ones that may say so.</summary>
    private static readonly string[] OfWayPoint = ["src/WayPoint.Core/Updates/", "src/web/src/stage/setWaypoint.ts", "src/web/src/reading.ts", "src/web/src/update.ts"];

    /// <summary>In a text elsewhere: the version that look has found, which is wayPoint's.</summary>
    private const string OwnLook = "{update.Version}";

    /// <summary>The lines of a source without its remarks. An address keeps its two strokes.</summary>
    private static IEnumerable<string> Lines(string source) =>
        Regex.Replace(source, @"/\*[\s\S]*?\*/", "").Split('\n').Select(l => Regex.Replace(l, @"(^|\s)//.*$", ""));

    private static IEnumerable<(string File, string Text)> Sources()
    {
        var root = PluginScanTests.Root();
        foreach (var part in new[] { "WayPoint.Core", "WayPoint.Plugins", "WayPoint.App", Path.Combine("web", "src") })
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src", part), "*.*", SearchOption.AllDirectories))
            {
                var name = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (Regex.IsMatch(name, @"\.(cs|ts|tsx)$") && !Regex.IsMatch(name, @"/(obj|bin|testing|gallery)/|\.test\.")) yield return (name, File.ReadAllText(file));
            }
    }

    /// <summary>What a pilot can read of a text: no address of the server, and not the name of a value that is put in.</summary>
    private static string Seen(string text) => Regex.IsMatch(text, @"^.\/api/[\w/]+.$") ? "" : Regex.Replace(text, @"\$\{\w+(\.\w+)*\}", "");

    private static IEnumerable<string> Claims(string source) => Lines(source)
        .SelectMany(l => Regex.Matches(l, @"""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*'|`[^`]*`|>[^<>{}]+<").Select(m => m.Value)).Where(t => Claim.IsMatch(Seen(t)) && OfOne.IsMatch(Seen(t)) && !t.Contains(OwnLook, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void Nothing_says_of_a_plugin_or_a_program_that_it_is_the_newest()
    {
        // All that the plugins say of themselves.
        var said = JsonSerializer.Serialize(PluginCatalogue.Of(Ours) with { Page = CataloguePage.Of(Ours) }, Snapshot.Json);
        Assert.Contains("\"version\":", said);
        Assert.DoesNotMatch(Claim, said);

        var sources = Sources().ToList();
        Assert.True(sources.Count > 300, $"{sources.Count} files");
        Assert.Empty(sources.Where(s => !OfWayPoint.Any(s.File.StartsWith)).SelectMany(s => Claims(s.Text).Select(t => $"{s.File}: {t}")));
        // Where the page shows the plugins there is no such word at all.
        var rows = sources.Where(s => Regex.IsMatch(s.File, @"^src/web/src/((tools|pluginNotes)\.ts|(stage|pages)/(\w+/)*\w*[pP]lugin\w*\.tsx?)$")).ToList();
        Assert.True(rows.Count > 4, $"{rows.Count} files");
        Assert.All(rows, s => Assert.DoesNotContain(Lines(s.Text), l => Claim.IsMatch(l)));

        // The look finds what it looks for.
        foreach (var planted in new[] { "x = \"This plugin is up to date\";", "'The newest version'", "<p>Update this program</p>", "`${name}: latest version`" }) Assert.Single(Claims(planted));
        foreach (var held in new[] { "post('/api/apps/updates/skip')", "`Not this version: ${newest}`" }) Assert.Empty(Claims(held));
        foreach (var beside in new[] { "'/api/apps is the latest version'", "`The latest version is ${newest}`" }) Assert.Single(Claims(beside));
        Assert.Empty(Claims("// \"the newest plugin\"\n/* 'latest version' */"));
    }
}
