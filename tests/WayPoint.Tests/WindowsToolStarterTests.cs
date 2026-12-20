using System.ComponentModel;
using System.Diagnostics;
using WayPoint.App;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Starting;

namespace WayPoint.Tests;

/// <summary>The closer's and the starter's tests both act on processes of the test program, so they never run side by side.</summary>
public static class WindowsProgramTests
{
    public const string Name = "The test program";
}

/// <summary>The real starter with stand-ins, and with a small program of our own. Nothing else is ever started.</summary>
[Collection(WindowsProgramTests.Name)]
public sealed class WindowsToolStarterTests
{
    private const string Name = "WayPoint.TestWindow";
    private static readonly string Exe = Path.Combine(AppContext.BaseDirectory, Name + ".exe");

    private sealed class Sim(StartResult result = StartResult.Started) : ISimStart
    {
        public int Calls;
        public StartResult Start() { Calls++; return result; }
    }

    private static WindowsToolStarter Starter(string? path, List<ProcessStartInfo> created, Exception? fails = null,
        DriveType drive = DriveType.Fixed, ISimStart? sim = null, string process = Name) =>
        new(SimSourceKind.Real, _ => process, _ => path, sim ?? new Sim(), info =>
        {
            created.Add(info);
            if (fails is not null) throw fails;
            return null;
        }, _ => drive);

    [Fact]
    public async Task The_program_file_is_created_without_arguments_in_its_own_folder()
    {
        List<ProcessStartInfo> created = [];
        Assert.Equal(StartResult.Started, await Starter(Exe, created).StartAsync(ToolId.VPilot, default));
        var info = Assert.Single(created);
        Assert.Equal((Exe, "", false, AppContext.BaseDirectory.TrimEnd('\\'), ""),
            (info.FileName, info.Arguments, info.UseShellExecute, info.WorkingDirectory, info.Verb));
        Assert.Empty(info.ArgumentList);
        Assert.False(info.RedirectStandardOutput || info.RedirectStandardInput || info.RedirectStandardError);
    }

