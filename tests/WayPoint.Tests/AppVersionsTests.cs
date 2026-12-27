using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Apps;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Updates;

namespace WayPoint.Tests;

/// <summary>The installed versions: the Windows part on files of a folder of its own, and when they are read, with invented apps.</summary>
public sealed class AppVersionsTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly List<string> _links = [];
    private readonly ManualClock _clock = new();
    private readonly ConcurrentQueue<string> _log = new();
    private readonly WindowsAppVersions _windows = new(SimSourceKind.Real);

    public void Dispose()
    {
        // A link goes first: a recursive delete of the folder would be refused at it.
        foreach (var link in _links) Directory.Delete(link);
        _folder.Dispose();
    }

    private static AppVersionWay Way(AppVersionRead read, string id = "example-app", string? file = "version.json", int above = 1) =>
        new(id, read, new("[0-9.]+", [1, 2, 3]), new("[0-9.]+", [1, 2, 3]), null, read is AppVersionRead.OwnFile ? file : null, read is AppVersionRead.OwnFile ? "Version" : null, above);

    private static readonly AppVersionWay Own = Way(AppVersionRead.OwnFile);

    /// <summary>An app's folder with its program in "bin" and its own file above it.</summary>
    private string App(string name, string json = """{"Version":"1.2.3"}""")
    {
        var program = Path.Combine(_folder.Path, name, "bin", "Example.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(program)!);
        File.WriteAllText(program, "program");
        File.WriteAllText(OwnFile(name), json);
        return program;
    }

    private string OwnFile(string name) => Path.Combine(_folder.Path, name, "version.json");

    /// <summary>A junction needs no privilege.</summary>
    private string Junction(string link, string target)
    {
        using var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, RedirectStandardOutput = true, UseShellExecute = false })!;
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
        _links.Add(link);
        return link;
    }

    private static string? Read(IAppVersions versions, AppVersionWay? way, string program) => versions.Find(way, program) is { } file ? versions.Read(way, file) : null;

    // K3.7: what the six apps said on a real installation.

    [Fact]
    public void Every_app_of_the_table_was_read_once_and_its_text_is_a_version()
    {
        var texts = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "app-versions", "installed.json")))!;
        var ways = WayPoint.App.Services.AppVersionWays;
        Assert.Equal(ways.All.Select(w => w.Id).Order(), texts.Keys.Order());
        var today = new DateOnly(2026, 12, 27);
        Assert.All(ways.All, way =>
        {
            var listed = way.Id == "activeSky" ? "9824" : texts[way.Id].TrimStart('v');
            var list = new AppVersionList(today, new Dictionary<string, ListedApp> { [way.Id] = new(listed, [new(listed, today)]) });
            Assert.Equal(VersionVerdict.Same, VersionCompare.Judge(way, texts[way.Id], list, today));
        });
    }

    // The Windows part.

    [Fact]
    public void A_program_s_two_versions_are_read_from_its_file_each_where_it_is_declared()
    {
        var program = Path.Combine(_folder.Path, "Example.exe");
        File.Copy(typeof(WayPoint.App.Services).Assembly.Location, program);
        var info = FileVersionInfo.GetVersionInfo(program);
        Assert.NotEqual(info.FileVersion, info.ProductVersion);
        Assert.Equal(info.FileVersion, Read(_windows, Way(AppVersionRead.FileVersion), program));
        Assert.Equal(info.ProductVersion, Read(_windows, Way(AppVersionRead.ProductVersion), program));
        // An app of no table: the file version, for showing.
        Assert.Equal(info.FileVersion, Read(_windows, null, program));
        Assert.Null(Read(_windows, null, Path.Combine(_folder.Path, "Gone.exe")));
        File.WriteAllText(program, "no version");
        Assert.Null(Read(_windows, null, program));
    }

    /// <summary>An update that holds the program: that is no "no version", it is read again.</summary>
    [Fact]
    public void A_program_that_is_locked_can_not_be_read_now()
    {
        var program = App("Example");
        var file = _windows.Find(null, program)!;
        using (File.Open(program, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Assert.Throws<IOException>(() => _windows.Read(null, file));
        Assert.Null(_windows.Read(null, file));
    }

    [Theory]
    [InlineData("""{"Version":"1.2.3","Timestamp":"x"}""", "1.2.3")]
    [InlineData("\uFEFF{\"Version\":\"1.2.3\"}", "1.2.3")]
    [InlineData("""{"version":"1.2.3"}""", null)]
    [InlineData("""{"Version":123}""", null)]
    [InlineData("""{"Version":null}""", null)]
    [InlineData("""{"Inside":{"Version":"1.2.3"}}""", null)]
    [InlineData("""["Version"]""", null)]
    [InlineData("""{"Version":"\uD800"}""", null)]
    [InlineData("""{"Version":"1.2.3" """, null)]
    [InlineData("", null)]
    public void One_field_of_the_app_s_own_file_is_read(string json, string? version) => Assert.Equal(version, Read(_windows, Own, App("Example", json)));

    [Fact]
    public void Bytes_that_are_no_text_are_no_version()
    {
        var program = App("Example");
        File.WriteAllBytes(OwnFile("Example"), [.. """{"Version":"1."""u8, 0xFF, 0xC0, .. "\"}"u8]);
        Assert.Null(Read(_windows, Own, program));
    }

    /// <summary>Broken in a way nobody thought of: that app has no version, the others keep theirs, and the log has one line of it.</summary>
    [Fact]
    public async Task One_app_that_fails_costs_no_other_one_its_version()
    {
        _pc.Put("one", "1.0");
        _pc.Put("broken", "2.0");
        _pc.Put("three", "3.0");
        _pc.FailsFor = "broken";
        _pc.Fails = new InvalidOperationException("broken says 2.0");
        await using var installed = Installed();
        installed.Start();
        await After(AppVersions.First);
        await After(AppVersions.Again);
        Assert.Equal(("1.0", null, "3.0"), (installed.All["one"], installed.All["broken"], installed.All["three"]));
        Assert.Equal("App versions: an installed one was not read (InvalidOperationException).", Assert.Single(_log));
        _pc.Fails = null;
        await After(AppVersions.Again);
        Assert.Equal("2.0", installed.All["broken"]);
    }

    // K3-R2: a planted file is read outside the app's own place.

    [Fact]
    public void An_own_file_above_4_KiB_is_not_read_not_even_when_it_grows_meanwhile()
    {
        static string Sized(int bytes) => """{"Version":"1.2.3"}""".PadRight(bytes);
        var program = App("Example", Sized(4096));
        var file = _windows.Find(Own, program)!;
        Assert.Equal("1.2.3", _windows.Read(Own, file));
        File.WriteAllText(OwnFile("Example"), Sized(4097));
        Assert.Null(_windows.Find(Own, program));
        Assert.Null(_windows.Read(Own, file));
    }

    [Fact]
    public void An_app_s_folder_that_is_a_link_is_read_only_where_it_leads_to_a_fixed_drive_of_this_PC()
    {
        App("Real");
        var linked = Path.Combine(Junction(Path.Combine(_folder.Path, "Linked"), Path.Combine(_folder.Path, "Real")), "bin", "Example.exe");
        Assert.Equal("1.2.3", Read(_windows, Own, linked));
        // The same folder, as if it lay on a network place or a removable drive. Nothing behind the link is looked at.
        List<string> asked = [];
        var elsewhere = new WindowsAppVersions(path =>
        {
            asked.Add(path);
            return !path.StartsWith(Path.Combine(_folder.Path, "Real"), StringComparison.OrdinalIgnoreCase);
        });
        foreach (var way in new[] { Own, Way(AppVersionRead.FileVersion), null }) Assert.Null(elsewhere.Find(way, linked));
        Assert.NotEmpty(asked);
        App("Beside");
        Assert.NotNull(elsewhere.Find(Own, Path.Combine(_folder.Path, "Beside", "bin", "Example.exe")));
    }

    [Theory]
    [InlineData(@"\\example\share\App\bin\Example.exe")]
    [InlineData(@"\\?\C:\App\bin\Example.exe")]
    [InlineData(@"App\bin\Example.exe")]
    [InlineData("")]
    public void A_path_that_is_on_no_drive_is_not_looked_at(string program)
    {
        Assert.Null(_windows.Find(Own, program));
        Assert.Null(_windows.Find(null, program));
    }

    [Fact]
    public void Nothing_in_the_app_s_folder_may_be_a_link()
    {
        // The folder of the program leads elsewhere.
        var other = App("Other");
        var app = Path.Combine(_folder.Path, "Example");
        Directory.CreateDirectory(app);
        File.WriteAllText(OwnFile("Example"), """{"Version":"9.9.9"}""");
        Junction(Path.Combine(app, "bin"), Path.GetDirectoryName(other)!);
        Assert.Null(_windows.Find(Own, Path.Combine(app, "bin", "Example.exe")));
        // The file itself does. A link to a file needs a right of its own to make, so it is one by what is told here.
        var program = App("Third");
        bool Linked(string path) => path.Equals(OwnFile("Third"), StringComparison.OrdinalIgnoreCase);
        var versions = new WindowsAppVersions(_ => true, Linked);
        Assert.Null(versions.Find(Own, program));
        Assert.NotNull(versions.Find(null, program));
        Assert.NotNull(versions.Find(Own, other));
    }

    [Fact]
    public void Links_that_lead_to_each_other_end()
    {
        string one = Path.Combine(_folder.Path, "One"), two = Path.Combine(_folder.Path, "Two");
        Directory.CreateDirectory(two);
        Junction(one, two);
        Directory.Delete(two);
        Junction(two, one);
        Assert.Null(_windows.Find(null, Path.Combine(one, "Example.exe")));
    }

    [Fact]
    public void No_way_up_is_taken_from_a_path_or_from_the_table()
    {
        var program = App("Example");
        App("Other");
        Assert.NotNull(_windows.Find(Own, program));
        Assert.Null(_windows.Find(Own, Path.Combine(_folder.Path, "Other", "..", "Example", "bin", "Example.exe")));
        Assert.Null(_windows.Find(null, Path.Combine(_folder.Path, "Other", "..", "Example", "bin", "Example.exe")));
        foreach (var file in new[] { "..", @"..\Other\version.json", "../Other/version.json", OwnFile("Other"), "version.json:other", "" })
            Assert.Null(_windows.Find(Way(AppVersionRead.OwnFile, file: file), program));
        // So far up that it is the drive itself, and beyond.
        var deep = program.Split('\\').Length - 2;
        foreach (var above in new[] { deep, deep + 1, deep + 9 }) Assert.Null(_windows.Find(Way(AppVersionRead.OwnFile, above: above), program));
    }

    // When it is read, with invented apps.

    private sealed class Pc : IInstalledApps, IAppVersions
    {
        public volatile bool Has;
        public int Scans, Reads;
        public Func<Task> Scan = () => Task.CompletedTask;
        public Exception? Fails;
        /// <summary>The one that fails; null for each.</summary>
        public string? FailsFor;
        public ConcurrentDictionary<string, (string? Text, int Changed)> Files { get; } = new();
        public List<AppPlace> Apps { get; } = [];
        public IReadOnlyList<AppRecord> Records { get; set; } = [];
        public event Action? Looked;

        public bool Scanned => Has;
        public async Task ScanAsync()
        {
            Interlocked.Increment(ref Scans);
            await Scan();
            Has = true;
            Looked?.Invoke();
        }
        public IReadOnlyList<AppPlace> Places() => [.. Apps];
        public bool IsThere(string program) => Files.ContainsKey(program);
        public void Put(string id, string? text, KnownApp? known = null)
        {
            Files[id] = (text, Files.TryGetValue(id, out var before) ? before.Changed + 1 : 0);
            if (Apps.All(a => a.Id != id)) Apps.Add(new(id, id, known));
        }
        public AppVersionFile? Find(AppVersionWay? way, string program) => Files.TryGetValue(program, out var file) ? new(program, 1, DateTime.UnixEpoch.AddDays(file.Changed)) : null;
        public string? Read(AppVersionWay? way, AppVersionFile file)
        {
            Interlocked.Increment(ref Reads);
            if (Fails is { } e && (FailsFor is null || FailsFor == file.Path)) throw e;
            return Files[file.Path].Text;
        }
    }

    private readonly Pc _pc = new();
    private int _asked;
    private volatile bool _flight;

    private InstalledVersions Installed(params AppVersionWay[] ways) =>
        new(_pc, _pc, () => new(ways), () => { Interlocked.Increment(ref _asked); return _flight; }, _clock, _log.Enqueue);

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 1000 && !done(); i++) await Task.Delay(5);
        Assert.True(done());
    }

    /// <summary>Time passes, and the look it brings is over: a second one can't begin before.</summary>
    private async Task After(TimeSpan time)
    {
        for (var i = 0; i < 2; i++)
        {
            var before = Volatile.Read(ref _asked);
            _clock.Advance(i == 0 ? time : AppVersions.Again);
            await Until(() => Volatile.Read(ref _asked) > before);
        }
    }

    // K3-R5: the scan at the first look slows the start or runs in a flight.

    [Fact]
    public async Task Nothing_is_scanned_or_read_before_the_first_look_or_while_a_flight_is_open()
    {
        var tables = 0;
        _pc.Put("example-app", "1.2.3");
        await using var installed = new InstalledVersions(_pc, _pc, () => { tables++; return new([]); }, () => { Interlocked.Increment(ref _asked); return _flight; }, _clock, _log.Enqueue);
        installed.Start();
        // A page looks at the apps before that: it is not followed by a reading.
        await _pc.ScanAsync();
        _pc.Has = false;
        _clock.Advance(AppVersions.First - TimeSpan.FromSeconds(1));
        await Task.Delay(50);
        Assert.Equal((1, 0, 0, 0), (_pc.Scans, _pc.Reads, tables, _asked));
        _flight = true;
        await After(TimeSpan.FromSeconds(1));
        await _pc.ScanAsync();
        await After(AppVersions.Every);
        Assert.Equal((2, 0, 0), (_pc.Scans, _pc.Reads, tables));
        Assert.Empty(installed.All);
        _flight = false;
        await After(AppVersions.Again);
        Assert.Equal((2, 1), (_pc.Scans, _pc.Reads));
        Assert.Equal("1.2.3", installed.All["example-app"]);
    }

    [Fact]
    public async Task The_first_look_makes_the_scan_that_nobody_made_and_no_second_one()
    {
        _pc.Put("example-app", "1.2.3");
        await using var installed = Installed();
        installed.Start();
        await After(AppVersions.First);
        await After(AppVersions.Every);
        Assert.Equal((1, 1), (_pc.Scans, _pc.Reads));
        Assert.Equal("1.2.3", installed.All["example-app"]);
    }

    /// <summary>A scan that hangs holds neither the caller of the start nor the end of the program.</summary>
    [Fact]
    public async Task Neither_the_start_nor_the_end_waits_for_a_scan()
    {
        var never = new TaskCompletionSource();
        _pc.Scan = () => never.Task;
        var installed = Installed();
        installed.Start();
        _clock.Advance(AppVersions.First);
        await Until(() => _pc.Scans == 1);
        await installed.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Empty(_log);
    }

    [Fact]
    public async Task A_flight_that_opens_during_the_look_ends_it_and_the_first_minute_after_it_goes_on()
    {
        _pc.Put("one", "1.0");
        _pc.Put("two", "2.0");
        _pc.Scan = () => { _flight = true; return Task.CompletedTask; };
        await using var installed = Installed();
        installed.Start();
        await After(AppVersions.First);
        Assert.Equal((1, 0), (_pc.Scans, _pc.Reads));
        _flight = false;
        await After(AppVersions.Again);
        Assert.Equal(2, installed.All.Count);
    }

    // K3-R4: an update is never noticed.

    [Fact]
    public async Task A_changed_file_is_read_again_within_a_minute_and_an_unchanged_one_never()
    {
        var changes = 0;
        _pc.Put("one", "1.0");
        _pc.Put("two", null);
        await using var installed = Installed();
        installed.Changed += () => Interlocked.Increment(ref changes);
        installed.Start();
        await After(AppVersions.First);
        Assert.Equal((2, 1), (_pc.Reads, changes));
        Assert.True(installed.All.TryGetValue("two", out var none) && none is null);
        await _pc.ScanAsync();
        await After(AppVersions.Again);
        Assert.Equal((2, 1), (_pc.Reads, changes));
        _pc.Put("one", "1.1");
        await After(AppVersions.Again);
        Assert.Equal((3, 2), (_pc.Reads, changes));
        Assert.Equal("1.1", installed.All["one"]);
        // Written anew with the same version: read, and nobody is told.
        _pc.Put("one", "1.1");
        await After(AppVersions.Again);
        Assert.Equal((4, 2), (_pc.Reads, changes));
        // The app went.
        _pc.Files.TryRemove("one", out _);
        await After(AppVersions.Again);
        Assert.Null(installed.All["one"]);
    }

    [Fact]
    public async Task A_changed_own_file_beside_an_unchanged_program_gives_the_new_version()
    {
        _pc.Apps.Add(new("example-app", App("Example"), null));
        await using var installed = new InstalledVersions(_windows, _pc, () => new([Own]), () => { Interlocked.Increment(ref _asked); return false; }, _clock, _log.Enqueue);
        installed.Start();
        await After(AppVersions.First);
        Assert.Equal("1.2.3", installed.All["example-app"]);
        File.WriteAllText(OwnFile("Example"), """{"Version":"1.2.4"}""");
        File.SetLastWriteTimeUtc(OwnFile("Example"), DateTime.UtcNow.AddMinutes(1));
        await After(AppVersions.Again);
        Assert.Equal("1.2.4", installed.All["example-app"]);
    }

    [Fact]
    public async Task A_file_that_is_held_is_read_again_a_minute_later()
    {
        _pc.Put("one", "1.0");
        _pc.Fails = new IOException("held");
        await using var installed = Installed();
        installed.Start();
        await After(AppVersions.First);
        Assert.Null(installed.All["one"]);
        _pc.Fails = null;
        await After(AppVersions.Again);
        Assert.Equal("1.0", installed.All["one"]);
        Assert.Empty(_log);
    }

    [Theory]
    [InlineData(" 1.2.3 ", "1.2.3")]
    [InlineData("3.12.1-beta+eeb96", "3.12.1-beta+eeb96")]
    [InlineData("0.0.0.0", null)]
    [InlineData("unknown", null)]
    [InlineData("", null)]
    [InlineData("1.2\n.3", null)]
    [InlineData("1.2\u202E.3", null)]
    public async Task A_text_that_is_no_version_is_none(string text, string? version)
    {
        _pc.Put("one", text);
        _pc.Put("long", new string('1', VersionPattern.MostText + 1));
        await using var installed = Installed();
        installed.Start();
        await After(AppVersions.First);
        Assert.Equal(version, installed.All["one"]);
        Assert.Null(installed.All["long"]);
    }

    // The uninstall list, by the scan's own match.

    [Theory]
    [InlineData("v7.5.10", "FSUIPC7 v7.5.10|v7.5.10")]
    [InlineData("v7.5.10", "fsuipc7|v7.5.10", "FSUIPC7 v7.5.10|v7.5.10", "FSUIPC7 Extras|1.0")]
    [InlineData(null, "FSUIPC7 v7.5.10|v7.5.10", "FSUIPC7 v7.5.9|v7.5.9")]
    [InlineData(null, "FSUIPC7 v7.5.10|v7.5.10", "FSUIPC7|")]
    [InlineData(null, "FSUIPC7 Extras|1.0", "My FSUIPC7|2.0")]
    [InlineData(null)]
    public async Task An_uninstall_entry_is_found_by_the_app_s_whole_name_and_two_that_differ_say_nothing(string? version, params string[] entries)
    {
        _pc.Records = entries.Select(e => e.Split('|')).Select(e => new AppRecord(e[0], null, null, e[1].Length > 0 ? e[1] : null)).ToList();
        // Its program says something else, which is not looked at.
        _pc.Put("fsuipc7", "9.9.9", WayPoint.App.Services.KnownApps.Find("fsuipc7"));
        await using var installed = Installed(Way(AppVersionRead.UninstallEntry, "fsuipc7"));
        installed.Start();
        await After(AppVersions.First);
        Assert.Equal(version, installed.All["fsuipc7"]);
        Assert.Equal(0, _pc.Reads);
        // After an update the next scan has the new entry.
        _pc.Records = [new("FSUIPC7 v7.6.0", null, null, "v7.6.0")];
        await _pc.ScanAsync();
        await After(AppVersions.Again);
        Assert.Equal("v7.6.0", installed.All["fsuipc7"]);
    }

    // K3-R3: a path with the user name reaches a view or a log.

    [Fact]
    public async Task What_is_read_and_logged_holds_no_path_and_no_text_of_a_file()
    {
        var program = $@"C:\{"Users"}\example-pilot\App\Example.exe";
        _pc.Put(program, "1.2.3");
        _pc.Apps[0] = new("example-app", program, null);
        await using var installed = Installed();
        installed.Start();
        await After(AppVersions.First);
        Assert.Equal("""{"example-app":"1.2.3"}""", JsonSerializer.Serialize(installed.All));
        Assert.DoesNotContain("example-pilot", $"{_pc.Apps[0]} {_pc.Find(null, program)}");
        _pc.Put(program, "1.2.4");
        _pc.Fails = new InvalidOperationException($"{program} says 1.2.4");
        await After(AppVersions.Again);
        Assert.Equal("App versions: an installed one was not read (InvalidOperationException).", Assert.Single(_log));
        Assert.Null(installed.All["example-app"]);
        _pc.Fails = null;
        await After(AppVersions.Again);
        Assert.Equal("1.2.4", installed.All["example-app"]);
    }

    // The apps of this PC, as the page's rows have them.

    [Fact]
    public async Task The_places_are_those_of_the_rows_and_a_scan_an_added_and_a_forgotten_app_are_told()
    {
        const string added = @"C:\Invented\Mine\mine.exe", bridge = @"C:\Invented\Bridge\bridge.exe", nobodys = @"C:\Invented\Other\other.exe";
        var known = WayPoint.App.Services.KnownApps;
        var pc = new FixedApps(known);
        pc.Listed.Clear();
        foreach (var (path, name) in new[] { (added, "Mine"), (bridge, "SimBridge"), (nobodys, "Other") })
        {
            pc.Put(path, name);
            pc.Listed.Add(new(name, path, ""));
        }
        pc.Records.Add(new("Example 1.0", null, null, "1.0"));
        var detector = new FixedProgramDetector(Support.Programs);
        var setup = new SetupService(new JsonSettingsStore(_folder.Path, _log.Enqueue), new WayPoint.Core.Plans.PlanReader(null!), detector);
        var apps = new AppsService(new(pc, pc, pc, pc, pc, pc, pc, new FixedProgramWatch(), _clock), setup, detector);
        var told = 0;
        apps.Looked += () => told++;
        IInstalledApps installed = apps;
        Assert.False(installed.Scanned);
        Assert.Empty(apps.Records);
        await apps.ScanAsync();
        Assert.Equal((true, 1, "1.0"), (installed.Scanned, told, Assert.Single(apps.Records).DisplayVersion));

        var tools = known.Apps.Where(a => a.Tool is { } tool && detector.Executable(tool) is not null).Select(a => a.Id).ToList();
        Assert.NotEmpty(tools);
        Assert.Equal(["flybywire-simbridge", .. tools], apps.Places().Select(p => p.Id));
        Assert.Equal((bridge, "flybywire-simbridge"), (apps.Places()[0].Program, apps.Places()[0].Known!.Id));

        var id = AppScan.IdOf(added);
        Assert.Equal(AppResult.Ok, await apps.ChangeAsync(id, new(true, null, null), setup.Version));
        Assert.Equal(2, told);
        Assert.Equal((added, null), (apps.Places().Single(p => p.Id == id).Program, apps.Places().Single(p => p.Id == id).Known));
        Assert.Equal(AppResult.Ok, await apps.ChangeAsync(id, new(false, null, null), setup.Version));
        Assert.Equal(2, told);
        // The pilot approved the file it was moved to.
        const string moved = @"C:\Invented\Moved\mine.exe";
        Assert.Equal(SetupResult.Ok, await apps.ApproveAsync(id, moved, new string('a', 64)));
        Assert.Equal((3, moved), (told, apps.Places().Single(p => p.Id == id).Program));
        Assert.Equal(AppResult.Ok, await apps.ForgetAsync(id, setup.Version));
        Assert.Equal(4, told);
        Assert.DoesNotContain(apps.Places(), p => p.Id == id);
    }

    /// <summary>Flows looks by itself when it is first opened: the look in the background a minute after the start is not the pilot's.</summary>
    [Fact]
    public async Task The_scan_in_the_background_is_not_the_first_look_of_the_page()
    {
        const string later = @"C:\Invented\Later\later.exe";
        var pc = new FixedApps(WayPoint.App.Services.KnownApps);
        var detector = new FixedProgramDetector(Support.Programs);
        var setup = new SetupService(new JsonSettingsStore(_folder.Path, _log.Enqueue), new WayPoint.Core.Plans.PlanReader(null!), detector);
        var apps = new AppsService(new(pc, pc, pc, pc, pc, pc, pc, new FixedProgramWatch(), _clock), setup, detector);
        IInstalledApps background = apps;
        await background.ScanAsync();
        Assert.True(background.Scanned);
        Assert.False(apps.View(true).Scanned);
        // Installed after that look.
        pc.Put(later, "Later");
        pc.Listed.Add(new("Later", later, ""));
        Assert.Contains((await apps.ChoicesAsync("installed")).Apps, a => a.Name == "Later");
        Assert.True(apps.View(true).Scanned);
        // From here on the page looks again only when it is asked to.
        pc.Listed.RemoveAll(a => a.Target == later);
        Assert.Contains((await apps.ChoicesAsync("installed")).Apps, a => a.Name == "Later");
    }
}
