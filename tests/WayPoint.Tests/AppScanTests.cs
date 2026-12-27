using System.Text;
using WayPoint.Core.Apps;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>Invented programs on an invented PC.</summary>
public sealed class AppScanTests
{
    private readonly FixedApps _pc = new(WayPoint.App.Services.KnownApps);

    public AppScanTests() => _pc.Listed.Clear();

    private const string Volanta = @"C:\Invented\Volanta\Volanta.exe";

    private ScanResult Scan(params string?[] toolPaths) =>
        AppScan.Join(AppScan.Read(_pc), WayPoint.App.Services.KnownApps, _pc, new OwnRules(Support.Programs, toolPaths));

    private void Has(params string[] paths)
    {
        foreach (var path in paths) _pc.Put(path, path);
    }

    [Fact]
    public void Known_apps_hold_every_group_and_app_with_unique_ids()
    {
        var known = WayPoint.App.Services.KnownApps;
        Assert.Equal(["Weather and sky", "Online flying", "ATC", "Traffic", "Airline and logbook", "Charts and planning",
            "Aircraft and ground", "Controls", "Head and eye tracking", "Feel and performance", "Recording"],
            known.Groups.Select(g => g.Title));
        Assert.Equal(52, known.Apps.Count);
        Assert.Equal(known.Apps.Count, known.Apps.Select(a => a.Id).Distinct().Count());
        Assert.All(known.Apps.Where(a => a.Tool is null), a => Assert.Matches("^[a-z0-9-]+$", a.Id));
        Assert.All(known.Apps.Where(a => a.Tool is not null), a => Assert.Equal(a.Tool, a.Id));
        Assert.Equal(5, known.Apps.Count(a => a.Tool is not null));
        Assert.Equal("weathercreator.exe", Assert.Single(known.Apps, a => a.Exe is not null).Exe);
        Assert.DoesNotContain(known.Apps, a => a.Moment == AppMoment.BeforeSim);
    }

    [Fact]
    public void An_app_with_rules_of_its_own_is_a_plugins_program() =>
        Assert.All(WayPoint.App.Services.KnownApps.Apps.Select(a => a.Tool).OfType<string>(), tool => Assert.NotNull(Support.Programs.Find(tool)));

    /// <summary>X24: the list decides what wayPoint looks for and may start, so no file beside the program or among the pilot's has a say in it.</summary>
    [Fact]
    public async Task The_list_of_apps_is_in_the_built_file_and_one_on_the_disk_is_nothing_to_it()
    {
        Assert.DoesNotContain(Directory.EnumerateFiles(BuildOutputTests.AppFolder(), "*", SearchOption.AllDirectories), f => Path.GetFileName(f).Contains("known-apps", StringComparison.OrdinalIgnoreCase));
        const string planted = """{"groups":[{"id":"weather","title":"Planted","apps":[{"id":"planted","name":"Planted","names":["Volanta"],"moment":"onStart"}]}]}""";
        using var data = new TempFolder();
        // Beside the program, where a relative path would look, and among the pilot's files.
        var beside = Path.Combine(AppContext.BaseDirectory, "Apps");
        Assert.False(Directory.Exists(beside));
        Directory.CreateDirectory(beside);
        try
        {
            foreach (var folder in new[] { beside, data.Path }) File.WriteAllText(Path.Combine(folder, "known-apps.json"), planted);
            Assert.Null(KnownApps.Read(WayPoint.Plugins.BuiltIn.KnownApps).Find("planted"));
            await using var host = await Host.Start(new QuietSource(), folder: data);
            Assert.Null(host.Setup.Programs.Known.Find("planted"));
            Assert.NotEmpty(host.Setup.Programs.Known.Apps);
        }
        finally { Directory.Delete(beside, recursive: true); }
        // The same text as a list is read, so the look above would have seen it.
        Assert.NotNull(KnownApps.Read(planted).Find("planted"));
    }

    [Fact]
    public void A_shortcut_an_install_record_and_the_sims_list_each_find_an_app()
    {
        Has(Volanta, @"C:\Invented\Navmap\littlenavmap.exe", @"C:\Invented\Bridge\bridge.exe");
        _pc.Listed.Add(new("Volanta", Volanta, ""));
        _pc.Records.Add(new("Little Navmap 3.0.12", "\"C:\\Invented\\Navmap\\littlenavmap.exe\",0", null));
        _pc.SimList = """<?xml version="1.0"?><SimBase.Document><Launch.Addon><Name>SimBridge</Name><Path>C:\Invented\Bridge\bridge.exe</Path></Launch.Addon></SimBase.Document>""";

        var found = Scan().Found;

        Assert.Equal(["flybywire-simbridge", "little-navmap", "volanta"], found.Select(f => f.Id).Order());
    }

    [Fact]
    public void Many_shortcuts_to_one_program_give_one_app()
    {
        Has(Volanta);
        for (var i = 0; i < 12; i++) _pc.Listed.Add(new(i == 3 ? "Volanta" : $"Volanta link {i}", i % 2 == 0 ? Volanta : Volanta.ToUpperInvariant(), ""));
        Assert.Equal("volanta", Assert.Single(Scan().Found).Id);
    }

