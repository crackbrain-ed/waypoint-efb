using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.App;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>K6: how the plugins' programs are found, and what files.read, install.read and process.watch give. No test asks this PC's registry.</summary>
public sealed class ProgramTests : IDisposable
{
    private static readonly PluginRegistry Ours = Support.BuiltIns();

    private static readonly PluginManifest Reads = Manifested("reads", PluginKind.App, Capability.InstallRead, Capability.FilesRead, Capability.ProcessWatch) with
    {
        Program = new("ExampleApp")
        { Record = new(RecordBy.UserKey, "Example App"), Reads = [new(FolderRoot.Install, ["Logs"]), new(FolderRoot.LocalData, ["Example App", "Logs"])] },
    };

    private const string ReadsKey = $@"{MadeUpPc.UserList}\Example App";

    private readonly MadeUpPc _pc = new();
    public void Dispose() => _pc.Dispose();

    private static ProgramAccess Of(string id) => Ours.Find(id)!.Manifest!.Program!;
    private string? FileOf(string tool) => _pc.Detector(Ours).Executable(tool);
    private T Service<T>(PluginManifest plugin) where T : class, IHostService => (T)PluginPc.Local(_pc.Finder, _ => true).For(plugin, typeof(T))!;
    private async Task<Answer<string>> Read(string path)
    {
        var said = await Service<IRootedFiles>(Reads).ReadAsync(path, default);
        return said.Is(out var file) ? Answer.Of(file.Text) : Answer.CantTell<string>(said.CantTell!);
    }

    // K6.1 and K6.2: found, and the program file, as declared.

    [Fact]
    public void Each_program_is_found_by_what_its_plugin_declares_and_by_nothing_else()
    {
        List<(string, bool Found, string?)> Now() => _pc.Detector(Ours).Detect().Select(d => (d.Id, d.Found, d.Via)).ToList();
        Assert.Equal([("msfs2024", false, null), ("gsx", false, null), ("any2gsx", false, null), ("activeSky", false, null), ("vpilot", false, null), ("pegasus", false, null)], Now());
        _pc.InstallAll();
        Assert.Equal([("msfs2024", true, "Steam"), ("gsx", true, "starts with the sim"), ("any2gsx", true, null), ("activeSky", true, null), ("vpilot", true, null),
            ("pegasus", true, null)], Now());

        // Each goes with its own sign, whatever else of it is left.
        _pc.Registry.Remove(MadeUpPc.GsxKey);
        Directory.Delete(Path.Combine(_pc.Roaming, "Any2GSX"), true);
        _pc.Registry.Set(MadeUpPc.SkyKey, "DisplayName", "Active Sky FS Example");
        _pc.Registry.Remove(MadeUpPc.VPilotKey);
        _pc.Registry.Remove(MadeUpPc.PegasusKey);
        Assert.Equal([true, false, false, false, false, false], Now().Select(d => d.Found));
    }

    [Fact]
    public void A_program_is_still_found_when_its_plugin_s_code_has_failed()
    {
        var plugin = Manifested("vpilot", PluginKind.App, Capability.InstallRead, Capability.ProgramStart, Capability.ProgramClose) with { Program = Of("vpilot") };
        var (registry, _) = Started([new TestPlugin(plugin, start: _ => throw new InvalidOperationException())]);
        Assert.NotNull(registry.All[0].Failed);
        _pc.InstallAll();
        // The others have no plugin here.
        Assert.Equal([ProgramId.Msfs2024, ProgramId.VPilot], _pc.Detector(registry).Detect().Where(d => d.Found).Select(d => d.Id));
    }

    /// <summary>The list of programs holds what the plugins declared.</summary>
    [Fact]
    public void The_declared_process_is_the_one_the_tool_has()
    {
        var tools = Support.Programs.All.Where(t => t != ProgramId.Msfs2024).ToList();
        Assert.Equal(tools.Select(Support.Programs.ProcessName), tools.Select(t => Of(t).Process));
        Assert.Equal(tools.Order(), Ours.All.Where(p => p.Manifest!.Program is not null).Select(p => p.Id).Order());
    }

