using System.Diagnostics;
using System.Text.RegularExpressions;
using WayPoint.App;
using WayPoint.Core.Closing;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;

namespace WayPoint.Tests;

/// <summary>
/// The real closer against a small program of our own, and nothing else. It acts on every process of that name and
/// path, so these run one at a time, in this one class, and none starts while such a process exists.
/// </summary>
[Collection(WindowsProgramTests.Name)]
public sealed class WindowsToolCloserTests : IDisposable
{
    private const string Name = "WayPoint.TestWindow";
    private static readonly string Exe = Path.Combine(AppContext.BaseDirectory, Name + ".exe");
    private readonly List<Process> _started = [];

    public WindowsToolCloserTests()
    {
        var others = Process.GetProcessesByName(Name);
        foreach (var other in others) other.Dispose();
        Assert.True(others.Length == 0, "A test window from elsewhere is running; the closer must not be called.");
    }

    public void Dispose()
    {
        foreach (var process in _started)
        {
            // Only what this test started.
            if (!process.HasExited) process.Kill();
            process.WaitForExit(5000);
            process.Dispose();
        }
    }

    private async Task<Process> Start(string mode)
    {
        var process = Process.Start(new ProcessStartInfo(Exe, mode) { RedirectStandardOutput = true, UseShellExecute = false })!;
        _started.Add(process);
        Assert.Equal("ready", await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)));
        return process;
    }

    private static WindowsToolCloser Closer(TimeSpan? wait = null, WindowCalls? calls = null) =>
        new(SimSourceKind.Real, _ => Name, wait ?? TimeSpan.FromSeconds(2), TimeProvider.System, calls);

    private static Task<ToolClosed> Ask(WindowsToolCloser closer, string? executable = null, bool noPath = false) =>
        closer.CloseAsync(ToolId.VPilot, noPath ? null : executable ?? Exe, default);

    [Theory]
    [InlineData("normal")]
    [InlineData("two")]
    [InlineData("owned")]
    public async Task A_normal_window_closes(string mode)
    {
        var process = await Start(mode);
        Assert.Equal(new ToolClosed(CloseResult.Closed), await Ask(Closer(TimeSpan.FromSeconds(10))));
        Assert.True(process.HasExited);
    }

    [Fact]
    public async Task A_refusing_window_is_left_open_and_asked_once()
    {
        var process = await Start("refuse");
        var posts = 0;
        var closer = Closer(calls: Counting(() => posts++));
        Assert.Equal(new ToolClosed(CloseResult.LeftOpen, LeftOpen.StillOpen), await Ask(closer));
        Assert.Equal((1, false), (posts, process.HasExited));
    }

    [Theory]
    [InlineData("hide", LeftOpen.StillOpen)]
    [InlineData("tray", LeftOpen.NoWindow)]
    public async Task What_hides_or_has_no_window_is_left_open(string mode, LeftOpen why)
    {
        var process = await Start(mode);
        Assert.Equal(new ToolClosed(CloseResult.LeftOpen, why), await Ask(Closer()));
        Assert.False(process.HasExited);
    }

    [Fact]
    public async Task A_question_is_not_answered()
    {
        var process = await Start("question");
        // The first ask brings the question up; the dialog it opens is not touched.
        Assert.Equal(LeftOpen.StillOpen, (await Ask(Closer())).Why);
        var posts = 0;
        Assert.Equal(LeftOpen.Asking, (await Ask(Closer(calls: Counting(() => posts++)))).Why);
        Assert.Equal((0, false), (posts, process.HasExited));
    }

    [Fact]
    public async Task A_question_already_open_gets_nothing()
    {
        var process = await Start("asking");
        var posts = 0;
        Assert.Equal(new ToolClosed(CloseResult.LeftOpen, LeftOpen.Asking), await Ask(Closer(calls: Counting(() => posts++))));
        Assert.Equal((0, false), (posts, process.HasExited));
    }

    [Fact]
    public async Task Another_path_is_left_open()
    {
        var process = await Start("normal");
        var posts = 0;
        var closer = Closer(calls: Counting(() => posts++));
        Assert.Equal(LeftOpen.OtherPlace, (await Ask(closer, Path.Combine(AppContext.BaseDirectory, "elsewhere", Name + ".exe"))).Why);
        Assert.Equal(LeftOpen.NoPath, (await Ask(closer, noPath: true)).Why);
        Assert.Equal((0, false), (posts, process.HasExited));
    }

    [Fact]
    public async Task An_unreadable_path_is_left_open()
    {
        var process = await Start("normal");
        var posts = 0;
        var closer = Closer(calls: Counting(() => posts++) with { PathOf = _ => null });
        Assert.Equal(new ToolClosed(CloseResult.LeftOpen, LeftOpen.CantRead), await Ask(closer));
        Assert.Equal((0, false), (posts, process.HasExited));
    }

    [Fact]
    public async Task A_refused_post_is_said()
    {
        await Start("normal");
        var closer = Closer(calls: WindowsToolCloser.RealCalls with { PathOf = _ => Exe, Post = _ => PostOutcome.Refused });
        Assert.Equal(new ToolClosed(CloseResult.LeftOpen, LeftOpen.Refused), await Ask(closer));
    }

    [Fact]
    public async Task The_close_of_one_run_leaves_a_second_instance_of_the_program_open()
    {
        var ours = await Start("normal");
        var theirs = await Start("normal");
        var watch = new ProcessWatch();
        WayPoint.Core.Apps.AppRun run;
        using (var handle = ToolProcess.Open(ours.Id, out _)) run = new(ours.Id, ToolProcess.MadeAt(handle)!.Value, Exe);
        Assert.True(watch.Alive(run));
        Assert.Equal(true, ((WayPoint.Core.Apps.IAppWatch)watch).Running([Exe])[Exe]);
        WayPoint.Core.Apps.IAppCloser closer = Closer(TimeSpan.FromSeconds(10));
        Assert.Equal(new ToolClosed(CloseResult.NotRunning), await closer.CloseAsync(run with { MadeAt = run.MadeAt + 1 }, default));
        Assert.False(ours.HasExited);
        Assert.Equal(new ToolClosed(CloseResult.Closed), await closer.CloseAsync(run, default));
        Assert.True(ours.HasExited);
        Assert.False(theirs.HasExited);
        Assert.False(watch.Alive(run));
    }

    [Fact]
    public async Task A_window_of_another_program_is_not_listed()
    {
        // A thread id of the tool can pass to another program, and its window is then listed with the tool's.
        var process = await Start("normal");
        var posts = 0;
        var closer = Closer(calls: Counting(() => posts++) with { ProcessOf = _ => process.Id + 1 });
        Assert.Equal(new ToolClosed(CloseResult.LeftOpen, LeftOpen.NoWindow), await Ask(closer));
        Assert.Equal((0, false), (posts, process.HasExited));
    }

    [Fact]
    public async Task A_window_that_is_another_programs_by_the_time_of_the_post_gets_nothing()
    {
        var process = await Start("normal");
        var posts = 0;
        HashSet<nint> listed = [];
        var real = WindowsToolCloser.RealCalls;
        var closer = Closer(calls: Counting(() => posts++) with { ProcessOf = w => listed.Add(w) ? real.ProcessOf(w) : 0 });
        Assert.Equal(new ToolClosed(CloseResult.LeftOpen, LeftOpen.StillOpen), await Ask(closer));
        Assert.Equal((0, false), (posts, process.HasExited));
    }

    [Fact]
    public async Task Stopping_ends_the_wait()
    {
        await Start("refuse");
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Closer(TimeSpan.FromMinutes(1)).CloseAsync(ToolId.VPilot, Exe, stop.Token).WaitAsync(TimeSpan.FromSeconds(20)));
    }

    [Fact]
    public async Task Not_running() => Assert.Equal(new ToolClosed(CloseResult.NotRunning), await Ask(Closer()));

    [Fact]
    public void The_real_closer_cannot_be_built_for_the_fake_source() => Assert.Throws<InvalidOperationException>(
        () => new WindowsToolCloser(SimSourceKind.Replay, _ => Name, TimeSpan.Zero, TimeProvider.System));

    [Fact]
    public void No_other_test_builds_the_real_closer_and_none_here_names_a_real_tool()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        var here = "WindowsToolCloserTests.cs";
        // Split so that this line is not what it looks for.
        var builds = "new Windows" + "ToolCloser";
        var real = "Tools.Process" + "Name";
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root!.FullName, "tests", "WayPoint.Tests"), "*.cs"))
        {
            var text = File.ReadAllText(file);
            if (Path.GetFileName(file) == here) Assert.DoesNotContain(real, text);
            else Assert.DoesNotMatch(builds + @"\b|WindowsToolCloser\(", text);
        }
        // Services builds it, for a real run only.
        Assert.Single(Directory.EnumerateFiles(Path.Combine(root.FullName, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(f => Regex.IsMatch(File.ReadAllText(f), builds + @"\(")).Select(Path.GetFileName), "Services.cs");
    }

    private static WindowCalls Counting(Action posted)
    {
        // The real calls, counted.
        var real = WindowsToolCloser.RealCalls;
        return real with { Post = window => { posted(); return real.Post(window); } };
    }
}