    public static TheoryData<string?> Refused => new()
    {
        null,
        Path.Combine(AppContext.BaseDirectory, "WayPoint.App.exe"),
        @"\\server\share\" + Name + ".exe",
        Name + ".exe",
        Path.Combine(AppContext.BaseDirectory, "gone", Name + ".exe"),
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public async Task Nothing_is_created_for_a_path_that_is_not_the_programs_own(string? path)
    {
        List<ProcessStartInfo> created = [];
        Assert.Equal(StartResult.NoFile, await Starter(path, created).StartAsync(ToolId.VPilot, default));
        Assert.Empty(created);
    }

    [Fact]
    public async Task Nothing_is_created_on_a_mapped_network_drive_or_for_a_tool_outside_the_list()
    {
        List<ProcessStartInfo> created = [];
        var sim = new Sim();
        Assert.Equal(StartResult.NoFile, await Starter(Exe, created, drive: DriveType.Network, sim: sim).StartAsync(ToolId.VPilot, default));
        foreach (var tool in new[] { ToolId.Gsx, ToolId.Any2Gsx, ToolId.SimBrief })
            Assert.Equal(StartResult.NoFile, await Starter(Exe, created, sim: sim).StartAsync(tool, default));
        Assert.Empty(created);
        Assert.Equal(0, sim.Calls);
    }

    [Fact]
    public async Task An_apps_start_has_no_arguments_and_no_shell_and_a_network_drive_is_refused()
    {
        List<ProcessStartInfo> created = [];
        WayPoint.Core.Apps.IAppStarter starter = Starter(null, created);
        Assert.Equal(WayPoint.Core.Apps.AppStartResult.Started, (await starter.StartAsync(Exe, "", default)).Result);
        var info = Assert.Single(created);
        Assert.Equal((Exe, "", false, AppContext.BaseDirectory.TrimEnd('\\'), ""),
            (info.FileName, info.Arguments, info.UseShellExecute, info.WorkingDirectory, info.Verb));
        Assert.Empty(info.ArgumentList);

        WayPoint.Core.Apps.IAppStarter far = Starter(null, created, drive: DriveType.Network);
        Assert.Equal(WayPoint.Core.Apps.AppStartResult.Missing, (await far.StartAsync(Exe, "", default)).Result);
        WayPoint.Core.Apps.IAppStarter admin = Starter(null, [], new Win32Exception(740));
        Assert.Equal(WayPoint.Core.Apps.AppStartResult.NeedsAdmin, (await admin.StartAsync(Exe, "", default)).Result);
        Assert.Single(created);
    }

    [Fact]
    public async Task A_program_that_asks_for_admin_rights_is_handed_to_Windows_which_shows_its_own_prompt()
    {
        List<ProcessStartInfo> created = [];
        var starter = new WindowsToolStarter(SimSourceKind.Real, _ => Name, _ => Exe, new Sim(), info =>
        {
            created.Add(info);
            if (!info.UseShellExecute) throw new Win32Exception(740);
            return null;
        }, _ => DriveType.Fixed);
        Assert.Equal(StartResult.Started, await starter.StartAsync(ToolId.VPilot, default));
        Assert.Equal([false, true], created.Select(c => c.UseShellExecute));
        // Windows asks, not wayPoint: no "runas" verb, no arguments.
        Assert.All(created, c => Assert.Equal(("", ""), (c.Verb, c.Arguments)));
        WayPoint.Core.Apps.IAppStarter app = starter;
        Assert.Equal(WayPoint.Core.Apps.AppStartResult.Started, (await app.StartAsync(Exe, "", default)).Result);
    }

    [Theory]
    [InlineData("FlightSimulator2024.exe")]
    [InlineData("& calc.exe")]
    [InlineData("| more")]
    [InlineData("%TEMP%")]
    [InlineData("a \" b")]
    public async Task Start_options_reach_the_program_as_typed_both_ways_and_one_program_starts(string options)
    {
        foreach (var admin in new[] { false, true })
        {
            List<ProcessStartInfo> created = [];
            WayPoint.Core.Apps.IAppStarter starter = new WindowsToolStarter(SimSourceKind.Real, _ => null, _ => null, new Sim(), info =>
            {
                if (admin && !info.UseShellExecute) throw new Win32Exception(740);
                created.Add(info);
                return null;
            }, _ => DriveType.Fixed);
            Assert.Equal(WayPoint.Core.Apps.AppStartResult.Started, (await starter.StartAsync(Exe, options, default)).Result);
            var info = Assert.Single(created);
            Assert.Equal((Exe, options, admin, AppContext.BaseDirectory.TrimEnd('\\'), ""),
                (info.FileName, info.Arguments, info.UseShellExecute, info.WorkingDirectory, info.Verb));
            Assert.Empty(info.ArgumentList);
        }
    }

    [Theory]
    [InlineData(".cmd")]
    [InlineData(".bat")]
    public async Task A_command_file_with_options_starts_nothing(string ending)
    {
        using var folder = new TempFolder();
        var path = Path.Combine(folder.Path, "example" + ending);
        File.WriteAllText(path, "");
        List<ProcessStartInfo> created = [];
        WayPoint.Core.Apps.IAppStarter starter = Starter(null, created);
        Assert.Equal(WayPoint.Core.Apps.AppStartResult.Missing, (await starter.StartAsync(path, "a", default)).Result);
        Assert.Empty(created);
    }

    [Theory]
    [InlineData(740, StartResult.NeedsAdmin)]
    [InlineData(5, StartResult.Refused)]
    public async Task A_start_Windows_refuses_is_told_apart(int error, StartResult result) =>
        Assert.Equal(result, await Starter(Exe, [], new Win32Exception(error)).StartAsync(ToolId.VPilot, default));

    [Fact]
    public async Task MSFS_goes_to_the_sim_start_alone()
    {
        List<ProcessStartInfo> created = [];
        var sim = new Sim(StartResult.NoFile);
        Assert.Equal(StartResult.NoFile, await Starter(Exe, created, sim: sim).StartAsync(ToolId.Msfs2024, default));
        Assert.Equal((1, 0), (sim.Calls, created.Count));
    }

    [Fact]
    public void Neither_real_starter_can_be_built_for_the_fake_source()
    {
        Assert.Throws<InvalidOperationException>(() => new WindowsToolStarter(SimSourceKind.Replay, _ => null, _ => null, new Sim()));
        Assert.Throws<InvalidOperationException>(() => new WindowsSimStart(SimSourceKind.Replay));
    }

    [Theory]
    [InlineData("steam", "", StartResult.Started, "open steam://rungameid/2537590")]
    [InlineData("store", "Microsoft.Limitless_8wekyb3d8bbwe!App", StartResult.Started, "activate Microsoft.Limitless_8wekyb3d8bbwe!App")]
    [InlineData("store", "", StartResult.NoFile, "")]
    [InlineData("store", "Microsoft.Limitless_8wekyb3d8bbwe!App Microsoft.Limitless_8wekyb3d8bbwe!Other", StartResult.NoFile, "")]
    [InlineData("store", "Some.Other_abc!App", StartResult.NoFile, "")]
    [InlineData("none", "", StartResult.NoFile, "")]
    public void Each_copy_of_the_sim_is_started_its_own_way(string copy, string ids, StartResult result, string calls)
    {
        List<string> made = [];
        var sim = new WindowsSimStart(SimSourceKind.Real, new(
            () => copy == "steam" ? SimCopy.Steam : copy == "store" ? SimCopy.Store : SimCopy.None,
            address => made.Add("open " + address),
            _ => ids.Split(' ', StringSplitOptions.RemoveEmptyEntries),
            id => made.Add("activate " + id)));
        Assert.Equal(result, sim.Start());
        Assert.Equal(calls, string.Join(";", made));
    }

    [Fact]
    public async Task The_started_program_has_no_arguments_runs_in_its_own_folder_and_outlives_its_starter()
    {
        foreach (var other in Process.GetProcessesByName(Name)) { other.Dispose(); Assert.Fail("A test window from elsewhere is running."); }
        using var starter = Process.Start(new ProcessStartInfo(Exe, $"start \"{Exe}\"") { RedirectStandardOutput = true, UseShellExecute = false })!;
        // Not read to its end: the program it started may hold the pipe.
        Assert.Equal("Started", await starter.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.True(starter.WaitForExit(20_000));
        var folder = AppContext.BaseDirectory.TrimEnd('\\');
        Process? ours = null;
        try
        {
            var expected = $"wayPoint test window [0] {folder}";
            for (var i = 0; i < 200 && ours is null; i++)
            {
                await Task.Delay(100);
                // Its window is off the screen; the title says what it was started with.
                ours = Process.GetProcessesByName(Name).FirstOrDefault(p => p.Id != starter.Id
                    && p.MainModule?.FileName.Equals(Exe, StringComparison.OrdinalIgnoreCase) == true && p.MainWindowTitle == expected);
            }
            Assert.NotNull(ours);
            Assert.False(ours.HasExited);
        }
        finally
        {
            if (ours is not null) { ours.Kill(); ours.WaitForExit(5000); ours.Dispose(); }
        }
    }
}