    [Fact]
    public void The_program_file_is_the_icon_or_in_a_declared_folder()
    {
        _pc.InstallAll();
        string In(string tool, params string[] parts) => Path.Combine([_pc.InstallFolders[tool], .. parts]);
        Assert.Equal(In(ProgramId.Gsx, "couatl64", "couatl64_MSFS2024.exe"), FileOf(ProgramId.Gsx));
        Assert.Equal(In(ProgramId.Any2Gsx, "bin", "Any2GSX.exe"), FileOf(ProgramId.Any2Gsx));
        Assert.Equal(In(ProgramId.ActiveSky, "AS_FS.exe"), FileOf(ProgramId.ActiveSky));
        Assert.Equal(In(ProgramId.VPilot, "vPilot.exe"), FileOf(ProgramId.VPilot));
        Assert.Equal(In(ProgramId.Pegasus, "current", "Pegasus.exe"), FileOf(ProgramId.Pegasus));
        Assert.Null(FileOf(ProgramId.Msfs2024));
        Assert.Null(FileOf(ProgramId.SimBrief));

        // An icon that is the program is taken first, quoted and with its number as Windows writes it.
        var elsewhere = _pc.File(_pc.Home, "Elsewhere", "Pegasus.exe");
        _pc.Registry.Set(MadeUpPc.PegasusKey, "DisplayIcon", $"\"{elsewhere}\",0");
        Assert.Equal(elsewhere, FileOf(ProgramId.Pegasus));
        // The launcher in the install folder itself is never taken.
        _pc.Registry.Set(MadeUpPc.PegasusKey, "DisplayIcon", null);
        _pc.File(In(ProgramId.Pegasus, "Pegasus.exe"));
        File.Delete(In(ProgramId.Pegasus, "current", "Pegasus.exe"));
        Assert.Null(FileOf(ProgramId.Pegasus));
        // GSX's record is its maker's installer: that one's icon is never taken for GSX.
        File.Delete(FileOf(ProgramId.Gsx)!);
        _pc.Registry.Set(MadeUpPc.GsxRecord, "DisplayIcon", _pc.File(_pc.Home, "couatl64_MSFS2024.exe"));
        Assert.Null(FileOf(ProgramId.Gsx));
    }

    /// <summary>As before the move: a list that may not be read is passed over, and nothing of it is thrown.</summary>
    [Fact]
    public void What_may_not_be_read_is_not_there()
    {
        _pc.InstallAll();
        _pc.Registry.Barred.Add(MadeUpPc.MachineLists[0]);
        Assert.NotNull(FileOf(ProgramId.ActiveSky));
        _pc.Registry.Barred.UnionWith([MadeUpPc.MachineLists[1], MadeUpPc.SteamKey, MadeUpPc.GsxKey, MadeUpPc.VPilotKey, MadeUpPc.PegasusKey]);
        Assert.Equal([ProgramId.Any2Gsx], _pc.Detector(Ours).Detect().Where(d => d.Found).Select(d => d.Id));
        Assert.Null(FileOf(ProgramId.ActiveSky));
        Assert.Null(_pc.Finder.ReadFolder(Of("pegasus")));
    }

    // K6.2, K6.3 and risk 4: the log folder, and what a registry value must be before it is a path.

    [Fact]
    public void The_log_folder_is_the_one_beside_the_program_else_the_documented_one()
    {
        Assert.DoesNotContain(typeof(IProgramDetector).GetMethods(), m => m.Name.Contains("Logs"));
        Assert.Null(_pc.Finder.ReadFolder(Of("pegasus")));
        _pc.InstallAll();
        var beside = Path.Combine(_pc.InstallFolders[ProgramId.Pegasus], "Logs");
        Assert.Equal(beside, _pc.Finder.ReadFolder(Of("pegasus")));
        Directory.Delete(beside);
        // Given whether it is there or not, as before.
        Assert.Equal(Path.Combine(_pc.Local, "vAMSYS-Pegasus", "Logs"), _pc.Finder.ReadFolder(Of("pegasus")));
        Assert.Null(_pc.Finder.ReadFolder(Of("vpilot")));
    }

    [Theory]
    [InlineData(@"\\server\share")]
    [InlineData("//server/share")]
    [InlineData(@"\\?\C:\Example")]
    [InlineData(@"\\.\C:\Example")]
    [InlineData("Example")]
    [InlineData(@"..\Example")]
    [InlineData(@"\Example")]
    [InlineData("C:Example")]
    [InlineData("")]
    [InlineData(" ")]
    public void An_install_record_without_a_full_local_path_gives_nothing(string recorded)
    {
        _pc.InstallAll();
        _pc.Registry.Set(MadeUpPc.PegasusKey, "InstallLocation", recorded);
        _pc.Registry.Set(MadeUpPc.SkyKey, "InstallLocation", recorded);
        _pc.Registry.Set(MadeUpPc.VPilotKey, "DisplayIcon", recorded + @"\vPilot.exe");
        Assert.Equal(Path.Combine(_pc.Local, "vAMSYS-Pegasus", "Logs"), _pc.Finder.ReadFolder(Of("pegasus")));
        Assert.Null(_pc.Finder.ReadFolder(Of("pegasus") with { Reads = [new(FolderRoot.Install, ["Logs"])] }));
        Assert.All(new[] { ProgramId.Pegasus, ProgramId.ActiveSky, ProgramId.VPilot }, t => Assert.Null(FileOf(t)));
    }