    [Fact]
    public void Uninstallers_are_dropped_by_file_name_and_by_shortcut_name()
    {
        Has(@"C:\Invented\Volanta\unins000.exe", @"C:\Invented\Volanta\Uninstall Volanta.exe", @"C:\Invented\Volanta\setup.exe");
        _pc.Listed.Add(new("Volanta", @"C:\Invented\Volanta\unins000.exe", ""));
        _pc.Listed.Add(new("Volanta", @"C:\Invented\Volanta\Uninstall Volanta.exe", ""));
        _pc.Listed.Add(new("Uninstall Volanta", @"C:\Invented\Volanta\setup.exe", ""));
        Assert.Empty(Scan().Found);
    }

    [Fact]
    public void A_record_whose_icon_is_the_uninstallers_leaves_the_shortcut_to_find_it()
    {
        Has(Volanta, @"C:\Invented\Volanta\unins000.exe");
        _pc.Records.Add(new("Volanta", @"C:\Invented\Volanta\unins000.exe", null));
        _pc.Listed.Add(new("Volanta", Volanta, ""));
        Assert.Equal(Volanta, Assert.Single(Scan().Found).Path);
    }

    [Theory]
    [InlineData(@"C:\Invented\Missing\Volanta.exe", false)]
    [InlineData(@"C:\Windows\System32\Volanta.exe", true)]
    [InlineData(@"\\server\share\Volanta.exe", true)]
    [InlineData(@"C:\Invented\Volanta\Volanta.lnk", true)]
    public void Only_a_program_that_is_there_outside_Windows_is_taken(string path, bool there)
    {
        if (there) Has(path);
        _pc.Listed.Add(new("Volanta", path, ""));
        Assert.Empty(Scan().Found);
    }

    private const string Pro = @"D:\ExampleUser\SimAppPro\SimAppPro.exe", Pro2 = @"D:\ExampleUser\SimAppPro2\SimAppPro2.exe";

    /// <summary>The two as they stand on a PC: a Start menu entry each, and an uninstall entry that gives no program.</summary>
    private void Installed(string name, string path, string record)
    {
        Has(path);
        _pc.Listed.Add(new(name, path, ""));
        _pc.Records.Add(new(record, path.Replace(".exe", ".ico"), null));
    }

    [Theory]
    [InlineData("SimAppPro2")]
    [InlineData("SimAppPro 2")]
    public void SimAppPro_and_SimAppPro2_are_two_apps_each_with_its_own_path(string second)
    {
        Installed(second, Pro2, "SimAppPro2");
        Installed("SimAppPro", Pro, "SimAppPro 1.17.11");
        Assert.Equal([("simapppro", "SimAppPro", Pro), ("simapppro2", "SimAppPro2", Pro2)],
            Scan().Found.Select(f => (f.Id, f.Name, f.Path)).Order());
    }

    [Theory]
    [InlineData("SimAppPro", "simapppro")]
    [InlineData("SimAppPro2", "simapppro2")]
    [InlineData("SimAppPro 2", "simapppro2")]
    public void One_of_the_two_alone_gives_only_that_one(string name, string id)
    {
        Installed(name, id == "simapppro" ? Pro : Pro2, name);
        Assert.Equal(id, Assert.Single(Scan().Found).Id);
    }

    [Fact]
    public void A_longer_name_is_not_the_known_app()
    {
        Has(@"C:\Invented\Sky\Connector.exe");
        _pc.Listed.Add(new("Volanta Connector", @"C:\Invented\Sky\Connector.exe", ""));
        var found = Assert.Single(Scan().Found);
        Assert.Null(found.Known);
        Assert.StartsWith("x-", found.Id);
    }

    [Theory]
    [InlineData("FSLTL Traffic Injector")]
    [InlineData("fsltl-trafficinjector")]
    [InlineData("FSLTL-TrafficInjector")]
    public void The_traffic_injector_is_found_by_either_name_of_its_shortcut(string name)
    {
        Has(@"C:\Invented\Traffic\program.exe");
        _pc.Listed.Add(new(name, @"C:\Invented\Traffic\program.exe", ""));
        var found = Assert.Single(Scan().Found);
        Assert.Equal(("fsltl", "FSLTL Traffic Injector"), (found.Id, found.Name));
    }

    /// <summary>D1-R1: a part of the name, or a longer one, is another program.</summary>
    [Theory]
    [InlineData("fsltl")]
    [InlineData("trafficinjector")]
    [InlineData("fsltl-trafficinjector-tools")]
    [InlineData("fsltl-trafficinjector Settings")]
    public void A_name_that_only_shares_a_part_is_not_the_traffic_injector(string name)
    {
        Has(@"C:\Invented\Traffic\program.exe");
        _pc.Listed.Add(new(name, @"C:\Invented\Traffic\program.exe", ""));
        Assert.Null(Assert.Single(Scan().Found).Known);
    }

