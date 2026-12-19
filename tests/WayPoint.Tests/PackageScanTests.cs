using WayPoint.Core.Aircraft;

namespace WayPoint.Tests;

public sealed class PackageScanTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private string Root => Path.Combine(_temp.Path, "packages");
    private readonly List<string> _junctions = [];
    // A junction is removed on its own first: a recursive delete of the folder would be refused at it.
    public void Dispose()
    {
        foreach (var link in _junctions) Directory.Delete(link);
        _temp.Dispose();
    }

    public PackageScanTests() => Copy(Path.Combine(AppContext.BaseDirectory, "fixtures", "packages"), Root);

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
        foreach (var d in Directory.GetDirectories(from)) Copy(d, Path.Combine(to, Path.GetFileName(d)));
    }

    private static IEnumerable<string> Regs(InstalledAircraft a) => a.Liveries.Select(l => l.Registration).Order();

    [Fact]
    public void The_tree_gives_only_liveries_with_a_registration()
    {
        var result = PackageScan.Read(Root, default);
        Assert.Equal(ScanState.Read, result.State);
        Assert.Equal(["X-EXMP", "X-EXMQ", "X-EXMR"], Regs(result));
        var neo = result.Liveries.First(l => l.Registration == "X-EXMP").Model;
        Assert.Equal(new AircraftModel("XTW_NEO", null, "XTWN"), neo);
        var tagged = result.Liveries.First(l => l.Registration == "X-EXMQ").Model;
        Assert.Equal(("XTW_2X", "XTW, X2A, X2B", null), (tagged.Folder, tagged.RequiredTags, tagged.Designator));
    }

    [Fact]
    public void A_locked_file_is_skipped_by_others_but_a_shared_one_is_read()
    {
        var one = Path.Combine(Root, "Community", "example-liveries", "SimObjects", "Airplanes", "XTW_2X", "liveries", "example", "one", "livery.cfg");
        using var held = new FileStream(one, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        Assert.Contains("X-EXMQ", Regs(PackageScan.Read(Root, default)));
    }

    [Fact]
    public void An_exclusively_locked_file_is_skipped_and_the_rest_listed()
    {
        var one = Path.Combine(Root, "Community", "example-liveries", "SimObjects", "Airplanes", "XTW_2X", "liveries", "example", "one", "livery.cfg");
        using var held = new FileStream(one, FileMode.Open, FileAccess.Read, FileShare.None);
        Assert.Equal(["X-EXMP", "X-EXMR"], Regs(PackageScan.Read(Root, default)));
    }

    [Fact]
    public void Without_UserCfg_nothing_is_found()
    {
        var result = new CommunityAircraft(Path.Combine(_temp.Path, "missing.opt"), _ => { }).Read(default);
        Assert.Equal((ScanState.NotFound, 0), (result.State, result.Liveries.Count));
    }

    [Fact]
    public void A_user_cfg_without_the_line_or_with_a_bad_path_cant_tell()
    {
        var cfg = Path.Combine(_temp.Path, "UserCfg.opt");
        File.WriteAllText(cfg, "{Other 1}\n");
        Assert.Equal(ScanState.CantTell, new CommunityAircraft(cfg, _ => { }).Read(default).State);
        File.WriteAllText(cfg, "InstalledPackagesPath \"relative\\path\"\n");
        Assert.Equal(ScanState.CantTell, new CommunityAircraft(cfg, _ => { }).Read(default).State);
        File.WriteAllText(cfg, $"InstalledPackagesPath \"{Path.Combine(_temp.Path, "nowhere")}\"\n");
        Assert.Equal(ScanState.CantTell, new CommunityAircraft(cfg, _ => { }).Read(default).State);
    }

    [Fact]
    public void UserCfg_names_the_root_that_is_scanned()
    {
        var cfg = Path.Combine(_temp.Path, "UserCfg.opt");
        File.WriteAllText(cfg, $"{{Version 1}}\nInstalledPackagesPath \"{Root}\"\n");
        Assert.Equal(["X-EXMP", "X-EXMQ", "X-EXMR"], Regs(new CommunityAircraft(cfg, _ => { }).Read(default)));
    }

    [Fact]
    public void A_cancelled_scan_throws() =>
        Assert.Throws<OperationCanceledException>(() => PackageScan.Read(Root, new CancellationToken(true)));

    [Fact]
    public void A_link_leading_outside_the_root_is_not_followed()
    {
        var outside = Path.Combine(_temp.Path, "outside", "SimObjects", "Airplanes", "XTW_OUT", "liveries", "s", "o");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "livery.cfg"), "[FLTSIM.0]\natc_id = \"X-EXMO\"\n");
        Junction(Path.Combine(Root, "Community", "linked"), Path.Combine(_temp.Path, "outside"));
        Assert.DoesNotContain("X-EXMO", Regs(PackageScan.Read(Root, default)));
    }

    [Fact]
    public void A_common_folder_that_is_a_junction_outside_the_root_is_not_read()
    {
        var outside = Path.Combine(_temp.Path, "outside-common");
        Directory.CreateDirectory(Path.Combine(outside, "config"));
        File.WriteAllText(Path.Combine(outside, "config", "aircraft.cfg"), "[GENERAL]\nicao_type_designator = ZZZZ\n");
        Directory.CreateDirectory(Model("XTW_LNK3"));
        File.WriteAllText(Path.Combine(Model("XTW_LNK3"), "aircraft.cfg"), "[FLTSIM.0]\natc_id = \"X-EXMS\"\n");
        Junction(Path.Combine(Model("XTW_LNK3"), "common"), outside);
        var found = PackageScan.Read(Root, default).Liveries.Single(l => l.Registration == "X-EXMS");
        Assert.Null(found.Model.Designator);
    }

    /// <summary>A junction needs no privilege; the tests run on Windows.</summary>
    private void Junction(string link, string target)
    {
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
            { CreateNoWindow = true, RedirectStandardOutput = true, UseShellExecute = false })!;
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
        _junctions.Add(link);
    }

    private string Model(string name) => Path.Combine(Root, "Community", "linkpkg", "SimObjects", "Airplanes", name);

    [Fact]
    public void A_liveries_folder_that_is_a_junction_outside_the_root_is_not_read()
    {
        var outside = Path.Combine(_temp.Path, "outside-liveries", "s", "o");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "livery.cfg"), "[FLTSIM.0]\natc_id = \"X-EXMO\"\n");
        Directory.CreateDirectory(Model("XTW_LNK"));
        Junction(Path.Combine(Model("XTW_LNK"), "liveries"), Path.Combine(_temp.Path, "outside-liveries"));
        Assert.DoesNotContain("X-EXMO", Regs(PackageScan.Read(Root, default)));
    }

    [Fact]
    public void A_config_folder_that_is_a_junction_outside_the_root_is_not_read()
    {
        var outside = Path.Combine(_temp.Path, "outside-config");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "aircraft.cfg"), "[GENERAL]\nicao_type_designator = ZZZZ\n");
        Directory.CreateDirectory(Model("XTW_LNK2"));
        File.WriteAllText(Path.Combine(Model("XTW_LNK2"), "aircraft.cfg"), "[FLTSIM.0]\natc_id = \"X-EXMS\"\n");
        Junction(Path.Combine(Model("XTW_LNK2"), "config"), outside);
        var found = PackageScan.Read(Root, default).Liveries.Single(l => l.Registration == "X-EXMS");
        Assert.Null(found.Model.Designator);
    }

    [Fact]
    public void A_packages_root_that_is_a_junction_is_scanned()
    {
        var link = Path.Combine(_temp.Path, "linked-root");
        Junction(link, Root);
        var result = PackageScan.Read(link, default);
        Assert.Equal(ScanState.Read, result.State);
        Assert.Equal(["X-EXMP", "X-EXMQ", "X-EXMR"], Regs(result));
    }

    [Fact]
    public void A_FLTSIM_section_without_atc_id_does_not_hide_FLTSIM_0()
    {
        var one = Path.Combine(Model("XTW_TWO"), "liveries", "s", "o");
        Directory.CreateDirectory(one);
        File.WriteAllText(Path.Combine(one, "livery.cfg"), "[FLTSIM]\ntitle = x\n[FLTSIM.0]\natc_id = \"X-EXMT\"\n");
        Assert.Contains("X-EXMT", Regs(PackageScan.Read(Root, default)));
    }

    [Fact]
    public void A_livery_has_its_names_from_the_section_with_the_registration()
    {
        var found = PackageScan.Read(Root, default).Liveries.ToDictionary(l => l.Registration, l => (l.Livery, l.Airline));
        Assert.Equal(("Example Airways 2026", "Example Airways"), found["X-EXMP"]);
        // Only a title, and no name at all.
        Assert.Equal(("Example one", (string?)null), found["X-EXMQ"]);
        Assert.Equal(((string?)null, (string?)null), found["X-EXMR"]);
    }

    [Theory]
    [InlineData("xmp", "XMP")]
    [InlineData("", null)]
    [InlineData("ZZZZ", null)]
    [InlineData("X1", null)]
    public void A_livery_has_its_airlines_code_only_when_it_is_one(string written, string? expected)
    {
        var one = Path.Combine(Model("XTW_CODE"), "liveries", "s", "o");
        Directory.CreateDirectory(one);
        File.WriteAllText(Path.Combine(one, "livery.cfg"), $"[FLTSIM.0]\natc_id = \"X-EXMC\"\nicao_airline = \"{written}\" ; note\n");
        Assert.Equal(expected, PackageScan.Read(Root, default).Liveries.Single(l => l.Registration == "X-EXMC").AirlineCode);
    }

    [Fact]
    public void Names_are_cleaned_and_never_logged()
    {
        var one = Path.Combine(Model("XTW_NAMES"), "liveries", "s", "o");
        Directory.CreateDirectory(one);
        File.WriteAllText(Path.Combine(one, "livery.cfg"),
            "[FLTSIM.0]\natc_id = \"X-EXMA\"\nui_variation = \"TT:ATCCOM.X\"\ntitle = \"  Spare\u0007 title  \"\natc_airline = \"TT:AIRLINE\"\n"
            + "[FLTSIM.1]\natc_id = \"X-EXMB\"\nui_variation = \"" + new string('a', 200) + "\"\natc_airline = \"   \"\n");
        var aircraft = Path.Combine(Model("XTW_NAMES"), "aircraft.cfg");
        File.Copy(Path.Combine(one, "livery.cfg"), aircraft);
        var log = new List<string>();
        var found = PackageScan.Read(Root, default, log.Add).Liveries.Where(l => l.Model.Folder == "XTW_NAMES").ToList();
        var a = found.First(l => l.Registration == "X-EXMA");
        var b = found.First(l => l.Registration == "X-EXMB");
        Assert.Equal(("Spare title", (string?)null), (a.Livery, a.Airline));
        Assert.Equal((new string('a', 80), (string?)null), (b.Livery, b.Airline));
        Assert.DoesNotContain(log, l => l.Contains("Spare") || l.Contains("aaaa") || l.Contains("X-EXMA"));
    }

    [Fact]
    public void The_scan_writes_nothing()
    {
        var before = Directory.GetFiles(Root, "*", SearchOption.AllDirectories).Length;
        PackageScan.Read(Root, default);
        Assert.Equal(before, Directory.GetFiles(Root, "*", SearchOption.AllDirectories).Length);
    }
}