    [Fact]
    public void Quotes_in_the_install_folder_give_no_folder_to_read_in_and_are_taken_off_for_the_program_file()
    {
        _pc.InstallAll();
        _pc.Registry.Set(MadeUpPc.PegasusKey, "InstallLocation", $"\"{_pc.InstallFolders[ProgramId.Pegasus]}\"");
        Assert.Null(_pc.Finder.ReadFolder(Of("pegasus") with { Reads = [new(FolderRoot.Install, ["Logs"])] }));
        Assert.EndsWith(@"\current\Pegasus.exe", FileOf(ProgramId.Pegasus));
        // A value that is no text.
        _pc.Registry.Set(MadeUpPc.PegasusKey, "InstallLocation", 7);
        Assert.Null(FileOf(ProgramId.Pegasus));
    }

    // Risk 3 and K6.5: only what was declared is asked, and only read.

    [Fact]
    public void Only_the_declared_keys_and_the_lists_of_installed_programs_are_asked()
    {
        const string own = @"SOFTWARE\Example\App";
        _pc.InstallAll();
        var plugin = Reads with { Program = Reads.Program! with { Key = new(RegistryRoot.User, own) } };
        Assert.Equal("False", Said(Service<IInstallReader>(plugin).Found()));
        _pc.Registry.Add(RegistryRoot.User, own, ("Example", "marker"));
        Assert.Equal("True", Said(Service<IInstallReader>(plugin).Found()));
        Assert.Equal([(RegistryRoot.User, own, null)], _pc.Registry.Asked.Distinct());

        _pc.Registry.Asked.Clear();
        _pc.Detector(Ours).Detect();
        foreach (var tool in Support.Programs.All) FileOf(tool);
        _pc.Finder.ReadFolder(Of("pegasus"));
        (RegistryRoot, string)[] declared = [(RegistryRoot.User, MadeUpPc.SteamKey), (RegistryRoot.Machine, MadeUpPc.GsxKey), (RegistryRoot.User, MadeUpPc.VPilotKey), (RegistryRoot.User, MadeUpPc.PegasusKey)];
        Assert.All(_pc.Registry.Asked, a => Assert.True(declared.Contains((a.Root, a.Key))
            || a.Root == RegistryRoot.Machine && MadeUpPc.MachineLists.Any(l => a.Key.StartsWith(l, StringComparison.Ordinal)), a.Key));
        Assert.Equal(["DisplayIcon", "DisplayName", "InstallLocation", "Installed"], _pc.Registry.Asked.Select(a => a.Name).OfType<string>().Distinct().Order(StringComparer.Ordinal));

        // A plugin can name no key and no process, and gets a yes or a no.
        foreach (var service in new[] { typeof(IInstallReader), typeof(IOwnProcess) })
        {
            var only = Assert.Single(service.GetMethods());
            Assert.Equal(typeof(Answer<bool>), only.ReturnType);
            Assert.Empty(only.GetParameters());
        }
        // Of the log it names nothing: the core knows which files those are.
        Assert.Equal(["LinesBackAsync(Func`2, CancellationToken)", "ReadAsync(String, CancellationToken)"], typeof(IRootedFiles).GetMethods().Select(m => $"{m.Name}({string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name))})").Order());
    }

    private static string Said(Answer<bool> answer) => answer.Is(out var value) ? value.ToString() : answer.CantTell!;

