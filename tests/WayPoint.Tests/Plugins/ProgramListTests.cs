using WayPoint.App;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Starting;
using static WayPoint.Tests.Plugins.TestPlugin;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests.Plugins;

/// <summary>The programs by their plugins' ids: what the plugins declare gives the lists wayPoint had of its own, and no more.</summary>
public sealed class ProgramListTests
{
    private const string NotValid = "it declares a program that is not valid", IdNotValid = "its id is not valid";

    private static PluginManifest With(ProgramAccess program, string id = "example") =>
        Manifested(id, PluginKind.App, Capability.InstallRead, Capability.ProgramStart, Capability.ProgramClose) with { Program = program with { Record = new(RecordBy.UserKey, "Example") } };

    [Fact]
    public void The_declared_programs_are_those_of_before_in_the_same_order()
    {
        Assert.Equal(["msfs2024", "gsx", "any2gsx", "activeSky", "vpilot", "pegasus"], Programs.All);
        Assert.Equal(["any2gsx", "gsx", "activeSky", "vpilot", "pegasus"], Programs.Closable);
        Assert.Equal(["activeSky", "msfs2024", "vpilot", "pegasus"], Programs.Startable);
        Assert.Equal(["FlightSimulator2024", "couatl64_MSFS2024", "Any2GSX", "AS_FS", "vPilot", "Pegasus"], Programs.All.Select(Programs.ProcessName));
        Assert.Equal(["MSFS 2024", "Active Sky", "vPilot", "Pegasus"], new[] { "msfs2024", "activeSky", "vpilot", "pegasus" }.Select(Programs.Name));
        Assert.Null(Programs.ProcessName("simbrief"));
        Assert.False(Programs.Has("simbrief"));
    }

    [Fact]
    public void The_rank_and_the_side_order_the_programs_and_not_the_place_in_the_list()
    {
        KnownProgram Of(string id, StartPlace? start, int? close) => new(id, id, id) { Start = start, Close = close };
        var list = new ProgramList([Of("late", new(true, 2), 3), Of("never", null, null), Of("early", new(false, 9), 1), Of("next", new(true, 1), 2)]);
        Assert.Equal(["early", "msfs2024", "next", "late"], list.Startable);
        Assert.Equal(["early", "next", "late"], list.Closable);
        Assert.Equal(["early", "msfs2024", "next", "late"], list.Order.Of(SetupSettings.Empty));
    }

    [Fact]
    public void Without_plugins_there_is_the_sim_and_nothing_to_close()
    {
        Assert.Equal(["msfs2024"], ProgramList.SimOnly.All);
        Assert.Equal(["msfs2024"], ProgramList.SimOnly.Startable);
        Assert.Empty(ProgramList.SimOnly.Closable);
    }

    [Theory]
    [InlineData("msfs2024")]
    [InlineData("mSFS2024")]
    public void The_sim_s_id_is_refused_in_a_manifest_and_never_reaches_the_list(string id)
    {
        Assert.Equal(IdNotValid, ManifestCheck.Refuse(With(new("Example") { Close = 1 }, id)));
        var (registry, _) = Started([new TestPlugin(With(new("Example") { Close = 1 }, id))]);
        Assert.Equal("refused.1", Assert.Single(registry.All).Id);
        Assert.Equal(["msfs2024"], registry.Programs.All);
        Assert.Empty(registry.Programs.Closable);
    }

    [Theory]
    [InlineData("FlightSimulator2024")]
    [InlineData("flightsimulator2024")]
    [InlineData("WayPoint.App")]
    [InlineData("waypoint.app")]
    [InlineData("WayPoint.App.exe")]
    public void The_sim_s_process_and_wayPoint_s_own_are_no_plugin_s_program(string process)
    {
        Assert.Equal(NotValid, ManifestCheck.Refuse(With(new(process) { Close = 1 })));
        Assert.NotNull(ManifestCheck.Refuse(Manifested("example") with { Claims = [new(ClaimKind.Process, process)] }));
    }

