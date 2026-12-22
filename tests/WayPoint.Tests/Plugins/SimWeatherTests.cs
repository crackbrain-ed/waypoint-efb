using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text;
using WayPoint.App;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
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

    private void Write(byte[] all)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Snapshot)!);
        File.WriteAllBytes(Snapshot, all);
        File.SetLastWriteTimeUtc(Snapshot, Support.At(0).UtcDateTime);
    }

    private void Write(string text) => Write(Encoding.Latin1.GetBytes(text));

    private PluginRegistry Registry(IEnumerable<Func<IPlugin>>? plugins = null) => PluginRegistry.Start(plugins ?? WayPoint.Plugins.BuiltIn.All, _log.Enqueue,
        Services.HostParts(new FixtureLoopback(_pc.Home, () => TimeSpan.Zero), PluginPc.Local(_pc.Finder, _ => true), PluginOutside.Nothing));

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
        var flown = FlownWeather.Of(read, ["XEXA", "xexb", "XEXC"]);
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
        var view = AirportWeather.At("XEXB", null, Support.Programs.Weather, FlownWeather.Of(marked, ["XEXB"]), true, null, Support.At(60));
        Assert.Equal(("activeSky", 14), (view.Source, view.Report!.WindKt));
        Assert.DoesNotContain("<", System.Text.Json.JsonSerializer.Serialize(view));

        Write("XEXB::XEXB 100950Z " + new string('9', 5_000_000) + "::*");
        Assert.True((await Read("XEXB")).Is(out var big));
        Assert.InRange(FlownWeather.Of(big, ["XEXB"]).Metars["XEXB"].Length, 1, WeatherReader.Longest);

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
        var flown = FlownWeather.Of(told, ["XEXB", "xexb", "XEXD"]);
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

    /// <summary>K12.1: the swap's line is the weather program's, whichever that is.</summary>
    [Fact]
    public void The_line_with_the_swap_is_the_one_of_the_program_that_gives_the_weather()
    {
        var other = Whatever.Make(Manifested("exampleSky", PluginKind.App, Capability.InstallRead) with { Program = new("ExampleSky") { Record = new(RecordBy.Name, "Example Sky"), Start = new(false, 10) } }, _ => null);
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
        Assert.Contains(_log, l => l.EndsWith("Active Sky's weather file was not read: IOException"));
        await host.PollSky();
        var read = (await host.State()).GetRawText();
        Assert.Contains("\"source\":\"activeSky\"", read);
        string[] shown = [unread, read, await host.Http.GetStringAsync("/api/plugins"), await host.Http.GetStringAsync("/api/setup"), .. _log];
        Assert.All(shown, s => { Assert.DoesNotContain(MadeUpPc.User, s); Assert.DoesNotContain("current_wx", s); });
    }
}