    [Fact]
    public void Nothing_of_it_can_write()
    {
        static string Source(params string[] at) => File.ReadAllText(Path.Combine([PluginScanTests.Root(), "src", .. at]));
        var registry = Source("WayPoint.App", "WindowsRegistry.cs");
        Assert.Equal(1, Regex.Count(registry, @"OpenSubKey\(key, writable: false\)"));
        Assert.Equal(1, Regex.Count(registry, "OpenSubKey"));
        var all = registry + Source("WayPoint.App", "WindowsProgramDetector.cs") + Source("WayPoint.Core", "Plugins", "ProgramFinder.cs") + Source("WayPoint.Core", "Plugins", "PluginPc.cs") + Source("WayPoint.Core", "Plugins", "ProgramLog.cs");
        Assert.DoesNotMatch(@"SetValue|CreateSubKey|DeleteSubKey|DeleteValue|SetAccessControl|File\.(Write|Append|Create|Delete|Move|Copy)|Directory\.(Create|Delete|Move)|FileAccess\.(ReadWrite|Write)|FileMode\.(?!Open\b)", all);
        Assert.Equal(["Below", "Has", "Value"], typeof(IPcRegistry).GetMethods().Select(m => m.Name).Order());
    }

    // The three services.

    [Fact]
    public async Task A_service_speaks_of_the_plugin_s_own_program_only_and_leads_to_no_other_service()
    {
        List<string> asked = [];
        bool? runs = true;
        var pc = PluginPc.Local(_pc.Finder, name => { asked.Add(name); return runs; });
        IOwnProcess Watch(PluginManifest of) => (IOwnProcess)pc.For(of, typeof(IOwnProcess))!;
        Assert.Equal("True", Said(Watch(Reads).Running()));
        runs = null;
        Assert.False(Watch(Reads).Running().Known);
        Assert.Equal(["ExampleApp", "ExampleApp"], asked);

        var none = Manifested("none");
        Assert.False(Watch(none).Running().Known);
        Assert.False(((IInstallReader)pc.For(none, typeof(IInstallReader))!).Found().Known);
        Assert.False((await ((IRootedFiles)pc.For(none, typeof(IRootedFiles))!).ReadAsync("a.txt", default)).Known);
        Assert.Equal(2, asked.Count);

        Type[] own = [typeof(IInstallReader), typeof(IOwnProcess), typeof(IRootedFiles)];
        Assert.All(own, s => Assert.Equal(s, Assert.Single(own, o => pc.For(Reads, s)!.GetType().IsAssignableTo(o))));
        Assert.Null(pc.For(Reads, typeof(IOwnSecrets)));
    }

    [Fact]
    public async Task On_the_invented_flight_every_program_is_there_and_nothing_is_asked_of_this_PC()
    {
        var pc = PluginPc.Invented(_pc.Home, plugin => plugin.Program!.Process == "ExampleApp");
        _pc.File(_pc.Home, "reads", "one.log");
        _pc.File(_pc.Home, "other", "two.log");
        var files = (IRootedFiles)pc.For(Reads, typeof(IRootedFiles))!;
        Assert.True((await files.ReadAsync("one.log", default)).Known);
        Assert.False((await files.ReadAsync("two.log", default)).Known);
        Assert.False((await files.ReadAsync(@"..\other\two.log", default)).Known);
        Assert.Equal("True", Said(((IInstallReader)pc.For(Reads, typeof(IInstallReader))!).Found()));
        Assert.Equal("True", Said(((IOwnProcess)pc.For(Reads, typeof(IOwnProcess))!).Running()));
        Assert.Empty(_pc.Registry.Asked);
    }

    // X12: no path leaves the root.

    private string InstallExample()
    {
        var install = _pc.Folder(_pc.Home, "Example");
        _pc.Registry.Add(RegistryRoot.User, ReadsKey, ("InstallLocation", install));
        File.WriteAllText(_pc.File(install, "Logs", "app.log"), "first line\nsecond");
        return install;
    }