    [Fact]
    public void WayPoint_s_own_process_is_the_reserved_one() =>
        Assert.Contains(typeof(Services).Assembly.GetName().Name!, ProgramList.Reserved);

    [Fact]
    public void Another_plugin_s_program_can_t_be_declared_a_second_time()
    {
        var (registry, _) = Started([new TestPlugin(With(new("Example") { Close = 1 }, "first")), new TestPlugin(With(new("EXAMPLE") { Close = 1 }, "second"))]);
        Assert.Equal(["first"], registry.Programs.Closable);
    }

    [Theory]
    [InlineData(-1, 1, "Example")]
    [InlineData(1001, 1, "Example")]
    [InlineData(1, -1, "Example")]
    [InlineData(1, 1001, "Example")]
    [InlineData(1, 1, "")]
    [InlineData(1, 1, "two\nlines")]
    public void A_rank_out_of_bounds_or_a_name_that_is_none_is_refused(int start, int close, string called) =>
        Assert.Equal(NotValid, ManifestCheck.Refuse(With(new("Example") { Start = new(true, start), Close = close, Called = called })));

    [Fact]
    public void A_place_and_a_name_in_order_pass() =>
        Assert.Null(ManifestCheck.Refuse(With(new("Example") { Start = new(true, 0), Close = 1000, Called = "The example" })));

    /// <summary>What decides on starting is a place in an order: a manifest has no field for options or a file of its own choice.</summary>
    [Fact]
    public void A_start_is_declared_without_any_words_to_start_with() =>
        Assert.Equal(["AfterSim", "Rank"], typeof(StartPlace).GetProperties().Select(p => p.Name).Order());

    private sealed class NoSim : ISimStart
    {
        public int Calls;
        public StartResult Start() { Calls++; return StartResult.Started; }
    }

    /// <summary>The starter looks at the file's name itself, whatever the finder gave. Nothing is started here: the start is a stand-in.</summary>
    [Theory]
    [InlineData("example", "Example.exe", 1)]
    [InlineData("example", "Other.exe", 0)]
    [InlineData("example", "FlightSimulator2024.exe", 0)]
    [InlineData("notStarted", "Example.exe", 0)]
    [InlineData("unknown", "Example.exe", 0)]
    public async Task Only_the_file_of_a_declared_program_that_may_start_is_started_and_with_nothing_added(string id, string file, int starts)
    {
        using var folder = new TempFolder();
        var path = Path.Combine(folder.Path, file);
        File.WriteAllText(path, "");
        var programs = new ProgramList([new("example", "Example", "Example") { Start = new(true, 1) }, new("notStarted", "Example", "Example") { Close = 1 }]);
        List<System.Diagnostics.ProcessStartInfo> created = [];
        var sim = new NoSim();
        var starter = new WindowsToolStarter(SimSourceKind.Real, programs, _ => path, sim, info => { created.Add(info); return null; }, _ => DriveType.Fixed);
        Assert.Equal(starts == 1 ? StartResult.Started : StartResult.NoFile, await starter.StartAsync(id, default));
        Assert.Equal((starts, 0), (created.Count, sim.Calls));
        Assert.All(created, i => Assert.Equal((path, "", 0), (i.FileName, i.Arguments, i.ArgumentList.Count)));
    }

