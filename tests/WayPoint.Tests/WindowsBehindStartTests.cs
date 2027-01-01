using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32.SafeHandles;
using WayPoint.App;
using WayPoint.Core.Apps;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Starting;

namespace WayPoint.Tests;

/// <summary>A start that leaves the front to the sim is the pilot's own start in all else. It starts a small program of our own, without a window.</summary>
public sealed class WindowsBehindStartTests : IDisposable
{
    private const int ShownNotActive = 4;
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private sealed class NoSim : ISimStart
    {
        public StartResult Start() => StartResult.NoFile;
    }

    private static Task<AppStarted> Start(string path, string options, bool behind)
    {
        IAppStarter starter = new WindowsToolStarter(SimSourceKind.Real, Support.Programs, _ => null, new NoSim());
        return behind ? starter.StartBehindAsync(path, options, default) : starter.StartAsync(path, options, default);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, ShownNotActive)]
    public async Task Only_how_the_window_is_shown_differs(bool behind, int show)
    {
        var exe = QuietTestProgram.In(_folder.Path);
        var home = Path.GetDirectoryName(exe)!;
        var started = await Start(exe, """told "two words" a&b %TEMP% | more""", behind);
        var told = Path.Combine(home, "told.txt");
        Assert.True(SpinWait.SpinUntil(() => File.Exists(told), Support.Hung), "The program said nothing.");
        var said = File.ReadAllLines(told);

        Assert.Equal($"{show}", said[0]);
        Assert.Equal(home, said[1]);
        Assert.Equal((AppStartResult.Started, new AppRun(int.Parse(said[2]), long.Parse(said[3]), exe)), (started.Result, started.Run));
        Assert.Equal(Environment.GetEnvironmentVariable("PATH"), said[4]);
        // The file itself first: neither the spaces in its path nor what the pilot typed makes another program of it.
        Assert.Equal([exe, "told", "two words", "a&b", "%TEMP%", "|", "more"], said[5..]);
    }

    [Fact]
    public async Task A_program_in_the_tray_has_started_and_holds_nothing_wayPoint_has_open()
    {
        var exe = QuietTestProgram.In(_folder.Path);
        var file = Path.Combine(_folder.Path, "open.txt");
        AppStarted started;
        using (new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None | FileShare.Inheritable))
            started = await Start(exe, "tray", behind: true);
        Assert.Equal(AppStartResult.Started, started.Result);
        using var process = Process.GetProcessById(started.Run!.ProcessId);
        try
        {
            File.Delete(file);
            Assert.False(process.HasExited);
        }
        finally
        {
            process.Kill();
            process.WaitForExit();
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("another")]
    public void The_quiet_copy_ends_at_once_when_it_is_started_with_anything_else(string options)
    {
        using var process = Process.Start(new ProcessStartInfo(QuietTestProgram.In(_folder.Path), options) { UseShellExecute = false })!;
        Assert.True(process.WaitForExit(Support.Hung));
        Assert.Equal(3, process.ExitCode);
    }

    [Fact]
    public async Task A_start_Windows_refuses_says_the_same_both_ways()
    {
        var broken = Path.Combine(_folder.Path, "broken.exe");
        File.WriteAllText(broken, "no program");
        var info = new ProcessStartInfo(broken) { WorkingDirectory = _folder.Path };
        var today = Assert.Throws<Win32Exception>(() => Process.Start(info));
        Assert.Equal(today.NativeErrorCode, Assert.Throws<Win32Exception>(() => WindowsBehindStart.Start(info)).NativeErrorCode);
        Assert.Equal(new AppStarted(AppStartResult.Refused), await Start(broken, "", behind: true));
        Assert.Equal(new AppStarted(AppStartResult.Missing), await Start(Path.Combine(_folder.Path, "gone.exe"), "", behind: true));
    }

    /// <summary>A tool, by stand-ins for both ways: what went which way, and what the start answers.</summary>
    [Theory]
    [InlineData(false, 0, StartResult.Started, "plain")]
    [InlineData(true, 5, StartResult.Refused, "behind")]
    // It asks for administrator rights: Windows' own question comes as for a press.
    [InlineData(true, 740, StartResult.Started, "behind shell")]
    public async Task A_tool_goes_the_way_it_is_asked_to(bool behind, int error, StartResult result, string ways)
    {
        List<string> went = [];
        var exe = Path.Combine(_folder.Path, "Example.exe");
        File.WriteAllText(exe, "");
        var starter = new WindowsToolStarter(SimSourceKind.Real, Support.ProgramsRunningAs("Example"), _ => exe, new NoSim(), info =>
        {
            went.Add(info.UseShellExecute ? "shell" : "plain");
            return null;
        }, _ => DriveType.Fixed, behind: (Func<ProcessStartInfo, (int, SafeProcessHandle)>)(_ =>
        {
            went.Add("behind");
            throw new Win32Exception(error);
        }));
        Assert.Equal(result, await (behind ? starter.StartBehindAsync(ProgramId.VPilot, default) : starter.StartAsync(ProgramId.VPilot, default)));
        Assert.Equal(ways, string.Join(' ', went));
    }
}