    [Fact]
    public async Task A_file_below_the_folder_is_read_also_while_its_program_writes_it()
    {
        var install = InstallExample();
        using (new FileStream(Path.Combine(install, "Logs", "app.log"), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
        {
            Assert.True((await Read("app.log")).Is(out var text));
            Assert.Equal("first line\nsecond", text);
        }
        File.WriteAllText(_pc.File(install, "Logs", "2026 01", "app-1.log"), "older");
        Assert.True((await Read(@"2026 01\app-1.log")).Is(out var older));
        Assert.Equal("older", older);
        Assert.Equal("FileNotFoundException", (await Read("other.log")).CantTell);
        // Without the program its folder is not looked in.
        _pc.Registry.Remove(ReadsKey);
        Assert.Equal("no folder", (await Read("app.log")).CantTell);
    }

    [Fact]
    public async Task Any_path_but_plain_names_is_refused_unread()
    {
        var full = _pc.File(InstallExample(), "secret.txt");
        foreach (var path in new[]
        {
            "", ".", "..", @"..\secret.txt", "../secret.txt", @"a\..\..\secret.txt", @".\app.log", @"\app.log", "/app.log", "sub/app.log", full, @"\\?\" + full, @"\\.\C:\x", @"\\server\share\a.txt",
            "C:", "C:app.log", "CON", "con", "NUL.txt", "nul .txt", "COM1", "lpt1.log", "CONIN$", "app.log:stream", "app.log::$DATA", "app.log.", "app.log ", " app.log", "app*.log", "app.log\0",
            "app.log\n", "%APPDATA%", @"a\\b", @"a\", @"a\b\c\d\e\f", "SECRET~1.TXT", new string('a', 65), null!,
        })
            Assert.Equal("not a path below its folder", (await Read(path)).CantTell);
        Assert.Empty(_pc.Registry.Asked);
    }

    private static void Junction(string link, string target)
    {
        using var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        p.WaitForExit();
        Assert.True(Directory.Exists(link));
    }

    [Fact]
    public async Task A_link_below_the_root_is_not_followed()
    {
        var install = InstallExample();
        var away = _pc.Folder(_pc.Outside, "away");
        _pc.File(away, "secret.txt");
        var (logs, link) = (Path.Combine(install, "Logs"), Path.Combine(install, "Logs", "link"));
        Junction(link, away);
        Assert.Equal("a link", (await Read(@"link\secret.txt")).CantTell);
        Directory.Delete(link);

        // The declared folder itself.
        File.Delete(Path.Combine(logs, "app.log"));
        Directory.Delete(logs);
        Junction(logs, away);
        Assert.Equal("a link", (await Read("secret.txt")).CantTell);
        Directory.Delete(logs);
        Assert.True(File.Exists(Path.Combine(away, "secret.txt")));
    }

    /// <summary>K12.2: only where the manifest says so. The folder may be the pilot's own link; below it none is followed.</summary>
    [Fact]
    public async Task A_folder_read_as_it_stands_needs_no_record_and_may_be_a_link_itself()
    {
        var moved = _pc.Folder(_pc.Outside, "moved");
        File.WriteAllBytes(_pc.File(moved, "one.txt"), [0x31, 0xB0]);
        File.SetLastWriteTimeUtc(Path.Combine(moved, "one.txt"), new(2026, 1, 10, 9, 58, 0, DateTimeKind.Utc));
        var link = Path.Combine(_pc.Local, "Example Weather");
        Directory.CreateDirectory(_pc.Local);
        Junction(link, moved);
        var plugin = Reads with { Program = Reads.Program! with { Reads = [new(FolderRoot.LocalData, ["Example Weather"])], ReadsAsItStands = true, ReadsLatin1 = true } };
        Assert.True((await Service<IRootedFiles>(plugin).ReadAsync("one.txt", default)).Is(out var file));
        Assert.Equal(new FileText("1°", new(2026, 1, 10, 9, 58, 0, TimeSpan.Zero)), file);
        Assert.Equal("no folder", (await Service<IRootedFiles>(plugin with { Program = plugin.Program with { ReadsAsItStands = false } }).ReadAsync("one.txt", default)).CantTell);
        Junction(Path.Combine(moved, "further"), _pc.Folder(_pc.Outside, "away"));
        _pc.File(_pc.Outside, "away", "two.txt");
        Assert.Equal("a link", (await Service<IRootedFiles>(plugin).ReadAsync(@"further\two.txt", default)).CantTell);
        Directory.Delete(Path.Combine(moved, "further"));
        Directory.Delete(link);
        // Said of files that are not read, it is no manifest.
        Assert.Null(ManifestCheck.Refuse(plugin));
        Assert.NotNull(ManifestCheck.Refuse(plugin with { Program = plugin.Program with { Reads = [] } }));
    }

    /// <summary>K6's note for K16: the pilot may have moved the log folder and left a link. It was read then, and is.</summary>
    [Fact]
    public async Task The_daily_log_is_read_through_a_folder_that_is_a_link()
    {
        var plugin = Reads with { Program = Reads.Program! with { DailyLog = "example" } };
        var logs = Path.Combine(InstallExample(), "Logs");
        var moved = _pc.Folder(_pc.Outside, "moved");
        Directory.Delete(logs, recursive: true);
        Junction(logs, moved);
        var pc = PluginPc.Local(_pc.Finder, _ => true);
        var log = pc.LogOf(plugin)!;
        Assert.Same(log, pc.LogOf(plugin));
        Assert.True(log.Since("one").Readable);
        File.WriteAllText(Path.Combine(moved, "example20260110.log"), "first\r\nsecond\r\nhalf");
        File.WriteAllText(Path.Combine(moved, "example.log"), "another\n");
        Assert.Equal(["first", "second"], log.Since("one").Lines);
        List<string> back = [];
        var files = (IRootedFiles)pc.For(plugin, typeof(IRootedFiles))!;
        Assert.True((await files.LinesBackAsync(line => { back.Add(line); return line == "first"; }, default)).Is(out var found) && found);
        Assert.Equal(["second", "first"], back);
        Assert.True((await files.LinesBackAsync(_ => false, default)).Is(out found) && !found);
        // One that declares no log has none.
        Assert.Null(pc.LogOf(Reads));
        Assert.Equal("the log was not read", (await Service<IRootedFiles>(Reads).LinesBackAsync(_ => true, default)).CantTell);
        Directory.Delete(logs);
    }

    [Fact]
    public async Task A_file_that_is_too_long_is_can_t_tell()
    {
        var log = Path.Combine(InstallExample(), "Logs", "app.log");
        using (var file = new FileStream(log, FileMode.Create)) file.SetLength(PluginPc.MostBytes + 1);
        Assert.Equal("too long", (await Read("app.log")).CantTell);
        using (var file = new FileStream(log, FileMode.Create)) file.SetLength(PluginPc.MostBytes);
        Assert.True((await Read("app.log")).Known);
    }

    // X13: no path and no user name in what comes out.

    [Fact]
    public async Task No_path_and_no_user_name_reaches_a_view_an_answer_or_the_log()
    {
        _pc.InstallAll();
        var install = InstallExample();
        // A file in use and a folder in a file's place: Windows' own words for these name the path.
        using var held = new FileStream(Path.Combine(install, "Logs", "app.log"), FileMode.Open, FileAccess.Read, FileShare.None);
        _pc.Folder(install, "Logs", "folder.log");

        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        IPluginHost? given = null;
        List<Func<IPlugin>> plugins = [.. WayPoint.Plugins.BuiltIn.All, () => new TestPlugin(Reads, start: h => given = h)];
        var registry = PluginRegistry.Start(plugins, log.Enqueue, Services.HostParts(new FixtureLoopback(_pc.Home, () => TimeSpan.Zero), PluginPc.Local(_pc.Finder, _ => null), PluginOutside.Nothing, PluginPages.Nothing));
        List<string> said = [];
        foreach (var path in new[] { "app.log", "folder.log", "none.log", @"..\app.log" }) said.Add((await given!.Get<IRootedFiles>().ReadAsync(path, default)).CantTell!);
        Assert.Equal(["IOException", "UnauthorizedAccessException", "FileNotFoundException", "not a path below its folder"], said);
        said.AddRange([Said(given!.Get<IInstallReader>().Found()), Said(given.Get<IOwnProcess>().Running())]);

        // The setup view on the detector, and wayPoint itself with these plugins and the reader of the real log folder.
        using var data = new TempFolder();
        var setup = new SetupService(new JsonSettingsStore(data.Path, log.Enqueue), new PlanReader(null!), _pc.Detector(registry));
        var view = JsonSerializer.Serialize(setup.View());
        Assert.Contains("starts with the sim", view);
        var pc = PluginPc.Local(_pc.Finder, _ => null, log.Enqueue);
        var reader = pc.LogOf(registry.Find("pegasus")!.Manifest!)!;
        var daily = Path.Combine(_pc.InstallFolders[ProgramId.Pegasus], "Logs", "pegasus20260110.log");
        reader.Since("one");
        using var heldLog = new FileStream(daily, FileMode.Create, FileAccess.Write, FileShare.None);
        reader.Since("one");
        Assert.Null(reader.Back(_ => true));
        Assert.Equal(["The Pegasus log was not read: IOException", "The Pegasus log was not read: IOException"], log.Where(l => l.Contains("was not read")));
        await using var host = await Host.Start(new QuietSource(), plugins: registry, pegasus: reader, tee: log.Enqueue);
        string[] shown = [view, .. said, (await host.State()).GetRawText(), await host.Http.GetStringAsync("/api/plugins"), await host.Http.GetStringAsync("/api/setup"), .. log];
        Assert.All(shown, s =>
        {
            Assert.DoesNotContain(MadeUpPc.User, s);
            Assert.DoesNotContain("Uninstall", s);
            Assert.DoesNotContain("couatl64", s);
        });
    }
}
