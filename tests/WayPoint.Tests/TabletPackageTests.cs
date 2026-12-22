using System.Reflection;
using WayPoint.App;
using WayPoint.Core.Sim;

namespace WayPoint.Tests;

/// <summary>Temporary folders only: no real Community folder, no config of the sim and no process is looked at.</summary>
public sealed class TabletPackageTests : IDisposable
{
    private const string App = "waypoint-efb-tablet", Bar = "waypoint-toolbar";
    private readonly TempFolder _folder = new();
    private readonly string _source, _packages, _community;
    private readonly List<string> _junctions = [], _log = [];
    private readonly Dictionary<string, string> _neighbours;
    private bool? _running = false;
    private string? _chosen;

    public TabletPackageTests()
    {
        _source = Path.Combine(_folder.Path, "built");
        _packages = Path.Combine(_folder.Path, "packages");
        _community = Path.Combine(_packages, "Community");
        Directory.CreateDirectory(_community);
        File.WriteAllText(Config, $"InstalledPackagesPath \"{_packages}\"\n");
        Build("1.0");
        // Three other add-ons, one with nearly the same name and one that has files of wayPoint's names.
        Write(Path.Combine(_community, "example-airport"), ("manifest.json", """{"creator":"Example"}"""), ("scenery/one.bgl", "one"));
        Write(Path.Combine(_community, "waypoint-efb-tablet-extra"), ("manifest.json", """{"creator":"wayPoint"}"""), ("layout.json", "{}"));
        Write(Path.Combine(_community, "other-package"), ("manifest.json", """{"creator":"Another"}"""), ("file", "theirs"),
            ("html_ui/efb_ui/efb_apps/WayPointApp/WayPointApp.js", "theirs"));
        foreach (var file in Neighbours()) File.SetLastWriteTimeUtc(file, new DateTime(2026, 1, 10, 10, 0, 0, DateTimeKind.Utc));
        _neighbours = Marks();
    }

    private string Config => Path.Combine(_folder.Path, "UserCfg.opt");
    private string Work => Path.Combine(_packages, TabletPackage.WorkFolder);
    private string In(string package, string name = "") => Path.Combine(_community, package, name.Replace('/', '\\'));

    /// <summary>S10: whatever a test did, the other add-ons are as they were.</summary>
    public void Dispose()
    {
        try { Assert.Equal(_neighbours, Marks()); }
        finally
        {
            // A junction is removed on its own first: a recursive delete of the folder would be refused at it.
            foreach (var link in _junctions.Where(Directory.Exists)) Directory.Delete(link);
            _folder.Dispose();
        }
    }

    private IEnumerable<string> Neighbours() => new[] { "example-airport", "waypoint-efb-tablet-extra", "other-package" }
        .SelectMany(n => Directory.GetFiles(Path.Combine(_community, n), "*", SearchOption.AllDirectories));

    private Dictionary<string, string> Marks() =>
        Neighbours().ToDictionary(f => f, f => $"{File.GetLastWriteTimeUtc(f):O} {Convert.ToHexString(File.ReadAllBytes(f))}");

    private static void Write(string folder, params (string Name, string Text)[] files)
    {
        foreach (var (name, text) in files)
        {
            var file = Path.Combine(folder, name.Replace('/', '\\'));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }
    }

    private static string Manifest(string version) => $$"""{"creator":"wayPoint","package_version":"{{version}}"}""";

    private static string Content(string file, string version) => file == "manifest.json" ? Manifest(version) : $"{file} of {version}";

    /// <summary>The build's packages, with example content.</summary>
    private void Build(string version, IReadOnlyList<PackageFiles>? packages = null)
    {
        foreach (var package in packages ?? PackageFiles.Shipped)
            Write(Path.Combine(_source, package.Folder), [.. package.Files.Select(f => (f, Content(f, version)))]);
    }

    private TabletPackage Package(PackageCalls? calls = null, IReadOnlyList<PackageFiles>? packages = null) =>
        new(SimSourceKind.Real, _source, () => _chosen, () => Config, () => _running, _log.Add, packages ?? PackageFiles.Shipped, calls);

    /// <summary>The real calls, but for those a test refuses.</summary>
    private static PackageCalls Calls(Func<string, string, bool>? copies = null, Func<string, string, bool>? moves = null) => new(
        (from, to) => { if (copies?.Invoke(from, to) == false) throw new IOException("Disk full: " + to, unchecked((int)0x80070070)); File.Copy(from, to); },
        (from, to) => { if (moves?.Invoke(from, to) == false) throw new UnauthorizedAccessException("Denied: " + to); Directory.Move(from, to); });

    private static string[] Files(string folder) => !Directory.Exists(folder) ? [] : Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
        .Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray();

    /// <summary>Exactly the files of this version, and nothing left beside Community.</summary>
    private void Stands(string version, IReadOnlyList<PackageFiles>? packages = null)
    {
        foreach (var package in packages ?? PackageFiles.Shipped)
        {
            Assert.Equal(package.Files.Order(StringComparer.Ordinal), Files(In(package.Folder)));
            Assert.All(package.Files, f => Assert.Equal(Content(f, version), File.ReadAllText(In(package.Folder, f))));
        }
        Assert.False(Directory.Exists(Work));
    }