    [Fact]
    public void A_shortcut_with_arguments_is_dropped_but_an_updaters_newest_copy_is_found()
    {
        Has(Volanta, @"C:\Invented\Discord\Update.exe", @"C:\Invented\Discord\app-1.0.9\Discord.exe",
            @"C:\Invented\Discord\app-1.0.10\Discord.exe");
        _pc.Listed.Add(new("Volanta", Volanta, "--minimised"));
        _pc.Listed.Add(new("Discord", @"C:\Invented\Discord\Update.exe", "--processStart Discord.exe"));
        var found = Assert.Single(Scan().Found);
        Assert.Equal(("discord", @"C:\Invented\Discord\app-1.0.10\Discord.exe"), (found.Id, found.Path));
    }

    [Fact]
    public void The_five_tools_the_sim_and_wayPoint_are_left_out_also_another_program_in_a_tools_folder()
    {
        string[] paths =
        [
            @"C:\Invented\vPilot\vPilot.exe", @"C:\Invented\Sim\FlightSimulator2024.exe", @"C:\Invented\wp\WayPoint.App.exe",
            @"C:\Invented\GSX\couatl64\other-name.exe", @"C:\Invented\GSX\couatl64\deeper\tool.exe",
        ];
        Has(paths);
        foreach (var path in paths) _pc.Listed.Add(new(Path.GetFileNameWithoutExtension(path), path, ""));
        Assert.Empty(Scan(@"C:\Invented\GSX\couatl64\couatl64_MSFS2024.exe").Found);
    }

    [Fact]
    public void Two_places_for_one_known_app_give_one_entry()
    {
        Has(Volanta, @"C:\Invented\Old\Volanta.exe");
        _pc.Listed.Add(new("Volanta", Volanta, ""));
        _pc.Records.Add(new("Volanta 1.2", @"C:\Invented\Old\Volanta.exe", null));
        Assert.Equal(Volanta, Assert.Single(Scan().Found).Path);
    }

    [Fact]
    public void A_known_program_name_is_looked_for_in_the_install_folder()
    {
        Has(@"C:\Invented\Rex\weathercreator.exe");
        _pc.Records.Add(new("REX Atmos Core", "", @"C:\Invented\Rex\"));
        Assert.Equal("rex-atmos-core", Assert.Single(Scan().Found).Id);
    }

    [Fact]
    public void An_unreadable_list_of_the_sims_says_so_and_the_rest_is_still_found()
    {
        Has(Volanta);
        _pc.Listed.Add(new("Volanta", Volanta, ""));
        _pc.SimListUnreadable = true;
        var scan = Scan();
        Assert.False(scan.SimListReadable);
        Assert.Single(scan.Found);
    }
}

public sealed class SimStartListTests
{
    private static string Xml(string entries, string declaration = """<?xml version="1.0" encoding="Windows-1252"?>""") =>
        declaration + $"<SimBase.Document Type=\"Launch\">{entries}</SimBase.Document>";

    private const string One = @"<Launch.Addon><Name>Bridge</Name><Disabled>False</Disabled><Path>C:\Invented\bridge.exe</Path></Launch.Addon>";

    [Fact]
    public void An_entry_is_read_and_disabled_is_read_in_any_case()
    {
        var read = SimStartList.Parse(Xml(One + @"<Launch.Addon><Name>Off</Name><Disabled>TRUE</Disabled><Path>C:\Invented\off.exe</Path></Launch.Addon>"));
        Assert.True(read.Readable);
        Assert.Equal([new SimStart("Bridge", @"C:\Invented\bridge.exe", false), new("Off", @"C:\Invented\off.exe", true)], read.Entries);
    }

    [Theory]
    [InlineData("<SimBase.Document><Launch.Addon>")]
    [InlineData("""<?xml version="1.0"?><!DOCTYPE a [<!ENTITY x "y">]><SimBase.Document>&x;</SimBase.Document>""")]
    public void A_broken_file_or_one_with_a_DTD_reads_as_unreadable(string text)
    {
        var read = SimStartList.Parse(text);
        Assert.False(read.Readable);
        Assert.Empty(read.Entries);
    }

    [Fact]
    public void An_oversized_file_reads_as_unreadable()
    {
        Assert.False(SimStartList.Parse(Xml(One + new string(' ', SimStartList.MaxLength))).Readable);
    }

    [Fact]
    public void The_declared_encoding_is_used_for_a_path_outside_ascii()
    {
        System.Text.Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var bytes = Encoding.GetEncoding(1252).GetBytes(Xml(@"<Launch.Addon><Name>é</Name><Path>C:\Invented\Café\a.exe</Path></Launch.Addon>"));
        Assert.Equal(@"C:\Invented\Café\a.exe", Assert.Single(SimStartList.Parse(SimStartList.Decode(bytes)).Entries).Path);
    }

    [Fact]
    public void No_file_is_readable_and_empty()
    {
        var read = SimStartList.Parse(null);
        Assert.True(read.Readable);
        Assert.Empty(read.Entries);
    }
}
