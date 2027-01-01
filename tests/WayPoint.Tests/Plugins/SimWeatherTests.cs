using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text;
using WayPoint.App;
using WayPoint.Core.Apps;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Weather;
using WayPoint.Plugins.ActiveSky;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>K12: the sim's weather program as a plugin. Its file is made up and on a made-up PC.</summary>
public sealed class SimWeatherTests : IDisposable
{
    private const string Line = "XEXB::XEXB 100950Z 23014KT 9999 06/04 Q1009::*::1\r\n";

    private readonly MadeUpPc _pc = new();
    private readonly ConcurrentQueue<string> _log = new();
    public void Dispose() => _pc.Dispose();

    private string Snapshot => Path.Combine(_pc.Roaming, "HiFi", "AS_FS", "Weather", "current_wx_snapshot.txt");

    private void Write(byte[] all, int at = 0)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Snapshot)!);
        File.WriteAllBytes(Snapshot, all);
        File.SetLastWriteTimeUtc(Snapshot, Support.At(at).UtcDateTime);
    }

    private void Write(string text, int at = 0) => Write(Encoding.Latin1.GetBytes(text), at);

    private PluginRegistry Registry(IEnumerable<Func<IPlugin>>? plugins = null) => Registries.Start(plugins ?? WayPoint.Plugins.BuiltIn.All, _log.Enqueue,
        Services.HostParts(new FixtureLoopback(_pc.Home, () => TimeSpan.Zero), PluginPc.Local(_pc.Finder, _ => true), PluginOutside.Nothing, PluginPages.Nothing));

    private async Task<Answer<SimWeather>> Read(params string[] airports) =>
        await Registry().Filler<ISimWeather>()!.AskAsync((p, ct) => p.ReadAsync([.. airports], ct), default);

    /// <summary>K12.1 to K12.3: read where it stands, also when the program has no install record, and declared as such.</summary>
    [Fact]
    public async Task The_file_is_read_while_it_is_written_and_lines_that_are_not_whole_are_passed_over()
    {
        Write("XEXB\r\n::::\r\nXEXB::nothing of its own\r\n" + Line + "XEXA::XEXA 100950Z 00000KT::*\nXEXC::XEXC 100950Z 230");
        using var writer = new FileStream(Snapshot, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
        Assert.True((await Read("XEXA", "xexb", "XEXC")).Is(out var read));
        Assert.Equal((Support.At(0), 2, "XEXA 100950Z 00000KT"), (read.WrittenAt, read.Metars.Count, read.Metars["XEXA"]));
        var flown = FlownWeather.Of(read, ["XEXA", "xexb", "XEXC"], Support.At(60))!;
        Assert.Equal(("XEXB 100950Z 23014KT 9999 06/04 Q1009", 2, 3), (flown.Metars["XEXB"], flown.Metars.Count, flown.Asked!.Count));
        // Nothing asked of the registry: the folder is the documented one, whatever is installed.
        Assert.Empty(_pc.Registry.Asked);
        Assert.Equal("Active Sky", Support.Programs.Weather!.Name);
        Assert.Equal([Capability.InstallRead, Capability.FilesRead, Capability.ProcessWatch, Capability.ProgramStart, Capability.ProgramClose], new ActiveSkyPlugin().Manifest.Capabilities);
    }

    [Fact]
    public async Task Without_the_file_it_is_can_t_tell()
    {
        Assert.Equal("DirectoryNotFoundException", (await Read("XEXB")).CantTell);
        Write(Line);
        File.Delete(Snapshot);
        Assert.Equal("FileNotFoundException", (await Read("XEXB")).CantTell);
    }

    /// <summary>Risk 1: markup, 5 MB in one line and no text at all.</summary>
    [Fact]
    public async Task What_the_file_holds_is_only_ever_text_of_a_length_to_show()
    {
        Write("XEXB::XEXB 100950Z 23014KT 9999 <script>alert(1)</script> Q1009::*\r\n");
        Assert.True((await Read("XEXB")).Is(out var marked));
        var view = AirportWeather.At("XEXB", null, Support.Programs.Weather, FlownWeather.Of(marked, ["XEXB"], Support.At(60)), true, null, Support.At(60));
        Assert.Equal(("activeSky", 14), (view.Source, view.Report!.WindKt));
        // The report itself is shown as it was written, as text: the page's own test opens it. No field that becomes words of wayPoint's has a tag.
        Assert.Equal("XEXB 100950Z 23014KT 9999 <script>alert(1)</script> Q1009", view.Text);
        var report = view.Report!;
        Assert.Empty(report.Weather);
        Assert.Empty(report.Clouds);
        Assert.All(new[] { view.Icao, view.Source, view.Program, view.Why, report.VisibilitySide }.OfType<string>(), s => Assert.DoesNotContain("<", s));

        Write("XEXB::XEXB 100950Z " + new string('9', 5_000_000) + "::*");
        Assert.True((await Read("XEXB")).Is(out var big));
        Assert.InRange(FlownWeather.Of(big, ["XEXB"], Support.At(60))!.Metars["XEXB"].Length, 1, WeatherReader.Longest);

        var noise = new byte[200_000];
        new Random(7).NextBytes(noise);
        Write(noise);
        Assert.True((await Read("XEXB")).Is(out var none));
        Assert.Empty(none.Metars);
        Assert.Empty(_log);
    }

    /// <summary>What a plugin gives beside what was asked goes no further.</summary>
    [Fact]
    public void Only_the_airports_asked_for_are_taken()
    {
        var told = new SimWeather(Support.At(0), ImmutableDictionary<string, string>.Empty.Add("XEXB", "XEXB  1\n2").Add("XEXC", "XEXC 3"));
        var flown = FlownWeather.Of(told, ["XEXB", "xexb", "XEXD"], Support.At(60))!;
        Assert.Equal("XEXB 1 2", Assert.Single(flown.Metars).Value);
    }

    /// <summary>Missing or refused there is none to ask; failed, the answer is can't tell. The list of programs goes with it.</summary>
    [Fact]
    public async Task A_plugin_that_is_missing_refused_or_failed_gives_no_weather_and_no_exception()
    {
        var without = Registry(WayPoint.Plugins.BuiltIn.All.Where(make => make().Manifest.Id != "activeSky"));
        Assert.Null(without.Filler<ISimWeather>());
        Assert.Null(without.Programs.Weather);
        var refused = Registry([() => Whatever.Make(new ActiveSkyPlugin().Manifest with { Icon = "none" }, _ => null)]);
        Assert.Null(refused.Filler<ISimWeather>());
        Assert.Null(refused.Programs.Weather);
        var failing = Registry([() => Whatever.Make(new ActiveSkyPlugin().Manifest, _ => throw new InvalidOperationException(MadeUpPc.User))]);
        Assert.False((await failing.Filler<ISimWeather>()!.AskAsync((p, ct) => p.ReadAsync(["XEXB"], ct), default)).Known);
        Assert.DoesNotContain(_log, l => l.Contains(MadeUpPc.User));
    }

    /// <summary>A list that is none, and a time that would never grow old, were not read.</summary>
    [Fact]
    public void A_broken_answer_was_not_read()
    {
        var now = Support.At(0);
        Assert.Null(FlownWeather.Of(new(now, null!), ["XEXB"], now));
        var one = ImmutableDictionary<string, string>.Empty.Add("XEXA", null!).Add("XEXB", "XEXB 1");
        Assert.Equal(["XEXB"], FlownWeather.Of(new(now.AddHours(1), one), ["XEXA", "XEXB"], now)!.Metars.Keys);
        Assert.Null(FlownWeather.Of(new(DateTimeOffset.MaxValue, one), ["XEXB"], now));
        Assert.NotNull(FlownWeather.Of(new(DateTimeOffset.MinValue, one), ["XEXB"], now));
    }

    private const string Old = "XEXB 100950Z 23014KT 9999 06/04 Q1009";
    private const string Later = "XEXB 101010Z 25016KT 9999 06/04 Q1008";

    /// <summary>A flight to XEXB with the weather program running.</summary>
    private static StageSnapshotTests.Drive Flight()
    {
        var drive = new StageSnapshotTests.Drive(() => Plans.Setup).StartOffline().Read("matching.json");
        Runs(drive, true);
        return drive;
    }

    private static void Runs(StageSnapshotTests.Drive drive, bool runs) => drive.Session.ToolsSeen(Support.Programs.All.ToDictionary(t => t, _ => (bool?)runs));

    /// <summary>The file as it now is, read by the flight at that second.</summary>
    private async Task<AirportWeatherView> ReadAt(StageSnapshotTests.Drive drive, int second)
    {
        var airports = drive.Session.SkyAirports();
        Assert.Contains("XEXB", airports);
        var said = await Read([.. airports]);
        drive.Session.SkyRead(said.Is(out var told) ? FlownWeather.Of(told, airports, Support.At(second)) : null, Support.At(second));
        return Arrival(drive, second);
    }

    private static AirportWeatherView Arrival(StageSnapshotTests.Drive drive, int second) => drive.Session.Snapshot(Support.At(second)).Flight!.Weather!.Arrival!;

    [Fact]
    public async Task The_report_stays_until_a_file_written_a_little_late_is_read()
    {
        using var drive = Flight();
        Write(Line);
        for (var second = 0; second <= 16 * 60; second += 30) Assert.Equal((second, Old), (second, (await ReadAt(drive, second)).Text));
        Write($"XEXB::{Later}::*::1\r\n", 16 * 60 + 5);
        Assert.Equal(Old, Arrival(drive, 16 * 60 + 29).Text);
        Assert.Equal(Later, (await ReadAt(drive, 16 * 60 + 30)).Text);
    }

    [Fact]
    public async Task The_last_report_of_a_file_that_is_no_longer_renewed_stays_marked_as_old_until_a_newer_one_comes()
    {
        using var drive = Flight();
        Write(Line);
        foreach (var second in new[] { 30, 17 * 60, 18 * 60 })
        {
            var view = await ReadAt(drive, second);
            Assert.Equal((second, Old, Support.At(-600), Support.At(0)), (second, view.Text, view.At, view.ReadAt));
        }
        foreach (var second in new[] { 18 * 60 + 1, 3 * 3600 })
        {
            var old = await ReadAt(drive, second);
            Assert.Equal((Old, 14, Support.At(-600), true, false), (old.Text, old.Report!.WindKt, old.At, old.Old, old.Given));
        }
        // An airport that was never read has none, and why.
        var departure = drive.Session.Snapshot(Support.At(3 * 3600)).Flight!.Weather!.Departure;
        Assert.Equal((null, false), (departure.Report, departure.Old));
        Assert.EndsWith("Active Sky's file was not read or is old.", departure.Why);
        Write($"XEXB::{Later}::*::1\r\n", 3 * 3600);
        var newer = await ReadAt(drive, 3 * 3600 + 30);
        Assert.Equal((Later, false), (newer.Text, newer.Old));
    }

    [Theory]
    [InlineData("half")]
    [InlineData("empty")]
    [InlineData("locked")]
    public async Task A_read_that_fails_during_the_renewal_takes_no_report_away(string how)
    {
        using var drive = Flight();
        Write(Line);
        Assert.Equal(Old, (await ReadAt(drive, 30)).Text);
        const int renewed = 16 * 60;
        Write(how switch { "half" => "XEXA::XEXA 101010Z 00000KT::*\r\n" + "XEXB::XEXB 101010Z 250", "empty" => "", _ => Line }, renewed);
        using (how == "locked" ? new FileStream(Snapshot, FileMode.Open, FileAccess.ReadWrite, FileShare.None) : null)
        {
            var view = await ReadAt(drive, renewed + 10);
            Assert.Equal((Old, Support.At(-600), Support.At(0)), (view.Text, view.At, view.ReadAt));
        }
        Write($"XEXB::{Later}::*::1\r\n", renewed + 20);
        Assert.Equal(Later, (await ReadAt(drive, renewed + 40)).Text);
    }

    [Fact]
    public async Task Without_the_program_the_last_report_is_old_at_once_and_a_restart_or_another_flight_has_none_of_it()
    {
        using var drive = Flight();
        Write(Line);
        Assert.Equal(Old, (await ReadAt(drive, 30)).Text);
        Runs(drive, false);
        var closed = Arrival(drive, 31);
        Assert.Equal((Old, Support.At(-600), true), (closed.Text, closed.At, closed.Old));
        Assert.Empty(drive.Session.SkyAirports());

        Assert.Equal(CommandResult.Ok, drive.Session.Cancel(drive.Session.FlightId!, Support.At(40)));
        drive.StartOffline().Read("matching.json");
        Runs(drive, false);
        Assert.Equal((null, false), (Arrival(drive, 41).Report, Arrival(drive, 41).Old));

        // At the stand the sim's own values are shown; after the take-off the last report is there again, not they.
        const string departed = "XEXA 100950Z 25008KT 9999 07/05 Q1012";
        Write($"XEXA::{departed}::*::1\r\n");
        using var flown = Flight();
        await ReadAt(flown, 30);
        AirportWeatherView Departure(int second) => flown.Session.Snapshot(Support.At(second)).Flight!.Weather!.Departure;
        Runs(flown.Play(60), false);
        Assert.Equal(("sim", false), (Departure(60).Source, Departure(60).Old));
        flown.Play(1200, 61);
        Assert.Equal((departed, true), (Departure(1200).Text, Departure(1200).Old));
        Write(Line);

        using var other = Flight();
        await ReadAt(other, 30);
        other.Back();
        var after = Arrival(other, 60);
        Assert.Equal((null, false), (after.Report, after.Old));
        Assert.EndsWith("Active Sky isn't running.", after.Why);
    }

    [Fact]
    public async Task The_brief_before_the_flight_takes_nothing_from_an_old_report_of_the_departure()
    {
        using var drive = Flight();
        Write("XEXA::XEXA 100950Z 25008KT 9999 07/05 Q1012::*::1\r\n");
        await ReadAt(drive, 30);
        IEnumerable<string> Lines(int second) => drive.Session.Snapshot(Support.At(second)).Flight!.Brief!.Lines.Select(l => l.Id);
        Assert.Contains("departure", Lines(30));
        Runs(drive, false);
        Assert.True(drive.Session.Snapshot(Support.At(31)).Flight!.Weather!.Departure.Old);
        Assert.DoesNotContain("departure", Lines(31));
    }

    private const string Atmos = @"C:\ExampleApps\REX\Atmos.exe";

    /// <summary>The setup and the apps as the program has them, with another weather app on this PC.</summary>
    private async Task<(SetupService Setup, AppsService Apps, FixedApps Pc)> Swapping(TempFolder data, PluginRegistry registry)
    {
        var detector = _pc.Detector(registry);
        var setup = new SetupService(new JsonSettingsStore(data.Path, _log.Enqueue), new WayPoint.Core.Plans.PlanReader(null!), detector);
        var pc = new FixedApps(WayPoint.App.Services.KnownApps);
        pc.Put(Atmos, "REX Atmos");
        pc.Listed.Add(new("REX Atmos", Atmos, ""));
        var apps = new AppsService(new(pc, pc, pc, pc, pc, pc, pc, new FixedProgramWatch(), TimeProvider.System), setup, detector);
        await apps.ScanAsync();
        return (setup, apps, pc);
    }

    /// <summary>The weather lines of the flow with the least in it: what each is, whether it is on, and its control.</summary>
    private static string Lines(SetupService setup, AppsService apps) => string.Join(", ", setup.Flows(apps.Facts(apps.View(true)))[Tools.JustFly]
        .Where(l => l.Id is "activeSky" or "rex-atmos").Select(l => $"{l.Id} {(l.Control?.On == true ? "on" : "off")} {l.Control?.Kind ?? "missing"}"));

    private static bool? On(SetupService setup, string app) => setup.Settings.Apps?.SingleOrDefault(a => a.Id == app)?.On;

    /// <summary>K12.1, on the real lines and the real press.</summary>
    [Fact]
    public async Task With_another_weather_app_the_line_offers_the_swap_and_it_goes_there_and_back()
    {
        using var data = new TempFolder();
        _pc.InstallAll();
        var (setup, apps, pc) = await Swapping(data, Registry());
        Assert.Equal(AppResult.Ok, await apps.SwapWeatherAsync("activeSky", setup.View().Version));
        Assert.Equal("activeSky on swap", Lines(setup, apps));
        Assert.Equal(AppResult.Ok, await apps.SwapWeatherAsync("rex-atmos", setup.View().Version));
        Assert.Equal((true, "activeSky off swap, rex-atmos on switch"), (On(setup, "rex-atmos"), Lines(setup, apps)));
        Assert.Equal(AppResult.Ok, await apps.SwapWeatherAsync("activeSky", setup.View().Version));
        Assert.Equal((false, "activeSky on swap"), (On(setup, "rex-atmos"), Lines(setup, apps)));

        // The app is gone from this PC: what is on stays on.
        pc.Remove(Atmos);
        Assert.Equal(AppResult.UnknownApp, await apps.SwapWeatherAsync("rex-atmos", setup.View().Version));
        Assert.Equal((false, true), (On(setup, "rex-atmos"), setup.ToStart.Contains("activeSky")));
    }

    /// <summary>The weather program has no plugin here, or is not on this PC: the swap to it switches nothing off.</summary>
    [Theory]
    [InlineData(true, false, "rex-atmos on switch")]
    [InlineData(false, true, "activeSky off missing, rex-atmos on switch")]
    public async Task A_swap_to_a_weather_program_that_is_not_there_switches_nothing_off(bool installed, bool plugin, string lines)
    {
        using var data = new TempFolder();
        if (installed) _pc.InstallAll();
        var (setup, apps, _) = await Swapping(data, Registry(plugin ? null : WayPoint.Plugins.BuiltIn.All.Where(make => make().Manifest.Id != "activeSky")));
        Assert.Equal(AppResult.Ok, await apps.SwapWeatherAsync("rex-atmos", setup.View().Version));
        Assert.Equal((true, lines), (On(setup, "rex-atmos"), Lines(setup, apps)));
        var before = setup.View().Version;
        Assert.Equal(AppResult.UnknownApp, await apps.SwapWeatherAsync("activeSky", before));
        Assert.Equal((true, lines, before), (On(setup, "rex-atmos"), Lines(setup, apps), setup.View().Version));
        // None of them is a choice of its own.
        Assert.Equal(AppResult.Ok, await apps.SwapWeatherAsync("none", before));
        Assert.False(On(setup, "rex-atmos"));
    }

    /// <summary>K12.1: the swap's line is the weather program's, whichever that is.</summary>
    [Fact]
    public void The_line_with_the_swap_is_the_one_of_the_program_that_gives_the_weather()
    {
        var other = Whatever.Make(Manifested("exampleSky", PluginKind.App, Capability.InstallRead, Capability.ProgramStart) with { Program = new("ExampleSky") { Record = new(RecordBy.Name, "Example Sky"), Start = new(false, 10) } }, _ => null);
        var programs = Registry([() => other]).Programs;
        Assert.Equal("exampleSky", programs.Weather!.Id);
    }

    /// <summary>X13, risk 2: from the file to the page. The folder holds the Windows user name. It is in no log and no state, read or not.</summary>
    [Fact]
    public async Task The_folder_reaches_no_log_and_no_state()
    {
        Write(Line);
        File.SetLastWriteTimeUtc(Snapshot, DateTime.UtcNow);
        Assert.Contains(MadeUpPc.User, Snapshot);
        var watch = new CountingWatch();
        watch.Set(ProgramId.ActiveSky, true);
        await using var host = await Host.Start(new QuietSource(), plugins: Registry(), tee: _log.Enqueue, watch: watch);
        await host.Setup("tools", new { ticked = new[] { "activeSky" } });
        await host.Ok("/api/flights", new { scenario = "justFly", from = "XEXB" });
        await host.PollLocal();
        using (new FileStream(Snapshot, FileMode.Open, FileAccess.Read, FileShare.None))
            for (var i = 0; i < 2; i++) await host.PollSky();
        var unread = (await host.State()).GetRawText();
        // Once, however often it fails.
        Assert.Single(_log, l => l.Contains("weather file"));
        Assert.Contains(_log, l => l.EndsWith("Active Sky weather file was not read: IOException"));
        await host.PollSky();
        var read = (await host.State()).GetRawText();
        Assert.Contains("\"source\":\"activeSky\"", read);
        string[] shown = [unread, read, await host.Http.GetStringAsync("/api/plugins"), await host.Http.GetStringAsync("/api/setup"), .. _log];
        Assert.All(shown, s => { Assert.DoesNotContain(MadeUpPc.User, s); Assert.DoesNotContain("current_wx", s); });
    }
}
