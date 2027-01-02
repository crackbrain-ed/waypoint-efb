using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using WayPoint.App;
using WayPoint.Core.Notifications;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Updates;

namespace WayPoint.Tests;

/// <summary>Updates through fakes: nothing reaches GitHub, nothing is installed.</summary>
public sealed class UpdaterTests
{
    internal sealed class FakeSource : IUpdateSource
    {
        public bool Installed { get; init; } = true;
        public string? Newer = "1.0.7";
        public bool FailFind;
        public TaskCompletionSource? Held;
        public int Finds, Downloads, Applied;
        public Task<string?> FindAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref Finds);
            return FailFind ? Task.FromException<string?>(new HttpRequestException("offline")) : Task.FromResult(Newer);
        }
        public Action<bool>? Moved;
        public Task DownloadAsync(Action<bool> moved, CancellationToken ct) { Moved = moved; Downloads++; return Held?.Task.WaitAsync(ct) ?? Task.CompletedTask; }
        public void Apply() => Applied++;
    }

    private sealed class FakeLatest : ILatestSource
    {
        public ProgramBuild? Published;
        public int Reads;
        public Task<ProgramBuild?> ReadAsync(CancellationToken ct) { Interlocked.Increment(ref Reads); return Task.FromResult(Published); }
    }

    private static readonly ProgramBuild Own = Build("1.0.6", 2);
    private static ProgramBuild Build(string version, int build) => new(Version.Parse(version), build);

    /// <summary>An updater on its own clock, which is two minutes later at each look.</summary>
    private sealed class Rig : IAsyncDisposable
    {
        public readonly ManualClock Clock = new();
        public readonly FakeSource Source;
        public readonly FakeLatest Latest = new();
        public readonly List<string> Log = [];
        public readonly Updater Updater;
        public bool Flight;
        public int Exits;

        public Rig(bool installed = true, ProgramBuild? own = null)
        {
            Source = new() { Installed = installed };
            Updater = new(Source, Latest, own ?? Own, () => Flight, Clock, Log.Add);
        }

        public async Task<UpdateView> Look(ProgramBuild? published, bool asked = false)
        {
            Clock.Advance(TimeSpan.FromMinutes(2));
            Latest.Published = published;
            await Updater.LookAsync(asked, CancellationToken.None);
            return Updater.View;
        }

        public Updater.Result Install() => Updater.Install(() => Interlocked.Increment(ref Exits));
        public ValueTask DisposeAsync() => Updater.DisposeAsync();
    }

    [Fact]
    public async Task A_newer_version_is_prompted_and_nothing_is_fetched_before_the_press()
    {
        await using var rig = new Rig();
        UpdateView? told = null;
        rig.Updater.Changed += v => told = v;
        var view = await rig.Look(Build("1.0.7", 1));
        Assert.Equal(new UpdateView(UpdateState.Newer, "1.0.7", 1, InApp: true, Prompt: true, CheckedAt: rig.Clock.GetUtcNow()), view);
        Assert.Equal(view, told);
        Assert.Equal((0, 0, 0), (rig.Source.Finds, rig.Source.Downloads, rig.Source.Applied));

        Assert.Equal(Updater.Result.Started, rig.Install());
        await Until(() => rig.Exits == 1);
        Assert.Equal((1, 1, 1), (rig.Source.Finds, rig.Source.Downloads, rig.Source.Applied));
        Assert.Equal(UpdateState.Installing, rig.Updater.View.State);
        Assert.Equal(Updater.Result.NothingReady, rig.Install());
    }

    [Fact]
    public async Task The_same_version_built_again_goes_in_by_the_press_and_from_a_zip_by_the_download_page()
    {
        await using var rig = new Rig();
        var view = await rig.Look(Build("1.0.6", 3));
        Assert.Equal((UpdateState.Newer, "1.0.6", 3, true, true, true), (view.State, view.Version, view.Build, view.NewBuild, view.InApp, view.Prompt));
        Assert.Equal(Updater.Result.Started, rig.Install());
        await Until(() => rig.Exits == 1);
        Assert.Equal((1, 1), (rig.Source.Downloads, rig.Source.Applied));
        // A zip or a dev build is told too, and gets a newer build or version from the page.
        await using var zip = new Rig(installed: false);
        foreach (var published in new[] { Build("1.0.6", 3), Build("1.0.7", 1) })
        {
            view = await zip.Look(published);
            Assert.Equal((UpdateState.Newer, published.Number == Own.Number, false), (view.State, view.NewBuild, view.InApp));
            Assert.Equal(Updater.Result.NothingReady, zip.Install());
        }
        Assert.Equal((0, 0), (zip.Source.Finds, zip.Exits));
    }

    [Theory]
    [InlineData("""{"version":"1.0.2203"}""", UpdateState.Latest, null, null, false)]
    [InlineData("""{"version":"1.0.22","build":2}""", UpdateState.Ahead, null, null, false)]
    [InlineData("""{"version":"1.0.2204"}""", UpdateState.Newer, "1.0.22", 4, true)]
    [InlineData("""{"version":"1.0.23","build":1}""", UpdateState.Newer, "1.0.23", 1, false)]
    public async Task A_package_number_is_read_as_the_version_and_the_build_it_stands_for(string published, UpdateState state, string? version, int? build, bool newBuild)
    {
        await using var rig = new Rig(own: Build("1.0.22", 3));
        var view = await rig.Look(LatestFile.Parse(System.Text.Encoding.UTF8.GetBytes(published)));
        var newer = state == UpdateState.Newer;
        Assert.Equal((state, version, build, newBuild, newer, newer), (view.State, view.Version, view.Build, view.NewBuild, view.InApp, view.Prompt));
    }

    /// <summary>The package is looked for at the press, and may be another than the one that was read before.</summary>
    [Theory]
    [InlineData("1.0.2204", "1.0.22", 4, true)]
    [InlineData("1.0.2205", "1.0.22", 5, true)]
    [InlineData("1.0.2301", "1.0.23", 1, false)]
    [InlineData("1.1.1", "1.1.0", 1, false)]
    [InlineData("1.1.2", "1.1.0", 2, false)]
    [InlineData("1.0.2300", "1.0.22", 4, true)]
    [InlineData("1.0.2205-beta", "1.0.22", 4, true)]
    public async Task What_is_named_is_what_is_put_in_and_never_by_the_package_number(string package, string version, int build, bool newBuild)
    {
        await using var rig = new Rig(own: Build("1.0.22", 3));
        var told = new List<UpdateView>();
        await rig.Look(Build("1.0.22", 4));
        (rig.Source.Newer, rig.Source.Held) = (package, new());
        rig.Install();
        await Until(() => rig.Source.Downloads == 1);
        told.Add(rig.Updater.View);
        rig.Updater.Changed += told.Add;
        // A flight is opened meanwhile, so the view of the fetched one is told too.
        rig.Flight = true;
        rig.Source.Held.SetResult();
        await Until(() => rig.Updater.View.State == UpdateState.Ready);
        Assert.Equal([UpdateState.Installing, UpdateState.Ready], told.Select(v => v.State));
        Assert.All(told, v => Assert.Equal((version, build, newBuild), (v.Version, v.Build, v.NewBuild)));
        Assert.Contains($"Updates: fetching version {version} build {build}.", rig.Log);
        if (package != version) Assert.DoesNotContain(rig.Log, l => l.Contains(package));
    }

    [Fact]
    public async Task The_same_build_is_the_latest_and_an_older_one_out_there_asks_nothing()
    {
        await using var rig = new Rig();
        Assert.Equal(new UpdateView(UpdateState.Latest, CheckedAt: rig.Clock.GetUtcNow().AddMinutes(2)), await rig.Look(Own));
        Assert.Equal((UpdateState.Ahead, false), ((await rig.Look(Build("1.0.6", 1))).State, rig.Updater.View.Prompt));
        Assert.Equal(UpdateState.Ahead, (await rig.Look(Build("1.0.5", 9))).State);
    }

    [Fact]
    public async Task No_answer_is_silent_by_itself_told_after_Check_now_and_never_the_latest()
    {
        await using var rig = new Rig();
        Assert.Equal(new UpdateView(UpdateState.None), await rig.Look(null));
        Assert.Equal(new UpdateView(UpdateState.None, CouldNotCheck: true), await rig.Look(null, asked: true));
        Assert.Equal((UpdateState.Latest, false), ((await rig.Look(Own)).State, rig.Updater.View.CouldNotCheck));
        var read = rig.Updater.View.CheckedAt;
        Assert.Equal(new UpdateView(UpdateState.None, CheckedAt: read), await rig.Look(null));
        // A newer one that was read is still out.
        await rig.Look(Build("1.0.7", 1));
        var view = await rig.Look(null, asked: true);
        Assert.Equal((UpdateState.Newer, true, true), (view.State, view.Prompt, view.CouldNotCheck));
        // Nothing to read from, as on the fake sim.
        await using var none = new Updater(rig.Source, null, Own, () => false, rig.Clock, _ => { });
        await none.LookAsync(true, CancellationToken.None);
        Assert.True(none.View.CouldNotCheck);
    }

    [Fact]
    public async Task Check_now_says_from_when_it_may_and_reads_nothing_before()
    {
        var (clock, latest) = (new ManualClock(), new FakeLatest { Published = Own });
        var calls = new WayPoint.Core.Outside.OutsideCalls(null, clock, _ => { }, OutsideLimits.Sites);
        const string site = OutsideSite.WayPoint;
        await using var updater = new Updater(new FakeSource(), latest, Own, () => false, clock, _ => { }, () => calls.Until(site));
        calls.Take(site);
        for (var i = 0; i < 100; i++)
            Assert.Equal("wayPoint checked for a new version a moment ago. It can check again at 10:01Z.", (await updater.CheckAsync(CancellationToken.None))?.Words);
        Assert.Equal((0, UpdateState.None, false), (latest.Reads, updater.View.State, updater.View.CouldNotCheck));
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Null(await updater.CheckAsync(CancellationToken.None));
        calls.Take(site);
        // The answer of a moment ago serves again.
        Assert.Null(await updater.CheckAsync(CancellationToken.None));
        Assert.Equal((1, UpdateState.Latest), (latest.Reads, updater.View.State));
        // GitHub itself: what is known stays known.
        clock.Advance(TimeSpan.FromMinutes(2));
        calls.Answered(site, 403);
        Assert.StartsWith("GitHub asked wayPoint to wait.", (await updater.CheckAsync(CancellationToken.None))?.Words);
        Assert.Equal((1, UpdateState.Latest), (latest.Reads, updater.View.State));
    }

    [Fact]
    public async Task Check_now_again_within_a_minute_keeps_the_answer_without_a_second_read()
    {
        await using var rig = new Rig();
        await rig.Look(Own, asked: true);
        await rig.Updater.LookAsync(true, CancellationToken.None);
        Assert.Equal((1, UpdateState.Latest), (rig.Latest.Reads, rig.Updater.View.State));
    }

    [Fact]
    public async Task By_itself_it_looks_never_in_a_flight_and_Check_now_may()
    {
        await using var rig = new Rig { Flight = true };
        rig.Latest.Published = Build("1.0.7", 1);
        Assert.False(await rig.Updater.LookAsync(false, CancellationToken.None));
        Assert.Equal(0, rig.Latest.Reads);
        Assert.Equal(UpdateState.Newer, (await rig.Look(Build("1.0.7", 1), asked: true)).State);
        Assert.Equal(Updater.Result.FlightOpen, rig.Install());
        Assert.Equal((0, 0), (rig.Source.Finds, rig.Exits));
    }

    [Fact]
    public async Task Later_closes_the_prompt_until_a_newer_one_or_the_next_start()
    {
        await using var rig = new Rig();
        await rig.Look(Build("1.0.6", 3));
        rig.Updater.Later();
        Assert.Equal((UpdateState.Newer, false), (rig.Updater.View.State, rig.Updater.View.Prompt));
        Assert.False((await rig.Look(Build("1.0.6", 3))).Prompt);
        Assert.True((await rig.Look(Build("1.0.6", 4))).Prompt);
        rig.Updater.Later();
        Assert.True((await rig.Look(Build("1.0.7", 1))).Prompt);
        await using var next = new Rig();
        Assert.True((await next.Look(Build("1.0.6", 3))).Prompt);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_update_that_can_not_be_fetched_leaves_the_download_page(bool offline)
    {
        await using var rig = new Rig();
        await rig.Look(Build("1.0.7", 1));
        rig.Source.FailFind = offline;
        rig.Source.Newer = null;
        rig.Install();
        await Until(() => rig.Updater.View.State != UpdateState.Installing);
        var view = rig.Updater.View;
        Assert.Equal((UpdateState.Newer, false, true, true), (view.State, view.InApp, view.Failed, view.Prompt));
        Assert.Equal((0, 0, 0), (rig.Source.Downloads, rig.Source.Applied, rig.Exits));
    }

    [Fact]
    public async Task A_download_ends_after_60_s_without_a_part_never_while_parts_come_and_the_next_look_offers_it_again()
    {
        await using var rig = new Rig();
        await rig.Look(Build("1.0.7", 1));
        rig.Source.Held = new();
        rig.Install();
        await Until(() => rig.Source.Downloads == 1);
        await Until(() => rig.Clock.TimersCreated == 1);
        // The wait that is due runs out, and is set again or is over.
        async Task Due(int seconds)
        {
            var waits = rig.Clock.TimersCreated;
            rig.Clock.Advance(TimeSpan.FromSeconds(seconds));
            await Until(() => rig.Clock.TimersCreated > waits || rig.Updater.View.Failed);
        }
        // A part every 50 s, for a quarter of an hour.
        for (var (i, due) = (0, 60); i < 18; i++, due = 50)
        {
            rig.Clock.Advance(TimeSpan.FromSeconds(due - 10));
            rig.Source.Moved!(true);
            await Due(10);
        }
        // All of it came: what the PC makes of it has no limit.
        rig.Source.Moved!(false);
        await Due(50);
        await Due(60);
        await Due(60);
        Assert.Equal(UpdateState.Installing, rig.Updater.View.State);
        rig.Source.Moved!(true);
        await Due(60);
        Assert.Equal((UpdateState.Newer, true, 0, 0), (rig.Updater.View.State, rig.Updater.View.Failed, rig.Source.Applied, rig.Exits));
        rig.Source.Held = null;
        Assert.True((await rig.Look(Build("1.0.7", 1))) is { InApp: true, Prompt: true, Failed: false });
        Assert.Equal(1, rig.Source.Downloads);
        Assert.Equal(Updater.Result.Started, rig.Install());
        await Until(() => rig.Exits == 1);
    }

    [Fact]
    public async Task Each_part_of_a_file_that_is_written_is_told()
    {
        using var file = new MemoryStream();
        var told = 0;
        var parts = new VelopackUpdates.Told(file, () => told++);
        await new MemoryStream([1, 2]).CopyToAsync(parts);
        await parts.WriteAsync(new byte[] { 3, 4 }, 1, 1);
        Assert.Equal([1, 2, 4], file.ToArray());
        Assert.Equal(2, told);
    }

    [Fact]
    public async Task While_it_is_fetched_nothing_is_looked_at_and_a_flight_opened_meanwhile_holds_it()
    {
        await using var rig = new Rig();
        await rig.Look(Build("1.0.7", 1));
        rig.Source.Held = new();
        rig.Install();
        await Until(() => rig.Source.Downloads == 1);
        rig.Source.Moved!(false);
        Assert.Equal((UpdateState.Installing, 1), ((await rig.Look(Build("1.0.8", 1), asked: true)).State, rig.Latest.Reads));
        rig.Flight = true;
        rig.Source.Held.SetResult();
        await Until(() => rig.Updater.View.State == UpdateState.Ready);
        Assert.Equal((0, 0), (rig.Source.Applied, rig.Exits));
        Assert.Equal(Updater.Result.FlightOpen, rig.Install());
        rig.Flight = false;
        // It waits to be put in: no look, and the press fetches nothing again.
        Assert.Equal((UpdateState.Ready, 1), ((await rig.Look(Build("1.0.8", 1))).State, rig.Latest.Reads));
        Assert.Equal(Updater.Result.Started, rig.Install());
        await Until(() => rig.Exits == 1);
        Assert.Equal((1, 1), (rig.Source.Downloads, rig.Source.Applied));
    }

    /// <summary>wayPoint was closed with a fetched update waiting: the next start puts nothing in and offers it again.</summary>
    [Fact]
    public async Task A_fetched_update_goes_in_at_no_start_by_itself_and_is_offered_again()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root!.FullName, "WayPoint.slnx"))) root = root.Parent;
        // Velopack puts a waiting package in at a start unless it is told not to.
        Assert.Contains(".SetAutoApplyOnStartup(false)", File.ReadAllText(Path.Combine(root.FullName, "src", "WayPoint.App", "Program.cs")));

        await using var next = new Rig();
        var view = await next.Look(Build("1.0.7", 1));
        Assert.Equal((UpdateState.Newer, true, true, 0), (view.State, view.Prompt, view.InApp, next.Source.Applied));
        Assert.Equal(Updater.Result.Started, next.Install());
        await Until(() => next.Exits == 1);
        Assert.Equal(1, next.Source.Applied);
    }

    [Fact]
    public async Task Closing_wayPoint_while_it_is_fetched_puts_nothing_in()
    {
        var rig = new Rig();
        await rig.Look(Build("1.0.7", 1));
        rig.Source.Held = new();
        rig.Install();
        await Until(() => rig.Source.Downloads == 1);
        await rig.DisposeAsync();
        Assert.Equal((0, 0), (rig.Source.Applied, rig.Exits));
    }

    [Fact]
    public async Task The_first_look_is_60_s_after_the_start_then_every_6_h_and_a_minute_after_a_flight()
    {
        var clock = new ManualClock();
        var flight = true;
        var latest = new FakeLatest();
        await using var updater = new Updater(new FakeSource(), latest, Own, () => flight, clock, _ => { });
        updater.Start();
        await Until(() => clock.Delays.Count == 1);
        Assert.Equal(Updater.First, clock.Delays[0]);
        clock.Advance(Updater.First);
        // In a flight: no look, tried again a minute later.
        await Until(() => clock.Delays.Count == 2);
        Assert.Equal((0, Updater.AfterFlight), (latest.Reads, clock.Delays[1]));
        flight = false;
        clock.Advance(Updater.AfterFlight);
        await Until(() => clock.Delays.Count == 3);
        Assert.Equal((1, Updater.Every), (latest.Reads, clock.Delays[2]));
    }

    private static readonly UpdateView Out = new(UpdateState.Newer, "1.0.7", 1, InApp: true, Prompt: true);

    [Fact]
    public void The_hub_carries_the_update_on_every_snapshot()
    {
        var hub = new SnapshotHub();
        var first = Empty();
        hub.Publish(first);
        Assert.Null(hub.Latest.Update);
        hub.Update = Out;
        Assert.Equal(Out, hub.Latest.Update);
        hub.Publish(first);
        Assert.Equal(Out, hub.Latest.Update);
    }

    [Fact]
    public void A_newer_one_is_told_once_with_its_switch_on_and_never_in_a_flight()
    {
        var ready = Empty() with { Update = Out };
        var toast = Assert.Single(ToastRules.Wanted(ready));
        Assert.Equal((ToastKind.Update, "wayPoint 1.0.7 is out"), (toast.Kind, toast.Title));
        Assert.Equal("wayPoint 1.0.6 build 3 is out", Assert.Single(ToastRules.Wanted(Empty() with { Update = new(UpdateState.Newer, "1.0.6", 3, NewBuild: true, Prompt: true) })).Title);
        Assert.Empty(ToastRules.Wanted(Empty() with { Update = Out with { Prompt = false } }));
        Assert.Empty(ToastRules.Wanted(Empty() with { Update = new(UpdateState.Latest) }));
        // A flight is open until it is put away, and then until its end has run.
        var flown = Read("on-stand.json");
        Assert.False(flown.Flight!.Closed);
        Snapshot At(bool closed, bool finishing) => flown with { Update = Out, Finishing = finishing, Flight = flown.Flight with { Closed = closed, AllOver = false } };
        Assert.Equal([true, true, false], new[] { At(false, false), At(true, true), At(true, false) }.Select(s => s.FlightOpen));
        Assert.Equal([false, false, true], new[] { At(false, false), At(true, true), At(true, false) }.Select(s => ToastRules.Wanted(s).Any(t => t.Kind == ToastKind.Update)));

        Assert.Equal([false, true], new[] { false, true }.Select(f => (At(false, f) with { Flight = flown.Flight with { AllOver = true } }).FlightOpen));

        var rules = new ToastRules();
        Assert.Empty(rules.Look(Empty(), new(), false));
        Assert.Single(rules.Look(ready, new(), false));
        Assert.Empty(rules.Look(ready, new(), false));
        // A flight opened: the notification goes and is not told again.
        var flying = Read("vatsim-connect.json") with { Update = Out };
        Assert.DoesNotContain(ToastRules.Wanted(flying), t => t.Kind == ToastKind.Update);
        var off = new ToastRules();
        off.Look(Empty(), new(), false);
        Assert.Empty(off.Look(ready, new NotificationSettings(Updates: false), false));
    }

    [Theory]
    [InlineData("1.0.6.2", 2)]
    [InlineData("1.0.6", 0)]
    [InlineData("what", 0)]
    [InlineData(null, 0)]
    public void The_own_build_is_the_fourth_part_of_the_file_version_or_0(string? file, int build) =>
        Assert.Equal(Build("1.0.6", build), ProgramBuild.Own(new Version(1, 0, 6, 0), file));

    [Fact]
    public void The_page_version_is_the_program_version()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root!.FullName, "WayPoint.slnx"))) root = root.Parent;
        var one = XDocument.Load(Path.Combine(root.FullName, "Directory.Build.props"));
        var (props, build) = (one.Descendants("Version").Single().Value, one.Descendants("WayPointBuild").Single().Value);
        var page = File.ReadAllText(Path.Combine(root.FullName, "src", "web", "src", "version.ts"));
        Assert.Equal(props, Regex.Match(page, "VERSION = '([^']+)'").Groups[1].Value);
        Assert.Equal(build, Regex.Match(page, "BUILD = ([0-9]+);").Groups[1].Value);
        Assert.InRange(int.Parse(build), 1, 99);
        // The program file tells two builds of one version apart; the other parts keep the plain version.
        static string? FileVersion(string name) => FileVersionInfo.GetVersionInfo(Path.Combine(AppContext.BaseDirectory, name)).FileVersion;
        Assert.Equal($"{props}.{build}", FileVersion("WayPoint.App.exe"));
        Assert.Equal($"{props}.{build}", FileVersion("WayPoint.App.dll"));
        Assert.Equal($"{props}.0", FileVersion("WayPoint.Core.dll"));
        Assert.Equal(Build(props, int.Parse(build)), VelopackUpdates.ThisBuild());
        Assert.Equal(props, typeof(SnapshotHub).Assembly.GetName().Version!.ToString(3));
    }

    private static Snapshot Read(string name) => System.Text.Json.JsonSerializer.Deserialize<Snapshot>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "snapshots", name)), Snapshot.Json)!;

    /// <summary>What waits for the end of a flight asks whether one is open; a flight that is put away is still there.</summary>
    [Fact]
    public void Nothing_waits_only_because_a_flight_is_there()
    {
        var root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "src", "WayPoint.App"))) root = Path.GetDirectoryName(root)!;
        Assert.Contains("hub.Latest.WaitsFor(ResetService.FlightOpenReason)", File.ReadAllText(Path.Combine(root, "src", "WayPoint.App", "Program.cs")));
        foreach (var file in new[] { "Program.cs", "AppUpdatesService.cs", "SnapshotHub.cs" })
        {
            var text = File.ReadAllText(Path.Combine(root, "src", "WayPoint.App", file));
            Assert.Contains(".FlightOpen", text);
            Assert.DoesNotMatch(@"(Latest|snapshot)\.Flight\b", text);
        }
    }

    [Fact]
    public void Why_it_waits_is_said_as_the_end_stands()
    {
        const string There = "wayPoint is still finishing your flight. Try again when it has.", InFlight = "In flight.";
        var read = Read("on-stand.json");
        var flown = read with { Flight = read.Flight! with { AllOver = false } };
        Snapshot With(FlightView flight) => flown with { Flight = flight };
        Assert.Equal((InFlight, There, null), (Read("vatsim-cruise.json").WaitsFor(InFlight), flown.WaitsFor(InFlight), Empty().WaitsFor(InFlight)));
        var (away, open) = (With(flown.Flight! with { Closed = true }), flown.Flight!);
        Assert.Equal((null, There), (away.WaitsFor(InFlight), (away with { Finishing = true }).WaitsFor(InFlight)));
        // What waits for the pilot is named, and where: nothing else would end it.
        const string Asks = "Your last flight still asks you something. Answer it on Fly, then try again.", Report = "Your flight report is still open. Answer it on Fly, then try again.";
        var asks = Read("vatsim-disconnect.json") with { ParkedDisconnect = new("x", "vPilot", "XAMPLE1") { At = DateTimeOffset.UnixEpoch } };
        foreach (var (said, other) in new[] { (Asks, With(open with { EndQuestion = (EndQuestionView)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(EndQuestionView)) })),
            (Report, With(open with { Report = new ReportView(false, false, AfterRestart: true) })), (Report, With(open with { Report = new ReportView(true, false, AfterRestart: true, Sends: "waits") })), (Asks, asks),
            (There, With(open with { Report = new ReportView(true, false, AfterRestart: true, Sends: "works") })),
            ("wayPoint can't save your last flight. Press Fly on from here on Fly, then try again.", flown with { Recorder = flown.Recorder with { State = RecorderState.Failed } }) })
            Assert.Equal(said, other.WaitsFor(InFlight));
    }

    /// <summary>The Start page with no flight open.</summary>
    private static Snapshot Empty() => Read("sim-off.json");

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++) await Task.Delay(10);
        Assert.True(done());
    }
}