    /// <summary>Everything in Community but the other add-ons.</summary>
    private string[] Ours() => Directory.GetFileSystemEntries(_community).Select(f => Path.GetFileName(f)!)
        .Except(["example-airport", "waypoint-efb-tablet-extra", "other-package"]).Order().ToArray();

    private static TabletStatus State(TabletState state, string? folder = null) => new(state, Folder: folder);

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

    // ---- The way of it

    [Fact]
    public void It_is_added_updated_and_removed()
    {
        var package = Package();
        Assert.Equal(State(TabletState.Off), package.Look());
        Assert.Equal(State(TabletState.Added), package.Apply(true));
        Stands("1.0");
        Assert.Equal(State(TabletState.Added), package.Look());
        // Again: nothing is written.
        Assert.Equal(State(TabletState.Added), Package(Calls((_, _) => false, (_, _) => false)).Apply(true));

        Build("1.1");
        Assert.Equal(State(TabletState.Added), package.Apply(true));
        Stands("1.1");
        // An older version is a different one too.
        Build("0.9");
        Assert.Equal(State(TabletState.Added), package.Apply(true));
        Stands("0.9");

        Assert.Equal(State(TabletState.Off), package.Apply(false));
        Assert.Empty(Ours());
        Assert.False(Directory.Exists(Work));
        Assert.Equal(State(TabletState.Off), package.Apply(false));
    }