    /// <summary>Settings files as 1.0.12 wrote them: the suggested order, the pilot's own, and one that names an app and leaves a program out.</summary>
    [Theory]
    [InlineData("null", "activeSky example-app msfs2024 vpilot pegasus")]
    [InlineData("""["vpilot","activeSky","msfs2024","pegasus","example-app"]""", "vpilot activeSky msfs2024 pegasus example-app")]
    [InlineData("""["example-app","msfs2024","pegasus","activeSky"]""", "example-app msfs2024 pegasus activeSky vpilot")]
    public void A_start_order_and_the_switches_saved_by_1_0_12_read_the_same(string order, string expected)
    {
        using var folder = new TempFolder();
        File.WriteAllText(Path.Combine(folder.Path, "settings.json"), $$"""
            {"stored":true,"scenarios":["justFly"],"tools":{"gsx":true,"any2gsx":true,"activeSky":true,"vpilot":true,"pegasus":false},
             "startTools":true,"closeTools":true,"defaults":2,"dontStart":["vpilot"],"keepOpen":["gsx"],"startOrder":{{order}},
             "apps":[{"id":"example-app","name":"Example app","path":"C:\\ExampleApps\\example.exe","sha256":"hash","on":true,"moment":"onStart","close":false}]}
            """);
        var setup = new SetupService(new JsonSettingsStore(folder.Path, _ => { }), new PlanReader(null!), new FixedProgramDetector(Programs));
        Assert.Equal(expected, string.Join(" ", Programs.Order.Of(setup.Settings)));
        Assert.Equal(["activeSky"], setup.ToStart);
        Assert.Equal(["any2gsx", "activeSky", "vpilot"], setup.ToClose);
    }

    /// <summary>The program's own plugins, with vPilot's as <paramref name="instead"/> makes it.</summary>
    private static PluginRegistry WithVPilotAs(Func<PluginManifest, IPlugin> instead) => PluginRegistry.Start(
        WayPoint.Plugins.BuiltIn.All.Select(make => (Func<IPlugin>)(() => make() is { Manifest.Id: ProgramId.VPilot } own ? instead(own.Manifest) : make())), _ => { });

    [Fact]
    public async Task A_plugin_that_failed_at_the_start_leaves_its_program_known_as_before()
    {
        var registry = WithVPilotAs(m => new TestPlugin(m, start: _ => throw new InvalidOperationException("broken")));
        Assert.NotNull(registry.Find(ProgramId.VPilot)!.Failed);
        Assert.Equal(Programs.All, registry.Programs.All);
        Assert.Equal(Programs.Startable, registry.Programs.Startable);
        Assert.Equal(Programs.Closable, registry.Programs.Closable);
        using var folder = new TempFolder();
        var path = Path.Combine(folder.Path, "vPilot.exe");
        File.WriteAllText(path, "");
        var created = 0;
        var starter = new WindowsToolStarter(SimSourceKind.Real, registry.Programs, _ => path, new NoSim(), _ => { created++; return null; }, _ => DriveType.Fixed);
        Assert.Equal(StartResult.Started, await starter.StartAsync(ProgramId.VPilot, default));
        Assert.Equal(1, created);
    }

