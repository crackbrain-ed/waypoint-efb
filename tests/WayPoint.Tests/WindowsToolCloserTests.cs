using System.Diagnostics;
using System.Text.RegularExpressions;
using WayPoint.App;
using WayPoint.Core.Closing;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;

namespace WayPoint.Tests;

/// <summary>
/// The real closer against a small program of our own, and nothing else. It acts on every process of that name and
/// path: the name is this run's own, these run one at a time, and none starts while such a process exists.
/// </summary>
[Collection(WindowsProgramTests.Name)]
public sealed class WindowsToolCloserTests : IDisposable
{
    private static readonly string Name = OwnTestWindow.Name;
    private static readonly string Exe = OwnTestWindow.Exe;
    private readonly List<Process> _started = [];

    public WindowsToolCloserTests() => OwnTestWindow.NoneOpen();

    public void Dispose()
    {
        foreach (var process in _started)
        {
            // Only what this test started.
            OwnTestWindow.End(process);
        }
    }

    private async Task<Process> Start(string mode, string? exe = null)
    {
        var process = Process.Start(new ProcessStartInfo(exe ?? Exe, mode) { RedirectStandardOutput = true, UseShellExecute = false })!;
        _started.Add(process);
        Assert.Equal("ready", await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)));
        return process;
    }

    private static WindowsToolCloser Closer(TimeSpan? wait = null, WindowCalls? calls = null, WindowsElevatedClose? elevated = null) =>
        new(SimSourceKind.Real, Support.ProgramsRunningAs(Name), wait ?? TimeSpan.FromSeconds(2), TimeProvider.System, calls, elevated);

    /// <summary>Windows' own close with a launcher of ours: it notes the ids and answers, and never runs anything.</summary>
    private sealed class Launcher(ElevatedAnswer answer = ElevatedAnswer.Asked, TimeSpan? reading = null)
    {
        public List<int> Ids { get; } = [];
        public int Launches;
        public WindowsElevatedClose Close() => new(ids =>
        {
            lock (Ids) { Ids.AddRange(ids); Launches++; }
            if (reading is { } r) Thread.Sleep(r);
            return answer;
        }, TimeSpan.FromMilliseconds(300), ToolProcess.Ended, null);
    }

    /// <summary>The real window calls, with wayPoint's post refused and the tool above wayPoint's level.</summary>
    private static WindowCalls Elevated(bool? higher = true, Func<nint, bool>? refused = null)
    {
        var real = WindowsToolCloser.RealCalls;
        return real with { Post = w => refused is null || refused(w) ? PostOutcome.Refused : real.Post(w), Higher = _ => higher };
    }

    private static Task<ToolClosed> Ask(WindowsToolCloser closer, string? executable = null, bool noPath = false) =>
        closer.CloseAsync(ProgramId.VPilot, noPath ? null : executable ?? Exe, default);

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
    [InlineData("planted hidden empty", LeftOpen.NoWindow)]
    public async Task What_hides_or_has_no_window_is_left_open(string mode, LeftOpen why)
    {
        var process = await Start(mode);
        Assert.Equal(new ToolClosed(CloseResult.LeftOpen, why), await Ask(Closer()));
        Assert.False(process.HasExited);
    }

    [Theory]
    [InlineData("tray")]
    [InlineData("asking")]
    [InlineData("planted hidden empty")]
    public async Task What_cannot_be_asked_to_close_is_not_named_for_Windows_question(string mode)
    {
        await Start(mode);
        Assert.False(Closer(calls: Elevated() with { NeedsRights = _ => true }).NeedsRights(ProgramId.VPilot, Exe));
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
    public async Task A_program_with_only_an_empty_window_is_not_brought_forward_and_not_started_again()
    {
        await Start("planted hidden empty");
        var starter = new NotingStarter();
        Assert.Equal(WayPoint.Core.Starting.FrontResult.Hidden, await new WindowsAppFront(_ => Name, starter).BringAsync(ProgramId.VPilot, default));
        Assert.Empty(starter.Asked);
    }

    [Theory]
    [InlineData("asking")]
    [InlineData("planted titled question")]
    public async Task A_question_already_open_gets_nothing(string mode)
    {
        var process = await Start(mode);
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

    [Theory]
    [InlineData(ProgramList.Sim)]
    [InlineData("notClosed")]
    [InlineData("unknown")]
    public async Task What_is_not_declared_as_closable_is_not_asked(string id)
    {
        var process = await Start("normal");
        var posts = 0;
        var closer = new WindowsToolCloser(SimSourceKind.Real, new ProgramList([new("notClosed", "Example", Name) { Start = new(true, 1) }]),
            TimeSpan.FromSeconds(2), TimeProvider.System, WindowsToolCloser.RealCalls with { Post = _ => { posts++; return PostOutcome.Refused; } });
        Assert.Equal(new ToolClosed(CloseResult.NotRunning), await closer.CloseAsync(id, Exe, default));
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
        var named = new ProcessWatch(_ => Path.GetFileNameWithoutExtension(Exe));
        Assert.Equal(ours.StartTime.ToUniversalTime(), named.StartedAt("example")!.Value.UtcDateTime);
        var theirs = await Start("normal");
        // Of two nobody can tell which one is meant.
        Assert.Null(named.StartedAt("example"));
        var watch = new ProcessWatch(Support.Programs.ProcessName);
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
    public async Task The_window_of_another_run_is_not_seen_and_stays_open()
    {
        // The same program under another run's name, in the same folder.
        var exe = Path.Combine(AppContext.BaseDirectory, OwnTestWindow.NewName() + ".exe");
        using var held = OwnTestWindow.Copy(exe);
        try
        {
            var theirs = await Start("normal", exe);
            var posts = 0;
            var closer = Closer(TimeSpan.FromSeconds(10), Counting(() => posts++));
            Assert.Equal(new ToolClosed(CloseResult.NotRunning), await Ask(closer));
            Assert.Equal(0, posts);
            var ours = await Start("normal");
            Assert.Equal(new ToolClosed(CloseResult.Closed), await Ask(closer));
            Assert.Equal((1, true, false), (posts, ours.HasExited, theirs.HasExited));
        }
        finally
        {
            // Ended here, not only in Dispose, so that the copy can go.
            foreach (var process in _started.Where(p => !p.HasExited)) { process.Kill(); Assert.True(process.WaitForExit(90_000)); }
            OwnTestWindow.Remove(exe, held);
        }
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
            Closer(TimeSpan.FromMinutes(1)).CloseAsync(ProgramId.VPilot, Exe, stop.Token).WaitAsync(TimeSpan.FromSeconds(20)));
    }

    [Fact]
    public async Task Not_running() => Assert.Equal(new ToolClosed(CloseResult.NotRunning), await Ask(Closer()));

    [Fact]
    public void The_real_closer_cannot_be_built_for_the_fake_source() => Assert.Throws<InvalidOperationException>(
        () => new WindowsToolCloser(SimSourceKind.Replay, Support.ProgramsRunningAs(Name), TimeSpan.Zero, TimeProvider.System, calls: null));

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

    [Fact]
    public async Task Only_the_refused_elevated_process_is_handed_over()
    {
        var elevated = await Start("normal");
        var plain = await Start("normal");
        var launcher = new Launcher();
        var calls = Elevated(refused: w => WindowsToolCloser.RealCalls.ProcessOf(w) == elevated.Id);
        Assert.Equal(new ToolClosed(CloseResult.LeftOpen, LeftOpen.StillOpen), await Ask(Closer(calls: calls, elevated: launcher.Close())));
        Assert.Equal([elevated.Id], launcher.Ids);
        Assert.True(plain.HasExited);
        Assert.False(elevated.HasExited);
    }

    [Fact]
    public async Task A_normal_window_never_reaches_the_launcher()
    {
        var process = await Start("normal");
        var launcher = new Launcher();
        var calls = WindowsToolCloser.RealCalls with { Higher = _ => true };
        Assert.Equal(new ToolClosed(CloseResult.Closed), await Ask(Closer(TimeSpan.FromSeconds(10), calls, launcher.Close())));
        Assert.Equal(0, launcher.Launches);
        Assert.True(process.HasExited);
    }

    [Fact]
    public async Task A_refused_post_at_wayPoints_own_level_stays_refused_without_a_prompt()
    {
        await Start("normal");
        var launcher = new Launcher();
        Assert.Equal(new ToolClosed(CloseResult.LeftOpen, LeftOpen.Refused),
            await Ask(Closer(calls: Elevated(higher: false), elevated: launcher.Close())));
        Assert.Equal(0, launcher.Launches);
    }

    [Fact]
    public async Task A_refused_post_whose_level_cant_be_read_is_handed_over()
    {
        // Refused means Windows put it above wayPoint; only a level read as wayPoint's own says otherwise.
        var process = await Start("normal");
        var launcher = new Launcher();
        Assert.Equal(LeftOpen.StillOpen, (await Ask(Closer(calls: Elevated(higher: null), elevated: launcher.Close()))).Why);
        Assert.Equal([process.Id], launcher.Ids);
    }

    [Theory]
    [InlineData("asking", LeftOpen.Asking)]
    [InlineData("tray", LeftOpen.NoWindow)]
    [InlineData("planted hidden empty", LeftOpen.NoWindow)]
    public async Task An_asking_or_windowless_elevated_app_gets_no_prompt(string mode, LeftOpen why)
    {
        var process = await Start(mode);
        var launcher = new Launcher();
        Assert.Equal(new ToolClosed(CloseResult.LeftOpen, why), await Ask(Closer(calls: Elevated(), elevated: launcher.Close())));
        Assert.Equal(0, launcher.Launches);
        Assert.False(process.HasExited);
    }

    [Fact]
    public async Task An_elevated_app_from_another_folder_or_unreadable_gets_no_prompt()
    {
        await Start("normal");
        var launcher = new Launcher();
        var closer = Closer(calls: Elevated(), elevated: launcher.Close());
        Assert.Equal(LeftOpen.OtherPlace, (await Ask(closer, Path.Combine(AppContext.BaseDirectory, "elsewhere", Name + ".exe"))).Why);
        Assert.Equal(LeftOpen.NoPath, (await Ask(closer, noPath: true)).Why);
        Assert.Equal(LeftOpen.CantRead, (await Ask(Closer(calls: Elevated() with { PathOf = _ => null }, elevated: launcher.Close()))).Why);
        Assert.Equal(0, launcher.Launches);
    }

    [Fact]
    public async Task The_run_wayPoint_did_not_start_is_never_handed_over()
    {
        var ours = await Start("normal");
        WayPoint.Core.Apps.AppRun run;
        using (var handle = ToolProcess.Open(ours.Id, out _)) run = new(ours.Id, ToolProcess.MadeAt(handle)!.Value, Exe);
        var launcher = new Launcher();
        WayPoint.Core.Apps.IAppCloser closer = Closer(calls: Elevated(), elevated: launcher.Close());
        Assert.Equal(new ToolClosed(CloseResult.NotRunning), await closer.CloseAsync(run with { MadeAt = run.MadeAt + 1 }, default));
        Assert.Equal(new ToolClosed(CloseResult.LeftOpen, LeftOpen.OtherPlace), await closer.CloseAsync(run with { Path = Exe + ".other.exe" }, default));
        Assert.Equal(0, launcher.Launches);
        // The run it did start is.
        Assert.Equal(LeftOpen.StillOpen, (await closer.CloseAsync(run, default)).Why);
        Assert.Equal([ours.Id], launcher.Ids);
    }

    [Fact]
    public async Task A_declined_prompt_leaves_each_app_open_as_declined()
    {
        var one = await Start("normal");
        var two = await Start("normal");
        var launcher = new Launcher(ElevatedAnswer.Declined);
        Assert.Equal(new ToolClosed(CloseResult.LeftOpen, LeftOpen.Declined), await Ask(Closer(calls: Elevated(), elevated: launcher.Close())));
        Assert.Equal(1, launcher.Launches);
        Assert.Equal(new[] { one.Id, two.Id }.Order(), launcher.Ids.Order());
        Assert.False(one.HasExited || two.HasExited);
    }

    [Theory]
    [InlineData(ElevatedAnswer.Failed, LeftOpen.Refused)]
    [InlineData(ElevatedAnswer.NoHelper, LeftOpen.NoHelper)]
    public async Task A_failed_launch_stays_refused_and_one_without_its_helper_says_so(ElevatedAnswer answer, LeftOpen why)
    {
        await Start("normal");
        var launcher = new Launcher(answer);
        Assert.Equal(new ToolClosed(CloseResult.LeftOpen, why), await Ask(Closer(calls: Elevated(), elevated: launcher.Close())));
        Assert.Equal(1, launcher.Launches);
    }

    [Fact]
    public async Task The_wait_starts_after_the_prompt_is_answered()
    {
        // The pilot reads Windows' question for longer than the whole wait; the app closes soon after the yes.
        var process = await Start("normal");
        var launcher = new Launcher(reading: TimeSpan.FromSeconds(3));
        var asked = Ask(Closer(TimeSpan.FromSeconds(2), Elevated(), launcher.Close()));
        while (launcher.Launches == 0) await Task.Delay(50);
        await Task.Delay(TimeSpan.FromSeconds(3.5));
        process.CloseMainWindow();
        Assert.Equal(new ToolClosed(CloseResult.Closed), await asked);
    }

    [Fact]
    public async Task One_closer_asks_once_per_round_for_tools_and_apps()
    {
        var first = await Start("normal");
        var launcher = new Launcher();
        var elevated = launcher.Close();
        var closer = Closer(calls: Elevated(), elevated: elevated);
        elevated.NewRound(1);
        Assert.Equal(LeftOpen.StillOpen, (await Ask(closer)).Why);
        // A later ask in the same round: left open as refused, no second question.
        Assert.Equal(LeftOpen.Refused, (await Ask(closer)).Why);
        elevated.NewRound(2);
        Assert.Equal(LeftOpen.StillOpen, (await Ask(closer)).Why);
        Assert.Equal(2, launcher.Launches);
        Assert.Equal([first.Id, first.Id], launcher.Ids);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData(null)]
    public async Task The_look_before_the_close_counts_not_the_one_at_the_countdown(bool? then)
    {
        var process = await Start("normal");
        bool? now = then == true ? false : true;
        var looks = 0;
        var closer = Closer(TimeSpan.Zero, Elevated() with { NeedsRights = _ => { looks++; return now; } }, new Launcher(ElevatedAnswer.Declined).Close());
        WayPoint.Core.Apps.AppRun run;
        using (var handle = ToolProcess.Open(process.Id, out _)) run = new(process.Id, ToolProcess.MadeAt(handle)!.Value, Exe);
        Assert.Equal((now, now), (closer.NeedsRights(ProgramId.VPilot, Exe), closer.NeedsRights(run)));
        // Another path or another run of that id is not the pilot's app: nothing is looked at.
        Assert.Null(closer.NeedsRights(ProgramId.VPilot, Exe + ".other.exe"));
        Assert.Null(closer.NeedsRights(run with { MadeAt = run.MadeAt + 1 }));
        Assert.Equal(2, looks);
        now = then;
        Assert.Equal(new ToolClosed(CloseResult.LeftOpen, LeftOpen.Declined) { Administrator = then == true }, await Ask(closer));
    }

    /// <summary>
    /// The run the real starter records for a pilot's app that needs administrator rights: its plain start meets error
    /// 740 and Windows hands back the given test window, which stands in for the one the pilot said yes to.
    /// </summary>
    private static async Task<WayPoint.Core.Apps.AppRun> StartedThroughWindows(Process window)
    {
        WayPoint.Core.Apps.IAppStarter starter = new WindowsToolStarter(SimSourceKind.Real, Support.Programs, _ => null, new NoSim(), info =>
        {
            if (!info.UseShellExecute) throw new System.ComponentModel.Win32Exception(740);
            return Process.GetProcessById(window.Id);
        }, _ => DriveType.Fixed);
        var started = await starter.StartAsync(Exe, "", default);
        Assert.Equal(WayPoint.Core.Apps.AppStartResult.Started, started.Result);
        return Assert.IsType<WayPoint.Core.Apps.AppRun>(started.Run);
    }

    private sealed class NoSim : ISimStart
    {
        public WayPoint.Core.Starting.StartResult Start() => throw new InvalidOperationException("The sim is never started here.");
    }

    [Fact]
    public async Task An_admin_app_started_through_Windows_joins_the_one_question()
    {
        var ours = await Start("normal");
        var theirs = await Start("normal");
        var run = await StartedThroughWindows(ours);
        Assert.Equal(ours.Id, run.ProcessId);
        var launcher = new Launcher();
        var elevated = launcher.Close();
        var closer = Closer(calls: Elevated(), elevated: elevated);
        elevated.NewRound(1);
        Assert.Equal(new ToolClosed(CloseResult.LeftOpen, LeftOpen.StillOpen), await ((WayPoint.Core.Apps.IAppCloser)closer).CloseAsync(run, default));
        // A tool's close later in the same round gets no second question.
        Assert.Equal(LeftOpen.Refused, (await Ask(closer)).Why);
        Assert.Equal(1, launcher.Launches);
        Assert.Equal([ours.Id], launcher.Ids);
        Assert.False(theirs.HasExited);
    }

    [Fact]
    public async Task A_run_started_through_Windows_whose_id_passed_on_is_not_asked()
    {
        var ours = await Start("normal");
        var other = await Start("normal");
        var run = await StartedThroughWindows(ours);
        var launcher = new Launcher();
        WayPoint.Core.Apps.IAppCloser closer = Closer(calls: Elevated(), elevated: launcher.Close());
        // The recorded id now names another process: its start time is not the run's.
        Assert.Equal(new ToolClosed(CloseResult.NotRunning), await closer.CloseAsync(run with { ProcessId = other.Id }, default));
        Assert.Equal(0, launcher.Launches);
        Assert.False(ours.HasExited || other.HasExited);
    }

    [Fact]
    public async Task A_run_that_restarted_itself_under_another_id_is_not_followed()
    {
        var first = await Start("normal");
        var run = await StartedThroughWindows(first);
        var again = await Start("normal");
        first.Kill();
        Assert.True(first.WaitForExit(90_000));
        var launcher = new Launcher();
        WayPoint.Core.Apps.IAppCloser closer = Closer(calls: Elevated(), elevated: launcher.Close());
        Assert.Equal(new ToolClosed(CloseResult.NotRunning), await closer.CloseAsync(run, default));
        Assert.Equal(0, launcher.Launches);
        Assert.False(again.HasExited);
    }

    private static WindowCalls Counting(Action posted)
    {
        // The real calls, counted.
        var real = WindowsToolCloser.RealCalls;
        return real with { Post = window => { posted(); return real.Post(window); } };
    }
}