    [Fact]
    public void A_package_with_a_file_missing_or_cut_short_is_put_in_again()
    {
        var package = Package();
        package.Apply(true);
        File.Delete(In(App, "html_ui/efb_ui/efb_apps/WayPointApp/WayPointApp.css"));
        File.WriteAllText(In(Bar, "layout.json"), "");
        Assert.Equal(State(TabletState.Added), package.Apply(true));
        Stands("1.0");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Remove_and_update_clear_an_older_shape_too(bool without)
    {
        IReadOnlyList<PackageFiles> before = [new(App, ["manifest.json", "layout.json", "html_ui/old/one.js", "two.js"], [])];
        IReadOnlyList<PackageFiles> now = [new(App, ["manifest.json", "layout.json", "html_ui/new/one.js"], ["html_ui/old/one.js", "two.js"])];
        if (without) File.WriteAllText(Work, "in the way");
        Build("1.0", before);
        Package(packages: before).Apply(true);
        Build("1.1", now);
        Assert.Equal(State(TabletState.Added), Package(packages: now).Apply(true));
        Stands("1.1", now);
        Assert.False(Directory.Exists(In(App, "html_ui/old")));

        Package(packages: now).Apply(false);
        Build("1.0", before);
        Package(packages: before).Apply(true);
        Assert.Equal(State(TabletState.Off), Package(packages: now).Apply(false));
        Assert.Empty(Ours());
    }

    [Fact]
    public void The_toolbars_package_joins_a_tablet_package_that_came_without_it()
    {
        IReadOnlyList<PackageFiles> before = [PackageFiles.Shipped.Single(p => p.Folder == App)];
        Build("1.0", before);
        Package(packages: before).Apply(true);
        Assert.Equal([App], Ours());
        Build("1.1");
        Assert.Equal(State(TabletState.Added), Package().Apply(true));
        Stands("1.1");
        Assert.Equal(State(TabletState.Off), Package().Apply(false));
        Assert.Empty(Ours());
    }

    [Fact]
    public void A_build_without_the_packages_or_with_a_broken_one_writes_nothing_and_still_removes()
    {
        Package().Apply(true);
        File.Delete(Path.Combine(_source, Bar, "layout.json"));
        Assert.Equal(State(TabletState.LeftOut), Package().Apply(true));
        Directory.Delete(_source, true);
        Assert.Equal(State(TabletState.LeftOut), Package().Apply(true));
        Assert.Equal(State(TabletState.Added), Package().Look());
        Assert.Equal(State(TabletState.Off), Package().Apply(false));
        Assert.Empty(Ours());
        Assert.Equal(State(TabletState.LeftOut), Package().Look());
        // One of the two is enough: the build may not hold the other yet.
        Build("1.0", [PackageFiles.Shipped[0]]);
        Assert.Equal(State(TabletState.Added), Package().Apply(true));
        Assert.Equal([App], Ours());
    }

    [Fact]
    public void The_list_names_only_files_inside_a_folder_of_its_own()
    {
        Assert.Equal([App, Bar], PackageFiles.Shipped.Select(p => p.Folder));
        foreach (var package in PackageFiles.Shipped)
        {
            Assert.Contains("manifest.json", package.Files);
            Assert.Contains("layout.json", package.Files);
            Assert.Equal(package.Files.Count, package.Files.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.All(package.Files.Concat(package.Earlier), f => Assert.Matches(@"^([A-Za-z_][A-Za-z0-9_-]*/)*[A-Za-z][A-Za-z0-9_-]*\.(json|js|css|html|svg|spb)\z", f));
        }
    }

    // ---- 1. Outside its own folder

    [Fact]
    public void A_link_in_the_packages_place_is_left_alone()
    {
        var outside = Path.Combine(_folder.Path, "outside");
        Write(outside, [.. PackageFiles.Shipped[0].Files.Select(f => (f, Content(f, "0.1")))]);
        Junction(In(App), outside);
        Assert.Equal(State(TabletState.Foreign, App), Package().Look());
        Assert.Equal(State(TabletState.Foreign, App), Package().Apply(true));
        Assert.Equal(State(TabletState.Foreign, App), Package().Apply(false));
        Assert.Equal([App], Ours());
        Assert.Equal(5, Files(outside).Length);
        Assert.Equal(Manifest("0.1"), File.ReadAllText(Path.Combine(outside, "manifest.json")));
    }

    [Fact]
    public void A_link_inside_the_package_is_not_followed()
    {
        Package().Apply(true);
        var outside = Path.Combine(_folder.Path, "outside");
        Directory.Move(In(App, "html_ui"), outside);
        Junction(In(App, "html_ui"), outside);
        Build("1.1");
        Assert.Equal(State(TabletState.Foreign, App), Package().Apply(true));
        Assert.Equal(State(TabletState.Foreign, App), Package().Apply(false));
        Assert.Equal(3, Files(outside).Length);
    }

    [Theory]
    [InlineData("""{"creator":"Another","manufacturer":"wayPoint","package_version":"1.0"}""")]
    [InlineData("""{"title":"wayPoint"}""")]
    [InlineData("""["wayPoint"]""")]
    [InlineData("""{"creator":["wayPoint"]}""")]
    [InlineData("not json")]
    [InlineData(null)]
    public void A_foreign_folder_of_that_name_is_left_alone(string? manifest)
    {
        Write(In(Bar), ("layout.json", "theirs"));
        if (manifest is not null) Write(In(Bar), ("manifest.json", manifest));
        Assert.Equal(State(TabletState.Foreign, Bar), Package().Apply(true));
        // Not the other package alone either.
        Assert.Equal([Bar], Ours());
        Assert.Equal(State(TabletState.Foreign, Bar), Package().Apply(false));
        Assert.Equal("theirs", File.ReadAllText(In(Bar, "layout.json")));
        Assert.Equal(manifest is null ? 1 : 2, Files(In(Bar)).Length);
    }

    [Fact]
    public void A_file_of_that_name_is_left_alone_and_wayPoints_other_package_still_goes()
    {
        Package().Apply(true);
        Directory.Delete(In(Bar), true);
        File.WriteAllText(In(Bar), "theirs");
        Assert.Equal(State(TabletState.Foreign, Bar), Package().Apply(false));
        Assert.Equal([Bar], Ours());
        Assert.Equal("theirs", File.ReadAllText(In(Bar)));
    }

    [Fact]
    public void A_layout_that_names_another_packages_file_changes_nothing()
    {
        Package().Apply(true);
        File.WriteAllText(In(App, "layout.json"), """{"content":[{"path":"../other-package/file"},{"path":"mine.txt"}]}""");
        File.WriteAllText(In(App, "mine.txt"), "the pilot's");
        Assert.Equal(State(TabletState.SomeLeft, App), Package().Apply(false));
        Assert.Equal("theirs", File.ReadAllText(In("other-package", "file")));
        Assert.Equal(["mine.txt"], Files(In(App)));
    }

    [Fact]
    public void Files_that_are_not_wayPoints_stay_and_are_said()
    {
        Package().Apply(true);
        const string beside = "html_ui/efb_ui/efb_apps/WayPointApp/notes.txt";
        var outside = Path.Combine(_folder.Path, "outside");
        Write(outside, ("kept.txt", "outside"));
        Write(In(App), (beside, "the pilot's"), ("more/deep/file.txt", "deep"));
        Junction(In(App, "link"), outside);
        void Kept()
        {
            Assert.Equal("the pilot's", File.ReadAllText(In(App, beside)));
            Assert.Equal("deep", File.ReadAllText(In(App, "more/deep/file.txt")));
            Assert.Equal(outside, new DirectoryInfo(In(App, "link")).LinkTarget);
            Assert.Equal(["kept.txt"], Files(outside));
        }
        // An update keeps them where they are.
        Build("1.1");
        Assert.Equal(State(TabletState.Added), Package().Apply(true));
        Kept();
        Assert.All(PackageFiles.Shipped[0].Files, f => Assert.Equal(Content(f, "1.1"), File.ReadAllText(In(App, f))));
        Assert.False(Directory.Exists(Work));

        Assert.Equal(State(TabletState.SomeLeft, App), Package().Apply(false));
        Kept();
        Assert.Equal([App], Ours());
        Assert.All(PackageFiles.Shipped[0].Files, f => Assert.False(File.Exists(In(App, f))));
    }

    [Fact]
    public void A_chosen_folder_must_be_a_real_folder_named_Community()
    {
        var other = Path.Combine(_folder.Path, "Documents");
        Directory.CreateDirectory(other);
        var link = Path.Combine(_folder.Path, "second", "Community");
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        Junction(link, other);
        foreach (var wrong in new[] { other, link, link + "\\", Path.Combine(other, "Community"), "Community", "", _community + "\\..", Config, "C:\\a\0b\\Community" })
        {
            _chosen = wrong;
            Assert.False(TabletPackage.IsCommunity(wrong), wrong);
            Assert.Equal(State(TabletState.NotFound), Package().Look());
            Assert.Equal(State(TabletState.NotFound), Package().Apply(true));
            Assert.Equal(State(TabletState.NotFound), Package().Apply(false));
        }
        Assert.Empty(Directory.GetFileSystemEntries(other));
        Assert.Empty(Ours());

        // The choice goes before the sim's own config.
        var chosen = Path.Combine(_folder.Path, "third", "community");
        Directory.CreateDirectory(chosen);
        _chosen = chosen + "\\";
        Assert.True(TabletPackage.IsCommunity(_chosen));
        Assert.Equal(State(TabletState.Added), Package().Apply(true));
        Assert.Equal(12, Files(chosen).Length);
        Assert.Empty(Ours());
    }

    [Fact]
    public void Without_a_folder_in_the_sims_config_none_is_found()
    {
        File.WriteAllText(Config, "Version 1\n");
        Assert.Equal(State(TabletState.NotFound), Package().Apply(true));
        File.Delete(Config);
        Assert.Equal(State(TabletState.NotFound), Package().Apply(true));
        Assert.Equal(State(TabletState.NotFound), new TabletPackage(SimSourceKind.Real, _source, () => null, () => null, () => false).Apply(true));
    }

    [Fact]
    public void The_sims_own_Community_folder_may_be_a_link_and_the_work_is_done_at_its_end()
    {
        var moved = Path.Combine(_folder.Path, "moved");
        var real = Path.Combine(moved, "addons");
        Directory.CreateDirectory(real);
        var root = Path.Combine(_folder.Path, "linked");
        Directory.CreateDirectory(root);
        Junction(Path.Combine(root, "Community"), real);
        File.WriteAllText(Config, $"InstalledPackagesPath \"{root}\"\n");
        List<string> places = [];
        Assert.Equal(State(TabletState.Added), Package(Calls((_, to) => { places.Add(to); return true; })).Apply(true));
        Assert.Equal(12, places.Count);
        Assert.All(places, p => Assert.StartsWith(Path.Combine(moved, TabletPackage.WorkFolder), p));
        Assert.Equal(12, Files(real).Length);
        Assert.Equal(State(TabletState.Off), Package().Apply(false));
        Assert.Empty(Directory.GetFileSystemEntries(real));
        Assert.Equal(["addons"], Directory.GetFileSystemEntries(moved).Select(f => Path.GetFileName(f)!));
    }

    [Fact]
    public void A_link_in_the_place_of_the_folder_beside_Community_is_not_used()
    {
        var outside = Path.Combine(_folder.Path, "outside");
        Write(outside, ("old/waypoint-efb-tablet/manifest.json", Manifest("0.1")), ("new/waypoint-efb-tablet/manifest.json", Manifest("0.1")));
        Junction(Work, outside);
        Assert.Equal(State(TabletState.Added), Package().Apply(true));
        Assert.Equal(12, Ours().Sum(p => Files(In(p)).Length));
        Assert.Equal(State(TabletState.Off), Package().Apply(false));
        Assert.Equal(2, Files(outside).Length);
    }

    // ---- 2. A half-written package

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_copy_that_fails_after_two_files_leaves_nothing_and_the_next_try_works(bool without)
    {
        if (without) File.WriteAllText(Work, "in the way");
        var copied = 0;
        Assert.Equal(TabletState.Failed, Package(Calls((_, _) => ++copied <= 2)).Apply(true).State);
        Assert.Equal(3, copied);
        Assert.Empty(Ours());
        Assert.False(Directory.Exists(Work));
        Assert.Equal(State(TabletState.Added), Package().Apply(true));
        Stands("1.0");
    }

    [Fact]
    public void A_file_copied_short_is_found()
    {
        var calls = new PackageCalls((from, to) => File.WriteAllText(to, from.EndsWith(".css") ? "" : File.ReadAllText(from)), Directory.Move);
        Assert.Equal(new TabletStatus(TabletState.Failed, "a file could not be written whole"), Package(calls).Apply(true));
        Assert.Empty(Ours());
    }

    [Theory]
    [InlineData(App)]
    [InlineData(Bar)]
    public void An_update_whose_move_fails_gives_the_old_package_back_whole(string which)
    {
        Package().Apply(true);
        Write(In(which), ("mine.txt", "the pilot's"));
        Build("1.1");
        // The new one can't go in; the old one can go back.
        var status = Package(Calls(moves: (from, to) => !(to == In(which) && from.Contains(@"\new\")))).Apply(true);
        Assert.Equal(TabletState.Failed, status.State);
        Assert.All(PackageFiles.Shipped.Single(p => p.Folder == which).Files, f => Assert.Equal(Content(f, "1.0"), File.ReadAllText(In(which, f))));
        Assert.Equal("the pilot's", File.ReadAllText(In(which, "mine.txt")));
        Assert.False(Directory.Exists(Work));
        File.Delete(In(which, "mine.txt"));
        Assert.Equal(State(TabletState.Added), Package().Apply(true));
        Stands("1.1");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_update_broken_off_between_its_moves_is_mended_at_the_next_try(bool on)
    {
        Package().Apply(true);
        Build("1.1");
        // Neither the new one goes in nor the old one back: as if the PC went off in between.
        Assert.Equal(TabletState.Failed, Package(Calls(moves: (_, to) => to != In(App))).Apply(true).State);
        Assert.Equal([Bar], Ours());
        Assert.Equal(5, Files(Path.Combine(Work, "old", App)).Length);
        // Not while MSFS runs.
        _running = true;
        Assert.Equal(State(TabletState.Waits), Package().Apply(on));
        Assert.Equal([Bar], Ours());
        _running = false;
        Assert.Equal(State(on ? TabletState.Added : TabletState.Off), Package().Apply(on));
        if (on) Stands("1.1"); else Assert.Empty(Ours());
        Assert.False(Directory.Exists(Work));
    }

    [Fact]
    public void Files_made_ready_before_a_crash_are_cleared_and_made_anew()
    {
        Write(Path.Combine(Work, "new", App), ("manifest.json", Manifest("0.5")), ("layout.json", "half"));
        List<string> places = [];
        Assert.Equal(State(TabletState.Added), Package(Calls((_, to) => { places.Add(to); return true; })).Apply(true));
        Assert.All(places, p => Assert.StartsWith(Work + "\\", p));
        Stands("1.0");
    }

    [Fact]
    public void An_older_package_that_cant_be_cleared_yet_goes_at_the_next_try()
    {
        Package().Apply(true);
        Build("1.1");
        FileStream? held = null;
        // Held by another program from the moment the new one stands.
        var calls = new PackageCalls((from, to) => File.Copy(from, to), (from, to) =>
        {
            Directory.Move(from, to);
            if (to == In(App)) held = File.Open(Path.Combine(Work, "old", App, "layout.json"), FileMode.Open, FileAccess.Read, FileShare.Read);
        });
        Assert.Equal(State(TabletState.Added), Package(calls).Apply(true));
        Assert.Contains("layout.json", Files(Path.Combine(Work, "old", App)));
        held!.Dispose();
        Assert.Equal(State(TabletState.Added), Package().Apply(true));
        Stands("1.1");
    }

    [Fact]
    public void Without_a_folder_beside_Community_the_manifest_is_written_last_and_a_failure_is_undone()
    {
        // Where the folder would be made there is a file.
        File.WriteAllText(Work, "in the way");
        List<string> given = [];
        Assert.Equal(State(TabletState.Added), Package(Calls(moves: (_, to) => { given.Add(Path.GetRelativePath(_community, to)); return true; })).Apply(true));
        // Its first move gives the manifest, whole, the name it waits under.
        Assert.Equal([App + @"\manifest.json.waypoint-new", App + @"\manifest.json", Bar + @"\manifest.json"], [given[0], given[5], given[^1]]);
        Assert.Equal(12 + 2, given.Count);

        Write(In(App), ("mine.txt", "the pilot's"));
        Build("1.1");
        // Each single step fails once.
        for (var fails = 1; fails <= 11; fails++)
        {
            var step = 0;
            Assert.Equal(TabletState.Failed, Package(Calls(moves: (_, _) => ++step != fails)).Apply(true).State);
            Assert.Equal(6, Files(In(App)).Length);
            Assert.All(PackageFiles.Shipped[0].Files, f => Assert.Equal(Content(f, "1.0"), File.ReadAllText(In(App, f))));
        }
        Assert.Equal(State(TabletState.Added), Package().Apply(true));
        Assert.Equal("the pilot's", File.ReadAllText(In(App, "mine.txt")));
        File.Delete(In(App, "mine.txt"));
        Stands("1.1");
        Assert.Equal("in the way", File.ReadAllText(Work));
    }

    [Fact]
    public void A_remove_that_fails_can_be_tried_again()
    {
        Package().Apply(true);
        using (File.Open(In(App, "html_ui/efb_ui/efb_apps/WayPointApp/WayPointApp.css"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Equal(TabletState.Failed, Package().Apply(false).State);
        // Still known as wayPoint's: its manifest goes last.
        Assert.Equal(State(TabletState.Added), Package().Look());
        Assert.Equal(State(TabletState.Off), Package().Apply(false));
        Assert.Empty(Ours());
    }

    // ---- 2b. The PC goes off after any single step

    /// <summary>What stands on the drive after each single step, half-written files too: a copy of the packages folder each time.</summary>
    private List<string> EachStep(Func<PackageCalls, TabletPackage> made, bool on)
    {
        List<string> kept = [];
        void Keep()
        {
            var to = Path.Combine(_folder.Path, "off", kept.Count.ToString());
            Tree(_packages, to);
            kept.Add(to);
        }
        var calls = new PackageCalls((from, to) =>
        {
            var bytes = File.ReadAllBytes(from);
            File.WriteAllBytes(to, bytes[..(bytes.Length / 2)]);
            Keep();
            File.WriteAllBytes(to, bytes);
        }, Directory.Move, Keep);
        Keep();
        made(calls).Apply(on);
        return kept;
    }

    private static void Tree(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (var folder in Directory.GetDirectories(from)) Tree(folder, Path.Combine(to, Path.GetFileName(folder)));
    }

    /// <summary>Both packages: added, updated to another shape, added beside somebody's files, and removed; each with and without
    /// the folder beside Community, and with and without somebody's files in the package's own folders.</summary>
    [Theory]
    [MemberData(nameof(PowerOffs))]
    public void After_a_power_off_at_any_step_the_next_try_ends_well(string what, bool without, bool others)
    {
        // Fewer files than the real ones, of each kind: kept, gone and new, and one deep down. Each step is tried many times.
        PackageFiles[] before = [.. PackageFiles.Shipped.Select(p => new PackageFiles(p.Folder, ["manifest.json", p.Files[^1], "gone/old.js"], []))];
        PackageFiles[] now = [.. PackageFiles.Shipped.Select(p => new PackageFiles(p.Folder, ["manifest.json", p.Files[^1], "fresh/new.js"], ["gone/old.js"]))];
        (string, string)[] theirs = others ? [("mine.txt", "the pilot's"), ("html_ui/notes.txt", "deep")] : [];
        if (without) File.WriteAllText(Work, "in the way");
        if (what != "add")
        {
            Build("1.0", before);
            Assert.Equal(State(TabletState.Added), Package(packages: before).Apply(true));
        }
        foreach (var package in now) Write(In(package.Folder), theirs);
        Directory.Delete(_source, true);
        Build("1.1", now);

        var steps = EachStep(calls => Package(calls, now), what != "remove");
        Assert.True(steps.Count > 12, steps.Count.ToString());
        Parallel.ForEach(steps, step =>
        {
            TabletPackage On(string root, PackageCalls? calls = null) => new(SimSourceKind.Real, _source, () => Path.Combine(root, "Community"),
                () => null, () => false, null, now, calls);
            string At(string root, string name) => Path.Combine(root, "Community", name);
            string Copy(string name) { var to = step + name; Tree(step, to); return to; }
            string[] Left(string root) => [.. now.SelectMany(p => Files(At(root, p.Folder)).Select(f => p.Folder + "/" + f))];
            string[] kept = [.. now.SelectMany(p => theirs.Select(t => p.Folder + "/" + t.Item1))];
            void Others(string root)
            {
                Assert.All(now, p => Assert.All(theirs, t => Assert.Equal(t.Item2, File.ReadAllText(Path.Combine(At(root, p.Folder), t.Item1)))));
                Assert.Equal(_neighbours.Values.Select(v => v.Split(' ')[1]).Order(), Neighbours().Select(f => Path.Combine(root, Path.GetRelativePath(_packages, f)))
                    .Select(f => Convert.ToHexString(File.ReadAllBytes(f))).Order());
                Assert.Equal(without ? ["Community", TabletPackage.WorkFolder] : ["Community"], Directory.GetFileSystemEntries(root).Select(f => Path.GetFileName(f)!).Order());
            }

            Assert.Contains(On(step).Look().State, new[] { TabletState.Off, TabletState.Added });

            var added = Copy("-on");
            Assert.Equal(State(TabletState.Added), On(added).Apply(true));
            Assert.Equal(now.SelectMany(p => p.Files.Select(f => p.Folder + "/" + f)).Concat(kept).Order(StringComparer.Ordinal), Left(added).Order(StringComparer.Ordinal));
            Assert.All(now, p => Assert.All(p.Files, f => Assert.Equal(Content(f, "1.1"), File.ReadAllText(Path.Combine(At(added, p.Folder), f)))));
            Others(added);

            var removed = Copy("-out");
            Assert.Contains(On(removed).Apply(false).State, others ? new[] { TabletState.Off, TabletState.SomeLeft } : [TabletState.Off]);
            Assert.Equal(kept.Order(StringComparer.Ordinal), Left(removed).Order(StringComparer.Ordinal));
            if (!others) Assert.All(now, p => Assert.False(Directory.Exists(At(removed, p.Folder))));
            Others(removed);

            // The new one can't be finished now: each package is a whole one still, the older or the newer.
            if (what != "update") return;
            var full = Copy("-full");
            On(full, Calls((_, _) => false)).Apply(true);
            foreach (var (p, old) in now.Zip(before))
            {
                var newer = File.ReadAllText(Path.Combine(At(full, p.Folder), "manifest.json")) == Manifest("1.1");
                var (files, version) = newer ? (p.Files, "1.1") : (old.Files, "1.0");
                Assert.Equal(files.Concat(theirs.Select(t => t.Item1)).Order(StringComparer.Ordinal), Files(At(full, p.Folder)));
                Assert.All(files, f => Assert.Equal(Content(f, version), File.ReadAllText(Path.Combine(At(full, p.Folder), f))));
            }
            Others(full);
        });
    }

    /// <summary>Broken off, and broken off once more while that is put right: the older package or the newer is whole at the end.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_second_power_off_while_the_first_is_put_right_loses_nothing(bool without)
    {
        PackageFiles[] before = [new(App, ["manifest.json", "layout.json", "gone/old.js"], [])];
        PackageFiles[] now = [new(App, ["manifest.json", "layout.json", "fresh/new.js"], ["gone/old.js"])];
        if (without) File.WriteAllText(Work, "in the way");
        Build("1.0", before);
        Package(packages: before).Apply(true);
        Directory.Delete(_source, true);
        Build("1.1", now);
        // The new one can't be copied any more, so only the putting right is seen.
        TabletPackage Full(string root, Action? after = null) => new(SimSourceKind.Real, _source, () => Path.Combine(root, "Community"), () => null,
            () => false, null, now, new((_, _) => throw new IOException("Disk full"), Directory.Move, after));
        var twice = 0;
        foreach (var first in EachStep(calls => Package(calls, now), true))
        {
            List<string> again = [];
            Full(first, () => { again.Add(first + "-" + again.Count); Tree(first, again[^1]); }).Apply(true);
            foreach (var second in again)
            {
                Assert.NotEqual(TabletState.Foreign, Full(second).Apply(true).State);
                var folder = Path.Combine(second, "Community", App);
                var newer = File.ReadAllText(Path.Combine(folder, "manifest.json")) == Manifest("1.1");
                var (files, version) = newer ? (now[0].Files, "1.1") : (before[0].Files, "1.0");
                Assert.Equal(files.Order(StringComparer.Ordinal), Files(folder));
                Assert.All(files, f => Assert.Equal(Content(f, version), File.ReadAllText(Path.Combine(folder, f))));
                twice++;
            }
        }
        Assert.True(twice > 20, twice.ToString());
    }

    public static TheoryData<string, bool, bool> PowerOffs()
    {
        TheoryData<string, bool, bool> all = [];
        foreach (var what in new[] { "add", "update", "remove" })
            foreach (var without in new[] { false, true })
                foreach (var others in new[] { false, true }) all.Add(what, without, others);
        return all;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void After_a_remove_that_left_files_it_can_be_added_again(bool without)
    {
        if (without) File.WriteAllText(Work, "in the way");
        Package().Apply(true);
        foreach (var folder in new[] { App, Bar }) Write(In(folder), ("mine.txt", "the pilot's"), ("html_ui/notes.txt", "deep"));
        Assert.Equal(State(TabletState.SomeLeft, App), Package().Apply(false));
        Assert.Equal(State(TabletState.Off), Package().Look());
        _running = true;
        Assert.Equal(State(TabletState.Off), Package().Apply(false));
        _running = false;
        Assert.Equal(State(TabletState.Off), Package(Calls((_, _) => false, (_, _) => false)).Apply(false));
        void Kept()
        {
            foreach (var folder in new[] { App, Bar })
                Assert.Equal(("the pilot's", "deep"), (File.ReadAllText(In(folder, "mine.txt")), File.ReadAllText(In(folder, "html_ui/notes.txt"))));
        }
        Kept();
        // A try that fails leaves them too.
        Assert.Equal(TabletState.Failed, Package(Calls((from, _) => !from.EndsWith(".css"))).Apply(true).State);
        Assert.Equal(["html_ui/notes.txt", "mine.txt"], Files(In(App)));
        Kept();
        Assert.Equal(State(TabletState.Added), Package().Apply(true));
        Assert.All(PackageFiles.Shipped, p => Assert.All(p.Files, f => Assert.Equal(Content(f, "1.0"), File.ReadAllText(In(p.Folder, f)))));
        Kept();
        Assert.Equal(State(TabletState.SomeLeft, App), Package().Apply(false));
        Kept();
        Assert.Equal(4, Files(In(App)).Length + Files(In(Bar)).Length);
    }

    [Fact]
    public void MSFS_started_between_the_two_packages_of_a_remove_keeps_the_second()
    {
        Package().Apply(true);
        var calls = new PackageCalls(File.Copy, Directory.Move, () => _running = !Directory.Exists(In(App)));
        Assert.Equal(State(TabletState.Waits), Package(calls).Apply(false));
        Assert.Equal([Bar], Ours());
        Assert.Equal(7, Files(In(Bar)).Length);
        _running = false;
        Assert.Equal(State(TabletState.Off), Package().Apply(false));
        Assert.Empty(Ours());
    }

    // ---- 3. While the sim runs

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public void Nothing_is_written_or_removed_while_MSFS_runs_or_may_run(bool? running)
    {
        var package = Package();
        _running = running;
        Assert.Equal(State(TabletState.Waits), package.Apply(true));
        Assert.Empty(Ours());
        Assert.False(Directory.Exists(Work));
        // Nothing there: nothing to wait for.
        Assert.Equal(State(TabletState.Off), package.Apply(false));
        _running = false;
        Assert.Equal(State(TabletState.Added), package.Apply(true));
        _running = running;
        Assert.Equal(State(TabletState.Added), package.Apply(true));
        Build("1.1");
        Assert.Equal(State(TabletState.Waits), package.Apply(true));
        Assert.Equal(Manifest("1.0"), File.ReadAllText(In(App, "manifest.json")));
        Assert.Equal(State(TabletState.Waits), package.Apply(false));
        Assert.Equal(12, Ours().Sum(p => Files(In(p)).Length));
        _running = false;
        Assert.Equal(State(TabletState.Added), package.Apply(true));
        Stands("1.1");
        Assert.Equal(State(TabletState.Off), package.Apply(false));
        Assert.Empty(Ours());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MSFS_started_while_the_files_are_made_ready_stops_it(bool without)
    {
        if (without) File.WriteAllText(Work, "in the way");
        Assert.Equal(State(TabletState.Waits), Package(Calls((_, _) => { _running = true; return true; })).Apply(true));
        Assert.Empty(Ours());
        Assert.False(Directory.Exists(Work));
    }

    // ---- 4. Other add-ons. Every test ends with that check; here with their folders' own dates.

    [Fact]
    public void Other_add_ons_keep_their_bytes_and_dates()
    {
        var folders = Neighbours().Select(f => Path.GetDirectoryName(f)!).Distinct().ToDictionary(f => f, Directory.GetLastWriteTimeUtc);
        Assert.Equal(5, folders.Count);
        Package().Apply(true);
        Build("1.1");
        Package().Apply(true);
        Assert.Equal(State(TabletState.Off), Package().Apply(false));
        Assert.All(folders, f => Assert.Equal(f.Value, Directory.GetLastWriteTimeUtc(f.Key)));
        Assert.Equal(_neighbours, Marks());
    }

    // ---- 5. Never the real folder in a test

    [Fact]
    public void It_cant_be_made_for_a_replay_or_without_the_folders()
    {
        Assert.Throws<InvalidOperationException>(() => new TabletPackage(SimSourceKind.Replay, _source, () => null, () => Config, () => false));
        Assert.Throws<ArgumentNullException>(() => new TabletPackage(SimSourceKind.Real, null!, () => null, () => Config, () => false));
        Assert.Throws<ArgumentNullException>(() => new TabletPackage(SimSourceKind.Real, _source, null!, () => Config, () => false));
        Assert.Throws<ArgumentNullException>(() => new TabletPackage(SimSourceKind.Real, _source, () => null, null!, () => false));
        Assert.Throws<ArgumentNullException>(() => new TabletPackage(SimSourceKind.Real, _source, () => null, () => Config, null!));
        // And none of them may be left out: there is no folder of its own to fall back to.
        foreach (var made in typeof(TabletPackage).GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            Assert.Equal(4, made.GetParameters().Count(p => p.Name is "source" or "chosen" or "config" or "running" && !p.IsOptional));
    }

    [Fact]
    public void Every_place_written_to_is_in_the_given_folders()
    {
        List<string> places = [];
        var calls = Calls((_, to) => { places.Add(to); return true; }, (from, to) => { places.AddRange([from, to]); return true; });
        Package(calls).Apply(true);
        Build("1.1");
        Package(calls).Apply(true);
        Package(calls).Apply(false);
        Assert.True(places.Count > 24);
        Assert.All(places, p => Assert.True(p.StartsWith(Work + "\\") || p == In(App) || p == In(Bar), p));
        // Nothing is left but what was there before.
        Assert.Equal(["Community"], Directory.GetFileSystemEntries(_packages).Select(f => Path.GetFileName(f)!));
        Assert.Equal(["built", "packages", "UserCfg.opt"], Directory.GetFileSystemEntries(_folder.Path).Select(f => Path.GetFileName(f)!).Order());
    }

    // ---- What is said

    [Fact]
    public void The_reason_and_the_log_name_no_path()
    {
        var status = Package(Calls((_, _) => false)).Apply(true);
        Assert.Equal(new TabletStatus(TabletState.Failed, new System.ComponentModel.Win32Exception(0x70).Message), status);
        Assert.Equal(TabletState.Failed, Package(Calls(moves: (_, _) => false)).Apply(true).State);
        var package = Package();
        package.Apply(true);
        package.Apply(true);
        package.Look();
        package.Apply(false);
        Assert.Equal(4, _log.Count);
        Assert.EndsWith("IOException", _log[0]);
        Assert.EndsWith("UnauthorizedAccessException", _log[1]);
        Assert.EndsWith("Added.", _log[2]);
        Assert.EndsWith("Off.", _log[3]);
        Assert.All(_log.Append(status.Reason!), l => Assert.DoesNotContain("\\", l));
    }
}