    /// <summary>The settings still tick it, and the flight's scenario has it in its flow.</summary>
    [Fact]
    public async Task The_program_of_a_refused_plugin_is_neither_started_nor_closed_and_nothing_breaks()
    {
        var registry = WithVPilotAs(m => new TestPlugin(m with { Program = m.Program! with { Process = "FlightSimulator2024" } }));
        Assert.Equal(["msfs2024", "gsx", "any2gsx", "activeSky", "pegasus"], registry.Programs.All);

        using var folder = new TempFolder();
        var saved = SetupSettings.Empty with
        {
            Stored = true, StartTools = true, CloseTools = true, SimBrief = new(SimBriefIdKind.Username, "example"), Vatsim = MemberId.Parse("9000001"),
            Tools = Programs.All.ToDictionary(t => t, _ => true), StartOrder = ["vpilot", "activeSky", "msfs2024", "pegasus"],
        };
        Assert.True(new JsonSettingsStore(folder.Path, _ => { }).Save(saved));
        var setup = new SetupService(new JsonSettingsStore(folder.Path, _ => { }), new PlanReader(null!), new FixedProgramDetector(registry.Programs));
        Assert.Equal(["activeSky", "msfs2024", "pegasus"], setup.ToStart);
        Assert.Equal(["any2gsx", "gsx", "activeSky", "pegasus"], setup.ToClose);
        Assert.NotNull(setup.View());

        using var store = FlightStore.Open(folder.Db);
        var session = new FlightSession(new FlightRecorder(store), new WayPoint.Core.Stages.StageRules(), new SessionRules(), setup: () => setup.Settings, plugins: registry);
        session.ToolsFound(setup.Found);
        Assert.Equal(CommandResult.Ok, session.Start(Plans.Start(Tools.SimBriefVatsim, "XMP123"), At(1)));
        session.BeginStarts(At(1), TimeSpan.FromSeconds(1));
        List<string> started = [];
        for (var t = 2; t < 60; t++)
        {
            var look = session.StartLook(TimeSpan.FromSeconds(t));
            Assert.DoesNotContain(ProgramId.VPilot, look);
            if (session.StartStep(look.ToDictionary(x => x, x => (bool?)started.Contains(x)), new HashSet<string>(), TimeSpan.FromSeconds(t), TimeSpan.FromSeconds(t), At(t)) is not var (id, entry)) continue;
            started.Add(entry.Id);
            session.StartAnswered(id, entry.Id, StartResult.Started, TimeSpan.FromSeconds(t), At(t));
        }
        Assert.Equal(["activeSky", "msfs2024"], started);
        Assert.DoesNotContain(session.Snapshot(At(60)).Flight!.Starting!.Tools, t => t.Id == ProgramId.VPilot);

        var created = 0;
        var starter = new WindowsToolStarter(SimSourceKind.Real, registry.Programs, _ => @"C:\Example\vPilot.exe", new NoSim(), _ => { created++; return null; }, _ => DriveType.Fixed);
        Assert.Equal(StartResult.NoFile, await starter.StartAsync(ProgramId.VPilot, default));
        Assert.Equal(0, created);
        var closer = new WindowsToolCloser(SimSourceKind.Real, registry.Programs, TimeSpan.Zero, TimeProvider.System, calls: null);
        Assert.Equal(new WayPoint.Core.Closing.ToolClosed(WayPoint.Core.Closing.CloseResult.NotRunning), await closer.CloseAsync(ProgramId.VPilot, null, default));
    }

    private sealed class Guarding(Func<bool, Task<Answer<ClosingWait>>> says) : IPlugin, IClosingGuard
    {
        public PluginManifest Manifest { get; } = With(new("Example") { Close = 1 });
        public void Start(IPluginHost host) { }
        public Task<Answer<ClosingWait>> WaitAsync(bool reportProven, CancellationToken ct) => says(reportProven);
    }

    private static async Task<Answer<ClosingWait>> Asked(Func<bool, Task<Answer<ClosingWait>>> says, bool proven = false)
    {
        var (registry, _) = Started([new Guarding(says)]);
        return await Assert.Single(registry.Filling<IClosingGuard>()).AskAsync((g, ct) => g.WaitAsync(proven, ct), default);
    }

    [Fact]
    public async Task A_closing_guard_says_wait_with_the_reason_or_may_close()
    {
        Task<Answer<ClosingWait>> Says(bool proven) => Task.FromResult(Answer.Of(new ClosingWait(proven ? null : "notReported")));
        Assert.True((await Asked(Says)).Is(out var waits));
        Assert.Equal("notReported", waits.Because);
        Assert.True((await Asked(Says, proven: true)).Is(out var free));
        Assert.Null(free.Because);
    }

    [Fact]
    public async Task A_closing_guard_that_fails_gives_no_leave_to_close()
    {
        Assert.False((await Asked(_ => Task.FromResult(Answer.CantTell<ClosingWait>("No file.")))).Known);
        Assert.False((await Asked(_ => throw new InvalidOperationException("broken"))).Known);
    }
}
