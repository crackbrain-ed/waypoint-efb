using System.Text.RegularExpressions;
using System.Xml.Linq;
using WayPoint.App;
using WayPoint.Core.Notifications;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Updates;

namespace WayPoint.Tests;

/// <summary>Updates through a fake source: nothing reaches GitHub, nothing is installed.</summary>
public sealed class UpdaterTests
{
    private sealed class FakeSource : IUpdateSource
    {
        public bool Installed { get; init; } = true;
        public string? Newer;
        public bool FailFind;
        public int Finds, Downloads, Applied;
        public Task<string?> FindAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref Finds);
            return FailFind ? Task.FromException<string?>(new HttpRequestException("offline")) : Task.FromResult(Newer);
        }
        public Task DownloadAsync(CancellationToken ct) { Downloads++; return Task.CompletedTask; }
        public void Apply() => Applied++;
    }

    private static Updater Make(FakeSource source, Func<bool>? flight = null, TimeProvider? time = null, List<string>? log = null) =>
        new(source, flight ?? (() => false), time ?? TimeProvider.System, line => log?.Add(line));

    [Fact]
    public async Task A_newer_version_is_fetched_and_said_ready()
    {
        var source = new FakeSource { Newer = "1.0.2" };
        await using var updater = Make(source);
        UpdateView? told = null;
        updater.Changed += v => told = v;
        Assert.True(await updater.LookAsync(CancellationToken.None));
        Assert.Equal(1, source.Downloads);
        Assert.Equal(new UpdateView(true, "1.0.2"), updater.View);
        Assert.Equal(updater.View, told);
        // The same version again is not fetched twice.
        await updater.LookAsync(CancellationToken.None);
        Assert.Equal(1, source.Downloads);
    }

    [Fact]
    public async Task Nothing_newer_leaves_nothing_ready()
    {
        var source = new FakeSource();
        await using var updater = Make(source);
        Assert.True(await updater.LookAsync(CancellationToken.None));
        Assert.Equal(0, source.Downloads);
        Assert.Null(updater.View.Ready);
    }

    [Fact]
    public async Task No_look_during_a_flight()
    {
        var source = new FakeSource { Newer = "1.0.2" };
        await using var updater = Make(source, () => true);
        Assert.False(await updater.LookAsync(CancellationToken.None));
        Assert.Equal(0, source.Finds);
    }

    [Fact]
    public async Task A_failed_look_is_logged_and_waits_for_the_next()
    {
        var log = new List<string>();
        var source = new FakeSource { FailFind = true };
        await using var updater = Make(source, log: log);
        Assert.True(await updater.LookAsync(CancellationToken.None));
        Assert.Null(updater.View.Ready);
        Assert.Contains(log, l => l.Contains("HttpRequestException"));
    }

    [Fact]
    public async Task Restart_is_refused_during_a_flight_and_when_nothing_is_ready()
    {
        var flight = false;
        var source = new FakeSource { Newer = "1.0.2" };
        await using var updater = Make(source, () => flight);
        var exits = 0;
        Assert.Equal(Updater.Result.NothingReady, updater.Restart(() => exits++));
        await updater.LookAsync(CancellationToken.None);
        flight = true;
        Assert.Equal(Updater.Result.FlightOpen, updater.Restart(() => exits++));
        Assert.Equal((0, 0), (source.Applied, exits));
        flight = false;
        Assert.Equal(Updater.Result.Restarting, updater.Restart(() => exits++));
        Assert.Equal((1, 1), (source.Applied, exits));
    }

    [Fact]
    public async Task A_zip_or_dev_build_never_looks()
    {
        var log = new List<string>();
        var source = new FakeSource { Installed = false, Newer = "1.0.2" };
        await using var updater = Make(source, log: log);
        updater.Start();
        Assert.Equal(new UpdateView(false, null), updater.View);
        Assert.Contains(log, l => l.Contains("come with the installer"));
        Assert.Equal(0, source.Finds);
    }

    [Fact]
    public async Task The_first_look_is_60_s_after_the_start_then_every_6_h_and_a_minute_after_a_flight()
    {
        var clock = new ManualClock();
        var flight = true;
        var source = new FakeSource();
        await using var updater = Make(source, () => flight, clock);
        updater.Start();
        await Until(() => clock.Delays.Count == 1);
        Assert.Equal(Updater.First, clock.Delays[0]);
        clock.Advance(Updater.First);
        // In a flight: no look, tried again a minute later.
        await Until(() => clock.Delays.Count == 2);
        Assert.Equal((0, Updater.AfterFlight), (source.Finds, clock.Delays[1]));
        flight = false;
        clock.Advance(Updater.AfterFlight);
        await Until(() => clock.Delays.Count == 3);
        Assert.Equal((1, Updater.Every), (source.Finds, clock.Delays[2]));
    }

    [Fact]
    public void The_hub_carries_the_update_on_every_snapshot()
    {
        var hub = new SnapshotHub();
        var first = Empty();
        hub.Publish(first);
        Assert.Null(hub.Latest.Update);
        hub.Update = new UpdateView(true, "1.0.2");
        Assert.Equal("1.0.2", hub.Latest.Update?.Ready);
        hub.Publish(first);
        Assert.Equal("1.0.2", hub.Latest.Update?.Ready);
    }

    [Fact]
    public void A_ready_update_is_told_once_with_its_switch_on_and_never_in_a_flight()
    {
        var ready = Empty() with { Update = new UpdateView(true, "1.0.2") };
        var toast = Assert.Single(ToastRules.Wanted(ready));
        Assert.Equal((ToastKind.Update, "wayPoint 1.0.2 is ready"), (toast.Kind, toast.Title));

        var rules = new ToastRules();
        Assert.Empty(rules.Look(Empty(), new(), false));
        Assert.Single(rules.Look(ready, new(), false));
        Assert.Empty(rules.Look(ready, new(), false));
        // A flight opened: the notification goes and is not told again.
        var flying = Read("vatsim-connect.json") with { Update = new UpdateView(true, "1.0.2") };
        Assert.DoesNotContain(ToastRules.Wanted(flying), t => t.Kind == ToastKind.Update);
        var off = new ToastRules();
        off.Look(Empty(), new(), false);
        Assert.Empty(off.Look(ready, new NotificationSettings(Updates: false), false));
    }

    [Fact]
    public void The_page_version_is_the_program_version()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root!.FullName, "WayPoint.slnx"))) root = root.Parent;
        var props = XDocument.Load(Path.Combine(root.FullName, "Directory.Build.props")).Descendants("Version").Single().Value;
        var page = Regex.Match(File.ReadAllText(Path.Combine(root.FullName, "src", "web", "src", "version.ts")), "VERSION = '([^']+)'").Groups[1].Value;
        Assert.Equal(props, page);
        Assert.Equal(props, typeof(SnapshotHub).Assembly.GetName().Version!.ToString(3));
    }

    private static Snapshot Read(string name) => System.Text.Json.JsonSerializer.Deserialize<Snapshot>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "snapshots", name)), Snapshot.Json)!;

    /// <summary>The Start page with no flight open.</summary>
    private static Snapshot Empty() => Read("sim-off.json");

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++) await Task.Delay(10);
        Assert.True(done());
    }
}
